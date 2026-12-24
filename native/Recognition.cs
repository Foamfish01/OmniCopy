using System;
using System.Runtime.InteropServices;
using Drawing = System.Drawing;
using PixelFormat = System.Drawing.Imaging.PixelFormat;
using System.Linq;
using Windows.Media.Ocr;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace OmniCopy {
    internal static class Recognition {
        static T Wait<T>(IAsyncOperation<T> operation) {
            using (var done = new System.Threading.ManualResetEventSlim(false)) {
                operation.Completed = (sender, status) => done.Set();
                done.Wait();
                return operation.GetResults();
            }
        }
        // Invoke only on a worker thread. No screen access and no external service.
        internal static string Read(byte[] png, string preferred) {
            return Analyze(png, preferred).Text;
        }
        // A locked SoftwareBitmap may have padded rows. The pointer stays inside the
        // reference's lifetime and is only used for system-owned Bgra8 buffers.
        [ComImport, Guid("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMemoryBufferByteAccess {
            void GetBuffer(out IntPtr data, out uint capacity);
        }
        static void WithPixels(SoftwareBitmap image, BitmapBufferAccessMode mode,
                               Action<IntPtr, int, int> use) {
            using (var buffer = image.LockBuffer(mode)) using (var reference = buffer.CreateReference()) {
                IntPtr data;
                uint capacity;
                ((IMemoryBufferByteAccess)reference).GetBuffer(out data, out capacity);
                var plane = buffer.GetPlaneDescription(0);
                int length = checked(plane.Stride * image.PixelHeight);
                if (image.BitmapPixelFormat != BitmapPixelFormat.Bgra8 || plane.StartIndex < 0 ||
                    plane.Stride < image.PixelWidth * 4 || (long)plane.StartIndex + length > capacity ||
                    data == IntPtr.Zero)
                    throw new InvalidOperationException("无效的像素缓冲区。");
                use(IntPtr.Add(data, plane.StartIndex), length, plane.Stride);
            }
        }
        // Copy directly from the frozen preview into OCR without a PNG round trip.
        internal static Reading ReadDesktop(System.Windows.Media.Imaging.BitmapSource source,
                                            string preferred) {
            int width = source.PixelWidth, height = source.PixelHeight;
            if (Math.Max(width, height) > OcrEngine.MaxImageDimension)
                throw new NotSupportedException("截图尺寸超出可识别范围，请缩小选区。");
            using (var bitmap =
                       new SoftwareBitmap(BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Ignore)) {
                WithPixels(bitmap, BitmapBufferAccessMode.Write,
                           (data, length, stride) =>
                               source.CopyPixels(System.Windows.Int32Rect.Empty, data, length, stride));
                return AnalyzeImage(bitmap, preferred);
            }
        }
        internal static Reading Analyze(byte[] png, string preferred) {
            using (var input = new InMemoryRandomAccessStream()) {
                using (var writer = new DataWriter(input)) {
                    writer.WriteBytes(png);
                    Wait(writer.StoreAsync());
                    writer.DetachStream();
                }
                input.Seek(0);
                var decoder = Wait(BitmapDecoder.CreateAsync(input));
                if (Math.Max(decoder.PixelWidth, decoder.PixelHeight) > OcrEngine.MaxImageDimension)
                    throw new NotSupportedException("截图尺寸超出可识别范围，请缩小选区。");
                using (var bitmap = Wait(decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,
                                                                        BitmapAlphaMode.Premultiplied))) {

                    return AnalyzeImage(bitmap, preferred);
                }
            }
        }
        static Reading AnalyzeImage(SoftwareBitmap bitmap, string preferred) {
            var language = OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(
                x => !string.IsNullOrEmpty(preferred) &&
                     x.LanguageTag.StartsWith(preferred, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(preferred) && language == null)
                throw new NotSupportedException("缺少所选的 Windows OCR 语言包，请更换语言或先安装对应组件。");
            var engine = language != null ? OcrEngine.TryCreateFromLanguage(language)
                                          : OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null) {
                var first = OcrEngine.AvailableRecognizerLanguages.FirstOrDefault();
                if (first != null)
                    engine = OcrEngine.TryCreateFromLanguage(first);
            }
            if (engine == null)
                throw new NotSupportedException("请先在 Windows 中安装所需语言的光学字符识别组件。");

            double glyphHeight;
            var primary = Recognize(engine, bitmap, out glyphHeight);
            if ((primary.Rows != null &&
                 primary.Rows.All(row => row.All(cell => !string.IsNullOrWhiteSpace(cell)))) ||
                primary.Text.Length > 260)
                return primary;
            // One bounded retry. Small type benefits from upsampling, while oversized
            // glyphs from high-DPI screens are more likely to survive at a smaller size.
            int width = bitmap.PixelWidth, height = bitmap.PixelHeight;
            double scale = glyphHeight > 36 ? .67 : 2;
            int w = Math.Max(1, (int)Math.Round(width * scale)),
                h = Math.Max(1, (int)Math.Round(height * scale));
            if ((long)w * h > 5600000 || Math.Max(w, h) > OcrEngine.MaxImageDimension)
                return primary;
            using (var scaled = new SoftwareBitmap(BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Ignore)) {
                WithPixels(bitmap, BitmapBufferAccessMode.Read,
                           (src, srcLength, srcStride) =>
                               WithPixels(scaled, BitmapBufferAccessMode.Write, (dst, dstLength, dstStride) => {
                                   var format = PixelFormat.Format32bppRgb;
                                   using (var original =
                                              new Drawing.Bitmap(width, height, srcStride, format, src)) {
                                       using (var target = new Drawing.Bitmap(w, h, dstStride, format, dst)) {
                                           using (var g = Drawing.Graphics.FromImage(target))
                                               g.DrawImage(original, 0, 0, w, h);
                                       }
                                   }
                               }));
                return PreferComplete(primary, Recognize(engine, scaled, out glyphHeight));
            }
        }
        internal static Reading PreferComplete(Reading primary, Reading alternate) {
            if (primary.Rows != null) {
                if (alternate.Rows == null || primary.Rows.Length != alternate.Rows.Length)
                    return primary;
                int recovered = 0;
                for (int i = 0; i < primary.Rows.Length; i++) {
                    var original = primary.Rows[i];
                    var updated = alternate.Rows[i];
                    if (original.Length != updated.Length)
                        return primary;
                    for (int j = 0; j < original.Length; j++) {
                        if (!string.IsNullOrWhiteSpace(original[j])) {
                            if (updated[j] != original[j])
                                return primary;
                        } else if (!string.IsNullOrWhiteSpace(updated[j]))
                            recovered++;
                    }
                }
                return recovered > 0 ? alternate : primary;
            }
            int prior = primary.Text.Count(c => !char.IsWhiteSpace(c));
            int count = alternate.Text.Count(c => !char.IsWhiteSpace(c));
            if (prior == 0 || (alternate.Rows != null && count >= prior) || count > prior * 1.35 + 2)
                return alternate;

            return primary;
        }
        static Reading Recognize(OcrEngine engine, SoftwareBitmap bitmap, out double glyphHeight) {
            var result = Wait(engine.RecognizeAsync(bitmap));
            var lines = result.Lines.Select(line => OcrLayout.Join(line.Text));
            var text = string.Join("\n", lines);
            var layout =
                result.Lines
                    .Select(line => line.Words
                                        .Select(word => {
                                            var r = word.BoundingRect;
                                            return new OcrLayout.Word(word.Text, r.X, r.Y, r.Width, r.Height);
                                        })
                                        .ToArray())
                    .ToArray();
            var words = layout.SelectMany(line => line).ToArray();
            glyphHeight = words.Length == 0 ? 0 : words.Average(word => word.Height);
            return new Reading(text.Substring(0, Math.Min(text.Length, 90000)), OcrLayout.Detect(words), layout,
                               bitmap.PixelWidth, bitmap.PixelHeight);
        }
    }
}

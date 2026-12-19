using System;
using System.IO;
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
        internal static Reading Analyze(byte[] png, string preferred) {
            var primary = Once(png, preferred);
            // Sparse receipts and catalogues can lose entire cells at the original size.
            // Limit the extra pass to small images, and keep the original when ambiguous.
            if ((primary.Rows != null &&
                 primary.Rows.All(row => row.All(cell => !string.IsNullOrWhiteSpace(cell)))) ||
                primary.Text.Length > 260 || png.Length > 4000000)
                return primary;
            using (var input = new MemoryStream(png)) using (var source =
                                                                 System.Drawing.Image.FromStream(input)) {
                if ((long)source.Width * source.Height > 1400000 ||
                    2 * Math.Max(source.Width, source.Height) > OcrEngine.MaxImageDimension)
                    return primary;
                using (var larger = new System.Drawing.Bitmap(
                           source, source.Width * 2, source.Height * 2)) using (var bytes =
                                                                                    new MemoryStream()) {
                    larger.Save(bytes, System.Drawing.Imaging.ImageFormat.Png);
                    var alternate = Once(bytes.ToArray(), preferred);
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
                }
            }
            return primary;
        }
        static Reading Once(byte[] png, string preferred) {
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
                    var result = Wait(engine.RecognizeAsync(bitmap));
                    var lines = result.Lines.Select(line => OcrLayout.Join(line.Text));
                    var text = string.Join("\n", lines);
                    var words = result.Lines.SelectMany(line => line.Words).Select(word => {
                        var r = word.BoundingRect;
                        return new OcrLayout.Word(word.Text, r.X, r.Y, r.Width, r.Height);
                    });
                    return new Reading(text.Substring(0, Math.Min(text.Length, 90000)),
                                       OcrLayout.Detect(words));
                }
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Data.Pdf;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Decoder = Windows.Graphics.Imaging.BitmapDecoder;

namespace OmniCopy {
    internal sealed class BatchPage : INotifyPropertyChanged {
        internal readonly string Path;
        internal readonly int Number, Count;
        internal readonly long Stamp;
        internal string Text, Error;
        internal string[][] Table;
        internal bool TextEdited, TableEdited, ShowTable, Waiting;
        internal bool Edited {
            get { return TextEdited || TableEdited; }
        }
        internal bool Pending {
            get { return Waiting || (Error == null && Text == null); }
        }
        public string Name {
            get { return System.IO.Path.GetFileName(Path); }
        }
        public string Label {
            get { return Count > 1? Name + "  ·  第 " + Number + " 页" : Name; }
        }
        public string Status { get; private set; }
        public event PropertyChangedEventHandler PropertyChanged;
        internal BatchPage(string path, int number, int count, long stamp) {
            Path = path;
            Number = number;
            Count = count;
            Stamp = stamp;
            SetStatus("待识别");
        }
        internal void SetStatus(string status) {
            Status = (Count > 1 ? Number + " / " + Count + " 页    " : "") + status;
            if (PropertyChanged != null)
                PropertyChanged(this, new PropertyChangedEventArgs("Status"));
        }
        internal void Apply(Reading result) {
            Text = result.Text.Replace("\r\n", "\n").Replace("\n", "\r\n");
            Table = result.Rows;
            ShowTable = Table != null;
            Error = null;
            TextEdited = TableEdited = Waiting = false;
            SetStatus(ShowTable ? "已识别表格" : string.IsNullOrWhiteSpace(Text) ? "未发现文字" : "已识别");
        }
        internal void Fail(string message) {
            Waiting = false;
            Error = message;
            SetStatus(Text == null ? "识别失败" : "重试失败，保留原文");
        }
        internal string Content(bool clipboard = false) {
            if (!ShowTable || Table == null)
                return Text;
            return string.Join(
                "\r\n", Table.Select(row => string.Join("\t", clipboard ? row.Select(Routing.Cell) : row)));
        }
    }

    // A single compressed source is held for consecutive pages. Only the selected preview
    // and the page currently being recognized need decoded pixels.
    internal sealed class BatchFile : IDisposable {
        internal const int MaxPages = 100;
        const int MaxBytes = 64 * 1024 * 1024;
        internal const string Pattern = "*.png;*.jpg;*.jpeg;*.bmp;*.pdf";
        internal readonly string Path;
        internal readonly long Stamp;
        readonly InMemoryRandomAccessStream stream;
        readonly PdfDocument document;
        internal int PageCount {
            get { return document == null ? 1 : checked((int)document.PageCount); }
        }

        // WinRT operations run only on a background thread. Closing the read stream
        // immediately after import keeps source documents editable in other programs.
        static T Wait<T>(IAsyncOperation<T> operation) {
            using (var ready = new ManualResetEventSlim()) {
                operation.Completed = (sender, status) => ready.Set();
                ready.Wait();
                return operation.GetResults();
            }
        }
        static void Wait(IAsyncAction operation) {
            using (var ready = new ManualResetEventSlim()) {
                operation.Completed = (sender, status) => ready.Set();
                ready.Wait();
                operation.GetResults();
            }
        }
        internal static bool IsPdf(string path) {
            return string.Equals(System.IO.Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase);
        }
        static long Validate(string path) {
            string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            if (!Pattern.Split(';').Contains("*" + ext))
                throw new InvalidDataException("请选择 PNG、JPG、BMP 图片或 PDF 文件。");
            var info = new FileInfo(path);
            if (!info.Exists)
                throw new FileNotFoundException();
            if (info.Length == 0 || info.Length > MaxBytes)
                throw new InvalidDataException("文件为空或超过 64 MB。");
            return info.LastWriteTimeUtc.Ticks;
        }
        internal BatchFile(string path) {
            Path = path;
            Stamp = Validate(path);
            stream = new InMemoryRandomAccessStream();
            try {
                using (var source = File.OpenRead(path))
                using (var reader = new BinaryReader(source))
                using (var writer = new DataWriter(stream)) {
                    if (source.Length > MaxBytes)
                        throw new InvalidDataException("文件超过 64 MB。");
                    while (source.Position < source.Length) {
                        var chunk = reader.ReadBytes(1024 * 1024);
                        writer.WriteBytes(chunk);
                        Wait(writer.StoreAsync());
                    }
                    writer.DetachStream();
                }
                stream.Seek(0);
                if (IsPdf(path)) {
                    document = Wait(PdfDocument.LoadFromStreamAsync(stream));
                    if (document.IsPasswordProtected || document.PageCount == 0)
                        throw new InvalidDataException("请选择无需密码且包含页面的 PDF。");
                }
            } catch {
                stream.Dispose();
                throw;
            }
        }
        public void Dispose() {
            stream.Dispose();
        }

        internal static string Reason(Exception ex, string path) {
            if (ex is InvalidDataException || ex is NotSupportedException)
                return ex.Message;
            if (ex is FileNotFoundException || ex is DirectoryNotFoundException)
                return "文件已移动或无法找到。";
            if (ex is UnauthorizedAccessException || ex is IOException)
                return "无法读取文件，请检查权限或占用情况。";
            return IsPdf(path) ? "PDF 打开或识别失败，请检查是否已加密或损坏。"
                               : "图片读取或识别失败，请检查格式和系统语言包。";
        }

        // Reserve a slot per rejected input. Refuse overflow explicitly instead of
        // silently leaving out pages of a document.
        internal static List<BatchPage> Plan(IEnumerable<string> paths, int available, CancellationToken stop) {
            var pages = new List<BatchPage>();
            foreach (string path in paths.Distinct(StringComparer.OrdinalIgnoreCase)) {
                stop.ThrowIfCancellationRequested();
                if (pages.Count >= available)
                    throw new InvalidDataException("每批最多 100 页，请分批添加文件。");
                try {
                    int count = 1;
                    long stamp = Validate(path);
                    if (IsPdf(path)) {
                        using (var file = new BatchFile(path)) {
                            count = file.PageCount;
                            stamp = file.Stamp;
                        }
                    }
                    if (count > available - pages.Count)
                        throw new InvalidDataException("此文件共 " + count +
                                                       " 页，超过本批剩余容量。每批上限 100 页。");
                    for (int i = 1; i <= count; i++)
                        pages.Add(new BatchPage(path, i, count, stamp));
                } catch (Exception ex) {
                    var failed = new BatchPage(path, 1, 1, 0);
                    failed.Fail(Reason(ex, path));
                    pages.Add(failed);
                }
            }
            return pages;
        }

        internal BitmapSource Render(BatchPage page) {
            if (page.Path != Path || page.Stamp != Stamp || page.Count != PageCount)
                throw new InvalidDataException("源文件已改动，请移除后重新添加。");
            if (document == null)
                return Decode(stream);
            using (var pdfPage = document.GetPage((uint)(page.Number - 1)))
            using (var output = new InMemoryRandomAccessStream()) {
                double w = pdfPage.Size.Width, h = pdfPage.Size.Height;
                if (!(w > 0 && h > 0 && w <= 100000 && h <= 100000))
                    throw new InvalidDataException("无法处理该页尺寸。");
                double scale = Math.Min(2.25, 2460 / Math.Max(w, h));
                var options =
                    new PdfPageRenderOptions { DestinationWidth = (uint)Math.Max(1, Math.Round(w * scale)),
                                               DestinationHeight = (uint)Math.Max(1, Math.Round(h * scale)) };
                Wait(pdfPage.RenderToStreamAsync(output, options));
                return Decode(output);
            }
        }
        static BitmapSource Decode(IRandomAccessStream input) {
            input.Seek(0);
            var decoder = Wait(Decoder.CreateAsync(input));
            double w = decoder.PixelWidth, h = decoder.PixelHeight;
            if (w * h > 80000000 || w * h < 1)
                throw new InvalidDataException("源图超过 8000 万像素或尺寸无效，请先裁剪。");
            double scale = Math.Min(1, Math.Min(3200 / Math.Max(w, h), Math.Sqrt(7000000 / (w * h))));
            var transform = new BitmapTransform { ScaledWidth = (uint)Math.Max(1, Math.Round(w * scale)),
                                                  ScaledHeight = (uint)Math.Max(1, Math.Round(h * scale)),
                                                  InterpolationMode = BitmapInterpolationMode.Fant };
            var provider = Wait(decoder.GetPixelDataAsync(
                BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
                ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage));
            var pixels = provider.DetachPixelData();
            // Flatten transparency against white paper and respect camera orientation.
            for (int i = 3; i < pixels.Length; i += 4) {
                int white = 255 - pixels[i];
                if (white == 0)
                    continue;
                for (int j = i - 3; j < i; j++)
                    pixels[j] = (byte)Math.Min(255, pixels[j] + white);
            }
            bool rotate = decoder.OrientedPixelWidth != decoder.PixelWidth;
            int width = (int)(rotate ? transform.ScaledHeight : transform.ScaledWidth);
            int height = (int)(rotate ? transform.ScaledWidth : transform.ScaledHeight);
            var bitmap =
                BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
            bitmap.Freeze();
            return bitmap;
        }
    }

    internal static class BatchExport {
        internal static string Merge(IEnumerable<BatchPage> pages, bool clipboard = false) {
            return string.Join("\r\n\r\n", pages.Where(p => !string.IsNullOrWhiteSpace(p.Content()))
                                               .Select(p => "【" + p.Label + "】\r\n" + p.Content(clipboard)));
        }
        internal static IEnumerable<string[]> Rows(IList<BatchPage> pages) {
            int columns = pages.Where(p => p.ShowTable && p.Table != null)
                              .SelectMany(p => p.Table)
                              .Select(r => r.Length)
                              .DefaultIfEmpty(1)
                              .Max();
            yield return new[] { "来源文件", "页码" }
                .Concat(Enumerable.Range(1, columns).Select(i => columns == 1 ? "正文" : "列 " + i))
                .ToArray();
            foreach (var page in pages) {
                if (string.IsNullOrWhiteSpace(page.Content()))
                    continue;
                var rows = page.ShowTable && page.Table != null
                               ? page.Table
                               : page.Text.Replace("\r\n", "\n").Split('\n').Select(line => new[] { line });
                foreach (var row in rows) {
                    var values = new string[columns + 2];
                    values[0] = page.Name;
                    values[1] = page.Number.ToString();
                    Array.Copy(row, 0, values, 2, row.Length);
                    yield return values;
                }
            }
        }
        internal static void Save(string path, IList<BatchPage> pages) {
            switch (System.IO.Path.GetExtension(path).ToLowerInvariant()) {
            case ".xlsx":
                Workbook.Save(path, Rows(pages));
                break;
            case ".csv":
                using (var writer = new StreamWriter(path, false, new UTF8Encoding(true))) {
                    foreach (var row in Rows(pages))
                        writer.WriteLine(string.Join(
                            ",", row.Select(cell => "\"" + Routing.Cell(cell).Replace("\"", "\"\"") + "\"")));
                }
                break;
            case ".txt":
                File.WriteAllText(path, Merge(pages), new UTF8Encoding(true));
                break;
            default:
                throw new InvalidDataException("请选择 TXT、XLSX 或 CSV 格式。");
            }
        }
    }
}

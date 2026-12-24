using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows;
using System.Windows.Threading;
using OmniCopy;

internal static class BatchTests {
    static void Check(bool pass, string test) {
        if (!pass)
            throw new InvalidOperationException("Batch test failed: " + test);
        Console.WriteLine("ok - batch " + test);
    }
    // Two self-contained pages with distinct visible text. No installed PDF viewer needed.
    static void MakePdf(string path) {
        var data = new StringBuilder("%PDF-1.4\n");
        const string paper = "0.08 0.35 0.84 rg 20 328 24 5 re f\n" +
                             "0.94 0.97 1 rg 16 248 298 28 re f 16 180 298 29 re f 16 110 298 29 re f\n" +
                             "0.08 0.18 0.30 rg BT /F 18 Tf 24 296 Td (Order ID) Tj ET\n" +
                             "BT /F 13 Tf 24 258 Td (Product) Tj 147 0 Td (Units) Tj 76 0 Td (Price) Tj ET\n" +
                             "BT /F 13 Tf 24 223 Td (Posters) Tj 147 0 Td (125) Tj 76 0 Td (39.00) Tj ET\n" +
                             "BT /F 13 Tf 24 188 Td (Journals) Tj 147 0 Td (240) Tj 76 0 Td (29.00) Tj ET\n" +
                             "BT /F 13 Tf 24 153 Td (Calendars) Tj 147 0 Td (350) Tj 76 0 Td (19.00) Tj ET\n" +
                             "BT /F 13 Tf 24 118 Td (Bookmarks) Tj 147 0 Td (480) Tj 76 0 Td (16.00) Tj ET\n" +
                             "BT /F 13 Tf 24 83 Td (Cards) Tj 147 0 Td (120) Tj 76 0 Td (15.00) Tj ET\n" +
                             "0.14 0.42 0.89 rg 20 46 288 1 re f\n";
        string a = paper.Replace("Order ID", "Order 1234");
        string b = paper.Replace("Order ID", "Order 5678");
        const string page = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 330 356] /Resources << /Font << /F " +
                            "5 0 R >> >> /Contents ";
        var objects = new[] { "<< /Type /Catalog /Pages 2 0 R >>",
                              "<< /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] >>",
                              page + "6 0 R >>",
                              page + "7 0 R >>",
                              "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
                              "<< /Length " + a.Length + " >>\nstream\n" + a + "endstream",
                              "<< /Length " + b.Length + " >>\nstream\n" + b + "endstream" };
        var offsets = new StringBuilder("xref\n0 8\n0000000000 65535 f \n");
        for (int i = 0; i < objects.Length; i++) {
            offsets.Append(data.Length.ToString("D10")).Append(" 00000 n \n");
            data.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");
        }
        int start = data.Length;
        data.Append(offsets)
            .Append("trailer\n<< /Size 8 /Root 1 0 R >>\nstartxref\n")
            .Append(start)
            .Append("\n%%EOF\n");
        File.WriteAllText(path, data.ToString(), Encoding.ASCII);
    }
    static void CheckFiles(string root, string[] files, bool ocr) {
        var pages = BatchFile.Plan(files.Concat(files), 100, CancellationToken.None);
        Check(pages.Count == 4 && pages[0].Number == 1 && pages[1].Number == 2 && pages[2].Name == "海报.png" &&
                  pages[3].Error != null,
              "source order, PDF expansion, duplicates and missing input");
        Check(BatchFile.Plan(new[] { files[0] }, 1, CancellationToken.None).Single().Error != null,
              "reject partial PDF");
        bool cancelled = false;
        try {
            BatchFile.Plan(files, 100, new CancellationToken(true));
        } catch (OperationCanceledException) {
            cancelled = true;
        }
        Check(cancelled, "cancel import");
        using (var pdf = new BatchFile(files[0])) {
            for (int i = 0; i < 2; i++) {
                var image = pdf.Render(pages[i]);
                Check(image.IsFrozen && image.PixelWidth > 600 && image.PixelHeight > 400,
                      "render PDF page " + (i + 1));
                if (ocr) {
                    var result = Recognition.ReadDesktop(image, "zh");
                    Check(result.Text.Replace(" ", "").Contains(i == 0 ? "1234" : "5678"),
                          "real PDF OCR " + (i + 1));
                }
            }
        }
        using (var file = new BatchFile(files[1])) {
            var image = file.Render(pages[2]);
            var pixel = new byte[4];
            image.CopyPixels(new Int32Rect(0, 0, 1, 1), pixel, 4, 0);
            Check(image.Format == PixelFormats.Bgr32 && pixel[0] == 255 && pixel[1] == 255 && pixel[2] == 255,
                  "transparent image uses white paper");
            if (ocr)
                Check(Recognition.ReadDesktop(image, "zh").Text.Contains("2026"), "real PNG OCR");
        }
        pages[0].Apply(new Reading("第一张", null));
        pages[1].Apply(new Reading("第二张", null));
        pages[1].Text = "校对后的第二张";
        pages[2].Apply(new Reading("原文", new[] { new[] { "货品", "编号" }, new[] { "=1+1", "007" } }));
        string txt = Path.Combine(root, "book.txt"), csv = Path.Combine(root, "book.csv"),
               xlsx = Path.Combine(root, "book.xlsx");
        BatchExport.Save(txt, pages);
        BatchExport.Save(csv, pages);
        BatchExport.Save(xlsx, pages);
        var content = File.ReadAllText(txt);
        Check(content.Contains("第 2 页") && content.Contains("校对后的第二张") && !content.Contains(root) &&
                  !content.Contains("missing.pdf"),
              "merged TXT with source labels");
        var values = File.ReadAllText(csv);
        Check(values.Contains("\"订单.pdf\",\"2\",\"校对后的第二张\"") && values.Contains("\"'=1+1\",\"007\""),
              "preserve corrected values and neutralize formulas in CSV");
        using (var archive = new ZipArchive(File.OpenRead(xlsx), ZipArchiveMode.Read)) using (
            var reader = new StreamReader(archive.GetEntry("xl/worksheets/sheet1.xml").Open())) {
            var xml = reader.ReadToEnd();
            Check(xml.Contains("海报.png") && xml.Contains("校对后的第二张") && xml.Contains("007") &&
                      !xml.Contains("<f>"),
                  "merged Excel keeps source, text and identifiers");
        }
    }
    static void CheckView(string[] files) {
        var view = new BatchWindow();
        var host = (Grid)view.Get<Grid>("Result").Parent;
        var panel = host.Children.OfType<Grid>().Last();
        var status = (TextBlock)panel.FindName("Summary");
        var queue = (ListBox)panel.FindName("Queue");
        var run = (Button)panel.FindName("Run");
        bool paused = false, resumed = false;
        queue.SelectionChanged += (s, e) => {
            if (paused || queue.SelectedIndex != 0)
                return;
            paused = true;
            run.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        var until = DateTime.UtcNow.AddSeconds(45);
        timer.Tick += (s, e) => {
            if (!resumed && (string)run.Content == "继续识别") {
                resumed = true;
                run.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            if (status.Text.StartsWith("处理完成") || DateTime.UtcNow >= until)
                frame.Continue = false;
        };
        // Simulated button clicks outside the dispatcher frame still need the same
        // synchronization context as the live WPF window for async preview updates.
        var original = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        try {
            Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() => view.Add(files.Take(2).ToArray())));
            timer.Start();
            Dispatcher.PushFrame(frame);
            Check(paused && resumed, "pause after current page and resume the queue");
            Check(status.Text.StartsWith("处理完成") && !status.Text.Contains("失败"), "complete WPF queue");
            var editor = (TextBox)panel.FindName("Editor");
            Check(queue.Items.Count == 3 && editor.Text.Replace(" ", "").Contains("1234"),
                  "display selected source");
            view.Window.Content = null;
            FlowTests.Snapshot(view.Root, 1090, 686, "batch");
            var first = (BatchPage)queue.SelectedItem;
            ((Button)panel.FindName("Down")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(queue.SelectedIndex == 1 && queue.SelectedItem == first &&
                      ((BatchPage)queue.Items[0]).Number == 2,
                  "move pages without changing source page numbers");
            ((TextBox)panel.FindName("Search")).Text = "海报";
            ((Button)panel.FindName("Next")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(queue.SelectedIndex == 2 && editor.Text.Contains("2026"),
                  "find by filename and display recognized text");
            ((TextBox)panel.FindName("Search")).Text = "1234";
            ((Button)panel.FindName("Next")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(queue.SelectedItem == first, "locate recognized content after reordering");
            var preview = (Image)panel.FindName("Picture");
            var loaded = new DispatcherFrame();
            timer.Tick += (s, e) => {
                if (preview.Source != null || DateTime.UtcNow >= until)
                    loaded.Continue = false;
            };
            Dispatcher.PushFrame(loaded);
            Check(preview.Source != null, "lazy preview after changing pages");
        } finally {
            timer.Stop();
            SynchronizationContext.SetSynchronizationContext(original);
            view.Window.Close();
        }
    }
    internal static void Run() {
        string root = Path.Combine(Path.GetTempPath(), "omni-batch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try {
            var files = new[] { Path.Combine(root, "订单.pdf"), Path.Combine(root, "海报.png"),
                                Path.Combine(root, "missing.pdf") };
            MakePdf(files[0]);
            using (var image = new System.Drawing.Bitmap(540, 114))
            using (var pen = System.Drawing.Graphics.FromImage(image))
            using (var font = new System.Drawing.Font("Microsoft YaHei UI", 37.333334f,
                    System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Pixel)) {
                pen.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                pen.DrawString("OmniCopy 2026", font, System.Drawing.Brushes.Black, 12, 4);
                image.Save(files[1], System.Drawing.Imaging.ImageFormat.Png);
            }
            bool ocr = Environment.GetEnvironmentVariable("OMNICOPY_TEST_OCR") == "yes";
            Task.Run(() => CheckFiles(root, files, ocr)).GetAwaiter().GetResult();
            if (ocr && Environment.GetEnvironmentVariable("OMNICOPY_TEST_RENDER") == "yes")
                CheckView(files);
        } finally {
            foreach (var name in new[] { "订单.pdf", "海报.png", "book.txt", "book.csv", "book.xlsx" })
                File.Delete(Path.Combine(root, name));
            Directory.Delete(root);
        }
    }
}

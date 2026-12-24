using System;
using System.Linq;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Xml;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Keys = System.Windows.Forms.Keys;
using OmniCopy;

internal static class FlowTests {
    static void Check(bool condition, string message) {
        if (!condition)
            throw new Exception(message);
        Console.WriteLine("ok - " + message);
    }
    internal static void Run() {
        Check(OcrLayout.CellText("39 ． 00") == "39.00" && OcrLayout.CellText("A 3 . 0") == "A 3 . 0",
              "Repair separated decimal points in numeric cells only");
        Check(DesktopPicker.ActionFor(Keys.Control) == AfterCapture.Copy &&
                  DesktopPicker.ActionFor(Keys.Shift) == AfterCapture.Pin &&
                  DesktopPicker.ActionFor(Keys.Control | Keys.Alt) == AfterCapture.Inspect,
              "Quick actions do not conflict with capture shortcut");
        var rows = new[] { new[] { "编号", "金额", "备注", "说明", "额外" },
                           new[] { "00085", "-34.80", "=1+1", "测试 & <tag>", "_x000d_" },
                           new[] { "987654321000000123", "0", " a\nb ", "🎈", "" } };
        using (var file = new MemoryStream()) {
            Workbook.Write(file, rows);
            file.Position = 0;
            using (var zip = new ZipArchive(file, ZipArchiveMode.Read)) {
                var doc = new XmlDocument();
                foreach (var item in zip.Entries)
                    using (var stream = item.Open()) doc.Load(stream);
                using (var xml = zip.GetEntry("xl/worksheets/sheet1.xml").Open()) doc.Load(xml);
                var manager = new XmlNamespaceManager(doc.NameTable);
                manager.AddNamespace("s", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");
                Func<string, XmlNode> cell = id => doc.SelectSingleNode("//s:c[@r='" + id + "']", manager);
                Check(cell("A2").InnerText == "00085" && cell("A3").Attributes["t"].Value == "inlineStr" &&
                          cell("B2").Attributes["t"].Value == "n" && cell("B2").InnerText == "-34.80" &&
                          cell("C2").InnerText == "=1+1" && cell("D2").InnerText == rows[1][3] &&
                          cell("E2").InnerText == "_x005F_x000d_" && cell("D3").InnerText == "🎈" &&
                          doc.GetElementsByTagName("f").Count == 0 && Workbook.Column(27) == "AA",
                      "Typed Excel values, IDs and untrusted text");
            }
        }
        var original = Photos.Raster(96, 64, dc => dc.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 96, 64)));
        var lines = new[] { new[] { new OcrLayout.Word("１３８", 20, 4, 16, 12),
                                    new OcrLayout.Word("0000 0000", 40, 4, 55, 12) },
                            new[] { new OcrLayout.Word("业务", 30, 48, 25, 14),
                                    new OcrLayout.Word("员", 58, 48, 14, 14) },
                            new[] { new OcrLayout.Word("test@example.org", 20, 80, 112, 12) },
                            new[] { new OcrLayout.Word("业务员", 60, 104, 40, 12) } };
        var sensitive = new Reading("", null, lines, 192, 128);
        var suggest = new PhotoEdits(original);
        Check(suggest.MaskMatches(sensitive, "") == 2,
              "Suggest phone and email masks in scaled OCR coordinates");
        var sample = suggest.Flatten();
        var pixel = new byte[4];
        foreach (int y in new[] { 6, 43 }) {
            sample.CopyPixels(new Int32Rect(23, y, 1, 1), pixel, 4, 0);
            Check(pixel[2] == 0, "Suggested region is opaque");
        }
        suggest.Undo();
        Check(!suggest.CanUndo && suggest.CanRedo && suggest.MaskMatches(sensitive, "业 务员") == 2 &&
                  !suggest.CanRedo,
              "One-step undo and new keyword spanning several OCR words");
        suggest.Add(Tool.Crop, new Point(0, 0), new Point(57, 32));
        Check(suggest.MaskMatches(sensitive, "业务") == 1 && suggest.MaskMatches(sensitive, "业务员test") == 0,
              "Only redact visible matches, never across different OCR lines");
        var edits = new PhotoEdits(original);
        edits.Add(Tool.Crop, new Point(80, 54), new Point(8, 6));
        edits.Add(Tool.Mask, new Point(9.8, 9.5), new Point(19.1, 18.1));
        edits.Add(Tool.Crop, new Point(-10, 8), new Point(75, 120));
        var bitmap = edits.Flatten();
        Check(bitmap.PixelWidth == 67 && bitmap.PixelHeight == 46 && bitmap.Format == PixelFormats.Bgr32,
              "Intersect repeated crops in original coordinates");
        var rgb = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyPixels(rgb, bitmap.PixelWidth * 4, 0);
        for (int y = 0; y < 46; y++)
            for (int x = 0; x < 67; x++) {
                int i = (y * 67 + x) * 4;
                bool black = x >= 1 && x < 12 && y >= 1 && y < 11;
                if (rgb[i] != 0 || rgb[i + 1] != 0 || rgb[i + 2] != (black ? 0 : 255))
                    throw new Exception("Mask pixel mismatch at " + x + "," + y);
            }
        Check(bitmap.IsFrozen, "Opaque mask includes boundary pixels and is detached from input");
        edits.Undo();
        edits.Undo();
        Check(edits.CanRedo && edits.Area.Width == 72, "Undo mask without mutating source");
        edits.Redo();
        edits.Add(Tool.Box, new Point(31, 21), new Point(66, 40));
        Check(!edits.CanRedo && !edits.Add(Tool.Crop, new Point(8, 6), new Point(8, 6)),
              "Discard redo branch, reject empty crop");

        var result = new DesktopResult(original);
        result.Apply(new Reading("old secret", new[] { new[] { "a", "b" }, new[] { "c", "d" } }));
        result.ReplaceImage(bitmap);
        Check(result.CopyValue() == "" && !result.Get<TextBox>("Editor").CanUndo &&
                  result.Get<DataGrid>("Cells").ItemsSource == null &&
                  result.Get<Image>("Shot").Source == bitmap,
              "Replacing image clears text, undo and table data");
        if (Environment.GetEnvironmentVariable("OMNICOPY_TEST_RENDER") == "yes") {
            var face = result.Window.FontFamily;
            var example = Photos.Raster(1440, 740, dc => {
                Action<string, int, int, int, Brush> label = (t, x, y, h, color) => {
                    var text = new FormattedText(
                        t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        new Typeface(face, FontStyles.Normal, FontWeights.Medium, FontStretches.Normal), h,
                        color, 1.0);
                    dc.DrawText(text, new Point(x, y));
                };
                var ink = new SolidColorBrush(Color.FromRgb(20, 47, 80));
                var dim = new SolidColorBrush(Color.FromRgb(80, 105, 137));
                label("印刷清单", 72, 49, 54, ink);
                label("示例项目   /   春季画展", 74, 142, 31, dim);
                label("联系人   示例姓名", 956, 145, 30, dim);
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(225, 240, 255)), null,
                                 new Rect(70, 228, 1300, 82));
                string[][] order = { new[] { "名称", "尺寸", "数量", "单价" },
                                     new[] { "艺术海报", "A2", "25", "¥ 12.00" },
                                     new[] { "摄影画册", "A4", "50", "¥ 39.00" } };
                for (int j = 0; j < 3; j++) {
                    for (int k = 0; k < 4; k++)
                        label(order[j][k], new[] { 96, 540, 870, 1130 }[k], 245 + j * 104, 34, ink);
                    dc.DrawLine(new Pen(Brushes.LightSteelBlue, 1.5), new Point(70, 310 + j * 104),
                                new Point(1370, 310 + j * 104));
                }
                label("交付时间    4 月 12 日前", 74, 610, 35, dim);
            });
            var tool = new Markup(result.Window, example);
            int covered = 0;
            if (Environment.GetEnvironmentVariable("OMNICOPY_TEST_OCR") == "yes") {
                var reading =
                    System.Threading.Tasks.Task.Run(() => Recognition.ReadDesktop(example, "zh")).Result;
                covered = tool.Edits.MaskMatches(reading, "示例姓名");
                if (covered > 0) {
                    ((DockPanel)tool.Root.FindName("SearchBar")).Visibility = Visibility.Visible;
                    ((TextBox)tool.Root.FindName("Query")).Text = "示例姓名";
                }
                Console.WriteLine("Masked contact names from actual screenshot: " + covered);
            }
            if (covered == 0)
                tool.Edits.Add(Tool.Mask, new Point(1060, 138), new Point(1270, 192));
            tool.Edits.Add(Tool.Box, new Point(830, 440), new Point(977, 512));
            tool.Edits.Add(Tool.Arrow, new Point(1084, 613), new Point(975, 513));
            tool.Edits.Add(Tool.Light, new Point(244, 608), new Point(474, 668));
            tool.Refresh();
            if (covered > 0)
                ((TextBlock)tool.Root.FindName("Hint")).Text =
                    "已遮挡 " + covered + " 处，可能有遗漏。请核对后再分享。";
            tool.Window.Content = null;
            Snapshot(tool.Root, 936, 630, "markup");
            tool.Window.Close();
        }
        result.Window.Close();
    }
    internal static void Snapshot(FrameworkElement root, int width, int height, string name) {
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        root.UpdateLayout();
        var bmp = new RenderTargetBitmap(width * 2, height * 2, 192, 192, PixelFormats.Pbgra32);
        bmp.Render(root);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using (var file = File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name + "-200.png")))
            png.Save(file);
    }
}

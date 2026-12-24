using System;
using System.IO;
using System.Windows.Forms;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Drawing;
using System.Drawing.Imaging;
using OmniCopy;

internal class NativeTests {
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateWindowStation(string name, uint flags, uint access, IntPtr security);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SetProcessWindowStation(IntPtr handle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, uint flags, uint access,
                                       IntPtr security);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SetThreadDesktop(IntPtr desktop);
    static void Assert(bool ok, string label) {
        if (!ok)
            throw new Exception(label);
        Console.WriteLine("ok - " + label);
    }
    static bool Isolate() {
        // Ephemeral private window station. Never run clipboard tests against the interactive desktop.
        var station = CreateWindowStation("OmniTests" + Guid.NewGuid().ToString("N"), 0, 0x37, IntPtr.Zero);
        if (station == IntPtr.Zero) {
            Console.WriteLine("Create station error: " + Marshal.GetLastWin32Error());
            return false;
        }
        if (!SetProcessWindowStation(station)) {
            Console.WriteLine("Station error: " + Marshal.GetLastWin32Error());
            return false;
        }
        var desktop = CreateDesktop("Test", IntPtr.Zero, IntPtr.Zero, 0, 0xC3, IntPtr.Zero);
        if (desktop == IntPtr.Zero || !SetThreadDesktop(desktop)) {
            Console.WriteLine("Desktop error: " + Marshal.GetLastWin32Error());
            return false;
        }
        return true;
    }
    // Exercise a real picker dialog on a disposable hosted runner. Its only input
    // is a synthetic bitmap. No screen reads or system-wide mouse events are needed.
    static void CheckPicker() {
        using (var bitmap = new Bitmap(560, 330)) using (
            var picker = new DesktopPicker(
                bitmap,
                new Rectangle(0, 0, 560, 330))) using (var guard =
                                                           new System.Windows.Forms.Timer { Interval = 4500 }) {
            guard.Tick += (s, e) => picker.Close();
            picker.Shown += (s, e) => {
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                Action<string, int, int> mouse = (method, x, y) =>
                    typeof(Control)
                        .GetMethod(method, flags)
                        .Invoke(picker, new object[] { new MouseEventArgs(MouseButtons.Left, 1, x, y, 0) });
                mouse("OnMouseDown", 500, 280);
                mouse("OnMouseMove", 50, 40);
                picker.Refresh();
                mouse("OnMouseUp", 50, 40);
            };
            guard.Start();
            Assert(picker.ShowDialog() == DialogResult.OK,
                   "Desktop picker drag and release on synthetic image");
        }
        using (var bitmap = new Bitmap(400, 200)) {
            var view = new DesktopResult(bitmap);
            var example = new Reading("x 42", new[] { new[] { "x", "42" }, new[] { "y", "50" } });
            view.Apply(example);
            var grid = view.Get<System.Windows.Controls.DataGrid>("Cells");
            ((System.Data.DataView)grid.ItemsSource) [0][1] = "100";
            var copy = view.Get<System.Windows.Controls.Button>("Copy");
            copy.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Assert(Clipboard.GetText() == "x\t100\r\ny\t50", "Desktop table correction and clipboard copy");
            view.Window.Close();
        }
    }
    // Offscreen only. Each incremental frame must match a fresh render, even
    // when the drag reverses direction across its anchor or hits a screen edge.
    static void CheckDirtyRegions() {
        var bounds = new Rectangle(0, 0, 910, 600);
        using (var screen = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb)) using (
            var view =
                new Bitmap(bounds.Width, bounds.Height,
                           PixelFormat.Format32bppPArgb)) using (var reference =
                                                                     new Bitmap(bounds.Width, bounds.Height,
                                                                                PixelFormat.Format32bppPArgb)) {
            using (var canvas = Graphics.FromImage(screen)) using (
                var brush = new System.Drawing.Drawing2D.LinearGradientBrush(bounds, Color.SteelBlue,
                                                                             Color.White, 30f)) {
                canvas.FillRectangle(brush, bounds);
            }
            var screenPixel = screen.GetPixel(500, 370);
            using (var picker = new DesktopPicker(screen, bounds)) using (
                var actual = Graphics.FromImage(view)) using (var expected = Graphics.FromImage(reference)) {
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var paint = typeof(DesktopPicker).GetMethod("OnPaint", flags);
                Action<string, object> set = (key, value) =>
                    typeof(DesktopPicker).GetField(key, flags).SetValue(picker, value);
                var origin = new Point(439, 302);
                set("origin", origin);
                set("tracking", true);
                foreach (var point in new[] { new Point(631, 456), new Point(716, 503), new Point(698, 480),
                                              new Point(138, 518), new Point(20, 5), new Point(910, 600),
                                              new Point(439, 210), new Point(550, 175) }) {
                    set("pointer", point);
                    set("region", DesktopPicker.RegionFor(origin, point, bounds));
                    if ((bool)typeof(DesktopPicker).GetField("hasFrame", flags).GetValue(picker)) {
                        var edges = new object[] { null, null };
                        typeof(DesktopPicker).GetMethod("SweptEdges", flags).Invoke(picker, edges);
                        actual.SetClip((Rectangle)edges[0]);
                        actual.SetClip((Rectangle)edges[1], System.Drawing.Drawing2D.CombineMode.Union);
                        actual.SetClip(
                            (Rectangle) typeof(DesktopPicker).GetField("oldTip", flags).GetValue(picker),
                            System.Drawing.Drawing2D.CombineMode.Union);
                        actual.SetClip((Rectangle) typeof(DesktopPicker)
                                           .GetMethod("TipBounds", flags)
                                           .Invoke(picker, null),
                                       System.Drawing.Drawing2D.CombineMode.Union);
                    }
                    paint.Invoke(picker, new object[] { new PaintEventArgs(actual, bounds) });
                    actual.ResetClip();
                    set("hasFrame", false);
                    paint.Invoke(picker, new object[] { new PaintEventArgs(expected, bounds) });
                    if (point == new Point(631, 456))
                        Assert(view.GetPixel(500, 370).A == 255 &&
                                   view.GetPixel(500, 370).ToArgb() == screenPixel.ToArgb(),
                               "Picker preserves opaque RGB in the selected area");
                    using (var a = new MemoryStream()) using (var b = new MemoryStream()) {
                        view.Save(a, ImageFormat.Bmp);
                        reference.Save(b, ImageFormat.Bmp);
                        if (!a.GetBuffer().SequenceEqual(b.GetBuffer()))
                            throw new Exception("Stale pixels at " + point);
                    }
                }
            }
            using (var crop = screen.Clone(new Rectangle(2, 3, 50, 60), screen.PixelFormat)) {
                Assert(crop.Size == new Size(50, 60),
                       "Incremental picker matches full repaint and releases bitmap");
            }
        }
    }
    static void CheckLayout() {
        var area =
            DesktopPicker.RegionFor(new Point(180, 95), new Point(-30, 45), new Rectangle(0, 0, 120, 100));
        Assert(area == new Rectangle(0, 45, 120, 50), "Reverse drag and clipping");
        var grid = OcrLayout.Detect(
            new[] { new OcrLayout.Word("Item", 0, 0, 43, 14), new OcrLayout.Word("Qty", 180, 0, 30, 14),
                    new OcrLayout.Word("Price", 310, 0, 48, 14), new OcrLayout.Word("Cake", 1, 36, 40, 14),
                    new OcrLayout.Word("3", 180, 37, 8, 14), new OcrLayout.Word("$20", 311, 36, 32, 14),
                    new OcrLayout.Word("Black", 0, 70, 45, 13), new OcrLayout.Word("tea", 50, 70, 25, 13),
                    new OcrLayout.Word("$5", 310, 70, 23, 14) });
        Assert(grid != null && grid.Length == 3 && grid[2][0] == "Black tea" && grid[2][1] == "" &&
                   grid[2][2] == "$5",
               "OCR grid with empty cell");
        var original = new Reading("a", new[] { new[] { "item", "" }, new[] { "milk", "2" } });
        var filled = new Reading("b", new[] { new[] { "item", "count" }, new[] { "milk", "2" } });
        var conflict = new Reading("c", new[] { new[] { "item", "count" }, new[] { "milk", "3" } });
        Assert(Recognition.PreferComplete(original, filled) == filled &&
                   Recognition.PreferComplete(original, conflict) == original,
               "Accept only compatible OCR recovery");
        var prose = OcrLayout.Detect(
            new[] { new OcrLayout.Word("Some", 0, 0, 44, 14), new OcrLayout.Word("words", 50, 0, 52, 14),
                    new OcrLayout.Word("A", 0, 30, 10, 14), new OcrLayout.Word("line", 14, 30, 32, 14) });
        Assert(prose == null, "No grid for prose");
    }
    static void RenderUI(Shell shell, string name) {
        var root = shell.Root;
        shell.Window.Content = null;
        var face = System.Windows.Documents.TextElement.GetFontFamily(root);
        var actual = new System.Windows.Media.Typeface(face, System.Windows.FontStyles.Normal,
                                                       System.Windows.FontWeights.Medium,
                                                       System.Windows.FontStretches.Normal);
        System.Windows.Media.GlyphTypeface glyph;
        Assert(actual.TryGetGlyphTypeface(out glyph), "Resolved launcher typeface");
        Console.WriteLine("Typeface: " + glyph.FontUri);
        Assert(glyph.FontUri.ToString().ToLowerInvariant().Contains("misans-medium.ttf"),
               "MiSans resource loaded");
        int w = (int)shell.Window.Width, h = (int)shell.Window.Height;
        root.Measure(new System.Windows.Size(w, h));
        root.Arrange(new System.Windows.Rect(0, 0, w, h));
        root.UpdateLayout();
        foreach (var scale in new[] { 1.0, 1.5, 2.0 }) {
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
                (int)(w * scale), (int)(h * scale), 96 * scale, 96 * scale,
                System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(root);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            string file = name + (scale == 1 ? "" : "-" + (int)(100 * scale)) + ".png";
            using (var stream = File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, file)))
                png.Save(stream);
        }
    }
    [STAThread]
    static int Main(string[] args) {
        if (args.Length == 1 && args[0] == "--bench") {
            PickerBenchmark.Run();
            return 0;
        }
        bool hosted = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" &&
                      Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") == "github-hosted" &&
                      Environment.GetEnvironmentVariable("OMNICOPY_DISPOSABLE_CLIPBOARD") == "yes";
        bool isolated = hosted || Isolate();
        Program.PrepareGraphics();
        string cache = Path.Combine(Path.GetTempPath(), "omni-tests-" + Guid.NewGuid().ToString("N"));
        try {
            if (Environment.GetEnvironmentVariable("OMNICOPY_TEST_RENDER") == "yes") {
                Application.EnableVisualStyles();
                var home = new Setup();
                RenderUI(home, "setup");
                home.OpenBrowser(true);
                RenderUI(home, "install");
                home.Window.Close();
            }
            CheckLayout();
            FlowTests.Run();
            BatchTests.Run();
            CheckDirtyRegions();
            if (hosted) {
                CheckPicker();
                string executable = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "OmniCopy.exe");
                Setup.InstallFrom(executable);
                Assert(File.Exists(Program.Installed) &&
                           File.Exists(Path.Combine(Program.Addon, "manifest.json")),
                       "Native packaged install");
                foreach (string browser in Program.Browsers)
                    using (var key =
                               Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Setup.RegistryPath(browser)))
                        Assert(key != null && File.Exists((string)key.GetValue("")), "Registered " + browser);
                Setup.Unregister();
                foreach (string browser in Program.Browsers)
                    using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                               Setup.RegistryPath(browser))) Assert(key == null, "Unregistered " + browser);
                Setup.InstallFrom(executable);
            }
            if (Environment.GetEnvironmentVariable("OMNICOPY_TEST_OCR") == "yes") {
                using (var sampleImage = new Bitmap(560, 170)) using (
                    var pen = Graphics.FromImage(
                        sampleImage)) using (var encoded =
                                                 new MemoryStream()) using (var typeface =
                                                                                new Font("Microsoft YaHei UI",
                                                                                         37.333334f,
                                                                                         FontStyle.Regular,
                                                                                         GraphicsUnit.Pixel)) {
                    pen.Clear(Color.White);
                    pen.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    pen.DrawString("OmniCopy 2026", typeface, Brushes.Black, 12, 4);
                    pen.DrawString("测试文字识别", typeface, Brushes.Black, 12, 64);
                    sampleImage.Save(encoded, ImageFormat.Png);
                    var task = System.Threading.Tasks.Task.Run(() => Recognition.Read(encoded.ToArray(), "zh"));
                    if (!task.Wait(TimeSpan.FromSeconds(10)))
                        throw new TimeoutException();
                    Console.WriteLine("Recognized: " + task.Result);
                    Assert(task.Result.Contains("2026"), "OCR digits");
                    Assert(task.Result.Contains("文字识别"), "OCR Chinese");
                }
                foreach (int dpiScale in new[] { 1, 2 }) {
                    using (var sampleImage = new Bitmap(560 * dpiScale, 170 * dpiScale)) {
                        using (var pen = Graphics.FromImage(sampleImage)) using (
                            var label =
                                new Font("Microsoft YaHei UI", 26f, FontStyle.Regular, GraphicsUnit.Pixel)) {

                            pen.ScaleTransform(dpiScale, dpiScale);
                            pen.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                            pen.Clear(Color.White);
                            for (int i = 0; i < 3; i++) {
                                pen.DrawString(new[] { "商品名称", "艺术海报", "摄影画册" }[i], label,
                                               Brushes.Black, 38, 10 + i * 51);
                                pen.DrawString(new[] { "订购数量", "25", "50" }[i], label, Brushes.Black, 233,
                                               10 + i * 51);
                                pen.DrawString(new[] { "商品单价", "12", "39" }[i], label, Brushes.Black, 428,
                                               10 + i * 51);
                            }
                        }
                        using (var img = new MemoryStream()) {
                            sampleImage.Save(img, ImageFormat.Png);
                            var reading =
                                System.Threading.Tasks.Task.Run(() => Recognition.Analyze(img.ToArray(), "zh"))
                                    .Result;
                            Console.WriteLine(reading.Text);
                            Console.WriteLine(
                                reading.Rows == null
                                    ? "No grid"
                                    : string.Join(" / ", reading.Rows.Select(row => string.Join(",", row))));
                            Assert(reading.Rows != null && reading.Rows.Length == 3 &&
                                       reading.Rows.All(row => row.Length == 3) &&
                                       reading.Rows[0][1] == "订购数量" && reading.Rows[1][2] == "12" &&
                                       reading.Rows[1][1] == "25" && reading.Rows[2][2] == "39",
                                   "Real local OCR 3x3 alignment");
                            if (Environment.GetEnvironmentVariable("OMNICOPY_TEST_RENDER") == "yes") {
                                {
                                    var form = new DesktopResult(sampleImage);
                                    var shot = form.Get<System.Windows.Controls.Image>("Shot");
                                    var sourceBitmap = (System.Windows.Media.Imaging.BitmapSource)shot.Source;
                                    var raw = System.Threading.Tasks.Task
                                                  .Run(() => Recognition.ReadDesktop(sourceBitmap, "zh"))
                                                  .Result;
                                    Assert(raw.Rows != null && raw.Rows.SelectMany(r => r).SequenceEqual(
                                                                   reading.Rows.SelectMany(r => r)),
                                           "Raw pixel OCR matches PNG");
                                    var redaction = new PhotoEdits(sourceBitmap);
                                    Assert(redaction.MaskMatches(raw, "海报") == 1,
                                           "Find and redact a real OCR keyword at this DPI");
                                    form.Apply(raw);
                                    if (dpiScale == 2)
                                        RenderUI(form, "desktop");
                                    form.Zoom(true);
                                    Assert(form.Get<System.Windows.Controls.Image>("Shot").Width ==
                                               sampleImage.Width,
                                           "Pixel preview");
                                    form.Zoom(false);
                                    Assert(double.IsNaN(form.Get<System.Windows.Controls.Image>("Shot").Width),
                                           "Fit preview");
                                    Assert(form.CopyValue().Contains("25\t12") &&
                                               form.CopyValue(true).Contains("\"25\",\"12\""),
                                           "Edited table export");
                                    form.Window.Close();
                                }
                            }
                        }
                    }
                }
            }
            string unpack = Path.Combine(cache, "test extension");
            Assert(Program.Unpack(unpack) == 16 && File.Exists(Path.Combine(unpack, "icons", "48.png")) &&
                       File.Exists(Path.Combine(unpack, "scroll.js")) &&
                       File.Exists(Path.Combine(unpack, "shelf.js")) &&
                       File.Exists(Path.Combine(unpack, "collection.js")) &&
                       File.Exists(Path.Combine(unpack, "collection.html")) &&
                       File.ReadAllText(Path.Combine(unpack, "manifest.json")).Contains("OmniCopy"),
                   "Embedded extension extraction");
            Assert(Routing.Choose("EXCEL", "") == Kind.Sheet && Routing.Choose("et", "") == Kind.Sheet,
                   "Excel and WPS");
            Assert(Routing.Choose("explorer", "CabinetWClass") == Kind.Files &&
                       Routing.Choose("explorer", "Shell_TrayWnd") == Kind.Picture,
                   "Explorer and taskbar");
            Assert(Routing.Choose("Weixin", "") == Kind.Picture && Routing.Choose("notepad", "") == Kind.Text,
                   "Chat and text");
            Assert(Routing.Cell("\t=42") == "'=42" && Routing.Cell("-2.05") == "-2.05", "Spreadsheet safety");
            var sample = new byte[] { 3, 0, 0, 0, 7, 8, 9 };
            Assert(NativeSession.ReadFrame(new MemoryStream(sample)).SequenceEqual(new byte[] { 7, 8, 9 }),
                   "Native framing");
            bool rejected = false;
            try {
                NativeSession.ReadFrame(new MemoryStream(new byte[] { 255, 255, 255, 127 }));
            } catch (InvalidDataException) {
                rejected = true;
            }
            Assert(rejected, "Oversized frame rejected");
            var data = new MemoryStream();
            using (var bitmap = new Bitmap(8, 6)) {
                bitmap.SetPixel(1, 1, Color.Blue);
                bitmap.Save(data, ImageFormat.Png);
            }
            string url = "data:image/png;base64," + Convert.ToBase64String(data.ToArray());
            var payload = new Packet { id = 1,
                                       shot = url,
                                       text = "你好 👋",
                                       images = new[] { url, url },
                                       names = new[] { "01-海报.png", "../other.png" },
                                       rows = new[] { new[] { "书名", "价格" }, new[] { "蓝色", "8" } } };
            string json = Program.Json().Serialize(payload);
            {
                var s = new Selection(Program.Json().Deserialize<Packet>(json), cache);
                Assert(s.Files[0].EndsWith("-01-海报.png") &&
                           Path.GetDirectoryName(s.Files[1]) == Path.GetDirectoryName(s.Files[0]),
                       "Descriptive filenames stay in the cache");
                uint fmt;
                var bits = Clip.Pack(s, Kind.Picture, out fmt);
                Assert(object.ReferenceEquals(bits, Clip.Pack(s, Kind.Picture, out fmt)),
                       "Reuse bitmap on app switch");
                Assert(fmt == 8 && BitConverter.ToInt32(bits, 4) == 8, "CF_DIB width");
                var files = Clip.Pack(s, Kind.Files, out fmt);
                Assert(fmt == 15 && files[16] == 1 && File.Exists(s.Files[0]) &&
                           Encoding.Unicode.GetString(files, 20, files.Length - 20)
                               .EndsWith("\0\0", StringComparison.Ordinal),
                       "Unicode file drop");
                Assert(s.Sheet == "书名\t价格\r\n蓝色\t8", "TSV delimiters");
                if (isolated)
                    LiveClipboard(s);
                else
                    Console.WriteLine("SKIP - private station unavailable. No clipboard access.");
            }
            payload.images = new string[0];
            {
                var s = new Selection(payload, cache);
                Assert(s.Files.Count == 1, "Picture fallback");
            }
            payload.shot = "bad";
            rejected = false;
            try {
                new Selection(payload, cache);
            } catch (InvalidDataException) {
                rejected = true;
            }
            Assert(rejected, "Bad image rejected");
            return 0;
        } catch (Exception e) {
            Console.Error.WriteLine(e);
            return 1;
        } finally {
            if (Directory.Exists(cache) && Path.GetFileName(cache).StartsWith("omni-tests-") &&
                Path.GetDirectoryName(Path.GetFullPath(cache)) == Path.GetTempPath().TrimEnd('\\'))
                Directory.Delete(cache, true);
        }
    }
    static void LiveClipboard(Selection s) {
        using (var ui = new Control()) {
            uint seq = Clip.Put(ui.Handle, s, Kind.Sheet, null);
            Assert(seq != 0 && Clipboard.GetText() == s.Sheet, "Isolated clipboard: Unicode table");
            Assert(Clipboard.ContainsData("ExcludeClipboardContentFromMonitorProcessing"),
                   "Exclude smart clipboard from Windows history");
            seq = Clip.Put(ui.Handle, s, Kind.Files, seq);
            Console.WriteLine("File sequence={0} now={1}, paths={2}", seq, Clip.GetClipboardSequenceNumber(),
                              Clipboard.GetFileDropList().Count);
            Assert(seq != 0 && Clipboard.GetFileDropList().Count == 2, "Isolated clipboard: file list");
            seq = Clip.Put(ui.Handle, s, Kind.Picture, seq);
            using (var picture = Clipboard.GetImage()) {
                Assert(seq != 0 && picture != null && picture.Height == 6, "Isolated clipboard: real bitmap");
            }
            seq = Clip.Put(ui.Handle, s, Kind.Text, seq);
            Assert(seq != 0 && Clipboard.GetText() == s.Plain, "Isolated clipboard: plain text");
            Clipboard.SetText("new content");
            Assert(Clip.Put(ui.Handle, s, Kind.Sheet, seq) == 0 && Clipboard.GetText() == "new content",
                   "External clipboard changes win");
        }
    }
}

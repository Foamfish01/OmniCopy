using System;
using System.Text;
using System.IO;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Drawing;
using System.Diagnostics;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace OmniCopy {
    internal static class Program {
        internal const string Origin = "chrome-extension://hhjeheiehpnodliafmmfbofncibgbmgc/";
        internal const string Host = "io.github.foamfish01.omnicopy";
        internal static readonly string Home =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OmniCopy");
        internal static readonly string Cache = Path.Combine(Home, "Cache");
        internal static string Addon {
            get { return Path.Combine(Home, "extension"); }
        }
        internal static string Installed {
            get { return Path.Combine(Home, "OmniCopy.exe"); }
        }
        internal static readonly string[] Browsers = { @"Google\Chrome", @"Microsoft\Edge", "Chromium" };
        internal static JavaScriptSerializer Json() {
            return new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024, RecursionLimit = 12 };
        }
        [STAThread]
        static int Main(string[] args) {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length > 0 && args[0] == Origin) {
                using (var app = new NativeSession(Console.OpenStandardInput(), Console.OpenStandardOutput())) {
                    Application.Run(app);
                }
                return 0;
            }
            if (args.Length != 0)
                return 2;
            Application.Run(new Setup());
            return 0;
        }
        internal static string Manifest(string path) {
            return Json().Serialize(new { name = Host, description = "OmniCopy smart paste", path = path,
                                          type = "stdio", allowed_origins = new[] { Origin } });
        }
        internal static int Unpack(string dir) {
            var assembly = Assembly.GetExecutingAssembly();
            int count = 0;
            foreach (string name in assembly.GetManifestResourceNames()) {
                if (!name.StartsWith("addon/", StringComparison.Ordinal))
                    continue;
                string file = Path.GetFullPath(Path.Combine(dir, name.Substring(6).Replace('/', '\\')));
                if (!file.StartsWith(Path.GetFullPath(dir) + Path.DirectorySeparatorChar,
                                     StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Invalid resource path");
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                using (var input = assembly.GetManifestResourceStream(name)) using (
                    var output = new FileStream(file, FileMode.Create, FileAccess.Write)) input.CopyTo(output);
                count++;
            }
            if (count < 1 || !File.Exists(Path.Combine(dir, "manifest.json")))
                throw new InvalidDataException("Missing packaged extension");
            return count;
        }
        internal static void CleanCache(bool all) {
            if (!Directory.Exists(Cache))
                return;
            foreach (var d in Directory.GetDirectories(Cache)) {
                Guid ignored;
                if (!Guid.TryParseExact(Path.GetFileName(d), "N", out ignored))
                    continue;
                try {
                    if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0)
                        continue;
                    if (!all && Directory.GetLastWriteTimeUtc(d) > DateTime.UtcNow.AddDays(-1))
                        continue;
                    foreach (var f in Directory.GetFiles(d, "OmniCopy-*.png"))
                        File.Delete(f);
                    if (Directory.GetFileSystemEntries(d).Length == 0)
                        Directory.Delete(d);
                } catch (IOException) {
                } catch (UnauthorizedAccessException) {
                }
            }
        }
    }
    internal partial class Setup : Form {
        static readonly string config = Path.Combine(Program.Home, Program.Host + ".json");
        readonly Label status;
        readonly string source = Application.ExecutablePath;
        internal static string RegistryPath(string browser) {
            return @"Software\" + browser + @"\NativeMessagingHosts\" + Program.Host;
        }
        readonly Color blue = Color.FromArgb(36, 73, 236), ink = Color.FromArgb(16, 25, 54),
                       muted = Color.FromArgb(86, 101, 126), tint = Color.FromArgb(237, 242, 255);
        readonly Label badge;
        readonly Button install, remove, copy, folder;
        public Setup() {
            Text = "OmniCopy  ·  Windows 助手";
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            Font = new Font("Microsoft YaHei UI", 10);
            BackColor = Color.FromArgb(247, 249, 253);
            ForeColor = ink;
            Icon = Icon.ExtractAssociatedIcon(source);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(660, 598);
            DoubleBuffered = true;
            var logo = new Icon(Icon, new Size(48, 48));
            Controls.Add(new PictureBox { Image = logo.ToBitmap(), Location = new Point(32, 26),
                                          Size = new Size(44, 44), SizeMode = PictureBoxSizeMode.Zoom });
            Caption(this, "OmniCopy", 88, 23, 240, 46, 20, true, ink);
            Caption(this, "Windows 助手   /   v0.1.0", 93, 63, 310, 23, 9, false, muted);
            badge = Caption(this, "", 486, 40, 135, 28, 10, true, muted);
            badge.TextAlign = ContentAlignment.MiddleRight;
            var card =
                new Panel { BackColor = Color.White, Location = new Point(28, 103), Size = new Size(604, 291) };
            Controls.Add(card);
            for (int i = 0; i < 3; i++) {
                var label = Caption(card, (i + 1).ToString(), 20, 21 + 94 * i, 31, 31, 11, true, blue);
                label.TextAlign = ContentAlignment.MiddleCenter;
                label.BackColor = tint;
                if (i > 0)
                    card.Controls.Add(new Panel { Location = new Point(66, i * 94), Size = new Size(516, 1),
                                                  BackColor = BackColor });
            }
            Caption(card, "安装当前用户版", 64, 18, 292, 30, 12, true, ink);
            Caption(card, "无需管理员权限，不添加开机启动项。", 64, 51, 356, 28, 9.5f, false, muted);
            install = ActionButton(card, "安装", 432, 24, 150, Install, true);
            Caption(card, "在浏览器中加载扩展", 64, 108, 310, 30, 12, true, ink);
            Caption(card, "打开扩展管理页，启用「开发人员模式」，\n加载解压缩的扩展，粘贴右侧复制的路径。", 64,
                    139, 348, 48, 9.5f, false, muted);
            copy = ActionButton(
                card, "复制扩展路径", 432, 118, 150,
                () => CopyValue(Program.Addon,
                                "扩展路径已复制。选择加载解压缩的扩展后，将路径粘贴到文件夹地址栏。"),
                false);
            Caption(card, "试试智能粘贴", 64, 202, 280, 30, 12, true, ink);
            Caption(card, "按 Alt + Shift + X 框选网页，点击智能粘贴。\n切换到目标窗口，稍候按 Ctrl + V。", 64,
                    234, 360, 56, 9.5f, false, muted);
            ActionButton(card, "打开练习页", 432, 217, 150,
                         () => Open("https://foamfish01.github.io/OmniCopy/#demo"), false);
            AddDesktopTools();
            status = Caption(this, "", 29, 490, 598, 43, 9.5f, false, muted);
            ActionButton(
                this, "复制 Edge 地址", 28, 539, 147,
                () => CopyValue("edge://extensions/", "已复制扩展管理页地址。请粘贴到 Edge 地址栏中打开。"),
                false);
            ActionButton(
                this, "复制 Chrome 地址", 185, 539, 158,
                () => CopyValue("chrome://extensions/", "已复制扩展管理页地址。请粘贴到 Chrome 地址栏中打开。"),
                false);
            folder = ActionButton(this, "打开扩展目录", 354, 539, 137, OpenExtension, false);
            remove = ActionButton(this, "卸载助手", 502, 539, 130, Remove, false);
            RefreshState();
            status.Text = File.Exists(config)
                              ? "更新前请先在托盘结束智能粘贴，更新后请在浏览器重新加载扩展。"
                              : "将安装到 %LocalAppData%\\OmniCopy，并为 Chrome、Edge 注册本机通信组件。";
        }
        void RefreshState() {
            bool ready = File.Exists(config) && File.Exists(Program.Installed);
            badge.ForeColor = ready ? Color.FromArgb(12, 123, 81) : muted;
            badge.Text = ready ? "●  助手已安装" : "○  等待安装";
            install.Text = ready ? "更新 / 修复" : "安装助手";
            copy.Enabled = folder.Enabled = File.Exists(Path.Combine(Program.Addon, "manifest.json"));
            remove.Enabled = ready;
        }
        static void Open(string target) {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        void CopyValue(string value, string message) {
            Clipboard.SetText(value);
            status.Text = message;
        }
        Label Caption(Control parent, string text, int x, int y, int w, int h, float size, bool bold,
                      Color color) {
            var label = new Label { Text = text,
                                    Location = new Point(x, y),
                                    Size = new Size(w, h),
                                    ForeColor = color,
                                    UseMnemonic = false,
                                    Font = new Font(size > 18 ? "Segoe UI" : Font.FontFamily.Name, size,
                                                    bold ? FontStyle.Bold : FontStyle.Regular) };
            parent.Controls.Add(label);
            return label;
        }
        Button ActionButton(Control parent, string label, int x, int y, int w, Action action, bool primary) {
            var b = new Button { Text = label,
                                 Location = new Point(x, y),
                                 Size = new Size(w, 40),
                                 FlatStyle = FlatStyle.Flat,
                                 BackColor = primary ? blue : tint,
                                 ForeColor = primary ? Color.White : blue,
                                 Cursor = Cursors.Hand,
                                 Font = new Font(Font.FontFamily, 9.5f, FontStyle.Bold) };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor =
                primary ? Color.FromArgb(23, 51, 187) : Color.FromArgb(219, 229, 255);
            b.Click += (s, e) => {
                try {
                    action();
                } catch (Exception err) {
                    status.Text = "操作未完成。" + err.Message;
                } finally {
                    RefreshState();
                }
            };
            parent.Controls.Add(b);
            return b;
        }
        void Install() {
            InstallFrom(source);
            status.Text = "安装成功。请先复制下方浏览器地址并打开扩展管理页，再复制扩展路径。";
        }
        internal static void InstallFrom(string source) {
            Directory.CreateDirectory(Program.Home);
            if (!string.Equals(source, Program.Installed, StringComparison.OrdinalIgnoreCase))
                File.Copy(source, Program.Installed, true);
            Program.Unpack(Program.Addon);
            File.WriteAllText(config, Program.Manifest(Program.Installed), new UTF8Encoding(false));
            foreach (var browser in Program.Browsers)
                using (var key = Registry.CurrentUser.CreateSubKey(RegistryPath(browser)))
                    key.SetValue("", config);
        }
        void OpenExtension() {
            string dir = Program.Addon;
            if (!File.Exists(Path.Combine(dir, "manifest.json")))
                dir = Path.Combine(Path.GetDirectoryName(source), "extension");
            if (!File.Exists(Path.Combine(dir, "manifest.json")))
                throw new IOException("请先点「安装助手」或「更新 / 修复」。");
            Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
            status.Text = "扩展目录已打开。点「复制扩展路径」，在浏览器加载扩展时使用。";
        }
        void Remove() {
            if (MessageBox.Show("将注销助手并清理它生成的临时图片。浏览器扩展请在扩展管理页移除。", "卸载助手",
                                MessageBoxButtons.OKCancel) != DialogResult.OK)
                return;
            Unregister();
            if (!string.Equals(source, Program.Installed, StringComparison.OrdinalIgnoreCase)) {
                File.Delete(Program.Installed);
                status.Text = "助手已卸载。扩展文件已保留。如不再使用，请从浏览器移除扩展后删除 " +
                              "%LocalAppData%\\OmniCopy。";
            } else
                status.Text = "已注销。请从浏览器移除扩展后，关闭本窗口并删除 %LocalAppData%\\OmniCopy。";
        }
        internal static void Unregister() {
            foreach (var browser in Program.Browsers) {
                string path = RegistryPath(browser);
                bool own;
                using (var key = Registry.CurrentUser.OpenSubKey(path)) own =
                    key != null && (string)key.GetValue("") == config;
                if (own)
                    Registry.CurrentUser.DeleteSubKey(path, false);
            }
            Program.CleanCache(true);
            File.Delete(config);
        }
    }
}

using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace OmniCopy {
    // Only the user-facing launcher can invoke the picker. The native messaging host
    // has no command to capture a screen, register a shortcut, or launch the picker.
    internal partial class Setup {
        const int PickerId = 0x3421;
        [DllImport("user32.dll")]
        static extern bool RegisterHotKey(IntPtr window, int id, uint mods, uint key);
        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr window, int id);

        bool picking, registered;
        void AddDesktopTools() {
            var panel =
                new Panel { Location = new Point(28, 398), Size = new Size(604, 84), BackColor = Color.White };
            Controls.Add(panel);
            Caption(panel, "框选桌面", 20, 9, 124, 29, 12, true, ink);
            Caption(panel, "截图、识别文字和简单表格，可免安装使用。", 20, 43, 402, 27, 9.5f, false, muted);
            var key = new CheckBox { Text = "启用 Ctrl + Alt + X",
                                     Location = new Point(174, 12),
                                     Size = new Size(225, 28),
                                     Font = new Font(Font.FontFamily, 9.5f),
                                     ForeColor = blue,
                                     Cursor = Cursors.Hand };
            panel.Controls.Add(key);
            key.CheckedChanged += (s, e) => {
                if (key.Checked) {
                    registered = RegisterHotKey(Handle, PickerId, 0x4003, (uint)Keys.X);
                    if (!registered) {
                        key.Checked = false;
                        status.Text = "快捷键已被占用。仍可直接点击「开始框选」。";
                    } else
                        status.Text = "可最小化此窗口，在任意应用中按 Ctrl + Alt + X。关闭窗口后快捷键失效。";
                } else {
                    ReleaseKey();
                    status.Text = "桌面框选快捷键已关闭。";
                }
            };
            ActionButton(panel, "开始框选", 432, 22, 150, StartCapture, true);
        }
        void ReleaseKey() {
            if (registered)
                UnregisterHotKey(Handle, PickerId);
            registered = false;
        }
        protected override void OnHandleDestroyed(EventArgs e) {
            ReleaseKey();
            base.OnHandleDestroyed(e);
        }
        protected override void WndProc(ref Message m) {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == PickerId && registered && Enabled) {
                StartCapture();
                return;
            }
            base.WndProc(ref m);
        }
        async void StartCapture() {
            if (picking || !Enabled)
                return;
            picking = true;
            var minimized = WindowState == FormWindowState.Minimized;
            Hide();
            try {
                await Task.Delay(200);
                if (IsDisposed)
                    return;
                using (var image = DesktopPicker.Take()) {
                    if (image != null) {
                        using (var result = new DesktopResult(image)) result.ShowDialog();
                    }
                }
            } catch (Exception) {
                status.Text = "无法读取这一选区。请确认桌面处于可用状态并缩小范围。";
            } finally {
                picking = false;
                if (!IsDisposed) {
                    if (minimized)
                        WindowState = FormWindowState.Minimized;
                    Show();
                    if (!minimized)
                        Activate();
                }
            }
        }
    }

    internal sealed class DesktopPicker : Form {
        [DllImport("user32.dll")]
        static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        readonly Bitmap backdrop;
        Point origin;
        bool tracking;
        Rectangle region;
        readonly Font tipFont = new Font("Microsoft YaHei UI", 11, FontStyle.Bold);
        readonly SolidBrush tint = new SolidBrush(Color.FromArgb(94, 14, 23, 48));
        readonly SolidBrush blue = new SolidBrush(Color.FromArgb(36, 73, 236));
        readonly Pen edge = new Pen(Color.FromArgb(66, 106, 255), 2);

        internal static Rectangle RegionFor(Point a, Point b, Rectangle bounds) {
            return Rectangle.Intersect(bounds, Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
                                                                  Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
        }
        internal static Bitmap Take() {
            IntPtr previous = IntPtr.Zero;
            try {
                try {
                    previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
                } catch (EntryPointNotFoundException) {
                }
                var bounds = SystemInformation.VirtualScreen;
                if ((long)bounds.Width * bounds.Height > 48000000)
                    bounds = Screen.FromPoint(Cursor.Position).Bounds;
                using (var screen = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb)) {
                    using (var g = Graphics.FromImage(screen)) g.CopyFromScreen(
                        bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
                    using (var picker = new DesktopPicker(screen, bounds)) {
                        if (picker.ShowDialog() != DialogResult.OK)
                            return null;
                        return screen.Clone(picker.region, PixelFormat.Format24bppRgb);
                    }
                }
            } finally {
                if (previous != IntPtr.Zero)
                    SetThreadDpiAwarenessContext(previous);
            }
        }
        internal DesktopPicker(Bitmap image, Rectangle bounds) {
            backdrop = image;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.None;
            Bounds = bounds;
            Cursor = Cursors.Cross;
            DoubleBuffered = true;
            KeyDown += (s, e) => {
                if (e.KeyCode == Keys.Escape)
                    DialogResult = DialogResult.Cancel;
            };
            Deactivate += (s, e) => {
                if (Visible && DialogResult == DialogResult.None)
                    DialogResult = DialogResult.Cancel;
            };
            MouseDown += (s, e) => {
                if (e.Button == MouseButtons.Right) {
                    DialogResult = DialogResult.Cancel;
                    return;
                }
                if (e.Button != MouseButtons.Left)
                    return;
                tracking = true;
                Capture = true;
                origin = e.Location;
            };
            MouseMove += (s, e) => {
                if (!tracking)
                    return;
                region = RegionFor(origin, e.Location, ClientRectangle);
                Invalidate();
            };
            MouseUp += (s, e) => {
                if (!tracking || e.Button != MouseButtons.Left)
                    return;
                tracking = Capture = false;
                region = RegionFor(origin, e.Location, ClientRectangle);
                if (region.Width >= 5 && region.Height >= 5)
                    DialogResult = DialogResult.OK;
                else
                    Invalidate();
            };
        }
        protected override void OnPaint(PaintEventArgs e) {
            Graphics g = e.Graphics;
            g.DrawImageUnscaled(backdrop, 0, 0);
            if (tracking)
                g.ExcludeClip(region);
            g.FillRectangle(tint, ClientRectangle);
            g.ResetClip();
            string label = "OmniCopy    拖动框选桌面    ·    Esc 取消";
            Point pos = PointToClient(Cursor.Position);
            if (tracking) {
                g.DrawRectangle(edge, region);
                label = region.Width + " × " + region.Height + " px";
            }
            Size text = TextRenderer.MeasureText(label, tipFont);
            int x = Math.Max(0, Math.Min(pos.X + 14, Width - text.Width - 28));
            int y = pos.Y + text.Height + 42 > Height ? pos.Y - text.Height - 32 : pos.Y + 20;
            var tip = new Rectangle(x, y, text.Width + 24, text.Height + 14);
            g.FillRectangle(blue, tip);
            TextRenderer.DrawText(g, label, tipFont, tip, Color.White,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        protected override void Dispose(bool disposing) {
            if (disposing) {
                tint.Dispose();
                blue.Dispose();
                edge.Dispose();
                tipFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

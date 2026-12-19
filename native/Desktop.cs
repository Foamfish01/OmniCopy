using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OmniCopy {
    internal sealed class DesktopPicker : Form {
        [DllImport("user32.dll")]
        static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        readonly Bitmap backdrop;
        Point origin;
        bool tracking;
        Rectangle region;
        readonly Font tipFont = new Font("Microsoft YaHei UI", 10, FontStyle.Bold);
        Rectangle painted, oldTip;
        Point pointer;
        bool hasFrame;
        readonly float scale;
        readonly SolidBrush glass = new SolidBrush(Color.FromArgb(241, 19, 38, 71));
        readonly SolidBrush tint = new SolidBrush(Color.FromArgb(94, 14, 23, 48));
        readonly SolidBrush blue = new SolidBrush(Color.FromArgb(42, 102, 249));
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
                using (var screen = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb)) {
                    using (var g = Graphics.FromImage(screen)) g.CopyFromScreen(
                        bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
                    using (var picker = new DesktopPicker(screen, bounds)) {
                        if (picker.ShowDialog() != DialogResult.OK)
                            return null;
                        return screen.Clone(picker.region, PixelFormat.Format32bppRgb);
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
            SetStyle(ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            pointer = new Point(Cursor.Position.X - bounds.Left, Cursor.Position.Y - bounds.Top);
            using (var g = CreateGraphics()) scale = Math.Max(1, g.DpiX / 96f);
            edge.Width = Math.Max(2, (int)Math.Round(scale * 1.6));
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
                origin = pointer = e.Location;
                region = new Rectangle(origin, Size.Empty);
                Invalidate();
            };
            MouseMove += (s, e) => {
                if (!tracking)
                    return;
                if (pointer == e.Location)
                    return;
                pointer = e.Location;
                region = RegionFor(origin, pointer, ClientRectangle);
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
        // The desktop is frozen. For a fixed drag origin only two swept edge bands
        // change, even for a selection stretching across several displays.
        void Restore(Graphics g, Rectangle area) {
            area.Intersect(ClientRectangle);
            if (area.Width <= 0 || area.Height <= 0)
                return;
            var state = g.Save();
            g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            g.DrawImage(backdrop, area, area, GraphicsUnit.Pixel);
            g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceOver;
            if (tracking)
                g.ExcludeClip(region);
            g.FillRectangle(tint, area);
            g.Restore(state);
        }

        protected override void OnPaint(PaintEventArgs e) {
            Graphics g = e.Graphics;
            var size = tracking ? region.Width + " × " + region.Height + " px" : "拖动框选   ·   Esc 取消";
            int w = (int)((tracking ? 156 : 202) * scale), h = (int)(36 * scale);
            int x = Math.Max(0, Math.Min(pointer.X + (int)(14 * scale), Width - w));
            int y = pointer.Y + h + 25 > Height ? pointer.Y - h - 16 : pointer.Y + 20;
            var tip = new Rectangle(x, Math.Max(0, y), w, h);
            if (!tracking || !hasFrame || painted == region || painted.IsEmpty || region.IsEmpty) {
                Restore(g, e.ClipRectangle);
            } else {
                var union
                = Rectangle.Union(painted, region);
                int pad = (int)(6 * scale);
                int a = painted.Left == origin.X ? painted.Right : painted.Left;
                int b = region.Left == origin.X ? region.Right : region.Left;
                int c = painted.Top == origin.Y ? painted.Bottom : painted.Top;
                int d = region.Top == origin.Y ? region.Bottom : region.Top;
                // A reversal can turn an old moving edge into a fixed edge.
                Restore(g, Rectangle.FromLTRB(Math.Min(a, b) - pad, union.Top - pad, Math.Max(a, b) + pad,
                                              union.Bottom + pad));
                Restore(g, Rectangle.FromLTRB(union.Left - pad, Math.Min(c, d) - pad, union.Right + pad,
                                              Math.Max(c, d) + pad));
                Restore(g, oldTip);
                Restore(g, tip);
            }
            if (tracking) {
                g.DrawRectangle(edge, region);
                int radius = (int)Math.Ceiling(3 * scale);
                foreach (int px in new[] { region.Left, region.Right })
                    foreach (int py in new[] { region.Top, region.Bottom }) {
                        g.FillEllipse(Brushes.White, px - radius - 1, py - radius - 1, radius * 2 + 2,
                                      radius * 2 + 2);
                        g.FillEllipse(blue, px - radius, py - radius, radius * 2, radius * 2);
                    }
            }
            int diameter = h - 2;
            using (var capsule = new System.Drawing.Drawing2D.GraphicsPath()) {
                capsule.AddArc(tip.X + 1, tip.Y + 1, diameter, diameter, 90, 180);
                capsule.AddArc(tip.Right - diameter - 1, tip.Y + 1, diameter, diameter, 270, 180);
                capsule.CloseFigure();
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillPath(glass, capsule);
            }
            TextRenderer.DrawText(g, size, tipFont, tip, Color.White,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                      TextFormatFlags.NoPadding);
            oldTip = tip;
            painted = region;
            hasFrame = tracking;
        }
        protected override void Dispose(bool disposing) {
            if (disposing && !IsDisposed) {
                glass.Dispose();
                tint.Dispose();
                blue.Dispose();
                edge.Dispose();
                tipFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

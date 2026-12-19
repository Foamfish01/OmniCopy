using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OmniCopy {
    internal sealed class DesktopPicker : Form {
        [DllImport("user32.dll")]
        static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        readonly Bitmap backdrop;
        readonly StringFormat alignment =
            new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        BitmapData pixels;
        Point origin;
        bool tracking;
        Rectangle region;
        // GDI+ needs the backing memory to stay alive until the private collection is released.
        static readonly Lazy<FontFamily> tipFamily = new Lazy<FontFamily>(() => {
            byte[] bytes;
            using (var stream = Program.FontStream()) using (var reader = new System.IO.BinaryReader(stream))
                bytes = reader.ReadBytes(checked((int)stream.Length));
            var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            var fonts = new System.Drawing.Text.PrivateFontCollection();
            try {
                fonts.AddMemoryFont(pin.AddrOfPinnedObject(), bytes.Length);
                var family = fonts.Families[0];
                AppDomain.CurrentDomain.ProcessExit += (s, e) => {
                    family.Dispose();
                    fonts.Dispose();
                    pin.Free();
                };
                return family;
            } catch {
                fonts.Dispose();
                pin.Free();
                return FontFamily.GenericSansSerif;
            }
        });
        readonly Font tipFont;
        Rectangle painted, oldTip;
        Point pointer;
        bool hasFrame;
        readonly float scale;
        readonly Pen glint = new Pen(Color.FromArgb(178, 234, 250, 255));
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
                    Rectangle selected;
                    using (var picker = new DesktopPicker(screen, bounds)) {
                        if (picker.ShowDialog() != DialogResult.OK)
                            return null;
                        selected = picker.region;
                    }
                    return screen.Clone(selected, PixelFormat.Format32bppRgb);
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
            tipFont = new Font(tipFamily.Value, 14f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            edge.Width = Math.Max(2, (int)Math.Round(scale * 1.6));
            pixels = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly,
                                    PixelFormat.Format32bppRgb);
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
                if (!hasFrame) {
                    Invalidate();
                    return;
                }
                Rectangle horizontal, vertical;
                SweptEdges(out horizontal, out vertical);
                // Restrict the window manager's invalid region as well as our own drawing.
                using (var dirty = new Region(horizontal)) {
                    dirty.Union(vertical);
                    dirty.Union(oldTip);
                    dirty.Union(TipBounds());
                    Invalidate(dirty);
                }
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
            area.Intersect(new Rectangle(0, 0, pixels.Width, pixels.Height));
            if (area.Width <= 0 || area.Height <= 0)
                return;
            var state = g.Save();
            g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            // Wrap the dirty slice without converting the whole desktop for each draw.
            var start = IntPtr.Add(pixels.Scan0, checked(area.Y * pixels.Stride + area.X * 4));
            using (var band = new Bitmap(area.Width, area.Height, pixels.Stride, PixelFormat.Format32bppRgb,
                                         start)) g.DrawImageUnscaled(band, area.X, area.Y);
            g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceOver;
            var clear = Rectangle.Intersect(region, area);
            if (!tracking || clear.Width == 0 || clear.Height == 0)
                g.FillRectangle(tint, area);
            else {
                if (clear.Top > area.Top)
                    g.FillRectangle(tint, area.X, area.Y, area.Width, clear.Top - area.Top);
                if (clear.Bottom < area.Bottom)
                    g.FillRectangle(tint, area.X, clear.Bottom, area.Width, area.Bottom - clear.Bottom);
                if (clear.Left > area.Left)
                    g.FillRectangle(tint, area.X, clear.Y, clear.Left - area.Left, clear.Height);
                if (clear.Right < area.Right)
                    g.FillRectangle(tint, clear.Right, clear.Y, area.Right - clear.Right, clear.Height);
            }
            g.Restore(state);
        }

        Rectangle TipBounds() {
            int w = (int)((tracking ? 156 : 202) * scale), h = (int)(36 * scale);
            int x = Math.Max(0, Math.Min(pointer.X + (int)(14 * scale), Width - w));
            int y = pointer.Y + h + 25 > Height ? pointer.Y - h - 16 : pointer.Y + 20;
            return new Rectangle(x, Math.Max(0, y), w, h);
        }
        void SweptEdges(out Rectangle horizontal, out Rectangle vertical) {
            var envelope = Rectangle.Union(painted, region);
            int pad = (int)(6 * scale);
            int a = painted.Left == origin.X ? painted.Right : painted.Left;
            int b = region.Left == origin.X ? region.Right : region.Left;
            int c = painted.Top == origin.Y ? painted.Bottom : painted.Top;
            int d = region.Top == origin.Y ? region.Bottom : region.Top;
            // A reversal can turn an old moving edge into a fixed edge.
            vertical = Rectangle.FromLTRB(Math.Min(a, b) - pad, envelope.Top - pad, Math.Max(a, b) + pad,
                                          envelope.Bottom + pad);
            horizontal = Rectangle.FromLTRB(envelope.Left - pad, Math.Min(c, d) - pad, envelope.Right + pad,
                                            Math.Max(c, d) + pad);
        }
        protected override void OnPaint(PaintEventArgs e) {
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
            var size = tracking ? region.Width + " × " + region.Height + " px" : "拖动框选   ·   Esc 取消";
            var tip = TipBounds();
            if (!tracking || !hasFrame || painted == region || painted.IsEmpty || region.IsEmpty) {
                Restore(g, e.ClipRectangle);
            } else {
                Rectangle horizontal, vertical;
                SweptEdges(out horizontal, out vertical);
                Restore(g, vertical);
                Restore(g, horizontal);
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
            int diameter = tip.Height - 2;
            using (var capsule = new System.Drawing.Drawing2D.GraphicsPath()) {
                capsule.AddArc(tip.X + 1, tip.Y + 1, diameter, diameter, 90, 180);
                capsule.AddArc(tip.Right - diameter - 1, tip.Y + 1, diameter, diameter, 270, 180);
                capsule.CloseFigure();
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var glass = new System.Drawing.Drawing2D.LinearGradientBrush(
                           tip, Color.FromArgb(223, 38, 68, 110), Color.FromArgb(238, 13, 31, 57), 90f))
                    g.FillPath(glass, capsule);
                g.DrawPath(glint, capsule);
            }
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.DrawString(size, tipFont, Brushes.White, tip, alignment);
            oldTip = tip;
            painted = region;
            hasFrame = tracking;
        }
        protected override void Dispose(bool disposing) {
            if (disposing && !IsDisposed) {
                if (pixels != null) {
                    backdrop.UnlockBits(pixels);
                    pixels = null;
                }
                alignment.Dispose();
                glint.Dispose();
                tint.Dispose();
                blue.Dispose();
                edge.Dispose();
                tipFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Windows.Forms;
using System.Drawing.Drawing2D;
using OmniCopy;

// 40 warm-up moves, 300 measured frames. Includes invalidation, clipping and drawing.
// No desktop reads, display presentation or input latency measurements.
internal static class PickerBenchmark {
    internal static void Run() {
        var picker = typeof(DesktopPicker);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var paint = picker.GetMethod("OnPaint", flags);
        var down = typeof(Control).GetMethod("OnMouseDown", flags);
        var move = typeof(Control).GetMethod("OnMouseMove", flags);
        var tip = picker.GetMethod("TipBounds", flags);
        var old = picker.GetField("oldTip", flags);
        var sweep = picker.GetMethod("SweptEdges", flags);
        var bounds = new Rectangle(0, 0, 3840, 2160);
        using (var screen = new Bitmap(3840, 2160, PixelFormat.Format32bppRgb)) using (
            var target = new Bitmap(
                3840, 2160, PixelFormat.Format32bppPArgb)) using (var draw = Graphics.FromImage(target)) {
            using (var form = new DesktopPicker(screen, bounds)) {
                var argv = new object[] { new PaintEventArgs(draw, bounds) };
                paint.Invoke(form, argv);
                Point anchor = new Point(100, 100);
                down.Invoke(form,
                            new object[] { new MouseEventArgs(MouseButtons.Left, 1, anchor.X, anchor.Y, 0) });
                paint.Invoke(form, argv);
                var edges = new object[2];
                var stopwatch = new Stopwatch();
                double[] times = new double[300];
                for (int i = -40; i < times.Length; i++) {
                    int x = 2600 + (int)(350 * Math.Sin(i * .04)), y = 1520 + (int)(210 * Math.Sin(i * .035));
                    stopwatch.Restart();
                    move.Invoke(form, new object[] { new MouseEventArgs(MouseButtons.Left, 1, x, y, 0) });
                    sweep.Invoke(form, edges);
                    draw.SetClip((Rectangle)edges[0]);
                    draw.SetClip((Rectangle)edges[1], CombineMode.Union);
                    draw.SetClip((Rectangle)old.GetValue(form), CombineMode.Union);
                    draw.SetClip((Rectangle)tip.Invoke(form, null), CombineMode.Union);
                    paint.Invoke(form, argv);
                    draw.ResetClip();
                    draw.Flush(FlushIntention.Sync);
                    stopwatch.Stop();
                    if (i >= 0)
                        times[i] = stopwatch.Elapsed.TotalMilliseconds;
                }
                Array.Sort(times);
                Console.WriteLine("3840x2160 synthetic 300 paints median {0:F3} ms p95 {1:F3} ms", times[150],
                                  times[285]);
            }
        }
    }
}

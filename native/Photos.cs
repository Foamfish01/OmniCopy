using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bitmap = System.Drawing.Bitmap;
using Drawing = System.Drawing.Imaging;

namespace OmniCopy {
    internal static class Photos {
        internal static BitmapSource FromBitmap(Bitmap source) {
            var rect = new System.Drawing.Rectangle(0, 0, source.Width, source.Height);
            var bits =
                source.LockBits(rect, Drawing.ImageLockMode.ReadOnly, Drawing.PixelFormat.Format32bppRgb);
            try {
                var image = BitmapSource.Create(rect.Width, rect.Height, 96, 96, PixelFormats.Bgr32, null,
                                                bits.Scan0, bits.Stride * rect.Height, bits.Stride);
                image.Freeze();
                return image;
            } finally {
                source.UnlockBits(bits);
            }
        }

        // A clipboard bitmap may have its own DPI, palette, alpha and decoder lifetime.
        // Composite on white and detach pixel data before the asynchronous OCR pass.
        internal static BitmapSource Opaque(BitmapSource source) {
            int w = source.PixelWidth, h = source.PixelHeight;
            if ((long)w * h > 48000000)
                throw new InvalidDataException("图片过大，请先裁剪到 4800 万像素以内。");
            return Raster(w, h, dc => dc.DrawImage(source, new Rect(0, 0, w, h)));
        }
        internal static BitmapSource Raster(int width, int height, Action<DrawingContext> draw) {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen()) {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
                draw(dc);
            }
            var rendered = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            rendered.Render(visual);
            // The visual has an opaque base. Copying pixels drops the original decoder and metadata.
            var bytes = new byte[checked(width * height * 4)];
            rendered.CopyPixels(bytes, width * 4, 0);
            var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, bytes, width * 4);
            image.Freeze();
            return image;
        }
        internal static void Save(BitmapSource image, Window owner) {
            var picker = new Microsoft.Win32.SaveFileDialog {
                Filter = "PNG 图片|*.png",
                FileName = "OmniCopy-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png"
            };
            if (picker.ShowDialog(owner) != true)
                return;
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using (var stream = File.Create(picker.FileName)) png.Save(stream);
        }
    }

    // Pins are independent of the launcher. Minimizing the launcher must not hide them.
    internal sealed class PinnedPhoto {
        readonly BitmapSource source;
        readonly Window window;
        double scale;
        internal static void Open(BitmapSource bitmap, FontFamily font) {
            var pin = new PinnedPhoto(bitmap, font);
            pin.window.Show();
        }
        PinnedPhoto(BitmapSource bitmap, FontFamily font) {
            source = bitmap;
            var image = new Image { Source = bitmap, Stretch = Stretch.Uniform, Cursor = Cursors.SizeAll,
                                    ToolTip = "拖动移位  ·  滚轮缩放  ·  右键操作  ·  双击关闭" };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            window = new Window { Topmost = true,
                                  ShowInTaskbar = false,
                                  ShowActivated = false,
                                  WindowStyle = WindowStyle.None,
                                  ResizeMode = ResizeMode.NoResize,
                                  Background = Brushes.White,
                                  FontFamily = font,
                                  Title = "OmniCopy · 贴图",
                                  WindowStartupLocation = WindowStartupLocation.CenterScreen,
                                  Content = new Border { BorderBrush = Brushes.White,
                                                         BorderThickness = new Thickness(2), Child = image } };
            var menu = new ContextMenu { FontFamily = font, FontSize = 14 };
            Action<string, Action> command = (text, action) => {
                var item = new MenuItem { Header = text, Padding = new Thickness(11, 7, 11, 7) };
                item.Click += (s, e) => Run(action);
                menu.Items.Add(item);
            };
            command("复制图片    Ctrl + C", () => Clipboard.SetImage(source));
            command("保存 PNG   Ctrl + S", () => Photos.Save(source, window));
            command("恢复原始大小", () => Resize(1));
            command("切换半透明", () => window.Opacity = window.Opacity < 1 ? 1 : .55);
            command("关闭贴图    Esc", window.Close);
            image.ContextMenu = menu;
            image.MouseLeftButtonDown += (s, e) => {
                if (e.ClickCount > 1)
                    window.Close();
                else if (e.LeftButton == MouseButtonState.Pressed)
                    window.DragMove();
            };
            image.MouseWheel += (s, e) => Resize(scale * (e.Delta > 0 ? 1.15 : 1 / 1.15));
            window.KeyDown += (s, e) => {
                if (e.Key == Key.Escape)
                    window.Close();
                else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.C)
                    Run(() => Clipboard.SetImage(source));
                else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.S)
                    Run(() => Photos.Save(source, window));
            };
            Resize(1);
            window.Loaded += (s, e) => Resize(1);
        }
        void Run(Action action) {
            try {
                action();
            } catch (Exception ex) {
                MessageBox.Show(window, ex.Message, "OmniCopy");
            }
        }
        void Resize(double request) {
            var presentation = PresentationSource.FromVisual(window);
            double dpi = presentation == null ? 1 : presentation.CompositionTarget.TransformToDevice.M11;
            var work = SystemParameters.WorkArea;
            var fit =
                Math.Min((work.Width - 12) / source.PixelWidth, (work.Height - 12) / source.PixelHeight) * dpi;
            scale = Math.Min(fit, Math.Max(.05, Math.Min(request, 8)));
            window.Width = Math.Max(36, Math.Round(source.PixelWidth * scale / dpi) + 4);
            window.Height = Math.Max(28, Math.Round(source.PixelHeight * scale / dpi) + 4);
        }
    }
}

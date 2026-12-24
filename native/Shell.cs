using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;

namespace OmniCopy {
    // The visual tree is an embedded application resource, never supplied by a page or user document.
    internal abstract class Shell {
        internal readonly Grid Root;
        internal readonly Window Window;
        readonly DispatcherTimer notices = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.4) };
        protected bool closed;
        protected bool Animate {
            get { return SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast; }
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute,
                                                                          ref int value, int length);

        // Decode once per process. Only the decorative layer can be blurred.
        static readonly Lazy<BitmapImage> Prism = new Lazy<BitmapImage>(() => {
            using (var image = Assembly.GetExecutingAssembly().GetManifestResourceStream("OmniCopy.Prism")) {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = image;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
        });
        void Backdrop(IntPtr hwnd) {
            int round = 2;
            DwmSetWindowAttribute(hwnd, 33, ref round, 4);
            const int SystemBackdropType = 38;
            int acrylic = 3;
            if (SystemParameters.HighContrast ||
                DwmSetWindowAttribute(hwnd, SystemBackdropType, ref acrylic, 4) != 0)
                return;
            WindowChrome.GetWindowChrome(Window).GlassFrameThickness = new Thickness(-1);
            Window.Background = Brushes.Transparent;
            HwndSource.FromHwnd(hwnd).CompositionTarget.BackgroundColor = Colors.Transparent;
            Get<Grid>("Material").Background = Brushes.Transparent;
            Get<Image>("Artwork").Opacity = .78;
        }
        protected Shell(bool result) {
            var assembly = Assembly.GetExecutingAssembly().GetName().Name;
            Root = (Grid)Application.LoadComponent(
                new Uri("/" + assembly + ";component/Shell.xaml", UriKind.Relative));

            Get<Image>("Artwork").Source = Prism.Value;
            Get<Image>("Artwork").Visibility =
                SystemParameters.HighContrast ? Visibility.Hidden : Visibility.Visible;
            if (!result) {
                Get<Image>("FrostArt").Source = SystemParameters.HighContrast ? null : Prism.Value;
                var frost = Get<Grid>("Frost");
                frost.SizeChanged += (s, e) => frost.Clip = new RectangleGeometry(new Rect(e.NewSize), 26, 26);
            } else
                Get<Border>("Wash").Background = new SolidColorBrush(Color.FromArgb(148, 244, 250, 255));
            var family = new FontFamily(new Uri("pack://application:,,,/"),
                                        "/" + assembly + ";component/fonts/#MiSans Medium");
            TextElement.SetFontFamily(Root, family);
            TextElement.SetFontWeight(Root, FontWeights.Medium);
            Window = new Window { FontFamily = family,
                                  Title = result ? "OmniCopy · 框选结果" : "OmniCopy · 万能框选",
                                  WindowStyle = WindowStyle.None,
                                  ResizeMode = ResizeMode.CanMinimize,
                                  WindowStartupLocation = WindowStartupLocation.CenterScreen,
                                  Width = Math.Min(SystemParameters.WorkArea.Width, result ? 784 : 540),
                                  Height = Math.Min(SystemParameters.WorkArea.Height, result ? 632 : 466),
                                  Background = Brushes.AliceBlue,
                                  UseLayoutRounding = true };
            WindowChrome.SetWindowChrome(
                Window, new WindowChrome { CaptionHeight = 0, GlassFrameThickness = new Thickness(0),
                                           ResizeBorderThickness = new Thickness(0),
                                           CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            // Preserve the layout on small screens without raster-scaling the text.
            if (Window.Height < 458 || Window.Width < (result ? 610 : 460)) {
                Root.MinHeight = 458;
                Root.MinWidth = result ? 610 : 460;
                Window.Content =
                    new ScrollViewer { Content = Root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                                       HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
            } else
                Window.Content = Root;
            Window.SourceInitialized += (s, e) => { Backdrop(new WindowInteropHelper(Window).Handle); };
            Window.Closed += (s, e) => {
                closed = true;
                notices.Stop();
            };
            notices.Tick += (s, e) => {
                notices.Stop();
                Get<Border>("Toast").Visibility = Visibility.Collapsed;
            };
            Get<Grid>("Bar").MouseLeftButtonDown += (s, e) => {
                if (e.LeftButton == MouseButtonState.Pressed)
                    Window.DragMove();
            };
            Bind("Close", Window.Close);
            Bind("Minimize", () => Window.WindowState = WindowState.Minimized);
            Get<Grid>("Result").Visibility = result ? Visibility.Visible : Visibility.Collapsed;
            Get<Grid>("Home").Visibility = result ? Visibility.Collapsed : Visibility.Visible;
            if (Animate) {
                foreach (var name in new[] { "Browser", "Capture", "BatchOpen", "Install", "CopyPath",
                                             "CopyShot", "Copy", "Save", "Read" }) {
                    var button = Get<Button>(name);
                    var offset = new TranslateTransform();
                    button.RenderTransform = offset;
                    button.MouseEnter += (s, e) => Move(offset, -2, 155);
                    button.MouseLeave += (s, e) => Move(offset, 0, 180);
                    button.PreviewMouseLeftButtonDown += (s, e) => Move(offset, 1, 70);
                    button.PreviewMouseLeftButtonUp += (s, e) => Move(offset, button.IsMouseOver ? -2 : 0, 140);
                }
            }
        }
        internal T Get<T>(string name)
            where T : FrameworkElement {
            return (T)Root.FindName(name);
        }
        protected void Bind(string name, Action action) {
            Get<Button>(name).Click += (s, e) => {
                try {
                    action();
                } catch (Exception ex) {
                    Notify("未能完成操作。" + ex.Message);
                }
            };
        }
        protected void Notify(string message) {
            if (closed)
                return;
            Get<TextBlock>("Notice").Text = message;
            var toast = Get<Border>("Toast");
            toast.Visibility = Visibility.Visible;
            Reveal(toast);
            notices.Stop();
            notices.Start();
        }
        protected void Reveal(FrameworkElement target) {
            if (!Animate || !Window.IsVisible)
                return;
            target.BeginAnimation(UIElement.OpacityProperty,
                                  new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(165)));
            var offset = new TranslateTransform(0, 7);
            target.RenderTransform = offset;
            Move(offset, 0, 230);
        }
        static void Move(TranslateTransform offset, double y, int ms) {
            offset.BeginAnimation(TranslateTransform.YProperty,
                                  new DoubleAnimation(y, TimeSpan.FromMilliseconds(ms)) {
                                      EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                                  });
        }
    }

    internal sealed partial class Setup : Shell {
        const int PickerId = 0x3421;
        [DllImport("user32.dll")]
        static extern bool RegisterHotKey(IntPtr window, int id, uint mods, uint key);
        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr window, int id);
        bool picking, registered;
        IntPtr handle;
        internal Setup() : base(false) {
            Window.SourceInitialized += (s, e) => {
                handle = new WindowInteropHelper(Window).Handle;
                HwndSource.FromHwnd(handle).AddHook(OnMessage);
            };
            Window.Closing += (s, e) => ReleaseKey();
            Window.ContentRendered += (s, e) => Reveal(Get<Grid>("Intro"));
            Window.PreviewKeyDown += (s, e) => {
                if (Keyboard.Modifiers == ModifierKeys.Control && (e.Key == Key.O || e.Key == Key.V) &&
                    Get<Grid>("Home").IsVisible) {
                    e.Handled = true;
                    if (!e.IsRepeat)
                        Get<Button>(e.Key == Key.O ? "BatchOpen" : "Paste")
                            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    return;
                }
                if (e.Key == Key.Escape && Get<StackPanel>("InstallPane").IsVisible) {
                    OpenBrowser(false);
                    e.Handled = true;
                }
            };
            var key = Get<CheckBox>("Hotkey");
            if (Animate) {
                key.Click += (s, e) => {
                    var thumb = key.Template.FindName("Thumb", key) as FrameworkElement;
                    if (thumb == null)
                        return;
                    var transform = new TranslateTransform();
                    thumb.RenderTransform = transform;
                    transform.BeginAnimation(
                        TranslateTransform.XProperty,
                        new DoubleAnimation(registered ? -18 : 18, 0, TimeSpan.FromMilliseconds(175)) {
                            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                        });
                };
            }
            key.Checked += (s, e) => {
                registered = RegisterHotKey(handle, PickerId, 0x4003, 0x58);
                if (!registered) {
                    key.IsChecked = false;
                    Notify("快捷键已被占用，仍可点击「开始框选」。");
                } else
                    Notify("快捷键已开启。最小化窗口后也可用，关闭窗口即停用。");
            };
            key.Unchecked += (s, e) => ReleaseKey();
            Bind("Capture", StartCapture);
            Bind("BatchOpen", () => Batch.Open(Window, null));
            Bind("Paste", () => {
                if (Clipboard.ContainsFileDropList()) {
                    var paths = Clipboard.GetFileDropList();
                    var files = new string[paths.Count];
                    paths.CopyTo(files, 0);
                    Batch.Open(Window, files);
                    return;
                }
                var image = Clipboard.GetImage();
                if (image == null) {
                    Notify("剪贴板没有图片，请先复制图片或文件。");
                    return;
                }
                var result = new DesktopResult(Photos.Opaque(image));
                result.Window.Owner = Window;
                result.Window.ShowDialog();
                if (result.Pinned != null)
                    PinnedPhoto.Open(result.Pinned, Window.FontFamily);
            });
            Window.AllowDrop = true;
            var drop = Get<Border>("DropHere");
            Window.PreviewDragOver += (s, e) => {
                bool accept = !picking && e.Data.GetDataPresent(DataFormats.FileDrop);
                drop.Visibility = accept ? Visibility.Visible : Visibility.Collapsed;
                e.Effects = accept ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            Window.PreviewDragLeave += (s, e) => drop.Visibility = Visibility.Collapsed;
            Window.PreviewDrop += (s, e) => {
                drop.Visibility = Visibility.Collapsed;
                e.Handled = true;
                var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (!picking && paths != null && paths.Length != 0)
                    Window.Dispatcher.BeginInvoke(new Action(() => {
                        if (closed || picking || !Window.IsEnabled)
                            return;
                        try {
                            Batch.Open(Window, paths);
                        } catch (Exception ex) {
                            Notify(ex.Message);
                        }
                    }));
            };
            Bind("Browser", () => OpenBrowser(true));
            Bind("Back", () => OpenBrowser(false));
            Bind("Install", () => {
                InstallFrom(source);
                Refresh();
                Notify("已安装。请复制下方的浏览器地址，在地址栏中打开。");
            });
            Bind("Edge", () => Copy("edge://extensions/", "已复制 Edge 地址，粘贴到地址栏打开。"));
            Bind("Chrome", () => Copy("chrome://extensions/", "已复制 Chrome 地址，粘贴到地址栏打开。"));
            Bind("CopyPath", () => Copy(Program.Addon, "路径已复制。在加载扩展的文件夹窗口中粘贴。"));
            Bind("Folder", () => Open(Program.Addon));
            Bind("Tutorial", () => Open("https://foamfish01.github.io/OmniCopy/#demo"));
            Bind("Remove", () => {
                if (MessageBox.Show(Window, "注销助手并清理临时图片？扩展可在浏览器中单独移除。", "卸载助手",
                                    MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
                    return;
                Unregister();
                Refresh();
                if (!string.Equals(source, Program.Installed, StringComparison.OrdinalIgnoreCase))
                    File.Delete(Program.Installed);
                Notify("已注销助手。浏览器扩展和它的文件仍保留在原位置。");
            });
            Refresh();
        }
        static void Open(string address) {
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
        }
        void Copy(string value, string note) {
            Clipboard.SetText(value);
            Notify(note);
        }
        internal void OpenBrowser(bool show) {
            var home = Get<Grid>("Home");
            var install = Get<StackPanel>("InstallPane");
            Get<Image>("Artwork").Effect =
                show ? new System.Windows.Media.Effects.BlurEffect { Radius = 24 } : null;
            Get<Border>("Wash").Opacity = show ? .85 : 1;
            home.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            install.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            Get<TextBlock>("Credit").Visibility = install.Visibility;
            Get<Border>("Toast").Visibility = Visibility.Collapsed;
            if (show)
                Refresh();
            Reveal(show ? (FrameworkElement)install : home);
        }
        void Refresh() {
            bool installed = File.Exists(config) && File.Exists(Program.Installed);
            Get<TextBlock>("State").Text = installed ? "已安装 Windows 助手" : "安装 Windows 助手";
            Get<Button>("Install").Content = installed ? "更新 / 修复" : "安装助手";
            Get<Button>("Remove").IsEnabled = installed;
            Get<Button>("CopyPath").IsEnabled = Get<Button>("Folder").IsEnabled =
                File.Exists(Path.Combine(Program.Addon, "manifest.json"));
            Get<TextBlock>("BrowserHint").Text = installed ? "管理扩展" : "连接 Chrome 或 Edge";
        }
        void ReleaseKey() {
            if (registered)
                UnregisterHotKey(handle, PickerId);
            registered = false;
        }
        IntPtr OnMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled) {
            if (message == 0x0312 && wParam.ToInt32() == PickerId && registered && Window.IsEnabled) {
                handled = true;
                StartCapture();
            }
            return IntPtr.Zero;
        }
        async void StartCapture() {
            if (picking || closed)
                return;
            picking = true;
            bool minimized = Window.WindowState == WindowState.Minimized;
            Window.Hide();
            string error = null;
            BitmapSource pin = null;
            bool copied = false;
            try {
                await Task.Delay(45);
                if (closed)
                    return;
                AfterCapture action;
                BitmapSource pixels;
                using (var image = DesktopPicker.Take(out action)) {
                    if (image == null)
                        return;
                    pixels = Photos.FromBitmap(image);
                }
                if (action == AfterCapture.Copy) {
                    Clipboard.SetImage(pixels);
                    copied = true;
                } else if (action == AfterCapture.Pin)
                    pin = pixels;
                else {
                    var result = new DesktopResult(pixels);
                    result.Window.ShowDialog();
                    pin = result.Pinned;
                }
            } catch (Exception) {
                error = "框选未完成。请确认桌面可用，再试一个较小的区域。";
            } finally {
                picking = false;
                if (!closed) {
                    Window.WindowState =
                        (minimized || pin != null) ? WindowState.Minimized : WindowState.Normal;
                    Window.Show();
                    if (!minimized && pin == null)
                        Window.Activate();
                    if (pin != null)
                        PinnedPhoto.Open(pin, Window.FontFamily);
                    if (copied)
                        Notify("已复制截图");
                    if (error != null)
                        Notify(error);
                }
            }
        }
    }
}

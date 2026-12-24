using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OmniCopy {
    internal enum Tool {
        Mask,
        Crop,
        Box,
        Arrow,
        Light
    }

    // Keep all commands in coordinates of the original bitmap. Undo never stores a second screenshot.
    internal sealed class PhotoEdits {
        internal readonly BitmapSource Source;
        readonly List<Stroke> operations = new List<Stroke>();
        int applied;
        readonly SolidColorBrush highlight = new SolidColorBrush(Color.FromArgb(108, 255, 218, 15));
        readonly SolidColorBrush accent = new SolidColorBrush(Color.FromRgb(238, 55, 68));
        sealed class Stroke {
            internal Tool Kind;
            internal Point A, B;
            internal Rect Bounds;
            internal Rect[] Masks;
            internal Stroke(Tool kind, Point a, Point b) {
                Kind = kind;
                A = a;
                B = b;
                Bounds =
                    new Rect(new Point(Math.Floor(Math.Min(a.X, b.X)), Math.Floor(Math.Min(a.Y, b.Y))),
                             new Point(Math.Ceiling(Math.Max(a.X, b.X)), Math.Ceiling(Math.Max(a.Y, b.Y))));
            }
        }
        internal PhotoEdits(BitmapSource bitmap) {
            Source = bitmap;
        }
        internal bool CanUndo {
            get { return applied != 0; }
        }
        internal bool CanRedo {
            get { return applied < operations.Count; }
        }
        internal Rect Area {
            get {
                for (int i = applied - 1; i >= 0; i--)
                    if (operations[i].Kind == Tool.Crop)
                        return operations[i].Bounds;
                return new Rect(0, 0, Source.PixelWidth, Source.PixelHeight);
            }
        }
        internal void Undo() {
            if (CanUndo)
                applied--;
        }
        internal void Redo() {
            if (CanRedo)
                applied++;
        }
        internal Point Constrain(Point value) {
            var r = Area;
            return new Point(Math.Max(r.Left, Math.Min(r.Right, value.X)),
                             Math.Max(r.Top, Math.Min(r.Bottom, value.Y)));
        }
        internal bool Add(Tool kind, Point a, Point b) {
            var op = new Stroke(kind, Constrain(a), Constrain(b));
            if (kind == Tool.Arrow ? (op.A - op.B).Length < 3 : op.Bounds.Width < 2 || op.Bounds.Height < 2)
                return false;
            if (kind == Tool.Crop && op.Bounds == Area)
                return false;
            operations.RemoveRange(applied, operations.Count - applied);
            operations.Add(op);
            applied++;
            return true;
        }
        internal int MaskMatches(Reading reading, string query) {
            var matches = Redaction.Find(reading, query, Source.PixelWidth, Source.PixelHeight, Area);
            if (matches.Length == 0)
                return 0;
            operations.RemoveRange(applied, operations.Count - applied);
            operations.Add(
                new Stroke(Tool.Mask, matches[0].TopLeft, matches[0].BottomRight) { Masks = matches });
            applied++;
            return matches.Length;
        }
        void Paint(DrawingContext context, Stroke op) {
            double thickness =
                Math.Min(12, Math.Max(2.5, Math.Min(Source.PixelWidth, Source.PixelHeight) / 180.0));
            switch (op.Kind) {
            case Tool.Crop:
                break;
            case Tool.Mask:
                if (op.Masks == null)
                    context.DrawRectangle(Brushes.Black, null, op.Bounds);
                else
                    foreach (var mask in op.Masks)
                        context.DrawRectangle(Brushes.Black, null, mask);
                break;
            case Tool.Light:
                context.DrawRectangle(highlight, null, op.Bounds);
                break;
            case Tool.Box:
                context.DrawRectangle(null, new Pen(accent, thickness), op.Bounds);
                break;
            case Tool.Arrow:
                var axis = op.B - op.A;
                if (axis.Length < 1)
                    return;
                double head = Math.Min(axis.Length * .5, thickness * 4.8);
                axis.Normalize();
                var back = op.B - axis * head;
                var normal = new Vector(-axis.Y, axis.X) * head * .55;
                context.DrawLine(
                    new Pen(accent, Math.Min(thickness, head * .62)) { StartLineCap = PenLineCap.Round }, op.A,
                    back + axis * .6);
                var triangle = new StreamGeometry();
                using (var path = triangle.Open()) {
                    path.BeginFigure(op.B, true, true);
                    path.LineTo(back + normal, true, false);
                    path.LineTo(back - normal, true, false);
                }
                context.DrawGeometry(accent, null, triangle);
                break;
            }
        }
        internal void Draw(DrawingContext dc) {
            dc.PushClip(new RectangleGeometry(Area));
            dc.DrawImage(Source, new Rect(0, 0, Source.PixelWidth, Source.PixelHeight));
            for (int i = 0; i < applied; i++)
                Paint(dc, operations[i]);
            dc.Pop();
        }
        internal void Preview(DrawingContext dc, Tool tool, Point a, Point b, double zoom) {
            var op = new Stroke(tool, a, b);
            if (tool == Tool.Crop) {
                var outside = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(Area),
                                                   new RectangleGeometry(op.Bounds));
                dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(150, 0, 18, 40)), null, outside);
                dc.DrawRectangle(null, new Pen(Brushes.DeepSkyBlue, 1.75 / zoom), op.Bounds);
            } else
                Paint(dc, op);
        }
        internal BitmapSource Flatten() {
            var bounds = Area;
            return Photos.Raster((int)bounds.Width, (int)bounds.Height, dc => {
                dc.PushTransform(new TranslateTransform(-bounds.Left, -bounds.Top));
                Draw(dc);
                dc.Pop();
            });
        }
    }

    internal sealed class EditView : FrameworkElement {
        readonly PhotoEdits edits;
        internal Tool Current;
        Point start, end;
        internal event Action Changed;
        internal EditView(PhotoEdits edits) {
            this.edits = edits;
            Focusable = true;
        }
        Matrix Mapping {
            get {
                var rect = edits.Area;
                double zoom = Math.Max(.001, Math.Min(ActualWidth / rect.Width, ActualHeight / rect.Height));
                return new Matrix(zoom, 0, 0, zoom, (ActualWidth - rect.Width * zoom) / 2 - rect.Left * zoom,
                                  (ActualHeight - rect.Height * zoom) / 2 - rect.Top * zoom);
            }
        }
        Point ToPixel(MouseEventArgs e) {
            var matrix = Mapping;
            matrix.Invert();
            return matrix.Transform(e.GetPosition(this));
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) {
            start = end = ToPixel(e);
            if (!edits.Area.Contains(start))
                return;
            Focus();
            CaptureMouse();
            e.Handled = true;
        }
        protected override void OnMouseMove(MouseEventArgs e) {
            if (!IsMouseCaptured)
                return;
            end = edits.Constrain(ToPixel(e));
            InvalidateVisual();
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) {
            if (!IsMouseCaptured)
                return;
            end = edits.Constrain(ToPixel(e));
            ReleaseMouseCapture();
            if (edits.Add(Current, start, end) && Changed != null)
                Changed();
            InvalidateVisual();
        }
        protected override void OnLostMouseCapture(MouseEventArgs e) {
            base.OnLostMouseCapture(e);
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc) {
            dc.PushTransform(new MatrixTransform(Mapping));
            edits.Draw(dc);
            if (IsMouseCaptured)
                edits.Preview(dc, Current, start, end, Mapping.M11);
            dc.Pop();
        }
    }

    internal sealed class Markup {
        internal readonly Window Window;
        internal readonly Grid Root;
        internal readonly PhotoEdits Edits;
        internal BitmapSource Result { get; private set; }
        readonly EditView view;
        Reading reading;
        T Find<T>(string name)
            where T : FrameworkElement {
            return (T)Root.FindName(name);
        }
        internal Markup(Window owner, BitmapSource input, Reading recognized = null) {
            reading = recognized;
            Edits = new PhotoEdits(input);
            var assembly = Assembly.GetExecutingAssembly().GetName().Name;
            Root = (Grid)Application.LoadComponent(
                new Uri("/" + assembly + ";component/Markup.xaml", UriKind.Relative));
            Window = new Window { WindowStartupLocation = WindowStartupLocation.CenterOwner,
                                  Title = "OmniCopy · 裁剪与标注",
                                  FontFamily = owner.FontFamily,
                                  UseLayoutRounding = true,
                                  MinWidth = 500,
                                  MinHeight = 350,
                                  Width = Math.Min(946, SystemParameters.WorkArea.Width),
                                  Height = Math.Min(656, SystemParameters.WorkArea.Height),
                                  Content = Root };
            if (owner.IsVisible)
                Window.Owner = owner;
            view = new EditView(Edits);
            Find<Grid>("Board").Children.Add(view);
            view.Changed += Refresh;
            foreach (Tool item in Enum.GetValues(typeof(Tool))) {
                var control = Find<RadioButton>(item.ToString());
                control.Checked += (s, e) => {
                    view.Current = item;
                    Refresh();
                };
            }
            Find<Button>("Undo").Click += (s, e) => {
                Edits.Undo();
                Refresh();
            };
            Find<Button>("Redo").Click += (s, e) => {
                Edits.Redo();
                Refresh();
            };
            var search = Find<DockPanel>("SearchBar");
            var query = Find<TextBox>("Query");
            query.TextChanged += (s, e) => Find<TextBlock>("Placeholder").Visibility =
                query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Find<Button>("FindMask").Click += (s, e) => ToggleSearch(!search.IsVisible);
            Find<Button>("Submit").Click += (s, e) => Search();
            Window.PreviewKeyDown += (s, e) => {
                if (e.Key == Key.Escape && view.IsMouseCaptured) {
                    view.ReleaseMouseCapture();
                    e.Handled = true;
                } else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control &&
                           !view.IsMouseCaptured) {
                    ToggleSearch(true);
                    e.Handled = true;
                } else if (e.Key == Key.Escape && search.IsVisible) {
                    ToggleSearch(false);
                    e.Handled = true;
                } else if (e.Key == Key.Enter && query.IsKeyboardFocusWithin) {
                    if (!e.IsRepeat)
                        Search();
                    e.Handled = true;
                } else if (Keyboard.Modifiers == ModifierKeys.Control && !view.IsMouseCaptured &&
                           (e.Key == Key.Z || e.Key == Key.Y)) {
                    if (e.Key == Key.Z)
                        Edits.Undo();
                    else
                        Edits.Redo();
                    Refresh();
                    e.Handled = true;
                }
            };
            Find<Button>("Done").Click += (s, e) => {
                try {
                    Result = Edits.Flatten();
                    Window.DialogResult = true;
                } catch (Exception ex) {
                    MessageBox.Show(Window, "未能生成图片。" + ex.Message, "OmniCopy");
                }
            };
            Refresh();
        }
        void ToggleSearch(bool open) {
            Find<DockPanel>("SearchBar").Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (open) {
                Find<TextBox>("Query").Focus();
                Find<TextBlock>("Hint").Text = "按整词遮挡，识别可能遗漏。请检查后再分享。";
            } else {
                view.Focus();
                Refresh();
            }
        }
        async void Search() {
            var submit = Find<Button>("Submit");
            var query = Find<TextBox>("Query");
            var hint = Find<TextBlock>("Hint");
            if (!submit.IsEnabled || view.IsMouseCaptured)
                return;
            submit.IsEnabled = false;
            var term = query.Text;
            try {
                if (reading == null || reading.Lines == null) {
                    hint.Text = "正在本机识别图片…";
                    reading = await Task.Run(() => Recognition.ReadDesktop(Edits.Source, ""));
                }
                if (!Window.IsVisible || !query.IsVisible || query.Text != term || view.IsMouseCaptured)
                    return;
                int count = Edits.MaskMatches(reading, term);
                Refresh();
                hint.Text = count == 0 ? "未发现匹配项，请检查图片并手动遮挡。"
                                       : "已遮挡 " + count + " 处，可能有遗漏。请核对后再分享。";
            } catch (Exception) {
                hint.Text = "查找失败，可直接拖动鼠标遮挡。";
            } finally {
                submit.IsEnabled = true;
            }
        }
        internal void Refresh() {
            Find<Button>("Undo").IsEnabled = Find<Button>("Done").IsEnabled = Edits.CanUndo;
            Find<Button>("Redo").IsEnabled = Edits.CanRedo;
            Find<TextBlock>("Hint").Text =
                new[] { "拖出纯黑色块，遮住敏感信息", "拖出需要保留的部分", "用红框圈出重点",
                        "从起点拖向要指示的位置", "拖动标记重点内容" }[(int)view.Current];
            Find<TextBlock>("Size").Text =
                Edits.Area.Width + " × " + Edits.Area.Height + " px    ·    应用后会替换本次识别与校对结果";
            view.InvalidateVisual();
        }
    }
}

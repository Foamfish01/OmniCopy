using System;
using System.Data;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bitmap = System.Drawing.Bitmap;

namespace OmniCopy {
    internal sealed class DesktopResult : Shell {
        BitmapSource image;
        Reading recognized;
        internal BitmapSource Pinned { get; private set; }
        int generation;
        readonly TextBox editor;
        readonly DataGrid grid;
        DataTable table;
        bool showTable, zoomed;
        string summary;

        internal DesktopResult(Bitmap source) : this(Photos.FromBitmap(source)) {}
        internal DesktopResult(BitmapSource source) : base(true) {
            image = source;
            Get<StackPanel>("PhotoTools").Visibility = Visibility.Visible;
            Window.SizeChanged += (s, e) => Get<TextBlock>("Subtitle").Visibility =
                Window.ActualWidth < 680 ? Visibility.Collapsed : Visibility.Visible;
            Bind("Pin", () => {
                Pinned = image;
                Window.Close();
            });
            Bind("EditPhoto", () => {
                var tool = new Markup(Window, image, recognized);
                if (tool.Window.ShowDialog() != true || tool.Result == null)
                    return;
                ReplaceImage(tool.Result);
                ReadImage();
            });
            Get<Image>("Shot").Source = image;
            UpdateSubtitle();
            editor = Get<TextBox>("Editor");
            grid = Get<DataGrid>("Cells");
            grid.AutoGeneratingColumn += (s, e) => {
                var col = e.Column as DataGridTextColumn;
                if (col == null)
                    return;
                col.Width =
                    new DataGridLength(Math.Max(95, Math.Floor((Window.Width - 72) / table.Columns.Count)));
                var style = new Style(typeof(TextBlock));
                style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(10, 0, 6, 0)));
                style.Setters.Add(
                    new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
                style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
                col.ElementStyle = style;
            };
            Window.DpiChanged += (s, e) => {
                if (zoomed)
                    Window.Dispatcher.BeginInvoke(new Action(() => {
                        if (!closed && zoomed)
                            Zoom(true);
                    }));
            };
            Get<Image>("Shot").MouseLeftButtonUp += (s, e) => Zoom(!zoomed);
            Window.KeyDown += (s, e) => {
                if (e.Key == Key.Escape && !e.Handled) {
                    if (zoomed)
                        Zoom(false);
                    else
                        Window.Close();
                    e.Handled = true;
                }
            };
            Window.PreviewKeyDown += (s, e) => {
                if (e.IsRepeat || e.Handled)
                    return;
                var mods = Keyboard.Modifiers;
                string command = null;
                if (mods == ModifierKeys.Control && e.Key == Key.S)
                    command = "Save";
                if (mods == ModifierKeys.Control && e.Key == Key.E)
                    command = "EditPhoto";
                if (mods == ModifierKeys.Control && e.Key == Key.P)
                    command = "Pin";
                if (mods == ModifierKeys.Control && e.Key == Key.Enter)
                    command = "Copy";
                if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.C)
                    command = "CopyShot";
                if (command == null)
                    return;
                var button = Get<Button>(command);
                if (!button.IsEnabled)
                    return;
                e.Handled = true;
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            Bind("Export", () => {
                if (!showTable && string.IsNullOrWhiteSpace(editor.Text)) {
                    Notify("没有可导出的内容。");
                    return;
                }
                string suffix = showTable ? "xlsx" : "txt";
                var picker = new Microsoft.Win32.SaveFileDialog {
                    Filter = showTable ? "Excel 工作簿|*.xlsx|CSV 表格|*.csv" : "文本文档|*.txt",
                    FileName = "OmniCopy-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "." + suffix
                };
                if (picker.ShowDialog(Window) != true)
                    return;
                if (showTable && !string.Equals(Path.GetExtension(picker.FileName), ".csv",
                                                StringComparison.OrdinalIgnoreCase))
                    Workbook.Save(picker.FileName, TableRows());
                else
                    File.WriteAllText(picker.FileName, CopyValue(showTable),
                                      new System.Text.UTF8Encoding(true));
                Notify(showTable ? "表格已导出" : "文字已导出");
            });
            Bind("CopyShot", () => {
                Clipboard.SetImage(image);
                Notify("截图已复制");
            });
            Bind("Save", () => Photos.Save(image, Window));
            Bind("Read", ReadImage);
            Bind("TextView", () => SwitchMode(false));
            Bind("TableView", () => SwitchMode(true));
            Bind("Copy", () => {
                var value = CopyValue();
                if (string.IsNullOrWhiteSpace(value)) {
                    Notify("请先识别或输入文字。");
                    return;
                }
                Clipboard.SetText(value);
                Notify(showTable ? "已复制，可粘贴到 Excel" : "文字已复制");
            });
            Window.ContentRendered += (s, e) => {
                if (generation == 0)
                    ReadImage();
            };
        }
        internal void ReplaceImage(BitmapSource edited) {
            // A previous read may finish after a mask is applied. Never let its text
            // (including the text editor's undo history) reappear in the active result.
            generation++;
            recognized = null;
            image = edited;
            Get<Image>("Shot").Source = image;
            grid.CancelEdit();
            grid.ItemsSource = null;
            table = null;
            editor.IsUndoEnabled = false;
            editor.Clear();
            editor.IsUndoEnabled = true;
            summary = null;
            Get<Button>("TableView").Visibility = Visibility.Collapsed;
            Get<Button>("Read").IsEnabled = true;
            Zoom(false);
            SwitchMode(false);
        }
        internal void Zoom(bool full) {
            zoomed = full;
            var viewer = Get<ScrollViewer>("Viewport");
            var photo = Get<Image>("Shot");
            var presentation = PresentationSource.FromVisual(photo);
            var scale =
                presentation == null ? Matrix.Identity : presentation.CompositionTarget.TransformToDevice;
            photo.Width = full ? image.PixelWidth / scale.M11 : double.NaN;
            photo.Height = full ? image.PixelHeight / scale.M22 : double.NaN;
            photo.ToolTip = full ? "单击或按 Esc 返回识别结果" : "单击查看原始像素，再次单击还原";
            viewer.HorizontalScrollBarVisibility = viewer.VerticalScrollBarVisibility =
                full ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            Grid.SetRowSpan(Get<Border>("Frame"), full ? 3 : 1);
            Get<DockPanel>("Modes").Visibility = Get<Border>("Fields").Visibility =
                full ? Visibility.Collapsed : Visibility.Visible;
            UpdateSubtitle();
        }
        void UpdateSubtitle() {
            Get<TextBlock>("Subtitle").Text =
                zoomed ? "原始像素  ·  单击返回"
                       : summary ?? (image.PixelWidth + " × " + image.PixelHeight + " px");
        }
        internal IEnumerable<string[]> TableRows() {
            grid.CommitEdit(DataGridEditingUnit.Cell, true);
            grid.CommitEdit(DataGridEditingUnit.Row, true);
            return table.Rows.Cast<DataRow>().Select(
                row => row.ItemArray.Select(v => Convert.ToString(v)).ToArray());
        }
        internal string CopyValue(bool csv = false) {
            if (!showTable)
                return editor.Text;
            return string.Join("\r\n", TableRows().Select(row => string.Join(csv ? "," : "\t", row.Select(v => {
                string value = Routing.Cell(v);
                return csv ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
            }))));
        }
        void SwitchMode(bool rows) {
            showTable = rows;
            editor.Visibility = rows ? Visibility.Collapsed : Visibility.Visible;
            grid.Visibility = rows ? Visibility.Visible : Visibility.Collapsed;
            Get<Button>("Export").Content = rows ? "导出表格" : "导出 TXT";
            Get<Button>("Copy").Content = rows ? "复制表格" : "复制文字";
            foreach (string name in new[] { "TextView", "TableView" }) {
                bool chosen = (name == "TableView") == rows;
                var button = Get<Button>(name);
                button.Background = (Brush)Root.Resources[chosen ? "Action" : "Ice"];
                button.Foreground = chosen ? Brushes.White : (Brush)Root.Resources["Ink"];
            }
            Reveal(rows ? (FrameworkElement)grid : editor);
        }
        internal void Apply(Reading result) {
            recognized = result;
            editor.Text = result.Text.Replace("\n", "\r\n");
            table = null;
            if (result.Rows != null) {
                table = new DataTable();
                for (int i = 0; i < result.Rows[0].Length; i++)
                    table.Columns.Add("列 " + (i + 1));
                foreach (var row in result.Rows)
                    table.Rows.Add(row);
            }
            grid.ItemsSource = table == null ? null : table.DefaultView;
            Get<Button>("TableView").Visibility = table == null ? Visibility.Collapsed : Visibility.Visible;
            SwitchMode(table != null);
            summary = table != null ? "识别表格  ·  双击校对" : "本机识别  ·  可直接编辑";
            UpdateSubtitle();
            if (editor.Text.Length == 0)
                Notify("未识别到文字。可切换语言后再试。");
        }
        async void ReadImage() {
            var read = Get<Button>("Read");
            if (!read.IsEnabled || closed)
                return;
            int current = ++generation;
            var input = image;
            var language = Get<ComboBox>("Language");
            string code = new[] { "", "zh", "en" }[language.SelectedIndex];
            read.IsEnabled = language.IsEnabled = Get<Button>("Export").IsEnabled =
                Get<Button>("Copy").IsEnabled = false;
            grid.IsReadOnly = editor.IsReadOnly = true;
            read.Content = "识别中…";
            try {
                var result = await Task.Run(() => Recognition.ReadDesktop(input, code));
                if (!closed && generation == current)
                    Apply(result);
            } catch (NotSupportedException ex) {
                if (generation == current)
                    Notify(ex.Message);
            } catch (Exception) {
                if (generation == current)
                    Notify("识别失败，请检查 Windows OCR 语言组件或缩小选区。");
            } finally {
                if (!closed && generation == current) {
                    read.Content = "重新识别";
                    read.IsEnabled = language.IsEnabled = Get<Button>("Export").IsEnabled =
                        Get<Button>("Copy").IsEnabled = true;
                    grid.IsReadOnly = editor.IsReadOnly = false;
                }
            }
        }
    }
}

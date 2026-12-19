using System;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bitmap = System.Drawing.Bitmap;
using Drawing = System.Drawing.Imaging;

namespace OmniCopy {
    internal sealed class DesktopResult : Shell {
        readonly BitmapSource image;
        readonly TextBox editor;
        readonly DataGrid grid;
        DataTable table;
        bool showTable;

        internal DesktopResult(Bitmap source) : base(true) {
            var rect = new System.Drawing.Rectangle(0, 0, source.Width, source.Height);
            var bits =
                source.LockBits(rect, Drawing.ImageLockMode.ReadOnly, Drawing.PixelFormat.Format32bppRgb);
            try {
                image = BitmapSource.Create(rect.Width, rect.Height, 96, 96, PixelFormats.Bgr32, null,
                                            bits.Scan0, bits.Stride * rect.Height, bits.Stride);
                image.Freeze();
            } finally {
                source.UnlockBits(bits);
            }

            Get<Image>("Shot").Source = image;
            Get<TextBlock>("Subtitle").Text = image.PixelWidth + " × " + image.PixelHeight + " px";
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
            Window.KeyDown += (s, e) => {
                if (e.Key == Key.Escape && !e.Handled)
                    Window.Close();
            };
            Bind("CopyShot", () => {
                Clipboard.SetImage(image);
                Notify("截图已复制");
            });
            Bind("Save", () => {
                var picker = new Microsoft.Win32.SaveFileDialog {
                    Filter = "PNG 图片|*.png",
                    FileName = "OmniCopy-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png"
                };
                if (picker.ShowDialog(Window) != true)
                    return;
                using (var stream = File.Create(picker.FileName)) Encode(stream);
                Notify("图片已保存");
            });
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
            Window.ContentRendered += (s, e) => ReadImage();
        }
        void Encode(Stream output) {
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            png.Save(output);
        }
        internal string CopyValue() {
            if (!showTable)
                return editor.Text;
            grid.CommitEdit(DataGridEditingUnit.Cell, true);
            grid.CommitEdit(DataGridEditingUnit.Row, true);
            return string.Join(
                "\r\n",
                table.Rows.Cast<DataRow>().Select(
                    row => string.Join("\t", row.ItemArray.Select(v => Routing.Cell(Convert.ToString(v))))));
        }
        void SwitchMode(bool rows) {
            showTable = rows;
            editor.Visibility = rows ? Visibility.Collapsed : Visibility.Visible;
            grid.Visibility = rows ? Visibility.Visible : Visibility.Collapsed;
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
            if (table != null)
                Get<TextBlock>("Subtitle").Text = "识别表格  ·  双击单元格校对";
            else
                Get<TextBlock>("Subtitle").Text = "本机识别  ·  可直接编辑";
            if (editor.Text.Length == 0)
                Notify("未识别到文字。可切换语言后再试。");
        }
        async void ReadImage() {
            var read = Get<Button>("Read");
            if (!read.IsEnabled || closed)
                return;
            var language = Get<ComboBox>("Language");
            string code = new[] { "", "zh", "en" }[language.SelectedIndex];
            read.IsEnabled = language.IsEnabled = Get<Button>("Copy").IsEnabled = false;
            grid.IsReadOnly = editor.IsReadOnly = true;
            read.Content = "识别中…";
            try {
                var result = await Task.Run(() => {
                    using (var data = new MemoryStream()) {
                        Encode(data);
                        return Recognition.Analyze(data.ToArray(), code);
                    }
                });
                if (!closed)
                    Apply(result);
            } catch (NotSupportedException ex) {
                Notify(ex.Message);
            } catch (Exception) {
                Notify("识别失败，请检查 Windows OCR 语言组件或缩小选区。");
            } finally {
                if (!closed) {
                    read.Content = "重新识别";
                    read.IsEnabled = language.IsEnabled = Get<Button>("Copy").IsEnabled = true;
                    grid.IsReadOnly = editor.IsReadOnly = false;
                }
            }
        }
    }
}

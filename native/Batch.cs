using System;
using System.Collections.ObjectModel;
using System.Data;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using Microsoft.Win32;

namespace OmniCopy {
    internal static class Batch {
        internal static string[] Choose(Window owner) {
            var picker = new OpenFileDialog { Title = "选择要识别的图片和 PDF",
                                              Filter = "图片和 PDF|" + BatchFile.Pattern, Multiselect = true,
                                              CheckFileExists = true };
            return picker.ShowDialog(owner) == true ? picker.FileNames : null;
        }
        internal static void Open(Window owner, string[] paths) {
            if (paths == null || paths.Length == 0)
                paths = Choose(owner);
            if (paths == null || paths.Length == 0)
                return;
            var batch = new BatchWindow();
            batch.Window.Owner = owner;
            batch.Window.Loaded += (s, e) => batch.Add(paths);
            batch.Window.ShowDialog();
        }
    }

    internal sealed class BatchWindow : Shell {
        readonly Grid panel;
        readonly ListBox queue;
        readonly TextBox editor;
        readonly TextBox search;
        readonly DataGrid cells;
        readonly Image picture;
        readonly ObservableCollection<BatchPage> pages = new ObservableCollection<BatchPage>();
        readonly SemaphoreSlim previews = new SemaphoreSlim(1);
        BatchPage selected, working;
        BitmapSource activeImage;
        DataTable table;
        CancellationTokenSource job;
        string language = "";
        int previewVersion;
        bool loading, writing, zoomed;

        internal BatchWindow() : base(true) {
            var name = Assembly.GetExecutingAssembly().GetName().Name;
            panel = (Grid)Application.LoadComponent(
                new Uri("/" + name + ";component/Batch.xaml", UriKind.Relative));
            var previous = Get<Grid>("Result");
            previous.Visibility = Visibility.Collapsed;
            Grid.SetRow(panel, 1);
            ((Grid)previous.Parent).Children.Add(panel);
            Panel.SetZIndex(Get<Border>("Toast"), 1);
            Get<TextBlock>("Subtitle").Text = "批量识别";
            Window.Title = "OmniCopy · 批量识别";
            var area = SystemParameters.WorkArea;
            Window.Width = Math.Min(1090, area.Width);
            Window.Height = Math.Min(686, area.Height);
            Window.MinWidth = Math.Min(864, area.Width);
            Window.MinHeight = Math.Min(506, area.Height);
            Window.ResizeMode = ResizeMode.CanResize;
            WindowChrome.GetWindowChrome(Window).ResizeBorderThickness = new Thickness(5);
            if (area.Width < 864 || area.Height < 506) {
                Root.MinWidth = 864;
                Root.MinHeight = 506;
                if (Window.Content == Root) {
                    Window.Content = null;
                    Window.Content =
                        new ScrollViewer { Content = Root,
                                           HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                                           VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                }
            }
            queue = Find<ListBox>("Queue");
            editor = Find<TextBox>("Editor");
            search = Find<TextBox>("Search");
            cells = Find<DataGrid>("Cells");
            picture = Find<Image>("Picture");
            queue.ItemsSource = pages;
            queue.SelectionChanged += (s, e) => Select(queue.SelectedItem as BatchPage);
            editor.TextChanged += (s, e) => {
                if (loading || selected == null || editor.IsReadOnly)
                    return;
                selected.Text = editor.Text;
                Edited();
            };
            cells.CellEditEnding += (s, e) => {
                if (e.EditAction == DataGridEditAction.Commit)
                    Edited();
            };
            cells.CopyingRowClipboardContent += (s, e) => {
                for (int i = 0; i < e.ClipboardRowContent.Count; i++) {
                    var cell = e.ClipboardRowContent[i];
                    e.ClipboardRowContent[i] = new DataGridClipboardCellContent(
                        cell.Item, cell.Column, Routing.Cell(Convert.ToString(cell.Content)));
                }
            };
            cells.AutoGeneratingColumn += (s, e) => {
                var column = e.Column as DataGridTextColumn;
                if (column == null)
                    return;
                column.Width = CellWidth();
                var style = new Style(typeof(TextBlock));
                style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(8, 0, 8, 0)));
                style.Setters.Add(
                    new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
                style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
                column.ElementStyle = style;
            };
            cells.SizeChanged += (s, e) => {
                if (!e.WidthChanged || table == null)
                    return;
                var width = CellWidth();
                foreach (var column in cells.Columns)
                    column.Width = width;
            };
            Button("Text").Click += (s, e) => ChangeView(false);
            Button("Table").Click += (s, e) => ChangeView(true);
            Button("Zoom").Click += (s, e) => Zoom(!zoomed);
            picture.MouseLeftButtonUp += (s, e) => Zoom(!zoomed);
            Button("Add").Click += (s, e) => Add(Batch.Choose(Window));
            Button("Remove").Click += (s, e) => Remove();
            Button("Up").Click += (s, e) => Reorder(-1);
            Button("Down").Click += (s, e) => Reorder(1);
            Button("Next").Click += (s, e) => FindNext();
            search.TextChanged += (s, e) => Find<TextBlock>("Placeholder").Visibility =
                search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            search.KeyDown += (s, e) => {
                if (e.Key == Key.Enter) {
                    e.Handled = true;
                    FindNext();
                }
                if (e.Key == Key.Escape) {
                    e.Handled = true;
                    search.Clear();
                }
            };
            Button("Retry").Click += (s, e) => Start(null, selected);
            Button("Run").Click += (s, e) => {
                if (job == null)
                    Start(null, null);
                else {
                    job.Cancel();
                    Refresh();
                }
            };
            Button("CopyOne").Click += (s, e) => Copy(false);
            Button("CopyAll").Click += (s, e) => Copy(true);
            Button("SaveAll").Click += (s, e) => Save();
            var choose = Button("Language");
            choose.Click += (s, e) => {
                choose.ContextMenu.PlacementTarget = choose;
                choose.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                choose.ContextMenu.IsOpen = true;
            };
            foreach (MenuItem item in choose.ContextMenu.Items) {
                item.Click += (s, e) => {
                    language = (string)item.Tag;
                    choose.Content = item.Header + " ▾";
                };
            }
            Window.AllowDrop = true;
            Window.PreviewDragOver += (s, e) => {
                if (!e.Data.GetDataPresent(DataFormats.FileDrop))
                    return;
                e.Effects = job == null && !writing ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            Window.PreviewDrop += (s, e) => {
                if (!e.Data.GetDataPresent(DataFormats.FileDrop))
                    return;
                e.Handled = true;
                Add(e.Data.GetData(DataFormats.FileDrop) as string[]);
            };
            Window.PreviewKeyDown += Shortcuts;
            Window.Closing += (s, e) => {
                Commit();
                if (writing || (pages.Any(p => p.Edited) && !Confirm("还有未导出的校对内容，确定关闭吗？"))) {
                    e.Cancel = true;
                    return;
                }
                if (job != null)
                    job.Cancel();
                previewVersion++;
                picture.Source = null;
            };
            ShowResult();
            Refresh();
        }
        T Find<T>(string name)
            where T : FrameworkElement {
            return (T)panel.FindName(name);
        }
        Button Button(string name) {
            return Find<Button>(name);
        }
        DataGridLength CellWidth() {
            double width = cells.ActualWidth > 0 ? cells.ActualWidth : (Window.Width - 254) * 1.1 / 2.1 - 26;
            return new DataGridLength(Math.Max(96, Math.Floor((width - 17) / table.Columns.Count)));
        }
        bool Confirm(string message) {
            return MessageBox.Show(Window, message, "批量识别", MessageBoxButton.OKCancel,
                                   MessageBoxImage.Question, MessageBoxResult.Cancel) == MessageBoxResult.OK;
        }
        void Shortcuts(object sender, KeyEventArgs e) {
            if (e.Handled || e.IsRepeat)
                return;
            if (e.Key == Key.Escape && zoomed) {
                Zoom(false);
                e.Handled = true;
                return;
            }
            if (Keyboard.Modifiers == ModifierKeys.Alt && (e.SystemKey == Key.Up || e.SystemKey == Key.Down)) {
                Reorder(e.SystemKey == Key.Up ? -1 : 1);
                e.Handled = true;
                return;
            }
            if (Keyboard.Modifiers != ModifierKeys.Control)
                return;
            if (e.Key == Key.F) {
                e.Handled = true;
                search.Focus();
                search.SelectAll();
                return;
            }
            if (e.Key == Key.PageUp || e.Key == Key.PageDown) {
                int next = queue.SelectedIndex + (e.Key == Key.PageUp ? -1 : 1);
                if (next >= 0 && next < pages.Count) {
                    queue.SelectedIndex = next;
                    queue.ScrollIntoView(queue.SelectedItem);
                }
                e.Handled = true;
                return;
            }
            string action = e.Key == Key.S       ? "SaveAll"
                            : e.Key == Key.Enter ? "CopyAll"
                            : e.Key == Key.O     ? "Add"
                                                 : null;
            if (action == null || !Button(action).IsEnabled)
                return;
            e.Handled = true;
            Button(action).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        }

        // Work is serialized. Pausing finishes the current page, leaving every other
        // queued page and every user correction available for the next run.
        internal void Add(string[] files) {
            if (files == null || files.Length == 0 || job != null || writing || closed)
                return;
            var paths = files.Except(pages.Select(p => p.Path), StringComparer.OrdinalIgnoreCase).ToArray();
            if (paths.Length == 0) {
                Notify("这些文件已在队列中。");
                return;
            }
            if (paths.Length + pages.Count > BatchFile.MaxPages) {
                Notify("每批最多 100 页，请分批识别。");
                return;
            }
            Start(paths, null);
        }
        async void Start(string[] paths, BatchPage single) {
            if (job != null || writing || closed)
                return;
            Commit();
            bool rerun = paths == null && single == null && !pages.Any(p => p.Pending);
            var targets = single == null ? pages.ToArray() : new[] { single };
            if (targets.Any(p => p.Edited && (rerun || single != null || p.Pending)) &&
                !Confirm("重新识别将替换校对内容，是否继续？"))
                return;
            var stop = new CancellationTokenSource();
            job = stop;
            Refresh();
            BatchFile input = null;
            try {
                if (paths != null) {
                    int available = BatchFile.MaxPages - pages.Count;
                    var pending = await Task.Run(() => BatchFile.Plan(paths, available, stop.Token));
                    if (closed)
                        return;
                    foreach (var page in pending)
                        pages.Add(page);
                    targets = pages.Where(p => p.Pending).ToArray();
                } else if (!rerun && single == null)
                    targets = pages.Where(p => p.Pending).ToArray();
                foreach (var target in targets.Where(p => p.Stamp != 0)) {
                    target.Waiting = true;
                    target.SetStatus("待识别");
                }
                if (selected != null && selected.Waiting)
                    ShowResult();
                foreach (var page in targets) {
                    if (closed || stop.IsCancellationRequested)
                        break;
                    if (page.Stamp == 0)
                        continue;
                    working = page;
                    if (selected == null && pages.Count > 0)
                        queue.SelectedIndex = 0;
                    page.SetStatus("识别中…");
                    if (selected == page)
                        ShowResult();
                    Refresh();
                    try {
                        var bitmap = await Task.Run(() => {
                            if (input == null || input.Path != page.Path) {
                                if (input != null)
                                    input.Dispose();
                                input = null;
                                input = new BatchFile(page.Path);
                            }
                            return input.Render(page);
                        });
                        if (closed)
                            return;
                        activeImage = bitmap;
                        if (selected == page)
                            SetPreview(bitmap, null);
                        var result = await Task.Run(() => Recognition.ReadDesktop(bitmap, language));
                        if (closed)
                            return;
                        page.Apply(result);
                    } catch (Exception ex) {
                        page.Fail(BatchFile.Reason(ex, page.Path));
                        if (!closed && page == selected && picture.Source == null)
                            SetPreview(null, page.Error);
                    }
                    activeImage = null;
                    working = null;
                    if (!closed && selected == page)
                        ShowResult();
                    Refresh();
                }
            } catch (OperationCanceledException) {
                if (!closed)
                    Notify("已暂停添加文件。");
            } catch (Exception ex) {
                if (!closed)
                    Notify("无法完成批量识别。" + ex.Message);
            } finally {
                if (input != null)
                    input.Dispose();
                job = null;
                working = null;
                activeImage = null;
                stop.Dispose();
                if (!closed) {
                    if (selected == null && pages.Count > 0)
                        queue.SelectedIndex = 0;
                    else if (selected != null && selected.Pending)
                        ShowResult();
                    Refresh();
                }
            }
        }
        void Refresh() {
            if (closed)
                return;
            bool idle = job == null && !writing;
            int failed = pages.Count(p => p.Error != null);
            int pending = pages.Count(p => p.Pending);
            int results = pages.Count(p => p.Text != null);
            int done = pages.Count - pending;
            var bar = Find<ProgressBar>("Progress");
            bar.Maximum = Math.Max(1, pages.Count);
            bar.Value = done;
            Find<TextBlock>("Count").Text = "共 " + pages.Count + " 页";
            string state = job != null ? "正在识别" : pending > 0 ? "已暂停" : "处理完成";
            string progress = state + "    " + done + " / " + pages.Count;
            if (failed > 0) progress += "    " + failed + " 页失败";
            if (pages.Count == 0) progress = "添加图片或 PDF 开始识别";
            if (job != null && working == null) progress = "正在读取文件…";
            if (job != null && job.IsCancellationRequested) progress = "正在暂停，本页完成后停止";
            Find<TextBlock>("Summary").Text = writing ? "正在合并导出…" : progress;
            Button("Run").Content = job != null ? "暂停" : pending > 0 ? "继续识别" : "重新识别全部";
            Button("Run").IsEnabled =
                !writing && (job != null ? !job.IsCancellationRequested : pages.Any(p => p.Stamp != 0));
            Button("Retry").IsEnabled = idle && selected != null && selected.Stamp != 0;
            Button("Remove").IsEnabled = idle && selected != null;
            Button("Up").IsEnabled = idle && queue.SelectedIndex > 0;
            Button("Down").IsEnabled = idle && selected != null && queue.SelectedIndex < pages.Count - 1;
            Button("Language").IsEnabled = idle;
            Button("Add").IsEnabled = idle && pages.Count < BatchFile.MaxPages;
            Button("CopyAll").IsEnabled = Button("SaveAll").IsEnabled = idle && results > 0;
            Button("CopyOne").IsEnabled = selected != null && selected.Text != null && working != selected &&
                                          (!selected.Waiting || job == null) && !writing;
            Button("Zoom").IsEnabled = picture.Source != null;
            Find<TextBlock>("Footer").Text = job != null   ? "本机识别，源文件保持不变"
                                             : results > 0 ? "按顺序合并非空结果，保留文件名和页码"
                                                           : "支持 PNG、JPG、BMP 和 PDF，单个文件最多 64 MB";
        }
        void Select(BatchPage page) {
            Commit();
            selected = page;
            ShowResult();
            var image = page != null && page == working ? activeImage : null;
            SetPreview(image, image != null     ? ""
                              : page == null    ? "拖入图片或 PDF"
                              : page.Stamp == 0 ? page.Error
                                                : "正在加载预览…");
            Refresh();
            int version = ++previewVersion;
            if (page != null && page.Stamp != 0 && page != working)
                Preview(page, version);
        }
        async void Preview(BatchPage page, int version) {
            await previews.WaitAsync();
            try {
                if (closed || version != previewVersion)
                    return;
                var bitmap = await Task.Run(
                    () => { using (var file = new BatchFile(page.Path)) return file.Render(page); });
                if (!closed && version == previewVersion)
                    SetPreview(bitmap, null);
            } catch (Exception ex) {
                if (!closed && version == previewVersion)
                    SetPreview(null, BatchFile.Reason(ex, page.Path));
            } finally {
                previews.Release();
            }
        }
        void SetPreview(BitmapSource source, string hint) {
            picture.Source = source;
            Find<TextBlock>("Hint").Text = hint;
            Button("Zoom").IsEnabled = source != null;
            Zoom(false);
            if (source != null) Reveal(picture);
        }
        void Zoom(bool large) {
            if (picture.Source == null) large = false;
            zoomed = large;
            var scroll = Find<ScrollViewer>("Preview");
            scroll.HorizontalScrollBarVisibility = scroll.VerticalScrollBarVisibility =
                large ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            picture.Width = large ? Math.Max(((BitmapSource)picture.Source).PixelWidth, scroll.ActualWidth * 2)
                                  : double.NaN;
            Button("Zoom").Content = large ? "适应" : "放大";
        }
        void Commit() {
            if (selected == null || table == null)
                return;
            cells.CommitEdit(DataGridEditingUnit.Cell, true);
            cells.CommitEdit(DataGridEditingUnit.Row, true);
            selected.Table = table.Rows.Cast<DataRow>()
                                 .Select(r => r.ItemArray.Select(v => Convert.ToString(v)).ToArray())
                                 .ToArray();
        }
        void Edited() {
            if (selected == null || loading)
                return;
            if (selected.ShowTable)
                selected.TableEdited = true;
            else
                selected.TextEdited = true;
            selected.SetStatus("已校对");
        }
        void ChangeView(bool asTable) {
            if (selected == null || selected.ShowTable == asTable)
                return;
            Commit();
            selected.ShowTable = asTable;
            ShowResult();
        }
        void ShowResult() {
            loading = true;
            bool ready = selected != null && selected.Text != null && selected != working &&
                         (!selected.Waiting || job == null);
            bool asTable = ready && selected.ShowTable;
            Find<TextBlock>("Filename").Text = selected == null ? "原图预览" : selected.Label;
            Find<TextBlock>("Detail").Text =
                selected == null      ? ""
                : selected == working ? "正在本机识别…"
                                      : selected.Error ?? (selected.Pending ? "等待识别"
                                                           : asTable        ? "双击校对单元格，导出时保留列"
                                                           : string.IsNullOrWhiteSpace(selected.Text)
                                                               ? "未发现文字，可切换语言重试或手动输入。"
                                                               : "可直接校对，合并时采用当前视图");
            editor.IsReadOnly = !ready;
            editor.Visibility = asTable ? Visibility.Collapsed : Visibility.Visible;
            editor.Text = ready ? selected.Text : "";
            editor.ScrollToHome();
            cells.Visibility = asTable ? Visibility.Visible : Visibility.Collapsed;
            cells.ItemsSource = null;
            table = null;
            if (asTable) {
                table = new DataTable();
                for (int i = 0; i < selected.Table[0].Length; i++)
                    table.Columns.Add("列 " + (i + 1));
                foreach (var row in selected.Table)
                    table.Rows.Add(row);
                cells.ItemsSource = table.DefaultView;
            }
            Button("Table").Visibility =
                ready && selected.Table != null ? Visibility.Visible : Visibility.Collapsed;
            Button("Text").IsEnabled = ready;
            foreach (string name in new[] { "Text", "Table" }) {
                bool chosen = asTable == (name == "Table");
                Button(name).Background = (Brush)Root.Resources[chosen ? "Action" : "Ice"];
                Button(name).Foreground = chosen ? Brushes.White : (Brush)Root.Resources["Ink"];
            }
            loading = false;
        }
        void Remove() {
            if (selected == null)
                return;
            Commit();
            if (selected.Edited && !Confirm("移除此页将丢失未导出的校对，确定移除吗？"))
                return;
            int i = queue.SelectedIndex;
            pages.RemoveAt(i);
            if (pages.Count > 0)
                queue.SelectedIndex = Math.Min(i, pages.Count - 1);
            Refresh();
        }
        void Reorder(int delta) {
            int i = queue.SelectedIndex;
            if (job != null || writing || i < 0 || i + delta < 0 || i + delta >= pages.Count)
                return;
            Commit();
            pages.Move(i, i + delta);
            queue.SelectedIndex = i + delta;
            queue.ScrollIntoView(queue.SelectedItem);
            Refresh();
        }
        void FindNext() {
            string term = search.Text.Trim();
            if (term.Length == 0) {
                search.Focus();
                return;
            }
            Commit();
            for (int i = 1; i <= pages.Count; i++) {
                var page = pages[(queue.SelectedIndex + i) % pages.Count];
                var comparison = StringComparison.CurrentCultureIgnoreCase;
                int offset = (page.Content() ?? "").IndexOf(term, comparison);
                if (offset < 0 && page.Label.IndexOf(term, comparison) < 0)
                    continue;
                queue.SelectedItem = page;
                queue.ScrollIntoView(page);
                if (offset >= 0 && !page.ShowTable && offset + term.Length <= editor.Text.Length) {
                    editor.Select(offset, term.Length);
                    int line = editor.GetLineIndexFromCharacterIndex(offset);
                    if (line >= 0)
                        editor.ScrollToLine(line);
                } else if (offset >= 0 && table != null) {
                    for (int r = 0; r < page.Table.Length; r++)
                        for (int c = 0; c < page.Table[r].Length; c++)
                            if ((page.Table[r][c] ?? "").IndexOf(term, comparison) >= 0 &&
                                r < cells.Items.Count && c < cells.Columns.Count) {
                                cells.SelectedCells.Clear();
                                cells.SelectedCells.Add(new DataGridCellInfo(cells.Items[r], cells.Columns[c]));
                                cells.ScrollIntoView(cells.Items[r], cells.Columns[c]);
                                return;
                            }
                }
                return;
            }
            Notify("没有找到匹配的页面。");
        }
        void Copy(bool all) {
            try {
                Commit();
                string value = all ? BatchExport.Merge(pages, true) : selected.Content(true);
                if (string.IsNullOrWhiteSpace(value)) {
                    Notify("本次没有可复制的内容。");
                    return;
                }
                Clipboard.SetText(value);
                Notify(all ? "已合并复制，含文件名和页码。" : "已复制本页");
            } catch (Exception ex) {
                Notify("复制失败。" + ex.Message);
            }
        }
        async void Save() {
            Commit();
            var included = pages.Where(p => !string.IsNullOrWhiteSpace(p.Content())).ToArray();
            if (included.Length == 0) {
                Notify("没有可导出的内容。");
                return;
            }
            var dialog = new SaveFileDialog { FileName = "OmniCopy-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"),
                                              Filter = "文本文档|*.txt|Excel 工作簿|*.xlsx|CSV 表格|*.csv",
                                              FilterIndex = included.Any(p => p.ShowTable) ? 2 : 1,
                                              AddExtension = true };
            if (dialog.ShowDialog(Window) != true)
                return;
            writing = true;
            panel.IsEnabled = false;
            Refresh();
            try {
                string path = dialog.FileName;
                await Task.Run(() => BatchExport.Save(path, included));
                foreach (var page in included) {
                    if (page.ShowTable)
                        page.TableEdited = false;
                    else
                        page.TextEdited = false;
                }
                Notify("已导出 " + included.Length + " 页，已保留来源文件名及页码。");
            } catch (Exception ex) {
                Notify("导出失败。" + ex.Message);
            } finally {
                writing = false;
                panel.IsEnabled = true;
                Refresh();
            }
        }
    }
}

using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace OmniCopy {
    internal sealed class DesktopResult : Form {
        readonly Bitmap shot;
        readonly Color ink = Color.FromArgb(16, 25, 54), blue = Color.FromArgb(36, 73, 236);
        readonly Color quiet = Color.FromArgb(82, 96, 122), tint = Color.FromArgb(233, 239, 255);
        readonly Label note;
        readonly ComboBox languages;
        readonly TextBox editor;
        readonly Button detect, copyText, copyGrid, toggle;
        readonly DataGridView grid;
        bool tableActive;
        internal DesktopResult(Bitmap image) {
            shot = image;
            Text = "OmniCopy  ·  桌面框选";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScroll = true;
            Font = new Font("Microsoft YaHei UI", 10);
            BackColor = Color.FromArgb(247, 249, 253);
            ForeColor = ink;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(740, 580);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            KeyPreview = true;
            KeyDown += (s, e) => {
                if (e.KeyCode == Keys.Escape && !grid.IsCurrentCellInEditMode)
                    Close();
            };
            Controls.Add(new PictureBox { Image = Icon.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom,
                                          Location = new Point(24, 22), Size = new Size(32, 32) });
            Controls.Add(new Label { Text = "OmniCopy", Font = new Font("Segoe UI", 16, FontStyle.Bold),
                                     Location = new Point(62, 20), Size = new Size(144, 38) });
            Controls.Add(new Label { Text = shot.Width + " × " + shot.Height + " px", ForeColor = quiet,
                                     Location = new Point(222, 29), Size = new Size(176, 25) });
            MakeButton("保存 PNG", 470, 18, 114, SaveShot, false);
            MakeButton("复制截图", 594, 18, 122, () => {
                Clipboard.SetImage(shot);
                note.Text = "截图已复制。";
            }, true);
            Controls.Add(new PictureBox { Image = shot, BackColor = Color.White,
                                          SizeMode = PictureBoxSizeMode.Zoom, Location = new Point(24, 74),
                                          Size = new Size(692, 185) });
            Controls.Add(new Label { Text = "本机文字识别",
                                     Font = new Font(Font.FontFamily, 11, FontStyle.Bold),
                                     Location = new Point(24, 287), Size = new Size(155, 30) });
            toggle = MakeButton("预览表格", 194, 275, 125, () => SwitchMode(!tableActive), false);
            toggle.Visible = false;
            languages = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList,
                                       Location = new Point(442, 280), Size = new Size(142, 38) };
            languages.Items.AddRange(new object[] { "系统语言", "中文", "英文" });
            languages.SelectedIndex = 0;
            Controls.Add(languages);
            detect = MakeButton("重新识别", 594, 275, 122, ReadImage, false);
            editor = new TextBox { Multiline = true,
                                   AcceptsReturn = true,
                                   AcceptsTab = true,
                                   ScrollBars = ScrollBars.Vertical,
                                   BorderStyle = BorderStyle.FixedSingle,
                                   ForeColor = ink,
                                   Location = new Point(24, 330),
                                   Size = new Size(692, 161),
                                   BackColor = Color.White,
                                   Font = new Font(Font.FontFamily, 11),
                                   MaxLength = 100000 };
            Controls.Add(editor);
            grid = new DataGridView { Location = editor.Location,
                                      Size = editor.Size,
                                      BackgroundColor = Color.White,
                                      BorderStyle = BorderStyle.None,
                                      RowHeadersVisible = false,
                                      Visible = false,
                                      AllowUserToAddRows = false,
                                      AllowUserToResizeRows = false,
                                      AllowUserToDeleteRows = false,
                                      AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                                      GridColor = Color.FromArgb(220, 227, 243),
                                      EnableHeadersVisualStyles = false,
                                      ColumnHeadersHeightSizeMode =
                                          DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                                      ColumnHeadersHeight = 30 };
            grid.RowTemplate.Height = 30;
            grid.ColumnHeadersDefaultCellStyle.BackColor = tint;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = blue;
            grid.DefaultCellStyle.SelectionBackColor = blue;
            grid.DefaultCellStyle.SelectionForeColor = Color.White;
            Controls.Add(grid);
            note = new Label { Text = "正在本机识别…", ForeColor = quiet, Location = new Point(24, 508),
                               Size = new Size(404, 58), Font = new Font(Font.FontFamily, 9.5f) };
            Controls.Add(note);
            copyGrid = MakeButton("复制表格", 458, 510, 126, CopyTable, false);
            copyGrid.Visible = false;
            copyText = MakeButton("复制文字", 594, 510, 122, () => {
                if (editor.TextLength == 0) {
                    note.Text = "没有可复制的文字。";
                    return;
                }
                Clipboard.SetText(editor.Text);
                note.Text = "文字已复制。";
            }, true);
            Shown += (s, e) => ReadImage();
        }
        Button MakeButton(string text, int left, int top, int width, Action action, bool primary) {
            var button = new Button { Text = text,
                                      Cursor = Cursors.Hand,
                                      FlatStyle = FlatStyle.Flat,
                                      Location = new Point(left, top),
                                      Size = new Size(width, 40),
                                      BackColor = primary ? blue : tint,
                                      ForeColor = primary ? Color.White : blue,
                                      Font = new Font(Font.FontFamily, 9.5f, FontStyle.Bold) };
            button.FlatAppearance.BorderSize = 0;
            button.Click += (s, e) => {
                try {
                    action();
                } catch (Exception ex) {
                    note.Text = "操作未完成。" + ex.Message;
                }
            };
            Controls.Add(button);
            return button;
        }
        void SaveShot() {
            using (var dialog =
                       new SaveFileDialog { Filter = "PNG 图片|*.png",
                                            FileName = "OmniCopy-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") +
                                                       ".png" }) {
                if (dialog.ShowDialog(this) == DialogResult.OK) {
                    shot.Save(dialog.FileName, ImageFormat.Png);
                    note.Text = "已保存 PNG。";
                }
            }
        }
        void SwitchMode(bool showGrid) {
            tableActive = showGrid;
            editor.Visible = !showGrid;
            grid.Visible = showGrid;
            toggle.Text = showGrid ? "查看文字" : "预览表格";
            copyGrid.Visible = showGrid;
            copyText.Visible = !showGrid;
            copyGrid.Left = copyText.Left;
            copyGrid.Width = copyText.Width;
            copyGrid.BackColor = blue;
            copyGrid.ForeColor = Color.White;
            note.Text = showGrid ? "已根据文字位置推测行列，请双击单元格校对。"
                                 : "可直接修改识别结果。重新识别会替换当前内容。";
        }
        void CopyTable() {
            grid.EndEdit();
            var values = grid.Rows.Cast<DataGridViewRow>().Select(
                row => string.Join("\t", row.Cells.Cast<DataGridViewCell>().Select(
                                             cell => Routing.Cell(Convert.ToString(cell.Value)))));
            Clipboard.SetText(string.Join("\r\n", values));
            note.Text = "已复制表格，可粘贴到电子表格中。";
        }
        internal void Apply(Reading result) {
            editor.Text = result.Text.Replace("\n", "\r\n");
            grid.Columns.Clear();
            toggle.Visible = result.Rows != null;
            if (result.Rows != null) {
                for (int i = 0; i < result.Rows[0].Length; i++)
                    grid.Columns.Add(
                        new DataGridViewTextBoxColumn { HeaderText = "列 " + (i + 1), MinimumWidth = 100,
                                                        SortMode = DataGridViewColumnSortMode.NotSortable });
                foreach (var row in result.Rows)
                    grid.Rows.Add(row.Cast<object>().ToArray());
            }
            SwitchMode(result.Rows != null);
            if (editor.TextLength == 0)
                note.Text = "未识别到文字。可换一种语言重试，或直接复制截图。";
        }
        async void ReadImage() {
            if (!detect.Enabled)
                return;
            detect.Enabled = copyText.Enabled = languages.Enabled = toggle.Enabled = copyGrid.Enabled = false;
            editor.ReadOnly = grid.ReadOnly = true;
            note.Text = "正在本机识别…";
            string lang = new[] { "", "zh", "en" }[languages.SelectedIndex];
            try {
                // Keep the copy on the worker independent from the preview's lifetime.
                var clone = new Bitmap(shot);
                var result = await Task.Run(() => {
                    using (clone) using (var data = new MemoryStream()) {
                        clone.Save(data, ImageFormat.Png);
                        return Recognition.Analyze(data.ToArray(), lang);
                    }
                });
                if (!IsDisposed)
                    Apply(result);
            } catch (NotSupportedException e) {
                if (!IsDisposed)
                    note.Text = e.Message;
            } catch (Exception) {
                if (!IsDisposed)
                    note.Text = "本机识别失败，请检查语言组件或缩小选区。";
            } finally {
                if (!IsDisposed) {
                    detect.Enabled = copyText.Enabled = languages.Enabled = toggle.Enabled = copyGrid.Enabled =
                        true;
                    editor.ReadOnly = grid.ReadOnly = false;
                }
            }
        }
    }
}

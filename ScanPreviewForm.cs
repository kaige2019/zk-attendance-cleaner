using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using ZKAttendanceCleaner.Core;
using ZKAttendanceCleaner.Ui;

namespace ZKAttendanceCleaner
{
    /// <summary>预检结果窗口：勾选清单后直接按登记号删除，不再重新读取设备人员。</summary>
    public class ScanPreviewForm : Form
    {
        private readonly List<CleanPlanItem> _items;
        private readonly IList<Device> _devices;
        private readonly DataGridView _grid;
        private Button _btnDelete;
        private Button _btnSelectAll;
        private Label _lblResult;
        private Label _lblCount;
        private bool _deleting;

        public ScanPreviewForm(List<CleanPlanItem> items, string summary, IList<Device> devices)
        {
            _items = items ?? new List<CleanPlanItem>();
            _devices = devices ?? new List<Device>();
            Text = "待删除人员清单 - 共 " + _items.Count + " 条";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1020, 600);
            MinimumSize = new Size(820, 460);
            BackColor = Skin.Bg;
            Font = Skin.FontUi(9.5f);

            var header = new Panel { Dock = DockStyle.Top, Height = 74, BackColor = Skin.Surface, Padding = new Padding(20, 12, 20, 8) };
            var title = new Label
            {
                Text = "待删除人员清单",
                Font = Skin.FontUi(14f, FontStyle.Bold),
                ForeColor = Skin.Text,
                AutoSize = true,
                Location = new Point(20, 10)
            };
            var sub = new Label
            {
                Text = summary ?? "",
                Font = Skin.FontUi(9f),
                ForeColor = Skin.Muted,
                AutoSize = true,
                Location = new Point(22, 38)
            };
            header.Controls.Add(title);
            header.Controls.Add(sub);

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AutoGenerateColumns = false,
                AllowUserToAddRows = false,
                ReadOnly = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = true,
                RowHeadersVisible = false,
                EditMode = DataGridViewEditMode.EditOnEnter,
                BackgroundColor = Skin.Surface,
                BorderStyle = BorderStyle.None
            };
            var colSel = new DataGridViewCheckBoxColumn
            {
                Name = "Sel",
                DataPropertyName = "Selected",
                HeaderText = "删除",
                Width = 58,
                ReadOnly = false,
                ThreeState = false,
                FalseValue = false,
                TrueValue = true
            };
            _grid.Columns.Add(colSel);
            Add("Device", "设备", 190);
            Add("Ip", "IP", 104);
            Add("EmpId", "工号", 82);
            Add("StaffName", "名单姓名", 92);
            Add("CardNo", "卡号", 92);
            Add("DeviceUserName", "设备内姓名", 98);
            Add("Enroll", "登记号", 82);
            Add("Status", "预检结论", 220);
            foreach (DataGridViewColumn col in _grid.Columns)
            {
                col.FillWeight = Math.Max(70, col.Width);
                col.MinimumWidth = 70;
            }
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            Skin.StyleGrid(_grid);
            _grid.DataSource = new BindingSource { DataSource = _items };

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 76, BackColor = Skin.Surface, Padding = new Padding(16, 8, 16, 8) };

            var buttonBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                Width = 500,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(0, 12, 0, 0)
            };
            var btnClose = new FlatButton("关闭", false) { Width = 76, Height = 34, Margin = new Padding(8, 0, 0, 0) };
            btnClose.Click += (s, e) => Close();
            _btnDelete = new FlatButton("删除选中 (0)", true) { Width = 138, Height = 34, Margin = new Padding(8, 0, 0, 0) };
            _btnDelete.Enabled = false;
            _btnDelete.Click += (s, e) => DeleteSelected();
            _btnSelectAll = new FlatButton("全选待删除", false) { Width = 108, Height = 34, Margin = new Padding(8, 0, 0, 0) };
            _btnSelectAll.Click += (s, e) => ToggleSelectAll();
            var btnExport = new FlatButton("导出 CSV", false) { Width = 96, Height = 34, Margin = new Padding(8, 0, 0, 0) };
            btnExport.Click += (s, e) => ExportCsv();
            buttonBar.Controls.Add(btnClose);
            buttonBar.Controls.Add(btnExport);
            buttonBar.Controls.Add(_btnSelectAll);
            buttonBar.Controls.Add(_btnDelete);

            var left = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 2, 8, 0), BackColor = Skin.Surface };
            var tip = new Label
            {
                Dock = DockStyle.Top,
                Height = 36,
                Text = "勾选要删除的人员后点「删除选中」，直接按登记号删除，不再重新检查设备人员。\r\n只删除勾选清单，清单外人员不会动。",
                ForeColor = Skin.Muted
            };
            _lblResult = new Label
            {
                Dock = DockStyle.Fill,
                Text = "尚未删除",
                ForeColor = Skin.Muted,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _lblCount = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 20,
                Text = "",
                ForeColor = Skin.Accent,
                TextAlign = ContentAlignment.MiddleLeft
            };
            left.Controls.Add(_lblResult);
            left.Controls.Add(_lblCount);
            left.Controls.Add(tip);

            bottom.Controls.Add(left);
            bottom.Controls.Add(buttonBar);

            var card = new Card("") { Dock = DockStyle.Fill, Padding = new Padding(12, 10, 12, 10) };
            card.Controls.Add(_grid);

            var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 12) };
            body.Controls.Add(card);

            Controls.Add(body);
            Controls.Add(bottom);
            Controls.Add(header);

            _grid.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
                var item = _grid.Rows[e.RowIndex].DataBoundItem as CleanPlanItem;
                if (item == null) return;
                var col = _grid.Columns[e.ColumnIndex].Name;

                if (col == "Sel")
                {
                    if (!item.WillDelete)
                    {
                        e.Value = false;
                        e.FormattingApplied = true;
                        e.CellStyle.ForeColor = Skin.Border;
                    }
                    return;
                }
                if (col != "Status") return;
                var text = Convert.ToString(e.Value) ?? "";
                if (text.StartsWith("已删除")) e.CellStyle.ForeColor = Skin.Success;
                else if (text.StartsWith("删除失败")) e.CellStyle.ForeColor = Skin.Danger;
                else if (text.StartsWith("将删除")) e.CellStyle.ForeColor = Skin.Danger;
                else if (text.StartsWith("设备内无")) e.CellStyle.ForeColor = Skin.Muted;
            };

            _grid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (!_grid.IsCurrentCellDirty) return;
                if (_grid.CurrentCell is DataGridViewCheckBoxCell)
                    _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _grid.CellValueChanged += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
                if (_grid.Columns[e.ColumnIndex].Name == "Sel") UpdateButtons();
            };
            _grid.CellBeginEdit += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
                if (_grid.Columns[e.ColumnIndex].Name != "Sel") return;
                var item = _grid.Rows[e.RowIndex].DataBoundItem as CleanPlanItem;
                if (item == null || !item.WillDelete) e.Cancel = true;
            };
            _grid.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
                if (_grid.Columns[e.ColumnIndex].Name == "Sel") return;
                var item = _grid.Rows[e.RowIndex].DataBoundItem as CleanPlanItem;
                if (item == null || !item.WillDelete || _deleting) return;
                item.Selected = !item.Selected;
                _grid.Rows[e.RowIndex].Cells["Sel"].Value = item.Selected;
                UpdateButtons();
            };

            UpdateButtons();
        }

        private void Add(string prop, string header, int width)
        {
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = prop,
                DataPropertyName = prop,
                HeaderText = header,
                Width = width,
                ReadOnly = true
            });
        }

        private int SelectedCount()
        {
            int n = 0;
            foreach (var it in _items)
                if (it.WillDelete && it.Selected) n++;
            return n;
        }

        private void RefreshChecks()
        {
            foreach (DataGridViewRow row in _grid.Rows)
            {
                var item = row.DataBoundItem as CleanPlanItem;
                if (item == null) continue;
                row.Cells["Sel"].Value = item.Selected;
            }
        }

        private void ReloadRows()
        {
            var bs = _grid.DataSource as BindingSource;
            if (bs != null) bs.ResetBindings(false);
            else _grid.Refresh();
            RefreshChecks();
        }

        private void UpdateButtons()
        {
            int n = SelectedCount();
            if (_btnDelete != null)
            {
                _btnDelete.Text = "删除选中 (" + n + ")";
                _btnDelete.Enabled = n > 0 && !_deleting;
            }
            int willDelete = _items.Count(i => i.WillDelete);
            if (_lblCount != null)
                _lblCount.Text = "待删除清单 " + willDelete + " 条，已勾选 " + n + " 条";
            if (_btnSelectAll != null)
            {
                bool all = willDelete > 0 && n == willDelete;
                _btnSelectAll.Text = all ? "取消全选" : "全选待删除";
                _btnSelectAll.Enabled = willDelete > 0 && !_deleting;
            }
        }

        private void ToggleSelectAll()
        {
            if (_deleting) return;
            bool all = SelectedCount() == _items.Count(i => i.WillDelete);
            foreach (var it in _items)
                if (it.WillDelete) it.Selected = !all;
            RefreshChecks();
            UpdateButtons();
        }

        private void DeleteSelected()
        {
            if (_deleting) return;
            var selected = new List<CleanPlanItem>();
            foreach (var it in _items)
                if (it.WillDelete && it.Selected && !string.IsNullOrEmpty(it.Enroll)) selected.Add(it);
            if (selected.Count == 0)
            {
                MessageBox.Show(this, "请先在清单里勾选要删除的人员。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            _deleting = true;
            UpdateButtons();
            _lblResult.ForeColor = Skin.Muted;
            _lblResult.Text = "正在按清单删除，共 " + selected.Count + " 条…";
            foreach (var it in selected) it.Status = "删除中…";
            ReloadRows();

            Task.Run(() =>
            {
                string summary;
                try
                {
                    summary = CleanupEngine.DeletePlanned(_devices, selected,
                        log => Logger.Info("[直接删除] " + log.ToLine()), null);
                }
                catch (Exception ex)
                {
                    summary = "直接删除异常：" + ex.Message;
                    Logger.Error(summary);
                }

                BeginInvoke(new Action(() =>
                {
                    _deleting = false;
                    ReloadRows();
                    UpdateButtons();
                    _lblResult.ForeColor = summary.Contains("失败") ? Skin.Danger : Skin.Success;
                    _lblResult.Text = summary;
                }));
            });
        }

        private void ExportCsv()
        {
            using (var dlg = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "待删人员清单.csv" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                var sb = new StringBuilder();
                sb.AppendLine("设备,IP,工号,名单姓名,卡号,设备内姓名,登记号,预检结论");
                foreach (var it in _items)
                {
                    sb.AppendLine(string.Join(",", Csv(it.Device), Csv(it.Ip), Csv(it.EmpId), Csv(it.StaffName),
                        Csv(it.CardNo), Csv(it.DeviceUserName), Csv(it.Enroll), Csv(it.Status)));
                }
                File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
                MessageBox.Show(this, "已导出：" + dlg.FileName, "导出");
            }
        }

        private static string Csv(string v)
        {
            v = v ?? "";
            return "\"" + v.Replace("\"", "\"\"") + "\"";
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_deleting)
            {
                e.Cancel = true;
                _lblResult.Text = "正在删除，请等完成后再关闭。";
                return;
            }
            base.OnFormClosing(e);
        }
    }
}

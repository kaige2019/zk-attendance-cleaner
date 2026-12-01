using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Windows.Forms;
using ZKAttendanceCleaner.Core;
using ZKAttendanceCleaner.Ui;

namespace ZKAttendanceCleaner
{
    /// <summary>删除日志：按设备/日期/批次查看在哪个设备删除了哪些人、成功还是失败。</summary>
    public class DeleteLogForm : Form
    {
        private DataGridView _grid;
        private TextBox _search;
        private TextBox _batch;
        private DateTimePicker _from;
        private DateTimePicker _to;
        private Label _count;
        private DataTable _table;

        public DeleteLogForm()
        {
            Text = "删除日志";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1060, 660);
            MinimumSize = new Size(920, 560);
            BackColor = Skin.Bg;
            Font = Skin.FontUi(9.5f);
            BuildUi();
            Reload();
        }

        private void BuildUi()
        {
            var header = new Panel { Dock = DockStyle.Top, Height = 66, BackColor = Skin.Surface };
            header.Controls.Add(new Label
            {
                Text = "删除日志",
                Font = Skin.FontUi(15f, FontStyle.Bold),
                ForeColor = Skin.Text,
                AutoSize = true,
                Location = new Point(20, 10)
            });
            header.Controls.Add(new Label
            {
                Text = "记录每台设备实际删除的人员、结果与时间；可按日期、设备、批次复核。",
                Font = Skin.FontUi(9f),
                ForeColor = Skin.Muted,
                AutoSize = true,
                Location = new Point(22, 40)
            });

            var card = new Card("") { Dock = DockStyle.Fill, Padding = new Padding(14, 42, 14, 12) };
            var top = new Panel { Dock = DockStyle.Top, Height = 76 };

            top.Controls.Add(new Label { Text = "查找", AutoSize = true, Location = new Point(2, 13), ForeColor = Skin.Muted });
            _search = new TextBox { Location = new Point(48, 9), Width = 246 };
            _search.TextChanged += (s, e) => ApplyFilter();
            top.Controls.Add(_search);
            _count = new Label { Text = "0 条", AutoSize = true, Location = new Point(304, 13), ForeColor = Skin.Accent };
            top.Controls.Add(_count);
            var btnRefresh = new FlatButton("刷新") { Location = new Point(386, 8), Width = 72, Height = 28 };
            btnRefresh.Click += (s, e) => Reload();
            top.Controls.Add(btnRefresh);
            var btnExport = new FlatButton("导出 CSV") { Location = new Point(466, 8), Width = 90, Height = 28 };
            btnExport.Click += (s, e) => ExportCsv();
            top.Controls.Add(btnExport);
            var btnOpen = new FlatButton("打开数据目录") { Location = new Point(564, 8), Width = 112, Height = 28 };
            btnOpen.Click += (s, e) =>
            {
                try { System.Diagnostics.Process.Start("explorer.exe", LocalStore.DataDir); } catch { }
            };
            top.Controls.Add(btnOpen);

            top.Controls.Add(new Label { Text = "起始日期", AutoSize = true, Location = new Point(2, 51), ForeColor = Skin.Muted });
            _from = new DateTimePicker
            {
                Location = new Point(70, 46), Width = 128, Format = DateTimePickerFormat.Custom,
                CustomFormat = "yyyy-MM-dd", ShowCheckBox = true, Checked = false
            };
            top.Controls.Add(_from);
            top.Controls.Add(new Label { Text = "结束日期", AutoSize = true, Location = new Point(212, 51), ForeColor = Skin.Muted });
            _to = new DateTimePicker
            {
                Location = new Point(280, 46), Width = 128, Format = DateTimePickerFormat.Custom,
                CustomFormat = "yyyy-MM-dd", ShowCheckBox = true, Checked = false
            };
            top.Controls.Add(_to);
            top.Controls.Add(new Label { Text = "批次", AutoSize = true, Location = new Point(424, 51), ForeColor = Skin.Muted });
            _batch = new TextBox { Location = new Point(460, 47), Width = 160 };
            top.Controls.Add(_batch);
            var btnQuery = new FlatButton("查询") { Location = new Point(634, 46), Width = 74, Height = 28 };
            btnQuery.Click += (s, e) => Reload();
            top.Controls.Add(btnQuery);
            var btnReset = new FlatButton("重置") { Location = new Point(716, 46), Width = 74, Height = 28 };
            btnReset.Click += (s, e) =>
            {
                _search.Text = "";
                _batch.Text = "";
                _from.Checked = false;
                _to.Checked = false;
                Reload();
            };
            top.Controls.Add(btnReset);

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = true,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            };
            Skin.StyleGrid(_grid);

            card.Controls.Add(_grid);
            card.Controls.Add(top);
            Controls.Add(card);
            Controls.Add(header);
        }

        private void Reload()
        {
            DateTime? from = _from.Checked ? _from.Value.Date : (DateTime?)null;
            DateTime? to = _to.Checked ? _to.Value.Date.AddDays(1) : (DateTime?)null;
            _table = LocalStore.GetDeleteLogs(from, to, _batch.Text.Trim());
            _grid.DataSource = _table;
            if (_grid.Columns.Count >= 9)
            {
                _grid.Columns["id"].Visible = false;
                _grid.Columns["batch_id"].HeaderText = "批次";
                _grid.Columns["device"].HeaderText = "设备";
                _grid.Columns["ip"].HeaderText = "IP";
                _grid.Columns["enroll"].HeaderText = "登记号";
                _grid.Columns["staff_name"].HeaderText = "姓名";
                _grid.Columns["status"].HeaderText = "结果";
                _grid.Columns["message"].HeaderText = "说明";
                _grid.Columns["created_at"].HeaderText = "时间";
                _grid.Columns["batch_id"].FillWeight = 112;
                _grid.Columns["device"].FillWeight = 100;
                _grid.Columns["ip"].FillWeight = 78;
                _grid.Columns["enroll"].FillWeight = 76;
                _grid.Columns["staff_name"].FillWeight = 70;
                _grid.Columns["status"].FillWeight = 58;
                _grid.Columns["message"].FillWeight = 150;
                _grid.Columns["created_at"].FillWeight = 105;
            }
            ApplyFilter();
        }

        private void ApplyFilter()
        {
            if (_table == null) return;
            var q = _search == null ? "" : _search.Text.Trim();
            if (q.Length == 0)
            {
                _table.DefaultView.RowFilter = "";
            }
            else
            {
                var safe = q.Replace("'", "''");
                _table.DefaultView.RowFilter = string.Format(
                    "device LIKE '%{0}%' OR ip LIKE '%{0}%' OR enroll LIKE '%{0}%' OR staff_name LIKE '%{0}%' OR status LIKE '%{0}%' OR message LIKE '%{0}%'", safe);
            }
            _count.Text = _table.DefaultView.Count + " 条";
        }

        private void ExportCsv()
        {
            using (var dlg = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "删除日志_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                var rows = new List<string[]>();
                foreach (DataRowView row in _table.DefaultView)
                {
                    rows.Add(new[]
                    {
                        CsvUtil.Escape(row["batch_id"]), CsvUtil.Escape(row["device"]), CsvUtil.Escape(row["ip"]),
                        CsvUtil.Escape(row["enroll"]), CsvUtil.Escape(row["staff_name"]), CsvUtil.Escape(row["status"]),
                        CsvUtil.Escape(row["message"]), CsvUtil.Escape(row["created_at"])
                    });
                }
                CsvUtil.WriteFile(dlg.FileName, "批次,设备,IP,登记号,姓名,结果,说明,时间", rows);
                MessageBox.Show("已导出：" + dlg.FileName);
            }
        }
    }
}

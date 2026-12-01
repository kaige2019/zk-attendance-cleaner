using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Windows.Forms;
using ZKAttendanceCleaner.Core;
using ZKAttendanceCleaner.Ui;

namespace ZKAttendanceCleaner
{
    /// <summary>本地设备人员库：查看从设备下载到 SQLite 的人员档案，可筛选和导出。</summary>
    public class DevicePeopleForm : Form
    {
        private readonly string _initialKey;
        private readonly List<string> _keys = new List<string>();
        private DataGridView _grid;
        private ComboBox _deviceCombo;
        private TextBox _search;
        private Label _count;
        private DataTable _table;
        private bool _loading;

        public DevicePeopleForm(string deviceKey)
        {
            _initialKey = deviceKey ?? "";
            Text = "本地设备人员库";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1060, 660);
            MinimumSize = new Size(920, 560);
            BackColor = Skin.Bg;
            Font = Skin.FontUi(9.5f);
            BuildUi();
            ReloadDevices();
            ReloadTable();
        }

        private void BuildUi()
        {
            var header = new Panel { Dock = DockStyle.Top, Height = 66, BackColor = Skin.Surface };
            header.Controls.Add(new Label
            {
                Text = "本地设备人员库",
                Font = Skin.FontUi(15f, FontStyle.Bold),
                ForeColor = Skin.Text,
                AutoSize = true,
                Location = new Point(20, 10)
            });
            header.Controls.Add(new Label
            {
                Text = "设备人员已按设备整批替换并保存在 data\\zk-local.db；密码只保存加密态，不在列表中明文显示。指纹请用「备份指纹到本地库」。",
                Font = Skin.FontUi(9f),
                ForeColor = Skin.Muted,
                AutoSize = true,
                Location = new Point(22, 40)
            });

            var card = new Card("") { Dock = DockStyle.Fill, Padding = new Padding(14, 42, 14, 12) };
            var top = new Panel { Dock = DockStyle.Top, Height = 78 };

            top.Controls.Add(new Label { Text = "设备", AutoSize = true, Location = new Point(2, 13), ForeColor = Skin.Muted });
            _deviceCombo = new ComboBox { Location = new Point(44, 9), Width = 360, DropDownStyle = ComboBoxStyle.DropDownList };
            _deviceCombo.SelectedIndexChanged += (s, e) => { if (!_loading) { ReloadTable(); } };
            top.Controls.Add(_deviceCombo);

            _count = new Label { Text = "0 人", AutoSize = true, Location = new Point(416, 13), ForeColor = Skin.Accent };
            top.Controls.Add(_count);
            var btnRefresh = new FlatButton("刷新") { Location = new Point(474, 8), Width = 72, Height = 28 };
            btnRefresh.Click += (s, e) => { ReloadDevices(); ReloadTable(); };
            top.Controls.Add(btnRefresh);
            var btnExport = new FlatButton("导出 CSV") { Location = new Point(554, 8), Width = 90, Height = 28 };
            btnExport.Click += (s, e) => ExportCsv();
            top.Controls.Add(btnExport);
            var btnOpen = new FlatButton("打开数据目录") { Location = new Point(652, 8), Width = 112, Height = 28 };
            btnOpen.Click += (s, e) => { try { System.Diagnostics.Process.Start("explorer.exe", LocalStore.DataDir); } catch { } };
            top.Controls.Add(btnOpen);

            top.Controls.Add(new Label { Text = "查找", AutoSize = true, Location = new Point(2, 51), ForeColor = Skin.Muted });
            _search = new TextBox { Location = new Point(48, 47), Width = 280 };
            _search.TextChanged += (s, e) => ApplyFilter();
            top.Controls.Add(_search);
            top.Controls.Add(new Label
            {
                Text = "可查设备 / 工号 / 姓名 / 卡号 / 权限",
                AutoSize = true,
                Location = new Point(340, 51),
                ForeColor = Skin.Muted,
                Font = Skin.FontUi(8.5f)
            });

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = true,
                AutoGenerateColumns = true,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            };
            Skin.StyleGrid(_grid);

            card.Controls.Add(_grid);
            card.Controls.Add(top);
            Controls.Add(card);
            Controls.Add(header);
        }

        private void ReloadDevices()
        {
            _loading = true;
            try
            {
                var summary = LocalStore.GetDevicePeopleSummary();
                var wanted = _deviceCombo.SelectedIndex >= 0 && _deviceCombo.SelectedIndex < _keys.Count
                    ? _keys[_deviceCombo.SelectedIndex] : _initialKey;
                _keys.Clear();
                _deviceCombo.Items.Clear();
                _deviceCombo.Items.Add("全部设备");
                _keys.Add("");
                int total = 0;
                foreach (DataRow r in summary.Rows)
                {
                    int n = r["count"] == DBNull.Value ? 0 : Convert.ToInt32(r["count"]);
                    total += n;
                    _deviceCombo.Items.Add(r["device_label"] + " · " + n + " 人");
                    _keys.Add(Convert.ToString(r["device_key"]));
                }
                int select = 0;
                if (!string.IsNullOrEmpty(wanted))
                {
                    for (int i = 1; i < _keys.Count; i++)
                        if (string.Equals(_keys[i], wanted, StringComparison.OrdinalIgnoreCase)) { select = i; break; }
                }
                _deviceCombo.SelectedIndex = select;
                if (_deviceCombo.Items.Count == 1) _deviceCombo.Items[0] = "全部设备 · " + total + " 人";
            }
            finally { _loading = false; }
        }

        private void ReloadTable()
        {
            var key = _deviceCombo.SelectedIndex >= 0 && _deviceCombo.SelectedIndex < _keys.Count
                ? _keys[_deviceCombo.SelectedIndex] : "";
            _table = LocalStore.GetDevicePeopleTable(key);
            _grid.DataSource = _table;
            if (_grid.Columns.Count > 0)
            {
                SetWeight("设备", 130);
                SetWeight("IP", 100);
                SetWeight("工号", 70);
                SetWeight("姓名", 82);
                SetWeight("卡号", 84);
                SetWeight("权限", 60);
                SetWeight("启用", 54);
                SetWeight("密码", 72);
                SetWeight("下载时间", 138);
            }
            ApplyFilter();
        }

        private void SetWeight(string name, int weight)
        {
            if (_grid.Columns[name] != null) _grid.Columns[name].FillWeight = weight;
        }

        private void ApplyFilter()
        {
            if (_table == null) return;
            var q = _search == null ? "" : _search.Text.Trim();
            if (q.Length == 0) _table.DefaultView.RowFilter = "";
            else
            {
                var safe = q.Replace("'", "''");
                _table.DefaultView.RowFilter = string.Format(
                    "设备 LIKE '%{0}%' OR IP LIKE '%{0}%' OR 工号 LIKE '%{0}%' OR 姓名 LIKE '%{0}%' OR 卡号 LIKE '%{0}%' OR 权限 LIKE '%{0}%'", safe);
            }
            _count.Text = _table.DefaultView.Count + " 人";
        }

        private void ExportCsv()
        {
            if (_table == null) return;
            using (var dlg = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "本地设备人员_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                var rows = new List<string[]>();
                foreach (DataRowView row in _table.DefaultView)
                    rows.Add(new[]
                    {
                        CsvUtil.Escape(row["设备"]), CsvUtil.Escape(row["IP"]), CsvUtil.Escape(row["工号"]),
                        CsvUtil.Escape(row["姓名"]), CsvUtil.Escape(row["卡号"]), CsvUtil.Escape(row["权限"]),
                        CsvUtil.Escape(row["启用"]), CsvUtil.Escape(row["密码"]), CsvUtil.Escape(row["下载时间"])
                    });
                CsvUtil.WriteFile(dlg.FileName, "设备,IP,工号,姓名,卡号,权限,启用,密码,下载时间", rows);
                MessageBox.Show("已导出：" + dlg.FileName);
            }
        }
    }
}

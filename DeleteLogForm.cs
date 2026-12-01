using System;
using System.Data;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using ZKAttendanceCleaner.Core;
using ZKAttendanceCleaner.Ui;

namespace ZKAttendanceCleaner
{
    /// <summary>删除日志：按设备查看在哪个设备删除了哪些人、成功还是失败。</summary>
    public class DeleteLogForm : Form
    {
        private DataGridView _grid;
        private TextBox _search;
        private Label _count;
        private DataTable _table;

        public DeleteLogForm()
        {
            Text = "删除日志";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1040, 640);
            MinimumSize = new Size(900, 540);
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
                Text = "记录每台设备实际删除的人员、结果与时间；数据保存在本地 SQLite。",
                Font = Skin.FontUi(9f),
                ForeColor = Skin.Muted,
                AutoSize = true,
                Location = new Point(22, 40)
            });

            var card = new Card("") { Dock = DockStyle.Fill, Padding = new Padding(14, 42, 14, 12) };
            var top = new Panel { Dock = DockStyle.Top, Height = 38 };
            top.Controls.Add(new Label { Text = "查找", AutoSize = true, Location = new Point(2, 10), ForeColor = Skin.Muted });
            _search = new TextBox { Location = new Point(48, 6), Width = 280 };
            _search.TextChanged += (s, e) => ApplyFilter();
            top.Controls.Add(_search);
            _count = new Label { Text = "0 条", AutoSize = true, Location = new Point(344, 10), ForeColor = Skin.Accent };
            top.Controls.Add(_count);
            var btnRefresh = new FlatButton("刷新") { Location = new Point(430, 4), Width = 76, Height = 28 };
            btnRefresh.Click += (s, e) => Reload();
            top.Controls.Add(btnRefresh);
            var btnExport = new FlatButton("导出 CSV") { Location = new Point(514, 4), Width = 90, Height = 28 };
            btnExport.Click += (s, e) => ExportCsv();
            top.Controls.Add(btnExport);
            var btnOpen = new FlatButton("打开数据目录") { Location = new Point(612, 4), Width = 112, Height = 28 };
            btnOpen.Click += (s, e) =>
            {
                try { System.Diagnostics.Process.Start("explorer.exe", LocalStore.DataDir); } catch { }
            };
            top.Controls.Add(btnOpen);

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
            _table = LocalStore.GetDeleteLogs();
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
                _grid.Columns["batch_id"].FillWeight = 110;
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
                var sb = new StringBuilder();
                sb.AppendLine("批次,设备,IP,登记号,姓名,结果,说明,时间");
                foreach (DataRowView row in _table.DefaultView)
                {
                    sb.AppendLine(string.Join(",", new[]
                    {
                        Csv(row["batch_id"]), Csv(row["device"]), Csv(row["ip"]), Csv(row["enroll"]),
                        Csv(row["staff_name"]), Csv(row["status"]), Csv(row["message"]), Csv(row["created_at"])
                    }));
                }
                File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
                MessageBox.Show("已导出：" + dlg.FileName);
            }
        }

        private static string Csv(object value)
        {
            var s = value == null ? "" : value.ToString();
            if (s.Contains(",") || s.Contains("\"") || s.Contains("\r") || s.Contains("\n"))
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }
    }
}

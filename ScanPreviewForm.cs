using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using ZKAttendanceCleaner.Core;
using ZKAttendanceCleaner.Ui;

namespace ZKAttendanceCleaner
{
    /// <summary>清理前预检结果窗口：列出设备上将被删除的登记号，只读不删。</summary>
    public class ScanPreviewForm : Form
    {
        private readonly List<CleanPlanItem> _items;
        private readonly DataGridView _grid;

        public ScanPreviewForm(List<CleanPlanItem> items, string summary)
        {
            _items = items ?? new List<CleanPlanItem>();
            Text = "待删除人员预检 - 共 " + _items.Count + " 条";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(980, 560);
            MinimumSize = new Size(760, 420);
            BackColor = Skin.Bg;
            Font = Skin.FontUi(9.5f);

            var header = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = Skin.Surface, Padding = new Padding(20, 12, 20, 8) };
            var title = new Label
            {
                Text = "待删除人员预检",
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
                Location = new Point(22, 36)
            };
            header.Controls.Add(title);
            header.Controls.Add(sub);

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AutoGenerateColumns = false,
                AllowUserToAddRows = false,
                ReadOnly = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = true,
                RowHeadersVisible = false
            };
            Add("Device", "设备", 200);
            Add("Ip", "IP", 108);
            Add("EmpId", "工号", 84);
            Add("StaffName", "名单姓名", 96);
            Add("CardNo", "卡号", 100);
            Add("DeviceUserName", "设备内姓名", 100);
            Add("Enroll", "登记号", 84);
            Add("Status", "预检结论", 260);
            foreach (DataGridViewColumn col in _grid.Columns)
            {
                col.FillWeight = Math.Max(70, col.Width);
                col.MinimumWidth = 70;
            }
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            Skin.StyleGrid(_grid);
            _grid.DataSource = _items;

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 56, BackColor = Skin.Surface, Padding = new Padding(16, 10, 16, 10) };
            var tip = new Label
            {
                Text = "说明：预检只读取设备人员，不删除任何数据；“将删除”表示按当前规则会命中离职名单。",
                AutoSize = true,
                ForeColor = Skin.Muted,
                Location = new Point(16, 18)
            };
            var btnExport = new FlatButton("导出预检 CSV", false) { Width = 120, Height = 32, Dock = DockStyle.Right, Margin = new Padding(8, 0, 0, 0) };
            btnExport.Click += (s, e) => ExportCsv();
            var btnClose = new FlatButton("关闭", true) { Width = 90, Height = 32, Dock = DockStyle.Right };
            btnClose.Click += (s, e) => Close();
            bottom.Controls.Add(tip);
            bottom.Controls.Add(btnExport);
            bottom.Controls.Add(btnClose);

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
                var col = _grid.Columns[e.ColumnIndex].DataPropertyName;
                if (col != "Status") return;
                var text = Convert.ToString(e.Value) ?? "";
                if (text.StartsWith("将删除")) e.CellStyle.ForeColor = Skin.Danger;
                else if (text.StartsWith("设备内无")) e.CellStyle.ForeColor = Skin.Muted;
            };
        }

        private void Add(string prop, string header, int width)
        {
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = prop, DataPropertyName = prop, HeaderText = header, Width = width });
        }

        private void ExportCsv()
        {
            using (var dlg = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "待删人员预检.csv" })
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
                MessageBox.Show("已导出：" + dlg.FileName, "导出");
            }
        }

        private static string Csv(string v)
        {
            v = v ?? "";
            return "\"" + v.Replace("\"", "\"\"") + "\"";
        }
    }
}

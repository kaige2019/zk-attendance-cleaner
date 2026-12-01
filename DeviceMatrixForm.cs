using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using ZKAttendanceCleaner.Core;
using ZKAttendanceCleaner.Ui;

namespace ZKAttendanceCleaner
{
    /// <summary>人员 × 设备差异矩阵：一眼看出哪些在职人员在哪台设备上缺失。</summary>
    public class DeviceMatrixForm : Form
    {
        private readonly List<Staff> _staff;
        private readonly List<Device> _devices;
        private DataGridView _grid;
        private Label _status;
        private Button _refresh;
        private DataTable _table;
        private List<string> _deviceKeys = new List<string>();
        private List<string> _deviceHeaders = new List<string>();

        public DeviceMatrixForm(List<Staff> staff, List<Device> devices)
        {
            _staff = staff ?? new List<Staff>();
            _devices = devices ?? new List<Device>();
            Text = "人员与设备差异矩阵";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1180, 720);
            MinimumSize = new Size(960, 600);
            BackColor = Skin.Bg;
            Font = Skin.FontUi(9.5f);
            BuildUi();
            Shown += (s, e) => RefreshMatrix();
        }

        private void BuildUi()
        {
            var header = new Panel { Dock = DockStyle.Top, Height = 68, BackColor = Skin.Surface };
            header.Controls.Add(new Label
            {
                Text = "人员与设备差异矩阵",
                Font = Skin.FontUi(15f, FontStyle.Bold),
                ForeColor = Skin.Text,
                AutoSize = true,
                Location = new Point(20, 10)
            });
            header.Controls.Add(new Label
            {
                Text = "在职人员 × 启用设备：✓=设备已有，—=设备缺失；只读，不修改设备。",
                Font = Skin.FontUi(9f),
                ForeColor = Skin.Muted,
                AutoSize = true,
                Location = new Point(22, 40)
            });

            var card = new Card("") { Dock = DockStyle.Fill, Padding = new Padding(14, 42, 14, 12) };
            var top = new Panel { Dock = DockStyle.Top, Height = 40 };
            _refresh = new FlatButton("刷新矩阵") { Location = new Point(0, 3), Width = 100, Height = 29 };
            _refresh.Click += (s, e) => RefreshMatrix();
            top.Controls.Add(_refresh);
            var btnExport = new FlatButton("导出 CSV") { Location = new Point(108, 3), Width = 94, Height = 29 };
            btnExport.Click += (s, e) => ExportCsv();
            top.Controls.Add(btnExport);
            var btnClose = new FlatButton("关闭") { Location = new Point(210, 3), Width = 76, Height = 29 };
            btnClose.Click += (s, e) => Close();
            top.Controls.Add(btnClose);
            _status = new Label { Text = "就绪", AutoSize = true, Location = new Point(300, 9), ForeColor = Skin.Muted };
            top.Controls.Add(_status);

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = true,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
                BackgroundColor = Skin.Surface
            };
            Skin.StyleGrid(_grid);
            _grid.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 4) return;
                var value = e.Value == null ? "" : e.Value.ToString();
                if (value == "—") e.CellStyle.ForeColor = Skin.Danger;
                else if (value == "✓") e.CellStyle.ForeColor = Skin.Success;
            };

            card.Controls.Add(_grid);
            card.Controls.Add(top);
            Controls.Add(card);
            Controls.Add(header);
        }

        private void RefreshMatrix()
        {
            if (_staff.Count == 0)
            {
                _status.Text = "没有在职人员，请先打开「在职人员清单」或读取数据源。";
                _status.ForeColor = Skin.Danger;
                return;
            }
            if (_devices.Count == 0)
            {
                _status.Text = "没有启用的设备。";
                _status.ForeColor = Skin.Danger;
                return;
            }

            _refresh.Enabled = false;
            _status.Text = "正在读取 " + _devices.Count + " 台设备人员，请稍候…";
            _status.ForeColor = Skin.Muted;
            var devices = _devices.ToList();
            var staff = _staff.ToList();
            Task.Run(() =>
            {
                var map = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
                var errors = new List<string>();
                var keys = new List<string>();
                foreach (var d in devices)
                {
                    var key = d.Ip + ":" + d.Port;
                    keys.Add(key);
                    var ids = ZkDevice.RunSta(() =>
                    {
                        ZkDevice zk = null;
                        try
                        {
                            zk = new ZkDevice();
                            if (!zk.Connect(d.Ip, d.Port, d.CommPassword)) return new HashSet<string>();
                            return new HashSet<string>(zk.ListUsers().Select(u => u.EnrollNumber), StringComparer.OrdinalIgnoreCase);
                        }
                        catch { return new HashSet<string>(); }
                        finally { if (zk != null) zk.Dispose(); }
                    });
                    map[key] = ids;
                    if (ids.Count == 0) errors.Add(d.Display);
                }
                UiThread.Post(this, () => BuildTable(staff, devices, keys, map, errors));
            });
        }

        private void BuildTable(List<Staff> staff, List<Device> devices, List<string> keys,
            Dictionary<string, HashSet<string>> map, List<string> errors)
        {
            _deviceKeys = keys;
            _table = new DataTable();
            _deviceHeaders = new List<string>();
            _table.Columns.Add("工号", typeof(string));
            _table.Columns.Add("姓名", typeof(string));
            _table.Columns.Add("部门", typeof(string));
            _table.Columns.Add("本地指纹", typeof(string));
            for (int i = 0; i < devices.Count; i++)
                _table.Columns.Add("D" + i, typeof(string));
            _table.Columns.Add("缺失设备", typeof(int));

            foreach (var st in staff)
            {
                var row = _table.NewRow();
                row["工号"] = st.EmpId;
                row["姓名"] = st.Name;
                row["部门"] = st.Department;
                int fp = LocalStore.CountFingerprintsForEnroll(st.EmpId);
                row["本地指纹"] = fp > 0 ? fp + " 枚" : "无";
                int missing = 0;
                for (int i = 0; i < devices.Count; i++)
                {
                    var has = map[keys[i]].Contains(st.EmpId);
                    row["D" + i] = has ? "✓" : "—";
                    if (!has) missing++;
                }
                row["缺失设备"] = missing;
                _table.Rows.Add(row);
            }

            _grid.DataSource = _table;
            _grid.Columns["工号"].Width = 80;
            _grid.Columns["姓名"].Width = 92;
            _grid.Columns["部门"].Width = 110;
            _grid.Columns["本地指纹"].Width = 82;
            for (int i = 0; i < devices.Count; i++)
            {
                var col = _grid.Columns["D" + i];
                var header = devices[i].Name + " " + devices[i].Ip;
                _deviceHeaders.Add(header);
                col.HeaderText = devices[i].Name + "\n" + devices[i].Ip;
                col.Width = 106;
                col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            }
            _grid.Columns["缺失设备"].Width = 86;
            _grid.Columns["缺失设备"].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;

            _refresh.Enabled = true;
            _status.Text = "共 " + staff.Count + " 人 · " + devices.Count + " 台设备" +
                (errors.Count == 0 ? "" : " · 读取失败/为空：" + string.Join("、", errors.ToArray()));
            _status.ForeColor = errors.Count == 0 ? Skin.Success : Skin.Danger;
        }

        private void ExportCsv()
        {
            if (_table == null || _table.Rows.Count == 0) { MessageBox.Show("暂无可导出的矩阵数据。"); return; }
            using (var dlg = new SaveFileDialog
            {
                Filter = "CSV|*.csv",
                FileName = "人员设备差异_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv"
            })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                var rows = new List<string[]>();
                foreach (DataRow r in _table.Rows)
                {
                    var values = new List<string>();
                    foreach (DataColumn c in _table.Columns) values.Add(CsvUtil.Escape(r[c]));
                    rows.Add(values.ToArray());
                }
                var parts = new List<string> { "工号", "姓名", "部门", "本地指纹" };
                parts.AddRange(_deviceHeaders);
                parts.Add("缺失设备");
                CsvUtil.WriteFile(dlg.FileName, string.Join(",", parts.Select(CsvUtil.Escape).ToArray()), rows);
                MessageBox.Show("已导出：" + dlg.FileName);
            }
        }
    }
}

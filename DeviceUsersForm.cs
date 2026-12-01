using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using ZKAttendanceCleaner.Core;

namespace ZKAttendanceCleaner
{
    /// <summary>设备人员清单窗口（替代原来只弹 MessageBox 的做法）。</summary>
    public class DeviceUsersForm : Form
    {
        private readonly Device _device;
        private DataGridView _grid;
        private Label _state;
        private List<ZkUser> _users = new List<ZkUser>();

        public DeviceUsersForm(Device device)
        {
            _device = device;
            Text = "设备人员清单 - " + device.Display;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(640, 460);
            MinimumSize = new Size(520, 380);
            Font = new Font("微软雅黑", 9f);

            var top = new Panel { Dock = DockStyle.Top, Height = 46, Padding = new Padding(8, 8, 8, 4) };
            _state = new Label { Text = "正在读取…", AutoSize = true, Location = new Point(10, 15) };
            top.Controls.Add(_state);
            var btnRefresh = new Button { Text = "重新读取", Width = 90, Height = 26, Location = new Point(440, 8), Anchor = AnchorStyles.Top | AnchorStyles.Right };
            btnRefresh.Click += (s, e) => LoadUsers();
            var btnExport = new Button { Text = "导出 CSV", Width = 90, Height = 26, Location = new Point(536, 8), Anchor = AnchorStyles.Top | AnchorStyles.Right };
            btnExport.Click += (s, e) => ExportCsv();
            top.Controls.Add(btnRefresh);
            top.Controls.Add(btnExport);

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AutoGenerateColumns = false,
                AllowUserToAddRows = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                BackgroundColor = Color.White
            };
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "EnrollNumber", HeaderText = "登记号", Width = 120 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Name", HeaderText = "姓名", Width = 180 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Privilege", HeaderText = "权限", Width = 80 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Enabled", HeaderText = "启用", Width = 80 });
            _grid.CellFormatting += (s, e) =>
            {
                if (e.ColumnIndex == 3 && e.Value is bool)
                {
                    e.Value = ((bool)e.Value) ? "是" : "否";
                    e.FormattingApplied = true;
                }
            };
            var menu = new ContextMenuStrip();
            var miAll = new ToolStripMenuItem("全选");
            miAll.Click += (s, e) => _grid.SelectAll();
            menu.Items.Add(miAll);
            _grid.ContextMenuStrip = menu;

            Controls.Add(_grid);
            Controls.Add(top);
            Load += (s, e) => LoadUsers();
        }

        private void LoadUsers()
        {
            _state.Text = "正在读取…";
            _grid.DataSource = null;
            Task.Run(() =>
            {
                var result = ZkDevice.RunSta(() =>
                {
                    ZkDevice zk = null;
                    try
                    {
                        zk = new ZkDevice();
                        if (!zk.Connect(_device.Ip, _device.Port, _device.CommPassword))
                            return new Tuple<List<ZkUser>, string>(null, "连接失败，错误码=" + zk.LastErrorCode);

                        var info = zk.ReadInfo();
                        _device.Serial = info.Serial;
                        _device.Model = info.ProductCode;
                        var users = zk.ListUsers();
                        return new Tuple<List<ZkUser>, string>(users, null);
                    }
                    catch (Exception ex)
                    {
                        return new Tuple<List<ZkUser>, string>(null, "异常：" + ex.Message);
                    }
                    finally
                    {
                        if (zk != null) zk.Dispose();
                    }
                });

                if (IsDisposed) return;
                BeginInvoke((Action)(() =>
                {
                    if (result.Item1 == null)
                    {
                        _state.Text = result.Item2;
                        return;
                    }
                    _users = result.Item1;
                    _grid.DataSource = new BindingSource { DataSource = _users };
                    _state.Text = string.Format("{0}（{1}）人员 {2} 人 · 序列号 {3}",
                        _device.Ip, _device.Model, _users.Count, _device.Serial);
                    _device.State = "已连接";
                }));
            });
        }

        private void ExportCsv()
        {
            if (_users.Count == 0) { MessageBox.Show("暂无可导出的数据"); return; }
            using (var dlg = new SaveFileDialog
            {
                Filter = "CSV 文件|*.csv",
                FileName = "人员清单_" + _device.Ip + "_" + DateTime.Now.ToString("yyyyMMdd") + ".csv"
            })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                var sb = new StringBuilder();
                sb.AppendLine("登记号,姓名,权限,启用");
                foreach (var u in _users)
                    sb.AppendLine(string.Join(",", u.EnrollNumber, "\"" + (u.Name ?? "").Replace("\"", "'") + "\"", u.Privilege, u.Enabled ? "是" : "否"));
                File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
                MessageBox.Show("已导出：" + dlg.FileName);
            }
        }
    }
}

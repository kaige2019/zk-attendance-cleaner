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
    /// <summary>把人员（名单 / CSV / Excel / 自定义单条）上传到指定设备。</summary>
    public class UploadUsersForm : Form
    {
        private readonly List<Device> _devices;
        private readonly List<Staff> _staff;
        private readonly List<Staff> _pending = new List<Staff>();

        private ComboBox cmbDevice;
        private CheckBox chkAllDevices;
        private RadioButton rbCurrent, rbFile, rbCustom;
        private TextBox txtFile, txtId, txtName, txtPwd;
        private ComboBox cmbPrivilege;
        private CheckBox chkEnabled;
        private RadioButton rbSkip, rbOverwrite;
        private DataGridView gridPending;
        private Label lblCount, lblStatus;
        private RichTextBox rtbLog;
        private Button btnUpload;

        public UploadUsersForm(List<Device> devices, List<Staff> staff)
        {
            _devices = devices ?? new List<Device>();
            _staff = staff ?? new List<Staff>();

            Text = "上传人员到设备";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(960, 720);
            MinimumSize = new Size(860, 620);
            BackColor = Skin.Bg;
            Font = Skin.FontUi(9.5f);

            BuildUi();
        }

        private void BuildUi()
        {
            var header = new Panel { Dock = DockStyle.Top, Height = 68, BackColor = Skin.Surface, Padding = new Padding(20, 12, 20, 8) };
            header.Controls.Add(new Label
            {
                Text = "上传人员到设备",
                Font = Skin.FontUi(15f, FontStyle.Bold),
                ForeColor = Skin.Text,
                AutoSize = true,
                Location = new Point(20, 10)
            });
            header.Controls.Add(new Label
            {
                Text = "第 1 步 选设备 → 第 2 步 选来源并加入清单 → 第 3 步 核对清单 → 第 4 步 上传",
                Font = Skin.FontUi(9f),
                ForeColor = Skin.Muted,
                AutoSize = true,
                Location = new Point(22, 40)
            });

            // 目标与来源卡片
            var topCard = new Card("目标设备与数据来源") { Dock = DockStyle.Top, Height = 214, Padding = new Padding(0) };
            topCard.Controls.Add(new Label { Text = "目标设备", AutoSize = true, Location = new Point(18, 44), ForeColor = Skin.Muted });
            cmbDevice = new ComboBox { Location = new Point(96, 40), Width = 420, DropDownStyle = ComboBoxStyle.DropDownList };
            foreach (var d in _devices) cmbDevice.Items.Add(d.Display);
            if (cmbDevice.Items.Count > 0) cmbDevice.SelectedIndex = 0;
            topCard.Controls.Add(cmbDevice);
            chkAllDevices = new CheckBox { Text = "上传到全部已启用设备", AutoSize = true, Location = new Point(540, 42) };
            topCard.Controls.Add(chkAllDevices);

            topCard.Controls.Add(new Label { Text = "数据来源", AutoSize = true, Location = new Point(18, 84), ForeColor = Skin.Muted });
            rbCurrent = new RadioButton { Text = "当前名单（" + _staff.Count + " 人）", AutoSize = true, Location = new Point(96, 82), Checked = true };
            rbCurrent.CheckedChanged += (s, e) => SyncSourceState();
            topCard.Controls.Add(rbCurrent);
            rbFile = new RadioButton { Text = "Excel / CSV 文件", AutoSize = true, Location = new Point(270, 82) };
            rbFile.CheckedChanged += (s, e) => SyncSourceState();
            topCard.Controls.Add(rbFile);
            rbCustom = new RadioButton { Text = "自定义单条", AutoSize = true, Location = new Point(430, 82) };
            rbCustom.CheckedChanged += (s, e) => SyncSourceState();
            topCard.Controls.Add(rbCustom);

            // 文件行
            txtFile = new TextBox { Location = new Point(96, 116), Width = 330 };
            topCard.Controls.Add(txtFile);
            var btnBrowse = new FlatButton("浏览…") { Location = new Point(432, 114), Width = 72, Height = 28 };
            btnBrowse.Click += (s, e) =>
            {
                using (var dlg = new OpenFileDialog { Filter = "名单文件|*.xlsx;*.xls;*.csv|所有文件|*.*" })
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK) txtFile.Text = dlg.FileName;
                }
            };
            topCard.Controls.Add(btnBrowse);
            var btnLoadFile = new FlatButton("读取并加入清单") { Location = new Point(512, 114), Width = 126, Height = 28 };
            btnLoadFile.Click += (s, e) => LoadFile();
            topCard.Controls.Add(btnLoadFile);
            var btnLoadCurrent = new FlatButton("把当前名单加入清单") { Location = new Point(646, 114), Width = 140, Height = 28 };
            btnLoadCurrent.Click += (s, e) => AddCurrentStaff();
            topCard.Controls.Add(btnLoadCurrent);

            // 自定义行
            topCard.Controls.Add(new Label { Text = "工号", AutoSize = true, Location = new Point(18, 166), ForeColor = Skin.Muted });
            txtId = new TextBox { Location = new Point(60, 162), Width = 80 };
            topCard.Controls.Add(txtId);
            topCard.Controls.Add(new Label { Text = "姓名", AutoSize = true, Location = new Point(150, 166), ForeColor = Skin.Muted });
            txtName = new TextBox { Location = new Point(186, 162), Width = 110 };
            topCard.Controls.Add(txtName);
            topCard.Controls.Add(new Label { Text = "密码(可空)", AutoSize = true, Location = new Point(306, 166), ForeColor = Skin.Muted });
            txtPwd = new TextBox { Location = new Point(382, 162), Width = 90 };
            topCard.Controls.Add(txtPwd);
            topCard.Controls.Add(new Label { Text = "权限", AutoSize = true, Location = new Point(482, 166), ForeColor = Skin.Muted });
            cmbPrivilege = new ComboBox { Location = new Point(520, 160), Width = 96, DropDownStyle = ComboBoxStyle.DropDownList };
            cmbPrivilege.Items.AddRange(new object[] { "0 普通", "3 管理员" });
            cmbPrivilege.SelectedIndex = 0;
            topCard.Controls.Add(cmbPrivilege);
            chkEnabled = new CheckBox { Text = "启用", AutoSize = true, Location = new Point(626, 164), Checked = true };
            topCard.Controls.Add(chkEnabled);
            var btnAddCustom = new FlatButton("加入清单", true) { Location = new Point(696, 158), Width = 90, Height = 30 };
            btnAddCustom.Click += (s, e) => AddCustomRow();
            topCard.Controls.Add(btnAddCustom);

            // 清单卡片
            var listCard = new Card("待上传清单") { Dock = DockStyle.Fill, Padding = new Padding(14, 40, 14, 12) };
            lblCount = new Label { Text = "0 人", AutoSize = true, Location = new Point(118, 12), ForeColor = Skin.Accent, Font = Skin.FontUi(9.5f, FontStyle.Bold) };
            listCard.Controls.Add(lblCount);
            gridPending = new DataGridView
            {
                Dock = DockStyle.Fill,
                AutoGenerateColumns = false,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = true,
                BackgroundColor = Skin.Surface
            };
            gridPending.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "EmpId", HeaderText = "工号", Width = 110 });
            gridPending.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Name", HeaderText = "姓名", Width = 150 });
            gridPending.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Password", HeaderText = "密码", Width = 90 });
            gridPending.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Privilege", HeaderText = "权限", Width = 70 });
            gridPending.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "State", HeaderText = "状态", Width = 90 });
            foreach (DataGridViewColumn col in gridPending.Columns)
            {
                col.FillWeight = Math.Max(60, col.Width);
                col.MinimumWidth = 70;
            }
            gridPending.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            Skin.StyleGrid(gridPending);
            var pendingMenu = new ContextMenuStrip();
            var miPendingAll = new ToolStripMenuItem("全选");
            miPendingAll.Click += (s, e) => gridPending.SelectAll();
            pendingMenu.Items.Add(miPendingAll);
            gridPending.ContextMenuStrip = pendingMenu;
            gridPending.DataSource = _pending;
            listCard.Controls.Add(gridPending);

            // 底部执行卡片
            var bottomCard = new Card("") { Dock = DockStyle.Bottom, Height = 192, Padding = new Padding(14, 48, 14, 12) };
            bottomCard.Controls.Add(new Label { Text = "已存在人员", AutoSize = true, Location = new Point(18, 14), ForeColor = Skin.Muted });
            rbSkip = new RadioButton { Text = "跳过（推荐）", AutoSize = true, Location = new Point(96, 12), Checked = true };
            bottomCard.Controls.Add(rbSkip);
            rbOverwrite = new RadioButton { Text = "覆盖姓名/权限", AutoSize = true, Location = new Point(210, 12) };
            bottomCard.Controls.Add(rbOverwrite);

            btnUpload = new FlatButton("开始上传（" + "0" + " 条）", true) { Location = new Point(330, 8), Width = 150, Height = 32 };
            btnUpload.Click += (s, e) => StartUpload();
            bottomCard.Controls.Add(btnUpload);
            var btnClose = new FlatButton("关闭") { Location = new Point(490, 8), Width = 80, Height = 32 };
            btnClose.Click += (s, e) => Close();
            bottomCard.Controls.Add(btnClose);
            var btnClear = new FlatButton("清空清单") { Location = new Point(580, 8), Width = 90, Height = 32 };
            btnClear.Click += (s, e) => { _pending.Clear(); RefreshPendingGrid(); };
            bottomCard.Controls.Add(btnClear);
            lblStatus = new Label { Text = "就绪", AutoSize = true, Location = new Point(686, 16), ForeColor = Skin.Muted };
            bottomCard.Controls.Add(lblStatus);

            rtbLog = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = Color.FromArgb(250, 251, 253),
                Font = Skin.FontMono(9f),
                WordWrap = false
            };
            bottomCard.Controls.Add(rtbLog);

            var body = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 12), ColumnCount = 1, RowCount = 5 };
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 214));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 192));
            body.Controls.Add(topCard, 0, 0);
            body.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 1);
            body.Controls.Add(listCard, 0, 2);
            body.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 3);
            body.Controls.Add(bottomCard, 0, 4);

            Controls.Add(body);
            Controls.Add(header);

            SyncSourceState();
        }

        private void SyncSourceState()
        {
            txtFile.Enabled = rbFile.Checked;
            txtId.Enabled = txtName.Enabled = txtPwd.Enabled = cmbPrivilege.Enabled = chkEnabled.Enabled = rbCustom.Checked;
        }

        private void AddCurrentStaff()
        {
            if (_staff.Count == 0)
            {
                MessageBox.Show("当前名单为空，请先在“数据源”页读取名单。", "提示");
                return;
            }
            foreach (var s in _staff) AddPending(s.EmpId, s.Name, s.CardNo);
            RefreshPendingGrid();
        }

        private void LoadFile()
        {
            if (string.IsNullOrWhiteSpace(txtFile.Text) || !File.Exists(txtFile.Text))
            {
                MessageBox.Show("请先选择名单文件", "提示");
                return;
            }
            try
            {
                var list = StaffSource.FromFile(txtFile.Text);
                foreach (var s in list) AddPending(s.EmpId, s.Name, s.CardNo);
                RefreshPendingGrid();
                Log("从文件读取 " + list.Count + " 人：" + txtFile.Text);
            }
            catch (Exception ex)
            {
                MessageBox.Show("读取失败：" + ex.Message, "错误");
            }
        }

        private void AddCustomRow()
        {
            var id = txtId.Text.Trim();
            if (id.Length == 0) { MessageBox.Show("请填写工号（设备登记号）", "提示"); return; }
            var st = new Staff
            {
                EmpId = id,
                Name = txtName.Text.Trim(),
                CardNo = "",
                State = "在职",
                Password = txtPwd.Text,
                Privilege = cmbPrivilege.SelectedIndex == 1 ? 3 : 0,
                Enabled = chkEnabled.Checked
            };
            _pending.Add(st);
            RefreshPendingGrid();
            txtId.Clear(); txtName.Clear(); txtPwd.Clear();
            Log("加入自定义：" + id + " " + st.Name + "，权限 " + (cmbPrivilege.SelectedIndex == 1 ? "3 管理员" : "0 普通"));
        }

        private void AddPending(string id, string name, string card)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            if (_pending.Any(p => string.Equals(p.EmpId, id, StringComparison.OrdinalIgnoreCase))) return;
            _pending.Add(new Staff { EmpId = id.Trim(), Name = name ?? "", CardNo = card ?? "", State = "待上传", Enabled = true });
        }

        private void RefreshPendingGrid()
        {
            gridPending.DataSource = null;
            gridPending.DataSource = _pending;
            lblCount.Text = _pending.Count + " 人";
            btnUpload.Text = "开始上传（" + _pending.Count + " 条）";
        }

        private void StartUpload()
        {
            if (_pending.Count == 0) { MessageBox.Show("待上传清单为空", "提示"); return; }
            var targets = chkAllDevices.Checked
                ? _devices.Where(d => d.Enabled).ToList()
                : _devices.Where(d => d.Display == Convert.ToString(cmbDevice.SelectedItem)).ToList();
            if (targets.Count == 0) { MessageBox.Show("没有可用的目标设备", "提示"); return; }

            var skipExisting = rbSkip.Checked;

            btnUpload.Enabled = false;
            lblStatus.Text = "上传中…";
            rtbLog.Clear();

            Task.Run(() =>
            {
                int okCount = 0, failCount = 0, skipCount = 0;
                foreach (var dev in targets)
                {
                    var results = ZkDevice.RunSta(() =>
                    {
                        var rows = new List<UploadResult>();
                        ZkDevice zk = null;
                        try
                        {
                            zk = new ZkDevice();
                            if (!zk.Connect(dev.Ip, dev.Port, dev.CommPassword))
                            {
                                var r = new UploadResult { Device = dev.Display, Result = "连接失败", Message = "错误码=" + zk.LastErrorCode };
                                rows.Add(r);
                                return rows;
                            }
                            var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            foreach (var u in zk.ListUsers())
                                if (!string.IsNullOrEmpty(u.EnrollNumber)) existing.Add(u.EnrollNumber);

                            foreach (var st in _pending)
                            {
                                var row = new UploadResult { Device = dev.Display, EmpId = st.EmpId, Name = st.Name };
                                if (existing.Contains(st.EmpId) && skipExisting)
                                {
                                    row.Result = "已存在，跳过";
                                    rows.Add(row);
                                    continue;
                                }
                                string msg;
                                if (zk.WriteUser(st.EmpId, st.Name, st.Password ?? "", st.Privilege,
                                    true, out msg))
                                {
                                    row.Result = existing.Contains(st.EmpId) ? "覆盖成功" : "新增成功";
                                }
                                else
                                {
                                    row.Result = "写入失败";
                                    row.Message = msg;
                                }
                                rows.Add(row);
                            }
                            try { zk.RefreshDataInternal(); } catch { }
                            return rows;
                        }
                        catch (Exception ex)
                        {
                            var errRow = new UploadResult { Device = dev.Display, Result = "异常", Message = ex.Message };
                            var errRows = new List<UploadResult>();
                            errRows.Add(errRow);
                            return errRows;
                        }
                        finally
                        {
                            if (zk != null) zk.Dispose();
                        }
                    });

                    foreach (var r in results)
                    {
                        if (r.Result.Contains("成功")) okCount++;
                        else if (r.Result.Contains("跳过")) skipCount++;
                        else failCount++;
                        SafeLog(r.Device + "  " + r.EmpId + " " + r.Name + "  → " + r.Result +
                            (string.IsNullOrEmpty(r.Message) ? "" : "（" + r.Message + "）"));
                    }
                }

                SafeInvoke(() =>
                {
                    btnUpload.Enabled = true;
                    lblStatus.Text = string.Format("完成：成功 {0}，跳过 {1}，失败 {2}", okCount, skipCount, failCount);
                    lblStatus.ForeColor = failCount > 0 ? Skin.Danger : Skin.Success;
                    MessageBox.Show(lblStatus.Text, "上传完成");
                });
            });
        }

        private void Log(string text)
        {
            rtbLog.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + text + Environment.NewLine);
        }

        private void SafeLog(string text)
        {
            try
            {
                if (IsDisposed) return;
                BeginInvoke((Action)(() => Log(text)));
            }
            catch { }
        }

        private void SafeInvoke(Action action)
        {
            try
            {
                if (IsDisposed) return;
                BeginInvoke(action);
            }
            catch { }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using ZKAttendanceCleaner.Core;
using ZKAttendanceCleaner.Ui;

namespace ZKAttendanceCleaner
{
    /// <summary>把人员（在职清单 / 数据源 / CSV / 自定义）上传到指定设备，可选择并连同本地指纹一起写入。</summary>
    public class UploadUsersForm : Form
    {
        private readonly List<Device> _devices;
        private List<Staff> _staff;
        private readonly AppSettings _settings;
        private readonly List<Staff> _pending = new List<Staff>();

        private ComboBox cmbDevice;
        private CheckBox chkAllDevices;
        private RadioButton rbCurrent, rbFile, rbCustom;
        private TextBox txtFile, txtId, txtName, txtPwd;
        private ComboBox cmbPrivilege;
        private CheckBox chkEnabled, chkOnlyMissing;
        private RadioButton rbSkip, rbOverwrite;
        private DataGridView gridPending;
        private Label lblCount, lblStatus;
        private RichTextBox rtbLog;
        private Button btnUpload;
        private bool _scanDone;

        public UploadUsersForm(List<Device> devices, List<Staff> staff)
            : this(devices, staff, null)
        {
        }

        public UploadUsersForm(List<Device> devices, List<Staff> staff, AppSettings settings)
        {
            _devices = devices ?? new List<Device>();
            _staff = staff ?? new List<Staff>();
            _settings = settings;
            Text = "上传人员到设备";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1060, 780);
            MinimumSize = new Size(940, 700);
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
                Text = "选设备 → 选来源 → 勾选人员 → 只传设备缺失 → 连同本地指纹写入",
                Font = Skin.FontUi(9f),
                ForeColor = Skin.Muted,
                AutoSize = true,
                Location = new Point(22, 40)
            });

            var topCard = new Card("目标设备与数据来源") { Dock = DockStyle.Top, Height = 236, Padding = new Padding(0) };
            topCard.Controls.Add(new Label { Text = "目标设备", AutoSize = true, Location = new Point(18, 46), ForeColor = Skin.Muted });
            cmbDevice = new ComboBox { Location = new Point(96, 42), Width = 386, DropDownStyle = ComboBoxStyle.DropDownList };
            foreach (var d in _devices) cmbDevice.Items.Add(d.Display);
            if (cmbDevice.Items.Count > 0) cmbDevice.SelectedIndex = 0;
            topCard.Controls.Add(cmbDevice);
            chkAllDevices = new CheckBox { Text = "上传到全部启用设备", AutoSize = true, Location = new Point(498, 44) };
            topCard.Controls.Add(chkAllDevices);
            var btnScan = new FlatButton("读取设备已有人员") { Location = new Point(638, 40), Width = 132, Height = 28 };
            btnScan.Click += (s, e) => ScanTargets();
            topCard.Controls.Add(btnScan);

            topCard.Controls.Add(new Label { Text = "数据来源", AutoSize = true, Location = new Point(18, 88), ForeColor = Skin.Muted });
            rbCurrent = new RadioButton { Text = "当前清单（" + _staff.Count + " 人）", AutoSize = true, Location = new Point(96, 86), Checked = true };
            rbCurrent.CheckedChanged += (s, e) => SyncSourceState();
            topCard.Controls.Add(rbCurrent);
            rbFile = new RadioButton { Text = "Excel / CSV 文件", AutoSize = true, Location = new Point(278, 86) };
            rbFile.CheckedChanged += (s, e) => SyncSourceState();
            topCard.Controls.Add(rbFile);
            rbCustom = new RadioButton { Text = "自定义单条", AutoSize = true, Location = new Point(430, 86) };
            rbCustom.CheckedChanged += (s, e) => SyncSourceState();
            topCard.Controls.Add(rbCustom);
            var btnFromDb = new FlatButton("从数据源读在职人员") { Location = new Point(548, 82), Width = 150, Height = 28 };
            btnFromDb.Click += (s, e) => LoadActiveFromSource();
            topCard.Controls.Add(btnFromDb);
            var btnLoadCurrent = new FlatButton("把当前清单加入") { Location = new Point(708, 82), Width = 126, Height = 28 };
            btnLoadCurrent.Click += (s, e) => AddCurrentStaff();
            topCard.Controls.Add(btnLoadCurrent);

            txtFile = new TextBox { Location = new Point(96, 122), Width = 300 };
            topCard.Controls.Add(txtFile);
            var btnBrowse = new FlatButton("浏览…") { Location = new Point(404, 120), Width = 72, Height = 28 };
            btnBrowse.Click += (s, e) =>
            {
                using (var dlg = new OpenFileDialog { Filter = "名单文件|*.xlsx;*.xls;*.csv|所有文件|*.*" })
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK) txtFile.Text = dlg.FileName;
                }
            };
            topCard.Controls.Add(btnBrowse);
            var btnLoadFile = new FlatButton("读取并加入清单") { Location = new Point(484, 120), Width = 126, Height = 28 };
            btnLoadFile.Click += (s, e) => LoadFile();
            topCard.Controls.Add(btnLoadFile);

            topCard.Controls.Add(new Label { Text = "工号", AutoSize = true, Location = new Point(18, 178), ForeColor = Skin.Muted });
            txtId = new TextBox { Location = new Point(60, 174), Width = 80 };
            topCard.Controls.Add(txtId);
            topCard.Controls.Add(new Label { Text = "姓名", AutoSize = true, Location = new Point(150, 178), ForeColor = Skin.Muted });
            txtName = new TextBox { Location = new Point(186, 174), Width = 110 };
            topCard.Controls.Add(txtName);
            topCard.Controls.Add(new Label { Text = "密码", AutoSize = true, Location = new Point(306, 178), ForeColor = Skin.Muted });
            txtPwd = new TextBox { Location = new Point(342, 174), Width = 86 };
            topCard.Controls.Add(txtPwd);
            topCard.Controls.Add(new Label { Text = "权限", AutoSize = true, Location = new Point(438, 178), ForeColor = Skin.Muted });
            cmbPrivilege = new ComboBox { Location = new Point(476, 172), Width = 92, DropDownStyle = ComboBoxStyle.DropDownList };
            cmbPrivilege.Items.AddRange(new object[] { "0 普通", "3 管理员" });
            cmbPrivilege.SelectedIndex = 0;
            topCard.Controls.Add(cmbPrivilege);
            chkEnabled = new CheckBox { Text = "启用", AutoSize = true, Location = new Point(578, 176), Checked = true };
            topCard.Controls.Add(chkEnabled);
            var btnAddCustom = new FlatButton("加入清单", true) { Location = new Point(636, 170), Width = 90, Height = 30 };
            btnAddCustom.Click += (s, e) => AddCustomRow();
            topCard.Controls.Add(btnAddCustom);

            var listCard = new Card("待上传清单") { Dock = DockStyle.Fill, Padding = new Padding(14, 40, 14, 10) };
            var listRoot = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            listRoot.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            listRoot.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var toolbar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 7, RowCount = 1 };
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 74));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            lblCount = new Label { Text = "0 人", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Skin.Accent, Font = Skin.FontUi(9.5f, FontStyle.Bold) };
            toolbar.Controls.Add(lblCount, 0, 0);
            var btnAll = new FlatButton("全选") { Dock = DockStyle.Fill, Height = 28, Margin = new Padding(0, 2, 6, 2) };
            btnAll.Click += (s, e) => SelectPending(true, false);
            toolbar.Controls.Add(btnAll, 1, 0);
            var btnNone = new FlatButton("取消") { Dock = DockStyle.Fill, Height = 28, Margin = new Padding(0, 2, 6, 2) };
            btnNone.Click += (s, e) => SelectPending(false, false);
            toolbar.Controls.Add(btnNone, 2, 0);
            var btnFinger = new FlatButton("仅选有指纹") { Dock = DockStyle.Fill, Height = 28, Margin = new Padding(0, 2, 6, 2) };
            btnFinger.Click += (s, e) => SelectPending(true, true);
            toolbar.Controls.Add(btnFinger, 3, 0);
            var btnMissing = new FlatButton("仅选设备缺失") { Dock = DockStyle.Fill, Height = 28, Margin = new Padding(0, 2, 6, 2) };
            btnMissing.Click += (s, e) => SelectMissing();
            toolbar.Controls.Add(btnMissing, 4, 0);
            var btnPreview = new FlatButton("上传预演") { Dock = DockStyle.Fill, Height = 28, Margin = new Padding(0, 2, 6, 2) };
            btnPreview.Click += (s, e) => PreviewUpload();
            toolbar.Controls.Add(btnPreview, 5, 0);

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
            var chk = new DataGridViewCheckBoxColumn
            {
                Name = "Selected", DataPropertyName = "Selected", HeaderText = "选择",
                Width = 44, FillWeight = 30, MinimumWidth = 42, FlatStyle = FlatStyle.Flat
            };
            gridPending.Columns.Add(chk);
            gridPending.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "EmpId", HeaderText = "工号", Width = 100 });
            gridPending.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Name", HeaderText = "姓名", Width = 120 });
            gridPending.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "CardNo", HeaderText = "卡号", Width = 120 });
            gridPending.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "State", HeaderText = "状态", Width = 80 });
            gridPending.Columns.Add(new DataGridViewTextBoxColumn { Name = "LocalFingerprintCount", DataPropertyName = "LocalFingerprintCount", HeaderText = "本地指纹", Width = 86 });
            gridPending.Columns.Add(new DataGridViewTextBoxColumn { Name = "OnDeviceText", HeaderText = "设备上", Width = 78 });
            foreach (DataGridViewColumn col in gridPending.Columns)
            {
                col.FillWeight = Math.Max(55, col.Width);
                if (col.Name != "Selected") col.MinimumWidth = 64;
            }
            gridPending.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            Skin.StyleGrid(gridPending);
            gridPending.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (gridPending.IsCurrentCellDirty) gridPending.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            gridPending.CellValueChanged += (s, e) => { if (e.ColumnIndex == 0) RefreshPendingCount(); };
            gridPending.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0) return;
                var st = gridPending.Rows[e.RowIndex].DataBoundItem as Staff;
                if (st == null) return;
                if (gridPending.Columns[e.ColumnIndex].Name == "OnDeviceText")
                {
                    e.Value = st.OnDevice ? "已存在" : "缺失";
                    e.CellStyle.ForeColor = st.OnDevice ? Skin.Muted : Skin.Success;
                }
                if (gridPending.Columns[e.ColumnIndex].Name == "LocalFingerprintCount")
                {
                    e.Value = st.LocalFingerprintCount > 0 ? st.LocalFingerprintCount + " 枚" : "无";
                    e.CellStyle.ForeColor = st.LocalFingerprintCount > 0 ? Skin.Text : Skin.Muted;
                }
            };
            var pendingMenu = new ContextMenuStrip();
            var miAll = new ToolStripMenuItem("全选");
            miAll.Click += (s, e) => SelectPending(true, false);
            var miNone = new ToolStripMenuItem("取消全选");
            miNone.Click += (s, e) => SelectPending(false, false);
            var miFinger = new ToolStripMenuItem("只选有本地指纹");
            miFinger.Click += (s, e) => SelectPending(true, true);
            var miMissing = new ToolStripMenuItem("只选设备缺失");
            miMissing.Click += (s, e) => SelectMissing();
            pendingMenu.Items.AddRange(new ToolStripItem[] { miAll, miNone, miFinger, miMissing });
            gridPending.ContextMenuStrip = pendingMenu;
            gridPending.DataSource = _pending;

            listRoot.Controls.Add(toolbar, 0, 0);
            listRoot.Controls.Add(gridPending, 0, 1);
            listCard.Controls.Add(listRoot);

            var bottomCard = new Card("") { Dock = DockStyle.Bottom, Height = 188, Padding = new Padding(14, 46, 14, 10) };
            chkOnlyMissing = new CheckBox { Text = "只上传设备上没有的人员（推荐）", AutoSize = true, Location = new Point(16, 14), Checked = true };
            bottomCard.Controls.Add(chkOnlyMissing);
            rbSkip = new RadioButton { Text = "已存在则跳过", AutoSize = true, Location = new Point(264, 14), Checked = true };
            bottomCard.Controls.Add(rbSkip);
            rbOverwrite = new RadioButton { Text = "覆盖姓名/权限", AutoSize = true, Location = new Point(390, 14) };
            bottomCard.Controls.Add(rbOverwrite);
            chkOnlyMissing.CheckedChanged += (s, e) =>
            {
                rbSkip.Enabled = rbOverwrite.Enabled = !chkOnlyMissing.Checked;
            };
            rbSkip.Enabled = rbOverwrite.Enabled = !chkOnlyMissing.Checked;

            btnUpload = new FlatButton("开始上传", true) { Location = new Point(520, 8), Width = 150, Height = 32 };
            btnUpload.Click += (s, e) => StartUpload();
            bottomCard.Controls.Add(btnUpload);
            var btnClose = new FlatButton("关闭") { Location = new Point(680, 8), Width = 80, Height = 32 };
            btnClose.Click += (s, e) => Close();
            bottomCard.Controls.Add(btnClose);
            var btnClear = new FlatButton("清空") { Location = new Point(770, 8), Width = 80, Height = 32 };
            btnClear.Click += (s, e) => { _pending.Clear(); RefreshPendingGrid(); };
            bottomCard.Controls.Add(btnClear);
            lblStatus = new Label { Text = "就绪", AutoSize = true, Location = new Point(862, 16), ForeColor = Skin.Muted };
            bottomCard.Controls.Add(lblStatus);

            rtbLog = new RichTextBox
            {
                Location = new Point(14, 52),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom,
                Size = new Size(1000, 126),
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = Color.FromArgb(250, 251, 253),
                Font = Skin.FontMono(9f),
                WordWrap = false
            };
            bottomCard.Controls.Add(rtbLog);

            var body = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 12), ColumnCount = 1, RowCount = 5 };
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 236));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 188));
            body.Controls.Add(topCard, 0, 0);
            body.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 1);
            body.Controls.Add(listCard, 0, 2);
            body.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 3);
            body.Controls.Add(bottomCard, 0, 4);

            Controls.Add(body);
            Controls.Add(header);
            SyncSourceState();
            RefreshPendingCount();
        }

        private void SyncSourceState()
        {
            txtFile.Enabled = rbFile.Checked;
            txtId.Enabled = txtName.Enabled = txtPwd.Enabled = cmbPrivilege.Enabled = chkEnabled.Enabled = rbCustom.Checked;
        }

        private List<Device> Targets()
        {
            return chkAllDevices.Checked
                ? _devices.Where(d => d.Enabled).ToList()
                : _devices.Where(d => d.Display == Convert.ToString(cmbDevice.SelectedItem) && d.Enabled).ToList();
        }

        private void LoadActiveFromSource()
        {
            if (_settings == null || string.IsNullOrWhiteSpace(_settings.DbServer))
            {
                var cached = LocalStore.GetStaff().Where(x => !string.Equals(x.State, "F", StringComparison.OrdinalIgnoreCase)).ToList();
                if (cached.Count == 0)
                {
                    MessageBox.Show("未配置数据源，且本地库没有在职人员缓存。", "提示");
                    return;
                }
                _staff = cached;
                AddCurrentStaff();
                Log("本地库读取在职人员 " + cached.Count + " 人");
                return;
            }
            try
            {
                Cursor = Cursors.WaitCursor;
                var list = StaffSource.FromSqlActive(_settings);
                LocalStore.UpsertStaff(list, "上传窗口");
                _staff = list;
                AddCurrentStaff();
                Log("从数据源读取在职人员 " + list.Count + " 人");
            }
            catch (Exception ex)
            {
                MessageBox.Show("读取数据源失败：" + ex.Message, "错误");
            }
            finally { Cursor = Cursors.Default; }
        }

        private void AddCurrentStaff()
        {
            if (_staff.Count == 0)
            {
                MessageBox.Show("当前清单为空，请先从数据源读取或选择文件。", "提示");
                return;
            }
            foreach (var s in _staff) AddPending(s.EmpId, s.Name, s.CardNo, s.State, s.Privilege);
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
                foreach (var s in list) AddPending(s.EmpId, s.Name, s.CardNo, s.State, s.Privilege);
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
                Enabled = chkEnabled.Checked,
                Selected = true,
                LocalFingerprintCount = LocalStore.CountFingerprintsForEnroll(id)
            };
            _pending.Add(st);
            RefreshPendingGrid();
            txtId.Clear(); txtName.Clear(); txtPwd.Clear();
            Log("加入自定义：" + id + " " + st.Name + "，权限 " + (cmbPrivilege.SelectedIndex == 1 ? "3 管理员" : "0 普通"));
        }

        private void AddPending(string id, string name, string card, string state, int privilege)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            if (_pending.Any(p => string.Equals(p.EmpId, id, StringComparison.OrdinalIgnoreCase))) return;
            _pending.Add(new Staff
            {
                EmpId = id.Trim(),
                Name = name ?? "",
                CardNo = card ?? "",
                State = state ?? "待上传",
                Privilege = privilege,
                Enabled = true,
                Selected = true,
                LocalFingerprintCount = LocalStore.CountFingerprintsForEnroll(id.Trim())
            });
        }

        private void RefreshPendingGrid()
        {
            _scanDone = false;
            gridPending.DataSource = null;
            gridPending.DataSource = _pending;
            RefreshPendingCount();
        }

        private void RefreshPendingCount()
        {
            var selected = _pending.Count(x => x.Selected);
            var withFinger = _pending.Count(x => x.LocalFingerprintCount > 0);
            lblCount.Text = "共 " + _pending.Count + " 人 · 已选 " + selected + " · 有指纹 " + withFinger;
            btnUpload.Text = "开始上传（" + selected + " 条）";
        }

        private void SelectPending(bool selected, bool onlyFingerprint)
        {
            foreach (var s in _pending)
            {
                if (onlyFingerprint && s.LocalFingerprintCount <= 0) continue;
                s.Selected = selected;
            }
            gridPending.Refresh();
            RefreshPendingCount();
        }

        private void SelectMissing()
        {
            if (_pending.Count == 0) return;
            if (!_scanDone)
            {
                MessageBox.Show("请先点“读取设备已有人员”，标记哪些人已在目标设备上。", "提示");
                return;
            }
            foreach (var s in _pending) s.Selected = !s.OnDevice;
            gridPending.Refresh();
            RefreshPendingCount();
        }

        private void ScanTargets(Action after = null)
        {
            var targets = Targets();
            if (targets.Count == 0) { MessageBox.Show("没有可用的目标设备", "提示"); return; }
            Cursor = Cursors.WaitCursor;
            lblStatus.Text = "读取设备人员…";
            var pending = _pending.ToList();
            Task.Run(() =>
            {
                foreach (var dev in targets)
                {
                    var ids = ZkDevice.RunSta(() =>
                    {
                        ZkDevice zk = null;
                        try
                        {
                            zk = new ZkDevice();
                            if (!zk.Connect(dev.Ip, dev.Port, dev.CommPassword)) return new HashSet<string>();
                            return new HashSet<string>(zk.ListUsers().Select(u => u.EnrollNumber), StringComparer.OrdinalIgnoreCase);
                        }
                        catch { return new HashSet<string>(); }
                        finally { if (zk != null) zk.Dispose(); }
                    });
                    foreach (var st in pending)
                        if (ids.Contains(st.EmpId)) st.OnDevice = true;
                    SafeLog(dev.Display + " 已读取 " + ids.Count + " 人");
                }
                SafeInvoke(() =>
                {
                    Cursor = Cursors.Default;
                    _scanDone = true;
                    gridPending.Refresh();
                    var missing = _pending.Count(x => !x.OnDevice);
                    lblStatus.Text = "设备缺失 " + missing + " / " + _pending.Count + " 人";
                    lblStatus.ForeColor = Skin.Success;
                    RefreshPendingCount();
                    if (after != null) after();
                });
            });
        }

        private void PreviewUpload()
        {
            if (_pending.Count == 0) { MessageBox.Show("待上传清单为空，请先加入人员。", "上传预演"); return; }
            if (!_scanDone)
            {
                lblStatus.Text = "上传预演：正在读取设备已有人员…";
                ScanTargets(ShowUploadPreview);
                return;
            }
            ShowUploadPreview();
        }

        private void ShowUploadPreview()
        {
            var selected = _pending.Where(x => x.Selected).ToList();
            if (selected.Count == 0) { MessageBox.Show("没有勾选人员，无法预演。", "上传预演"); return; }
            var targets = Targets();
            var existing = selected.Count(x => x.OnDevice);
            var missing = selected.Count - existing;
            var withFp = selected.Sum(x => x.LocalFingerprintCount);
            var withoutFp = selected.Count(x => x.LocalFingerprintCount <= 0);
            var modelWarn = targets.Any(d => string.IsNullOrWhiteSpace(d.Model)) || targets.Count > 1;
            var text = "目标设备：" + (targets.Count == 0 ? "无" : string.Join("、", targets.Select(d => d.Display).ToArray())) +
                "\n勾选人员：" + selected.Count + " 人" +
                "\n设备已有：" + existing + " 人" +
                "\n设备缺失：" + missing + " 人" +
                "\n预期写入人员：" + (chkOnlyMissing.Checked ? missing : selected.Count) + " 人" +
                "\n带本地指纹人员：" + (selected.Count - withoutFp) + " 人，共 " + withFp + " 枚" +
                "\n无本地指纹人员：" + withoutFp + " 人" +
                (modelWarn ? "\n\n注意：目标包含多台或型号未知的设备，指纹模板跨型号可能失败；失败会逐枚记录，不会阻断人员写入。" : "");
            MessageBox.Show(text, "上传预演", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void StartUpload()
        {
            var selected = _pending.Where(x => x.Selected).ToList();
            if (selected.Count == 0) { MessageBox.Show("待上传清单没有勾选人员", "提示"); return; }
            var targets = Targets();
            if (targets.Count == 0) { MessageBox.Show("没有可用的目标设备", "提示"); return; }

            var skipExisting = rbSkip.Checked;
            var onlyMissing = chkOnlyMissing.Checked;
            btnUpload.Enabled = false;
            lblStatus.Text = "上传中…";
            lblStatus.ForeColor = Skin.Muted;
            rtbLog.Clear();
            var batchId = DateTime.Now.ToString("yyyyMMddHHmmss");

            Task.Run(() =>
            {
                int okCount = 0, failCount = 0, skipCount = 0, fpCount = 0;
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
                                rows.Add(new UploadResult { Device = dev.Display, Result = "连接失败", Message = "错误码=" + zk.LastErrorCode });
                                return rows;
                            }
                            var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            foreach (var u in zk.ListUsers())
                                if (!string.IsNullOrEmpty(u.EnrollNumber)) existing.Add(u.EnrollNumber);

                            foreach (var st in selected)
                            {
                                var row = new UploadResult { Device = dev.Display, Ip = dev.Ip, EmpId = st.EmpId, Name = st.Name };
                                if (existing.Contains(st.EmpId) && (onlyMissing || skipExisting))
                                {
                                    row.Result = onlyMissing ? "设备已有，跳过" : "已存在，跳过";
                                    rows.Add(row);
                                    LocalStore.LogUpload(batchId, dev.Display, dev.Ip, st.EmpId, st.Name, 0, row.Result, "");
                                    continue;
                                }
                                string msg;
                                if (!zk.WriteUser(st.EmpId, st.Name, st.Password ?? "", st.Privilege, true, out msg))
                                {
                                    row.Result = "写入失败";
                                    row.Message = msg;
                                    rows.Add(row);
                                    LocalStore.LogUpload(batchId, dev.Display, dev.Ip, st.EmpId, st.Name, 0, row.Result, msg);
                                    continue;
                                }
                                row.Result = existing.Contains(st.EmpId) ? "覆盖成功" : "新增成功";

                                // 本地有指纹则一起写入；跨型号模板可能不兼容，逐枚记录。
                                var fps = LocalStore.GetFingerprintsForEnroll(st.EmpId);
                                int fpOk = 0;
                                var fpErrors = new List<string>();
                                foreach (var fp in fps)
                                {
                                    string fmsg;
                                    if (zk.WriteFingerprint(st.EmpId, fp.FingerIndex, fp.Flag, fp.TmpData, out fmsg))
                                    {
                                        fpOk++;
                                        fpCount++;
                                    }
                                    else
                                    {
                                        fpErrors.Add("指纹" + fp.FingerIndex + ":" + fmsg);
                                    }
                                }
                                row.Fingerprints = fpOk;
                                if (fpErrors.Count > 0) row.Message = string.Join("；", fpErrors.ToArray());
                                rows.Add(row);
                                LocalStore.LogUpload(batchId, dev.Display, dev.Ip, st.EmpId, st.Name, fpOk,
                                    row.Result, row.Message);
                            }
                            try { zk.RefreshDataInternal(); } catch { }
                            return rows;
                        }
                        catch (Exception ex)
                        {
                            rows.Add(new UploadResult { Device = dev.Display, Result = "异常", Message = ex.Message });
                            return rows;
                        }
                        finally { if (zk != null) zk.Dispose(); }
                    });

                    foreach (var r in results)
                    {
                        if (r.Result.Contains("成功")) okCount++;
                        else if (r.Result.Contains("跳过")) skipCount++;
                        else failCount++;
                        SafeLog(r.Device + "  " + r.EmpId + " " + r.Name + "  → " + r.Result +
                            (r.Fingerprints > 0 ? "，指纹 " + r.Fingerprints + " 枚" : "") +
                            (string.IsNullOrEmpty(r.Message) ? "" : "（" + r.Message + "）"));
                    }
                }

                SafeInvoke(() =>
                {
                    btnUpload.Enabled = true;
                    lblStatus.Text = string.Format("完成：成功 {0}，跳过 {1}，失败 {2}，指纹 {3} 枚", okCount, skipCount, failCount, fpCount);
                    lblStatus.ForeColor = failCount > 0 ? Skin.Danger : Skin.Success;
                    MessageBox.Show(lblStatus.Text + "\n日志已写入本地数据库（设置 → 删除日志/本地数据库）。", "上传完成");
                });
            });
        }

        private void Log(string text)
        {
            rtbLog.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + text + Environment.NewLine);
        }

        private void SafeLog(string text)
        {
            UiThread.Post(this, () => Log(text));
        }

        private void SafeInvoke(Action action)
        {
            UiThread.Post(this, action);
        }

        private class UploadResult
        {
            public string Device { get; set; } = "";
            public string Ip { get; set; } = "";
            public string EmpId { get; set; } = "";
            public string Name { get; set; } = "";
            public string Result { get; set; } = "";
            public string Message { get; set; } = "";
            public int Fingerprints { get; set; }
        }
    }
}

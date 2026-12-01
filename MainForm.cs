using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using ZKAttendanceCleaner.Core;
using ZKAttendanceCleaner.Ui;

namespace ZKAttendanceCleaner
{
    public class MainForm : Form
    {
        private readonly AppSettings _settings;
        private BindingList<Device> _devices;
        private readonly BindingList<CleanLogItem> _results = new BindingList<CleanLogItem>();
        private readonly BindingList<CleanLogItem> _viewResults = new BindingList<CleanLogItem>();
        private List<Staff> _staff = new List<Staff>();
        private CancellationTokenSource _scanCts;
        private int _scanTotal;
        private bool _busy;
        private bool _loadingStaff;

        // 设备页
        private DataGridView dgvDevices;
        private TextBox txtScanPrefix, txtScanTimeout, txtScanThreads;
        private ProgressBar progressBar1;
        private Label lblScanState;
        private Button btnScan, btnStopScan, btnAddDevice, btnRemoveDevice, btnTestConn, btnReadInfo, btnSaveDevices;
        private Button btnSelectAll, btnUnselectAll, btnConnectSelected, btnStatsSelected, btnUploadUsers;

        // 外壳
        private NavButton[] _nav;
        private Label lblHeaderStatus;
        private Label lblSideDeviceState, lblSideDbState, lblSideVersion;
        private Button btnPreviewClean;

        // 数据源页
        private TextBox txtDbServer, txtDbName, txtDbUser, txtDbPwd, txtExcelPath;
        private Label lblDbState;
        private Label lblStaffCount;
        private DataGridView dgvStaff;
        private List<Staff> _activeStaff = new List<Staff>();
        private List<Staff> _activeView = new List<Staff>();
        private BindingSource _activeSource;
        private DataGridView dgvActiveStaff;
        private TextBox txtActiveSearch;
        private ComboBox cmbActiveState;
        private Label lblActiveCount;
        private bool _loadingActive;
        private Button btnTestDb, btnLoadDb, btnBrowseExcel, btnLoadExcel, btnSaveSource;

        // 执行页
        private CheckBox chkAuto, chkByEnroll, chkSyncTime;
        private DateTimePicker dtpAutoTime;
        private Button btnRunNow, btnExportCsv, btnRegisterTask;
        private Label lblTaskState;
        private DataGridView dgvResult;
        private TextBox txtResultSearch;
        private ComboBox cmbResultType;
        private ComboBox cmbResultDevice;
        private ProgressBar progressRun;
        private Label lblRunProgress;
        private Label lblRunHint;
        private Button btnSelectAllResults;
        private Label lblSelection;
        private Form _toast;
        private System.Windows.Forms.Timer _toastTimer;
        private List<CleanPlanItem> _pendingPlan;

        // 日志页
        private RichTextBox rtbLog;
        private System.Windows.Forms.Timer timerAuto;

        // 升级页
        private Label lblUpdateVersion, lblUpdateState;
        private Button btnCheckUpdate;

        // 维护/备份页
        private ComboBox cmbMaintDevice;
        private Button btnMaintUsers, btnMaintClearLog, btnMaintClearUsers, btnBackup, btnRestoreCfg, btnRestoreUsers;
        private RichTextBox rtbMaint;

        // 定时模式
        private RadioButton rbModeDaily, rbModeOnce;
        private DateTimePicker dtpAutoDate;
        private ReleaseInfo _latest;
        private bool _checkingUpdate;
        private TabControl tabMain;
        private Image _brandLogo;
        private ToggleSwitch _toggleAutoConnect;
        private Label lblLocalDb;

        public MainForm()
        {
            _settings = AppSettings.Load();
            _devices = new BindingList<Device>(DeviceStore.Load());
            Text = "中控考勤门禁批量管理平台 v2.7.0";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1280, 800);
            MinimumSize = new Size(1080, 680);
            Font = Skin.FontUi(9.5f);
            BackColor = Skin.Bg;

            BuildUi();
            LoadSettingsToUi();
            BindLog();
            RefreshDeviceGrid();

            // 启动后自动连接：先测数据库，再连接全部启用设备（不阻塞界面）
            Shown += (s, e) =>
            {
                TestDatabaseConnection(true);
                if (_settings.AutoConnectOnStartup) AutoConnectDevicesOnStartup();
                else RefreshHeaderStatus();
            };

            // 调试用：ZK_START_TAB=1..6 时启动直接定位到对应页
            var startTab = Environment.GetEnvironmentVariable("ZK_START_TAB");
            int idx;
            if (!string.IsNullOrEmpty(startTab) && int.TryParse(startTab, out idx) && idx >= 0 && idx < tabMain.TabCount)
                ShowPage(idx);
        }

        // ================= UI 构建 =================

        private static Image LoadBrandLogo()
        {
            try
            {
                using (var stream = typeof(MainForm).Assembly.GetManifestResourceStream("ZKAttendanceCleaner.Assets.logo.png"))
                {
                    if (stream != null) return Image.FromStream(stream);
                }
            }
            catch { }
            return null;
        }

        private void BuildUi()
        {
            // 顶部品牌栏
            var header = new Panel { Dock = DockStyle.Top, Height = 76, BackColor = Skin.Surface, Padding = new Padding(24, 14, 24, 10) };
            header.Paint += (s, e) =>
            {
                using (var pen = new Pen(Skin.Border))
                    e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
            };
            var title = new Label
            {
                Text = "中控考勤门禁管理平台",
                Font = Skin.FontUi(19f, FontStyle.Bold),
                ForeColor = Skin.Text,
                AutoSize = true,
                Location = new Point(86, 13)
            };
            var subtitle = new Label
            {
                Text = "ZKTeco 考勤 / 门禁 · 设备批量连接 · 离职清理 · 人员上传",
                Font = Skin.FontUi(9f),
                ForeColor = Skin.Muted,
                AutoSize = true,
                Location = new Point(89, 45)
            };
            _brandLogo = LoadBrandLogo();
            var logo = new PictureBox
            {
                Image = _brandLogo,
                SizeMode = PictureBoxSizeMode.Zoom,
                Location = new Point(24, 11),
                Size = new Size(52, 52),
                BackColor = Color.Transparent
            };
            lblHeaderStatus = new Label
            {
                Text = "就绪",
                Font = Skin.FontUi(9.5f),
                ForeColor = Skin.Muted,
                AutoSize = true,
                TextAlign = ContentAlignment.MiddleRight,
                Margin = new Padding(0, 4, 0, 0)
            };
            var rightPanel = new Panel { Dock = DockStyle.Right, Width = 360, BackColor = Skin.Surface };
            var rightFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(0, 22, 0, 0)
            };
            rightFlow.Controls.Add(lblHeaderStatus);
            rightPanel.Controls.Add(rightFlow);

            header.Controls.Add(logo);
            header.Controls.Add(title);
            header.Controls.Add(subtitle);
            header.Controls.Add(rightPanel);

            // 左侧导航
            var side = new Panel { Dock = DockStyle.Left, Width = 204, BackColor = Skin.Surface, Padding = new Padding(0, 12, 0, 12) };
            var sideStatus = new Panel { Dock = DockStyle.Bottom, Height = 124, Padding = new Padding(16, 8, 12, 8), BackColor = Skin.Surface };
            sideStatus.Paint += (s, e) =>
            {
                using (var pen = new Pen(Skin.Border))
                    e.Graphics.DrawLine(pen, 14, 0, sideStatus.Width - 14, 0);
            };
            lblSideDeviceState = new Label
            {
                Text = "设备：在线 0 / 启用 0",
                AutoSize = false,
                Location = new Point(16, 14),
                Size = new Size(176, 22),
                ForeColor = Skin.Muted,
                Font = Skin.FontUi(9f)
            };
            lblSideDbState = new Label
            {
                Text = "数据库：未检测",
                AutoSize = false,
                Location = new Point(16, 42),
                Size = new Size(176, 22),
                ForeColor = Skin.Muted,
                Font = Skin.FontUi(9f)
            };
            lblSideVersion = new Label
            {
                Text = "v" + FormatVersion(UpdateService.LocalVersion) + " · 检查升级",
                AutoSize = false,
                Location = new Point(16, 74),
                Size = new Size(176, 24),
                ForeColor = Skin.Accent,
                Font = Skin.FontUi(9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            lblSideVersion.Click += (s, e) => CheckForUpdates();
            var versionTip = new ToolTip();
            versionTip.SetToolTip(lblSideVersion, "点击检查并升级到最新版本，支持跨版本直接升级");
            sideStatus.Controls.Add(lblSideDeviceState);
            sideStatus.Controls.Add(lblSideDbState);
            sideStatus.Controls.Add(lblSideVersion);
            side.Controls.Add(sideStatus);
            var sideTitle = new Label
            {
                Text = "功能导航",
                Dock = DockStyle.Top,
                Height = 34,
                Font = Skin.FontUi(8.5f, FontStyle.Bold),
                ForeColor = Skin.Muted,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(20, 0, 0, 0)
            };

            var tabs = new TabControl
            {
                Dock = DockStyle.Fill,
                Appearance = TabAppearance.FlatButtons,
                ItemSize = new Size(0, 1),
                SizeMode = TabSizeMode.Fixed,
                Multiline = false,
                ShowToolTips = false
            };
            tabMain = tabs;
            tabs.TabPages.Add(BuildDevicePage());
            tabs.TabPages.Add(BuildSourcePage());
            tabs.TabPages.Add(BuildActiveStaffPage());
            tabs.TabPages.Add(BuildUploadPage());
            tabs.TabPages.Add(BuildRunPage());
            tabs.TabPages.Add(BuildMaintenancePage());
            tabs.TabPages.Add(BuildLogPage());
            tabs.TabPages.Add(BuildUpdatePage());
            tabs.TabPages.Add(BuildSettingsPage());

            _nav = new NavButton[tabs.TabCount];
            string[] names = { "设备管理", "数据源", "在职人员清单", "人员上传", "定时与执行", "设备维护", "设置" };
            int[] navPages = { 0, 1, 2, 3, 4, 5, 8 };
            // Dock Top 后加的先置顶，倒序添加保证顺序
            for (int i = names.Length - 1; i >= 0; i--)
            {
                int index = navPages[i];
                var btn = new NavButton(names[i]);
                btn.Click += (s, e) => ShowPage(index);
                _nav[index] = btn;
                side.Controls.Add(btn);
            }
            side.Controls.Add(sideTitle);

            var content = new Panel { Dock = DockStyle.Fill, BackColor = Skin.Bg, Padding = new Padding(18, 14, 18, 16) };
            content.Controls.Add(tabs);

            Controls.Add(content);
            Controls.Add(side);
            Controls.Add(header);

            StylePages(tabs);
            ShowPage(0);
            RefreshLocalDbCard();

            timerAuto = new System.Windows.Forms.Timer { Interval = 30000 };
            timerAuto.Tick += TimerAuto_Tick;
            timerAuto.Start();
        }

        private void StylePages(TabControl tabs)
        {
            foreach (TabPage page in tabs.TabPages)
            {
                page.BackColor = Skin.Bg;
                page.Padding = new Padding(0);
                foreach (Control c in page.Controls)
                {
                    if (c is TableLayoutPanel) c.Padding = new Padding(0);
                }
                StyleRecursive(page);
                // 统一圆角卡片
                foreach (var card in FindCards(page))
                {
                    card.Dock = DockStyle.Fill;
                }
            }
        }

        private static IEnumerable<Card> FindCards(Control root)
        {
            foreach (Control c in root.Controls)
            {
                if (c is Card) yield return (Card)c;
                foreach (var sub in FindCards(c)) yield return sub;
            }
        }

        private static void StyleRecursive(Control root)
        {
            foreach (Control c in root.Controls)
            {
                var grid = c as DataGridView;
                if (grid != null)
                {
                    Skin.StyleGrid(grid);
                    grid.BorderStyle = BorderStyle.None;
                }
                var rt = c as RichTextBox;
                if (rt != null)
                {
                    rt.BorderStyle = BorderStyle.None;
                    rt.BackColor = Color.FromArgb(250, 251, 253);
                    rt.Font = Skin.FontMono(9f);
                }
                StyleRecursive(c);
            }
        }

        private void ShowPage(int index)
        {
            if (tabMain == null || index < 0 || index >= tabMain.TabCount) return;
            tabMain.SelectedIndex = index;
            for (int i = 0; i < _nav.Length; i++)
                if (_nav[i] != null) _nav[i].Selected = (i == index || (i == 8 && index >= 6));
            if (index == 2)
            {
                ShowHeaderStatus("在职人员清单：从数据源读取在职人员，可筛选并加入上传");
                if (_activeStaff == null || _activeStaff.Count == 0) LoadActiveStaff();
            }
            else if (index == 3) ShowHeaderStatus("人员上传：从数据源取人、勾选上传、只传设备缺失人员");
            else if (index == 4) ShowHeaderStatus("定时与执行：每日 19:00 校时 + 删离职");
            else if (index == 6) ShowHeaderStatus("运行日志：连接、统计、删除与异常诊断记录");
            else if (index == 7) ShowHeaderStatus("在线升级：检查 GitHub 最新版本");
            else if (index == 8)
            {
                ShowHeaderStatus("设置：启动行为、本地数据库、运行日志与在线升级");
                RefreshLocalDbCard();
            }
            else RefreshHeaderStatus();
        }

        private void RefreshHeaderStatus()
        {
            if (lblHeaderStatus == null) return;
            var enabled = _devices != null ? _devices.Count(d => d.Enabled) : 0;
            var connected = _devices != null ? _devices.Count(d => d.State == "已连接") : 0;
            lblHeaderStatus.Text = string.Format("设备 {0} 台（启用 {1}，在线 {2}）", _devices == null ? 0 : _devices.Count, enabled, connected);
            if (lblSideDeviceState != null)
            {
                lblSideDeviceState.Text = string.Format("设备：在线 {0} / 启用 {1}", connected, enabled);
                lblSideDeviceState.ForeColor = enabled == 0 ? Skin.Muted : (connected >= enabled ? Skin.Success : (connected > 0 ? Skin.Warn : Skin.Danger));
            }
        }

        private void SetDbStatus(string text, Color color)
        {
            if (lblDbState != null) { lblDbState.Text = text; lblDbState.ForeColor = color; }
            if (lblSideDbState != null)
            {
                lblSideDbState.Text = "数据库：" + text.Replace("自动", "");
                lblSideDbState.ForeColor = color;
            }
        }

        private void ShowHeaderStatus(string text)
        {
            if (lblHeaderStatus == null) return;
            lblHeaderStatus.Text = text;
        }

        private TabPage BuildDevicePage()
        {
            var page = new TabPage("设备管理");

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(0) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // 扫描条
            var scanPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(2, 6, 2, 2) };
            scanPanel.Controls.Add(new Label { Text = "扫描网段", AutoSize = true, Margin = new Padding(3, 6, 3, 3) });
            txtScanPrefix = new TextBox { Width = 380, Text = "192.168.1.0,192.168.50.0,192.168.60.0,172.30.0.0,172.40.0.0" };
            scanPanel.Controls.Add(txtScanPrefix);
            scanPanel.Controls.Add(new Label { Text = "端口固定 4370", AutoSize = true, Margin = new Padding(9, 6, 9, 3), ForeColor = Color.DimGray });
            scanPanel.Controls.Add(new Label { Text = "超时(ms)", AutoSize = true, Margin = new Padding(3, 6, 3, 3) });
            txtScanTimeout = new TextBox { Width = 55, Text = "300" };
            scanPanel.Controls.Add(txtScanTimeout);
            scanPanel.Controls.Add(new Label { Text = "并发的线程数", AutoSize = true, Margin = new Padding(9, 6, 3, 3) });
            txtScanThreads = new TextBox { Width = 45, Text = "64" };
            scanPanel.Controls.Add(txtScanThreads);
            btnScan = new Button { Text = "自动搜索设备", Width = 110, Height = 26 };
            btnScan.Click += BtnScan_Click;
            scanPanel.Controls.Add(btnScan);
            btnStopScan = new Button { Text = "停止", Width = 60, Height = 26, Enabled = false };
            btnStopScan.Click += (s, e) => { if (_scanCts != null) _scanCts.Cancel(); };
            scanPanel.Controls.Add(btnStopScan);

            // 按钮条（两行自适应）
            var btnPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, Padding = new Padding(0, 2, 0, 2) };
            btnSelectAll = MakeButton("全选", 80, BtnSelectAll_Click);
            btnUnselectAll = MakeButton("取消全选", 96, BtnUnselectAll_Click);
            btnConnectSelected = MakePrimaryButton("全选连接", 104, BtnConnectSelected_Click);
            btnStatsSelected = MakeButton("读取统计", 100, BtnStatsSelected_Click);
            btnUploadUsers = MakeButton("上传人员到设备", 132, BtnUploadUsers_Click);
            var btnMatrix = MakeButton("人员差异矩阵", 124, BtnMatrix_Click);
            btnReadInfo = MakeButton("人员清单", 96, BtnReadInfo_Click);
            btnTestConn = MakeButton("连接测试", 96, BtnTestConn_Click);
            btnAddDevice = MakeButton("新增设备", 96, BtnAddDevice_Click);
            btnRemoveDevice = MakeButton("删除设备", 96, BtnRemoveDevice_Click);
            btnSaveDevices = MakeButton("保存列表", 96, BtnSaveDevices_Click);
            btnPanel.Controls.AddRange(new Control[]
            {
                btnSelectAll, btnUnselectAll, btnConnectSelected, btnStatsSelected, btnUploadUsers, btnMatrix, btnReadInfo,
                btnTestConn, btnAddDevice, btnRemoveDevice, btnSaveDevices
            });
            // 进度条与状态放到按钮行末尾
            progressBar1 = new ProgressBar { Width = 150, Height = 20, Margin = new Padding(12, 7, 3, 3) };
            btnPanel.Controls.Add(progressBar1);
            lblScanState = new Label { Text = "就绪", AutoSize = true, Margin = new Padding(6, 8, 3, 3), ForeColor = Skin.Muted };
            btnPanel.Controls.Add(lblScanState);

            // 设备表格
            dgvDevices = new DataGridView
            {
                Dock = DockStyle.Fill,
                AutoGenerateColumns = false,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                BackgroundColor = Color.White
            };
            dgvDevices.Columns.Add(new DataGridViewCheckBoxColumn
            {
                DataPropertyName = "Selected", HeaderText = "选择", Width = 64,
                FalseValue = false, TrueValue = true
            });
            dgvDevices.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            AddTextColumn(dgvDevices, "State", "状态", 110);
            AddTextColumn(dgvDevices, "Name", "名称", 184);
            AddTextColumn(dgvDevices, "Ip", "IP 地址", 128);
            AddTextColumn(dgvDevices, "Port", "端口", 64);
            AddTextColumn(dgvDevices, "Serial", "序列号", 120);
            AddTextColumn(dgvDevices, "UserCountText", "人员", 54);
            AddTextColumn(dgvDevices, "FingerCountText", "指纹", 54);
            AddTextColumn(dgvDevices, "FaceCountText", "人脸", 54);
            AddTextColumn(dgvDevices, "AdminCountText", "管理员", 64);
            var chkCol = new DataGridViewCheckBoxColumn { Name = "Enabled", DataPropertyName = "Enabled", HeaderText = "启用", Width = 52 };
            dgvDevices.Columns.Add(chkCol);
            AddTextColumn(dgvDevices, "Remark", "备注", 76);
            foreach (var ro in new[] { "State", "Serial", "UserCountText", "FingerCountText", "FaceCountText", "AdminCountText" })
                dgvDevices.Columns[ro].ReadOnly = true;
            foreach (var name in new[] { "UserCountText", "FingerCountText", "FaceCountText", "AdminCountText", "Port", "Enabled" })
            {
                var st = dgvDevices.Columns[name].HeaderCell.Style;
                st.Padding = new Padding(4, 0, 4, 0);
                dgvDevices.Columns[name].DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
            }
            // v2.3.6：列宽按窗口自适应（Fill + FillWeight 按原设计比例分配），右侧不再留白，也不出现横向滚动条
            foreach (DataGridViewColumn col in dgvDevices.Columns)
            {
                col.FillWeight = Math.Max(40, col.Width); // Fill 模式下 Width 会被均分，必须用 FillWeight 控制比例
                bool numeric = col.Name == "Port" || col.Name == "UserCountText" || col.Name == "FingerCountText"
                    || col.Name == "FaceCountText" || col.Name == "AdminCountText" || col.Name == "Enabled";
                col.MinimumWidth = numeric ? 46 : 62;
            }
            dgvDevices.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            dgvDevices.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) BtnReadInfo_Click(null, null); };
            dgvDevices.CellEndEdit += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
                var col = dgvDevices.Columns[e.ColumnIndex].Name;
                if (col != "Name" && col != "Ip" && col != "Port" && col != "Remark" && col != "Enabled") return;
                SaveDevicesSilent();
                RefreshHeaderStatus();
                if (cmbMaintDevice != null) FillMaintDevices();
            };
            dgvDevices.CellFormatting += DgvDevices_CellFormatting;

            // 右键菜单：连接 / 读取统计 / 上传人员 / Ping / 人员清单
            var deviceMenu = new ContextMenuStrip();
            var miConnect = new ToolStripMenuItem("连接设备");
            miConnect.Click += (s, e) => { var d = GetSelectedDevice(); if (d != null) ConnectDeviceSingle(d); };
            var miStats = new ToolStripMenuItem("读取统计");
            miStats.Click += (s, e) => { var d = GetSelectedDevice(); if (d != null) ReadStatsSingle(d); };
            var miUpload = new ToolStripMenuItem("上传人员到设备");
            miUpload.Click += (s, e) =>
            {
                var d = GetSelectedDevice();
                if (d != null) OpenUploadDialog(new List<Device> { d });
            };
            var miUsers = new ToolStripMenuItem("人员清单");
            miUsers.Click += (s, e) => BtnReadInfo_Click(null, null);
            var miDownload = new ToolStripMenuItem("下载人员到本地");
            miDownload.Click += (s, e) => { var d = GetSelectedDevice(); if (d != null) DownloadDevicePeople(d); };
            var miLocalPeople = new ToolStripMenuItem("本地设备人员库");
            miLocalPeople.Click += (s, e) => OpenLocalPeople("");
            var miFinger = new ToolStripMenuItem("备份指纹到本地库");
            miFinger.Click += (s, e) => { var d = GetSelectedDevice(); if (d != null) BackupFingerprints(d); };
            var miMatrix = new ToolStripMenuItem("人员差异矩阵");
            miMatrix.Click += (s, e) => BtnMatrix_Click(null, null);
            var miPing = new ToolStripMenuItem("Ping 测试");
            miPing.Click += (s, e) => { var d = GetSelectedDevice(); if (d != null) PingDevice(d); };
            var miDiag = new ToolStripMenuItem("查看连接诊断");
            miDiag.Click += (s, e) =>
            {
                var d = GetSelectedDevice();
                if (d == null) return;
                MessageBox.Show(string.IsNullOrEmpty(d.LastError) ? ("当前状态：" + d.State) : d.LastError, "连接诊断 - " + d.Display,
                    MessageBoxButtons.OK, d.State == "已连接" ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            };
            deviceMenu.Items.AddRange(new ToolStripItem[] { miConnect, miStats, miUpload, new ToolStripSeparator(), miUsers, miDownload, miFinger, miLocalPeople, miMatrix, miPing, miDiag });
            deviceMenu.Items.Add(new ToolStripSeparator());
            var miSelectAllDevices = new ToolStripMenuItem("全选设备");
            miSelectAllDevices.Click += (s, e) => BtnSelectAll_Click(null, null);
            var miUnselectAllDevices = new ToolStripMenuItem("取消全选设备");
            miUnselectAllDevices.Click += (s, e) => BtnUnselectAll_Click(null, null);
            deviceMenu.Items.AddRange(new ToolStripItem[] { miSelectAllDevices, miUnselectAllDevices });
            dgvDevices.ContextMenuStrip = deviceMenu;
            dgvDevices.CellMouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Right && e.RowIndex >= 0)
                {
                    dgvDevices.CurrentCell = dgvDevices.Rows[e.RowIndex].Cells[1];
                }
            };
            dgvDevices.CellToolTipTextNeeded += (s, e) =>
            {
                if (e.RowIndex < 0) return;
                var d = dgvDevices.Rows[e.RowIndex].DataBoundItem as Device;
                if (d != null) e.ToolTipText = string.IsNullOrEmpty(d.LastError) ? d.State : d.LastError;
            };

            root.Controls.Add(scanPanel, 0, 0);
            root.Controls.Add(btnPanel, 0, 1);
            root.Controls.Add(dgvDevices, 0, 2);
            page.Controls.Add(root);
            return page;
        }

        private TabPage BuildSourcePage()
        {
            var page = new TabPage("数据源");
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(0) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 210));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 122));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // ---- SQL Server ----
            var dbCard = new Card("SQL Server 数据库（emp 表 state='F' 表示离职）") { Dock = DockStyle.Fill };
            dbCard.Controls.Add(MakeLabel("服务器", 18, 54));
            txtDbServer = new TextBox { Location = new Point(80, 50), Width = 218 };
            dbCard.Controls.Add(txtDbServer);
            dbCard.Controls.Add(MakeLabel("数据库名", 322, 54));
            txtDbName = new TextBox { Location = new Point(394, 50), Width = 190 };
            dbCard.Controls.Add(txtDbName);
            dbCard.Controls.Add(MakeLabel("账号", 18, 96));
            txtDbUser = new TextBox { Location = new Point(80, 92), Width = 218 };
            dbCard.Controls.Add(txtDbUser);
            dbCard.Controls.Add(MakeLabel("密码", 322, 96));
            txtDbPwd = new TextBox { Location = new Point(394, 92), Width = 190, UseSystemPasswordChar = true };
            dbCard.Controls.Add(txtDbPwd);
            btnTestDb = MakeButton("测试连接", 96, 30, BtnTestDb_Click);
            btnTestDb.Location = new Point(80, 138);
            dbCard.Controls.Add(btnTestDb);
            btnLoadDb = MakeButton("读取离职名单", 118, 30, BtnLoadDb_Click);
            btnLoadDb.Location = new Point(186, 138);
            dbCard.Controls.Add(btnLoadDb);
            btnSaveSource = MakeButton("保存配置", 96, 30, BtnSaveSource_Click);
            btnSaveSource.Location = new Point(314, 138);
            dbCard.Controls.Add(btnSaveSource);
            lblDbState = new Label { Text = "未测试", AutoSize = true, Location = new Point(424, 146), ForeColor = Skin.Muted };
            dbCard.Controls.Add(lblDbState);

            // ---- Excel / CSV ----
            var excelCard = new Card("Excel / CSV 名单（表头含 工号 / 姓名 / 卡号 列）") { Dock = DockStyle.Fill };
            excelCard.Controls.Add(MakeLabel("文件", 18, 56));
            txtExcelPath = new TextBox { Location = new Point(64, 52), Width = 470 };
            excelCard.Controls.Add(txtExcelPath);
            btnBrowseExcel = MakeButton("浏览…", 84, 30, BtnBrowseExcel_Click);
            btnBrowseExcel.Location = new Point(548, 48);
            excelCard.Controls.Add(btnBrowseExcel);
            btnLoadExcel = MakeButton("读取名单", 96, 30, BtnLoadExcel_Click);
            btnLoadExcel.Location = new Point(628, 48);
            excelCard.Controls.Add(btnLoadExcel);

            // ---- 名单预览 ----
            // v2.3.6：说明文字单独占一行，卡片顶部留足 88px，表格从说明下方开始，不再压住表头
            var listCard = new Card("名单预览") { Dock = DockStyle.Fill, Padding = new Padding(14, 110, 14, 12) };
            var tip = new Label
            {
                Text = "emp 表 state='F' 即离职（F=离职，A/其它=在职）；离职日期取 leave_date / leavedate / 离职日期 列。\r\n" +
                       "删除时只核对“姓名”：设备内姓名与离职名单一致就删，同名多条会全部删除；姓名为空的占位用户不会删。",
                AutoSize = false,
                Height = 46,
                Width = 900,
                Location = new Point(16, 36),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = Skin.Muted
            };
            listCard.Controls.Add(tip);
            lblStaffCount = new Label
            {
                Text = "名单人数：0 人（离职 0 人）",
                AutoSize = false,
                Width = 500,
                Height = 20,
                Location = new Point(16, 84),
                ForeColor = Skin.Accent
            };
            listCard.Controls.Add(lblStaffCount);

            dgvStaff = new DataGridView
            {
                Dock = DockStyle.Fill,
                AutoGenerateColumns = false,
                AllowUserToAddRows = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = true,
                BackgroundColor = Color.White
            };
            AddTextColumn(dgvStaff, "EmpId", "工号", 120);
            AddTextColumn(dgvStaff, "Name", "姓名", 120);
            AddTextColumn(dgvStaff, "CardNo", "卡号", 150);
            AddTextColumn(dgvStaff, "State", "状态(F=离职)", 120);
            AddTextColumn(dgvStaff, "LeaveDate", "离职日期", 140);
            dgvStaff.DataSource = new BindingSource { DataSource = _staff };
            foreach (DataGridViewColumn col in dgvStaff.Columns)
            {
                col.FillWeight = Math.Max(60, col.Width);
                col.MinimumWidth = 90;
            }
            dgvStaff.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            var staffMenu = new ContextMenuStrip();
            var miStaffAll = new ToolStripMenuItem("全选名单");
            miStaffAll.Click += (s, e) => dgvStaff.SelectAll();
            var miStaffCopy = new ToolStripMenuItem("复制选中行");
            miStaffCopy.Click += (s, e) => CopySelectedRows(dgvStaff);
            staffMenu.Items.AddRange(new ToolStripItem[] { miStaffAll, miStaffCopy });
            dgvStaff.ContextMenuStrip = staffMenu;
            listCard.Controls.Add(dgvStaff);

            root.Controls.Add(dbCard, 0, 0);
            root.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 1);
            root.Controls.Add(excelCard, 0, 2);
            root.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 3);
            root.Controls.Add(listCard, 0, 4);
            page.Controls.Add(root);
            return page;
        }

        private TabPage BuildActiveStaffPage()
        {
            var page = new TabPage("在职人员清单");
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(0) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 114));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var toolsCard = new Card("在职人员清单") { Dock = DockStyle.Fill, Padding = new Padding(16, 44, 16, 12) };
            var tools = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 8, RowCount = 2 };
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 46));
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 240));
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 48));
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            tools.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            tools.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));

            tools.Controls.Add(new Label { Text = "查找", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Skin.Muted }, 0, 0);
            txtActiveSearch = new TextBox { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 8, 0) };
            txtActiveSearch.TextChanged += (s, e) => ApplyActiveFilter();
            tools.Controls.Add(txtActiveSearch, 1, 0);

            tools.Controls.Add(new Label { Text = "状态", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Skin.Muted }, 2, 0);
            cmbActiveState = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 4, 8, 0) };
            cmbActiveState.Items.Add("全部状态");
            cmbActiveState.SelectedIndex = 0;
            cmbActiveState.SelectedIndexChanged += (s, e) => ApplyActiveFilter();
            tools.Controls.Add(cmbActiveState, 3, 0);

            var btnRefresh = MakeButton("刷新", 82, BtnActiveRefresh_Click);
            btnRefresh.Dock = DockStyle.Fill; btnRefresh.Margin = new Padding(0, 0, 8, 0);
            tools.Controls.Add(btnRefresh, 4, 0);
            var btnAll = MakeButton("全选", 82, (s, e) => SelectActive(true));
            btnAll.Dock = DockStyle.Fill; btnAll.Margin = new Padding(0, 0, 8, 0);
            tools.Controls.Add(btnAll, 5, 0);
            var btnUpload = MakeButton("加入上传清单", 122, BtnActiveToUpload_Click);
            btnUpload.Dock = DockStyle.Fill; btnUpload.Margin = new Padding(0, 0, 8, 0);
            tools.Controls.Add(btnUpload, 6, 0);

            lblActiveCount = new Label
            {
                Text = "显示 0 / 共 0 人",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Skin.Accent,
                Font = Skin.FontUi(9f)
            };
            tools.Controls.Add(lblActiveCount, 1, 1);
            tools.SetColumnSpan(lblActiveCount, 4);
            var tip = new Label
            {
                Text = "来源：数据源 emp 表 state≠F 的人员；未配置数据库时显示本地库缓存。勾选后可加入人员上传。",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Skin.Muted,
                Font = Skin.FontUi(8.5f)
            };
            tools.Controls.Add(tip, 5, 1);
            tools.SetColumnSpan(tip, 3);
            toolsCard.Controls.Add(tools);

            var listCard = new Card("人员明细") { Dock = DockStyle.Fill, Padding = new Padding(14, 44, 14, 12) };
            dgvActiveStaff = new DataGridView
            {
                Dock = DockStyle.Fill,
                AutoGenerateColumns = false,
                AllowUserToAddRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = true,
                BackgroundColor = Color.White
            };
            var chk = new DataGridViewCheckBoxColumn
            {
                Name = "Selected",
                HeaderText = "选择",
                DataPropertyName = "Selected",
                Width = 46,
                FillWeight = 32,
                MinimumWidth = 44,
                FlatStyle = FlatStyle.Flat
            };
            dgvActiveStaff.Columns.Add(chk);
            AddTextColumn(dgvActiveStaff, "EmpId", "工号", 110);
            AddTextColumn(dgvActiveStaff, "Name", "姓名", 110);
            AddTextColumn(dgvActiveStaff, "CardNo", "卡号", 120);
            AddTextColumn(dgvActiveStaff, "State", "状态", 70);
            AddTextColumn(dgvActiveStaff, "Department", "部门", 120);
            AddTextColumn(dgvActiveStaff, "LocalFingerprintCount", "本地指纹", 90);
            _activeSource = new BindingSource { DataSource = _activeView };
            dgvActiveStaff.DataSource = _activeSource;
            foreach (DataGridViewColumn col in dgvActiveStaff.Columns)
            {
                col.FillWeight = Math.Max(50, col.Width);
                if (col.Name != "Selected") col.MinimumWidth = 70;
            }
            dgvActiveStaff.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            dgvActiveStaff.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (dgvActiveStaff.IsCurrentCellDirty) dgvActiveStaff.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            dgvActiveStaff.CellValueChanged += (s, e) =>
            {
                if (e.ColumnIndex == 0) UpdateActiveCount();
            };
            dgvActiveStaff.DataBindingComplete += (s, e) => UpdateActiveCount();
            var menu = new ContextMenuStrip();
            var miAll = new ToolStripMenuItem("全选当前筛选");
            miAll.Click += (s, e) => SelectActive(true);
            var miNone = new ToolStripMenuItem("取消全选当前筛选");
            miNone.Click += (s, e) => SelectActive(false);
            var miCopy = new ToolStripMenuItem("复制选中行");
            miCopy.Click += (s, e) => CopySelectedRows(dgvActiveStaff);
            menu.Items.AddRange(new ToolStripItem[] { miAll, miNone, miCopy });
            dgvActiveStaff.ContextMenuStrip = menu;
            listCard.Controls.Add(dgvActiveStaff);

            root.Controls.Add(toolsCard, 0, 0);
            root.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 1);
            root.Controls.Add(listCard, 0, 2);
            page.Controls.Add(root);
            return page;
        }

        private TabPage BuildUploadPage()
        {
            var page = new TabPage("人员上传");
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(0) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 280));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var card = new Card("人员上传向导") { Dock = DockStyle.Fill, Padding = new Padding(18, 44, 18, 14) };
            var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 5 };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 8));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 8));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var desc = new Label
            {
                Dock = DockStyle.Fill,
                Text = "把人员信息写入考勤机 / 门禁（设备登记号 = 工号）。支持三种来源：当前名单、Excel / CSV 文件、自定义单条。\r\n" +
                       "上传前可核对清单；已存在人员可选择跳过或覆盖；批量上传自动跳过重复工号。",
                Font = Skin.FontUi(9.5f),
                ForeColor = Skin.Muted
            };
            var steps = new Label
            {
                Dock = DockStyle.Fill,
                Text = "1   选择目标设备（单台或全部启用设备）\r\n" +
                       "2   选择数据来源，加入待上传清单\r\n" +
                       "3   核对工号 / 姓名 / 权限 / 密码\r\n" +
                       "4   开始上传，逐条查看结果",
                Font = Skin.FontUi(9.5f),
                ForeColor = Skin.Text
            };
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            var btnOpen = new FlatButton("打开上传向导", true) { Width = 160, Height = 36, Margin = new Padding(0, 0, 0, 8) };
            btnOpen.Click += (s, e) => OpenUploadDialog(null);
            actions.Controls.Add(btnOpen);
            var btnList = new FlatButton("查看设备人员清单") { Width = 160, Height = 34 };
            btnList.Click += (s, e) => BtnReadInfo_Click(null, null);
            actions.Controls.Add(btnList);

            var tip = new Label
            {
                Dock = DockStyle.Fill,
                Text = "提示：人员档案（工号、姓名、密码、权限、启用状态）可直接上传；本地库有指纹模板时会随人员写入，但跨型号可能不兼容，失败会逐条记录。",
                Font = Skin.FontUi(9f),
                ForeColor = Skin.Muted
            };

            content.Controls.Add(desc, 0, 0);
            content.SetColumnSpan(desc, 2);
            content.Controls.Add(steps, 0, 2);
            content.Controls.Add(actions, 1, 2);
            content.Controls.Add(tip, 0, 4);
            content.SetColumnSpan(tip, 2);
            card.Controls.Add(content);

            var bottom = new Card("当前状态") { Dock = DockStyle.Fill };
            var counts = new Label
            {
                Text = "已加载名单：0 人；设备：0 台。",
                Font = Skin.FontUi(10f),
                ForeColor = Skin.Text,
                AutoSize = true,
                Location = new Point(18, 44)
            };
            bottom.Controls.Add(counts);
            page.Enter += (s, e) => counts.Text = "已加载名单：" + _staff.Count + " 人；设备：" + _devices.Count + " 台。";

            root.Controls.Add(card, 0, 0);
            root.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 1);
            root.Controls.Add(bottom, 0, 2);
            page.Controls.Add(root);
            return page;
        }

        private void OpenUploadDialog(IList<Device> targets)
        {
            OpenUploadDialog(targets, _staff);
        }

        private void OpenUploadDialog(IList<Device> targets, IList<Staff> staff)
        {
            if (_devices.Count == 0) { MessageBox.Show("设备列表为空，请先新增或搜索设备", "提示"); return; }
            List<Device> list;
            if (targets != null && targets.Count > 0) list = new List<Device>(targets);
            else list = new List<Device>(_devices);
            using (var f = new UploadUsersForm(list, staff == null ? new List<Staff>() : new List<Staff>(staff), _settings))
            {
                f.ShowDialog(this);
            }
            RefreshHeaderStatus();
            if (dgvDevices != null) dgvDevices.Refresh();
        }

        private TabPage BuildRunPage()
        {
            var page = new TabPage("定时与执行");
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(0) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 178));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var opt = new Card("自动任务设置") { Dock = DockStyle.Fill };
            chkAuto = new CheckBox { Text = "启用程序内定时", AutoSize = true, Location = new Point(18, 48) };
            opt.Controls.Add(chkAuto);
            lblTaskState = new Label { Text = "每日自动任务：未启用", AutoSize = true, Location = new Point(178, 50), ForeColor = Skin.Muted };
            opt.Controls.Add(lblTaskState);
            chkSyncTime = new CheckBox { Text = "执行前同步设备时间", AutoSize = true, Location = new Point(560, 48) };
            opt.Controls.Add(chkSyncTime);
            chkByEnroll = new CheckBox { Text = "删除匹配：仅按姓名（同名即删）", AutoSize = true, Location = new Point(18, 78), Checked = true, Enabled = false };
            opt.Controls.Add(chkByEnroll);

            opt.Controls.Add(new Label { Text = "方式", AutoSize = true, Location = new Point(400, 82), ForeColor = Skin.Muted });
            rbModeDaily = new RadioButton { Text = "每天", AutoSize = true, Location = new Point(436, 80), Checked = true };
            rbModeDaily.CheckedChanged += SchedulerModeChanged;
            opt.Controls.Add(rbModeDaily);
            rbModeOnce = new RadioButton { Text = "指定日期时间（一次）", AutoSize = true, Location = new Point(492, 80) };
            rbModeOnce.CheckedChanged += SchedulerModeChanged;
            opt.Controls.Add(rbModeOnce);

            opt.Controls.Add(new Label { Text = "日期", AutoSize = true, Location = new Point(664, 82), ForeColor = Skin.Muted });
            dtpAutoDate = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd", Width = 118, Location = new Point(700, 78), Enabled = false };
            opt.Controls.Add(dtpAutoDate);
            opt.Controls.Add(new Label { Text = "时间", AutoSize = true, Location = new Point(830, 82), ForeColor = Skin.Muted });
            dtpAutoTime = new DateTimePicker { Format = DateTimePickerFormat.Time, ShowUpDown = true, Width = 100, Location = new Point(866, 78) };
            opt.Controls.Add(dtpAutoTime);

            opt.Controls.Add(new Label
            {
                Text = "程序常开时，每天到点先按本机时间校准全部设备，再按离职名单删除；到点未开机会在开机后补跑一次（同一目标只跑一次）。",
                AutoSize = true,
                Location = new Point(18, 122),
                ForeColor = Skin.Muted
            });

            chkAuto.CheckedChanged += (s, e) => { UpdateAutoStateLabel(); SaveSettingsQuiet(); };
            chkSyncTime.CheckedChanged += (s, e) => { UpdateAutoStateLabel(); SaveSettingsQuiet(); };
            dtpAutoTime.ValueChanged += (s, e) => { UpdateAutoStateLabel(); SaveSettingsQuiet(); };
            rbModeDaily.CheckedChanged += (s, e) => SaveSettingsQuiet();
            rbModeOnce.CheckedChanged += (s, e) => SaveSettingsQuiet();
            dtpAutoDate.ValueChanged += (s, e) => SaveSettingsQuiet();

            var btnRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 10, 0, 4) };
            btnPreviewClean = MakePrimaryButton("预检待删人员", 128, BtnPreviewClean_Click);
            btnPreviewClean.Height = 34;
            btnRunNow = MakeButton("立即执行清理", 150, 34, BtnRunNow_Click);
            btnExportCsv = MakeButton("导出结果 CSV", 130, 34, BtnExportCsv_Click);
            btnRegisterTask = MakeButton("同步全部设备时间", 152, 34, BtnSyncAllTime_Click);
            btnRow.Controls.AddRange(new Control[] { btnPreviewClean, btnRunNow, btnExportCsv, btnRegisterTask });
            lblRunHint = new Label
            {
                Text = "先预检勾选要删除的人员并确认，再点「立即执行清理」直接删除，不再重复检查。",
                AutoSize = true,
                ForeColor = Skin.Muted,
                Margin = new Padding(12, 12, 3, 3)
            };
            btnRow.Controls.Add(lblRunHint);

            var resultCard = new Card("执行结果") { Dock = DockStyle.Fill, Padding = new Padding(14, 44, 14, 10) };
            dgvResult = new DataGridView
            {
                Dock = DockStyle.Fill,
                AutoGenerateColumns = false,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                ReadOnly = false,
                EditMode = DataGridViewEditMode.EditOnEnter,
                RowHeadersVisible = false,
                BackgroundColor = Color.White,
                DataSource = new BindingSource { DataSource = _viewResults }
            };
            var cSelect = new DataGridViewCheckBoxColumn
            {
                DataPropertyName = "Selected",
                HeaderText = "全选",
                Width = 52,
                MinimumWidth = 46,
                FillWeight = 46,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                ReadOnly = false
            };
            dgvResult.Columns.Add(cSelect);
            var cTime = new DataGridViewTextBoxColumn { DataPropertyName = "Time", HeaderText = "时间", Width = 140, ReadOnly = true, DefaultCellStyle = new DataGridViewCellStyle { Format = "yyyy-MM-dd HH:mm:ss" } };
            dgvResult.Columns.Add(cTime);
            AddTextColumn(dgvResult, "Device", "设备", 200);
            AddTextColumn(dgvResult, "EmpId", "工号", 90);
            AddTextColumn(dgvResult, "Name", "姓名", 90);
            AddTextColumn(dgvResult, "ResultType", "类型", 80);
            AddTextColumn(dgvResult, "MatchType", "匹配方式", 80);
            AddTextColumn(dgvResult, "Message", "说明", 300);
            foreach (DataGridViewColumn col in dgvResult.Columns)
            {
                col.FillWeight = Math.Max(70, col.Width);
                col.MinimumWidth = 70;
                if (col != cSelect) col.ReadOnly = true;
            }
            cSelect.FillWeight = 50;
            cSelect.MinimumWidth = 46;
            dgvResult.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            dgvResult.CellFormatting += DgvResult_CellFormatting;
            dgvResult.CurrentCellDirtyStateChanged += DgvResult_CurrentCellDirtyStateChanged;
            dgvResult.CellValueChanged += DgvResult_CellValueChanged;
            dgvResult.CellBeginEdit += DgvResult_CellBeginEdit;
            dgvResult.ColumnHeaderMouseClick += DgvResult_ColumnHeaderMouseClick;
            var resultMenu = new ContextMenuStrip();
            var miResultSelectAll = new ToolStripMenuItem("全选待删");
            miResultSelectAll.Click += (s, e) => ToggleAllPending();
            var miResultSelectRows = new ToolStripMenuItem("全选当前行");
            miResultSelectRows.Click += (s, e) => dgvResult.SelectAll();
            resultMenu.Items.AddRange(new ToolStripItem[] { miResultSelectAll, miResultSelectRows });
            resultMenu.Opening += (s, e) =>
            {
                int pending = _results.Count(x => x.IsPending);
                miResultSelectAll.Text = (pending > 0 && _results.Count(x => x.IsPending && x.Selected) == pending)
                    ? "取消全选待删" : "全选待删";
                miResultSelectAll.Enabled = pending > 0;
            };
            dgvResult.ContextMenuStrip = resultMenu;

            // 查找 / 类型筛选 / 完成进度
            var filterBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38, WrapContents = false, Padding = new Padding(0, 2, 0, 4) };
            filterBar.Controls.Add(new Label { Text = "查找", AutoSize = true, ForeColor = Skin.Muted, Margin = new Padding(0, 8, 6, 0) });
            txtResultSearch = new TextBox { Width = 150, Margin = new Padding(0, 4, 10, 0) };
            txtResultSearch.TextChanged += (s, e) => RefreshResultView();
            filterBar.Controls.Add(txtResultSearch);
            filterBar.Controls.Add(new Label { Text = "设备", AutoSize = true, ForeColor = Skin.Muted, Margin = new Padding(0, 8, 6, 0) });
            cmbResultDevice = new ComboBox { Width = 170, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 4, 10, 0) };
            cmbResultDevice.DropDown += (s, e) => FillResultDevices();
            cmbResultDevice.SelectedIndexChanged += (s, e) => RefreshResultView();
            filterBar.Controls.Add(cmbResultDevice);
            cmbResultDevice.Items.Add("全部设备");
            cmbResultDevice.SelectedIndex = 0;
            cmbResultType = new ComboBox { Width = 100, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 4, 10, 0) };
            cmbResultType.Items.AddRange(new object[] { "全部类型", "待删除", "已删除", "未找到", "跳过", "失败", "设备失败" });
            cmbResultType.SelectedIndex = 0;
            cmbResultType.SelectedIndexChanged += (s, e) => RefreshResultView();
            filterBar.Controls.Add(cmbResultType);
            btnSelectAllResults = MakeButton("全选待删", 82, (s, e) => ToggleAllPending());
            btnSelectAllResults.Height = 28;
            btnSelectAllResults.Margin = new Padding(0, 4, 10, 0);
            filterBar.Controls.Add(btnSelectAllResults);
            lblSelection = new Label { Text = "已选 0 / 待删 0", AutoSize = true, ForeColor = Skin.Muted, Margin = new Padding(0, 7, 8, 0) };
            filterBar.Controls.Add(lblSelection);
            filterBar.Controls.Add(new Label { Text = "完成进度", AutoSize = true, ForeColor = Skin.Muted, Margin = new Padding(8, 8, 6, 0) });
            progressRun = new ProgressBar { Width = 120, Height = 16, Margin = new Padding(0, 6, 8, 0), Style = ProgressBarStyle.Continuous };
            filterBar.Controls.Add(progressRun);
            lblRunProgress = new Label { Text = "尚未执行", AutoSize = true, ForeColor = Skin.Muted, Margin = new Padding(0, 7, 0, 0) };
            filterBar.Controls.Add(lblRunProgress);

            resultCard.Controls.Add(dgvResult);
            resultCard.Controls.Add(filterBar);

            root.Controls.Add(opt, 0, 0);
            root.Controls.Add(btnRow, 0, 1);
            root.Controls.Add(resultCard, 0, 2);
            page.Controls.Add(root);
            return page;
        }

        private bool PassesResultFilter(CleanLogItem it)
        {
            if (it == null) return false;
            string dev = cmbResultDevice == null ? "全部设备" : Convert.ToString(cmbResultDevice.SelectedItem ?? "全部设备");
            if (!string.IsNullOrEmpty(dev) && dev != "全部设备" && it.Device != dev) return false;
            string type = cmbResultType == null ? "全部类型" : Convert.ToString(cmbResultType.SelectedItem ?? "全部类型");
            if (!string.IsNullOrEmpty(type) && type != "全部类型" && it.ResultType != type) return false;
            string key = txtResultSearch == null ? "" : txtResultSearch.Text.Trim();
            if (key.Length == 0) return true;
            return (it.Device ?? "").IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0
                || (it.EmpId ?? "").IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0
                || (it.Name ?? "").IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0
                || (it.Message ?? "").IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void FillResultDevices()
        {
            if (cmbResultDevice == null) return;
            string current = Convert.ToString(cmbResultDevice.SelectedItem ?? "全部设备");
            var devices = _results.Select(x => x.Device).Where(x => !string.IsNullOrEmpty(x)).Distinct().OrderBy(x => x).ToList();
            cmbResultDevice.BeginUpdate();
            cmbResultDevice.Items.Clear();
            cmbResultDevice.Items.Add("全部设备");
            foreach (var d in devices) cmbResultDevice.Items.Add(d);
            cmbResultDevice.EndUpdate();
            int idx = cmbResultDevice.Items.IndexOf(current);
            cmbResultDevice.SelectedIndex = idx >= 0 ? idx : 0;
        }

        private void RefreshResultView()
        {
            if (dgvResult == null || dgvResult.IsDisposed) return;
            _viewResults.RaiseListChangedEvents = false;
            _viewResults.Clear();
            foreach (var it in _results)
                if (PassesResultFilter(it)) _viewResults.Add(it);
            _viewResults.RaiseListChangedEvents = true;
            _viewResults.ResetBindings();
        }

        private void DgvResult_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (dgvResult == null || e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (dgvResult.Columns[e.ColumnIndex].DataPropertyName != "ResultType") return;
            string text = Convert.ToString(e.Value) ?? "";
            if (text == "已删除") e.CellStyle.ForeColor = Skin.Success;
            else if (text == "未找到") e.CellStyle.ForeColor = Skin.Muted;
            else if (text == "失败" || text == "设备失败") e.CellStyle.ForeColor = Skin.Danger;
            else if (text == "待删除") e.CellStyle.ForeColor = Skin.Warn;
            else e.CellStyle.ForeColor = Skin.Warn;
        }

        private void DgvResult_CurrentCellDirtyStateChanged(object sender, EventArgs e)
        {
            if (dgvResult == null || !dgvResult.IsCurrentCellDirty) return;
            if (dgvResult.CurrentCell != null && dgvResult.CurrentCell.ColumnIndex == 0)
                dgvResult.CommitEdit(DataGridViewDataErrorContexts.Commit);
        }

        private void DgvResult_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (dgvResult == null || e.RowIndex < 0 || e.ColumnIndex != 0) return;
            var row = dgvResult.Rows[e.RowIndex].DataBoundItem as CleanLogItem;
            if (row == null || !row.IsPending) return;
            dgvResult.Invalidate();
            UpdatePendingUi();
        }

        private void DgvResult_CellBeginEdit(object sender, DataGridViewCellCancelEventArgs e)
        {
            if (e.ColumnIndex != 0) return;
            if (dgvResult == null || e.RowIndex < 0) return;
            var row = dgvResult.Rows[e.RowIndex].DataBoundItem as CleanLogItem;
            if (row == null || !row.IsPending) e.Cancel = true;
        }

        private void DgvResult_ColumnHeaderMouseClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.ColumnIndex == 0) ToggleAllPending();
        }

        /// <summary>全选/取消全选当前待删除清单，已完成的结果行不参与。</summary>
        private void ToggleAllPending()
        {
            if (_busy) return;
            var pending = _results.Where(x => x.IsPending).ToList();
            if (pending.Count == 0)
            {
                MessageBox.Show("当前没有待删除人员，请先点「预检待删人员」生成清单。", "提示");
                return;
            }
            bool all = pending.All(x => x.Selected);
            foreach (var it in pending) it.Selected = !all;
            dgvResult.Invalidate();
            dgvResult.Refresh();
            UpdatePendingUi();
        }

        /// <summary>把预检确认的人员写进下方结果表，形成可逐条勾选的待删清单。</summary>
        private void ShowPendingRows(List<CleanPlanItem> items)
        {
            if (items == null) items = new List<CleanPlanItem>();
            for (int i = _results.Count - 1; i >= 0; i--)
                if (_results[i].IsPending) _results.RemoveAt(i);

            _pendingPlan = items;
            int insert = 0;
            foreach (var p in items)
            {
                p.Selected = true;
                var row = new CleanLogItem
                {
                    Time = DateTime.Now,
                    Device = p.Device,
                    EmpId = p.EmpId,
                    Name = p.StaffName,
                    Result = CleanResult.Pending,
                    Message = "待删除：登记号 " + p.Enroll + (string.IsNullOrEmpty(p.DeviceUserName) ? "" : "，设备姓名 " + p.DeviceUserName),
                    Plan = p,
                    IsPending = true
                };
                row.Selected = true;
                _results.Insert(insert++, row);
            }

            if (cmbResultType != null) cmbResultType.SelectedIndex = 0;
            if (txtResultSearch != null) txtResultSearch.Clear();
            FillResultDevices();
            RefreshResultView();
            UpdatePendingUi();
            if (_pendingPlan.Count > 0)
                ShowHeaderStatus("待删除清单 " + _pendingPlan.Count + " 人已写入执行结果，请勾选后执行");
        }

        private void UpdatePendingUi()
        {
            int total = _results.Count(x => x.IsPending);
            int selected = _results.Count(x => x.IsPending && x.Selected);
            if (lblSelection != null) lblSelection.Text = "已选 " + selected + " / 待删 " + total;
            if (btnSelectAllResults != null)
                btnSelectAllResults.Text = (total > 0 && selected == total) ? "取消全选" : "全选待删";
            if (_busy) return;
            if (btnRunNow != null)
                btnRunNow.Text = selected > 0 ? "立即执行清理 (" + selected + ")" : "立即执行清理";
            if (lblRunHint != null)
            {
                if (selected > 0)
                    lblRunHint.Text = "已选择 " + selected + " 人，点「立即执行清理」后先备份设备数据，再逐条删除。";
                else if (total > 0)
                    lblRunHint.Text = "待删除清单已生成，请在上方表格勾选要删除的人员。";
                else
                    lblRunHint.Text = "先点「预检待删人员」生成清单，勾选人员后点「立即执行清理」逐条删除。";
            }
        }

        private static void CopySelectedRows(DataGridView grid)
        {
            if (grid == null || grid.SelectedRows.Count == 0) return;
            var sb = new StringBuilder();
            foreach (DataGridViewRow row in grid.SelectedRows)
            {
                var vals = new List<string>();
                foreach (DataGridViewCell cell in row.Cells)
                    vals.Add(Convert.ToString(cell.FormattedValue ?? cell.Value));
                sb.AppendLine(string.Join("\t", vals));
            }
            if (sb.Length > 0) Clipboard.SetText(sb.ToString());
        }

        private TabPage BuildMaintenancePage()
        {
            var page = new TabPage("设备维护");

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(0) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 246));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var card = new Card("维护操作") { Dock = DockStyle.Fill, Padding = new Padding(18, 44, 18, 14) };
            var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 8));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var deviceRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
            deviceRow.Controls.Add(new Label { Text = "目标设备", AutoSize = true, ForeColor = Skin.Muted, Margin = new Padding(2, 8, 10, 0) });
            cmbMaintDevice = new ComboBox { Width = 520, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 4, 10, 0) };
            cmbMaintDevice.DropDown += (s, e) => FillMaintDevices();
            deviceRow.Controls.Add(cmbMaintDevice);
            btnMaintUsers = MakeButton("查看人员清单", 122, (s, e) =>
            {
                var dev = SelectedMaintDevice();
                if (dev == null) { MessageBox.Show("请先选择设备"); return; }
                using (var f = new DeviceUsersForm(dev)) f.ShowDialog(this);
            });
            deviceRow.Controls.Add(btnMaintUsers);
            var btnDownloadPeople = MakeButton("下载人员到本地", 130, (s, e) =>
            {
                var dev = SelectedMaintDevice();
                if (dev == null) { MessageBox.Show("请先选择设备"); return; }
                DownloadDevicePeople(dev);
            });
            deviceRow.Controls.Add(btnDownloadPeople);
            var btnLocalPeople = MakeButton("本地人员库", 110, (s, e) => OpenLocalPeople(""));
            deviceRow.Controls.Add(btnLocalPeople);

            var actionRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, Padding = new Padding(0, 2, 0, 0) };
            btnMaintClearLog = MakeButton("清空考勤记录", 122, BtnMaintClearLog_Click);
            btnMaintClearUsers = MakeButton("清空全部人员", 122, BtnMaintClearUsers_Click);
            btnBackup = MakeButton("备份数据", 106, BtnBackup_Click);
            btnRestoreCfg = MakeButton("恢复配置", 106, BtnRestoreCfg_Click);
            btnRestoreUsers = MakeButton("恢复人员到设备", 132, BtnRestoreUsers_Click);
            var btnOpenBackup = MakeButton("打开备份目录", 122, (s, e) =>
            {
                var dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "backup");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                System.Diagnostics.Process.Start(dir);
            });
            actionRow.Controls.AddRange(new Control[] { btnMaintClearLog, btnMaintClearUsers, btnBackup, btnRestoreCfg, btnRestoreUsers, btnOpenBackup });

            var hint = new Label
            {
                Dock = DockStyle.Fill,
                Text = "清空考勤记录只删打卡流水，不动人员；清空全部人员会连同指纹 / 人脸 / 密码一起删除，属于危险操作，请先备份。",
                ForeColor = Skin.Muted,
                Font = Skin.FontUi(9f),
                Padding = new Padding(2, 8, 0, 0)
            };

            content.Controls.Add(deviceRow, 0, 0);
            content.Controls.Add(new Panel(), 0, 1);
            content.Controls.Add(actionRow, 0, 2);
            content.Controls.Add(hint, 0, 3);
            card.Controls.Add(content);

            var logCard = new Card("执行日志") { Dock = DockStyle.Fill, Padding = new Padding(18, 44, 18, 14) };
            rtbMaint = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BackColor = Color.FromArgb(250, 251, 253), BorderStyle = BorderStyle.None, Font = Skin.FontMono(9f) };
            logCard.Controls.Add(rtbMaint);

            root.Controls.Add(card, 0, 0);
            root.Controls.Add(new Panel(), 0, 1);
            root.Controls.Add(logCard, 0, 2);
            page.Controls.Add(root);
            page.Enter += (s, e) => FillMaintDevices();
            return page;
        }

        private void FillMaintDevices()
        {
            int currentIndex = cmbMaintDevice.SelectedIndex;
            cmbMaintDevice.Items.Clear();
            foreach (var d in _devices)
                cmbMaintDevice.Items.Add(d.Display + "  [" + (string.IsNullOrEmpty(d.State) ? "未连接" : d.State) + "]");
            if (_devices.Count == 0) return;
            cmbMaintDevice.SelectedIndex = (currentIndex >= 0 && currentIndex < _devices.Count) ? currentIndex : 0;
        }

        private Device SelectedMaintDevice()
        {
            if (cmbMaintDevice.SelectedIndex < 0) FillMaintDevices();
            if (cmbMaintDevice.SelectedIndex < 0 || cmbMaintDevice.SelectedIndex >= _devices.Count) return null;
            return _devices[cmbMaintDevice.SelectedIndex];
        }

        private void MaintLog(string text)
        {
            SafeInvoke(() =>
            {
                rtbMaint.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + text + Environment.NewLine);
                Logger.Info("[维护] " + text);
            });
        }

        private void BtnMaintClearLog_Click(object sender, EventArgs e)
        {
            var dev = SelectedMaintDevice();
            if (dev == null) { MessageBox.Show("请先选择设备"); return; }
            if (MessageBox.Show("将清空 " + dev.Display + " 上的全部打卡记录（人员保留）。\n此操作不可恢复，确定继续？",
                "清空考勤记录", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;

            Task.Run(() =>
            {
                var r = ZkDevice.RunSta(() =>
                {
                    ZkDevice zk = null;
                    try
                    {
                        zk = new ZkDevice();
                        if (!zk.Connect(dev.Ip, dev.Port, dev.CommPassword)) return BuildConnectFailure(dev, zk.LastErrorCode);
                        string msg;
                        return zk.ClearAttLog(out msg) ? "已清空考勤记录" : msg;
                    }
                    catch (Exception ex) { return "异常：" + ex.Message; }
                    finally { if (zk != null) zk.Dispose(); }
                });
                MaintLog(dev.Ip + " " + r);
                SafeInvoke(() => MessageBox.Show(r));
            });
        }

        private void BtnMaintClearUsers_Click(object sender, EventArgs e)
        {
            var dev = SelectedMaintDevice();
            if (dev == null) { MessageBox.Show("请先选择设备"); return; }
            if (MessageBox.Show("将删除 " + dev.Display + " 上的**全部人员**（含指纹/密码/卡）！\n这是危险操作，确定继续？",
                "清空全部人员", MessageBoxButtons.OKCancel, MessageBoxIcon.Error) != DialogResult.OK) return;
            if (MessageBox.Show("再次确认：真的要清空该设备的全部人员吗？", "最后确认",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;

            Task.Run(() =>
            {
                var r = ZkDevice.RunSta(() =>
                {
                    ZkDevice zk = null;
                    try
                    {
                        zk = new ZkDevice();
                        if (!zk.Connect(dev.Ip, dev.Port, dev.CommPassword)) return BuildConnectFailure(dev, zk.LastErrorCode);
                        string msg;
                        zk.ClearAllUsers(enroll => MaintLog("  已删除 " + enroll), out msg);
                        return msg;
                    }
                    catch (Exception ex) { return "异常：" + ex.Message; }
                    finally { if (zk != null) zk.Dispose(); }
                });
                MaintLog(dev.Ip + " " + r);
                SafeInvoke(() => MessageBox.Show(r));
            });
        }

        private void BtnBackup_Click(object sender, EventArgs e)
        {
            var ask = MessageBox.Show("是否同时导出各设备的考勤记录（打卡流水）？\n\n是=含考勤记录；否=只备份配置与人员名单",
                "备份选项", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (ask == DialogResult.Cancel) return;
            bool includeAtt = ask == DialogResult.Yes;

            using (var dlg = new SaveFileDialog
            {
                Filter = "备份文件|*.zip",
                FileName = "zk-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip",
                InitialDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "backup")
            })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                var path = dlg.FileName;
                MaintLog("开始备份到 " + path);
                Task.Run(() =>
                {
                    try
                    {
                        var zip = BackupService.Backup(CleanupEngine.EnabledDevices(_devices), includeAtt, MaintLog);
                        SafeInvoke(() => MessageBox.Show("备份完成：\n" + zip));
                    }
                    catch (Exception ex)
                    {
                        MaintLog("备份失败：" + ex.Message);
                        SafeInvoke(() => MessageBox.Show("备份失败：" + ex.Message));
                    }
                });
            }
        }

        private void BtnRestoreCfg_Click(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog { Filter = "备份文件|*.zip" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                if (MessageBox.Show("将用备份中的配置覆盖当前 settings.xml / devices.xml（原文件会另存 .bak）。\n是否继续？",
                    "恢复配置", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
                string msg;
                bool ok = BackupService.RestoreConfig(dlg.FileName, out msg);
                MaintLog(msg);
                if (ok)
                {
                    MessageBox.Show(msg + "\n\n程序将重启以加载新配置。", "恢复配置");
                    Application.Restart();
                }
                else MessageBox.Show(msg);
            }
        }

        private void BtnRestoreUsers_Click(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog { Filter = "备份文件|*.zip" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                if (MessageBox.Show("将把备份中的人员逐个写回设备（按 IP 匹配当前设备列表）。\n不会删除设备上已有的其他人员，是否继续？",
                    "恢复人员", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                var path = dlg.FileName;
                Task.Run(() =>
                {
                    try
                    {
                        var text = BackupService.RestoreUsers(path, new List<Device>(_devices), MaintLog);
                        SafeInvoke(() => MessageBox.Show(text));
                    }
                    catch (Exception ex)
                    {
                        MaintLog("恢复人员失败：" + ex.Message);
                        SafeInvoke(() => MessageBox.Show("恢复人员失败：" + ex.Message));
                    }
                });
            }
        }

        private TabPage BuildUpdatePage()
        {
            var page = new TabPage("在线升级");
            var card = new Card("在线升级") { Dock = DockStyle.Fill, Padding = new Padding(24, 54, 24, 20) };
            var content = new Panel { Dock = DockStyle.Fill, BackColor = Skin.Surface };

            lblUpdateVersion = new Label
            {
                Text = "当前版本：v" + FormatVersion(UpdateService.LocalVersion),
                AutoSize = true,
                Location = new Point(6, 6),
                Font = Skin.FontUi(12f, FontStyle.Bold),
                ForeColor = Skin.Text
            };
            btnCheckUpdate = MakePrimaryButton("检查升级", 136, BtnCheckUpdate_Click);
            btnCheckUpdate.Location = new Point(6, 44);
            btnCheckUpdate.Size = new Size(136, 38);
            lblUpdateState = new Label
            {
                Text = "尚未检查",
                AutoSize = true,
                Location = new Point(156, 54),
                ForeColor = Skin.Muted,
                Font = Skin.FontUi(9.5f)
            };
            var hint = new Label
            {
                Text = "点击“检查升级”后弹窗显示最新版本与升级按钮。\r\n支持跨版本直接升级到最新版，不需要逐个版本安装。",
                AutoSize = false,
                Location = new Point(6, 98),
                Size = new Size(900, 48),
                ForeColor = Skin.Muted,
                Font = Skin.FontUi(9f)
            };

            content.Controls.Add(lblUpdateVersion);
            content.Controls.Add(btnCheckUpdate);
            content.Controls.Add(lblUpdateState);
            content.Controls.Add(hint);
            card.Controls.Add(content);
            page.Controls.Add(card);
            return page;
        }

        private void BtnCheckUpdate_Click(object sender, EventArgs e)
        {
            CheckForUpdates();
        }

        private void CheckForUpdates()
        {
            if (_checkingUpdate) return;
            _checkingUpdate = true;
            if (btnCheckUpdate != null) btnCheckUpdate.Enabled = false;
            if (lblUpdateState != null)
            {
                lblUpdateState.Text = "检查中…";
                lblUpdateState.ForeColor = Skin.Muted;
            }
            Logger.Info("检查更新（自动使用官方仓库）");

            Task.Run(() =>
            {
                ReleaseInfo latest = null;
                string error = null;
                try
                {
                    // 直接读取全部 Release 并选最高版本，支持跨版本升级，不依赖 GitHub 的 latest 缓存
                    latest = UpdateService.GetLatest(UpdateService.DefaultSource, "");
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    Logger.Warn("检查更新失败：" + ex.Message);
                }

                SafeInvoke(() =>
                {
                    _checkingUpdate = false;
                    if (btnCheckUpdate != null) btnCheckUpdate.Enabled = true;

                    if (latest == null)
                    {
                        if (lblUpdateState != null)
                        {
                            lblUpdateState.Text = "检查失败";
                            lblUpdateState.ForeColor = Skin.Danger;
                        }
                        using (var dlg = new UpdateDialog(null, UpdateService.LocalVersion, error))
                            dlg.ShowDialog(this);
                        return;
                    }

                    _latest = latest;
                    var newer = latest.Version > UpdateService.LocalVersion;
                    if (lblUpdateState != null)
                    {
                        lblUpdateState.Text = newer ? ("发现新版本 " + latest.Tag) : "已是最新版本";
                        lblUpdateState.ForeColor = newer ? Skin.Success : Skin.Muted;
                    }

                    if (!newer)
                    {
                        // 没有新版本不弹升级对话框，只给一个 5 秒自动消失的轻提示。
                        ShowToast("已经是最新版了");
                        return;
                    }

                    using (var dlg = new UpdateDialog(latest, UpdateService.LocalVersion, null))
                        dlg.ShowDialog(this);
                });
            });
        }

        /// <summary>右下角轻提示，5 秒自动关闭；用于“已是最新版”等不需要用户操作的提示。</summary>
        private void ShowToast(string text)
        {
            try
            {
                if (_toast != null && !_toast.IsDisposed) _toast.Close();
                if (_toastTimer != null) { _toastTimer.Stop(); _toastTimer.Dispose(); }

                var toast = new Form
                {
                    FormBorderStyle = FormBorderStyle.None,
                    ShowInTaskbar = false,
                    StartPosition = FormStartPosition.Manual,
                    ClientSize = new Size(340, 82),
                    BackColor = Skin.Border,
                    TopMost = true,
                    Padding = new Padding(1)
                };
                var body = new Panel { Dock = DockStyle.Fill, BackColor = Skin.Surface };
                var lbl = new Label
                {
                    Text = text,
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = Skin.FontUi(12f, FontStyle.Bold),
                    ForeColor = Skin.Text,
                    Padding = new Padding(12)
                };
                body.Controls.Add(lbl);
                toast.Controls.Add(body);
                toast.Click += (s, e) => toast.Close();
                lbl.Click += (s, e) => toast.Close();

                var area = Screen.FromControl(this).WorkingArea;
                toast.Location = new Point(area.Right - toast.Width - 20, area.Bottom - toast.Height - 20);

                var timer = new System.Windows.Forms.Timer { Interval = 5000 };
                timer.Tick += (s, e) =>
                {
                    timer.Stop();
                    if (!toast.IsDisposed) toast.Close();
                };
                toast.FormClosed += (s, e) =>
                {
                    timer.Stop();
                    timer.Dispose();
                    if (_toast == toast) _toast = null;
                };
                _toast = toast;
                _toastTimer = timer;
                toast.Show(this);
                timer.Start();
            }
            catch { }
        }


        private static string FormatVersion(Version v)
        {
            return UpdateService.FormatVersion(v);
        }

        private TabPage BuildLogPage()
        {
            var page = new TabPage("运行日志");
            var card = new Card("运行日志") { Dock = DockStyle.Fill, Padding = new Padding(18, 44, 18, 14) };

            var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var top = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, Padding = new Padding(0, 2, 0, 4) };
            top.Controls.Add(MakeButton("打开日志目录", 112, (s, e) => System.Diagnostics.Process.Start(Logger.LogDirectory)));
            top.Controls.Add(MakeButton("清空显示", 88, (s, e) => rtbLog.Clear()));
            top.Controls.Add(MakeButton("复制全部", 88, (s, e) => Clipboard.SetText(rtbLog.Text)));

            rtbLog = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BackColor = Color.FromArgb(250, 251, 253),
                BorderStyle = BorderStyle.None,
                Font = Skin.FontMono(9f),
                WordWrap = false,
                DetectUrls = false
            };
            content.Controls.Add(top, 0, 0);
            content.Controls.Add(rtbLog, 0, 1);
            card.Controls.Add(content);
            page.Controls.Add(card);
            return page;
        }

        private TabPage BuildSettingsPage()
        {
            var page = new TabPage("设置");
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(0) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 158));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 196));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var autoCard = new Card("启动设置") { Dock = DockStyle.Fill, Padding = new Padding(18, 46, 18, 14) };
            var autoGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
            autoGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            autoGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 66));
            autoGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            autoGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var autoTitle = new Label
            {
                Text = "启动时自动连接全部启用设备",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = Skin.FontUi(11f, FontStyle.Bold),
                ForeColor = Skin.Text
            };
            var autoHint = new Label
            {
                Text = "开启后，程序启动会自动连接所有已启用设备；关闭后只自动测试数据库，设备需手动连接。修改立即保存，下次启动生效。",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.TopLeft,
                Font = Skin.FontUi(9f),
                ForeColor = Skin.Muted,
                Padding = new Padding(0, 2, 8, 0)
            };
            _toggleAutoConnect = new ToggleSwitch
            {
                Checked = _settings.AutoConnectOnStartup,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Margin = new Padding(0, 2, 0, 0)
            };
            _toggleAutoConnect.CheckedChanged += ToggleAutoConnect_CheckedChanged;

            autoGrid.Controls.Add(autoTitle, 0, 0);
            autoGrid.Controls.Add(_toggleAutoConnect, 1, 0);
            autoGrid.Controls.Add(autoHint, 0, 1);
            autoGrid.SetColumnSpan(autoHint, 2);
            autoCard.Controls.Add(autoGrid);
            root.Controls.Add(autoCard, 0, 0);

            var localCard = new Card("本地单机数据库（SQLite）") { Dock = DockStyle.Fill, Padding = new Padding(18, 46, 18, 10) };
            lblLocalDb = new Label
            {
                Text = "正在检测…",
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.TopLeft,
                ForeColor = Skin.Muted,
                Font = Skin.FontUi(9f)
            };
            localCard.Controls.Add(lblLocalDb);
            var localButtons = new Panel { Dock = DockStyle.Bottom, Height = 68 };
            var btnLogs = new FlatButton("删除日志") { Location = new Point(0, 2), Width = 104, Height = 28 };
            btnLogs.Click += (s, e) => { using (var f = new DeleteLogForm()) f.ShowDialog(this); RefreshLocalDbCard(); };
            localButtons.Controls.Add(btnLogs);
            var btnOpenDb = new FlatButton("打开数据目录") { Location = new Point(114, 2), Width = 116, Height = 28 };
            btnOpenDb.Click += (s, e) =>
            {
                try { System.Diagnostics.Process.Start("explorer.exe", LocalStore.DataDir); } catch { }
            };
            localButtons.Controls.Add(btnOpenDb);
            var btnRefreshDb = new FlatButton("刷新统计") { Location = new Point(240, 2), Width = 100, Height = 28 };
            btnRefreshDb.Click += (s, e) => RefreshLocalDbCard();
            localButtons.Controls.Add(btnRefreshDb);

            var btnBackupDb = new FlatButton("备份数据库") { Location = new Point(0, 36), Width = 104, Height = 28 };
            btnBackupDb.Click += (s, e) => BackupLocalDb();
            localButtons.Controls.Add(btnBackupDb);
            var btnRestoreDb = new FlatButton("恢复数据库") { Location = new Point(114, 36), Width = 104, Height = 28 };
            btnRestoreDb.Click += (s, e) => RestoreLocalDb();
            localButtons.Controls.Add(btnRestoreDb);
            var btnPurgeLogs = new FlatButton("清理旧日志") { Location = new Point(228, 36), Width = 104, Height = 28 };
            btnPurgeLogs.Click += (s, e) =>
            {
                if (MessageBox.Show("将清理 90 天前的删除日志和上传日志，人员与指纹保留。继续？", "清理旧日志",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                var n = LocalStore.PurgeLogs(90);
                RefreshLocalDbCard();
                MessageBox.Show(n < 0 ? "清理失败，请查看运行日志。" : "已清理 " + n + " 条旧日志。", "清理旧日志");
            };
            localButtons.Controls.Add(btnPurgeLogs);
            var lblBackupHint = new Label
            {
                Text = "备份=单文件数据库；恢复会覆盖当前人员/指纹/日志缓存",
                AutoSize = true,
                Location = new Point(342, 42),
                ForeColor = Skin.Muted,
                Font = Skin.FontUi(8.5f)
            };
            localButtons.Controls.Add(lblBackupHint);
            localCard.Controls.Add(localButtons);
            root.Controls.Add(localCard, 0, 2);

            var menuCard = new Card("设置菜单") { Dock = DockStyle.Fill, Padding = new Padding(18, 46, 18, 16) };
            var menu = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            menu.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
            menu.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
            menu.Controls.Add(MakeSettingsLink("运行日志", "查看连接、统计、删除和异常诊断记录", (s, e) => ShowPage(6)), 0, 0);
            menu.Controls.Add(MakeSettingsLink("在线升级", "检查 GitHub 最新版本并一键升级", (s, e) => ShowPage(7)), 0, 1);
            menuCard.Controls.Add(menu);
            root.Controls.Add(menuCard, 0, 4);

            page.Controls.Add(root);
            return page;
        }

        private Control MakeSettingsLink(string title, string desc, EventHandler onClick)
        {
            var row = new Panel { Dock = DockStyle.Fill, BackColor = Skin.Surface, Cursor = Cursors.Hand, Margin = new Padding(0, 0, 0, 4) };
            row.Paint += (s, e) =>
            {
                using (var pen = new Pen(Skin.Border))
                    e.Graphics.DrawLine(pen, 2, row.Height - 1, row.Width - 2, row.Height - 1);
            };

            var inner = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(2, 0, 2, 0) };
            inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            inner.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));

            var texts = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            texts.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            texts.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var t = new Label
            {
                Text = title,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = Skin.FontUi(10.5f, FontStyle.Bold),
                ForeColor = Skin.Text,
                Cursor = Cursors.Hand
            };
            var d = new Label
            {
                Text = desc,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.TopLeft,
                Font = Skin.FontUi(9f),
                ForeColor = Skin.Muted,
                Cursor = Cursors.Hand
            };
            texts.Controls.Add(t, 0, 0);
            texts.Controls.Add(d, 0, 1);

            var arrow = new Label
            {
                Text = "›",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = Skin.FontUi(16f, FontStyle.Bold),
                ForeColor = Skin.Accent,
                Cursor = Cursors.Hand
            };

            row.Click += onClick;
            t.Click += onClick;
            d.Click += onClick;
            arrow.Click += onClick;
            inner.Controls.Add(texts, 0, 0);
            inner.Controls.Add(arrow, 1, 0);
            row.Controls.Add(inner);
            return row;
        }

        private void BackupLocalDb()
        {
            using (var dlg = new SaveFileDialog
            {
                Filter = "SQLite 数据库|*.db",
                FileName = "zk-local-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".db"
            })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                var ok = LocalStore.Backup(dlg.FileName);
                MessageBox.Show(ok ? "已备份到：\n" + dlg.FileName : "备份失败：" + LocalStore.LastError, "本地数据库备份",
                    MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }
        }

        private void RestoreLocalDb()
        {
            using (var dlg = new OpenFileDialog { Filter = "SQLite 数据库|*.db|所有文件|*.*" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (MessageBox.Show("恢复会覆盖当前本地库中的人员缓存、指纹和日志，确定继续？", "恢复本地数据库",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
                var ok = LocalStore.Restore(dlg.FileName);
                RefreshLocalDbCard();
                MessageBox.Show(ok ? "已恢复本地数据库，当前统计已刷新。" : "恢复失败：" + LocalStore.LastError, "本地数据库恢复",
                    MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }
        }

        private void RefreshLocalDbCard()
        {
            if (lblLocalDb == null) return;
            if (LocalStore.Available)
            {
                lblLocalDb.ForeColor = Skin.Muted;
                lblLocalDb.Text = "数据库：data\\zk-local.db（程序目录，便于随程序备份）\r\n" +
                    "人员缓存 " + LocalStore.CountStaff() + " 人 · 指纹 " + LocalStore.CountFingerprints() +
                    " 枚 · 删除日志 " + LocalStore.CountDeleteLogs() + " 条 · 上传日志 " + LocalStore.CountUploadLogs() + " 条\r\n" +
                    "设备人员 " + LocalStore.CountDevicePeople() + " 人（按设备下载，可在设备维护页打开本地人员库）";
            }
            else
            {
                lblLocalDb.ForeColor = Skin.Danger;
                lblLocalDb.Text = "本地数据库不可用：" + LocalStore.LastError;
            }
        }

        private void ToggleAutoConnect_CheckedChanged(object sender, EventArgs e)
        {
            if (_settings == null || _toggleAutoConnect == null) return;
            _settings.AutoConnectOnStartup = _toggleAutoConnect.Checked;
            try
            {
                _settings.Save();
                ShowHeaderStatus(_toggleAutoConnect.Checked
                    ? "设置已保存：下次启动自动连接设备"
                    : "设置已保存：下次启动不自动连接设备");
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存设置失败：" + ex.Message, "设置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ================= 辅助 UI =================

        private static Button MakeButton(string text, int width, EventHandler onClick)
        {
            return MakeButton(text, width, 30, onClick);
        }

        private static Button MakeButton(string text, int width, int height, EventHandler onClick)
        {
            var btn = new FlatButton(text) { Width = width, Height = height, Margin = new Padding(4, 4, 4, 4) };
            btn.Click += onClick;
            return btn;
        }

        private static Button MakePrimaryButton(string text, int width, EventHandler onClick)
        {
            var btn = new FlatButton(text, true) { Width = width, Height = 30, Margin = new Padding(4, 4, 4, 4) };
            btn.Click += onClick;
            return btn;
        }

        private static Label MakeLabel(string text, int x, int y)
        {
            return new Label { Text = text, AutoSize = true, Location = new Point(x, y) };
        }

        private static TextBox MakeTextBox(int x, int y, int width)
        {
            return new TextBox { Location = new Point(x, y), Width = width };
        }

        private static void AddTextColumn(DataGridView grid, string prop, string header, int width)
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = prop, DataPropertyName = prop, HeaderText = header, Width = width });
        }

        private void BindLog()
        {
            Logger.OnLine += line =>
            {
                if (IsDisposed) return;
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (rtbLog == null) return;
                        rtbLog.AppendText(line + Environment.NewLine);
                        if (rtbLog.Lines.Length > 5000) rtbLog.Clear();
                    }));
                }
                catch { }
            };
        }

        private void LoadSettingsToUi()
        {
            txtDbServer.Text = _settings.DbServer;
            txtDbName.Text = _settings.DbName;
            txtDbUser.Text = _settings.DbUser;
            txtDbPwd.Text = _settings.DbPassword;
            txtExcelPath.Text = _settings.ExcelPath;
            chkAuto.Checked = _settings.AutoDeleteEnabled || string.IsNullOrEmpty(_settings.LastAutoRunDate);
            chkSyncTime.Checked = _settings.AutoSyncDeviceTime || string.IsNullOrEmpty(_settings.LastAutoRunDate);
            chkByEnroll.Checked = true; // 2.3.4 起固定按工号（=设备登记号）匹配，避免按卡号删错人
            dtpAutoTime.Value = DateTime.Today.AddHours(19);
            try
            {
                var t = DateTime.ParseExact(_settings.AutoDeleteTime, "HH:mm", null);
                dtpAutoTime.Value = DateTime.Today.AddHours(t.Hour).AddMinutes(t.Minute);
            }
            catch { dtpAutoTime.Value = DateTime.Today.AddHours(18); }

            if (string.Equals(_settings.AutoDeleteMode, "Once", StringComparison.OrdinalIgnoreCase))
                rbModeOnce.Checked = true;
            else
                rbModeDaily.Checked = true;
            DateTime once;
            dtpAutoDate.Value = DateTime.TryParse(_settings.AutoDeleteDate, out once) ? once.Date : DateTime.Today;

            txtScanPrefix.Text = string.IsNullOrWhiteSpace(_settings.ScanPrefixes)
                ? string.Join(",", LanScanner.LocalPrefixes().ToArray())
                : _settings.ScanPrefixes;
            txtScanTimeout.Text = _settings.ScanTimeoutMs.ToString();

            UpdateAutoStateLabel();
        }

        private void UpdateAutoStateLabel()
        {
            if (lblTaskState == null || chkAuto == null) return;
            if (chkAuto.Checked)
            {
                lblTaskState.Text = "每日自动：" + dtpAutoTime.Value.ToString("HH:mm") + (chkSyncTime.Checked ? "（校时 + 删人）" : "（仅删人）");
                lblTaskState.ForeColor = Color.ForestGreen;
            }
            else
            {
                lblTaskState.Text = "每日自动任务：未启用";
                lblTaskState.ForeColor = Color.DimGray;
            }
        }

        private void SaveSettingsFromUi()
        {
            _settings.DbServer = txtDbServer.Text.Trim();
            _settings.DbName = txtDbName.Text.Trim();
            _settings.DbUser = txtDbUser.Text.Trim();
            _settings.DbPassword = txtDbPwd.Text;
            _settings.ExcelPath = txtExcelPath.Text.Trim();
            _settings.AutoDeleteEnabled = chkAuto.Checked;
            _settings.AutoSyncDeviceTime = chkSyncTime.Checked;
            _settings.AutoDeleteTime = dtpAutoTime.Value.ToString("HH:mm");
            if (rbModeOnce != null)
            {
                _settings.AutoDeleteMode = rbModeOnce.Checked ? "Once" : "Daily";
                _settings.AutoDeleteDate = dtpAutoDate.Value.ToString("yyyy-MM-dd");
            }
            _settings.DeleteByEnrollNumber = chkByEnroll.Checked;
            _settings.ScanPrefixes = txtScanPrefix.Text.Trim();
            int timeout;
            _settings.ScanTimeoutMs = int.TryParse(txtScanTimeout.Text, out timeout) && timeout > 0 ? timeout : 300;
            _settings.Save();
        }

        private void SaveSettingsQuiet()
        {
            try { SaveSettingsFromUi(); }
            catch (Exception ex) { Logger.Warn("保存配置失败：" + ex.Message); }
        }

        private void RefreshDeviceGrid()
        {
            dgvDevices.DataSource = new BindingSource { DataSource = _devices };
            RefreshHeaderStatus();
        }

        // ================= 设备页事件 =================

        private void BtnScan_Click(object sender, EventArgs e)
        {
            if (_busy) return;
            var ips = LanScanner.ExpandPrefixes(txtScanPrefix.Text);
            if (ips.Count == 0) { MessageBox.Show("网段格式不对，例：192.168.1.0,172.30.0.0 或 192.168.1.10-60"); return; }

            int timeout = int.Parse(txtScanTimeout.Text == "" ? "300" : txtScanTimeout.Text);
            int threads = int.Parse(txtScanThreads.Text == "" ? "64" : txtScanThreads.Text);
            _scanTotal = ips.Count;
            progressBar1.Maximum = ips.Count;
            progressBar1.Value = 0;
            _scanCts = new CancellationTokenSource();
            btnScan.Enabled = false;
            btnStopScan.Enabled = true;
            lblScanState.Text = "扫描中 0/" + _scanTotal;
            Logger.Info("开始扫描 " + txtScanPrefix.Text + "，端口 4370，线程 " + threads);

            var token = _scanCts.Token;
            Task.Run(() =>
            {
                var found = LanScanner.ScanHosts(ips, LanScanner.DefaultPort, timeout, threads,
                    (done, total) => SafeInvoke(() =>
                    {
                        if (done % 40 == 0 || done == total)
                        {
                            progressBar1.Maximum = total;
                            progressBar1.Value = Math.Min(done, progressBar1.Maximum);
                            lblScanState.Text = "扫描中 " + done + "/" + total;
                        }
                    }),
                    ip => SafeInvoke(() => AddOrUpdateDevice(ip)),
                    token);

                SafeInvoke(() =>
                {
                    progressBar1.Value = progressBar1.Maximum;
                    lblScanState.Text = "端口扫描完成，发现 " + found.Count + " 台，正在识别型号…";
                    btnStopScan.Enabled = false;
                });

                // 第二阶段：校验是否中控设备
                foreach (var ip in found)
                {
                    if (token.IsCancellationRequested) break;
                    DeviceInfo info = null;
                    bool ok = ZkDevice.IsZkDevice(ip, LanScanner.DefaultPort, "", out info);
                    var capturedInfo = info;
                    SafeInvoke(() => UpdateScanResult(ip, ok, capturedInfo));
                }

                SafeInvoke(() =>
                {
                    btnScan.Enabled = true;
                    btnStopScan.Enabled = false;
                    lblScanState.Text = "完成，共发现 " + found.Count + " 台可选设备";
                    SaveDevicesSilent();
                });
            });
        }

        private void AddOrUpdateDevice(string ip)
        {
            var exist = _devices.FirstOrDefault(d => d.Ip == ip);
            if (exist != null)
            {
                exist.State = "端口开放";
                return;
            }
            _devices.Add(new Device
            {
                Name = "自动发现 " + ip,
                Ip = ip,
                Port = LanScanner.DefaultPort,
                Kind = "考勤机",
                Enabled = true,
                State = "识别中…"
            });
        }

        private void UpdateScanResult(string ip, bool verified, DeviceInfo info)
        {
            var dev = _devices.FirstOrDefault(d => d.Ip == ip);
            if (dev == null) return;
            if (verified && info != null)
            {
                dev.State = "可用";
                dev.Serial = info.Serial;
                dev.Model = info.ProductCode;
                dev.Firmware = info.Firmware;
                dev.Name = string.IsNullOrEmpty(info.ProductCode) ? ("中控 " + ip) : (info.ProductCode + " " + ip);
            }
            else
            {
                dev.State = "端口开放（未识别为中控）";
            }
        }

        private void BtnAddDevice_Click(object sender, EventArgs e)
        {
            _devices.Add(new Device { Name = "手动添加", Ip = "192.168.1.", Port = 4370, State = "未连接" });
            if (dgvDevices.Rows.Count > 0)
            {
                dgvDevices.CurrentCell = dgvDevices.Rows[dgvDevices.Rows.Count - 1].Cells[0];
                dgvDevices.BeginEdit(true);
            }
        }

        private void BtnRemoveDevice_Click(object sender, EventArgs e)
        {
            if (dgvDevices.CurrentRow == null) return;
            var dev = dgvDevices.CurrentRow.DataBoundItem as Device;
            if (dev == null) return;
            if (MessageBox.Show("确认删除设备：" + dev.Display + " ？", "确认", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            _devices.Remove(dev);
            SaveDevicesSilent();
        }

        private void BtnSaveDevices_Click(object sender, EventArgs e)
        {
            try
            {
                dgvDevices.EndEdit();
                DeviceStore.Save(new List<Device>(_devices));
                Logger.Info("设备列表已保存，共 " + _devices.Count + " 条");
                MessageBox.Show("已保存 " + _devices.Count + " 台设备");
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存失败：" + ex.Message);
            }
        }

        private void SaveDevicesSilent()
        {
            try { DeviceStore.Save(new List<Device>(_devices)); }
            catch (Exception ex) { Logger.Warn("自动保存设备列表失败：" + ex.Message); }
        }

        private void BtnTestConn_Click(object sender, EventArgs e)
        {
            var dev = GetSelectedDevice();
            if (dev == null) { MessageBox.Show("请先选中一行设备"); return; }
            RunDeviceOp(dev);
        }

        private void BtnReadInfo_Click(object sender, EventArgs e)
        {
            var dev = GetSelectedDevice();
            if (dev == null) { MessageBox.Show("请先选中一行设备"); return; }
            using (var f = new DeviceUsersForm(dev)) f.ShowDialog(this);
        }

        private void BtnSelectAll_Click(object sender, EventArgs e)
        {
            dgvDevices.EndEdit();
            foreach (var d in _devices) d.Selected = true;
            dgvDevices.Refresh();
            ShowHeaderStatus("已勾选 " + _devices.Count + " 台设备");
        }

        private void BtnUnselectAll_Click(object sender, EventArgs e)
        {
            dgvDevices.EndEdit();
            foreach (var d in _devices) d.Selected = false;
            dgvDevices.Refresh();
            RefreshHeaderStatus();
        }

        private void BtnUploadUsers_Click(object sender, EventArgs e)
        {
            dgvDevices.EndEdit();
            var selected = _devices.Where(d => d.Selected).ToList();
            OpenUploadDialog(selected.Count > 0 ? selected : null);
        }

        private void BtnMatrix_Click(object sender, EventArgs e)
        {
            var staff = _activeStaff == null ? new List<Staff>() : _activeStaff.Where(s => !string.Equals(s.State, "F", StringComparison.OrdinalIgnoreCase)).ToList();
            if (staff.Count == 0)
                staff = LocalStore.GetStaff().Where(s => !string.Equals(s.State, "F", StringComparison.OrdinalIgnoreCase)).ToList();
            if (staff.Count == 0)
            {
                MessageBox.Show("还没有在职人员。请先打开左侧「在职人员清单」刷新，或到「数据源」读取名单。", "人员差异矩阵");
                return;
            }
            var devices = _devices.Where(d => d.Enabled).ToList();
            if (devices.Count == 0) { MessageBox.Show("没有启用的设备。", "人员差异矩阵"); return; }
            using (var f = new DeviceMatrixForm(staff, devices)) f.ShowDialog(this);
        }

        private void DgvDevices_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            var col = dgvDevices.Columns[e.ColumnIndex].DataPropertyName;
            if (col != "State") return;
            var text = Convert.ToString(e.Value) ?? "";
            if (text.Contains("已连接") || text == "可用")
                e.CellStyle.ForeColor = Skin.Success;
            else if (text.Contains("失败") || text.Contains("异常") || text.Contains("未识别"))
                e.CellStyle.ForeColor = Skin.Danger;
            else if (text.Contains("端口开放") || text.Contains("识别中") || text.Contains("连接中"))
                e.CellStyle.ForeColor = Skin.Warn;
            else
                e.CellStyle.ForeColor = Skin.Muted;
        }

        private void BtnConnectSelected_Click(object sender, EventArgs e)
        {
            if (_busy) return;
            dgvDevices.EndEdit();
            var list = _devices.Where(d => d.Selected).ToList();
            if (list.Count == 0)
            {
                MessageBox.Show("请先勾选要连接的设备（可先点“全选”）", "提示");
                return;
            }

            _busy = true;
            btnScan.Enabled = false;
            progressBar1.Maximum = list.Count;
            progressBar1.Value = 0;
            int done = 0;
            Task.Run(() =>
            {
                foreach (var dev in list)
                {
                    if (!RunStaBounded(20, () =>
                    {
                        ZkDevice zk = null;
                        try
                        {
                            zk = new ZkDevice();
                            if (!zk.Connect(dev.Ip, dev.Port, dev.CommPassword))
                            {
                                int code = zk.LastErrorCode;
                                string detail = BuildConnectFailure(dev, code);
                                SafeInvoke(() => { dev.LastError = detail; dev.State = ShortConnectFailure(detail, code); });
                                return 0;
                            }
                            var info = zk.ReadInfo();
                            string msg;
                            var stats = zk.GetStats(out msg);
                            SafeInvoke(() =>
                            {
                                dev.Serial = info.Serial;
                                dev.Model = info.ProductCode;
                                dev.Firmware = info.Firmware;
                                dev.UserCount = stats.Users;
                                dev.FingerCount = stats.Fingerprints;
                                dev.FaceCount = stats.Faces;
                                dev.AdminCount = stats.Admins;
                                dev.State = "已连接";
                            });
                            Logger.Info("连接+统计 " + dev.Display + "：" + msg);
                        }
                        catch (Exception ex)
                        {
                            SafeInvoke(() => dev.State = "异常：" + ex.Message);
                        }
                        finally
                        {
                            if (zk != null) zk.Dispose();
                        }
                        return 0;
                    }))
                    {
                        SafeInvoke(() => { dev.State = "连接+统计超时（20s）"; dev.LastError = "连接+统计超时：20 秒内未完成，请查看设备网络或改用右键单独重试。"; });
                    }
                    done++;
                    int d = done;
                    SafeInvoke(() =>
                    {
                        progressBar1.Value = Math.Min(d, progressBar1.Maximum);
                        lblScanState.Text = "连接+统计 " + d + "/" + list.Count;
                    });
                }
                SafeInvoke(() =>
                {
                    _busy = false;
                    btnScan.Enabled = true;
                    lblScanState.Text = "批量连接+统计完成：" + list.Count + " 台";
                    RefreshHeaderStatus();
                    dgvDevices.Refresh();
                });
            });
        }

        /// <summary>程序启动后自动连接全部启用设备（只连接并读设备信息，不做人员统计，避免拖慢启动）。</summary>
        private void AutoConnectDevicesOnStartup()
        {
            if (_busy) return;
            var list = _devices.Where(d => d.Enabled).ToList();
            if (list.Count == 0) return;

            _busy = true;
            btnScan.Enabled = false;
            progressBar1.Maximum = list.Count;
            progressBar1.Value = 0;
            lblScanState.Text = "启动自动连接 0/" + list.Count;
            int done = 0;

            Task.Run(() =>
            {
                foreach (var dev in list)
                {
                    SafeInvoke(() => { dev.State = "连接中…"; RefreshHeaderStatus(); });
                    if (!RunStaBounded(8, () =>
                    {
                        ZkDevice zk = null;
                        try
                        {
                            zk = new ZkDevice();
                            if (!zk.Connect(dev.Ip, dev.Port, dev.CommPassword))
                            {
                                int code = zk.LastErrorCode;
                                string detail = BuildConnectFailure(dev, code);
                                SafeInvoke(() => { dev.LastError = detail; dev.State = ShortConnectFailure(detail, code); RefreshHeaderStatus(); });
                                return 0;
                            }
                            DeviceInfo info = null;
                            try { info = zk.ReadInfo(); } catch { }
                            SafeInvoke(() =>
                            {
                                if (info != null)
                                {
                                    dev.Serial = info.Serial;
                                    dev.Model = info.ProductCode;
                                    dev.Firmware = info.Firmware;
                                }
                                dev.State = "已连接";
                                RefreshHeaderStatus();
                            });
                        }
                        catch (Exception ex)
                        {
                            SafeInvoke(() => { dev.State = "异常：" + ex.Message; RefreshHeaderStatus(); });
                        }
                        finally
                        {
                            if (zk != null) zk.Dispose();
                        }
                        return 0;
                    }))
                    {
                        SafeInvoke(() => { dev.State = "连接超时（8s）"; dev.LastError = "连接超时：8 秒内未返回，请检查 IP/端口/网络。"; RefreshHeaderStatus(); });
                    }
                    done++;
                    int d = done;
                    SafeInvoke(() =>
                    {
                        progressBar1.Value = Math.Min(d, progressBar1.Maximum);
                        lblScanState.Text = "启动自动连接 " + d + "/" + list.Count;
                    });
                }
                SafeInvoke(() =>
                {
                    _busy = false;
                    btnScan.Enabled = true;
                    int online = _devices.Count(x => x.State == "已连接");
                    lblScanState.Text = "启动自动连接完成：" + list.Count + " 台（在线 " + online + "，失败 " + (list.Count - online) + "）";
                    RefreshHeaderStatus();
                    dgvDevices.Refresh();
                });
            });
        }

        private void BtnStatsSelected_Click(object sender, EventArgs e)
        {
            if (_busy) return;
            dgvDevices.EndEdit();
            var list = _devices.Where(d => d.Selected).ToList();
            if (list.Count == 0)
            {
                MessageBox.Show("请先勾选要统计的设备", "提示");
                return;
            }

            _busy = true;
            btnScan.Enabled = false;
            progressBar1.Maximum = list.Count;
            progressBar1.Value = 0;
            int done = 0;
            Task.Run(() =>
            {
                foreach (var dev in list)
                {
                    if (!RunStaBounded(20, () =>
                    {
                        ZkDevice zk = null;
                        try
                        {
                            zk = new ZkDevice();
                            if (!zk.Connect(dev.Ip, dev.Port, dev.CommPassword))
                            {
                                int code = zk.LastErrorCode;
                                string detail = BuildConnectFailure(dev, code);
                                SafeInvoke(() => { dev.LastError = detail; dev.State = ShortConnectFailure(detail, code); });
                                return 0;
                            }
                            var info = zk.ReadInfo();
                            string msg;
                            var stats = zk.GetStats(out msg);
                            SafeInvoke(() =>
                            {
                                dev.Serial = info.Serial;
                                dev.Model = info.ProductCode;
                                dev.Firmware = info.Firmware;
                                dev.UserCount = stats.Users;
                                dev.FingerCount = stats.Fingerprints;
                                dev.FaceCount = stats.Faces;
                                dev.AdminCount = stats.Admins;
                                dev.State = "已连接";
                            });
                            Logger.Info("统计 " + dev.Display + "：" + msg);
                        }
                        catch (Exception ex)
                        {
                            SafeInvoke(() => dev.State = "统计异常：" + ex.Message);
                        }
                        finally
                        {
                            if (zk != null) zk.Dispose();
                        }
                        return 0;
                    }))
                    {
                        SafeInvoke(() => { dev.State = "统计超时（20s）"; dev.LastError = "统计超时：20 秒内未完成，设备可能繁忙或网络不稳定。"; });
                    }
                    done++;
                    int d = done;
                    SafeInvoke(() =>
                    {
                        progressBar1.Value = Math.Min(d, progressBar1.Maximum);
                        lblScanState.Text = "统计 " + d + "/" + list.Count;
                    });
                }
                SafeInvoke(() =>
                {
                    _busy = false;
                    btnScan.Enabled = true;
                    lblScanState.Text = "统计完成：" + list.Count + " 台";
                    RefreshHeaderStatus();
                    dgvDevices.Refresh();
                });
            });
        }

        private void BtnPreviewClean_Click(object sender, EventArgs e)
        {
            if (_busy)
            {
                MessageBox.Show("当前正在执行设备任务：" + (lblScanState != null ? lblScanState.Text : "请稍候") + "\n\n请等任务完成后再预检。", "预检暂不可用");
                return;
            }
            var hasDb = !string.IsNullOrWhiteSpace(_settings.DbServer) && !string.IsNullOrWhiteSpace(_settings.DbName);
            if (!hasDb && (_staff == null || _staff.Count == 0))
            {
                MessageBox.Show("数据源未配置，且当前没有离职名单。请先到“数据源”页配置数据库或读取文件。", "提示");
                return;
            }
            var devices = _devices.Where(d => d.Enabled).ToList();
            if (devices.Count == 0)
            {
                MessageBox.Show("没有已启用的设备", "提示");
                return;
            }

            _busy = true;
            ShowHeaderStatus("预检中：自动读取数据源离职名单…");
            var items = new List<CleanPlanItem>();
            var settings = _settings;
            var currentStaff = _staff == null ? new List<Staff>() : new List<Staff>(_staff);
            Task.Run(() =>
            {
                string summary;
                var staff = currentStaff;
                var readError = "";
                if (hasDb)
                {
                    try
                    {
                        staff = StaffSource.FromSql(settings);
                        LocalStore.UpsertStaff(staff, "预检自动读取");
                        var loaded = staff;
                        SafeInvoke(() =>
                        {
                            _staff = loaded;
                            if (dgvStaff != null) { dgvStaff.DataSource = new BindingSource { DataSource = _staff }; dgvStaff.Refresh(); }
                            if (lblStaffCount != null)
                                lblStaffCount.Text = "名单人数：" + loaded.Count + " 人（离职 " + loaded.Count(x => string.Equals(x.State, "F", StringComparison.OrdinalIgnoreCase)) + " 人）";
                            if (lblDbState != null) { lblDbState.Text = "已读取 " + loaded.Count + " 人"; lblDbState.ForeColor = Color.ForestGreen; }
                        });
                    }
                    catch (Exception ex)
                    {
                        readError = ex.Message;
                        Logger.Warn("预检自动读取离职名单失败，改用当前名单：" + ex.Message);
                    }
                }
                if (staff.Count == 0)
                {
                    summary = "未能读取到离职名单" + (readError.Length > 0 ? "：" + readError : "。请先在数据源页读取。");
                }
                else
                {
                    try
                    {
                        summary = CleanupEngine.Preview(devices, staff, settings,
                            it => { lock (items) items.Add(it); },
                            line => Logger.Info("[预检] " + line));
                        if (readError.Length > 0) summary += "\n（数据源读取失败，已使用当前名单：" + readError + "）";
                    }
                    catch (Exception ex)
                    {
                        summary = "预检失败：" + ex.Message;
                    }
                }
                SafeInvoke(() =>
                {
                    _busy = false;
                    RefreshHeaderStatus();
                    using (var f = new ScanPreviewForm(items, summary))
                    {
                        if (f.ShowDialog(this) == DialogResult.OK)
                        {
                            ShowPendingRows(f.ConfirmedItems);
                        }
                    }
                    dgvDevices.Refresh();
                });
            });
        }

        private void RunDeviceOp(Device dev)
        {
            ConnectDeviceSingle(dev);
        }

        /// <summary>把设备全部人员指纹模板下载到本地 SQLite，供上传到其他设备使用。</summary>
        private void BackupFingerprints(Device dev)
        {
            if (_busy) { MessageBox.Show("当前正在执行设备任务，请稍候。", "提示"); return; }
            _busy = true;
            ShowHeaderStatus("正在下载 " + dev.Display + " 的指纹…");
            Task.Run(() =>
            {
                string msg = "";
                int saved = 0;
                try
                {
                    var list = ZkDevice.RunSta(() =>
                    {
                        ZkDevice zk = null;
                        try
                        {
                            zk = new ZkDevice();
                            if (!zk.Connect(dev.Ip, dev.Port, dev.CommPassword))
                                throw new Exception("连接失败，错误码=" + zk.LastErrorCode);
                            var fps = zk.ReadAllFingerprints(line => Logger.Info("[指纹备份] " + dev.Display + " " + line), out msg);
                            foreach (var f in fps)
                            {
                                f.DeviceKey = dev.Key;
                                f.DeviceName = dev.Name;
                                f.Ip = dev.Ip;
                            }
                            return fps;
                        }
                        finally { if (zk != null) zk.Dispose(); }
                    });
                    saved = LocalStore.SaveFingerprints(list);
                    Logger.Info("指纹备份完成：" + dev.Display + " " + msg + "，写入本地 " + saved + " 枚");
                }
                catch (Exception ex)
                {
                    msg = ex.Message;
                    Logger.Warn("指纹备份失败：" + dev.Display + " " + ex.Message);
                }
                SafeInvoke(() =>
                {
                    _busy = false;
                    RefreshHeaderStatus();
                    MessageBox.Show("设备：" + dev.Display + "\n" + (saved > 0 ? "已保存 " + saved + " 枚指纹到本地库。" : "没有保存到指纹。") +
                        (string.IsNullOrEmpty(msg) ? "" : "\n" + msg), "指纹备份");
                });
            });
        }

        /// <summary>把设备全部人员档案（工号/姓名/密码/权限/启用）下载到本地 SQLite，按设备整批替换。</summary>
        private void DownloadDevicePeople(Device dev)
        {
            if (_busy) { MessageBox.Show("当前正在执行设备任务，请稍候。", "提示"); return; }
            _busy = true;
            ShowHeaderStatus("正在下载 " + dev.Display + " 的人员…");
            Task.Run(() =>
            {
                int total = 0;
                int saved = -1;
                string error = "";
                try
                {
                    var users = ZkDevice.RunSta(() =>
                    {
                        ZkDevice zk = null;
                        try
                        {
                            zk = new ZkDevice();
                            if (!zk.Connect(dev.Ip, dev.Port, dev.CommPassword))
                                throw new Exception("连接失败，错误码=" + zk.LastErrorCode);
                            return zk.ListUsers();
                        }
                        finally { if (zk != null) zk.Dispose(); }
                    });
                    total = users == null ? 0 : users.Count;
                    if (total > 0) saved = LocalStore.ReplaceDevicePeople(dev, users);
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    Logger.Warn("下载人员失败：" + dev.Display + " " + ex.Message);
                }
                SafeInvoke(() =>
                {
                    _busy = false;
                    if (total > 0) dev.UserCount = total;
                    dgvDevices.Refresh();
                    RefreshHeaderStatus();
                    RefreshLocalDbCard();
                    if (error.Length > 0)
                    {
                        MaintLog(dev.Ip + " 下载人员失败：" + error);
                        MessageBox.Show("下载 " + dev.Display + " 人员失败：\n" + error, "下载人员",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    if (total == 0)
                    {
                        MaintLog(dev.Ip + " 未读取到人员，本地缓存未改动");
                        MessageBox.Show("设备：" + dev.Display + "\n未读取到人员（可能设备为空或读取失败）。\n为避免误清空，本地缓存未改动。",
                            "下载人员", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    MaintLog(dev.Ip + " 下载人员 " + saved + " 人，已保存到本地库");
                    Logger.Info("下载人员完成：" + dev.Display + " 读取 " + total + " 人，写入本地 " + saved + " 人");
                    var r = MessageBox.Show("设备：" + dev.Display + "\n已下载并保存 " + saved + " 人的档案到本地库（工号、姓名、卡号、密码、权限、启用）。\n" +
                        "密码已加密保存，列表不显示明文。\n\n现在打开本地人员库查看？", "下载人员",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                    if (r == DialogResult.Yes) OpenLocalPeople(dev.Key);
                });
            });
        }

        private void OpenLocalPeople(string deviceKey)
        {
            using (var f = new DevicePeopleForm(deviceKey)) f.ShowDialog(this);
        }

        private static string PingText(Device dev, int timeoutMs)
        {
            try
            {
                using (var ping = new System.Net.NetworkInformation.Ping())
                {
                    var reply = ping.Send(dev.Ip, timeoutMs);
                    if (reply.Status == System.Net.NetworkInformation.IPStatus.Success)
                        return "Ping 正常（" + reply.RoundtripTime + " ms）";
                    return "Ping 不通（" + reply.Status + "）";
                }
            }
            catch (Exception ex)
            {
                return "Ping 异常（" + ex.Message + "）";
            }
        }

        private static bool PortOpen(Device dev, int timeoutMs)
        {
            var client = new System.Net.Sockets.TcpClient();
            try
            {
                var ar = client.BeginConnect(dev.Ip, dev.Port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) return false;
                client.EndConnect(ar);
                return true;
            }
            catch { return false; }
            finally { try { client.Close(); } catch { } }
        }

        /// <summary>连接失败时给出可排查的原因：SDK 错误码 + Ping + 端口连通性。</summary>
        private static string BuildConnectFailure(Device dev, int code)
        {
            string ping = PingText(dev, 1500);
            bool port = PortOpen(dev, 1500);
            string detail = string.Format("连接失败：设备返回错误码 {0}；{1}；端口 {2} {3}。排查建议：先确认设备通电和 IP 未变，再检查交换机/防火墙是否放行 {2}，最后核对通讯密码。",
                code, ping, dev.Port, port ? "可连通" : "不可达（4370 未开放或被拦截）");
            try { Logger.Info(dev.Display + " " + detail); } catch { }
            return detail;
        }

        private static string ShortConnectFailure(string detail, int code)
        {
            if (detail.Contains("Ping 不通")) return "连接失败：IP/网线不通";
            if (detail.Contains("不可达")) return "连接失败：端口不通";
            return "连接失败：设备拒绝（码 " + code + "）";
        }

        private void ConnectDeviceSingle(Device dev)
        {
            if (dev == null) return;
            if (_busy)
            {
                MessageBox.Show("当前正在执行其他设备任务，请稍后再试。", "提示");
                return;
            }
            _busy = true;
            dev.State = "连接中…";
            dev.LastError = "";
            RefreshHeaderStatus();
            dgvDevices.Refresh();
            Task.Run(() =>
            {
                string failure = null;
                bool completed = RunStaBounded(12, () =>
                {
                    ZkDevice zk = null;
                    try
                    {
                        zk = new ZkDevice();
                        if (!zk.Connect(dev.Ip, dev.Port, dev.CommPassword))
                        {
                            int code = zk.LastErrorCode;
                            string detail = BuildConnectFailure(dev, code);
                            failure = detail;
                            SafeInvoke(() =>
                            {
                                dev.LastError = detail;
                                dev.State = ShortConnectFailure(detail, code);
                            });
                            return 0;
                        }
                        var info = zk.ReadInfo();
                        SafeInvoke(() =>
                        {
                            dev.Serial = info.Serial;
                            dev.Model = info.ProductCode;
                            dev.Firmware = info.Firmware;
                            dev.State = "已连接";
                            dev.LastError = "";
                        });
                    }
                    catch (Exception ex)
                    {
                        failure = "连接异常：" + ex.Message;
                        SafeInvoke(() => { dev.State = "异常"; dev.LastError = "连接异常：" + ex.Message; });
                        Logger.Error(dev.Display + " 连接异常：" + ex);
                    }
                    finally
                    {
                        if (zk != null) zk.Dispose();
                    }
                    return 0;
                });
                SafeInvoke(() =>
                {
                    if (!completed) { dev.State = "连接超时（12s）"; dev.LastError = "连接超时：12 秒内未返回，请检查 IP/端口/网络。"; }
                    _busy = false;
                    RefreshHeaderStatus();
                    dgvDevices.Refresh();
                    if (!completed) MessageBox.Show(dev.LastError, "连接失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    else if (!string.IsNullOrEmpty(failure)) MessageBox.Show(failure, "连接失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                });
            });
        }

        private void ReadStatsSingle(Device dev)
        {
            if (dev == null) return;
            if (_busy)
            {
                MessageBox.Show("当前正在执行其他设备任务，请稍后再试。", "提示");
                return;
            }
            _busy = true;
            dev.State = "统计中…";
            RefreshHeaderStatus();
            dgvDevices.Refresh();
            Task.Run(() =>
            {
                string failure = null;
                bool completed = RunStaBounded(120, () =>
                {
                    ZkDevice zk = null;
                    try
                    {
                        zk = new ZkDevice();
                        if (!zk.Connect(dev.Ip, dev.Port, dev.CommPassword))
                        {
                            int code = zk.LastErrorCode;
                            string detail = BuildConnectFailure(dev, code);
                            failure = detail;
                            SafeInvoke(() => { dev.LastError = detail; dev.State = ShortConnectFailure(detail, code); });
                            return 0;
                        }
                        var info = zk.ReadInfo();
                        string msg;
                        var stats = zk.GetStats(out msg);
                        SafeInvoke(() =>
                        {
                            dev.Serial = info.Serial;
                            dev.Model = info.ProductCode;
                            dev.Firmware = info.Firmware;
                            dev.UserCount = stats.Users;
                            dev.FingerCount = stats.Fingerprints;
                            dev.FaceCount = stats.Faces;
                            dev.AdminCount = stats.Admins;
                            dev.State = "已连接";
                            dev.LastError = "";
                        });
                        Logger.Info("读取统计 " + dev.Display + "：" + msg);
                    }
                    catch (Exception ex)
                    {
                        SafeInvoke(() => { dev.State = "统计异常"; dev.LastError = "读取统计异常：" + ex.Message; });
                        Logger.Error(dev.Display + " 读取统计异常：" + ex);
                    }
                    finally
                    {
                        if (zk != null) zk.Dispose();
                    }
                    return 0;
                });
                SafeInvoke(() =>
                {
                    if (!completed) { dev.State = "统计超时（20s）"; dev.LastError = "读取统计超时：20 秒内未完成，设备可能繁忙或网络不稳定。"; }
                    _busy = false;
                    RefreshHeaderStatus();
                    dgvDevices.Refresh();
                    if (!completed) MessageBox.Show(dev.LastError, "读取统计失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    else if (!string.IsNullOrEmpty(failure)) MessageBox.Show(failure, "读取统计失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                });
            });
        }

        private void PingDevice(Device dev)
        {
            if (dev == null) return;
            Task.Run(() =>
            {
                string ping = PingText(dev, 3000);
                bool port = PortOpen(dev, 3000);
                string text = string.Format("设备：{0}\nIP：{1}\n端口：{2}\n\n{3}\n端口 {2}：{4}",
                    dev.Display, dev.Ip, dev.Port, ping, port ? "可连通" : "不可达（未开放或被拦截）");
                SafeInvoke(() => MessageBox.Show(text, "Ping 测试", MessageBoxButtons.OK, port ? MessageBoxIcon.Information : MessageBoxIcon.Warning));
            });
        }

        private Device GetSelectedDevice()
        {
            if (dgvDevices.CurrentRow == null) return null;
            return dgvDevices.CurrentRow.DataBoundItem as Device;
        }

        // ================= 数据源页事件 =================

        private void BtnBrowseExcel_Click(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog
            {
                Filter = "名单文件|*.xlsx;*.csv;*.txt|所有文件|*.*"
            })
            {
                if (dlg.ShowDialog() == DialogResult.OK) txtExcelPath.Text = dlg.FileName;
            }
        }

        private void BtnSaveSource_Click(object sender, EventArgs e)
        {
            SaveSettingsFromUi();
            SetDbStatus("配置已保存，待重新检测", Color.ForestGreen);
            Logger.Info("数据源配置已保存");
        }

        private void BtnTestDb_Click(object sender, EventArgs e)
        {
            TestDatabaseConnection(false);
        }

        /// <summary>测试 SQL Server 连接；启动时自动调用一次，结果显示在“连接成功/失败”。</summary>
        private void TestDatabaseConnection(bool fromAuto)
        {
            if (!fromAuto) SaveSettingsFromUi();
            if (string.IsNullOrWhiteSpace(_settings.DbServer) || string.IsNullOrWhiteSpace(_settings.DbName))
            {
                if (fromAuto) SetDbStatus("未配置数据库", Skin.Muted);
                else MessageBox.Show("请先填写服务器和数据库名");
                return;
            }
            btnTestDb.Enabled = false;
            SetDbStatus(fromAuto ? "自动连接中…" : "连接中…", Skin.Muted);
            Task.Run(() =>
            {
                try
                {
                    using (var conn = new System.Data.SqlClient.SqlConnection(StaffSource.BuildConnectionString(_settings)))
                    {
                        conn.Open();
                        SafeInvoke(() => SetDbStatus(fromAuto ? "自动连接成功" : "连接成功", Color.ForestGreen));
                    }
                }
                catch (Exception ex)
                {
                    SafeInvoke(() => SetDbStatus((fromAuto ? "自动连接失败：" : "失败：") + ex.Message, Color.Firebrick));
                }
                finally
                {
                    SafeInvoke(() => btnTestDb.Enabled = true);
                }
            });
        }

        private void BtnLoadDb_Click(object sender, EventArgs e)
        {
            SaveSettingsFromUi();
            if (string.IsNullOrWhiteSpace(_settings.DbServer)) { MessageBox.Show("请先填写数据库连接信息"); return; }
            LoadStaff(() => StaffSource.FromSql(_settings));
        }

        private void BtnLoadExcel_Click(object sender, EventArgs e)
        {
            SaveSettingsFromUi();
            if (!File.Exists(txtExcelPath.Text)) { MessageBox.Show("名单文件不存在"); return; }
            var path = txtExcelPath.Text;
            LoadStaff(() => StaffSource.FromFile(path));
        }

        private void BtnActiveRefresh_Click(object sender, EventArgs e)
        {
            LoadActiveStaff();
        }

        private void LoadActiveStaff()
        {
            if (_loadingActive) return;
            _loadingActive = true;
            if (lblActiveCount != null)
            {
                lblActiveCount.Text = "正在读取在职人员…";
                lblActiveCount.ForeColor = Skin.Muted;
            }
            Task.Run(() =>
            {
                List<Staff> list = null;
                string source = "";
                Exception error = null;
                try
                {
                    if (!string.IsNullOrWhiteSpace(_settings.DbServer) && !string.IsNullOrWhiteSpace(_settings.DbName))
                    {
                        list = StaffSource.FromSqlActive(_settings);
                        source = "数据源";
                    }
                }
                catch (Exception ex)
                {
                    error = ex;
                    Logger.Warn("读取在职人员失败，改用本地库：" + ex.Message);
                }
                if (list == null || list.Count == 0)
                {
                    list = LocalStore.GetStaff().Where(x => !string.Equals(x.State, "F", StringComparison.OrdinalIgnoreCase)).ToList();
                    if (source.Length == 0) source = "本地库";
                }
                if (list.Count > 0) LocalStore.UpsertStaff(list, source);
                var finalList = list;
                var finalSource = source;
                var finalError = error;
                SafeInvoke(() =>
                {
                    _activeStaff = finalList;
                    foreach (var s in _activeStaff) s.LocalFingerprintCount = LocalStore.CountFingerprintsForEnroll(s.EmpId);
                    FillActiveStates();
                    ApplyActiveFilter();
                    if (lblActiveCount != null)
                    {
                        lblActiveCount.ForeColor = finalError == null ? Skin.Accent : Skin.Warn;
                        lblActiveCount.Text = "显示 " + _activeView.Count + " / 共 " + _activeStaff.Count + " 人" +
                            (finalError == null ? "" : "（数据源失败，显示本地库）");
                    }
                    ShowHeaderStatus("在职人员清单：" + finalSource + " " + finalList.Count + " 人");
                    _loadingActive = false;
                });
            });
        }

        private void FillActiveStates()
        {
            if (cmbActiveState == null) return;
            var current = cmbActiveState.SelectedItem == null ? "全部状态" : cmbActiveState.SelectedItem.ToString();
            var states = _activeStaff.Select(x => string.IsNullOrWhiteSpace(x.State) ? "空" : x.State)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();
            cmbActiveState.Items.Clear();
            cmbActiveState.Items.Add("全部状态");
            foreach (var st in states) cmbActiveState.Items.Add(st);
            var idx = cmbActiveState.Items.IndexOf(current);
            cmbActiveState.SelectedIndex = idx >= 0 ? idx : 0;
        }

        private void ApplyActiveFilter()
        {
            if (_activeStaff == null) _activeStaff = new List<Staff>();
            var q = txtActiveSearch == null ? "" : txtActiveSearch.Text.Trim();
            var state = cmbActiveState == null || cmbActiveState.SelectedIndex <= 0
                ? "" : cmbActiveState.SelectedItem.ToString();
            IEnumerable<Staff> query = _activeStaff;
            if (!string.IsNullOrEmpty(state))
            {
                query = state == "空"
                    ? query.Where(x => string.IsNullOrWhiteSpace(x.State))
                    : query.Where(x => string.Equals(x.State, state, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrEmpty(q))
            {
                query = query.Where(x =>
                    (x.EmpId ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (x.Name ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (x.CardNo ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (x.Department ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
            }
            _activeView = query.ToList();
            if (_activeSource != null) _activeSource.DataSource = _activeView;
            if (dgvActiveStaff != null) dgvActiveStaff.Refresh();
            UpdateActiveCount();
        }

        private void UpdateActiveCount()
        {
            if (lblActiveCount == null) return;
            var selected = _activeView == null ? 0 : _activeView.Count(x => x.Selected);
            lblActiveCount.Text = "显示 " + (_activeView == null ? 0 : _activeView.Count) +
                " / 共 " + (_activeStaff == null ? 0 : _activeStaff.Count) + " 人 · 已勾选 " + selected + " 人";
        }

        private void SelectActive(bool selected)
        {
            if (_activeView == null) return;
            foreach (var s in _activeView) s.Selected = selected;
            if (dgvActiveStaff != null) dgvActiveStaff.Refresh();
            UpdateActiveCount();
        }

        private void BtnActiveToUpload_Click(object sender, EventArgs e)
        {
            var selected = _activeStaff == null ? new List<Staff>() : _activeStaff.Where(x => x.Selected).ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("请先在在职人员清单勾选要上传的人员。", "提示");
                return;
            }
            OpenUploadDialog(null, selected);
        }

        private void LoadStaff(Func<List<Staff>> loader)
        {
            if (_loadingStaff) return;
            _loadingStaff = true;
            lblDbState.Text = "正在读取…";
            lblDbState.ForeColor = Skin.Muted;
            if (btnLoadDb != null) btnLoadDb.Enabled = false;
            if (btnLoadExcel != null) btnLoadExcel.Enabled = false;
            Task.Run(() =>
            {
                try
                {
                    var list = loader();
                    try { LocalStore.UpsertStaff(list, "数据源离职名单"); }
                    catch (Exception ex) { Logger.Warn("缓存离职名单失败：" + ex.Message); }
                    SafeInvoke(() =>
                    {
                        _staff = list;
                        dgvStaff.DataSource = new BindingSource { DataSource = _staff };
                        dgvStaff.Refresh();
                        if (lblStaffCount != null)
                            lblStaffCount.Text = "名单人数：" + list.Count + " 人（离职 " +
                                list.Count(x => string.Equals(x.State, "F", StringComparison.OrdinalIgnoreCase)) + " 人）";
                        lblDbState.Text = "已载入 " + list.Count + " 人";
                        lblDbState.ForeColor = Color.ForestGreen;
                    });
                }
                catch (Exception ex)
                {
                    SafeInvoke(() => { lblDbState.Text = "读取失败：" + ex.Message; lblDbState.ForeColor = Color.Firebrick; });
                }
                finally
                {
                    SafeInvoke(() =>
                    {
                        _loadingStaff = false;
                        if (btnLoadDb != null) btnLoadDb.Enabled = true;
                        if (btnLoadExcel != null) btnLoadExcel.Enabled = true;
                    });
                }
            });
        }

        // ================= 执行页事件 =================

        private void BtnRunNow_Click(object sender, EventArgs e)
        {
            if (_pendingPlan != null && _pendingPlan.Count > 0)
            {
                if (!_pendingPlan.Any(p => p.Selected && p.WillDelete && !string.IsNullOrEmpty(p.Enroll)))
                {
                    MessageBox.Show("待删除清单里还没有勾选人员，请先在执行结果表勾选要删除的人。", "提示");
                    return;
                }
                ExecuteConfirmedPlan();
            }
            else
                ExecuteCleanup(false);
        }

        /// <summary>执行结果表里勾选的待删行：先备份设备数据，再按登记号逐条删除，不重新检查人员。</summary>
        private void ExecuteConfirmedPlan()
        {
            if (_busy) return;
            var plan = _pendingPlan == null
                ? new List<CleanPlanItem>()
                : _pendingPlan.Where(p => p.Selected && p.WillDelete && !string.IsNullOrEmpty(p.Enroll)).ToList();
            if (plan.Count == 0)
            {
                MessageBox.Show("待删除清单里还没有勾选人员，请先在执行结果表勾选要删除的人。", "提示");
                return;
            }

            var devices = CleanupEngine.EnabledDevices(_devices);
            if (devices.Count == 0) { MessageBox.Show("没有启用的设备，请先在设备页添加/勾选"); return; }

            _busy = true;
            SetRunButtons(false);
            int total = plan.Count;
            int done = 0;
            int deleted = 0;
            if (progressRun != null)
            {
                progressRun.Maximum = total;
                progressRun.Value = 0;
                lblRunProgress.Text = "0 / " + total + "，正在备份…";
            }
            if (lblRunHint != null) lblRunHint.Text = "正在备份 " + total + " 条待删人员的设备数据，备份完成后逐条删除…";

            Task.Run(() =>
            {
                string summary = null;
                string backupPath = null;

                // 先把清单涉及的设备人员数据完整备份，备份失败不执行删除。
                try
                {
                    var involved = new List<Device>();
                    foreach (var p in plan)
                    {
                        var key = string.IsNullOrEmpty(p.DeviceKey) ? p.Ip : p.DeviceKey;
                        if (involved.Any(d => d.Key == key || d.Ip == key)) continue;
                        var dev = devices.FirstOrDefault(d => d.Key == key || d.Ip == key);
                        if (dev != null) involved.Add(dev);
                    }
                    if (involved.Count == 0) throw new Exception("找不到待删人员对应的设备");
                    backupPath = BackupService.Backup(involved, false, line =>
                    {
                        Logger.Info("[删除前备份] " + line);
                        SafeInvoke(() =>
                        {
                            if (lblRunProgress != null) lblRunProgress.Text = "备份中：" + line;
                            if (lblRunHint != null) lblRunHint.Text = "正在备份：" + line;
                        });
                    });
                }
                catch (Exception ex)
                {
                    Logger.Error("删除前备份失败，已取消删除：" + ex.Message);
                    SafeInvoke(() =>
                    {
                        MessageBox.Show("删除前备份失败，已取消删除，未改动设备数据。\n\n原因：" + ex.Message, "已取消删除");
                        if (lblRunHint != null) lblRunHint.Text = "备份失败，待删除清单仍保留，可重新执行。";
                        UpdatePendingUi();
                        SetRunButtons(true);
                        _busy = false;
                    });
                    return;
                }

                SafeInvoke(() =>
                {
                    if (progressRun != null)
                    {
                        progressRun.Maximum = total;
                        progressRun.Value = 0;
                        lblRunProgress.Text = "0 / " + total + "，备份完成，开始逐条删除";
                    }
                    if (lblRunHint != null) lblRunHint.Text = "备份完成：" + System.IO.Path.GetFileName(backupPath) + "，开始逐条删除…";
                });

                try
                {
                    var batchId = DateTime.Now.ToString("yyyyMMddHHmmss");
                    summary = CleanupEngine.DeletePlanned(devices, plan, item =>
                        SafeInvoke(() =>
                        {
                            var row = _results.FirstOrDefault(x => x.Plan == item.Plan);
                            if (row != null)
                            {
                                row.Time = item.Time;
                                row.Result = item.Result;
                                row.Message = item.Message;
                                row.IsPending = false;
                                row.Selected = false;
                            }
                            else
                            {
                                _results.Add(item);
                            }
                            done++;
                            if (item.Result == CleanResult.Deleted) deleted++;
                            var p = item.Plan;
                            LocalStore.LogDelete(batchId,
                                p == null ? item.Device : p.Device,
                                p == null ? "" : p.Ip,
                                p == null ? item.EmpId : p.Enroll,
                                p == null ? item.Name : p.StaffName,
                                item.ResultType, item.Message);
                            RefreshResultView();
                            if (progressRun != null)
                            {
                                progressRun.Value = Math.Min(done, progressRun.Maximum);
                                lblRunProgress.Text = Math.Min(done, total) + " / " + total + "，已删除 " + deleted;
                            }
                        }), null);
                }
                catch (Exception ex)
                {
                    summary = "按清单删除异常：" + ex.Message;
                    Logger.Error(summary);
                }

                SafeInvoke(() =>
                {
                    // 正常完成时清单已无待删行；异常中断时保留剩余行，便于再次执行。
                    var remain = _results.Where(x => x.IsPending && x.Plan != null).Select(x => x.Plan).ToList();
                    _pendingPlan = remain.Count > 0 ? remain : null;
                    UpdatePendingUi();
                    if (lblRunHint != null)
                        lblRunHint.Text = "执行完成。备份：" + backupPath;
                    var csv = _results.Count > 0 ? CleanupEngine.ExportCsv(_results) : "";
                    MessageBox.Show(summary + "\n\n删除前备份：" + backupPath + (csv.Length > 0 ? "\n结果明细：" + csv : ""), "执行完成");
                    SetRunButtons(true);
                    _busy = false;
                    dgvDevices.Refresh();
                });
            });
        }

        private void ExecuteCleanup(bool automatic)
        {
            if (_busy) return;
            SaveSettingsFromUi();
            dgvDevices.EndEdit();

            var devices = CleanupEngine.EnabledDevices(_devices);
            if (devices.Count == 0) { MessageBox.Show("没有启用的设备，请先在设备页添加/勾选"); return; }

            if (_staff == null || _staff.Count == 0)
            {
                if (!automatic)
                {
                    MessageBox.Show("还没有载入离职名单，请先到“数据源”页读取");
                    return;
                }
                try
                {
                    _staff = string.IsNullOrWhiteSpace(_settings.DbServer)
                        ? StaffSource.FromFile(_settings.ExcelPath)
                        : StaffSource.FromSql(_settings);
                }
                catch (Exception ex)
                {
                    Logger.Error("自动执行读取名单失败：" + ex.Message);
                    return;
                }
            }

            if (!automatic)
            {
                var msg = string.Format("即将在 {0} 台设备上删除 {1} 名离职人员的登记数据。\n\n此操作会直接修改考勤机，删除后不可恢复，是否继续？",
                    devices.Count, _staff.Count);
                if (MessageBox.Show(msg, "二次确认", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK)
                    return;
            }

            _busy = true;
            _settings.LastAutoRunDate = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            _settings.Save();
            _results.Clear();
            _viewResults.Clear();
            var staff = _staff.ToList();
            int totalSteps = Math.Max(1, devices.Count * staff.Count);
            int doneSteps = 0;
            int deletedCount = 0;
            if (progressRun != null)
            {
                progressRun.Maximum = totalSteps;
                progressRun.Value = 0;
                lblRunProgress.Text = "0 / " + totalSteps + "，已删除 0";
            }
            SetRunButtons(false);

            Task.Run(() =>
            {
                try
                {
                    string syncSummary = null;
                    if (automatic && _settings.AutoSyncDeviceTime)
                        syncSummary = CleanupEngine.SyncAllDeviceTime(devices, line => Logger.Info(line));

                    var summary = CleanupEngine.Run(devices, staff, _settings, item =>
                        SafeInvoke(() =>
                        {
                            _results.Add(item);
                            if (PassesResultFilter(item)) _viewResults.Add(item);
                            doneSteps++;
                            if (item.Result == CleanResult.Deleted) deletedCount++;
                            if (progressRun != null)
                            {
                                progressRun.Value = Math.Min(doneSteps, progressRun.Maximum);
                                lblRunProgress.Text = Math.Min(doneSteps, totalSteps) + " / " + totalSteps + "，已删除 " + deletedCount;
                            }
                        }));
                    SafeInvoke(() =>
                    {
                        var csv = _results.Count > 0 ? CleanupEngine.ExportCsv(_results) : "";
                        var text = (syncSummary != null ? syncSummary + "\n\n" : "") + summary.Describe() +
                                   (csv.Length > 0 ? "\n\n明细已导出：\n" + csv : "");
                        if (automatic) Logger.Info("自动任务完成：" + text.Replace("\n", " "));
                        else MessageBox.Show(text, "执行完成");
                    });
                }
                catch (Exception ex)
                {
                    Logger.Error("执行异常：" + ex);
                    SafeInvoke(() => MessageBox.Show("执行异常：" + ex.Message));
                }
                finally
                {
                    _busy = false;
                    SafeInvoke(() =>
                    {
                        SetRunButtons(true);
                        dgvDevices.Refresh();
                    });
                }
            });
        }

        private void BtnSyncAllTime_Click(object sender, EventArgs e)
        {
            SaveSettingsFromUi();
            dgvDevices.EndEdit();
            var devices = CleanupEngine.EnabledDevices(_devices);
            if (devices.Count == 0) { MessageBox.Show("没有启用的设备"); return; }
            if (MessageBox.Show("将把本机当前时间（" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "）写入 " + devices.Count + " 台设备，是否继续？",
                "同步设备时间", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;

            if (_busy) return;
            _busy = true;
            SetRunButtons(false);
            Task.Run(() =>
            {
                try
                {
                    var text = CleanupEngine.SyncAllDeviceTime(devices, line => Logger.Info(line));
                    SafeInvoke(() =>
                    {
                        MessageBox.Show(text, "同步设备时间");
                        dgvDevices.Refresh();
                    });
                }
                finally
                {
                    _busy = false;
                    SafeInvoke(() => SetRunButtons(true));
                }
            });
        }

        private void SetRunButtons(bool enabled)
        {
            btnRunNow.Enabled = enabled;
            btnScan.Enabled = enabled;
            btnLoadDb.Enabled = enabled;
            btnLoadExcel.Enabled = enabled;
        }

        private void BtnExportCsv_Click(object sender, EventArgs e)
        {
            if (_results.Count == 0) { MessageBox.Show("暂无可导出的结果"); return; }
            var file = CleanupEngine.ExportCsv(_results);
            MessageBox.Show("已导出：" + file);
        }

        private void BtnRegisterTask_Click(object sender, EventArgs e)
        {
            // 已弃用：按要求不再使用 Windows 计划任务，改由程序内每日定时执行
            BtnSyncAllTime_Click(sender, e);
        }

        private void TimerAuto_Tick(object sender, EventArgs e)
        {
            if (!chkAuto.Checked || _busy) return;
            var now = DateTime.Now;
            var target = dtpAutoTime.Value;

            if (string.Equals(_settings.AutoDeleteMode, "Once", StringComparison.OrdinalIgnoreCase))
            {
                DateTime day;
                if (!DateTime.TryParse(_settings.AutoDeleteDate, out day)) return;
                var onceAt = day.Date.AddHours(target.Hour).AddMinutes(target.Minute);
                if (now < onceAt) return;
                if (_settings.LastAutoRunDate == onceAt.ToString("yyyy-MM-dd HH:mm")) return;
                Logger.Info("触发一次性定时任务：" + onceAt.ToString("yyyy-MM-dd HH:mm"));
                ExecuteCleanup(true);
                return;
            }

            // 每天：到点执行；若到点时程序没开（例如 19:00 电脑关机），当天稍后启动也会补跑一次
            var todayAt = now.Date.AddHours(target.Hour).AddMinutes(target.Minute);
            if (now < todayAt) return;
            if (_settings.LastAutoRunDate.StartsWith(now.ToString("yyyy-MM-dd"))) return;
            Logger.Info("触发每日定时任务：" + target.ToString("HH:mm") + "（校时 + 删除离职人员）");
            UpdateAutoStateLabel();
            ExecuteCleanup(true);
        }

        private void SchedulerModeChanged(object sender, EventArgs e)
        {
            if (dtpAutoDate != null) dtpAutoDate.Enabled = rbModeOnce != null && rbModeOnce.Checked;
        }

        private void SafeInvoke(Action action)
        {
            UiThread.Post(this, action);
        }

        /// <summary>在 STA 线程执行设备操作，超过时限直接放弃等待（防止死 IP 卡住批量任务）。</summary>
        private static bool RunStaBounded(int seconds, Func<int> work)
        {
            var task = Task.Run(() => ZkDevice.RunSta(work));
            return task.Wait(TimeSpan.FromSeconds(seconds));
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveSettingsFromUi();
            SaveDevicesSilent();
            base.OnFormClosing(e);
        }
    }
}





















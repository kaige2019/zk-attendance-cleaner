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

namespace ZKAttendanceCleaner
{
    public class MainForm : Form
    {
        private readonly AppSettings _settings;
        private BindingList<Device> _devices;
        private readonly BindingList<CleanLogItem> _results = new BindingList<CleanLogItem>();
        private List<Staff> _staff = new List<Staff>();
        private CancellationTokenSource _scanCts;
        private int _scanTotal;
        private bool _busy;

        // 设备页
        private DataGridView dgvDevices;
        private TextBox txtScanPrefix, txtScanTimeout, txtScanThreads;
        private ProgressBar progressBar1;
        private Label lblScanState;
        private Button btnScan, btnStopScan, btnAddDevice, btnRemoveDevice, btnTestConn, btnReadInfo, btnSaveDevices;

        // 数据源页
        private TextBox txtDbServer, txtDbName, txtDbUser, txtDbPwd, txtExcelPath;
        private Label lblDbState;
        private DataGridView dgvStaff;
        private Button btnTestDb, btnLoadDb, btnBrowseExcel, btnLoadExcel;

        // 执行页
        private CheckBox chkAuto, chkByEnroll, chkAllDevices;
        private DateTimePicker dtpAutoTime;
        private Button btnRunNow, btnExportCsv, btnRegisterTask, btnRemoveTask;
        private Label lblTaskState;
        private DataGridView dgvResult;

        // 日志页
        private RichTextBox rtbLog;
        private System.Windows.Forms.Timer timerAuto;

        // 升级页
        private Label lblUpdateVersion, lblUpdateState;
        private TextBox txtUpdateSource, txtUpdateToken;
        private Button btnCheckUpdate, btnDoUpdate;
        private RichTextBox rtbUpdateNotes;
        private ReleaseInfo _latest;
        private bool _checkingUpdate;

        public MainForm()
        {
            _settings = AppSettings.Load();
            _devices = new BindingList<Device>(DeviceStore.Load());
            Text = "中控考勤门禁批量管理工具 v2.2.1";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1120, 740);
            MinimumSize = new Size(900, 600);
            Font = new Font("微软雅黑", 9f);

            BuildUi();
            LoadSettingsToUi();
            BindLog();
            RefreshDeviceGrid();
        }

        // ================= UI 构建 =================

        private void BuildUi()
        {
            var tabs = new TabControl { Dock = DockStyle.Fill };
            tabs.TabPages.Add(BuildDevicePage());
            tabs.TabPages.Add(BuildSourcePage());
            tabs.TabPages.Add(BuildRunPage());
            tabs.TabPages.Add(BuildLogPage());
            tabs.TabPages.Add(BuildUpdatePage());
            Controls.Add(tabs);

            timerAuto = new System.Windows.Forms.Timer { Interval = 30000 };
            timerAuto.Tick += TimerAuto_Tick;
            timerAuto.Start();
        }

        private TabPage BuildDevicePage()
        {
            var page = new TabPage("设备管理");

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(6) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // 扫描条
            var scanPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(2, 6, 2, 2) };
            scanPanel.Controls.Add(new Label { Text = "扫描网段", AutoSize = true, Margin = new Padding(3, 6, 3, 3) });
            txtScanPrefix = new TextBox { Width = 330, Text = "192.168.1.0,192.168.50.0,192.168.60.0,172.30.0.0,172.40.0.0" };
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
            progressBar1 = new ProgressBar { Width = 130, Height = 20, Margin = new Padding(9, 5, 3, 3) };
            scanPanel.Controls.Add(progressBar1);
            lblScanState = new Label { Text = "就绪", AutoSize = true, Margin = new Padding(9, 6, 3, 3) };
            scanPanel.Controls.Add(lblScanState);

            // 按钮条
            var btnPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(2, 4, 2, 2) };
            btnAddDevice = MakeButton("新增设备", 90, BtnAddDevice_Click);
            btnRemoveDevice = MakeButton("删除设备", 90, BtnRemoveDevice_Click);
            btnSaveDevices = MakeButton("保存设备列表", 110, BtnSaveDevices_Click);
            btnTestConn = MakeButton("连接测试", 90, BtnTestConn_Click);
            btnReadInfo = MakeButton("读取设备信息", 110, BtnReadInfo_Click);
            MakeButton("打开日志目录", 110, (s, e) => System.Diagnostics.Process.Start(Logger.LogDirectory));
            btnPanel.Controls.AddRange(new Control[] { btnAddDevice, btnRemoveDevice, btnSaveDevices, btnTestConn, btnReadInfo });
            btnPanel.Controls.Add(MakeButton("打开日志目录", 110, (s, e) => System.Diagnostics.Process.Start(Logger.LogDirectory)));
            // 进度条与状态放到按钮行右侧，避免挤压扫描输入框
            btnPanel.Controls.Add(progressBar1);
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
            AddTextColumn(dgvDevices, "Name", "名称", 120);
            AddTextColumn(dgvDevices, "Ip", "IP 地址", 120);
            AddTextColumn(dgvDevices, "Port", "端口", 60);
            AddTextColumn(dgvDevices, "CommPassword", "通讯密码", 80);
            AddTextColumn(dgvDevices, "Kind", "类型", 70);
            var chkCol = new DataGridViewCheckBoxColumn { DataPropertyName = "Enabled", HeaderText = "启用", Width = 50 };
            dgvDevices.Columns.Add(chkCol);
            AddTextColumn(dgvDevices, "Remark", "备注", 120);
            AddTextColumn(dgvDevices, "State", "状态", 150);
            AddTextColumn(dgvDevices, "Serial", "序列号", 130);
            AddTextColumn(dgvDevices, "Model", "型号", 100);
            dgvDevices.Columns["State"].ReadOnly = true;
            dgvDevices.Columns["Serial"].ReadOnly = true;
            dgvDevices.Columns["Model"].ReadOnly = true;
            dgvDevices.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) BtnTestConn_Click(null, null); };

            root.Controls.Add(scanPanel, 0, 0);
            root.Controls.Add(btnPanel, 0, 1);
            root.Controls.Add(dgvDevices, 0, 2);
            page.Controls.Add(root);
            return page;
        }

        private TabPage BuildSourcePage()
        {
            var page = new TabPage("数据源");
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(6) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 150));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var dbGroup = new GroupBox { Text = "SQL Server（emp 表 state='F' 视为离职）", Dock = DockStyle.Fill };
            dbGroup.Controls.Add(MakeLabel("服务器", 12, 30));
            txtDbServer = MakeTextBox(70, 26, 200); dbGroup.Controls.Add(txtDbServer);
            dbGroup.Controls.Add(MakeLabel("数据库名", 290, 30));
            txtDbName = MakeTextBox(360, 26, 160); dbGroup.Controls.Add(txtDbName);
            dbGroup.Controls.Add(MakeLabel("账号", 12, 66));
            txtDbUser = MakeTextBox(70, 62, 200); dbGroup.Controls.Add(txtDbUser);
            dbGroup.Controls.Add(MakeLabel("密码", 290, 66));
            txtDbPwd = MakeTextBox(360, 62, 160); txtDbPwd.UseSystemPasswordChar = true; dbGroup.Controls.Add(txtDbPwd);
            btnTestDb = MakeButton("测试连接", 90, 20, BtnTestDb_Click); btnTestDb.Location = new Point(70, 100); dbGroup.Controls.Add(btnTestDb);
            btnLoadDb = MakeButton("读取离职名单", 110, 20, BtnLoadDb_Click); btnLoadDb.Location = new Point(170, 100); dbGroup.Controls.Add(btnLoadDb);
            lblDbState = new Label { Text = "未测试", AutoSize = true, Location = new Point(292, 104), ForeColor = Color.DimGray };
            dbGroup.Controls.Add(lblDbState);

            var excelGroup = new GroupBox { Text = "Excel / CSV 名单（表头含 工号/姓名/卡号 列）", Dock = DockStyle.Fill };
            excelGroup.Controls.Add(MakeLabel("文件", 12, 28));
            txtExcelPath = MakeTextBox(60, 24, 640); txtExcelPath.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
            excelGroup.Controls.Add(txtExcelPath);
            btnBrowseExcel = MakeButton("浏览…", 70, 20, BtnBrowseExcel_Click); btnBrowseExcel.Location = new Point(710, 24); btnBrowseExcel.Anchor = AnchorStyles.Top | AnchorStyles.Right; excelGroup.Controls.Add(btnBrowseExcel);
            btnLoadExcel = MakeButton("读取名单", 90, 20, BtnLoadExcel_Click); btnLoadExcel.Location = new Point(790, 24); btnLoadExcel.Anchor = AnchorStyles.Top | AnchorStyles.Right; excelGroup.Controls.Add(btnLoadExcel);

            var tip = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.DimGray,
                Text = "提示：删除时默认使用「工号」作为设备登记号；若你的设备是以卡号登记，请在“定时与执行”页取消勾选“按工号删除”。",
                Padding = new Padding(4, 0, 4, 0)
            };

            dgvStaff = new DataGridView
            {
                Dock = DockStyle.Fill,
                AutoGenerateColumns = false,
                AllowUserToAddRows = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                BackgroundColor = Color.White
            };
            AddTextColumn(dgvStaff, "EmpId", "工号", 120);
            AddTextColumn(dgvStaff, "Name", "姓名", 120);
            AddTextColumn(dgvStaff, "CardNo", "卡号", 140);
            AddTextColumn(dgvStaff, "State", "状态", 80);
            dgvStaff.DataSource = new BindingSource { DataSource = _staff };

            root.Controls.Add(dbGroup, 0, 0);
            root.Controls.Add(excelGroup, 0, 1);
            root.Controls.Add(tip, 0, 2);
            root.Controls.Add(dgvStaff, 0, 3);
            page.Controls.Add(root);
            return page;
        }

        private TabPage BuildRunPage()
        {
            var page = new TabPage("定时与执行");
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(6) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var opt = new GroupBox { Text = "执行选项", Dock = DockStyle.Fill };
            chkAllDevices = new CheckBox { Text = "全部已启用设备", Checked = true, AutoSize = true, Location = new Point(14, 24), Enabled = false };
            opt.Controls.Add(chkAllDevices);
            chkByEnroll = new CheckBox { Text = "按工号删除（推荐，登工号=设备登记号）", Checked = true, AutoSize = true, Location = new Point(14, 48) };
            opt.Controls.Add(chkByEnroll);
            chkAuto = new CheckBox { Text = "启用程序内定时", AutoSize = true, Location = new Point(420, 24) };
            opt.Controls.Add(chkAuto);
            dtpAutoTime = new DateTimePicker { Format = DateTimePickerFormat.Time, ShowUpDown = true, Width = 100, Location = new Point(560, 22) };
            opt.Controls.Add(dtpAutoTime);
            opt.Controls.Add(new Label { Text = "每天", AutoSize = true, Location = new Point(500, 26) });
            lblTaskState = new Label { Text = "计划任务：未注册", AutoSize = true, Location = new Point(420, 52), ForeColor = Color.DimGray };
            opt.Controls.Add(lblTaskState);

            var btnRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            btnRunNow = MakeButton("立即执行清理", 120, 30, BtnRunNow_Click);
            btnExportCsv = MakeButton("导出结果 CSV", 110, 30, BtnExportCsv_Click);
            btnRegisterTask = MakeButton("注册 Windows 计划任务", 160, 30, BtnRegisterTask_Click);
            btnRemoveTask = MakeButton("取消计划任务", 120, 30, BtnRemoveTask_Click);
            btnRow.Controls.AddRange(new Control[] { btnRunNow, btnExportCsv, btnRegisterTask, btnRemoveTask });

            dgvResult = new DataGridView
            {
                Dock = DockStyle.Fill,
                AutoGenerateColumns = false,
                AllowUserToAddRows = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                BackgroundColor = Color.White,
                DataSource = new BindingSource { DataSource = _results }
            };
            var cTime = new DataGridViewTextBoxColumn { DataPropertyName = "Time", HeaderText = "时间", Width = 130, DefaultCellStyle = new DataGridViewCellStyle { Format = "yyyy-MM-dd HH:mm:ss" } };
            dgvResult.Columns.Add(cTime);
            AddTextColumn(dgvResult, "Device", "设备", 190);
            AddTextColumn(dgvResult, "EmpId", "工号", 90);
            AddTextColumn(dgvResult, "Name", "姓名", 90);
            AddTextColumn(dgvResult, "Result", "结果", 90);
            AddTextColumn(dgvResult, "Message", "说明", 300);

            root.Controls.Add(opt, 0, 0);
            root.Controls.Add(btnRow, 0, 1);
            root.Controls.Add(dgvResult, 0, 2);
            page.Controls.Add(root);
            return page;
        }

        private TabPage BuildUpdatePage()
        {
            var page = new TabPage("升级");
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(6) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var top = new Panel { Dock = DockStyle.Fill };
            lblUpdateVersion = new Label { Text = "当前版本", AutoSize = true, Location = new Point(10, 10), Font = new Font("微软雅黑", 9f, FontStyle.Bold) };
            top.Controls.Add(lblUpdateVersion);
            top.Controls.Add(new Label { Text = "升级源（GitHub 仓库）", AutoSize = true, Location = new Point(10, 40) });
            txtUpdateSource = new TextBox { Location = new Point(150, 36), Width = 400 };
            top.Controls.Add(txtUpdateSource);
            btnCheckUpdate = new Button { Text = "检查更新", Location = new Point(562, 34), Width = 100, Height = 26 };
            btnCheckUpdate.Click += BtnCheckUpdate_Click;
            top.Controls.Add(btnCheckUpdate);
            var lnkRepo = new LinkLabel { Text = "打开仓库", AutoSize = true, Location = new Point(672, 40) };
            lnkRepo.LinkClicked += (s, e) =>
            {
                try { System.Diagnostics.Process.Start("https://github.com/" + UpdateService.NormalizeRepo(txtUpdateSource.Text)); }
                catch (Exception ex) { MessageBox.Show("打开失败：" + ex.Message); }
            };
            top.Controls.Add(lnkRepo);

            var tokenRow = new Panel { Dock = DockStyle.Fill };
            tokenRow.Controls.Add(new Label { Text = "访问令牌（私有仓库需要，可留空）", AutoSize = true, Location = new Point(10, 24) });
            txtUpdateToken = new TextBox { Location = new Point(230, 20), Width = 320, UseSystemPasswordChar = true };
            tokenRow.Controls.Add(txtUpdateToken);
            btnDoUpdate = new Button { Text = "立即升级", Location = new Point(562, 18), Width = 100, Height = 26, Enabled = false };
            btnDoUpdate.Click += BtnDoUpdate_Click;
            tokenRow.Controls.Add(btnDoUpdate);
            lblUpdateState = new Label { Text = "未检查", AutoSize = true, Location = new Point(672, 24), ForeColor = Color.DimGray };
            tokenRow.Controls.Add(lblUpdateState);

            var group = new GroupBox { Text = "更新信息", Dock = DockStyle.Fill };
            rtbUpdateNotes = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BackColor = Color.White, Font = new Font("微软雅黑", 9f) };
            group.Controls.Add(rtbUpdateNotes);

            root.Controls.Add(top, 0, 0);
            root.Controls.Add(tokenRow, 0, 1);
            root.Controls.Add(group, 0, 2);
            page.Controls.Add(root);
            return page;
        }

        private void BtnCheckUpdate_Click(object sender, EventArgs e)
        {
            if (_checkingUpdate) return;
            SaveSettingsFromUi();
            var repo = UpdateService.NormalizeRepo(txtUpdateSource.Text);
            var token = txtUpdateToken.Text;
            _checkingUpdate = true;
            btnCheckUpdate.Enabled = false;
            btnDoUpdate.Enabled = false;
            lblUpdateState.Text = "检查中…";
            lblUpdateState.ForeColor = Color.DimGray;
            rtbUpdateNotes.Clear();
            Logger.Info("检查更新，升级源：" + repo);

            Task.Run(() =>
            {
                try
                {
                    var latest = UpdateService.GetLatest(repo, token);
                    SafeInvoke(() =>
                    {
                        _latest = latest;
                        var newer = latest.Version > UpdateService.LocalVersion;
                        lblUpdateState.Text = newer ? ("发现新版本 " + latest.Tag) : "已是最新版本";
                        lblUpdateState.ForeColor = newer ? Color.ForestGreen : Color.DimGray;

                        var sb = new StringBuilder();
                        sb.AppendLine("当前版本：v" + FormatVersion(UpdateService.LocalVersion));
                        sb.AppendLine("最新版本：" + latest.Tag + (latest.Version > UpdateService.LocalVersion ? "（可升级）" : "（无需升级）"));
                        if (latest.AssetName != null)
                            sb.AppendLine("安装包：" + latest.AssetName + "  " + (latest.AssetSize / 1024) + " KB");
                        else
                            sb.AppendLine("安装包：该版本没有 zip 资产，无法在线升级");
                        sb.AppendLine();
                        sb.AppendLine(latest.Notes ?? "");
                        rtbUpdateNotes.Text = sb.ToString();
                        btnDoUpdate.Enabled = newer && latest.HasAsset;
                    });
                }
                catch (Exception ex)
                {
                    Logger.Warn("检查更新失败：" + ex.Message);
                    SafeInvoke(() =>
                    {
                        lblUpdateState.Text = "检查失败";
                        lblUpdateState.ForeColor = Color.Firebrick;
                        rtbUpdateNotes.Text = ex.Message +
                            "\n\n若仓库是私有仓库，请在上方填写有 repo 读权限的访问令牌后重试。" +
                            "\n（国内网络访问 api.github.com 可能不稳定）";
                    });
                }
                finally
                {
                    _checkingUpdate = false;
                    SafeInvoke(() => btnCheckUpdate.Enabled = true);
                }
            });
        }

        private void BtnDoUpdate_Click(object sender, EventArgs e)
        {
            if (_latest == null) return;
            if (MessageBox.Show("即将下载并升级到 " + _latest.Tag + "。\n升级过程会关闭程序、替换 exe 并自动重启，是否继续？",
                "确认升级", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                return;

            btnDoUpdate.Enabled = false;
            var info = _latest;
            var token = txtUpdateToken.Text;
            Task.Run(() =>
            {
                try
                {
                    var file = UpdateService.Download(info, token,
                        (pct, read) => SafeInvoke(() => lblUpdateState.Text = "下载中 " + pct + "%"));
                    SafeInvoke(() =>
                    {
                        lblUpdateState.Text = "下载完成，准备替换";
                        try
                        {
                            UpdateService.ApplyAndRestart(file);
                            MessageBox.Show("升级包已就绪，程序将关闭并在几秒后自动重启。", "升级");
                            Application.Exit();
                        }
                        catch (Exception ex)
                        {
                            lblUpdateState.Text = "升级失败：" + ex.Message;
                            btnDoUpdate.Enabled = true;
                        }
                    });
                }
                catch (Exception ex)
                {
                    Logger.Error("下载升级包失败：" + ex.Message);
                    SafeInvoke(() =>
                    {
                        lblUpdateState.Text = "下载失败";
                        MessageBox.Show("下载失败：" + ex.Message);
                        btnDoUpdate.Enabled = true;
                    });
                }
            });
        }

        private static string FormatVersion(Version v)
        {
            if (v == null) return "0.0.0";
            return v.Revision > 0 ? v.ToString() : v.ToString(3);
        }

        private TabPage BuildLogPage()
        {
            var page = new TabPage("日志");
            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38, WrapContents = false, Padding = new Padding(4, 4, 4, 2) };
            top.Controls.Add(MakeButton("打开日志目录", 110, (s, e) => System.Diagnostics.Process.Start(Logger.LogDirectory)));
            top.Controls.Add(MakeButton("清空显示", 80, (s, e) => rtbLog.Clear()));
            top.Controls.Add(MakeButton("复制全部", 80, (s, e) => Clipboard.SetText(rtbLog.Text)));
            rtbLog = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BackColor = Color.White,
                Font = new Font("Consolas", 9f),
                WordWrap = false
            };
            page.Controls.Add(rtbLog);
            page.Controls.Add(top);
            return page;
        }

        // ================= 辅助 UI =================

        private static Button MakeButton(string text, int width, EventHandler onClick)
        {
            return MakeButton(text, width, 28, onClick);
        }

        private static Button MakeButton(string text, int width, int height, EventHandler onClick)
        {
            var btn = new Button { Text = text, Width = width, Height = height, Margin = new Padding(4, 3, 4, 3) };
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
            chkAuto.Checked = _settings.AutoDeleteEnabled;
            chkByEnroll.Checked = _settings.DeleteByEnrollNumber;
            try
            {
                var t = DateTime.ParseExact(_settings.AutoDeleteTime, "HH:mm", null);
                dtpAutoTime.Value = DateTime.Today.AddHours(t.Hour).AddMinutes(t.Minute);
            }
            catch { dtpAutoTime.Value = DateTime.Today.AddHours(18); }

            txtScanPrefix.Text = string.IsNullOrWhiteSpace(_settings.ScanPrefixes)
                ? string.Join(",", LanScanner.LocalPrefixes().ToArray())
                : _settings.ScanPrefixes;
            txtScanTimeout.Text = _settings.ScanTimeoutMs.ToString();

            txtUpdateSource.Text = string.IsNullOrWhiteSpace(_settings.UpdateSource)
                ? UpdateService.DefaultSource
                : _settings.UpdateSource;
            txtUpdateToken.Text = _settings.UpdateToken;
            lblUpdateVersion.Text = "当前版本：v" + FormatVersion(UpdateService.LocalVersion);

            if (TaskSchedulerHelper.Exists(TaskSchedulerHelper.DefaultTaskName))
                lblTaskState.Text = "计划任务：已注册（" + TaskSchedulerHelper.DefaultTaskName + "）";
        }

        private void SaveSettingsFromUi()
        {
            _settings.DbServer = txtDbServer.Text.Trim();
            _settings.DbName = txtDbName.Text.Trim();
            _settings.DbUser = txtDbUser.Text.Trim();
            _settings.DbPassword = txtDbPwd.Text;
            _settings.ExcelPath = txtExcelPath.Text.Trim();
            _settings.AutoDeleteEnabled = chkAuto.Checked;
            _settings.AutoDeleteTime = dtpAutoTime.Value.ToString("HH:mm");
            _settings.DeleteByEnrollNumber = chkByEnroll.Checked;
            _settings.ScanPrefixes = txtScanPrefix.Text.Trim();
            _settings.UpdateSource = txtUpdateSource.Text.Trim();
            _settings.UpdateToken = txtUpdateToken.Text;
            int timeout;
            _settings.ScanTimeoutMs = int.TryParse(txtScanTimeout.Text, out timeout) && timeout > 0 ? timeout : 300;
            _settings.Save();
        }

        private void RefreshDeviceGrid()
        {
            dgvDevices.DataSource = new BindingSource { DataSource = _devices };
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
            RunDeviceOp(dev, false);
        }

        private void BtnReadInfo_Click(object sender, EventArgs e)
        {
            var dev = GetSelectedDevice();
            if (dev == null) { MessageBox.Show("请先选中一行设备"); return; }
            RunDeviceOp(dev, true);
        }

        private void RunDeviceOp(Device dev, bool readUsers)
        {
            if (_busy) return;
            _busy = true;
            dev.State = "连接中…";
            Task.Run(() => ZkDevice.RunSta<object>(() =>
            {
                ZkDevice zk = null;
                try
                {
                    zk = new ZkDevice();
                    if (!zk.Connect(dev.Ip, dev.Port, dev.CommPassword))
                    {
                        SafeInvoke(() => { dev.State = "连接失败，错误码=" + zk.LastErrorCode; });
                        return null;
                    }
                    var info = zk.ReadInfo();
                    SafeInvoke(() =>
                    {
                        dev.Serial = info.Serial;
                        dev.Model = info.ProductCode;
                        dev.Firmware = info.Firmware;
                        dev.State = "已连接";
                    });
                    if (readUsers)
                    {
                        var users = zk.ListUsers();
                        var sb = new StringBuilder();
                        sb.AppendLine("设备：" + dev.Display);
                        sb.AppendLine("序列号：" + info.Serial + "  型号：" + info.ProductCode + "  固件：" + info.Firmware);
                        sb.AppendLine("人员数：" + users.Count);
                        sb.AppendLine();
                        foreach (var u in users.OrderBy(u => u.EnrollNumber))
                            sb.AppendLine(u.EnrollNumber + "\t" + u.Name + "\t权限=" + u.Privilege + "\t" + (u.Enabled ? "启用" : "停用"));

                        SafeInvoke(() => MessageBox.Show(sb.ToString(), "设备人员列表"));
                    }
                    return null;
                }
                catch (Exception ex)
                {
                    SafeInvoke(() => dev.State = "异常：" + ex.Message);
                    return null;
                }
                finally
                {
                    if (zk != null) zk.Dispose();
                }
            }));
            _busy = false;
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

        private void BtnTestDb_Click(object sender, EventArgs e)
        {
            SaveSettingsFromUi();
            btnTestDb.Enabled = false;
            lblDbState.Text = "连接中…";
            Task.Run(() =>
            {
                try
                {
                    using (var conn = new System.Data.SqlClient.SqlConnection(StaffSource.BuildConnectionString(_settings)))
                    {
                        conn.Open();
                        SafeInvoke(() => { lblDbState.Text = "连接成功"; lblDbState.ForeColor = Color.ForestGreen; });
                    }
                }
                catch (Exception ex)
                {
                    SafeInvoke(() => { lblDbState.Text = "失败：" + ex.Message; lblDbState.ForeColor = Color.Firebrick; });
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

        private void LoadStaff(Func<List<Staff>> loader)
        {
            if (_busy) return;
            _busy = true;
            Task.Run(() =>
            {
                try
                {
                    var list = loader();
                    SafeInvoke(() =>
                    {
                        _staff = list;
                        dgvStaff.DataSource = new BindingSource { DataSource = _staff };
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
                    _busy = false;
                }
            });
        }

        // ================= 执行页事件 =================

        private void BtnRunNow_Click(object sender, EventArgs e)
        {
            ExecuteCleanup(false);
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
            _settings.LastAutoRunDate = DateTime.Now.ToString("yyyy-MM-dd");
            _settings.Save();
            _results.Clear();
            SetRunButtons(false);

            var staff = _staff.ToList();
            Task.Run(() =>
            {
                try
                {
                    var summary = CleanupEngine.Run(devices, staff, _settings, item =>
                        SafeInvoke(() => _results.Add(item)));
                    SafeInvoke(() =>
                    {
                        var csv = _results.Count > 0 ? CleanupEngine.ExportCsv(_results) : "";
                        MessageBox.Show(summary.Describe() + (csv.Length > 0 ? "\n\n明细已导出：\n" + csv : ""), "执行完成");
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
            SaveSettingsFromUi();
            string message;
            bool ok = TaskSchedulerHelper.Register(_settings.AutoDeleteTime, TaskSchedulerHelper.DefaultTaskName, out message);
            Logger.Info("注册计划任务：" + message);
            lblTaskState.Text = ok ? "计划任务：已注册（每天 " + _settings.AutoDeleteTime + "）" : "计划任务：注册失败";
            MessageBox.Show(message + "\n\n提示：计划任务以当前 Windows 账号运行，会调用 exe 的 /silent 静默模式，配置文件与设备列表需保存在同一目录。");
        }

        private void BtnRemoveTask_Click(object sender, EventArgs e)
        {
            string message;
            bool ok = TaskSchedulerHelper.Unregister(TaskSchedulerHelper.DefaultTaskName, out message);
            Logger.Info("取消计划任务：" + message);
            lblTaskState.Text = ok ? "计划任务：未注册" : "计划任务：取消失败";
            MessageBox.Show(message);
        }

        private void TimerAuto_Tick(object sender, EventArgs e)
        {
            if (!chkAuto.Checked || _busy) return;
            var now = DateTime.Now;
            var target = dtpAutoTime.Value;
            if (now.Hour != target.Hour || now.Minute != target.Minute) return;
            if (_settings.LastAutoRunDate == now.ToString("yyyy-MM-dd")) return;
            Logger.Info("触发程序内定时任务：" + target.ToString("HH:mm"));
            ExecuteCleanup(true);
        }

        private void SafeInvoke(Action action)
        {
            if (IsDisposed) return;
            if (InvokeRequired) BeginInvoke(action);
            else action();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveSettingsFromUi();
            SaveDevicesSilent();
            base.OnFormClosing(e);
        }
    }
}





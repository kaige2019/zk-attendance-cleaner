using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using ZKAttendanceCleaner.Core;

namespace ZKAttendanceCleaner.Ui
{
    /// <summary>检查升级结果弹窗：显示版本信息、更新说明和立即升级按钮。</summary>
    internal class UpdateDialog : Form
    {
        private readonly ReleaseInfo _latest;
        private readonly Version _local;
        private readonly string _error;
        private Label _status;
        private ProgressBar _progress;
        private Button _btnUpgrade;
        private Button _btnClose;
        private bool _busy;
        private bool _allowClose;

        public UpdateDialog(ReleaseInfo latest, Version local, string error)
        {
            _latest = latest;
            _local = local;
            _error = error;
            Text = error != null ? "检查升级失败" : (IsNewer ? "发现新版本" : "已是最新版本");
            ClientSize = new Size(600, 470);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ShowIcon = false;
            BackColor = Skin.Bg;
            Font = Skin.FontUi(9.5f);
            BuildUi();
        }

        private bool IsNewer
        {
            get { return _latest != null && _latest.Version > _local; }
        }

        private void BuildUi()
        {
            var header = new Panel { Dock = DockStyle.Top, Height = 84, BackColor = Skin.Surface, Padding = new Padding(20, 12, 20, 10) };
            header.Paint += (s, e) =>
            {
                using (var pen = new Pen(Skin.Border))
                    e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
            };

            string titleText;
            string subText;
            if (_error != null)
            {
                titleText = "检查升级失败";
                subText = "无法读取最新版本信息，请检查网络后重试。";
            }
            else if (IsNewer)
            {
                titleText = "发现新版本 " + _latest.Tag;
                subText = string.Format("当前 v{0}  →  最新 v{1}，支持跨版本直接升级。",
                    FormatVersion(_local), FormatVersion(_latest.Version));
            }
            else
            {
                titleText = "已是最新版本";
                subText = "当前 v" + FormatVersion(_local) + "，无需升级。";
            }

            var title = new Label
            {
                Text = titleText,
                AutoSize = true,
                Location = new Point(20, 14),
                Font = Skin.FontUi(16f, FontStyle.Bold),
                ForeColor = _error != null ? Skin.Danger : Skin.Text
            };
            var sub = new Label
            {
                Text = subText,
                AutoSize = false,
                Location = new Point(22, 50),
                Size = new Size(556, 24),
                Font = Skin.FontUi(9f),
                ForeColor = Skin.Muted
            };
            header.Controls.Add(title);
            header.Controls.Add(sub);

            var notesCard = new Card("更新说明") { Dock = DockStyle.Fill, Padding = new Padding(18, 48, 18, 14) };
            var notes = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = Color.FromArgb(250, 251, 253),
                Font = Skin.FontUi(9.5f),
                DetectUrls = false
            };
            if (_error != null)
            {
                notes.Text = _error;
            }
            else
            {
                string text = "";
                if (_latest.AssetName != null)
                    text += "安装包：" + _latest.AssetName + "    " + Math.Max(1, _latest.AssetSize / 1024) + " KB\r\n\r\n";
                else if (IsNewer)
                    text += "该版本没有提供 zip 安装包，无法在线升级。\r\n\r\n";
                text += (_latest.Notes ?? "").Trim();
                notes.Text = string.IsNullOrEmpty(text) ? "该版本没有更新说明。" : text;
            }
            notesCard.Controls.Add(notes);

            var footer = new Panel { Dock = DockStyle.Bottom, Height = 100, BackColor = Skin.Surface, Padding = new Padding(18, 8, 18, 10) };
            var footerGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            footerGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            footerGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 16));
            footerGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _status = new Label
            {
                Dock = DockStyle.Fill,
                Text = _error != null ? "升级未执行" : (IsNewer ? "可升级" : "无需升级"),
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = _error != null ? Skin.Danger : (IsNewer ? Skin.Success : Skin.Muted),
                Font = Skin.FontUi(9f)
            };
            _progress = new ProgressBar
            {
                Dock = DockStyle.Fill,
                Minimum = 0,
                Maximum = 100,
                Style = ProgressBarStyle.Continuous,
                Visible = false
            };

            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(0, 4, 0, 0)
            };
            _btnClose = new FlatButton(IsNewer && _latest != null && _latest.HasAsset ? "稍后" : "关闭") { Width = 88, Height = 34, Margin = new Padding(6, 0, 0, 0) };
            _btnClose.DialogResult = DialogResult.Cancel;
            flow.Controls.Add(_btnClose);

            _btnUpgrade = new FlatButton("立即升级", true) { Width = 116, Height = 34, Margin = new Padding(6, 0, 0, 0) };
            _btnUpgrade.Visible = IsNewer && _latest != null && _latest.HasAsset;
            _btnUpgrade.Click += BtnUpgrade_Click;
            flow.Controls.Add(_btnUpgrade);

            footerGrid.Controls.Add(_status, 0, 0);
            footerGrid.Controls.Add(_progress, 0, 1);
            footerGrid.Controls.Add(flow, 0, 2);
            footer.Controls.Add(footerGrid);

            Controls.Add(notesCard);
            Controls.Add(footer);
            Controls.Add(header);

            AcceptButton = _btnUpgrade.Visible ? (IButtonControl)_btnUpgrade : _btnClose;
            CancelButton = _btnClose;
        }

        private void BtnUpgrade_Click(object sender, EventArgs e)
        {
            if (_busy || _latest == null || !_latest.HasAsset) return;
            _busy = true;
            _btnUpgrade.Enabled = false;
            _btnClose.Enabled = false;
            _progress.Visible = true;
            _status.ForeColor = Skin.Muted;
            _status.Text = "准备下载安装包…";

            Task.Run(() =>
            {
                try
                {
                    var file = UpdateService.Download(_latest, "", (pct, read) =>
                    {
                        if (IsDisposed) return;
                        try
                        {
                            BeginInvoke(new Action(() =>
                            {
                                if (IsDisposed) return;
                                _progress.Value = Math.Max(0, Math.Min(100, pct));
                                _status.Text = "正在下载安装包 " + pct + "%";
                            }));
                        }
                        catch { }
                    });

                    BeginInvoke(new Action(() =>
                    {
                        if (IsDisposed) return;
                        _progress.Value = 100;
                        _status.Text = "下载完成，正在替换并自动重启…";
                        _allowClose = true;
                        try
                        {
                            UpdateService.ApplyAndRestart(file);
                            MessageBox.Show(this, "升级包已就绪，程序将关闭并在几秒后自动重启。", "升级",
                                MessageBoxButtons.OK, MessageBoxIcon.Information);
                            Application.Exit();
                        }
                        catch (Exception ex)
                        {
                            Logger.Error("应用升级包失败：" + ex.Message);
                            _busy = false;
                            _btnUpgrade.Enabled = true;
                            _btnClose.Enabled = true;
                            _status.Text = "升级失败：" + ex.Message;
                            _status.ForeColor = Skin.Danger;
                            MessageBox.Show(this, "升级失败：" + ex.Message, "升级", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    }));
                }
                catch (Exception ex)
                {
                    Logger.Error("下载升级包失败：" + ex.Message);
                    if (IsDisposed) return;
                    try
                    {
                        BeginInvoke(new Action(() =>
                        {
                            if (IsDisposed) return;
                            _busy = false;
                            _btnUpgrade.Enabled = true;
                            _btnClose.Enabled = true;
                            _status.Text = "下载失败：" + ex.Message;
                            _status.ForeColor = Skin.Danger;
                            MessageBox.Show(this, "下载失败：" + ex.Message, "升级", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }));
                    }
                    catch { }
                }
            });
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_busy && !_allowClose)
            {
                e.Cancel = true;
                _status.Text = "正在下载升级包，请稍候…";
                return;
            }
            base.OnFormClosing(e);
        }

        private static string FormatVersion(Version v)
        {
            if (v == null) return "0.0.0";
            return v.Revision > 0 ? v.ToString() : v.ToString(3);
        }
    }
}

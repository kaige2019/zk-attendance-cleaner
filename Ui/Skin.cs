using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZKAttendanceCleaner.Ui
{
    /// <summary>统一视觉规范：颜色、字体、圆角按钮、卡片、表格样式。</summary>
    public static class Skin
    {
        public static readonly Color Bg = Color.FromArgb(244, 246, 251);
        public static readonly Color Surface = Color.White;
        public static readonly Color Border = Color.FromArgb(226, 232, 240);
        public static readonly Color Text = Color.FromArgb(15, 23, 42);
        public static readonly Color Muted = Color.FromArgb(100, 116, 139);
        public static readonly Color Accent = Color.FromArgb(37, 99, 235);
        public static readonly Color AccentDark = Color.FromArgb(29, 78, 216);
        public static readonly Color AccentSoft = Color.FromArgb(239, 244, 255);
        public static readonly Color Success = Color.FromArgb(22, 163, 74);
        public static readonly Color Danger = Color.FromArgb(220, 38, 38);
        public static readonly Color Warn = Color.FromArgb(217, 119, 6);

        public static Font FontUi(float size, FontStyle style = FontStyle.Regular)
        {
            try { return new Font("Microsoft YaHei UI", size, style); }
            catch { return new Font("微软雅黑", size, style); }
        }

        public static Font FontMono(float size)
        {
            return new Font("Consolas", size);
        }

        public static void StyleGrid(DataGridView grid)
        {
            grid.BorderStyle = BorderStyle.None;
            grid.BackgroundColor = Surface;
            grid.GridColor = Color.FromArgb(237, 242, 247);
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.RowHeadersVisible = false;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersHeight = 38;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(241, 245, 249),
                ForeColor = Color.FromArgb(51, 65, 85),
                Font = FontUi(9.5f, FontStyle.Bold),
                Alignment = DataGridViewContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 8, 0),
                SelectionBackColor = Color.FromArgb(241, 245, 249),
                SelectionForeColor = Color.FromArgb(51, 65, 85)
            };
            grid.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Surface,
                ForeColor = Text,
                Font = FontUi(9.5f),
                SelectionBackColor = Color.FromArgb(219, 234, 254),
                SelectionForeColor = Text,
                Padding = new Padding(8, 0, 8, 0)
            };
            grid.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(250, 251, 253),
                SelectionBackColor = Color.FromArgb(219, 234, 254),
                SelectionForeColor = Text
            };
            grid.RowTemplate.Height = 32;
            grid.AllowUserToResizeRows = false;
        }

        public static void Round(Control c, int radius)
        {
            if (c.Width <= 0 || c.Height <= 0) return;
            var path = new GraphicsPath();
            path.AddArc(0, 0, radius, radius, 180, 90);
            path.AddArc(c.Width - radius, 0, radius, radius, 270, 90);
            path.AddArc(c.Width - radius, c.Height - radius, radius, radius, 0, 90);
            path.AddArc(0, c.Height - radius, radius, radius, 90, 90);
            path.CloseFigure();
            c.Region = new Region(path);
        }
    }

    /// <summary>扁平圆角按钮，支持主按钮/次按钮两种风格。</summary>
    public class FlatButton : Button
    {
        private bool _hover;
        private readonly bool _primary;

        public FlatButton(string text, bool primary = false)
        {
            _primary = primary;
            Text = text;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = primary ? 0 : 1;
            FlatAppearance.BorderColor = Skin.Border;
            FlatAppearance.MouseOverBackColor = primary ? Skin.AccentDark : Color.FromArgb(248, 250, 252);
            FlatAppearance.MouseDownBackColor = primary ? Skin.AccentDark : Color.FromArgb(241, 245, 249);
            BackColor = primary ? Skin.Accent : Skin.Surface;
            ForeColor = primary ? Color.White : Skin.Text;
            Font = Skin.FontUi(9.5f, primary ? FontStyle.Bold : FontStyle.Regular);
            Cursor = Cursors.Hand;
            Height = 32;
            Padding = new Padding(10, 0, 10, 0);
            UseVisualStyleBackColor = false;
            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
            MouseEnter += (s, e) => { _hover = true; Invalidate(); };
            MouseLeave += (s, e) => { _hover = false; Invalidate(); };
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Skin.Round(this, 8);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (!Enabled)
            {
                BackColor = Color.FromArgb(203, 213, 225);
                ForeColor = Color.White;
                FlatAppearance.BorderSize = 0;
            }
            else
            {
                BackColor = _primary ? Skin.Accent : Skin.Surface;
                ForeColor = _primary ? Color.White : Skin.Text;
                FlatAppearance.BorderSize = _primary ? 0 : 1;
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            base.OnPaint(pevent);
            if (_primary) return;
            using (var pen = new Pen(_hover ? Skin.Accent : Skin.Border))
                pevent.Graphics.DrawPath(pen, RoundedPath(ClientRectangle, 8));
        }

        private static GraphicsPath RoundedPath(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, radius, radius, 180, 90);
            p.AddArc(r.Right - radius, r.Y, radius, radius, 270, 90);
            p.AddArc(r.Right - radius, r.Bottom - radius, radius, radius, 0, 90);
            p.AddArc(r.X, r.Bottom - radius, radius, radius, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    /// <summary>白底细边框卡片，带标题文字。</summary>
    public class Card : Panel
    {
        public string Title { get; set; } = "";

        public Card(string title)
        {
            Title = title;
            BackColor = Skin.Surface;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Skin.Border))
                g.DrawPath(pen, BorderPath(ClientRectangle, 10));
            if (!string.IsNullOrEmpty(Title))
            {
                using (var f = Skin.FontUi(10f, FontStyle.Bold))
                using (var b = new SolidBrush(Skin.Text))
                    g.DrawString(Title, f, b, 16, 9);
                using (var pen = new Pen(Color.FromArgb(239, 244, 255), 3))
                    g.DrawLine(pen, 16, 31, 96, 31);
            }
        }

        private static GraphicsPath BorderPath(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            p.AddArc(0, 0, radius, radius, 180, 90);
            p.AddArc(r.Width - radius - 1, 0, radius, radius, 270, 90);
            p.AddArc(r.Width - radius - 1, r.Height - radius - 1, radius, radius, 0, 90);
            p.AddArc(0, r.Height - radius - 1, radius, radius, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    /// <summary>胶囊开关：开启蓝色，关闭灰色，白色滑块。</summary>
    public class ToggleSwitch : CheckBox
    {
        public ToggleSwitch()
        {
            AutoSize = false;
            Size = new Size(46, 24);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnCheckedChanged(EventArgs e)
        {
            base.OnCheckedChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var track = new Rectangle(1, 3, Width - 3, Height - 7);
            using (var path = RoundedRect(track, track.Height / 2))
            using (var brush = new SolidBrush(Checked ? Skin.Accent : Color.FromArgb(203, 213, 225)))
            {
                g.FillPath(brush, path);
                if (Checked)
                using (var pen = new Pen(Skin.AccentDark))
                    g.DrawPath(pen, path);
            }

            int knobSize = Height - 10;
            int knobX = Checked ? Width - knobSize - 5 : 5;
            using (var brush = new SolidBrush(Color.White))
                g.FillEllipse(brush, knobX, 5, knobSize, knobSize);
            using (var pen = new Pen(Color.FromArgb(210, 218, 230)))
                g.DrawEllipse(pen, knobX, 5, knobSize, knobSize);
        }

        private static GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, radius * 2, radius * 2, 180, 90);
            p.AddArc(r.Right - radius * 2, r.Y, radius * 2, radius * 2, 270, 90);
            p.AddArc(r.Right - radius * 2, r.Bottom - radius * 2, radius * 2, radius * 2, 0, 90);
            p.AddArc(r.X, r.Bottom - radius * 2, radius * 2, radius * 2, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    /// <summary>左侧导航按钮，选中时浅蓝底 + 左侧高亮条。</summary>
    public class NavButton : Button
    {        private bool _selected;

        public bool Selected
        {
            get { return _selected; }
            set { _selected = value; Invalidate(); }
        }

        public NavButton(string text)
        {
            Text = text;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            FlatAppearance.MouseOverBackColor = Color.FromArgb(246, 248, 252);
            FlatAppearance.MouseDownBackColor = Color.FromArgb(239, 244, 255);
            TextAlign = ContentAlignment.MiddleLeft;
            Padding = new Padding(20, 0, 0, 0);
            Height = 44;
            Dock = DockStyle.Top;
            BackColor = Skin.Surface;
            ForeColor = Skin.Muted;
            Font = Skin.FontUi(10f);
            Cursor = Cursors.Hand;
            UseVisualStyleBackColor = false;
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(_selected ? Skin.AccentSoft : (ClientRectangle.Contains(PointToClient(Cursor.Position)) ? Color.FromArgb(249, 250, 252) : Skin.Surface));
            if (_selected)
            {
                using (var b = new SolidBrush(Skin.Accent))
                    g.FillRectangle(b, 0, 8, 3, Height - 16);
            }
            var flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(g, Text, _selected ? Skin.FontUi(10f, FontStyle.Bold) : Font,
                new Rectangle(20, 0, Width - 24, Height),
                _selected ? Skin.Accent : Skin.Muted, flags);
        }
    }
}

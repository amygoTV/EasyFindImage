using System;
using System.Drawing;
using System.Windows.Forms;

namespace SoundBoardPro
{
    /// <summary>全局主题色（深色 / 浅色）。</summary>
    public static class Theme
    {
        public static bool IsDark = true;

        public static Color FormBg { get { return IsDark ? Color.FromArgb(28, 28, 30) : SystemColors.Control; } }
        public static Color PanelBg { get { return IsDark ? Color.FromArgb(38, 38, 42) : SystemColors.Control; } }
        public static Color ControlBg { get { return IsDark ? Color.FromArgb(52, 52, 56) : Color.FromArgb(240, 240, 240); } }
        public static Color TextColor { get { return IsDark ? Color.White : Color.FromArgb(18, 18, 20); } }
        public static Color DimText { get { return IsDark ? Color.FromArgb(175, 175, 180) : Color.FromArgb(82, 82, 88); } }
        public static Color BrightText { get { return IsDark ? Color.White : Color.FromArgb(18, 18, 20); } }
        public static Color OrangeText { get { return IsDark ? Color.FromArgb(255, 145, 40) : Color.FromArgb(176, 72, 0); } }
        public static Color YellowText { get { return IsDark ? Color.FromArgb(232, 206, 60) : Color.FromArgb(132, 96, 0); } }
        public static Color RedText { get { return IsDark ? Color.FromArgb(230, 90, 80) : Color.FromArgb(188, 28, 28); } }
        public static Color TileEmpty { get { return IsDark ? Color.FromArgb(13, 52, 82) : Color.FromArgb(206, 222, 238); } }
        public static Color TileIdle { get { return IsDark ? Color.FromArgb(24, 44, 62) : Color.FromArgb(226, 233, 241); } }
        public static Color TilePlaying { get { return Color.FromArgb(30, 132, 59); } }
        public static Color TileNext { get { return Color.FromArgb(196, 46, 46); } }
        public static Color TileText { get { return IsDark ? Color.White : Color.FromArgb(18, 18, 20); } }
        public static Color TileNumber { get { return IsDark ? Color.FromArgb(130, 170, 205) : Color.FromArgb(70, 108, 150); } }
        public static Color TileHoverBorder { get { return IsDark ? Color.FromArgb(200, 200, 205) : Color.FromArgb(85, 85, 95); } }
        public static Color WaveBg { get { return IsDark ? Color.FromArgb(18, 24, 30) : Color.FromArgb(232, 238, 244); } }
        public static Color WaveIdleBar { get { return IsDark ? Color.FromArgb(70, 82, 96) : Color.FromArgb(140, 152, 164); } }
        public static Color AccentGreen { get { return Color.FromArgb(38, 158, 68); } }
        public static Color AccentRed { get { return Color.FromArgb(196, 46, 46); } }
        public static Color AccentYellow { get { return Color.FromArgb(226, 196, 40); } }
        public static Color BorderColor { get { return IsDark ? Color.FromArgb(72, 72, 78) : Color.FromArgb(180, 180, 185); } }
    }

    /// <summary>ToolStrip 自定义配色表，用于深色/浅色菜单。</summary>
    public class ThemeColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.PanelBg; } }
        public override Color ImageMarginGradientBegin { get { return Theme.PanelBg; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.PanelBg; } }
        public override Color ImageMarginGradientEnd { get { return Theme.PanelBg; } }
        public override Color MenuBorder { get { return Theme.BorderColor; } }
        public override Color MenuItemBorder { get { return Theme.BorderColor; } }
        public override Color MenuItemSelected { get { return Theme.IsDark ? Color.FromArgb(70, 70, 78) : Color.FromArgb(200, 220, 245); } }
        public override Color MenuItemSelectedGradientBegin { get { return MenuItemSelected; } }
        public override Color MenuItemSelectedGradientEnd { get { return MenuItemSelected; } }
        public override Color MenuStripGradientBegin { get { return Theme.PanelBg; } }
        public override Color MenuStripGradientEnd { get { return Theme.PanelBg; } }
        public override Color SeparatorDark { get { return Theme.BorderColor; } }
        public override Color SeparatorLight { get { return Theme.BorderColor; } }
    }

    /// <summary>自绘音量滑条（替代系统 TrackBar，适配深/浅主题）。</summary>
    public class VolumeSlider : Control
    {
        private int _value = 800;
        private bool _dragging;

        public event EventHandler ValueChanged;

        public VolumeSlider()
        {
            Minimum = 0;
            Maximum = 1000;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        public int Minimum { get; set; }
        public int Maximum { get; set; }

        public int Value
        {
            get { return _value; }
            set
            {
                int v = value;
                if (v < Minimum) v = Minimum;
                if (v > Maximum) v = Maximum;
                if (v == _value) return;
                _value = v;
                Invalidate();
                var h = ValueChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                Capture = true;
                SetFromX(e.X);
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging) SetFromX(e.X);
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _dragging = false;
                Capture = false;
            }
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            Value += e.Delta > 0 ? 25 : -25;
            base.OnMouseWheel(e);
        }

        private void SetFromX(int x)
        {
            const int pad = 7;
            int usable = Math.Max(1, Width - pad * 2);
            double t = (double)(x - pad) / usable;
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            Value = Minimum + (int)Math.Round(t * (Maximum - Minimum));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);

            const int pad = 7;
            int cy = Height / 2;
            int usable = Math.Max(1, Width - pad * 2);
            double t = Maximum > Minimum ? (double)(_value - Minimum) / (Maximum - Minimum) : 0;
            int knobX = pad + (int)Math.Round(t * usable);

            using (var track = new SolidBrush(Theme.IsDark ? Color.FromArgb(72, 74, 82) : Color.FromArgb(200, 204, 210)))
                g.FillRectangle(track, pad, cy - 3, usable, 6);
            using (var fill = new SolidBrush(Theme.AccentGreen))
                g.FillRectangle(fill, pad, cy - 3, Math.Max(0, knobX - pad), 6);
            using (var knob = new SolidBrush(Color.White))
            using (var edge = new Pen(Theme.IsDark ? Color.FromArgb(195, 200, 210) : Color.FromArgb(110, 110, 115), 1.5f))
            {
                g.FillEllipse(knob, knobX - 6, cy - 6, 12, 12);
                g.DrawEllipse(edge, knobX - 6, cy - 6, 12, 12);
            }
        }
    }

    /// <summary>波形显示控件：按种子生成仿真波形 + 播放进度指示线。</summary>
    public class WaveformPanel : Control
    {
        public double Progress;
        public int Seed = 1;
        public bool Active;

        public WaveformPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int w = Width;
            int h = Height;
            g.Clear(Theme.WaveBg);

            using (var midPen = new Pen(Theme.IsDark ? Color.FromArgb(45, 55, 65) : Color.FromArgb(190, 200, 210)))
                g.DrawLine(midPen, 0, h / 2, w, h / 2);

            int bars = Math.Max(20, w / 4);
            double step = (double)w / bars;
            var rand = new Random(Seed == 0 ? 1 : Seed);
            double envelope = 0.3;
            double playX = Progress * w;

            for (int i = 0; i < bars; i++)
            {
                envelope = envelope * 0.82 + rand.NextDouble() * 0.35;
                double wave = 0.5 + 0.5 * Math.Sin(i * 0.37 + Seed * 0.7);
                double v = 0.22 + 0.78 * Math.Min(1.0, envelope) * (0.35 + 0.65 * wave);
                v = Math.Max(0.08, Math.Min(1.0, v * (0.65 + rand.NextDouble() * 0.35)));

                int bx = (int)(i * step);
                int bh = (int)(v * (h - 10));
                if (bh < 2) bh = 2;

                Color c;
                if (!Active)
                    c = Theme.WaveIdleBar;
                else if (Theme.IsDark)
                    c = bx < playX ? Color.FromArgb(130, 180, 255) : Color.FromArgb(50, 105, 185);
                else
                    c = bx < playX ? Color.FromArgb(30, 96, 180) : Color.FromArgb(120, 158, 205);

                using (var brush = new SolidBrush(c))
                    g.FillRectangle(brush, bx, (h - bh) / 2, Math.Max(1, (int)step - 1), bh);
            }

            if (Active)
            {
                using (var pen = new Pen(Color.FromArgb(225, 40, 40), 2f))
                    g.DrawLine(pen, (float)playX, 2, (float)playX, h - 3);
                Point[] tri = { new Point((int)playX - 4, 0), new Point((int)playX + 4, 0), new Point((int)playX, 7) };
                using (var red = new SolidBrush(Color.FromArgb(225, 40, 40)))
                    g.FillPolygon(red, tri);
            }
        }
    }

    /// <summary>双声道垂直电平表。</summary>
    public class VuMeterControl : Control
    {
        public double LevelL;
        public double LevelR;

        public VuMeterControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int w = Width;
            int h = Height;
            g.Clear(Theme.WaveBg);

            int segs = 22;
            int sx = 12;
            int barW = Math.Max(8, (w - 32) / 2);
            int gap = 2;
            int segH = Math.Max(3, (h - 10 - (segs - 1) * gap) / segs);

            DrawChannel(g, sx, h - 6, barW, segH, gap, segs, LevelL);
            DrawChannel(g, sx + barW + 8, h - 6, barW, segH, gap, segs, LevelR);

            using (var f = new Font("Segoe UI", 7F))
            using (var b = new SolidBrush(Theme.DimText))
            {
                g.DrawString("L", f, b, sx + (barW - 8) / 2, h - 6 - segs * (segH + gap) - 14);
                g.DrawString("R", f, b, sx + barW + 8 + (barW - 8) / 2, h - 6 - segs * (segH + gap) - 14);
            }
        }

        private void DrawChannel(Graphics g, int x, int bottom, int barW, int segH, int gap, int segs, double level)
        {
            for (int i = 0; i < segs; i++)
            {
                int y = bottom - (i + 1) * (segH + gap);
                bool lit = (double)i / segs < level;
                double pos = (double)i / segs;
                Color on = Theme.IsDark
                    ? (pos < 0.6 ? Color.FromArgb(50, 205, 70)
                       : pos < 0.85 ? Color.FromArgb(230, 210, 50)
                       : Color.FromArgb(230, 60, 50))
                    : (pos < 0.6 ? Color.FromArgb(30, 150, 55)
                       : pos < 0.85 ? Color.FromArgb(178, 132, 0)
                       : Color.FromArgb(200, 40, 35));
                Color off = Theme.IsDark ? Color.FromArgb(35, 42, 48) : Color.FromArgb(186, 196, 206);
                using (var brush = new SolidBrush(lit ? on : off))
                    g.FillRectangle(brush, x, y, barW, segH);
            }
        }
    }

    /// <summary>文本辅助：手动省略号与标签尺寸修正（避免 GDI/GDI+ 度量差异导致中文被裁切）。</summary>
    public static class UiText
    {
        public static string Ellipsize(string text, Font font, int maxWidth)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            if (maxWidth <= 8) return "";
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            int width = TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), flags).Width;
            if (width <= maxWidth) return text;

            const string ell = "…";
            int lo = 0, hi = text.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                string candidate = text.Substring(0, mid) + ell;
                int w = TextRenderer.MeasureText(candidate, font, new Size(int.MaxValue, int.MaxValue), flags).Width;
                if (w <= maxWidth) lo = mid;
                else hi = mid - 1;
            }
            return lo <= 0 ? ell : text.Substring(0, lo) + ell;
        }

        /// <summary>
        /// WinForms 的 AutoSize 标签在中文 + 微软雅黑下常少算 3px 导致最后一个字符被裁切。
        /// 这里用 TextRenderer 实际测量并给 6px 余量，同时关闭 AutoSize 防止再次被改小。
        /// </summary>
        public static void FitAutoSizeLabel(Label label, bool force = false)
        {
            if (label == null || (!label.AutoSize && !force)) return;
            string text = label.Text ?? "";
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            Size sz = TextRenderer.MeasureText(text, label.Font, new Size(int.MaxValue, int.MaxValue), flags);
            label.AutoSize = false;
            // TextRenderer.MeasureText 已包含左右各 3px 内边距，这里再加 2px 保险
            label.Width = Math.Max(sz.Width + 2, 8);
            label.Height = Math.Max(sz.Height, 8);
        }
    }

    public enum TileState
    {
        Empty,
        Idle,
        Playing,
        Next
    }

    /// <summary>主网格中的音效卡片：显示艺人/标题/时长，播放中绿色、下一首红色。</summary>
    public class TrackTile : Control
    {
        public TrackItem Track;
        public int SlotIndex;
        public TileState State = TileState.Empty;

        private readonly Font _fontArtist = new Font("Microsoft YaHei", 8F);
        private readonly Font _fontTitle = new Font("Microsoft YaHei", 9.5F, FontStyle.Bold);
        private readonly Font _fontTime = new Font("Microsoft YaHei", 8.5F);
        private bool _hover;

        public TrackTile()
        {
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int w = Width;
            int h = Height;

            Color bg;
            switch (State)
            {
                case TileState.Playing: bg = Theme.TilePlaying; break;
                case TileState.Next: bg = Theme.TileNext; break;
                case TileState.Idle: bg = Theme.TileIdle; break;
                default: bg = Theme.TileEmpty; break;
            }

            using (var b = new SolidBrush(bg))
                g.FillRectangle(b, 0, 0, w, h);

            Color border = _hover ? Theme.TileHoverBorder : Theme.BorderColor;
            using (var p = new Pen(border, _hover ? 2f : 1f))
                g.DrawRectangle(p, 0, 0, w - 1, h - 1);

            if (Track == null)
            {
                using (var numBrush = new SolidBrush(Theme.TileNumber))
                using (var f = new Font("Segoe UI", 10F))
                    g.DrawString((SlotIndex + 1).ToString("00"), f, numBrush, 8, 6);
                return;
            }

            Color tc = State == TileState.Playing || State == TileState.Next
                ? Color.White
                : Theme.TileText;
            Color dim = State == TileState.Playing || State == TileState.Next
                ? Color.FromArgb(235, 235, 235)
                : Theme.DimText;

            var titleRect = new Rectangle(8, 6, w - 16, 20);
            var artistRect = new Rectangle(8, 26, w - 16, 18);
            var timeRect = new Rectangle(8, h - 22, w - 16, 18);

            TextRenderer.DrawText(g, Track.Title, _fontTitle, titleRect, tc,
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

            string sub = string.IsNullOrEmpty(Track.Artist) ? Path2Dir(Track.FilePath) : Track.Artist;
            TextRenderer.DrawText(g, sub, _fontArtist, artistRect, dim,
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

            TextRenderer.DrawText(g, Track.DurationText, _fontTime, timeRect, dim,
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        private static string Path2Dir(string path)
        {
            try
            {
                string dir = System.IO.Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                {
                    string leaf = System.IO.Path.GetFileName(dir);
                    if (!string.IsNullOrEmpty(leaf)) return leaf;
                }
                string ext = System.IO.Path.GetExtension(path);
                return string.IsNullOrEmpty(ext) ? "" : ext.TrimStart('.').ToUpperInvariant();
            }
            catch
            {
                return "";
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _fontArtist.Dispose();
                _fontTitle.Dispose();
                _fontTime.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

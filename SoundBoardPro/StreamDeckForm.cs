using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SoundBoardPro
{
    /// <summary>虚拟 Stream Deck：5×3 按钮，触发当前页对应槽位的音效。</summary>
    public class StreamDeckForm : Form
    {
        private readonly Action<int> _onTrigger;
        private readonly Button[] _buttons = new Button[15];
        private readonly Label _lblHint = new Label();
        private readonly Label _lblPageInfo = new Label();

        private List<TrackItem> _tracks = new List<TrackItem>();
        private string _pageName = "";
        private int _playingSlot = -1;

        public StreamDeckForm(Action<int> onTrigger)
        {
            _onTrigger = onTrigger;

            Loc.Bind(this, "sd.title");
            AppIcon.Apply(this);
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            ClientSize = new Size(430, 310);
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;

            _lblHint.Location = new Point(12, 8);
            _lblHint.AutoSize = true;
            Loc.Bind(_lblHint, "sd.hint");
            Controls.Add(_lblHint);

            _lblPageInfo.Location = new Point(12, 28);
            _lblPageInfo.AutoSize = false;
            _lblPageInfo.Size = new Size(400, 20);
            Controls.Add(_lblPageInfo);

            for (int i = 0; i < 15; i++)
            {
                int slot = i;
                var b = new Button
                {
                    Location = new Point(12 + (i % 5) * 82, 54 + (i / 5) * 82),
                    Size = new Size(76, 76),
                    FlatStyle = FlatStyle.Flat,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = new Font("Microsoft YaHei", 8F),
                    Text = (i + 1).ToString("00")
                };
                b.Click += (s, e) => _onTrigger(slot);
                _buttons[i] = b;
                Controls.Add(b);
            }

            ApplyTheme();
        }

        public void SetPageInfo(List<TrackItem> tracks, string pageName)
        {
            _tracks = tracks ?? new List<TrackItem>();
            _pageName = pageName ?? "";
            _playingSlot = -1;
            ApplyLanguage();
        }

        public void SetPlayingSlot(int slot)
        {
            _playingSlot = slot;
            RefreshButtons();
        }

        public void ApplyLanguage()
        {
            string info = Loc.T("sd.page") + ": " + _pageName;
            _lblPageInfo.Text = UiText.Ellipsize(info, _lblPageInfo.Font, _lblPageInfo.Width);
            RefreshButtons();
        }

        public void ApplyTheme()
        {
            BackColor = Theme.FormBg;
            _lblHint.ForeColor = Theme.DimText;
            _lblPageInfo.ForeColor = Theme.TextColor;
            RefreshButtons();
        }

        private void RefreshButtons()
        {
            for (int i = 0; i < _buttons.Length; i++)
            {
                var b = _buttons[i];
                TrackItem t = i < _tracks.Count ? _tracks[i] : null;

                string label = (i + 1).ToString("00");
                if (t != null)
                    label += "\n" + Shorten(t.Title, 9);
                b.Text = label;

                if (i == _playingSlot)
                {
                    b.BackColor = Theme.TilePlaying;
                    b.ForeColor = Color.White;
                    b.FlatAppearance.BorderColor = Theme.TilePlaying;
                }
                else if (t == null)
                {
                    b.BackColor = Theme.TileEmpty;
                    b.ForeColor = Theme.DimText;
                    b.FlatAppearance.BorderColor = Theme.BorderColor;
                }
                else
                {
                    b.BackColor = Theme.ControlBg;
                    b.ForeColor = Theme.TextColor;
                    b.FlatAppearance.BorderColor = Theme.BorderColor;
                }
            }
        }

        private static string Shorten(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= max ? s : s.Substring(0, max - 1) + "…";
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // 关闭时仅隐藏，保留窗口以便再次打开
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnFormClosing(e);
        }
    }
}

using System;
using System.Drawing;
using System.Windows.Forms;

namespace SoundBoardPro
{
    /// <summary>通用文本输入对话框（无 Designer，绝对坐标布局）。</summary>
    public class InputDialog : Form
    {
        public string InputText { get; private set; }
        private readonly TextBox _txt;

        public InputDialog(string prompt, string defaultValue)
        {
            Text = prompt;
            AppIcon.Apply(this);
            Size = new Size(380, 160);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;

            var lbl = new Label
            {
                Text = prompt,
                Location = new Point(12, 14),
                AutoSize = false,
                Size = new Size(340, 22)
            };
            _txt = new TextBox { Location = new Point(12, 42), Width = 340, Text = defaultValue };
            var btnOk = new Button
            {
                Text = Loc.T("dlg.ok"),
                Location = new Point(206, 86),
                Size = new Size(72, 28),
                DialogResult = DialogResult.OK
            };
            var btnCancel = new Button
            {
                Text = Loc.T("dlg.cancel"),
                Location = new Point(284, 86),
                Size = new Size(72, 28),
                DialogResult = DialogResult.Cancel
            };

            btnOk.Click += (s, e) => { InputText = _txt.Text; Close(); };

            Controls.AddRange(new Control[] { lbl, _txt, btnOk, btnCancel });
            AcceptButton = btnOk;
            CancelButton = btnCancel;
            InputText = defaultValue;
        }
    }

    /// <summary>
    /// 均衡器对话框：低音 / 中音 / 高音（0-1000，对应 -12 dB ~ +12 dB，500 为 0 dB），
    /// 支持实时预览、预设与启用开关。
    /// </summary>
    public class EqualizerDialog : Form
    {
        private static readonly int[][] Presets =
        {
            new[] { 500, 500, 500 }, // 自定义（占位，不会直接应用）
            new[] { 500, 500, 500 }, // 平坦
            new[] { 620, 540, 580 }, // 流行
            new[] { 650, 520, 670 }, // 摇滚
            new[] { 480, 620, 540 }, // 人声
            new[] { 760, 510, 500 }, // 低音增强
            new[] { 500, 520, 760 }  // 高音增强
        };

        private readonly VolumeSlider _barBass = new VolumeSlider();
        private readonly VolumeSlider _barMid = new VolumeSlider();
        private readonly VolumeSlider _barTreble = new VolumeSlider();
        private readonly Label _lblBassVal = new Label();
        private readonly Label _lblMidVal = new Label();
        private readonly Label _lblTrebleVal = new Label();
        private readonly CheckBox _chkEnable = new CheckBox();
        private readonly ComboBox _cmbPreset = new ComboBox();
        private readonly Action<int, int, int, bool> _onPreview;
        private bool _updating;

        public int BassValue { get { return _barBass.Value; } }
        public int MidValue { get { return _barMid.Value; } }
        public int TrebleValue { get { return _barTreble.Value; } }
        public bool EqEnabled { get { return _chkEnable.Checked; } }

        public EqualizerDialog(int bass, int mid, int treble, bool enabled,
            Action<int, int, int, bool> onPreview)
        {
            _onPreview = onPreview;
            bass = Math.Max(0, Math.Min(1000, bass));
            mid = Math.Max(0, Math.Min(1000, mid));
            treble = Math.Max(0, Math.Min(1000, treble));

            Loc.Bind(this, "dlg.eqTitle");
            AppIcon.Apply(this);
            ClientSize = new Size(462, 326);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Theme.FormBg;
            ForeColor = Theme.TextColor;

            _chkEnable.Location = new Point(18, 16);
            _chkEnable.AutoSize = true;
            _chkEnable.Checked = enabled;
            _chkEnable.Text = Loc.T("eq.enable");
            _chkEnable.ForeColor = Theme.TextColor;
            _chkEnable.BackColor = Theme.FormBg;
            _chkEnable.Font = new Font("Microsoft YaHei", 9F);
            _chkEnable.CheckedChanged += (s, e) => UpdateEnabledState();

            var lblPreset = new Label
            {
                Text = Loc.T("eq.preset"),
                Location = new Point(18, 51),
                AutoSize = true,
                ForeColor = Theme.TextColor,
                Font = new Font("Microsoft YaHei", 9F)
            };
            UiText.FitAutoSizeLabel(lblPreset);

            _cmbPreset.Location = new Point(102, 48);
            _cmbPreset.Size = new Size(342, 24);
            _cmbPreset.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbPreset.FlatStyle = FlatStyle.Flat;
            _cmbPreset.BackColor = Theme.ControlBg;
            _cmbPreset.ForeColor = Theme.TextColor;
            _cmbPreset.Font = new Font("Microsoft YaHei", 9F);
            string[] presetKeys =
            {
                "eq.presetCustom", "eq.presetFlat", "eq.presetPop", "eq.presetRock",
                "eq.presetVocal", "eq.presetBass", "eq.presetTreble"
            };
            foreach (var k in presetKeys) _cmbPreset.Items.Add(Loc.T(k));
            _cmbPreset.SelectedIndexChanged += (s, e) => ApplyPresetFromCombo();

            var lblBass = MakeRowLabel("eq.bass", 90);
            var lblMid = MakeRowLabel("eq.mid", 134);
            var lblTreble = MakeRowLabel("eq.treble", 178);

            SetupSlider(_barBass, bass, 90, _lblBassVal);
            SetupSlider(_barMid, mid, 134, _lblMidVal);
            SetupSlider(_barTreble, treble, 178, _lblTrebleVal);

            var lblNote = new Label
            {
                Location = new Point(18, 214),
                Size = new Size(426, 46),
                Text = Loc.T("eq.note"),
                ForeColor = Theme.DimText,
                BackColor = Theme.FormBg,
                Font = new Font("Microsoft YaHei", 8F)
            };

            var btnReset = MakeButton("eq.reset", 18, 280, 96);
            btnReset.Click += (s, e) =>
            {
                _updating = true;
                _barBass.Value = 500;
                _barMid.Value = 500;
                _barTreble.Value = 500;
                _cmbPreset.SelectedIndex = 1;
                _updating = false;
                RefreshValues();
                FirePreview();
            };

            var btnOk = MakeButton("dlg.ok", 272, 280, 82);
            btnOk.DialogResult = DialogResult.OK;
            var btnCancel = MakeButton("dlg.cancel", 362, 280, 82);
            btnCancel.DialogResult = DialogResult.Cancel;

            Controls.AddRange(new Control[]
            {
                _chkEnable, lblPreset, _cmbPreset, lblBass, _barBass, _lblBassVal,
                lblMid, _barMid, _lblMidVal, lblTreble, _barTreble, _lblTrebleVal,
                lblNote, btnReset, btnOk, btnCancel
            });
            AcceptButton = btnOk;
            CancelButton = btnCancel;

            _updating = true;
            _cmbPreset.SelectedIndex = FindMatchingPreset(bass, mid, treble);
            _updating = false;
            UpdateEnabledState();
            RefreshValues();
        }

        private Label MakeRowLabel(string locKey, int y)
        {
            return new Label
            {
                Text = Loc.T(locKey),
                Location = new Point(18, y + 3),
                AutoSize = false,
                Size = new Size(112, 20),
                ForeColor = Theme.TextColor,
                Font = new Font("Microsoft YaHei", 9F)
            };
        }

        private void SetupSlider(VolumeSlider bar, int value, int y, Label valLabel)
        {
            bar.Location = new Point(136, y);
            bar.Size = new Size(214, 26);
            bar.Minimum = 0;
            bar.Maximum = 1000;
            bar.Value = value;
            bar.BackColor = Theme.FormBg;
            bar.ValueChanged += (s, e) =>
            {
                valLabel.Text = EqProcessor.FormatDb(bar.Value);
                if (!_updating)
                {
                    _updating = true;
                    _cmbPreset.SelectedIndex = 0;
                    _updating = false;
                    FirePreview();
                }
            };

            valLabel.Location = new Point(356, y + 3);
            valLabel.Size = new Size(88, 20);
            valLabel.TextAlign = ContentAlignment.MiddleRight;
            valLabel.ForeColor = Theme.TextColor;
            valLabel.Font = new Font("Consolas", 9F, FontStyle.Bold);
            valLabel.Text = EqProcessor.FormatDb(value);
        }

        private Button MakeButton(string locKey, int x, int y, int w)
        {
            var b = new Button
            {
                Text = Loc.T(locKey),
                Location = new Point(x, y),
                Size = new Size(w, 30),
                FlatStyle = FlatStyle.Flat,
                TabStop = false,
                BackColor = Theme.ControlBg,
                ForeColor = Theme.TextColor,
                Font = new Font("Microsoft YaHei", 9F)
            };
            b.FlatAppearance.BorderColor = Theme.BorderColor;
            return b;
        }

        private static int FindMatchingPreset(int bass, int mid, int treble)
        {
            for (int i = 1; i < Presets.Length; i++)
            {
                if (Presets[i][0] == bass && Presets[i][1] == mid && Presets[i][2] == treble)
                    return i;
            }
            return 0;
        }

        private void ApplyPresetFromCombo()
        {
            if (_updating) return;
            int idx = _cmbPreset.SelectedIndex;
            if (idx <= 0) return;
            _updating = true;
            _barBass.Value = Presets[idx][0];
            _barMid.Value = Presets[idx][1];
            _barTreble.Value = Presets[idx][2];
            _updating = false;
            RefreshValues();
            FirePreview();
        }

        private void UpdateEnabledState()
        {
            bool on = _chkEnable.Checked;
            _barBass.Enabled = on;
            _barMid.Enabled = on;
            _barTreble.Enabled = on;
            _cmbPreset.Enabled = on;
            RefreshValues();
            FirePreview();
        }

        private void RefreshValues()
        {
            _lblBassVal.Text = EqProcessor.FormatDb(_barBass.Value);
            _lblMidVal.Text = EqProcessor.FormatDb(_barMid.Value);
            _lblTrebleVal.Text = EqProcessor.FormatDb(_barTreble.Value);
        }

        private void FirePreview()
        {
            if (_onPreview != null)
                _onPreview(_barBass.Value, _barMid.Value, _barTreble.Value, _chkEnable.Checked);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SoundBoardPro
{
    public partial class SoundBoardForm : Form
    {
        // 引擎 / 定时器 / 日志
        private readonly AudioEngine _engine = new AudioEngine();
        private readonly Timer _uiTimer = new Timer();
        private readonly Timer _fadeTimer = new Timer();
        private readonly List<string> _log = new List<string>();

        // 主题绑定
        private readonly List<Tuple<Control, string>> _themed = new List<Tuple<Control, string>>();

        // 菜单
        private readonly MenuStrip _menu = new MenuStrip();
        private readonly ToolStripMenuItem _miLangZh = new ToolStripMenuItem();
        private readonly ToolStripMenuItem _miLangEn = new ToolStripMenuItem();
        private readonly ToolStripMenuItem _miDark = new ToolStripMenuItem();
        private readonly ToolStripMenuItem _miLight = new ToolStripMenuItem();

        // 左栏
        private readonly ListBox _pageList = new ListBox();

        // 播放控制
        private readonly Dictionary<string, Button> _transportButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> _topButtons = new Dictionary<string, Button>();
        private readonly HashSet<string> _activeToggles = new HashSet<string>();

        // 计时器 / 波形 / 电平
        private readonly Label _lblVolPct = new Label();
        private readonly Label _lblTotal = new Label();
        private readonly Label _lblElapsed = new Label();
        private readonly Label _lblRemaining = new Label();
        private readonly WaveformPanel _waveform = new WaveformPanel();
        private readonly VuMeterControl _meter = new VuMeterControl();

        // 右侧标签页
        private readonly TabControl _tabs = new TabControl();
        private readonly TabPage _tabSearch = new TabPage();
        private readonly TabPage _tabNotes = new TabPage();
        private readonly TabPage _tabRoster = new TabPage();
        private readonly TabPage _tabLineup = new TabPage();
        private readonly TabPage _tabHotkeys = new TabPage();
        private readonly TextBox _searchBox = new TextBox();
        private readonly Label _searchHint = new Label();
        private readonly FlowLayoutPanel _searchRows = new FlowLayoutPanel();
        private readonly TextBox _notesBox = new TextBox();
        private readonly TextBox _rosterBox = new TextBox();
        private readonly TextBox _lineupBox = new TextBox();
        private readonly TextBox _hotkeysBox = new TextBox();

        // Now Playing
        private readonly Label _lblNowCaption = new Label();
        private readonly Label _lblNowTitle = new Label();
        private readonly Label _lblNextCaption = new Label();
        private readonly Label _lblNextTitle = new Label();
        private readonly Label _lblPlaylist = new Label();
        private readonly Button _btnSkip = new Button();

        // 网格
        private readonly Panel _tilePanel = new Panel();
        private readonly List<TrackTile> _tiles = new List<TrackTile>();
        private readonly ContextMenuStrip _tileMenu = new ContextMenuStrip();
        private TrackTile _ctxTile;

        // 底部
        private readonly ComboBox _cmbBroadcast = new ComboBox();
        private readonly ComboBox _cmbMonitor = new ComboBox();
        private readonly VolumeSlider _masterBar = new VolumeSlider();
        private readonly Label _lblBottomPct = new Label();
        private readonly Label _lblStats = new Label();

        // Stream Deck
        private StreamDeckForm _streamDeck;

        public SoundBoardForm()
        {
            Loc.Lang = "zh";
            Theme.IsDark = true;

            BuildMenu();
            BuildUi();
            InitRuntimeState();
            if (!LoadLayoutInternal(true))
                CreateDefaultPages();
            ApplyLanguageAndTheme();
            StartTimers();
        }

        // ======================= 菜单 =======================
        private void BuildMenu()
        {
            _menu.Dock = DockStyle.Top;
            _menu.AutoSize = false;
            _menu.Height = 26;
            _menu.Font = new Font("Microsoft YaHei", 8.5F);
            _menu.Padding = new Padding(4, 2, 0, 2);
            MainMenuStrip = _menu;

            var miFile = new ToolStripMenuItem();
            Loc.Bind(miFile, "menu.file");
            var miOpenFolder = MakeMenuItem("menu.file.openFolder", (s, e) => OpenFolderDialog());
            miOpenFolder.ShortcutKeys = Keys.Control | Keys.O;
            var miAddFiles = MakeMenuItem("menu.file.addFiles", (s, e) => AddFilesDialog());
            var miSave = MakeMenuItem("menu.file.save", (s, e) => SaveLayoutInternal(false));
            var miLoad = MakeMenuItem("menu.file.load", (s, e) => { if (LoadLayoutInternal(false)) ApplyLanguageAndTheme(); });
            var miExit = MakeMenuItem("menu.file.exit", (s, e) => Close());
            miFile.DropDownItems.AddRange(new ToolStripItem[]
            {
                miOpenFolder, miAddFiles, new ToolStripSeparator(), miSave, miLoad, new ToolStripSeparator(), miExit
            });

            var miEdit = new ToolStripMenuItem();
            Loc.Bind(miEdit, "menu.edit");
            var miClearPage = MakeMenuItem("menu.edit.clearPage", (s, e) => ClearCurrentPage());
            miEdit.DropDownItems.Add(miClearPage);

            var miSetup = new ToolStripMenuItem();
            Loc.Bind(miSetup, "menu.setup");
            var miLang = new ToolStripMenuItem();
            Loc.Bind(miLang, "menu.setup.language");
            Loc.Bind(_miLangZh, "menu.setup.langZh");
            Loc.Bind(_miLangEn, "menu.setup.langEn");
            _miLangZh.Click += (s, e) => SetLanguage("zh");
            _miLangEn.Click += (s, e) => SetLanguage("en");
            miLang.DropDownItems.AddRange(new ToolStripItem[] { _miLangZh, _miLangEn });
            var miDevices = MakeMenuItem("menu.setup.devices", (s, e) => ShowDevices());
            miSetup.DropDownItems.AddRange(new ToolStripItem[] { miLang, miDevices });

            var miTools = new ToolStripMenuItem();
            Loc.Bind(miTools, "menu.tools");
            var miDeck = MakeMenuItem("menu.tools.streamDeck", (s, e) => OpenStreamDeck());
            var miTone = MakeMenuItem("menu.tools.testTone", (s, e) => GenerateTestTone());
            miTools.DropDownItems.AddRange(new ToolStripItem[] { miDeck, miTone });

            var miThemes = new ToolStripMenuItem();
            Loc.Bind(miThemes, "menu.themes");
            Loc.Bind(_miDark, "menu.themes.dark");
            Loc.Bind(_miLight, "menu.themes.light");
            _miDark.Click += (s, e) => SetTheme(true);
            _miLight.Click += (s, e) => SetTheme(false);
            miThemes.DropDownItems.AddRange(new ToolStripItem[] { _miDark, _miLight });

            var miLog = new ToolStripMenuItem();
            Loc.Bind(miLog, "menu.log");
            var miViewLog = MakeMenuItem("menu.log.view", (s, e) => ShowLogDialog());
            miLog.DropDownItems.Add(miViewLog);

            var miHelp = new ToolStripMenuItem();
            Loc.Bind(miHelp, "menu.help");
            var miAbout = MakeMenuItem("menu.help.about", (s, e) => ShowAbout());
            miHelp.DropDownItems.Add(miAbout);

            _menu.Items.AddRange(new ToolStripItem[] { miFile, miEdit, miSetup, miTools, miThemes, miLog, miHelp });
            Controls.Add(_menu);
        }

        private ToolStripMenuItem MakeMenuItem(string locKey, EventHandler onClick)
        {
            var mi = new ToolStripMenuItem();
            Loc.Bind(mi, locKey);
            if (onClick != null) mi.Click += onClick;
            return mi;
        }

        // ======================= 界面构建 =======================
        private void BuildUi()
        {
            Loc.Bind(this, "app.title");
            AppIcon.Apply(this);
            ClientSize = new Size(1500, 760);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            ThemeBind(this, "form");

            BuildLeftPanel();
            BuildTransportPanel();
            BuildTimerPanel();
            BuildMeterPanel();
            BuildRightPanel();
            BuildNowPlayingPanel();
            BuildTileGrid();
            BuildBottomPanel();
        }

        private void BuildLeftPanel()
        {
            for (int i = 0; i < 10; i++)
            {
                int pageIndex = i;
                var b = new Button
                {
                    Location = new Point(8 + (i % 5) * 40, 32 + (i / 5) * 32),
                    Size = new Size(38, 28),
                    Text = ((char)('A' + i)).ToString(),
                    FlatStyle = FlatStyle.Flat,
                    TabStop = false,
                    Font = new Font("Microsoft YaHei", 9F, FontStyle.Bold)
                };
                b.Click += (s, e) => { if (pageIndex < _pages.Count) SelectPage(pageIndex); };
                ThemeBind(b, "button");
                Controls.Add(b);
            }

            var lblPages = new Label { Location = new Point(8, 96), AutoSize = true };
            Loc.Bind(lblPages, "left.pages");
            ThemeBind(lblPages, "dim");
            Controls.Add(lblPages);

            _pageList.Location = new Point(8, 116);
            _pageList.Size = new Size(202, 536);
            _pageList.IntegralHeight = false;
            _pageList.Font = new Font("Microsoft YaHei", 10F);
            _pageList.BorderStyle = BorderStyle.FixedSingle;
            _pageList.SelectedIndexChanged += PageList_SelectedIndexChanged;
            ThemeBind(_pageList, "input");
            Controls.Add(_pageList);

            var btnAddPage = MakeButton(8, 660, 86, 32, "left.addPage", "button", (s, e) => AddPageDialog());
            btnAddPage.Font = new Font("Microsoft YaHei", 8F);
            Controls.Add(btnAddPage);

            var btnDeck = MakeButton(100, 660, 110, 32, "left.streamDeck", "button", (s, e) => OpenStreamDeck());
            btnDeck.Font = new Font("Microsoft YaHei", 8F, FontStyle.Bold);
            Controls.Add(btnDeck);
        }

        private void BuildTransportPanel()
        {
            string[,] defs =
            {
                { "cue", "tr.cue" }, { "multi", "tr.multiPlay" }, { "fadein", "tr.fadeIn" }, { "fadeout", "tr.fadeOut" }, { "eq", "tr.equalizer" },
                { "loop", "tr.loop" }, { "next", "tr.next" }, { "autofade", "tr.autoFade" }, { "crossfade", "tr.crossFade" }, { "pause", "tr.pause" },
                { "rapid", "tr.rapidFire" }, { "shuffle", "tr.shuffle" }, { "duck", "tr.duck" }, { "reset", "tr.resetPage" }, { "stop", "tr.stop" },
                { "talk", "tr.talk" }, { "playlist", "tr.playlist" }, { "search", "tr.search" }
            };

            for (int i = 0; i < defs.GetLength(0); i++)
            {
                string action = defs[i, 0];
                string locKey = defs[i, 1];
                int col = i % 5;
                int row = i / 5;
                Button b = MakeButton(218 + col * 84, 32 + row * 36, 82, 33, locKey, "toggle",
                    (s, e) => OnButtonClick(action));
                _transportButtons[action] = b;
                Controls.Add(b);
            }

            string[,] tops =
            {
                { "stereo", "top.stereo", "1074", "110" },
                { "volnorm", "top.volumeNorm", "1188", "154" },
                { "instant", "top.instantPlay", "1346", "146" }
            };
            for (int i = 0; i < tops.GetLength(0); i++)
            {
                string action = tops[i, 0];
                string locKey = tops[i, 1];
                int x = int.Parse(tops[i, 2]);
                int w = int.Parse(tops[i, 3]);
                Button b = MakeButton(x, 32, w, 26, locKey, "toggle", (s, e) => OnButtonClick(action));
                b.Font = new Font("Microsoft YaHei", 7.5F, FontStyle.Bold);
                _topButtons[action] = b;
                Controls.Add(b);
            }
        }

        private void BuildTimerPanel()
        {
            var panel = new Panel { Location = new Point(640, 32), Size = new Size(336, 158) };
            ThemeBind(panel, "panel");
            Controls.Add(panel);

            var lblBroadcast = new Label { Location = new Point(10, 2), AutoSize = true, Font = new Font("Microsoft YaHei", 8.5F, FontStyle.Bold) };
            Loc.Bind(lblBroadcast, "timer.broadcast");
            ThemeBind(lblBroadcast, "bright");
            panel.Controls.Add(lblBroadcast);

            _lblVolPct.Text = "80 %";
            _lblVolPct.Location = new Point(282, 4);
            _lblVolPct.Size = new Size(46, 18);
            _lblVolPct.TextAlign = ContentAlignment.MiddleRight;
            _lblVolPct.Font = new Font("Microsoft YaHei", 8.5F, FontStyle.Bold);
            ThemeBind(_lblVolPct, "bright");
            panel.Controls.Add(_lblVolPct);

            AddTimerColumn(panel, 10, "timer.total", _lblTotal, "bright");
            AddTimerColumn(panel, 114, "timer.elapsed", _lblElapsed, "yellow");
            AddTimerColumn(panel, 218, "timer.remaining", _lblRemaining, "red");

            _waveform.Location = new Point(10, 76);
            _waveform.Size = new Size(316, 72);
            panel.Controls.Add(_waveform);
        }

        private void AddTimerColumn(Panel parent, int x, string captionKey, Label valueLabel, string role)
        {
            var cap = new Label { Location = new Point(x, 24), AutoSize = true, Font = new Font("Microsoft YaHei", 8F) };
            Loc.Bind(cap, captionKey);
            ThemeBind(cap, "dim");
            parent.Controls.Add(cap);

            valueLabel.Location = new Point(x, 44);
            valueLabel.Size = new Size(100, 28);
            valueLabel.Text = "00:00";
            valueLabel.Font = new Font("Consolas", 16F, FontStyle.Bold);
            ThemeBind(valueLabel, role);
            parent.Controls.Add(valueLabel);
        }

        private void BuildMeterPanel()
        {
            var panel = new Panel { Location = new Point(982, 32), Size = new Size(86, 158) };
            ThemeBind(panel, "panel");
            Controls.Add(panel);

            _meter.Location = new Point(1, 1);
            _meter.Size = new Size(84, 156);
            panel.Controls.Add(_meter);
        }

        private void BuildRightPanel()
        {
            _tabs.Location = new Point(1074, 62);
            _tabs.Size = new Size(418, 184);
            _tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
            _tabs.SizeMode = TabSizeMode.Fixed;
            _tabs.ItemSize = new Size(83, 24);
            _tabs.Padding = new Point(0, 0);
            _tabs.Font = new Font("Microsoft YaHei", 8F);
            _tabs.DrawItem += Tabs_DrawItem;

            Loc.Bind(_tabSearch, "tab.search");
            Loc.Bind(_tabNotes, "tab.notes");
            Loc.Bind(_tabRoster, "tab.roster");
            Loc.Bind(_tabLineup, "tab.lineup");
            Loc.Bind(_tabHotkeys, "tab.hotkeys");
            _tabs.TabPages.AddRange(new TabPage[] { _tabSearch, _tabNotes, _tabRoster, _tabLineup, _tabHotkeys });
            Controls.Add(_tabs);

            // Search tab
            _searchBox.Location = new Point(6, 5);
            _searchBox.Size = new Size(400, 22);
            _searchBox.BorderStyle = BorderStyle.FixedSingle;
            _searchBox.Font = new Font("Microsoft YaHei", 9F);
            _searchBox.TextChanged += (s, e) => { UpdateSearchHint(); RefreshSearchRows(); };
            _searchBox.GotFocus += (s, e) => UpdateSearchHint();
            _searchBox.LostFocus += (s, e) => UpdateSearchHint();
            ThemeBind(_searchBox, "input");
            _tabSearch.Controls.Add(_searchBox);

            _searchHint.Location = new Point(11, 8);
            _searchHint.AutoSize = true;
            _searchHint.Cursor = Cursors.IBeam;
            _searchHint.Font = new Font("Microsoft YaHei", 8.5F);
            Loc.Bind(_searchHint, "search.hint");
            ThemeBind(_searchHint, "dim");
            _searchHint.Click += (s, e) => _searchBox.Focus();
            _tabSearch.Controls.Add(_searchHint);
            _searchHint.BringToFront();

            _searchRows.Location = new Point(4, 30);
            _searchRows.Size = new Size(404, 122);
            _searchRows.FlowDirection = FlowDirection.TopDown;
            _searchRows.WrapContents = false;
            _searchRows.AutoScroll = true;
            _searchRows.BackColor = Theme.PanelBg;
            _tabSearch.Controls.Add(_searchRows);

            // Notes / Roster / Lineup / Hotkeys
            AddTabTextBox(_tabNotes, _notesBox, "notes.text", false);
            AddTabTextBox(_tabRoster, _rosterBox, "roster.text", false);
            AddTabTextBox(_tabLineup, _lineupBox, "lineup.text", false);
            AddTabTextBox(_tabHotkeys, _hotkeysBox, "hotkeys.text", true);
        }

        private void AddTabTextBox(TabPage page, TextBox box, string locKey, bool readOnly)
        {
            box.Location = new Point(6, 5);
            box.Size = new Size(400, 132);
            box.Multiline = true;
            box.BorderStyle = BorderStyle.FixedSingle;
            box.ScrollBars = ScrollBars.Vertical;
            box.ReadOnly = readOnly;
            box.Font = new Font("Microsoft YaHei", 9F);
            Loc.Bind(box, locKey);
            ThemeBind(box, "input");
            page.Controls.Add(box);
        }

        private void Tabs_DrawItem(object sender, DrawItemEventArgs e)
        {
            TabPage page = _tabs.TabPages[e.Index];
            Rectangle r = _tabs.GetTabRect(e.Index);
            bool selected = _tabs.SelectedIndex == e.Index;
            Color bg = selected
                ? (Theme.IsDark ? Color.FromArgb(62, 62, 68) : SystemColors.ControlLightLight)
                : Theme.PanelBg;
            using (var b = new SolidBrush(bg))
                e.Graphics.FillRectangle(b, r);
            Color tc = selected ? Theme.TextColor : Theme.DimText;
            TextRenderer.DrawText(e.Graphics, page.Text, _tabs.Font, r, tc,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        private void BuildNowPlayingPanel()
        {
            var panel = new Panel { Location = new Point(218, 194), Size = new Size(850, 44) };
            ThemeBind(panel, "panel");
            Controls.Add(panel);

            _lblNowCaption.Location = new Point(8, 2);
            _lblNowCaption.Size = new Size(84, 20);
            _lblNowCaption.Font = new Font("Microsoft YaHei", 8F, FontStyle.Bold);
            Loc.Bind(_lblNowCaption, "now.playing");
            ThemeBind(_lblNowCaption, "orange");
            panel.Controls.Add(_lblNowCaption);

            _lblNowTitle.Location = new Point(94, 2);
            _lblNowTitle.Size = new Size(430, 20);
            _lblNowTitle.Font = new Font("Microsoft YaHei", 10F, FontStyle.Bold);
            ThemeBind(_lblNowTitle, "orange");
            panel.Controls.Add(_lblNowTitle);

            _lblNextCaption.Location = new Point(8, 23);
            _lblNextCaption.Size = new Size(58, 18);
            _lblNextCaption.Font = new Font("Microsoft YaHei", 7.5F);
            Loc.Bind(_lblNextCaption, "now.next");
            ThemeBind(_lblNextCaption, "dim");
            panel.Controls.Add(_lblNextCaption);

            _lblNextTitle.Location = new Point(68, 23);
            _lblNextTitle.Size = new Size(450, 18);
            _lblNextTitle.Font = new Font("Microsoft YaHei", 8.5F, FontStyle.Bold);
            ThemeBind(_lblNextTitle, "bright");
            panel.Controls.Add(_lblNextTitle);

            _btnSkip.Location = new Point(602, 8);
            _btnSkip.Size = new Size(56, 28);
            _btnSkip.FlatStyle = FlatStyle.Flat;
            _btnSkip.TabStop = false;
            _btnSkip.Font = new Font("Microsoft YaHei", 8F);
            Loc.Bind(_btnSkip, "now.skip");
            _btnSkip.Click += (s, e) => PlayNext();
            ThemeBind(_btnSkip, "button");
            panel.Controls.Add(_btnSkip);

            _lblPlaylist.Location = new Point(664, 10);
            _lblPlaylist.Size = new Size(180, 24);
            _lblPlaylist.Font = new Font("Microsoft YaHei", 8.5F, FontStyle.Bold);
            ThemeBind(_lblPlaylist, "bright");
            panel.Controls.Add(_lblPlaylist);
        }

        private void BuildTileGrid()
        {
            _tilePanel.Location = new Point(218, 252);
            _tilePanel.Size = new Size(1274, 438);
            _tilePanel.AutoScroll = true;
            ThemeBind(_tilePanel, "form");
            Controls.Add(_tilePanel);

            var miPlay = MakeMenuItem("ctx.play", (s, e) => { if (_ctxTile != null) PlaySlot(_ctxTile.SlotIndex); });
            var miRemove = MakeMenuItem("ctx.remove", (s, e) => RemoveTileTrack(_ctxTile));
            var miStop = MakeMenuItem("ctx.stop", (s, e) => StopAll());
            _tileMenu.Items.AddRange(new ToolStripItem[] { miPlay, miRemove, new ToolStripSeparator(), miStop });
        }

        private void BuildBottomPanel()
        {
            var panel = new Panel { Location = new Point(0, 700), Size = new Size(1500, 60) };
            ThemeBind(panel, "panel");
            Controls.Add(panel);

            var btnMonitor = MakeButton(8, 12, 110, 34, "bottom.monitorMode", "accentYellow", (s, e) => OnButtonClick("monitor"));
            _topButtons["monitor"] = btnMonitor;
            panel.Controls.Add(btnMonitor);

            var lblBroadcast = new Label { Location = new Point(128, 22), AutoSize = true };
            Loc.Bind(lblBroadcast, "bottom.broadcastDevice");
            ThemeBind(lblBroadcast, "dim");
            panel.Controls.Add(lblBroadcast);

            _cmbBroadcast.Location = new Point(232, 15);
            _cmbBroadcast.Size = new Size(230, 24);
            _cmbBroadcast.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbBroadcast.Font = new Font("Microsoft YaHei", 8.5F);
            ThemeBind(_cmbBroadcast, "combo");
            panel.Controls.Add(_cmbBroadcast);

            var lblMonitor = new Label { Location = new Point(474, 22), AutoSize = true };
            Loc.Bind(lblMonitor, "bottom.monitorDevice");
            ThemeBind(lblMonitor, "dim");
            panel.Controls.Add(lblMonitor);

            _cmbMonitor.Location = new Point(574, 15);
            _cmbMonitor.Size = new Size(230, 24);
            _cmbMonitor.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbMonitor.Font = new Font("Microsoft YaHei", 8.5F);
            ThemeBind(_cmbMonitor, "combo");
            panel.Controls.Add(_cmbMonitor);

            var lblVol = new Label { Location = new Point(818, 22), AutoSize = true };
            Loc.Bind(lblVol, "bottom.volume");
            ThemeBind(lblVol, "dim");
            panel.Controls.Add(lblVol);

            _masterBar.Location = new Point(866, 16);
            _masterBar.Size = new Size(190, 24);
            _masterBar.Value = 800;
            _masterBar.ValueChanged += (s, e) => OnMasterVolumeChanged();
            ThemeBind(_masterBar, "slider");
            panel.Controls.Add(_masterBar);

            _lblBottomPct.Location = new Point(1060, 22);
            _lblBottomPct.Size = new Size(46, 18);
            _lblBottomPct.Text = "80%";
            _lblBottomPct.TextAlign = ContentAlignment.MiddleLeft;
            ThemeBind(_lblBottomPct, "dim");
            panel.Controls.Add(_lblBottomPct);

            _lblStats.Location = new Point(1118, 22);
            _lblStats.Size = new Size(280, 18);
            _lblStats.TextAlign = ContentAlignment.MiddleRight;
            ThemeBind(_lblStats, "dim");
            panel.Controls.Add(_lblStats);

            var btnLang = new Button
            {
                Location = new Point(1412, 14),
                Size = new Size(78, 30),
                Text = "中 / EN",
                FlatStyle = FlatStyle.Flat,
                TabStop = false,
                Font = new Font("Microsoft YaHei", 8F, FontStyle.Bold)
            };
            btnLang.Click += (s, e) => SetLanguage(Loc.Lang == "zh" ? "en" : "zh");
            ThemeBind(btnLang, "button");
            panel.Controls.Add(btnLang);
        }

        // ======================= 通用 UI 辅助 =======================
        private Button MakeButton(int x, int y, int w, int h, string locKey, string role, EventHandler onClick)
        {
            var b = new Button
            {
                Location = new Point(x, y),
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                TabStop = false,
                Font = new Font("Microsoft YaHei", 8.5F)
            };
            b.FlatAppearance.BorderSize = 1;
            if (onClick != null) b.Click += onClick;
            if (locKey != null) Loc.Bind(b, locKey);
            ThemeBind(b, role);
            return b;
        }

        private void ThemeBind(Control c, string role)
        {
            _themed.Add(Tuple.Create(c, role));
            ApplyThemeToControl(c, role);
        }

        private void ApplyThemeToControl(Control c, string role)
        {
            switch (role)
            {
                case "form":
                    c.BackColor = Theme.FormBg;
                    c.ForeColor = Theme.TextColor;
                    break;
                case "panel":
                    c.BackColor = Theme.PanelBg;
                    c.ForeColor = Theme.TextColor;
                    break;
                case "label":
                    c.BackColor = Color.Transparent;
                    c.ForeColor = Theme.TextColor;
                    break;
                case "dim":
                    c.BackColor = Color.Transparent;
                    c.ForeColor = Theme.DimText;
                    break;
                case "bright":
                    c.BackColor = Color.Transparent;
                    c.ForeColor = Theme.BrightText;
                    break;
                case "orange":
                    c.BackColor = Color.Transparent;
                    c.ForeColor = Theme.OrangeText;
                    break;
                case "yellow":
                    c.BackColor = Color.Transparent;
                    c.ForeColor = Theme.YellowText;
                    break;
                case "red":
                    c.BackColor = Color.Transparent;
                    c.ForeColor = Theme.RedText;
                    break;
                case "button":
                {
                    var b = c as Button;
                    if (b != null)
                    {
                        b.FlatStyle = FlatStyle.Flat;
                        b.BackColor = Theme.ControlBg;
                        b.ForeColor = Theme.TextColor;
                        b.FlatAppearance.BorderColor = Theme.BorderColor;
                    }
                    break;
                }
                case "accentYellow":
                {
                    var b = c as Button;
                    if (b != null)
                    {
                        b.FlatStyle = FlatStyle.Flat;
                        b.BackColor = Theme.AccentYellow;
                        b.ForeColor = Color.FromArgb(20, 20, 20);
                        b.FlatAppearance.BorderColor = Theme.AccentYellow;
                    }
                    break;
                }
                case "input":
                    c.BackColor = Theme.ControlBg;
                    c.ForeColor = Theme.TextColor;
                    break;
                case "combo":
                {
                    var cb = c as ComboBox;
                    if (cb != null)
                    {
                        cb.FlatStyle = FlatStyle.Flat;
                        cb.BackColor = Theme.ControlBg;
                        cb.ForeColor = Theme.TextColor;
                    }
                    break;
                }
                case "slider":
                    c.BackColor = Theme.PanelBg;
                    c.Invalidate();
                    break;
                // "toggle"（播放控制/顶部开关）由 UpdateTransportAppearance 统一处理
            }
        }
    }
}

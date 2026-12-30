using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Xml.Serialization;

namespace SoundBoardPro
{
    public partial class SoundBoardForm
    {
        private class PageRuntime
        {
            public string Name = "";
            public List<TrackItem> Slots = new List<TrackItem>();
        }

        private readonly List<PageRuntime> _pages = new List<PageRuntime>();
        private readonly List<TrackItem> _library = new List<TrackItem>();
        private int _currentPageIndex;
        private bool _suppressPageEvent;
        private string _configPath = "";

        private PageRuntime CurrentPage
        {
            get
            {
                return _currentPageIndex >= 0 && _currentPageIndex < _pages.Count
                    ? _pages[_currentPageIndex]
                    : null;
            }
        }

        // ======================= 初始化 =======================
        private void InitRuntimeState()
        {
            _configPath = Path.Combine(Application.StartupPath, "layout.xml");

            _activeToggles.Add("stereo");
            _activeToggles.Add("volnorm");
            _activeToggles.Add("instant");
            _activeToggles.Add("monitor");

            var devices = AudioEngine.GetOutputDevices();
            _cmbBroadcast.Items.Clear();
            _cmbMonitor.Items.Clear();
            foreach (var d in devices)
            {
                _cmbBroadcast.Items.Add(d);
                _cmbMonitor.Items.Add(d);
            }
            _cmbBroadcast.SelectedIndex = 0;
            _cmbMonitor.SelectedIndex = _cmbMonitor.Items.Count > 1 ? 1 : 0;

            _uiTimer.Interval = 100;
            _uiTimer.Tick += UiTimer_Tick;
            _fadeTimer.Interval = 30;
            _fadeTimer.Tick += FadeTimer_Tick;

            _engine.TrackEnded += Engine_TrackEnded;
            _engine.PlaybackFailed += Engine_PlaybackFailed;
        }

        private void StartTimers()
        {
            _uiTimer.Start();
        }

        private void CreateDefaultPages()
        {
            string[] names =
            {
                "Pre-Game-A", "Pre-Game-B", "Pre-Game-C", "Pre-Game-D", "Pre-Game-E", "Pre-Game-F",
                "America", "Mornings", "Weekend", "Other Schools", "Baseball Stuff", "Rain",
                "Extra-Innings-Late", "Fun-Stuff-Slow"
            };
            _pages.Clear();
            foreach (var n in names)
                _pages.Add(new PageRuntime { Name = n });
            _currentPageIndex = 0;
        }

        // ======================= 页面管理 =======================
        private void RefreshPageList()
        {
            _suppressPageEvent = true;
            _pageList.Items.Clear();
            foreach (var p in _pages)
                _pageList.Items.Add(p.Name);
            if (_currentPageIndex >= 0 && _currentPageIndex < _pageList.Items.Count)
                _pageList.SelectedIndex = _currentPageIndex;
            _suppressPageEvent = false;
        }

        private void PageList_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_suppressPageEvent) return;
            int idx = _pageList.SelectedIndex;
            if (idx >= 0 && idx < _pages.Count && idx != _currentPageIndex)
                SelectPage(idx);
        }

        private void SelectPage(int index)
        {
            if (index < 0 || index >= _pages.Count) return;
            _currentPageIndex = index;
            if (_pageList.SelectedIndex != index)
            {
                _suppressPageEvent = true;
                _pageList.SelectedIndex = index;
                _suppressPageEvent = false;
            }
            RefreshGrid();
            UpdateNowPlayingUi();
            UpdateStats();
            SyncStreamDeck();
        }

        private void AddPageDialog()
        {
            string title = Loc.Lang == "zh" ? "新页面名称" : "New page name";
            using (var dlg = new InputDialog(title, "Page " + (_pages.Count + 1)))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string name = dlg.InputText.Trim();
                if (name.Length == 0) name = "Page " + (_pages.Count + 1);
                _pages.Add(new PageRuntime { Name = name });
                _currentPageIndex = _pages.Count - 1;
                RefreshPageList();
                SelectPage(_currentPageIndex);
                AddLog("Page added: " + name);
            }
        }

        private void ClearCurrentPage()
        {
            if (MessageBox.Show(this, Loc.T("msg.confirmClear"), Loc.T("app.title"),
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                return;
            StopAll();
            var page = CurrentPage;
            if (page != null) page.Slots.Clear();
            RefreshGrid();
            UpdateStats();
            UpdateNowPlayingUi();
            SyncStreamDeck();
        }

        // ======================= 网格 / 音轨操作 =======================
        private TrackItem GetOrCreateTrack(string path)
        {
            foreach (var t in _library)
            {
                if (string.Equals(t.FilePath, path, StringComparison.OrdinalIgnoreCase))
                    return t;
            }
            if (!File.Exists(path)) return null;
            var item = TrackItem.FromFile(path, _engine);
            _library.Add(item);
            return item;
        }

        private void RefreshGrid()
        {
            foreach (var tile in _tiles)
            {
                _tilePanel.Controls.Remove(tile);
                tile.Dispose();
            }
            _tiles.Clear();

            var page = CurrentPage;
            if (page == null) return;

            int slotCount = page.Slots.Count;
            int rows = Math.Max(4, (slotCount + 5) / 6);
            int totalSlots = Math.Max(24, rows * 6);

            for (int i = 0; i < totalSlots; i++)
            {
                TrackItem track = i < slotCount ? page.Slots[i] : null;
                var tile = new TrackTile
                {
                    SlotIndex = i,
                    Track = track,
                    Location = new Point(4 + (i % 6) * 209, 3 + (i / 6) * 146),
                    Size = new Size(204, 142)
                };
                tile.MouseDown += Tile_MouseDown;
                _tiles.Add(tile);
                _tilePanel.Controls.Add(tile);
            }
            RefreshTileStates();
        }

        private void Tile_MouseDown(object sender, MouseEventArgs e)
        {
            var tile = sender as TrackTile;
            if (tile == null) return;
            if (e.Button == MouseButtons.Left)
            {
                PlaySlot(tile.SlotIndex);
            }
            else if (e.Button == MouseButtons.Right)
            {
                _ctxTile = tile;
                _tileMenu.Show(tile, e.Location);
            }
        }

        private void RemoveTileTrack(TrackTile tile)
        {
            if (tile == null) return;
            var page = CurrentPage;
            if (page == null || tile.SlotIndex < 0 || tile.SlotIndex >= page.Slots.Count) return;
            if (page.Slots[tile.SlotIndex] == _currentTrack) StopAll();
            page.Slots[tile.SlotIndex] = null;
            RefreshGrid();
            UpdateStats();
            UpdateNowPlayingUi();
            SyncStreamDeck();
        }

        private void AddTrackToCurrentPage(TrackItem track)
        {
            var page = CurrentPage;
            if (page == null || track == null) return;
            int slot = page.Slots.IndexOf(null);
            if (slot < 0)
            {
                page.Slots.Add(track);
            }
            else
            {
                page.Slots[slot] = track;
            }
            RefreshGrid();
            UpdateStats();
            UpdateNowPlayingUi();
            SyncStreamDeck();
        }

        private void AddFilesToCurrentPage(string[] files)
        {
            var page = CurrentPage;
            if (page == null) return;
            int added = 0;
            var skipped = new List<string>();
            foreach (var f in files)
            {
                if (!File.Exists(f)) continue;
                if (!AudioEngine.IsSupportedFile(f))
                {
                    skipped.Add(Path.GetFileName(f));
                    continue;
                }
                var track = GetOrCreateTrack(f);
                if (track == null) continue;
                int slot = page.Slots.IndexOf(null);
                if (slot < 0) page.Slots.Add(track);
                else page.Slots[slot] = track;
                added++;
            }
            if (added > 0)
            {
                AddLog("Added " + added + " file(s)");
                RefreshGrid();
                UpdateStats();
                UpdateNowPlayingUi();
                SyncStreamDeck();
                RefreshSearchRows();
            }
            if (skipped.Count > 0)
            {
                AddLog("Skipped unsupported file(s): " + string.Join(", ", skipped));
                MessageBox.Show(this, string.Format(Loc.T("msg.unsupportedFormat"), string.Join("\r\n", skipped)),
                    Loc.T("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void OpenFolderDialog()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = Loc.Lang == "zh"
                    ? "选择包含音频文件的文件夹"
                    : "Select folder containing audio files";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                var files = new List<string>();
                try
                {
                    foreach (var f in Directory.GetFiles(dlg.SelectedPath))
                    {
                        if (AudioEngine.IsSupportedFile(f))
                            files.Add(f);
                    }
                }
                catch (Exception ex)
                {
                    AddLog("Scan failed: " + ex.Message);
                }

                files.Sort(StringComparer.OrdinalIgnoreCase);
                if (files.Count == 0)
                {
                    MessageBox.Show(this, Loc.T("msg.noAudio"), Loc.T("app.title"),
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                AddFilesToCurrentPage(files.ToArray());
            }
        }

        private void AddFilesDialog()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Filter = "Audio Files|*.wav;*.mp3;*.flac;*.m4a;*.aac;*.wma;*.aiff;*.aif;*.ogg|All Files|*.*";
                dlg.Multiselect = true;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                AddFilesToCurrentPage(dlg.FileNames);
            }
        }

        // ======================= 右侧搜索列表 =======================
        private void RefreshSearchRows()
        {
            _searchRows.SuspendLayout();
            while (_searchRows.Controls.Count > 0)
            {
                var c = _searchRows.Controls[0];
                _searchRows.Controls.RemoveAt(0);
                c.Dispose();
            }

            string filter = _searchBox.Text.Trim();
            foreach (var track in _library)
            {
                if (filter.Length > 0 &&
                    track.DisplayName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                var row = new Panel
                {
                    Size = new Size(386, 26),
                    BackColor = Theme.PanelBg,
                    Margin = new Padding(0, 0, 0, 2)
                };

                var rowFont = new Font("Microsoft YaHei", 8F);
                var lbl = new Label
                {
                    Location = new Point(2, 4),
                    Size = new Size(256, 18),
                    Text = UiText.Ellipsize(track.DisplayName, rowFont, 252),
                    ForeColor = Theme.TextColor,
                    BackColor = Color.Transparent,
                    Font = rowFont
                };

                var btnCue = new Button
                {
                    Location = new Point(262, 2),
                    Size = new Size(56, 22),
                    Text = Loc.T("row.cue"),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Theme.ControlBg,
                    ForeColor = Theme.TextColor,
                    TabStop = false,
                    Font = new Font("Microsoft YaHei", 7.5F)
                };
                btnCue.FlatAppearance.BorderColor = Theme.BorderColor;

                var btnAdd = new Button
                {
                    Location = new Point(322, 2),
                    Size = new Size(60, 22),
                    Text = Loc.T("row.add"),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Theme.ControlBg,
                    ForeColor = Theme.TextColor,
                    TabStop = false,
                    Font = new Font("Microsoft YaHei", 7.5F)
                };
                btnAdd.FlatAppearance.BorderColor = Theme.BorderColor;

                TrackItem t = track;
                btnCue.Click += (s, e) => CuePreview(t);
                btnAdd.Click += (s, e) => AddTrackToCurrentPage(t);

                row.Controls.AddRange(new Control[] { lbl, btnCue, btnAdd });
                _searchRows.Controls.Add(row);
            }
            _searchRows.ResumeLayout();
        }

        private void CuePreview(TrackItem track)
        {
            int slot = CurrentPage != null ? CurrentPage.Slots.IndexOf(track) : -1;
            PlayTrack(track, slot, false);
        }

        private void FocusSearch()
        {
            _tabs.SelectedTab = _tabSearch;
            _searchBox.Focus();
            _searchBox.SelectAll();
            UpdateSearchHint();
        }

        private void UpdateSearchHint()
        {
            _searchHint.Visible = _searchBox.Text.Length == 0 && !_searchBox.Focused;
        }

        // ======================= 主题 / 语言 =======================
        private void SetLanguage(string lang)
        {
            Loc.Lang = lang;
            ApplyLanguageAndTheme();
        }

        private void SetTheme(bool dark)
        {
            Theme.IsDark = dark;
            ApplyLanguageAndTheme();
        }

        private void ApplyLanguageAndTheme()
        {
            Loc.Apply();
            _miLangZh.Checked = Loc.Lang == "zh";
            _miLangEn.Checked = Loc.Lang == "en";
            _miDark.Checked = Theme.IsDark;
            _miLight.Checked = !Theme.IsDark;

            ApplyTheme();
            RefreshPageList();
            SelectPage(_currentPageIndex);
            RefreshSearchRows();
            UpdateTransportAppearance();
            UpdateStats();
            UpdateNowPlayingUi();
            if (_streamDeck != null && !_streamDeck.IsDisposed)
            {
                _streamDeck.ApplyLanguage();
                _streamDeck.ApplyTheme();
                SyncStreamDeck();
            }
        }

        private void ApplyTheme()
        {
            BackColor = Theme.FormBg;
            ForeColor = Theme.TextColor;

            foreach (var t in _themed)
                ApplyThemeToControl(t.Item1, t.Item2);

            _menu.BackColor = Theme.PanelBg;
            _menu.ForeColor = Theme.TextColor;
            _menu.Renderer = new ToolStripProfessionalRenderer(new ThemeColorTable());
            StyleMenuItems(_menu.Items);

            _tabs.BackColor = Theme.PanelBg;
            _tabs.ForeColor = Theme.TextColor;
            foreach (TabPage tp in _tabs.TabPages)
            {
                tp.BackColor = Theme.PanelBg;
                tp.ForeColor = Theme.TextColor;
            }
            _searchRows.BackColor = Theme.PanelBg;
            _tilePanel.BackColor = Theme.FormBg;

            UpdateTransportAppearance();
            RefreshSearchRows();
            _waveform.Invalidate();
            _meter.Invalidate();

            if (_streamDeck != null && !_streamDeck.IsDisposed)
                _streamDeck.ApplyTheme();
        }

        private void StyleMenuItems(ToolStripItemCollection items)
        {
            foreach (ToolStripItem item in items)
            {
                item.ForeColor = Theme.TextColor;
                var dd = item as ToolStripDropDownItem;
                if (dd != null)
                {
                    dd.DropDown.BackColor = Theme.PanelBg;
                    dd.DropDown.ForeColor = Theme.TextColor;
                    StyleMenuItems(dd.DropDownItems);
                }
            }
        }

        // ======================= 布局保存 / 加载 =======================
        private bool LoadLayoutInternal(bool silent)
        {
            try
            {
                if (!File.Exists(_configPath)) return false;
                var ser = new XmlSerializer(typeof(LayoutData));
                LayoutData data;
                using (var fs = new FileStream(_configPath, FileMode.Open, FileAccess.Read))
                    data = (LayoutData)ser.Deserialize(fs);

                if (data == null || data.Pages == null || data.Pages.Count == 0) return false;

                Loc.Lang = data.Language == "en" ? "en" : "zh";
                Theme.IsDark = data.DarkTheme;
                _bass = ClampEqValue(data.EqBass);
                _mid = ClampEqValue(data.EqMid);
                _treble = ClampEqValue(data.EqTreble);
                _eqEnabled = data.EqEnabled;
                _engine.SetEq(_bass, _mid, _treble, _eqEnabled);

                _pages.Clear();
                _library.Clear();
                foreach (var pd in data.Pages)
                {
                    var pr = new PageRuntime { Name = string.IsNullOrEmpty(pd.Name) ? "Page" : pd.Name };
                    if (pd.Slots != null)
                    {
                        foreach (var f in pd.Slots)
                            pr.Slots.Add(string.IsNullOrEmpty(f) ? null : GetOrCreateTrack(f));
                    }
                    _pages.Add(pr);
                }
                _currentPageIndex = data.SelectedPage < 0 || data.SelectedPage >= _pages.Count
                    ? 0
                    : data.SelectedPage;

                if (!silent)
                {
                    AddLog("Layout loaded: " + _configPath);
                    ApplyLanguageAndTheme();
                }
                return true;
            }
            catch (Exception ex)
            {
                AddLog("Load layout failed: " + ex.Message);
                return false;
            }
        }

        private void SaveLayoutInternal(bool silent)
        {
            try
            {
                var data = new LayoutData
                {
                    Language = Loc.Lang,
                    DarkTheme = Theme.IsDark,
                    SelectedPage = _currentPageIndex,
                    EqBass = _bass,
                    EqMid = _mid,
                    EqTreble = _treble,
                    EqEnabled = _eqEnabled,
                    Pages = new List<PageData>()
                };
                foreach (var p in _pages)
                {
                    var pd = new PageData { Name = p.Name };
                    foreach (var t in p.Slots)
                        pd.Slots.Add(t == null ? "" : t.FilePath);
                    data.Pages.Add(pd);
                }
                var ser = new XmlSerializer(typeof(LayoutData));
                using (var fs = new FileStream(_configPath, FileMode.Create, FileAccess.Write))
                    ser.Serialize(fs, data);
                if (!silent) AddLog("Layout saved: " + _configPath);
            }
            catch (Exception ex)
            {
                AddLog("Save layout failed: " + ex.Message);
            }
        }

        // ======================= 状态显示 =======================
        private void UpdateTimersDisplay(int lenMs, int posMs)
        {
            if (lenMs < 0) lenMs = 0;
            if (posMs < 0) posMs = 0;
            if (lenMs > 0 && posMs > lenMs) posMs = lenMs;
            _lblTotal.Text = TrackItem.FormatTime(lenMs);
            _lblElapsed.Text = TrackItem.FormatTime(posMs);
            _lblRemaining.Text = TrackItem.FormatTime(lenMs - posMs);
        }

        private static int ClampEqValue(int value)
        {
            if (value < 0) return 0;
            if (value > 1000) return 1000;
            return value;
        }

        private static string FormatLong(int ms)
        {
            if (ms < 0) ms = 0;
            int totalSec = ms / 1000;
            int h = totalSec / 3600;
            int m = (totalSec % 3600) / 60;
            int s = totalSec % 60;
            return h.ToString("00") + ":" + m.ToString("00") + ":" + s.ToString("00");
        }

        private void UpdateStats()
        {
            var page = CurrentPage;
            int count = 0;
            int dur = 0;
            if (page != null)
            {
                foreach (var t in page.Slots)
                {
                    if (t == null) continue;
                    count++;
                    dur += t.DurationMs;
                }
            }
            string stats = string.Format(Loc.T("stats.fmt"), count, FormatLong(dur));
            _lblStats.Text = UiText.Ellipsize(stats, _lblStats.Font, _lblStats.Width - 4);
        }

        private void UpdateNowPlayingUi()
        {
            string nowText = _currentTrack != null
                ? _currentTrack.DisplayName
                : Loc.T("now.none");
            _lblNowTitle.Text = UiText.Ellipsize(nowText, _lblNowTitle.Font, _lblNowTitle.Width - 4);

            TrackItem nextTrack = null;
            var page = CurrentPage;
            if (page != null)
            {
                int ns = FindNextSlot(false, true);
                if (ns >= 0 && ns < page.Slots.Count)
                    nextTrack = page.Slots[ns];
                if (nextTrack == null && _currentSlot < 0)
                {
                    for (int i = 0; i < page.Slots.Count; i++)
                    {
                        if (page.Slots[i] != null) { nextTrack = page.Slots[i]; break; }
                    }
                }
            }
            string nextText = nextTrack != null ? nextTrack.DisplayName : Loc.T("now.none");
            _lblNextTitle.Text = UiText.Ellipsize(nextText, _lblNextTitle.Font, _lblNextTitle.Width - 4);

            int totalDur = 0;
            if (page != null)
            {
                foreach (var t in page.Slots)
                {
                    if (t != null) totalDur += t.DurationMs;
                }
            }
            string playlistText = string.Format(Loc.T("playlist.fmt"), FormatLong(totalDur));
            _lblPlaylist.Text = UiText.Ellipsize(playlistText, _lblPlaylist.Font, _lblPlaylist.Width - 4);

            if (_currentTrack == null)
            {
                UpdateTimersDisplay(0, 0);
                _waveform.Active = false;
                _waveform.Progress = 0;
                _waveform.Invalidate();
            }
        }

        private void AddLog(string msg)
        {
            _log.Add(DateTime.Now.ToString("HH:mm:ss") + "  " + msg);
            if (_log.Count > 800)
                _log.RemoveRange(0, 200);
        }

        // ======================= 对话框 =======================
        private void ShowDevices()
        {
            var devices = AudioEngine.GetOutputDevices();
            string text = Loc.T("msg.devicesText") + "\r\n" + string.Join("\r\n", devices);
            MessageBox.Show(this, text, Loc.T("msg.devicesTitle"),
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void GenerateTestTone()
        {
            string dir = Path.Combine(Application.StartupPath, "samples");
            string path = TestToneGenerator.CreateTestWav(dir);
            var track = GetOrCreateTrack(path);
            if (track == null) return;
            AddTrackToCurrentPage(track);
            RefreshSearchRows();
            AddLog("Test tone generated: " + path);
            MessageBox.Show(this, Loc.T("msg.toneDone"), Loc.T("app.title"),
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ShowLogDialog()
        {
            using (var f = new Form())
            {
                f.Text = Loc.T("log.title");
                AppIcon.Apply(f);
                f.Size = new Size(760, 480);
                f.StartPosition = FormStartPosition.CenterParent;
                f.BackColor = Theme.FormBg;
                f.ForeColor = Theme.TextColor;
                var tb = new TextBox
                {
                    Multiline = true,
                    ReadOnly = true,
                    ScrollBars = ScrollBars.Both,
                    Dock = DockStyle.Fill,
                    BackColor = Theme.ControlBg,
                    ForeColor = Theme.TextColor,
                    Font = new Font("Consolas", 9F)
                };
                var lines = new List<string>();
                lines.AddRange(_log);
                lines.AddRange(_engine.ErrorLog);
                if (lines.Count == 0) lines.Add("(empty)");
                tb.Text = string.Join("\r\n", lines);
                f.Controls.Add(tb);
                f.ShowDialog(this);
            }
        }

        private void ShowAbout()
        {
            MessageBox.Show(this, Loc.T("msg.aboutText"), Loc.T("msg.aboutTitle"),
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ======================= Stream Deck =======================
        private void OpenStreamDeck()
        {
            if (_streamDeck == null || _streamDeck.IsDisposed)
            {
                _streamDeck = new StreamDeckForm(slot => PlaySlot(slot));
                _streamDeck.StartPosition = FormStartPosition.Manual;
                _streamDeck.Location = new Point(Left + 20, Bottom - _streamDeck.Height - 90);
                _streamDeck.FormClosed += (s, e) => { _streamDeck = null; };
                _streamDeck.Show(this);
                SyncStreamDeck();
            }
            else
            {
                _streamDeck.Show();
                _streamDeck.BringToFront();
            }
        }

        private void SyncStreamDeck()
        {
            if (_streamDeck == null || _streamDeck.IsDisposed) return;
            var page = CurrentPage;
            var slots = new List<TrackItem>();
            if (page != null) slots.AddRange(page.Slots);
            _streamDeck.SetPageInfo(slots, page != null ? page.Name : "");
            _streamDeck.SetPlayingSlot(_isPlaying ? _currentSlot : -1);
        }

        private void SyncStreamDeckPlaying()
        {
            if (_streamDeck != null && !_streamDeck.IsDisposed)
                _streamDeck.SetPlayingSlot(_isPlaying ? _currentSlot : -1);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            var ac = ActiveControl;
            bool editing = ac is TextBoxBase || ac is ComboBox;

            if (keyData == Keys.Escape)
            {
                StopAll();
                return true;
            }
            if (keyData == Keys.Space && !editing)
            {
                TogglePause();
                return true;
            }
            if (keyData == (Keys.Control | Keys.O))
            {
                OpenFolderDialog();
                return true;
            }
            if (keyData == (Keys.Control | Keys.L))
            {
                SetLanguage(Loc.Lang == "zh" ? "en" : "zh");
                return true;
            }
            if (keyData == (Keys.Control | Keys.S))
            {
                SaveLayoutInternal(false);
                return true;
            }
            if (keyData >= Keys.F1 && keyData <= Keys.F12)
            {
                int slot = (int)keyData - (int)Keys.F1;
                PlaySlot(slot);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _uiTimer.Stop();
            _fadeTimer.Stop();
            _fades.Clear();
            _engine.CloseAll();
            SaveLayoutInternal(true);
            base.OnFormClosing(e);
        }
    }
}

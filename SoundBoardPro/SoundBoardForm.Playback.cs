using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SoundBoardPro
{
    public partial class SoundBoardForm
    {
        private class FadeChannel
        {
            public string Alias = "";
            public int FromVol;
            public int ToVol;
            public int ElapsedMs;
            public int DurationMs;
            public bool StopAtEnd;
        }

        private TrackItem _currentTrack;
        private int _currentSlot = -1;
        private string _currentAlias = "";
        private bool _isPlaying;
        private bool _isPaused;
        private double _meterLevel;

        private int _masterVolume = 800;
        private int _bass = EqProcessor.CenterValue;
        private int _mid = EqProcessor.CenterValue;
        private int _treble = EqProcessor.CenterValue;
        private bool _eqEnabled = true;

        private readonly List<FadeChannel> _fades = new List<FadeChannel>();
        private readonly Random _rng = new Random();

        // ======================= 按钮分发 =======================
        private void OnButtonClick(string key)
        {
            switch (key)
            {
                case "cue": CueTrack(); break;
                case "fadein": StartFadeIn(); break;
                case "fadeout": StartFadeOut(); break;
                case "crossfade": CrossFade(); break;
                case "eq": OpenEqualizer(); break;
                case "next": PlayNext(); break;
                case "pause": TogglePause(); break;
                case "reset": ResetPage(); break;
                case "stop": StopAll(); break;
                case "search": FocusSearch(); break;
                case "multi":
                case "loop":
                case "autofade":
                case "rapid":
                case "shuffle":
                case "talk":
                case "playlist":
                case "duck":
                case "stereo":
                case "volnorm":
                case "instant":
                case "monitor":
                    ToggleFlag(key);
                    break;
            }
        }

        private void ToggleFlag(string key)
        {
            if (_activeToggles.Contains(key))
                _activeToggles.Remove(key);
            else
                _activeToggles.Add(key);

            if (key == "talk" || key == "duck")
                _engine.SetAllVolumes(EffectiveVolume());

            UpdateTransportAppearance();
            UpdateNowPlayingUi();
        }

        private int EffectiveVolume()
        {
            double v = _masterVolume;
            if (_activeToggles.Contains("talk")) v *= 0.25;
            if (_activeToggles.Contains("duck")) v *= 0.5;
            if (v < 0) v = 0;
            if (v > 1000) v = 1000;
            return (int)v;
        }

        private void OnMasterVolumeChanged()
        {
            _masterVolume = _masterBar.Value;
            _lblVolPct.Text = (_masterVolume / 10) + " %";
            _lblBottomPct.Text = (_masterVolume / 10) + "%";
            _engine.SetAllVolumes(EffectiveVolume());
        }

        private void UpdateTransportAppearance()
        {
            foreach (var kv in _transportButtons)
            {
                Button b = kv.Value;
                string k = kv.Key;
                bool active = _activeToggles.Contains(k);

                b.FlatStyle = FlatStyle.Flat;
                b.BackColor = Theme.ControlBg;
                b.ForeColor = Theme.TextColor;
                b.FlatAppearance.BorderColor = Theme.BorderColor;

                if (k == "stop")
                {
                    b.BackColor = Theme.AccentRed;
                    b.ForeColor = Color.White;
                    b.FlatAppearance.BorderColor = Theme.AccentRed;
                }
                else if (k == "pause")
                {
                    b.BackColor = Theme.AccentYellow;
                    b.ForeColor = Color.FromArgb(20, 20, 20);
                    b.FlatAppearance.BorderColor = Theme.AccentYellow;
                }
                else if (active)
                {
                    if (k == "talk")
                    {
                        b.BackColor = Theme.AccentRed;
                        b.ForeColor = Color.White;
                        b.FlatAppearance.BorderColor = Theme.AccentRed;
                    }
                    else if (k == "duck")
                    {
                        b.BackColor = Theme.AccentYellow;
                        b.ForeColor = Color.FromArgb(20, 20, 20);
                        b.FlatAppearance.BorderColor = Theme.AccentYellow;
                    }
                    else
                    {
                        b.BackColor = Theme.AccentGreen;
                        b.ForeColor = Color.White;
                        b.FlatAppearance.BorderColor = Theme.AccentGreen;
                    }
                }
            }

            foreach (var kv in _topButtons)
            {
                Button b = kv.Value;
                bool active = _activeToggles.Contains(kv.Key);
                b.FlatStyle = FlatStyle.Flat;
                if (active)
                {
                    b.BackColor = Theme.AccentGreen;
                    b.ForeColor = Color.White;
                    b.FlatAppearance.BorderColor = Theme.AccentGreen;
                }
                else
                {
                    b.BackColor = Theme.ControlBg;
                    b.ForeColor = Theme.TextColor;
                    b.FlatAppearance.BorderColor = Theme.BorderColor;
                }
            }
        }

        // ======================= 播放控制 =======================
        private void PlaySlot(int slot)
        {
            var page = CurrentPage;
            if (page == null || slot < 0 || slot >= page.Slots.Count) return;
            var track = page.Slots[slot];
            if (track == null) return;
            PlayTrack(track, slot, false);
        }

        private void PlayTrack(TrackItem track, int slot, bool keepOld)
        {
            if (track == null) return;
            if (!System.IO.File.Exists(track.FilePath))
            {
                NotifyPlayFailure(track, Loc.Lang == "zh" ? "文件不存在" : "File not found");
                return;
            }

            bool multi = keepOld || _activeToggles.Contains("multi") || _activeToggles.Contains("rapid");
            if (!multi && _currentAlias != "")
            {
                RemoveFadesFor(_currentAlias);
                _engine.Stop(_currentAlias);
                _engine.Close(_currentAlias);
            }

            string alias = "trk" + track.Id;
            if (!_engine.Open(alias, track.FilePath))
            {
                NotifyPlayFailure(track, _engine.ErrorLog.Count > 0
                    ? _engine.ErrorLog[_engine.ErrorLog.Count - 1]
                    : "Cannot open");
                return;
            }

            _engine.SetVolume(alias, keepOld ? 0 : EffectiveVolume());
            if (!_engine.PlayFromStart(alias))
            {
                NotifyPlayFailure(track, "Play failed");
                return;
            }

            _currentTrack = track;
            _currentSlot = slot;
            _currentAlias = alias;
            _isPlaying = true;
            _isPaused = false;

            UpdateNowPlayingUi();
            RefreshTileStates();
            SyncStreamDeckPlaying();
        }

        private void NotifyPlayFailure(TrackItem track, string detail)
        {
            string name = track != null ? track.DisplayName : "?";
            AddLog("Cannot play: " + (track != null ? track.FilePath : "?") + " (" + detail + ")");
            MessageBox.Show(this, string.Format(Loc.T("msg.playFailed"), name, detail),
                Loc.T("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        // ======================= 引擎事件（异步打开 / 播放结束 / 失败） =======================
        private void Engine_TrackEnded(string alias)
        {
            if (IsDisposed) return;
            if (IsHandleCreated && InvokeRequired)
            {
                try { BeginInvoke(new Action<string>(Engine_TrackEnded), alias); } catch { }
                return;
            }
            if (!IsHandleCreated) return;
            Engine_TrackEndedOnUi(alias);
        }

        private void Engine_TrackEndedOnUi(string alias)
        {
            if (alias != _currentAlias || _currentTrack == null) return;
            if (!_isPlaying) return;
            if (_fades.Count > 0) return;

            if (_activeToggles.Contains("loop"))
            {
                _engine.PlayFromStart(_currentAlias);
                _engine.SetVolume(_currentAlias, EffectiveVolume());
                return;
            }
            if (_activeToggles.Contains("playlist") || _activeToggles.Contains("autofade"))
            {
                int next = FindNextSlot(true, false);
                if (next >= 0) PlaySlot(next);
                else StopAll();
                return;
            }

            _isPlaying = false;
            _isPaused = false;
            int len = _currentTrack.DurationMs;
            if (len <= 0)
            {
                len = _engine.GetLengthMs(_currentAlias);
                if (len > 0) _currentTrack.DurationMs = len;
            }
            _waveform.Active = false;
            _waveform.Progress = 1;
            _waveform.Invalidate();
            _lblTotal.Text = TrackItem.FormatTime(len);
            _lblElapsed.Text = TrackItem.FormatTime(len);
            _lblRemaining.Text = "00:00";
            UpdateNowPlayingUi();
            RefreshTileStates();
            SyncStreamDeckPlaying();
        }

        private void Engine_PlaybackFailed(string alias, string message)
        {
            if (IsDisposed) return;
            if (IsHandleCreated && InvokeRequired)
            {
                try { BeginInvoke(new Action<string, string>(Engine_PlaybackFailed), alias, message); } catch { }
                return;
            }
            if (!IsHandleCreated) return;

            AddLog("Playback failed [" + alias + "]: " + message);
            if (alias != _currentAlias) return;

            string name = _currentTrack != null ? _currentTrack.DisplayName : alias;
            _fades.RemoveAll(f => f.Alias == alias);
            _currentAlias = "";
            _currentTrack = null;
            _currentSlot = -1;
            _isPlaying = false;
            _isPaused = false;
            _waveform.Active = false;
            _waveform.Invalidate();
            UpdateTimersDisplay(0, 0);
            UpdateNowPlayingUi();
            RefreshTileStates();
            SyncStreamDeck();
            MessageBox.Show(this, string.Format(Loc.T("msg.playFailed"), name, message),
                Loc.T("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void CueTrack()
        {
            if (_currentTrack == null)
            {
                var page = CurrentPage;
                if (page == null) return;
                for (int i = 0; i < page.Slots.Count; i++)
                {
                    if (page.Slots[i] != null)
                    {
                        _currentTrack = page.Slots[i];
                        _currentSlot = i;
                        break;
                    }
                }
                if (_currentTrack == null) return;
            }

            string alias = "trk" + _currentTrack.Id;
            if (!_engine.Open(alias, _currentTrack.FilePath))
            {
                AddLog("Cannot open: " + _currentTrack.FilePath);
                return;
            }
            _engine.SetVolume(alias, EffectiveVolume());
            _engine.Stop(alias);
            _currentAlias = alias;
            _isPlaying = false;
            _isPaused = false;
            UpdateNowPlayingUi();
            RefreshTileStates();
            SyncStreamDeckPlaying();
        }

        private void TogglePause()
        {
            if (_currentAlias == "" || !_isPlaying) return;
            if (_isPaused)
            {
                if (_engine.Resume(_currentAlias)) _isPaused = false;
            }
            else
            {
                if (_engine.Pause(_currentAlias)) _isPaused = true;
            }
            RefreshTileStates();
        }

        private void PlayNext()
        {
            int next = FindNextSlot(true, true);
            if (next >= 0) PlaySlot(next);
            else StopAll();
        }

        private void ResetPage()
        {
            StopAll();
            RefreshGrid();
            UpdateStats();
            UpdateNowPlayingUi();
            SyncStreamDeck();
        }

        private void StopAll()
        {
            _fades.Clear();
            _fadeTimer.Stop();
            _engine.CloseAll();
            _currentTrack = null;
            _currentSlot = -1;
            _currentAlias = "";
            _isPlaying = false;
            _isPaused = false;
            _meterLevel = 0;
            _meter.LevelL = 0;
            _meter.LevelR = 0;
            _meter.Invalidate();
            UpdateNowPlayingUi();
            RefreshTileStates();
            SyncStreamDeck();
            UpdateTimersDisplay(0, 0);
        }

        private int FindNextSlot(bool allowShuffle, bool wrap)
        {
            var page = CurrentPage;
            if (page == null) return -1;

            if (allowShuffle && _activeToggles.Contains("shuffle"))
            {
                var candidates = new List<int>();
                for (int i = 0; i < page.Slots.Count; i++)
                {
                    if (page.Slots[i] != null && i != _currentSlot)
                        candidates.Add(i);
                }
                if (candidates.Count > 0)
                    return candidates[_rng.Next(candidates.Count)];
                return -1;
            }

            for (int i = _currentSlot + 1; i < page.Slots.Count; i++)
            {
                if (page.Slots[i] != null) return i;
            }
            if (_currentSlot < 0)
            {
                for (int i = 0; i < page.Slots.Count; i++)
                {
                    if (page.Slots[i] != null) return i;
                }
            }
            if (wrap)
            {
                for (int i = 0; i < page.Slots.Count; i++)
                {
                    if (page.Slots[i] != null && i != _currentSlot) return i;
                }
            }
            return -1;
        }

        private void RefreshTileStates()
        {
            TrackItem next = null;
            var page = CurrentPage;
            if (page != null)
            {
                int ns = FindNextSlot(false, true);
                if (ns >= 0 && ns < page.Slots.Count)
                    next = page.Slots[ns];
            }

            foreach (var tile in _tiles)
            {
                if (tile.Track == null)
                    tile.State = TileState.Empty;
                else if (tile.Track == _currentTrack && _isPlaying)
                    tile.State = TileState.Playing;
                else if (next != null && tile.Track == next &&
                         !(tile.Track == _currentTrack && _isPlaying))
                    tile.State = TileState.Next;
                else
                    tile.State = TileState.Idle;
                tile.Invalidate();
            }
        }

        // ======================= 淡入 / 淡出 / 交叉淡化 =======================
        private void RemoveFadesFor(string alias)
        {
            _fades.RemoveAll(f => f.Alias == alias);
        }

        private void AddFade(string alias, int fromVol, int toVol, int durationMs, bool stopAtEnd)
        {
            RemoveFadesFor(alias);
            _fades.Add(new FadeChannel
            {
                Alias = alias,
                FromVol = fromVol,
                ToVol = toVol,
                DurationMs = durationMs,
                StopAtEnd = stopAtEnd
            });
            if (!_fadeTimer.Enabled) _fadeTimer.Start();
        }

        private void StartFadeIn()
        {
            if (_currentAlias == "" || !_isPlaying) return;
            _engine.SetVolume(_currentAlias, 0);
            AddFade(_currentAlias, 0, EffectiveVolume(), 600, false);
        }

        private void StartFadeOut()
        {
            if (_currentAlias == "") return;
            AddFade(_currentAlias, EffectiveVolume(), 0, 600, true);
        }

        private void CrossFade()
        {
            if (_currentAlias == "" || !_isPlaying)
            {
                PlayNext();
                return;
            }

            int nextSlot = FindNextSlot(true, true);
            if (nextSlot < 0)
            {
                StartFadeOut();
                return;
            }
            var nextTrack = CurrentPage.Slots[nextSlot];
            string oldAlias = _currentAlias;
            if (nextTrack == null) return;

            PlayTrack(nextTrack, nextSlot, true);
            if (_currentAlias == "" || _currentAlias == oldAlias)
                return;

            if (oldAlias != "")
                AddFade(oldAlias, EffectiveVolume(), 0, 600, true);
            AddFade(_currentAlias, 0, EffectiveVolume(), 600, false);
        }

        private void FadeTimer_Tick(object sender, EventArgs e)
        {
            if (_fades.Count == 0)
            {
                _fadeTimer.Stop();
                return;
            }

            for (int i = _fades.Count - 1; i >= 0; i--)
            {
                var f = _fades[i];
                f.ElapsedMs += 30;
                double t = f.DurationMs <= 0 ? 1.0 : Math.Min(1.0, (double)f.ElapsedMs / f.DurationMs);
                int vol = (int)(f.FromVol + (f.ToVol - f.FromVol) * t);
                _engine.SetVolume(f.Alias, vol);

                if (t >= 1.0)
                {
                    if (f.StopAtEnd)
                    {
                        _engine.Stop(f.Alias);
                        _engine.Close(f.Alias);
                        if (f.Alias == _currentAlias)
                        {
                            _isPlaying = false;
                            _isPaused = false;
                        }
                    }
                    _fades.RemoveAt(i);
                }
            }

            if (_fades.Count == 0)
            {
                _fadeTimer.Stop();
                if (!_isPlaying)
                {
                    _waveform.Active = false;
                    _waveform.Invalidate();
                }
                UpdateNowPlayingUi();
                RefreshTileStates();
                SyncStreamDeckPlaying();
            }
        }

        // ======================= 均衡器 =======================
        private void OpenEqualizer()
        {
            int oldBass = _bass;
            int oldMid = _mid;
            int oldTreble = _treble;
            bool oldEnabled = _eqEnabled;
            using (var dlg = new EqualizerDialog(oldBass, oldMid, oldTreble, oldEnabled,
                (b, m, t, en) => _engine.SetEq(b, m, t, en)))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _bass = dlg.BassValue;
                    _mid = dlg.MidValue;
                    _treble = dlg.TrebleValue;
                    _eqEnabled = dlg.EqEnabled;
                    _engine.SetEq(_bass, _mid, _treble, _eqEnabled);
                    AddLog("EQ enabled=" + _eqEnabled + " bass=" + _bass + " mid=" + _mid + " treble=" + _treble);
                }
                else
                {
                    _engine.SetEq(oldBass, oldMid, oldTreble, oldEnabled);
                }
            }
            UpdateTransportAppearance();
        }

        // ======================= 主定时器（计时 / 波形 / 电平） =======================
        private void UiTimer_Tick(object sender, EventArgs e)
        {
            if (_currentTrack != null && _currentAlias != "" && _isPlaying && !_isPaused)
            {
                int pos = _engine.GetPositionMs(_currentAlias);
                int len = _currentTrack.DurationMs;
                if (len <= 0)
                {
                    len = _engine.GetLengthMs(_currentAlias);
                    if (len > 0) _currentTrack.DurationMs = len;
                }
                if (len > 0 && pos > len) pos = len;
                UpdateTimersDisplay(len, pos);

                _waveform.Seed = _currentTrack.Id;
                _waveform.Progress = len > 0 ? Math.Min(1.0, (double)pos / len) : 0;
                _waveform.Active = true;
                _waveform.Invalidate();
            }

            // 电平表动画
            double target = (_isPlaying && !_isPaused)
                ? Math.Min(1.0, 0.15 + (_masterVolume / 1000.0) * 0.65)
                : 0.0;
            if (_activeToggles.Contains("talk")) target *= 0.3;
            _meterLevel = _meterLevel * 0.72 + target * 0.28;
            double jitter = target > 0.01 ? _rng.NextDouble() * 0.16 : 0;
            _meter.LevelL = Math.Min(1.0, _meterLevel + jitter * 0.5);
            _meter.LevelR = Math.Min(1.0, _meterLevel + (_rng.NextDouble() * 0.16 - 0.04));
            _meter.Invalidate();
        }
    }
}

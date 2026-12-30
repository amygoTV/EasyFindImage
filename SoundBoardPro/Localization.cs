using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace SoundBoardPro
{
    /// <summary>
    /// 中/英双语本地化。控件通过 Loc.Bind(...) 绑定 key，
    /// 切换语言时调用 Loc.Apply() 自动刷新已绑定控件的文本。
    /// </summary>
    public static class Loc
    {
        public static string Lang = "zh";

        /// <summary>程序版本号（与 csproj 的 Version 同步，例如 1.0.0）。</summary>
        public static readonly string Version = ResolveVersion();

        private static string ResolveVersion()
        {
            try
            {
                var v = typeof(Loc).Assembly.GetName().Version;
                if (v != null) return v.Major + "." + v.Minor + "." + Math.Max(0, v.Build);
            }
            catch
            {
                // 忽略版本读取失败
            }
            return "1.0.0";
        }

        private static readonly Dictionary<string, string[]> Map = new Dictionary<string, string[]>
        {
            { "app.title",            new[] { "SportsSoundsPro {version}", "SportsSoundsPro {version}" } },
            // 菜单
            { "menu.file",            new[] { "文件", "File" } },
            { "menu.file.openFolder", new[] { "打开文件夹", "Open Folder" } },
            { "menu.file.addFiles",   new[] { "添加音频文件", "Add Audio Files" } },
            { "menu.file.save",       new[] { "保存布局", "Save Layout" } },
            { "menu.file.load",       new[] { "加载布局", "Load Layout" } },
            { "menu.file.exit",       new[] { "退出", "Exit" } },
            { "menu.edit",            new[] { "编辑", "Edit" } },
            { "menu.edit.clearPage",  new[] { "清空当前页", "Clear Current Page" } },
            { "menu.edit.clearQueue", new[] { "清空播放队列", "Clear Queue" } },
            { "menu.setup",           new[] { "设置", "Setup" } },
            { "menu.setup.language",  new[] { "语言 / Language", "Language / 语言" } },
            { "menu.setup.langZh",    new[] { "中文", "中文" } },
            { "menu.setup.langEn",    new[] { "English", "English" } },
            { "menu.setup.devices",   new[] { "音频设备", "Audio Devices" } },
            { "menu.tools",           new[] { "工具", "Tools" } },
            { "menu.tools.streamDeck",new[] { "虚拟 Stream Deck", "Virtual Stream Deck" } },
            { "menu.tools.testTone",  new[] { "生成测试音", "Generate Test Tone" } },
            { "menu.themes",          new[] { "主题", "Themes" } },
            { "menu.themes.dark",     new[] { "深色主题", "Dark Theme" } },
            { "menu.themes.light",    new[] { "浅色主题", "Light Theme" } },
            { "menu.log",             new[] { "日志", "Log" } },
            { "menu.log.view",        new[] { "查看日志", "View Log" } },
            { "menu.help",            new[] { "帮助", "Help" } },
            { "menu.help.about",      new[] { "关于", "About" } },
            // 播放控制按钮
            { "tr.cue",        new[] { "Cue", "Cue" } },
            { "tr.multiPlay",  new[] { "多重播放", "Multi-Play" } },
            { "tr.fadeIn",     new[] { "淡入", "Fade In" } },
            { "tr.fadeOut",    new[] { "淡出", "Fade Out" } },
            { "tr.equalizer",  new[] { "均衡器", "Equalizer" } },
            { "tr.loop",       new[] { "循环", "Loop" } },
            { "tr.next",       new[] { "下一首", "Next" } },
            { "tr.autoFade",   new[] { "自动淡出", "Auto Fade" } },
            { "tr.crossFade",  new[] { "交叉淡化", "Cross Fade" } },
            { "tr.pause",      new[] { "暂停", "Pause" } },
            { "tr.rapidFire",  new[] { "连发", "Rapid Fire" } },
            { "tr.shuffle",    new[] { "随机", "Shuffle" } },
            { "tr.duck",       new[] { "闪避", "Duck" } },
            { "tr.resetPage",  new[] { "重置页", "Reset Page" } },
            { "tr.stop",       new[] { "停止", "Stop" } },
            { "tr.talk",       new[] { "话筒", "Talk" } },
            { "tr.playlist",   new[] { "播放列表", "Playlist" } },
            { "tr.search",     new[] { "搜索", "Search" } },
            // 计时器
            { "timer.broadcast", new[] { "播出 / Broadcast", "Broadcast" } },
            { "timer.total",     new[] { "总时长", "Total Time" } },
            { "timer.elapsed",   new[] { "已播放", "Elapsed" } },
            { "timer.remaining", new[] { "剩余", "Remaining" } },
            // 顶部开关
            { "top.stereo",      new[] { "立体声", "STEREO" } },
            { "top.volumeNorm",  new[] { "音量标准化", "VOLUME NORMALIZATION" } },
            { "top.instantPlay", new[] { "即时播放", "INSTANT PLAY" } },
            // 右侧标签页
            { "tab.search",  new[] { "搜索", "Search" } },
            { "tab.notes",   new[] { "备注", "Notes" } },
            { "tab.roster",  new[] { "名单", "Roster" } },
            { "tab.lineup",  new[] { "阵容", "Lineup" } },
            { "tab.hotkeys", new[] { "快捷键", "Hotkeys" } },
            { "search.hint", new[] { "输入关键字过滤音效...", "Type to filter sounds..." } },
            { "notes.text",  new[] { "在此记录比赛备注...\r\n\r\n支持多行文本。", "Match notes go here...\r\n\r\nMulti-line text supported." } },
            { "roster.text", new[] { "主队 / 客队名单...", "Home / Away roster..." } },
            { "lineup.text", new[] { "首发阵容...", "Starting lineup..." } },
            { "hotkeys.text",new[] { "快捷键说明：\r\nF1 ~ F12 触发当前页第 1~12 个音效\r\nSpace 暂停/继续\r\nEsc 停止所有\r\nCtrl+O 打开文件夹\r\nCtrl+L 切换语言", "Hotkeys:\r\nF1 ~ F12 trigger slots 1~12 on current page\r\nSpace Pause/Resume\r\nEsc Stop All\r\nCtrl+O Open Folder\r\nCtrl+L Toggle Language" } },
            { "row.cue", new[] { "Cue", "Cue" } },
            { "row.add", new[] { "添加", "Add" } },
            // 正在播放
            { "now.playing",   new[] { "正在播放", "Now Playing" } },
            { "now.next",      new[] { "下一首", "Next up" } },
            { "now.skip",      new[] { "跳过", "Skip" } },
            { "now.playlist",  new[] { "播放列表", "Playlist" } },
            { "now.customize", new[] { "自定义", "Customize" } },
            { "now.none",      new[] { "无", "(none)" } },
            // 左侧
            { "left.pages",     new[] { "页面", "Pages" } },
            { "left.addPage",   new[] { "添加页", "Add Page" } },
            { "left.streamDeck",new[] { "Stream Deck", "Stream Deck" } },
            // 底部
            { "bottom.monitorMode",    new[] { "监听模式", "Monitor Mode" } },
            { "bottom.broadcastDevice",new[] { "主输出设备", "Broadcast Device" } },
            { "bottom.monitorDevice",  new[] { "监听设备", "Monitor Device" } },
            { "bottom.sounds",         new[] { "音效", "Sounds" } },
            { "bottom.duration",       new[] { "时长", "Duration" } },
            { "bottom.volume",         new[] { "音量", "Volume" } },
            // 提示
            { "msg.noAudio",      new[] { "没有可播放的音频文件。", "No playable audio file." } },
            { "msg.aboutTitle",   new[] { "关于", "About" } },
            { "msg.aboutText",    new[] { "SportsSoundsPro {version}\r\n\r\n功能：多页音效面板、Stream Deck 虚拟控制器、播放队列、淡入淡出、循环、计时器、波形显示、3 段软件均衡器、双语界面。\r\n音频引擎：Windows Media Foundation 解码 + waveOut 输出 + 软件 DSP，零第三方依赖。\r\n支持格式：WAV / MP3 / FLAC / M4A / AAC / WMA / AIFF / OGG（取决于系统解码器）。", "SportsSoundsPro {version}\r\n\r\nFeatures: multi-page sound board, virtual Stream Deck, playlist queue, fade in/out, loop, timers, waveform, 3-band software equalizer, bilingual UI.\r\nAudio engine: Windows Media Foundation decode + waveOut output + software DSP, zero third-party dependencies.\r\nSupported formats: WAV / MP3 / FLAC / M4A / AAC / WMA / AIFF / OGG (depends on system codecs)." } },
            { "msg.playFailed",   new[] { "无法播放：{0}\r\n\r\n原因：{1}\r\n\r\n支持的格式：WAV / MP3 / FLAC / M4A / AAC / WMA / AIFF / OGG。\r\nAPE 等格式请先转换为 FLAC 或 WAV 后重试。", "Cannot play: {0}\r\n\r\nReason: {1}\r\n\r\nSupported formats: WAV / MP3 / FLAC / M4A / AAC / WMA / AIFF / OGG.\r\nFor APE or other formats, please convert to FLAC or WAV first." } },
            { "msg.unsupportedFormat", new[] { "以下文件格式不受支持，已跳过：\r\n{0}\r\n\r\n支持的格式：WAV / MP3 / FLAC / M4A / AAC / WMA / AIFF / OGG。\r\nAPE 等无损格式请先转换为 FLAC 或 WAV。", "The following file format(s) are not supported and were skipped:\r\n{0}\r\n\r\nSupported formats: WAV / MP3 / FLAC / M4A / AAC / WMA / AIFF / OGG.\r\nFor lossless formats such as APE, please convert to FLAC or WAV first." } },
            { "eq.enable",        new[] { "启用均衡器（实时生效）", "Enable Equalizer (live)" } },
            { "eq.preset",        new[] { "预设", "Preset" } },
            { "eq.presetCustom",  new[] { "自定义", "Custom" } },
            { "eq.presetFlat",    new[] { "平坦 (0 dB)", "Flat (0 dB)" } },
            { "eq.presetPop",     new[] { "流行", "Pop" } },
            { "eq.presetRock",    new[] { "摇滚", "Rock" } },
            { "eq.presetVocal",   new[] { "人声", "Vocal" } },
            { "eq.presetBass",    new[] { "低音增强", "Bass Boost" } },
            { "eq.presetTreble",  new[] { "高音增强", "Treble Boost" } },
            { "eq.bass",          new[] { "低音 (120 Hz)", "Bass (120 Hz)" } },
            { "eq.mid",           new[] { "中音 (1 kHz)", "Mid (1 kHz)" } },
            { "eq.treble",        new[] { "高音 (6 kHz)", "Treble (6 kHz)" } },
            { "eq.reset",         new[] { "重置", "Reset" } },
            { "eq.note",          new[] { "拖动滑块即可实时试听，调整会作用于所有正在播放的音轨。范围为 -12 dB ~ +12 dB，0 dB 为平直响应；增益过大时自动限幅防削波。", "Drag to audition in real time; changes apply to all playing tracks. Range -12 dB to +12 dB, 0 dB is flat. Output is soft-limited to avoid clipping." } },
            { "msg.confirmClear", new[] { "确定清空当前页的所有音效吗？", "Clear all sounds on the current page?" } },
            { "msg.confirmQueue", new[] { "确定清空播放队列吗？", "Clear the play queue?" } },
            { "msg.devicesTitle", new[] { "音频设备", "Audio Devices" } },
            { "msg.devicesText",  new[] { "可用输出设备：", "Available output devices:" } },
            { "msg.toneDone",     new[] { "已生成测试音并添加到当前页。", "Test tone generated and added to the current page." } },
            { "sd.title",         new[] { "虚拟 Stream Deck", "Virtual Stream Deck" } },
            { "sd.hint",          new[] { "点击按钮触发当前页对应槽位", "Click a button to trigger the slot on the current page" } },
            { "sd.page",          new[] { "当前页", "Page" } },
            { "dlg.ok",           new[] { "确定", "OK" } },
            { "dlg.cancel",       new[] { "取消", "Cancel" } },
            { "dlg.emptySlot",    new[] { "空槽位", "Empty slot" } },
            { "dlg.eqTitle",      new[] { "均衡器", "Equalizer" } },
            { "ctx.play",         new[] { "播放", "Play" } },
            { "ctx.remove",       new[] { "从当前页移除", "Remove from Page" } },
            { "ctx.stop",         new[] { "停止所有", "Stop All" } },
            { "log.title",        new[] { "运行日志", "Log" } },
            { "stats.fmt",        new[] { "音效: {0}  |  时长: {1}", "Sounds: {0}  |  Duration: {1}" } },
            { "playlist.fmt",     new[] { "播放列表: {0}", "Playlist: {0}" } },
        };

        private static readonly List<Tuple<Control, string>> ControlBindings = new List<Tuple<Control, string>>();
        private static readonly List<Tuple<ToolStripItem, string>> ItemBindings = new List<Tuple<ToolStripItem, string>>();
        private static readonly HashSet<Label> AutoFitLabels = new HashSet<Label>();

        public static string T(string key)
        {
            string[] arr;
            if (Map.TryGetValue(key, out arr))
            {
                string text = Lang == "zh" ? arr[0] : arr[1];
                if (text.IndexOf("{version}", StringComparison.Ordinal) >= 0)
                    text = text.Replace("{version}", Version);
                return text;
            }
            return key;
        }

        public static void Bind(Control control, string key)
        {
            ControlBindings.Add(Tuple.Create(control, key));
            control.Text = T(key);
            FitLabel(control, true);
        }

        public static void Bind(ToolStripItem item, string key)
        {
            ItemBindings.Add(Tuple.Create(item, key));
            item.Text = T(key);
        }

        public static void Apply()
        {
            foreach (var b in ControlBindings)
            {
                b.Item1.Text = T(b.Item2);
                FitLabel(b.Item1, false);
            }
            foreach (var b in ItemBindings)
                b.Item1.Text = T(b.Item2);
        }

        private static void FitLabel(Control control, bool isBind)
        {
            var label = control as Label;
            if (label == null) return;
            if (isBind)
            {
                if (!label.AutoSize) return;
                AutoFitLabels.Add(label);
            }
            else if (!AutoFitLabels.Contains(label))
            {
                return;
            }
            UiText.FitAutoSizeLabel(label, true);
        }

        public static void Toggle()
        {
            Lang = Lang == "zh" ? "en" : "zh";
        }
    }
}

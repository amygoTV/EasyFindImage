using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace SoundBoardPro
{
    /// <summary>
    /// 音频引擎：Media Foundation 解码为 PCM + winmm waveOut 输出 + 软件 DSP 均衡器。
    /// 每个音轨对应独立的播放会话（独立 waveOut 设备句柄），支持多轨同时播放、暂停/恢复、
    /// 独立音量、淡入淡出、自然结束通知与实时低音/中音/高音调节。零第三方依赖。
    /// </summary>
    public class AudioEngine
    {
        public static readonly string[] SupportedExtensions =
        {
            ".wav", ".mp3", ".flac", ".m4a", ".aac", ".wma", ".aiff", ".aif", ".ogg"
        };

        /// <summary>当前曲目播放到结尾时触发（参数为 alias，可能在工作线程触发）。</summary>
        public event Action<string> TrackEnded;

        /// <summary>异步打开 / 解码 / 播放失败时触发（alias, 错误信息，可能在工作线程触发）。</summary>
        public event Action<string, string> PlaybackFailed;

        public readonly List<string> ErrorLog = new List<string>();

        private readonly object _sync = new object();
        private readonly Dictionary<string, Voice> _voices = new Dictionary<string, Voice>();

        // 全局均衡器默认值（新音轨继承）
        private volatile int _eqBass = EqProcessor.CenterValue;
        private volatile int _eqMid = EqProcessor.CenterValue;
        private volatile int _eqTreble = EqProcessor.CenterValue;
        private volatile bool _eqEnabled = true;

        private class Voice
        {
            public string Alias = "";
            public string FilePath = "";
            public volatile int Volume = 1000;       // 0..1000
            public volatile int Bass = EqProcessor.CenterValue;
            public volatile int Mid = EqProcessor.CenterValue;
            public volatile int Treble = EqProcessor.CenterValue;
            public volatile bool EqEnabled = true;
            public volatile int State;               // 0=stopped, 1=playing, 2=paused
            public volatile int LengthMs;
            public PlaySession Session;
        }

        // ======================= 公开接口 =======================
        public static bool IsSupportedFile(string path)
        {
            string ext = Path.GetExtension(path);
            if (string.IsNullOrEmpty(ext)) return false;
            foreach (var e in SupportedExtensions)
            {
                if (string.Equals(e, ext, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private void LogError(string msg)
        {
            if (ErrorLog.Count < 2000) ErrorLog.Add(msg);
        }

        public bool IsOpen(string alias)
        {
            lock (_sync) return _voices.ContainsKey(alias);
        }

        public bool Open(string alias, string filePath)
        {
            if (!File.Exists(filePath))
            {
                LogError("File not found: " + filePath);
                return false;
            }

            PlaySession oldSession = null;
            lock (_sync)
            {
                Voice existing;
                if (_voices.TryGetValue(alias, out existing))
                {
                    oldSession = existing.Session;
                    existing.Session = null;
                    _voices.Remove(alias);
                }

                var v = new Voice
                {
                    Alias = alias,
                    FilePath = filePath,
                    Volume = 1000,
                    Bass = _eqBass,
                    Mid = _eqMid,
                    Treble = _eqTreble,
                    EqEnabled = _eqEnabled,
                    State = 0,
                    LengthMs = 0
                };
                _voices[alias] = v;
            }

            if (oldSession != null)
            {
                oldSession.RequestStop();
                oldSession.Join(150);
            }
            return true;
        }

        public void Close(string alias)
        {
            PlaySession session = null;
            lock (_sync)
            {
                Voice v;
                if (!_voices.TryGetValue(alias, out v)) return;
                session = v.Session;
                v.Session = null;
                v.State = 0;
                _voices.Remove(alias);
            }
            if (session != null)
            {
                session.RequestStop();
                session.Join(200);
            }
        }

        public void CloseAll()
        {
            List<string> aliases;
            lock (_sync) aliases = new List<string>(_voices.Keys);
            foreach (var a in aliases) Close(a);
        }

        public bool PlayFromStart(string alias)
        {
            Voice voice;
            PlaySession oldSession = null;
            PlaySession session;
            lock (_sync)
            {
                if (!_voices.TryGetValue(alias, out voice)) return false;
                oldSession = voice.Session;
                voice.Session = null;
                voice.State = 1;
                session = new PlaySession(this, voice);
                voice.Session = session;
            }
            if (oldSession != null) oldSession.RequestStop();
            session.Start();
            return true;
        }

        public void Stop(string alias)
        {
            PlaySession session = null;
            lock (_sync)
            {
                Voice v;
                if (!_voices.TryGetValue(alias, out v)) return;
                session = v.Session;
                v.Session = null;
                v.State = 0;
            }
            if (session != null)
            {
                session.RequestStop();
                session.Join(120);
            }
        }

        public bool Pause(string alias)
        {
            PlaySession session = null;
            lock (_sync)
            {
                Voice v;
                if (!_voices.TryGetValue(alias, out v)) return false;
                if (v.State != 1 || v.Session == null) return false;
                session = v.Session;
                v.State = 2;
            }
            session.Pause();
            return true;
        }

        public bool Resume(string alias)
        {
            PlaySession session = null;
            lock (_sync)
            {
                Voice v;
                if (!_voices.TryGetValue(alias, out v)) return false;
                if (v.State != 2 || v.Session == null) return false;
                session = v.Session;
                v.State = 1;
            }
            session.Resume();
            return true;
        }

        public void SetVolume(string alias, int volume)
        {
            if (volume < 0) volume = 0;
            if (volume > 1000) volume = 1000;
            lock (_sync)
            {
                Voice v;
                if (_voices.TryGetValue(alias, out v)) v.Volume = volume;
            }
        }

        public void SetAllVolumes(int volume)
        {
            if (volume < 0) volume = 0;
            if (volume > 1000) volume = 1000;
            lock (_sync)
            {
                foreach (var v in _voices.Values) v.Volume = volume;
            }
        }

        // ======================= 均衡器 =======================
        public void SetBass(string alias, int value)
        {
            value = ClampEq(value);
            lock (_sync)
            {
                Voice v;
                if (_voices.TryGetValue(alias, out v)) v.Bass = value;
            }
        }

        public void SetMid(string alias, int value)
        {
            value = ClampEq(value);
            lock (_sync)
            {
                Voice v;
                if (_voices.TryGetValue(alias, out v)) v.Mid = value;
            }
        }

        public void SetTreble(string alias, int value)
        {
            value = ClampEq(value);
            lock (_sync)
            {
                Voice v;
                if (_voices.TryGetValue(alias, out v)) v.Treble = value;
            }
        }

        /// <summary>设置全局均衡器并立即应用到所有已打开音轨（含正在播放的）。</summary>
        public void SetEq(int bass, int mid, int treble, bool enabled)
        {
            bass = ClampEq(bass);
            mid = ClampEq(mid);
            treble = ClampEq(treble);
            _eqBass = bass;
            _eqMid = mid;
            _eqTreble = treble;
            _eqEnabled = enabled;
            lock (_sync)
            {
                foreach (var v in _voices.Values)
                {
                    v.Bass = bass;
                    v.Mid = mid;
                    v.Treble = treble;
                    v.EqEnabled = enabled;
                }
            }
        }

        public void SetEqEnabled(bool enabled)
        {
            _eqEnabled = enabled;
            lock (_sync)
            {
                foreach (var v in _voices.Values) v.EqEnabled = enabled;
            }
        }

        private static int ClampEq(int value)
        {
            if (value < 0) return 0;
            if (value > 1000) return 1000;
            return value;
        }

        public string GetMode(string alias)
        {
            lock (_sync)
            {
                Voice v;
                if (!_voices.TryGetValue(alias, out v)) return "closed";
                if (v.State == 2) return "paused";
                if (v.State == 1) return "playing";
                return "stopped";
            }
        }

        public int GetLengthMs(string alias)
        {
            lock (_sync)
            {
                Voice v;
                if (!_voices.TryGetValue(alias, out v)) return 0;
                return v.LengthMs;
            }
        }

        public int GetPositionMs(string alias)
        {
            PlaySession session;
            lock (_sync)
            {
                Voice v;
                if (!_voices.TryGetValue(alias, out v) || v.Session == null) return 0;
                session = v.Session;
            }
            return session.GetPositionMs();
        }

        // ======================= 会话回调 =======================
        private void NotifySessionEnded(PlaySession session)
        {
            Action<string> handler = null;
            string alias = "";
            lock (_sync)
            {
                Voice v = session.Voice;
                Voice current;
                if (_voices.TryGetValue(v.Alias, out current) && ReferenceEquals(current, v) &&
                    ReferenceEquals(v.Session, session))
                {
                    v.Session = null;
                    v.State = 0;
                    alias = v.Alias;
                    handler = TrackEnded;
                }
            }
            if (handler != null)
            {
                try { handler(alias); } catch { }
            }
        }

        private void NotifySessionFailed(PlaySession session, string message)
        {
            Action<string, string> handler = null;
            string alias = "";
            lock (_sync)
            {
                Voice v = session.Voice;
                Voice current;
                if (_voices.TryGetValue(v.Alias, out current) && ReferenceEquals(current, v) &&
                    ReferenceEquals(v.Session, session))
                {
                    v.Session = null;
                    v.State = 0;
                    alias = v.Alias;
                    handler = PlaybackFailed;
                }
            }
            if (handler == null) return;
            LogError("Playback failed: " + session.Voice.FilePath + " (" + message + ")");
            try { handler(alias, message); } catch { }
        }

        // ======================= 时长探测 =======================
        /// <summary>探测音频时长：常见格式直接解析文件头，其余格式回退到 Media Foundation。</summary>
        public int ProbeDurationMs(string path)
        {
            try
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                int ms = 0;
                if (ext == ".wav") ms = ReadWavDurationMs(path);
                else if (ext == ".flac") ms = ReadFlacDurationMs(path);
                else if (ext == ".mp3") ms = ReadMp3DurationMs(path);
                else if (ext == ".m4a" || ext == ".aac" || ext == ".mp4") ms = ReadMp4DurationMs(path);
                else if (ext == ".aiff" || ext == ".aif") ms = ReadAiffDurationMs(path);

                if (ms > 0) return ms;
                return ProbeWithMf(path);
            }
            catch
            {
                return 0;
            }
        }

        private static int ProbeWithMf(string path)
        {
            try
            {
                EnsureMfStarted();
                IMFSourceReader reader;
                int hr = MFCreateSourceReaderFromURL(Path.GetFullPath(path), IntPtr.Zero, out reader);
                if (hr != 0 || reader == null) return 0;
                try
                {
                    long dur = QueryReaderDuration100ns(reader);
                    if (dur > 0) return (int)Math.Min(int.MaxValue, dur / 10000L);
                }
                finally
                {
                    Marshal.ReleaseComObject(reader);
                }
            }
            catch
            {
                // 忽略探测失败
            }
            return 0;
        }

        private static long QueryReaderDuration100ns(IMFSourceReader reader)
        {
            IntPtr pv = Marshal.AllocHGlobal(32);
            try
            {
                for (int i = 0; i < 32; i++) Marshal.WriteByte(pv, i, 0);
                Guid key = MF_PD_DURATION;
                int hr = reader.GetPresentationAttribute(0xFFFFFFFF, ref key, pv);
                if (hr != 0) return 0;
                ushort vt = (ushort)Marshal.ReadInt16(pv, 0);
                long val = Marshal.ReadInt64(pv, 8);
                if (vt == 20 || vt == 21 || vt == 64) // VT_I8 / VT_UI8 / VT_FILETIME
                    return val;
                return 0;
            }
            finally
            {
                Marshal.FreeHGlobal(pv);
            }
        }

        // ======================= 文件头时长解析 =======================
        private static byte[] ReadExactly(Stream s, int count)
        {
            byte[] buf = new byte[count];
            int read = 0;
            while (read < count)
            {
                int n = s.Read(buf, read, count - read);
                if (n <= 0) return null;
                read += n;
            }
            return buf;
        }

        private static long ReadUInt32BE(byte[] b, int o)
        {
            return ((long)b[o] << 24) | ((long)b[o + 1] << 16) | ((long)b[o + 2] << 8) | b[o + 3];
        }

        private static long ReadInt64BE(byte[] b, int o)
        {
            long v = 0;
            for (int i = 0; i < 8; i++) v = (v << 8) | b[o + i];
            return v;
        }

        private static int ClampToInt(double ms)
        {
            if (ms <= 0) return 0;
            return ms >= int.MaxValue ? int.MaxValue : (int)ms;
        }

        private static int ReadWavDurationMs(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var br = new BinaryReader(fs))
                {
                    if (fs.Length < 44) return 0;
                    if (new string(br.ReadChars(4)) != "RIFF") return 0;
                    br.ReadInt32();
                    if (new string(br.ReadChars(4)) != "WAVE") return 0;

                    int byteRate = 0;
                    int dataSize = 0;
                    while (fs.Position + 8 <= fs.Length)
                    {
                        string id = new string(br.ReadChars(4));
                        int size = br.ReadInt32();
                        if (id == "fmt ")
                        {
                            br.ReadInt16();
                            br.ReadInt16();
                            br.ReadInt32();
                            byteRate = br.ReadInt32();
                            long remaining = size - 12L;
                            if (remaining > 0) fs.Position += remaining;
                        }
                        else if (id == "data")
                        {
                            dataSize = size;
                            break;
                        }
                        else
                        {
                            if (size < 0) break;
                            long skip = size + (size & 1);
                            if (fs.Position + skip > fs.Length) break;
                            fs.Position += skip;
                        }
                    }

                    if (byteRate > 0 && dataSize > 0)
                        return (int)((long)dataSize * 1000L / byteRate);
                }
            }
            catch
            {
                // 忽略损坏文件
            }
            return 0;
        }

        private static int ReadFlacDurationMs(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Length < 42) return 0;
                    byte[] magic = ReadExactly(fs, 4);
                    if (magic == null || magic[0] != (byte)'f' || magic[1] != (byte)'L' ||
                        magic[2] != (byte)'a' || magic[3] != (byte)'C') return 0;

                    int h = fs.ReadByte();
                    if (h < 0) return 0;
                    int blockType = h & 0x7F;
                    if (blockType != 0) return 0; // STREAMINFO 必须是第一个元数据块
                    if (ReadExactly(fs, 3) == null) return 0;
                    byte[] si = ReadExactly(fs, 34);
                    if (si == null) return 0;

                    ulong packed = 0;
                    for (int i = 10; i < 18; i++) packed = (packed << 8) | si[i];
                    uint sampleRate = (uint)((packed >> 44) & 0xFFFFF);
                    ulong totalSamples = packed & 0xFFFFFFFFFUL;
                    if (sampleRate == 0 || totalSamples == 0) return 0;
                    return ClampToInt((double)totalSamples * 1000.0 / sampleRate);
                }
            }
            catch
            {
                return 0;
            }
        }

        private static readonly int[] Mpeg1BitrateL1 = { 0, 32, 64, 96, 128, 160, 192, 224, 256, 288, 320, 352, 384, 416, 448, 0 };
        private static readonly int[] Mpeg1BitrateL2 = { 0, 32, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384, 0 };
        private static readonly int[] Mpeg1BitrateL3 = { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0 };
        private static readonly int[] Mpeg2BitrateL1 = { 0, 32, 48, 56, 64, 80, 96, 112, 128, 144, 160, 176, 192, 224, 256, 0 };
        private static readonly int[] Mpeg2BitrateL2L3 = { 0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160, 0 };

        private static bool TryParseFrameHeader(int b0, int b1, int b2, int b3,
            out int bitrate, out int sampleRate, out int samplesPerFrame, out int frameLen, out int channelMode)
        {
            bitrate = 0;
            sampleRate = 0;
            samplesPerFrame = 0;
            frameLen = 0;
            channelMode = 0;

            if (b0 != 0xFF || (b1 & 0xE0) != 0xE0) return false;
            int versionBits = (b1 >> 3) & 0x03; // 0=2.5, 2=2, 3=1
            int layerBits = (b1 >> 1) & 0x03;   // 1=L3, 2=L2, 3=L1
            if (versionBits == 1 || layerBits == 0) return false;

            int bitrateIdx = (b2 >> 4) & 0x0F;
            int sampleRateIdx = (b2 >> 2) & 0x03;
            int padding = (b2 >> 1) & 0x01;
            if (bitrateIdx == 0 || bitrateIdx == 15 || sampleRateIdx == 3) return false;

            bool mpeg1 = versionBits == 3;
            bool mpeg2 = versionBits == 2;
            channelMode = (b3 >> 6) & 0x03;

            int[] srTable = mpeg1 ? new[] { 44100, 48000, 32000 }
                : mpeg2 ? new[] { 22050, 24000, 16000 }
                        : new[] { 11025, 12000, 8000 };
            sampleRate = srTable[sampleRateIdx];

            int[] brTable;
            if (layerBits == 3) brTable = mpeg1 ? Mpeg1BitrateL1 : Mpeg2BitrateL1;
            else if (layerBits == 2) brTable = mpeg1 ? Mpeg1BitrateL2 : Mpeg2BitrateL2L3;
            else brTable = mpeg1 ? Mpeg1BitrateL3 : Mpeg2BitrateL2L3;

            bitrate = brTable[bitrateIdx];
            if (bitrate <= 0) return false;

            if (layerBits == 3)
            {
                samplesPerFrame = 384;
                frameLen = (12 * bitrate * 1000 / sampleRate + padding) * 4;
            }
            else if (layerBits == 2)
            {
                samplesPerFrame = 1152;
                frameLen = 144 * bitrate * 1000 / sampleRate + padding;
            }
            else
            {
                samplesPerFrame = mpeg1 ? 1152 : 576;
                frameLen = (mpeg1 ? 144 : 72) * bitrate * 1000 / sampleRate + padding;
            }
            return frameLen >= 24;
        }

        private static int ReadMp3DurationMs(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long len = fs.Length;
                    if (len < 4) return 0;

                    long offset = 0;
                    byte[] tag = ReadExactly(fs, 10);
                    if (tag != null && tag[0] == 'I' && tag[1] == 'D' && tag[2] == '3')
                    {
                        int size = ((tag[6] & 0x7F) << 21) | ((tag[7] & 0x7F) << 14) |
                                   ((tag[8] & 0x7F) << 7) | (tag[9] & 0x7F);
                        offset = 10 + size;
                        if ((tag[5] & 0x10) != 0) offset += 10; // footer
                    }
                    if (offset >= len) return 0;

                    fs.Position = offset;
                    long searchLimit = Math.Min(len, offset + 64 * 1024);
                    long searchEnd = searchLimit - 4;
                    while (fs.Position <= searchEnd)
                    {
                        long p = fs.Position;
                        int b0 = fs.ReadByte();
                        int b1 = fs.ReadByte();
                        int b2 = fs.ReadByte();
                        int b3 = fs.ReadByte();
                        if (b0 == 0xFF && (b1 & 0xE0) == 0xE0 &&
                            TryParseFrameHeader(b0, b1, b2, b3, out int bitrate, out int sampleRate,
                                out int samplesPerFrame, out int frameLen, out int channelMode))
                        {
                            // 检查 Xing / Info 头（VBR 文件）
                            bool mpeg1 = ((b1 >> 3) & 0x03) == 3;
                            int sideInfo = mpeg1 ? (channelMode == 3 ? 17 : 32) : (channelMode == 3 ? 9 : 17);
                            long xingPos = p + 4 + sideInfo;
                            if (xingPos + 12 <= len)
                            {
                                fs.Position = xingPos;
                                byte[] x = ReadExactly(fs, 12);
                                if (x != null &&
                                    ((x[0] == 'X' && x[1] == 'i' && x[2] == 'n' && x[3] == 'g') ||
                                     (x[0] == 'I' && x[1] == 'n' && x[2] == 'f' && x[3] == 'o')))
                                {
                                    int flags = (x[4] << 24) | (x[5] << 16) | (x[6] << 8) | x[7];
                                    if ((flags & 1) != 0)
                                    {
                                        int frames = (x[8] << 24) | (x[9] << 16) | (x[10] << 8) | x[11];
                                        if (frames > 0 && sampleRate > 0)
                                            return ClampToInt((double)frames * samplesPerFrame * 1000.0 / sampleRate);
                                    }
                                }
                            }

                            // 无 Xing 头：按 CBR 估算
                            long audioBytes = len - p;
                            if (audioBytes > 128)
                            {
                                fs.Position = len - 128;
                                byte[] tail = ReadExactly(fs, 3);
                                if (tail != null && tail[0] == 'T' && tail[1] == 'A' && tail[2] == 'G')
                                    audioBytes -= 128;
                            }
                            if (bitrate > 0)
                                return ClampToInt((double)audioBytes * 8.0 / bitrate);
                            break;
                        }
                        fs.Position = p + 1;
                    }
                    return 0;
                }
            }
            catch
            {
                return 0;
            }
        }

        private static int ReadMp4DurationMs(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long len = fs.Length;
                    long pos = 0;
                    while (pos + 8 <= len)
                    {
                        fs.Position = pos;
                        byte[] hdr = ReadExactly(fs, 8);
                        if (hdr == null) break;

                        ulong size = ((ulong)hdr[0] << 24) | ((ulong)hdr[1] << 16) |
                                     ((ulong)hdr[2] << 8) | hdr[3];
                        string type = Encoding.ASCII.GetString(hdr, 4, 4);
                        long headerLen = 8;
                        if (size == 1)
                        {
                            byte[] ext = ReadExactly(fs, 8);
                            if (ext == null) break;
                            size = 0;
                            for (int i = 0; i < 8; i++) size = (size << 8) | ext[i];
                            headerLen = 16;
                        }
                        else if (size == 0)
                        {
                            size = (ulong)(len - pos);
                        }
                        if (size < (ulong)headerLen) break;
                        long remaining = len - pos;
                        if (size > (ulong)remaining) size = (ulong)remaining;

                        if (type == "moov")
                        {
                            int ms = ParseMoovDurationMs(fs, pos + headerLen, pos + (long)size);
                            if (ms > 0) return ms;
                        }
                        if ((long)size <= 0) break;
                        pos += (long)size;
                    }
                }
            }
            catch
            {
                // 忽略损坏文件
            }
            return 0;
        }

        private static int ParseMoovDurationMs(FileStream fs, long start, long end)
        {
            long pos = start;
            while (pos + 8 <= end)
            {
                fs.Position = pos;
                byte[] hdr = ReadExactly(fs, 8);
                if (hdr == null) break;

                ulong size = ((ulong)hdr[0] << 24) | ((ulong)hdr[1] << 16) |
                             ((ulong)hdr[2] << 8) | hdr[3];
                string type = Encoding.ASCII.GetString(hdr, 4, 4);
                long headerLen = 8;
                if (size == 1)
                {
                    byte[] ext = ReadExactly(fs, 8);
                    if (ext == null) break;
                    size = 0;
                    for (int i = 0; i < 8; i++) size = (size << 8) | ext[i];
                    headerLen = 16;
                }
                else if (size == 0)
                {
                    size = (ulong)(end - pos);
                }
                if (size < (ulong)headerLen) break;
                long boxSize = (long)size;

                if (type == "mvhd")
                {
                    fs.Position = pos + headerLen;
                    int readLen = (int)Math.Min(boxSize - headerLen, 32);
                    if (readLen < 20) return 0;
                    byte[] data = ReadExactly(fs, readLen);
                    if (data == null) return 0;
                    int version = data[0];
                    long timescale, duration;
                    if (version == 1)
                    {
                        if (data.Length < 32) return 0;
                        timescale = ReadUInt32BE(data, 20);
                        duration = ReadInt64BE(data, 24);
                    }
                    else
                    {
                        timescale = ReadUInt32BE(data, 12);
                        duration = ReadUInt32BE(data, 16);
                    }
                    if (timescale <= 0 || duration <= 0) return 0;
                    return ClampToInt((double)duration * 1000.0 / timescale);
                }
                pos += boxSize;
            }
            return 0;
        }

        private static double ReadExtended80(byte[] b, int offset)
        {
            int sign = (b[offset] & 0x80) != 0 ? -1 : 1;
            int exp = ((b[offset] & 0x7F) << 8) | b[offset + 1];
            ulong mant = 0;
            for (int i = 0; i < 8; i++) mant = (mant << 8) | b[offset + 2 + i];
            if (exp == 0 && mant == 0) return 0;
            return sign * Math.Pow(2, exp - 16383) * ((double)mant / Math.Pow(2, 63));
        }

        private static int ReadAiffDurationMs(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] hdr = ReadExactly(fs, 12);
                    if (hdr == null) return 0;
                    string form = Encoding.ASCII.GetString(hdr, 0, 4);
                    string kind = Encoding.ASCII.GetString(hdr, 8, 4);
                    if (form != "FORM" || (kind != "AIFF" && kind != "AIFC")) return 0;

                    long len = fs.Length;
                    while (fs.Position + 8 <= len)
                    {
                        byte[] ch = ReadExactly(fs, 8);
                        if (ch == null) break;
                        string id = Encoding.ASCII.GetString(ch, 0, 4);
                        long size = ((long)ch[4] << 24) | ((long)ch[5] << 16) | ((long)ch[6] << 8) | ch[7];
                        long dataStart = fs.Position;

                        if (id == "COMM" && size >= 18)
                        {
                            byte[] comm = ReadExactly(fs, 18);
                            if (comm == null) return 0;
                            long frames = ((long)comm[2] << 24) | ((long)comm[3] << 16) |
                                          ((long)comm[4] << 8) | comm[5];
                            double rate = ReadExtended80(comm, 8);
                            if (rate > 0 && frames > 0)
                                return ClampToInt(frames * 1000.0 / rate);
                        }

                        long next = dataStart + size + (size & 1);
                        if (next <= dataStart || next > len) break;
                        fs.Position = next;
                    }
                }
            }
            catch
            {
                // 忽略损坏文件
            }
            return 0;
        }

        // ======================= 输出设备枚举 =======================
        [DllImport("winmm.dll")]
        private static extern int waveOutGetNumDevs();

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern int waveOutGetDevCaps(IntPtr uDeviceID, ref WAVEOUTCAPS caps, int size);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WAVEOUTCAPS
        {
            public ushort wMid;
            public ushort wPid;
            public uint vDriverVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szPname;
            public uint dwFormats;
            public ushort wChannels;
            public ushort wReserved1;
            public uint dwSupport;
        }

        public static List<string> GetOutputDevices()
        {
            var list = new List<string>();
            try
            {
                int count = waveOutGetNumDevs();
                int size = Marshal.SizeOf(typeof(WAVEOUTCAPS));
                for (int i = 0; i < count; i++)
                {
                    var caps = new WAVEOUTCAPS();
                    if (waveOutGetDevCaps(new IntPtr(i), ref caps, size) == 0 &&
                        !string.IsNullOrEmpty(caps.szPname))
                    {
                        list.Add(caps.szPname);
                    }
                }
            }
            catch
            {
                // 忽略枚举失败
            }
            if (list.Count == 0)
                list.Add("Default Sound Device");
            return list;
        }

        // ======================= Media Foundation 互操作 =======================
        private const uint MF_VERSION = 0x00020070;
        private const uint FIRST_AUDIO_STREAM = 0xFFFFFFFD;
        private const uint MF_SOURCE_READERF_ENDOFSTREAM = 0x00000002;
        private const uint MF_SOURCE_READER_MEDIASOURCE = 0xFFFFFFFF;
        private static readonly Guid MF_PD_DURATION =
            new Guid(0x6c990d33, 0xbb8e, 0x477a, 0x85, 0x98, 0x0d, 0x5d, 0x96, 0xfc, 0xd8, 0x8a);

        [DllImport("mfplat.dll")]
        private static extern int MFStartup(uint version, uint flags);

        [DllImport("mfplat.dll")]
        private static extern int MFCreateMediaType(out IntPtr ppType);

        [DllImport("mfplat.dll")]
        private static extern int MFInitMediaTypeFromWaveFormatEx(IntPtr pType, IntPtr pWfx, uint cbWfx);

        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)]
        private static extern int MFCreateSourceReaderFromURL(
            string pwszURL, IntPtr pAttributes, out IMFSourceReader ppSourceReader);

        private static readonly object _mfInitLock = new object();
        private static bool _mfStarted;

        private static void EnsureMfStarted()
        {
            if (_mfStarted) return;
            lock (_mfInitLock)
            {
                if (_mfStarted) return;
                int hr = MFStartup(MF_VERSION, 0);
                if (hr == 0) _mfStarted = true;
            }
        }

        [ComImport, Guid("70AE66F2-C809-4E4F-8915-BDCB406B7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMFSourceReader
        {
            [PreserveSig] int GetStreamSelection(uint s, out int b);
            [PreserveSig] int SetStreamSelection(uint s, int b);
            [PreserveSig] int GetNativeMediaType(uint s, uint i, out IntPtr t);
            [PreserveSig] int GetCurrentMediaType(uint s, out IntPtr t);
            [PreserveSig] int SetCurrentMediaType(uint s, IntPtr r, IntPtr t);
            [PreserveSig] int SetCurrentPosition(ref Guid f, IntPtr v);
            [PreserveSig] int ReadSample(uint s, uint flags, out uint actualStream, out uint streamFlags,
                out long ts, out IntPtr sample);
            [PreserveSig] int Flush(uint s);
            [PreserveSig] int GetServiceForStream(uint s, ref Guid service, ref Guid riid, out IntPtr obj);
            [PreserveSig] int GetPresentationAttribute(uint s, ref Guid attr, IntPtr var);
        }

        [ComImport, Guid("C40A00F2-B93A-4D80-AE8C-5A1C634F58E4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMFSample
        {
            // IMFAttributes 的 30 个方法（COM 接口继承在 C# 互操作中 vtable 易错，此处平铺声明）
            [PreserveSig] int GetItem(IntPtr g, IntPtr v);
            [PreserveSig] int GetItemType(IntPtr g, IntPtr v);
            [PreserveSig] int CompareItem(IntPtr g, IntPtr v, IntPtr r);
            [PreserveSig] int Compare(IntPtr a, int m, IntPtr r);
            [PreserveSig] int GetUINT32(IntPtr g, IntPtr v);
            [PreserveSig] int GetUINT64(IntPtr g, IntPtr v);
            [PreserveSig] int GetDouble(IntPtr g, IntPtr v);
            [PreserveSig] int GetGUID(IntPtr g, IntPtr v);
            [PreserveSig] int GetStringLength(IntPtr g, IntPtr v);
            [PreserveSig] int GetString(IntPtr g, IntPtr v, uint c, IntPtr l);
            [PreserveSig] int GetAllocatedString(IntPtr g, IntPtr v, IntPtr l);
            [PreserveSig] int GetBlobSize(IntPtr g, IntPtr v);
            [PreserveSig] int GetBlob(IntPtr g, IntPtr v, uint c, IntPtr l);
            [PreserveSig] int GetAllocatedBlob(IntPtr g, IntPtr v, IntPtr l);
            [PreserveSig] int GetUnknown(IntPtr g, IntPtr r, IntPtr v);
            [PreserveSig] int SetItem(IntPtr g, IntPtr v);
            [PreserveSig] int DeleteItem(IntPtr g);
            [PreserveSig] int DeleteAllItems();
            [PreserveSig] int SetUINT32(IntPtr g, uint v);
            [PreserveSig] int SetUINT64(IntPtr g, ulong v);
            [PreserveSig] int SetDouble(IntPtr g, double v);
            [PreserveSig] int SetGUID(IntPtr g, IntPtr v);
            [PreserveSig] int SetString(IntPtr g, IntPtr v);
            [PreserveSig] int SetBlob(IntPtr g, IntPtr v, uint c);
            [PreserveSig] int SetUnknown(IntPtr g, IntPtr v);
            [PreserveSig] int LockStore();
            [PreserveSig] int UnlockStore();
            [PreserveSig] int GetCount(IntPtr v);
            [PreserveSig] int GetItemByIndex(uint i, IntPtr g, IntPtr v);
            [PreserveSig] int CopyAllItems(IntPtr d);
            // IMFSample 的 13 个方法
            [PreserveSig] int GetSampleFlags(IntPtr v);
            [PreserveSig] int SetSampleFlags(uint v);
            [PreserveSig] int GetSampleTime(IntPtr v);
            [PreserveSig] int SetSampleTime(long v);
            [PreserveSig] int GetSampleDuration(IntPtr v);
            [PreserveSig] int SetSampleDuration(long v);
            [PreserveSig] int GetBufferCount(IntPtr v);
            [PreserveSig] int GetBufferByIndex(uint i, out IntPtr b);
            [PreserveSig] int ConvertToContiguousBuffer(out IntPtr ppBuffer);
            [PreserveSig] int AddBuffer(IntPtr b);
            [PreserveSig] int RemoveBufferByIndex(uint i);
            [PreserveSig] int CopyToBuffer(IntPtr b);
            [PreserveSig] int RemoveAllBuffers();
        }

        [ComImport, Guid("045FA593-8799-42B8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMFMediaBuffer
        {
            [PreserveSig] int Lock(out IntPtr ppbBuffer, out uint pcbMaxLength, out uint pcbCurrentLength);
            [PreserveSig] int Unlock();
            [PreserveSig] int GetCurrentLength(out uint pcbCurrentLength);
            [PreserveSig] int SetCurrentLength(uint cbCurrentLength);
            [PreserveSig] int GetMaxLength(out uint pcbMaxLength);
        }

        // ======================= waveOut 互操作 =======================
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct WAVEFORMATEX
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEHDR
        {
            public IntPtr lpData;
            public uint dwBufferLength;
            public uint dwBytesRecorded;
            public IntPtr dwUser;
            public uint dwFlags;
            public uint dwLoops;
            public IntPtr lpNext;
            public IntPtr reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MMTIME
        {
            public uint wType;
            public uint value;
            public uint pad;
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate void WaveOutCallback(IntPtr hwo, uint msg, IntPtr instance, IntPtr param1, IntPtr param2);

        private const uint WAVE_MAPPER = 0xFFFFFFFF;
        private const uint CALLBACK_FUNCTION = 0x00030000;
        private const uint WOM_DONE = 0x3BD;
        private const uint TIME_MS = 1;
        private const uint TIME_SAMPLES = 2;
        private const uint TIME_BYTES = 4;

        private static readonly WaveOutCallback _waveCallback = WaveOutCallbackImpl;

        [DllImport("winmm.dll")]
        private static extern int waveOutOpen(out IntPtr hWaveOut, uint uDeviceID, ref WAVEFORMATEX lpFormat,
            WaveOutCallback dwCallback, IntPtr dwInstance, uint dwFlags);

        [DllImport("winmm.dll")]
        private static extern int waveOutPrepareHeader(IntPtr hwo, IntPtr pwh, uint cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveOutUnprepareHeader(IntPtr hwo, IntPtr pwh, uint cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveOutWrite(IntPtr hwo, IntPtr pwh, uint cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveOutReset(IntPtr hwo);

        [DllImport("winmm.dll")]
        private static extern int waveOutPause(IntPtr hwo);

        [DllImport("winmm.dll")]
        private static extern int waveOutRestart(IntPtr hwo);

        [DllImport("winmm.dll")]
        private static extern int waveOutClose(IntPtr hwo);

        [DllImport("winmm.dll")]
        private static extern int waveOutGetPosition(IntPtr hwo, ref MMTIME mmt, uint cbmmt);

        private static void WaveOutCallbackImpl(IntPtr hwo, uint msg, IntPtr instance, IntPtr param1, IntPtr param2)
        {
            if (msg != WOM_DONE) return;
            try
            {
                var handle = GCHandle.FromIntPtr(instance);
                var session = handle.Target as PlaySession;
                if (session != null) session.OnBufferDone();
            }
            catch
            {
                // 会话已结束
            }
        }

        // ======================= 播放会话 =======================
        private sealed class PlaySession
        {
            private const int SampleRate = 44100;
            private const int Channels = 2;
            private const int FrameBytes = 4; // 16-bit stereo
            private const int BufferFrames = 882; // 20 ms
            private const int BufferBytes = BufferFrames * FrameBytes;
            private const int BufferCount = 5;

            public readonly Voice Voice;
            private readonly AudioEngine _engine;
            private readonly string _path;
            private readonly AutoResetEvent _wake = new AutoResetEvent(false);
            private readonly EqProcessor _eq = new EqProcessor();
            private Thread _thread;
            private volatile bool _stop;
            private volatile bool _pauseRequested;
            private volatile bool _closed;
            private IntPtr _hwo;
            private GCHandle _selfHandle;
            private int _inFlight;
            private int _lastPosMs;

            public PlaySession(AudioEngine engine, Voice voice)
            {
                _engine = engine;
                Voice = voice;
                _path = voice.FilePath;
            }

            public void Start()
            {
                _thread = new Thread(Run);
                _thread.IsBackground = true;
                _thread.Name = "sbp-audio-" + Voice.Alias;
                _thread.Start();
            }

            public void Pause()
            {
                _pauseRequested = true;
                IntPtr h = _hwo;
                if (h != IntPtr.Zero)
                {
                    try { waveOutPause(h); } catch { }
                }
            }

            public void Resume()
            {
                _pauseRequested = false;
                IntPtr h = _hwo;
                if (h != IntPtr.Zero)
                {
                    try { waveOutRestart(h); } catch { }
                }
            }

            public void RequestStop()
            {
                _stop = true;
                _wake.Set();
            }

            public void Join(int timeoutMs)
            {
                var t = _thread;
                if (t != null && t.IsAlive && Thread.CurrentThread != t)
                {
                    try { t.Join(timeoutMs); } catch { }
                }
            }

            public void OnBufferDone()
            {
                if (_closed) return;
                Interlocked.Decrement(ref _inFlight);
                try { _wake.Set(); } catch { }
            }

            public int GetPositionMs()
            {
                IntPtr h = _hwo;
                if (h != IntPtr.Zero && !_closed)
                {
                    try
                    {
                        var mmt = new MMTIME { wType = TIME_SAMPLES };
                        if (waveOutGetPosition(h, ref mmt, (uint)Marshal.SizeOf(typeof(MMTIME))) == 0)
                        {
                            if (mmt.wType == TIME_SAMPLES)
                                _lastPosMs = (int)((long)mmt.value * 1000L / SampleRate);
                            else if (mmt.wType == TIME_BYTES)
                                _lastPosMs = (int)((long)mmt.value * 1000L / (SampleRate * FrameBytes));
                            else if (mmt.wType == TIME_MS)
                                _lastPosMs = (int)mmt.value;
                        }
                    }
                    catch
                    {
                        // 忽略查询失败
                    }
                }
                return _lastPosMs;
            }

            private void Run()
            {
                IMFSourceReader reader = null;
                IntPtr[] dataPtrs = null;
                IntPtr[] hdrPtrs = null;
                bool[] prepared = null;
                int hdrSize = Marshal.SizeOf(typeof(WAVEHDR));
                bool failed = false;

                try
                {
                    EnsureMfStarted();

                    int hr = MFCreateSourceReaderFromURL(Path.GetFullPath(_path), IntPtr.Zero, out reader);
                    if (hr != 0 || reader == null)
                    {
                        Fail("无法打开音频文件（可能是不支持的格式或文件已损坏，错误码 0x" + hr.ToString("X8") + "）");
                        failed = true;
                        return;
                    }

                    IntPtr pType = IntPtr.Zero;
                    IntPtr pWfx = IntPtr.Zero;
                    try
                    {
                        hr = MFCreateMediaType(out pType);
                        if (hr != 0) { Fail("MFCreateMediaType 失败 (0x" + hr.ToString("X8") + ")"); failed = true; return; }

                        var wfx = new WAVEFORMATEX
                        {
                            wFormatTag = 1,
                            nChannels = Channels,
                            nSamplesPerSec = SampleRate,
                            nAvgBytesPerSec = SampleRate * FrameBytes,
                            nBlockAlign = FrameBytes,
                            wBitsPerSample = 16,
                            cbSize = 0
                        };
                        int wfxSize = Marshal.SizeOf(typeof(WAVEFORMATEX));
                        pWfx = Marshal.AllocHGlobal(wfxSize);
                        Marshal.StructureToPtr(wfx, pWfx, false);
                        hr = MFInitMediaTypeFromWaveFormatEx(pType, pWfx, (uint)wfxSize);
                        if (hr != 0) { Fail("MFInitMediaType 失败 (0x" + hr.ToString("X8") + ")"); failed = true; return; }

                        hr = reader.SetCurrentMediaType(FIRST_AUDIO_STREAM, IntPtr.Zero, pType);
                        if (hr != 0)
                        {
                            Fail("无法解码音频流（可能是不支持的格式，错误码 0x" + hr.ToString("X8") + "）");
                            failed = true;
                            return;
                        }
                    }
                    finally
                    {
                        if (pType != IntPtr.Zero) Marshal.Release(pType);
                        if (pWfx != IntPtr.Zero) Marshal.FreeHGlobal(pWfx);
                    }

                    long dur100 = QueryReaderDuration100ns(reader);
                    if (dur100 > 0)
                        Voice.LengthMs = (int)Math.Min(int.MaxValue, dur100 / 10000L);

                    var outFmt = new WAVEFORMATEX
                    {
                        wFormatTag = 1,
                        nChannels = Channels,
                        nSamplesPerSec = SampleRate,
                        nAvgBytesPerSec = SampleRate * FrameBytes,
                        nBlockAlign = FrameBytes,
                        wBitsPerSample = 16,
                        cbSize = 0
                    };
                    _selfHandle = GCHandle.Alloc(this);
                    IntPtr hwo;
                    int wres = waveOutOpen(out hwo, WAVE_MAPPER, ref outFmt, _waveCallback,
                        GCHandle.ToIntPtr(_selfHandle), CALLBACK_FUNCTION);
                    if (wres != 0)
                    {
                        Fail("无法打开音频输出设备（waveOut 错误码 " + wres + "）");
                        failed = true;
                        return;
                    }
                    _hwo = hwo;
                    if (_pauseRequested)
                    {
                        try { waveOutPause(hwo); } catch { }
                    }

                    dataPtrs = new IntPtr[BufferCount];
                    hdrPtrs = new IntPtr[BufferCount];
                    prepared = new bool[BufferCount];
                    for (int i = 0; i < BufferCount; i++)
                    {
                        dataPtrs[i] = Marshal.AllocHGlobal(BufferBytes);
                        hdrPtrs[i] = Marshal.AllocHGlobal(hdrSize);
                        var zero = new WAVEHDR();
                        Marshal.StructureToPtr(zero, hdrPtrs[i], false);
                    }

                    byte[] chunk = new byte[1024 * 1024];
                    int chunkLen = 0;
                    int chunkPos = 0;
                    short[] work = new short[BufferBytes / 2];
                    bool eof = false;
                    int slot = 0;

                    while (!_stop)
                    {
                        if (Volatile.Read(ref _inFlight) >= BufferCount)
                        {
                            _wake.WaitOne(50);
                            continue;
                        }

                        if (chunkPos >= chunkLen)
                        {
                            if (eof) break;
                            chunkPos = 0;
                            chunkLen = 0;

                            uint actualStream, streamFlags;
                            long ts;
                            IntPtr pSample;
                            hr = reader.ReadSample(FIRST_AUDIO_STREAM, 0, out actualStream, out streamFlags,
                                out ts, out pSample);
                            if (hr != 0)
                            {
                                Fail("读取音频数据失败 (0x" + hr.ToString("X8") + ")");
                                failed = true;
                                return;
                            }

                            if (pSample != IntPtr.Zero)
                            {
                                CopySampleToChunk(pSample, ref chunk, out chunkLen);
                                Marshal.Release(pSample);
                            }
                            if ((streamFlags & MF_SOURCE_READERF_ENDOFSTREAM) != 0) eof = true;

                            if (chunkLen == 0)
                            {
                                if (eof) break;
                                Thread.Sleep(1);
                                continue;
                            }
                        }

                        int avail = chunkLen - chunkPos;
                        int bytes = Math.Min(BufferBytes, avail);
                        bytes = (bytes / FrameBytes) * FrameBytes;
                        if (bytes <= 0)
                        {
                            // 剩余不足一帧的数据直接丢弃，继续读取下一块
                            chunkPos = chunkLen;
                            continue;
                        }

                        Buffer.BlockCopy(chunk, chunkPos, work, 0, bytes);
                        int shortCount = bytes / 2;

                        // 均衡器（实时读取最新设置）
                        _eq.Enabled = Voice.EqEnabled;
                        _eq.Bass = Voice.Bass;
                        _eq.Mid = Voice.Mid;
                        _eq.Treble = Voice.Treble;
                        _eq.Process(work, shortCount);

                        // 音量（软件增益，淡入淡出真实生效）
                        int vol = Voice.Volume;
                        if (vol < 0) vol = 0;
                        if (vol > 1000) vol = 1000;
                        if (vol != 1000)
                        {
                            double gain = vol / 1000.0;
                            for (int i = 0; i < shortCount; i++)
                            {
                                double s = work[i] * gain;
                                if (s > 32767.0) s = 32767.0;
                                else if (s < -32768.0) s = -32768.0;
                                work[i] = (short)Math.Round(s);
                            }
                        }

                        Marshal.Copy(work, 0, dataPtrs[slot], shortCount);

                        if (prepared[slot])
                        {
                            waveOutUnprepareHeader(hwo, hdrPtrs[slot], (uint)hdrSize);
                            prepared[slot] = false;
                        }
                        var hdr = new WAVEHDR
                        {
                            lpData = dataPtrs[slot],
                            dwBufferLength = (uint)bytes,
                            dwBytesRecorded = 0,
                            dwUser = IntPtr.Zero,
                            dwFlags = 0,
                            dwLoops = 0,
                            lpNext = IntPtr.Zero,
                            reserved = IntPtr.Zero
                        };
                        Marshal.StructureToPtr(hdr, hdrPtrs[slot], false);
                        wres = waveOutPrepareHeader(hwo, hdrPtrs[slot], (uint)hdrSize);
                        if (wres != 0)
                        {
                            Fail("准备音频缓冲区失败（waveOut 错误码 " + wres + "）");
                            failed = true;
                            return;
                        }
                        prepared[slot] = true;

                        Interlocked.Increment(ref _inFlight);
                        wres = waveOutWrite(hwo, hdrPtrs[slot], (uint)hdrSize);
                        if (wres != 0)
                        {
                            Interlocked.Decrement(ref _inFlight);
                            Fail("写入音频设备失败（waveOut 错误码 " + wres + "）");
                            failed = true;
                            return;
                        }

                        slot = (slot + 1) % BufferCount;
                        chunkPos += bytes;
                    }

                    if (_stop) return;

                    // 等待队列中的缓冲区全部播完
                    while (!_stop && Volatile.Read(ref _inFlight) > 0)
                        _wake.WaitOne(30);
                    if (_stop) return;

                    int len = Voice.LengthMs;
                    int pos = GetPositionMs();
                    _lastPosMs = len > 0 ? len : pos;
                    _engine.NotifySessionEnded(this);
                }
                catch (Exception ex)
                {
                    if (!failed && !_stop)
                        Fail(ex.Message);
                }
                finally
                {
                    Cleanup(ref reader, dataPtrs, hdrPtrs, prepared, hdrSize);
                }
            }

            private static void CopySampleToChunk(IntPtr pSample, ref byte[] chunk, out int chunkLen)
            {
                chunkLen = 0;
                try
                {
                    var sample = (IMFSample)Marshal.GetObjectForIUnknown(pSample);
                    try
                    {
                        IntPtr pBuf;
                        if (sample.ConvertToContiguousBuffer(out pBuf) != 0 || pBuf == IntPtr.Zero) return;
                        try
                        {
                            var buf = (IMFMediaBuffer)Marshal.GetObjectForIUnknown(pBuf);
                            try
                            {
                                IntPtr data;
                                uint maxLen, curLen;
                                if (buf.Lock(out data, out maxLen, out curLen) != 0) return;
                                try
                                {
                                    if (curLen > 0)
                                    {
                                        if (chunk.Length < curLen) chunk = new byte[curLen];
                                        Marshal.Copy(data, chunk, 0, (int)curLen);
                                        chunkLen = (int)curLen;
                                    }
                                }
                                finally
                                {
                                    buf.Unlock();
                                }
                            }
                            finally
                            {
                                Marshal.ReleaseComObject(buf);
                            }
                        }
                        finally
                        {
                            if (pBuf != IntPtr.Zero) Marshal.Release(pBuf);
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(sample);
                    }
                }
                catch
                {
                    // 忽略损坏样本
                }
            }

            private void Fail(string message)
            {
                if (_stop) return;
                _engine.NotifySessionFailed(this, message);
            }

            private void Cleanup(ref IMFSourceReader reader, IntPtr[] dataPtrs, IntPtr[] hdrPtrs, bool[] prepared, int hdrSize)
            {
                IntPtr hwo = _hwo;
                if (hwo != IntPtr.Zero)
                {
                    try { waveOutReset(hwo); } catch { }

                    // 等待所有缓冲区回到应用（回调递减 inFlight）
                    int waited = 0;
                    while (Volatile.Read(ref _inFlight) > 0 && waited < 400)
                    {
                        if (!_wake.WaitOne(10)) waited += 10;
                    }

                    if (prepared != null && hdrPtrs != null)
                    {
                        for (int i = 0; i < BufferCount; i++)
                        {
                            if (prepared[i])
                            {
                                try { waveOutUnprepareHeader(hwo, hdrPtrs[i], (uint)hdrSize); } catch { }
                                prepared[i] = false;
                            }
                        }
                    }

                    // 驱动可能仍返回 STILLPLAYING，短暂重试关闭
                    for (int i = 0; i < 20; i++)
                    {
                        int r = waveOutClose(hwo);
                        if (r != 33) break; // WAVERR_STILLPLAYING
                        Thread.Sleep(5);
                    }
                    _hwo = IntPtr.Zero;
                }
                _closed = true;

                if (hdrPtrs != null)
                {
                    for (int i = 0; i < hdrPtrs.Length; i++)
                        if (hdrPtrs[i] != IntPtr.Zero) Marshal.FreeHGlobal(hdrPtrs[i]);
                }
                if (dataPtrs != null)
                {
                    for (int i = 0; i < dataPtrs.Length; i++)
                        if (dataPtrs[i] != IntPtr.Zero) Marshal.FreeHGlobal(dataPtrs[i]);
                }
                if (reader != null)
                {
                    try { Marshal.ReleaseComObject(reader); } catch { }
                    reader = null;
                }
                if (_selfHandle.IsAllocated)
                {
                    try { _selfHandle.Free(); } catch { }
                }
                try { _wake.Dispose(); } catch { }
            }
        }
    }
}

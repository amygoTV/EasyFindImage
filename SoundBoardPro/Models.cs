using System;
using System.Collections.Generic;
using System.IO;

namespace SoundBoardPro
{
    /// <summary>单个音轨信息。</summary>
    public class TrackItem
    {
        private static int _nextId;

        public int Id = ++_nextId;
        public string FilePath = "";
        public string Artist = "";
        public string Title = "";
        public int DurationMs;

        public string DisplayName
        {
            get { return string.IsNullOrEmpty(Artist) ? Title : Artist + " - " + Title; }
        }

        public string DurationText
        {
            get { return FormatTime(DurationMs); }
        }

        public static string FormatTime(int ms)
        {
            if (ms < 0) ms = 0;
            int totalSec = ms / 1000;
            return (totalSec / 60).ToString("00") + ":" + (totalSec % 60).ToString("00");
        }

        public static TrackItem FromFile(string path, AudioEngine engine)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            string artist = "";
            string title = name;
            int idx = name.IndexOf(" - ", StringComparison.Ordinal);
            if (idx > 0)
            {
                artist = name.Substring(0, idx).Trim();
                title = name.Substring(idx + 3).Trim();
            }

            return new TrackItem
            {
                FilePath = path,
                Artist = artist,
                Title = title,
                DurationMs = engine.ProbeDurationMs(path)
            };
        }
    }

    /// <summary>一个音效页面（对应左侧页面列表）。Slots 中的空字符串表示空槽位。</summary>
    public class PageData
    {
        public string Name = "";
        public List<string> Slots = new List<string>();
    }

    /// <summary>可保存到 XML 的布局配置。</summary>
    public class LayoutData
    {
        public string Language = "zh";
        public bool DarkTheme = true;
        public int SelectedPage = 0;
        public int EqBass = EqProcessor.CenterValue;
        public int EqMid = EqProcessor.CenterValue;
        public int EqTreble = EqProcessor.CenterValue;
        public bool EqEnabled = true;
        public List<PageData> Pages = new List<PageData>();
    }

    /// <summary>生成一个可播放的测试 WAV 文件，方便首次运行验证音频功能。</summary>
    public static class TestToneGenerator
    {
        public static string CreateTestWav(string dir)
        {
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "Test Tone.wav");

            const int sampleRate = 44100;
            const int durationMs = 1500;
            int sampleCount = sampleRate * durationMs / 1000;
            int dataSize = sampleCount * 2;

            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (var bw = new BinaryWriter(fs))
            {
                bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + dataSize);
                bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)1);              // PCM
                bw.Write((short)1);              // mono
                bw.Write(sampleRate);
                bw.Write(sampleRate * 2);        // byte rate
                bw.Write((short)2);              // block align
                bw.Write((short)16);             // bits per sample
                bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                bw.Write(dataSize);

                for (int i = 0; i < sampleCount; i++)
                {
                    double t = (double)i / sampleRate;
                    double freq = 880.0;
                    double amp = 0.35;
                    // 简单包络，避免爆音
                    int fade = 400;
                    if (i < fade) amp *= (double)i / fade;
                    else if (i > sampleCount - fade) amp *= (double)(sampleCount - i) / fade;
                    short sample = (short)(Math.Sin(2 * Math.PI * freq * t) * amp * 32767);
                    bw.Write(sample);
                }
            }
            return path;
        }
    }
}

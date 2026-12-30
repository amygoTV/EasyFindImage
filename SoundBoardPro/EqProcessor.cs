using System;

namespace SoundBoardPro
{
    /// <summary>
    /// 软件均衡器（3 段）：低架（120 Hz）、峰值（1 kHz）、高架（6 kHz）。
    /// 滑块 0~1000 映射为 -12 dB ~ +12 dB，500 为 0 dB（直通）。
    /// 处理 16-bit 立体声交错 PCM。
    /// </summary>
    public class EqProcessor
    {
        public const int CenterValue = 500;
        public const double MaxDb = 12.0;

        public volatile bool Enabled = true;
        public volatile int Bass = CenterValue;
        public volatile int Mid = CenterValue;
        public volatile int Treble = CenterValue;

        private struct Biquad
        {
            public double B0, B1, B2, A1, A2;
            public double Z1, Z2;

            public double Process(double x)
            {
                double y = B0 * x + Z1;
                Z1 = B1 * x - A1 * y + Z2;
                Z2 = B2 * x - A2 * y;
                return y;
            }
        }

        private Biquad _bassL, _bassR, _midL, _midR, _trebleL, _trebleR;
        private int _lastBass = -1, _lastMid = -1, _lastTreble = -1;
        private bool _lastEnabled;
        private bool _coeffsReady;

        private const double SampleRate = 44100.0;

        public static double ValueToDb(int value)
        {
            if (value < 0) value = 0;
            if (value > 1000) value = 1000;
            return (value - CenterValue) / (double)CenterValue * MaxDb;
        }

        public static string FormatDb(int value)
        {
            double db = ValueToDb(value);
            if (Math.Abs(db) < 0.05) return "0.0 dB";
            return (db > 0 ? "+" : "") + db.ToString("0.0") + " dB";
        }

        public static bool IsSupportedExtension(string ext)
        {
            return ext == ".wav" || ext == ".mp3" || ext == ".flac" || ext == ".m4a" ||
                   ext == ".aac" || ext == ".wma" || ext == ".aiff" || ext == ".aif" || ext == ".ogg";
        }

        private void UpdateCoefficients(int bass, int mid, int treble, bool enabled)
        {
            if (_coeffsReady && bass == _lastBass && mid == _lastMid && treble == _lastTreble &&
                enabled == _lastEnabled)
                return;

            bool wasEnabled = _lastEnabled && _coeffsReady;
            _lastBass = bass;
            _lastMid = mid;
            _lastTreble = treble;
            _lastEnabled = enabled;
            _coeffsReady = true;

            bool bassActive = enabled && bass != CenterValue;
            bool midActive = enabled && mid != CenterValue;
            bool trebleActive = enabled && treble != CenterValue;

            Biquad bassTmp = LowShelf(ValueToDb(bass), 120.0);
            Biquad midTmp = Peaking(ValueToDb(mid), 1000.0, 0.9);
            Biquad trebleTmp = HighShelf(ValueToDb(treble), 6000.0);

            Assign(ref _bassL, bassActive ? bassTmp : Identity(), !wasEnabled);
            Assign(ref _bassR, bassActive ? bassTmp : Identity(), !wasEnabled);
            Assign(ref _midL, midActive ? midTmp : Identity(), !wasEnabled);
            Assign(ref _midR, midActive ? midTmp : Identity(), !wasEnabled);
            Assign(ref _trebleL, trebleActive ? trebleTmp : Identity(), !wasEnabled);
            Assign(ref _trebleR, trebleActive ? trebleTmp : Identity(), !wasEnabled);

            _bassActive = bassActive;
            _midActive = midActive;
            _trebleActive = trebleActive;
        }

        private bool _bassActive, _midActive, _trebleActive;

        private static void Assign(ref Biquad target, Biquad coeffs, bool resetState)
        {
            double z1 = resetState ? 0 : target.Z1;
            double z2 = resetState ? 0 : target.Z2;
            target = coeffs;
            target.Z1 = z1;
            target.Z2 = z2;
        }

        private static Biquad Identity()
        {
            return new Biquad { B0 = 1, B1 = 0, B2 = 0, A1 = 0, A2 = 0 };
        }

        private static Biquad LowShelf(double dbGain, double freq)
        {
            if (Math.Abs(dbGain) < 1e-6) return Identity();
            double A = Math.Pow(10.0, dbGain / 40.0);
            double w0 = 2.0 * Math.PI * freq / SampleRate;
            double cosw = Math.Cos(w0);
            double sinw = Math.Sin(w0);
            double alpha = sinw / 2.0 * Math.Sqrt((A + 1.0 / A) * (1.0 / 0.8 - 1.0) + 2.0);
            double sqrtA2Alpha = 2.0 * Math.Sqrt(A) * alpha;
            double a0 = (A + 1) + (A - 1) * cosw + sqrtA2Alpha;
            return new Biquad
            {
                B0 = A * ((A + 1) - (A - 1) * cosw + sqrtA2Alpha) / a0,
                B1 = 2 * A * ((A - 1) - (A + 1) * cosw) / a0,
                B2 = A * ((A + 1) - (A - 1) * cosw - sqrtA2Alpha) / a0,
                A1 = -2 * ((A - 1) + (A + 1) * cosw) / a0,
                A2 = ((A + 1) + (A - 1) * cosw - sqrtA2Alpha) / a0
            };
        }

        private static Biquad HighShelf(double dbGain, double freq)
        {
            if (Math.Abs(dbGain) < 1e-6) return Identity();
            double A = Math.Pow(10.0, dbGain / 40.0);
            double w0 = 2.0 * Math.PI * freq / SampleRate;
            double cosw = Math.Cos(w0);
            double sinw = Math.Sin(w0);
            double alpha = sinw / 2.0 * Math.Sqrt((A + 1.0 / A) * (1.0 / 0.8 - 1.0) + 2.0);
            double sqrtA2Alpha = 2.0 * Math.Sqrt(A) * alpha;
            double a0 = (A + 1) - (A - 1) * cosw + sqrtA2Alpha;
            return new Biquad
            {
                B0 = A * ((A + 1) + (A - 1) * cosw + sqrtA2Alpha) / a0,
                B1 = -2 * A * ((A - 1) + (A + 1) * cosw) / a0,
                B2 = A * ((A + 1) + (A - 1) * cosw - sqrtA2Alpha) / a0,
                A1 = 2 * ((A - 1) - (A + 1) * cosw) / a0,
                A2 = ((A + 1) - (A - 1) * cosw - sqrtA2Alpha) / a0
            };
        }

        private static Biquad Peaking(double dbGain, double freq, double q)
        {
            if (Math.Abs(dbGain) < 1e-6) return Identity();
            double A = Math.Pow(10.0, dbGain / 40.0);
            double w0 = 2.0 * Math.PI * freq / SampleRate;
            double cosw = Math.Cos(w0);
            double alpha = Math.Sin(w0) / (2.0 * q);
            double a0 = 1 + alpha / A;
            return new Biquad
            {
                B0 = (1 + alpha * A) / a0,
                B1 = (-2 * cosw) / a0,
                B2 = (1 - alpha * A) / a0,
                A1 = (-2 * cosw) / a0,
                A2 = (1 - alpha / A) / a0
            };
        }

        /// <summary>原地处理立体声交错 16-bit PCM 样本（samples 长度应为偶数）。</summary>
        public void Process(short[] samples, int count)
        {
            int bass = Bass;
            int mid = Mid;
            int treble = Treble;
            bool enabled = Enabled;
            UpdateCoefficients(bass, mid, treble, enabled);

            if (!_bassActive && !_midActive && !_trebleActive)
                return;

            int frames = count / 2;
            for (int i = 0; i < frames; i++)
            {
                int idx = i * 2;
                double l = samples[idx];
                double r = samples[idx + 1];

                if (_bassActive)
                {
                    l = _bassL.Process(l);
                    r = _bassR.Process(r);
                }
                if (_midActive)
                {
                    l = _midL.Process(l);
                    r = _midR.Process(r);
                }
                if (_trebleActive)
                {
                    l = _trebleL.Process(l);
                    r = _trebleR.Process(r);
                }

                samples[idx] = ClampToShort(l);
                samples[idx + 1] = ClampToShort(r);
            }
        }

        public static short ClampToShort(double v)
        {
            if (v > 32767.0) return 32767;
            if (v < -32768.0) return -32768;
            return (short)Math.Round(v);
        }
    }
}

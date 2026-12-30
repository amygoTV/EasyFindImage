using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SoundBoardPro
{
    /// <summary>
    /// 统一程序图标：优先从嵌入资源 app.ico 读取多尺寸图标（16~256），
    /// 同步设置窗口大/小图标，保证标题栏、任务栏与 Alt+Tab 都清晰。
    /// </summary>
    public static class AppIcon
    {
        private const string ResourceName = "SoundBoardPro.app.ico";
        private const int WM_SETICON = 0x0080;
        private const int ICON_SMALL = 0;
        private const int ICON_BIG = 1;

        private static readonly object Sync = new object();
        private static Icon _smallIcon;
        private static Icon _bigIcon;
        private static bool _bytesLoaded;
        private static byte[] _iconBytes;

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private static byte[] GetIconBytes()
        {
            if (_bytesLoaded) return _iconBytes;
            lock (Sync)
            {
                if (_bytesLoaded) return _iconBytes;
                try
                {
                    var asm = typeof(AppIcon).Assembly;
                    using (var stream = asm.GetManifestResourceStream(ResourceName))
                    {
                        if (stream != null)
                        {
                            using (var ms = new MemoryStream())
                            {
                                stream.CopyTo(ms);
                                _iconBytes = ms.ToArray();
                            }
                        }
                    }
                }
                catch
                {
                    _iconBytes = null;
                }
                _bytesLoaded = true;
                return _iconBytes;
            }
        }

        private static Icon CreateSized(Size size)
        {
            byte[] bytes = GetIconBytes();
            if (bytes != null)
            {
                try
                {
                    using (var ms = new MemoryStream(bytes))
                        return new Icon(ms, size);
                }
                catch
                {
                    // 回退到 exe 图标
                }
            }
            return null;
        }

        /// <summary>小图标（标题栏 / 任务栏，16~24px 档）。</summary>
        public static Icon Small
        {
            get
            {
                lock (Sync)
                {
                    if (_smallIcon == null)
                    {
                        _smallIcon = CreateSized(SystemInformation.SmallIconSize);
                        if (_smallIcon == null)
                        {
                            try { _smallIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
                            catch { }
                        }
                    }
                    return _smallIcon;
                }
            }
        }

        /// <summary>大图标（Alt+Tab / 任务视图，32px 档）。</summary>
        public static Icon Big
        {
            get
            {
                lock (Sync)
                {
                    if (_bigIcon == null)
                    {
                        _bigIcon = CreateSized(SystemInformation.IconSize);
                        if (_bigIcon == null) _bigIcon = Small;
                    }
                    return _bigIcon;
                }
            }
        }

        /// <summary>为窗体应用程序图标（窗体、标题栏、任务栏、Alt+Tab 均生效）。</summary>
        public static void Apply(Form form)
        {
            if (form == null) return;
            try
            {
                var big = Big;
                if (big != null) form.Icon = big;
            }
            catch
            {
                // 忽略图标设置失败
            }

            form.HandleCreated += (s, e) => ApplyToHandle(form);
            if (form.IsHandleCreated) ApplyToHandle(form);
        }

        private static void ApplyToHandle(Form form)
        {
            if (form == null || form.IsDisposed || !form.IsHandleCreated) return;
            try
            {
                var small = Small;
                if (small != null)
                    SendMessage(form.Handle, WM_SETICON, new IntPtr(ICON_SMALL), small.Handle);
                var big = Big;
                if (big != null)
                    SendMessage(form.Handle, WM_SETICON, new IntPtr(ICON_BIG), big.Handle);
            }
            catch
            {
                // 忽略图标设置失败
            }
        }
    }
}

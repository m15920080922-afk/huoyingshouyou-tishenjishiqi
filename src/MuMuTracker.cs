using System;
using System.IO;
using System.Text;

namespace HuoyingJishiqi {
    internal struct EmulatorState {
        public bool Found;
        public bool Visible;
        public bool Minimized;
        public bool IsForeground;
        public IntPtr ViewportHwnd;
        public IntPtr ShellHwnd;
        public int X, Y, W, H;
        public string Label;
    }

    internal sealed class MuMuTracker {
        private IntPtr _viewportHwnd;
        private IntPtr _shellHwnd;
        private int _lastScanTick;
        private readonly StringBuilder _sb = new StringBuilder(256);

        public EmulatorState Poll() {
            int now = Environment.TickCount;
            bool needScan = _viewportHwnd == IntPtr.Zero || !Win32Ext.IsWindow(_viewportHwnd)
                         || unchecked(now - _lastScanTick) > 1500;
            if (needScan) {
                _lastScanTick = now;
                ScanWindows();
            }

            EmulatorState st = new EmulatorState();
            if (_viewportHwnd == IntPtr.Zero || !Win32Ext.IsWindow(_viewportHwnd)) {
                return st;
            }

            st.Found = true;
            st.ViewportHwnd = _viewportHwnd;
            st.ShellHwnd = _shellHwnd;
            IntPtr checkHwnd = _shellHwnd != IntPtr.Zero && Win32Ext.IsWindow(_shellHwnd) ? _shellHwnd : _viewportHwnd;
            st.Minimized = Win32Ext.IsIconic(checkHwnd) || Win32Ext.IsIconic(_viewportHwnd);
            st.Visible = !st.Minimized && Win32Ext.IsWindowVisible(_viewportHwnd);

            Win32.RECT rc;
            if (Win32Ext.GetWindowRect(_viewportHwnd, out rc)) {
                st.X = rc.Left;
                st.Y = rc.Top;
                st.W = rc.Right - rc.Left;
                st.H = rc.Bottom - rc.Top;
                if (st.W < 320 || st.H < 180 || st.X <= -10000 || st.Y <= -10000) {
                    st.Visible = false;
                }
            } else {
                st.Visible = false;
            }

            IntPtr fg = Win32Ext.GetForegroundWindow();
            st.IsForeground = (fg == _viewportHwnd) || (_shellHwnd != IntPtr.Zero && fg == _shellHwnd);
            st.Label = "MuMu";
            return st;
        }

        private void ScanWindows() {
            IntPtr bestViewport = IntPtr.Zero;
            IntPtr bestShell = IntPtr.Zero;
            int bestScore = -1;

            Win32Ext.EnumWindows(delegate(IntPtr hwnd, IntPtr lParam) {
                string proc = GetProcessBasename(hwnd);
                if (string.IsNullOrEmpty(proc)) return true;

                bool isMumuDevice = proc.Equals("mumunxdevice.exe", StringComparison.OrdinalIgnoreCase)
                                 || proc.Equals("mumuplayer.exe", StringComparison.OrdinalIgnoreCase)
                                 || proc.Equals("nemuplayer.exe", StringComparison.OrdinalIgnoreCase);
                bool isOtherEmu = proc.IndexOf("dnplayer", StringComparison.OrdinalIgnoreCase) >= 0
                               || proc.IndexOf("hd-player", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isMumuDevice && !isOtherEmu) return true;

                string title = GetWindowTitle(hwnd);
                Win32.RECT rc;
                if (!Win32Ext.GetWindowRect(hwnd, out rc)) return true;
                int w = rc.Right - rc.Left, h = rc.Bottom - rc.Top;

                if (isMumuDevice && (title.IndexOf("安卓设备", StringComparison.OrdinalIgnoreCase) >= 0
                                  || title.IndexOf("MuMu", StringComparison.OrdinalIgnoreCase) >= 0)) {
                    if (!title.Equals("MuMuNxDevice", StringComparison.OrdinalIgnoreCase) && w > 400 && h > 250) {
                        bestShell = hwnd;
                    }
                }

                // Exact MuMu 12 / Nx dedicated 16:9 render viewport window!
                int score = 0;
                if (title.Equals("MuMuNxDevice", StringComparison.OrdinalIgnoreCase)) score += 100;
                else if (isMumuDevice) score += 40;
                else score += 20;

                if (w >= 480 && h >= 270) {
                    float aspect = (float)w / Math.Max(1, h);
                    if (aspect >= 1.55f && aspect <= 2.35f) score += 30;
                    if (Math.Abs(aspect - (16f / 9f)) < 0.04f) score += 25;
                }
                if (Win32Ext.IsWindowVisible(hwnd) && !Win32Ext.IsIconic(hwnd)) score += 15;

                if (score > bestScore && w >= 320 && h >= 180) {
                    bestScore = score;
                    bestViewport = hwnd;
                }
                return true;
            }, IntPtr.Zero);

            _viewportHwnd = bestViewport;
            _shellHwnd = bestShell;
        }

        private string GetWindowTitle(IntPtr hwnd) {
            _sb.Length = 0;
            int len = Win32Ext.GetWindowTextW(hwnd, _sb, _sb.Capacity);
            return len > 0 ? _sb.ToString(0, len) : "";
        }

        private string GetProcessBasename(IntPtr hwnd) {
            uint pid;
            Win32Ext.GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0) return "";
            IntPtr proc = Win32Ext.OpenProcess(Win32.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (proc == IntPtr.Zero) return "";
            try {
                int cap = _sb.Capacity;
                _sb.Length = 0;
                if (Win32Ext.QueryFullProcessImageNameW(proc, 0, _sb, ref cap)) {
                    return Path.GetFileName(_sb.ToString(0, cap));
                }
            } finally {
                Win32Ext.CloseHandle(proc);
            }
            return "";
        }
    }
}

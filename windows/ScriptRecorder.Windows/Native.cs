using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace ScriptRecorder
{
    /// <summary>Small Win32 helpers.</summary>
    internal static class Native
    {
        // The key trick: windows marked like this are visible on your monitor
        // but left out of every screen capture and recording (Windows 10 2004+).
        private const uint WDA_NONE = 0x0;
        private const uint WDA_EXCLUDEFROMCAPTURE = 0x11;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);

        /// <summary>Only for making screenshots of the app itself (set SCRIPTRECORDER_SHOTS=1).</summary>
        public static readonly bool AllowScreenshots = Environment.GetEnvironmentVariable("SCRIPTRECORDER_SHOTS") == "1";

        public static bool ExcludeFromCapture(Window window, bool exclude = true)
        {
            if (AllowScreenshots) return true;
            var hwnd = new WindowInteropHelper(window).EnsureHandle();
            return SetWindowDisplayAffinity(hwnd, exclude ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE);
        }

        /// <summary>Call from a window's SourceInitialized (or later) to hide it from recordings.</summary>
        public static void HideFromRecordings(Window window)
        {
            if (window.IsInitialized && new WindowInteropHelper(window).Handle != IntPtr.Zero)
            {
                ExcludeFromCapture(window);
            }
            else
            {
                window.SourceInitialized += (s, e) => ExcludeFromCapture(window);
            }
        }

        // Dark title bar + Windows 11 rounded corners.
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;

        public static void UseDarkTitleBar(Window window)
        {
            window.SourceInitialized += (s, e) =>
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                int on = 1;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int));
                int round = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
            };
        }

        // Global hotkey.
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        public const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_NOREPEAT = 0x4000;
        public const int WM_HOTKEY = 0x0312;

        // Window list helpers.
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT value, int size);
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

        /// <summary>The visible bounds of a window in screen pixels (without the invisible resize border).</summary>
        public static Rect WindowBounds(IntPtr hwnd)
        {
            if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out var r, Marshal.SizeOf<RECT>()) != 0)
            {
                GetWindowRect(hwnd, out r);
            }
            return new Rect(r.Left, r.Top, Math.Max(0, r.Right - r.Left), Math.Max(0, r.Bottom - r.Top));
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        // Moving a window by real pixels (WPF uses DIPs; this avoids per-monitor DPI surprises).
        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        public const uint SWP_NOSIZE = 0x1, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;

        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX info);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT pt);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X, Y; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct MONITORINFOEX
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
        }

        /// <summary>Monitor device name (like \\.\DISPLAY1) and bounds for a point in screen pixels.</summary>
        public static (string device, Rect bounds, Rect work) MonitorAt(int x, int y)
        {
            var mon = MonitorFromPoint(new POINT { X = x, Y = y }, 2 /* MONITOR_DEFAULTTONEAREST */);
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            GetMonitorInfo(mon, ref info);
            var m = info.rcMonitor; var w = info.rcWork;
            return (info.szDevice,
                    new Rect(m.Left, m.Top, m.Right - m.Left, m.Bottom - m.Top),
                    new Rect(w.Left, w.Top, w.Right - w.Left, w.Bottom - w.Top));
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);

        public static string WindowTitle(IntPtr hwnd)
        {
            var sb = new StringBuilder(512);
            GetWindowText(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }
    }
}

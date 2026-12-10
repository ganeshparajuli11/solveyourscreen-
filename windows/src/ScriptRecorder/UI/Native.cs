using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using ScriptRecorder.Core;

namespace ScriptRecorder.UI
{
    internal static class Native
    {
        private const uint WDA_NONE = 0x0;
        private const uint WDA_EXCLUDEFROMCAPTURE = 0x11;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        public const uint MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_NOREPEAT = 0x4000;
        public const int WM_HOTKEY = 0x0312;
        private const uint SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;

        public static IntPtr Handle(Window w) => new WindowInteropHelper(w).EnsureHandle();

        /// <summary>
        /// Keeps a window visible to you but invisible to every screen capture
        /// (this app's recordings, and also Teams/Zoom/OBS). Needs Windows 10 2004 or later.
        /// </summary>
        public static bool ExcludeFromCapture(Window w, bool exclude = true) =>
            SetWindowDisplayAffinity(Handle(w), exclude ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE);

        public static PixelRect WindowRect(IntPtr hwnd) =>
            GetWindowRect(hwnd, out var r) ? new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top) : default;

        public static PixelRect WindowRect(Window w) => WindowRect(Handle(w));

        /// <summary>Moves/resizes a window in physical pixels (avoids DPI maths across monitors).</summary>
        public static void PlaceWindow(Window w, PixelRect r) =>
            SetWindowPos(Handle(w), IntPtr.Zero, r.X, r.Y, r.Width, r.Height, SWP_NOZORDER | SWP_NOACTIVATE);

        /// <summary>Windows 11 rounded corners for borderless windows (ignored on Windows 10).</summary>
        public static void RoundCorners(Window w)
        {
            int pref = 2; // DWMWCP_ROUND
            try { DwmSetWindowAttribute(Handle(w), 33, ref pref, sizeof(int)); } catch { }
        }

        public static PixelRect ToPixelRect(System.Drawing.Rectangle r) => new(r.X, r.Y, r.Width, r.Height);
    }
}

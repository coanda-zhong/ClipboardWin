using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ClipboardWin
{
    internal static class Native
    {
        public const int WM_CLIPBOARDUPDATE = 0x031D;
        public const int WM_HOTKEY = 0x0312;
        public const int WM_SETTINGCHANGE = 0x001A;
        public const int WM_DISPLAYCHANGE = 0x007E;

        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_WIN = 0x0008;
        public const uint MOD_NOREPEAT = 0x4000;

        public const uint CF_DIB = 8;
        public const uint CF_UNICODETEXT = 13;
        public const uint CF_HDROP = 15;
        private const uint GMEM_MOVEABLE = 0x0002;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool AddClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        public static extern uint GetClipboardSequenceNumber();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool OpenClipboard(IntPtr hWndNewOwner);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool CloseClipboard();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool EmptyClipboard();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern uint RegisterClipboardFormat(string lpszFormat);

        [DllImport("user32.dll")]
        public static extern IntPtr GetOpenClipboardWindow();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GlobalLock(IntPtr hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalUnlock(IntPtr hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GlobalFree(IntPtr hMem);

        public static string DescribeClipboardOwner()
        {
            try
            {
                IntPtr holder = GetOpenClipboardWindow();
                if (holder == IntPtr.Zero) return "";
                uint pid;
                GetWindowThreadProcessId(holder, out pid);
                if (pid == 0) return "";
                try
                {
                    using (Process p = Process.GetProcessById((int)pid))
                    {
                        return p.ProcessName + " (PID " + pid + ")";
                    }
                }
                catch
                {
                    return "PID " + pid;
                }
            }
            catch
            {
                return "";
            }
        }

        public static bool WriteClipboardFormats(IntPtr ownerHwnd, List<KeyValuePair<uint, byte[]>> formats, out string errorDetail)
        {
            errorDetail = "";
            if (formats == null || formats.Count == 0)
            {
                errorDetail = "没有可写入的内容";
                return false;
            }

            if (!OpenClipboard(ownerHwnd))
            {
                int winErr = Marshal.GetLastWin32Error();
                string holder = DescribeClipboardOwner();
                errorDetail = string.IsNullOrEmpty(holder)
                    ? ("OpenClipboard 失败 (Win32=" + winErr + ")")
                    : ("剪贴板正被 " + holder + " 占用");
                return false;
            }

            try
            {
                if (!EmptyClipboard())
                {
                    int winErr = Marshal.GetLastWin32Error();
                    errorDetail = "EmptyClipboard 失败 (Win32=" + winErr + ")";
                    return false;
                }

                int written = 0;
                string lastSetErr = "";
                foreach (KeyValuePair<uint, byte[]> entry in formats)
                {
                    if (entry.Key == 0 || entry.Value == null || entry.Value.Length == 0) continue;

                    IntPtr hMem = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)entry.Value.Length);
                    if (hMem == IntPtr.Zero)
                    {
                        lastSetErr = "GlobalAlloc 失败";
                        continue;
                    }

                    IntPtr ptr = GlobalLock(hMem);
                    if (ptr == IntPtr.Zero)
                    {
                        GlobalFree(hMem);
                        lastSetErr = "GlobalLock 失败";
                        continue;
                    }

                    try
                    {
                        Marshal.Copy(entry.Value, 0, ptr, entry.Value.Length);
                    }
                    finally
                    {
                        GlobalUnlock(hMem);
                    }

                    IntPtr res = SetClipboardData(entry.Key, hMem);
                    if (res == IntPtr.Zero)
                    {
                        int err = Marshal.GetLastWin32Error();
                        GlobalFree(hMem);
                        lastSetErr = "SetClipboardData(" + entry.Key + ") 失败 (Win32=" + err + ")";
                    }
                    else
                    {
                        written++;
                    }
                }

                if (written > 0) return true;
                errorDetail = string.IsNullOrEmpty(lastSetErr) ? "写入剪贴板失败" : lastSetErr;
                return false;
            }
            finally
            {
                CloseClipboard();
            }
        }

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern void SwitchToThisWindow(IntPtr hWnd, bool altTab);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT point);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        public static extern uint GetDoubleClickTime();

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);

        [DllImport("user32.dll")]
        public static extern IntPtr SetFocus(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern int GetDeviceCaps(IntPtr hdc, int nIndex);

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        private const uint MONITOR_DEFAULTTONEAREST = 2;

        public static bool GetCursorMonitorBounds(out RECT monitorRect, out RECT workRect)
        {
            monitorRect = new RECT();
            workRect = new RECT();
            try
            {
                POINT pt;
                if (!GetCursorPos(out pt)) return false;
                IntPtr hMon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
                if (hMon == IntPtr.Zero) return false;
                MONITORINFO info = new MONITORINFO();
                info.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (!GetMonitorInfo(hMon, ref info)) return false;
                monitorRect = info.rcMonitor;
                workRect = info.rcWork;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static double GetSystemDpiScale()
        {
            IntPtr hdc = IntPtr.Zero;
            try
            {
                hdc = GetDC(IntPtr.Zero);
                if (hdc != IntPtr.Zero)
                {
                    int dpiX = GetDeviceCaps(hdc, 88);
                    if (dpiX > 0) return dpiX / 96.0;
                }
            }
            catch
            {
            }
            finally
            {
                if (hdc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, hdc);
            }
            return 1.0;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;

        public static void BringTopmost(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
            }
            catch
            {
            }
        }

        public static void SetWindowBoundsTopmost(IntPtr hwnd, int x, int y, int width, int height, bool noActivate)
        {
            if (hwnd == IntPtr.Zero || width <= 0 || height <= 0) return;
            try
            {
                uint flags = SWP_SHOWWINDOW;
                if (noActivate) flags |= SWP_NOACTIVATE;
                SetWindowPos(hwnd, HWND_TOPMOST, x, y, width, height, flags);
            }
            catch
            {
            }
        }

        public static void ForceForeground(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                // Avoid SW_RESTORE on a non-minimized window: Windows applies
                // workspace-offset WINDOWPLACEMENT coordinates, which shifts
                // full-width panels right of left-side AppBars / sidebars.
                if (IsIconic(hwnd)) ShowWindow(hwnd, 9);
                if (GetForegroundWindow() == hwnd) return;

                IntPtr foreground = GetForegroundWindow();
                uint pid;
                uint foregroundThread = GetWindowThreadProcessId(foreground, out pid);
                uint currentThread = GetCurrentThreadId();
                bool attached = false;
                if (foregroundThread != 0 && foregroundThread != currentThread)
                {
                    attached = AttachThreadInput(foregroundThread, currentThread, true);
                }

                // A bare Alt press lets a background process pass the foreground lock.
                keybd_event(0x12, 0, 0, UIntPtr.Zero);
                keybd_event(0x12, 0, 2, UIntPtr.Zero);

                BringWindowToTop(hwnd);
                SetForegroundWindow(hwnd);
                SetFocus(hwnd);
                if (GetForegroundWindow() != hwnd)
                {
                    SwitchToThisWindow(hwnd, true);
                }

                if (attached)
                {
                    AttachThreadInput(foregroundThread, currentThread, false);
                }
            }
            catch
            {
            }
        }

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public static void SendCtrlV()
        {
            const uint keyUp = 0x0002;
            // Release held Shift/Alt so Shift+Enter paste does not trigger Ctrl+Shift+V.
            ReleaseKeyIfDown(0x10);
            ReleaseKeyIfDown(0xA0);
            ReleaseKeyIfDown(0xA1);
            ReleaseKeyIfDown(0x12);
            ReleaseKeyIfDown(0xA4);
            ReleaseKeyIfDown(0xA5);

            keybd_event(0x11, 0, 0, UIntPtr.Zero);
            keybd_event(0x56, 0, 0, UIntPtr.Zero);
            keybd_event(0x56, 0, keyUp, UIntPtr.Zero);
            keybd_event(0x11, 0, keyUp, UIntPtr.Zero);
        }

        private static void ReleaseKeyIfDown(byte vk)
        {
            if ((GetAsyncKeyState(vk) & 0x8000) != 0)
            {
                keybd_event(vk, 0, 0x0002, UIntPtr.Zero);
            }
        }

        public static bool RegisterHotkey(IntPtr hwnd, int id, uint mods, uint vk)
        {
            return RegisterHotKey(hwnd, id, mods | MOD_NOREPEAT, vk);
        }
    }
}

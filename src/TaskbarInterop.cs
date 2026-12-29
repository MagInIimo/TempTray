using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace TempTray
{
    public static class TaskbarInterop
    {
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        public const int GWL_STYLE = -16;
        public const int GWL_EXSTYLE = -20;
        public const int GWLP_HWNDPARENT = -8;
        public const int WS_CAPTION = 0x00C00000;
        public const int WS_THICKFRAME = 0x00040000;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int WS_EX_TOPMOST = 0x00000008;

        public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        public const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
        public const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
        public const uint EVENT_OBJECT_SHOW = 0x8002;
        public const uint EVENT_OBJECT_HIDE = 0x8003;
        public const uint EVENT_OBJECT_REORDER = 0x8004;
        public const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
        public const uint EVENT_OBJECT_CLOAKED = 0x8017;
        public const uint EVENT_OBJECT_UNCLOAKED = 0x8018;
        public const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        public const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
        private const int DWMWA_TRANSITIONS_FORCEDISABLED = 3;
        private const int DWMWA_CLOAKED = 14;
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        public const int DockPropOffset = 0x10000;
        public const string DockLeftPropName = "TempTray_DockLeftPx";
        public const string DockTrayLeftPropName = "TempTray_DockTrayLeftPx";
        public const string DockUpdatedMsgName = "TempTray_DockUpdated_v1";

        public delegate void WinEventDelegate(
            IntPtr hWinEventHook,
            uint eventType,
            IntPtr hwnd,
            int idObject,
            int idChild,
            uint dwEventThread,
            uint dwmsEventTime);

        private const uint GA_ROOT = 2;
        private static readonly System.Text.StringBuilder _classBuf = new System.Text.StringBuilder(128);
        private static readonly System.Text.StringBuilder _procPathBuf = new System.Text.StringBuilder(260);
        private static IntPtr _lastFullscreenHwnd = IntPtr.Zero;
        private static IntPtr _cachedCodexTrayHwnd = IntPtr.Zero;
        private static uint _dockUpdatedMsg;

        public static bool LastForegroundWasStartOverlay { get; private set; }

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, System.Text.StringBuilder lpExeName, ref int lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const uint SWP_HIDEWINDOW = 0x0080;
        public const uint SWP_FRAMECHANGED = 0x0020;

        private const int MONITOR_DEFAULTTOPRIMARY = 1;
        private const uint ABM_GETSTATE = 0x00000004;
        private const int ABS_AUTOHIDE = 0x01;
        private const uint GW_HWNDPREV = 3;

        public const int WM_MOUSEACTIVATE = 0x0021;
        public const int MA_NOACTIVATE = 3;
        public const int WM_DISPLAYCHANGE = 0x007E;
        public const int WM_SETTINGCHANGE = 0x001A;
        public const int WM_DPICHANGED = 0x02E0;

        public const int VK_LBUTTON = 0x01;
        public const int VK_RBUTTON = 0x02;
        public const int VK_MBUTTON = 0x04;
        public const int VK_ESCAPE = 0x1B;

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

            public int Width { get { return Right - Left; } }
            public int Height { get { return Bottom - Top; } }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct APPBARDATA
        {
            public uint cbSize;
            public IntPtr hWnd;
            public uint uCallbackMessage;
            public uint uEdge;
            public RECT rc;
            public IntPtr lParam;
        }

        private enum QUERY_USER_NOTIFICATION_STATE
        {
            QUNS_NOT_PRESENT = 1,
            QUNS_BUSY = 2,
            QUNS_RUNNING_D3D_FULL_SCREEN = 3,
            QUNS_PRESENTATION_MODE = 4,
            QUNS_ACCEPTS_NOTIFICATIONS = 5,
            QUNS_QUIET_TIME = 6,
            QUNS_APP = 7
        }

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        public static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr SetWinEventHook(
            uint eventMin,
            uint eventMax,
            IntPtr hmodWinEventProc,
            WinEventDelegate lpfnWinEventProc,
            uint idProcess,
            uint idThread,
            uint dwFlags);

        [DllImport("user32.dll")]
        public static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool SetPropW(IntPtr hWnd, string lpString, IntPtr hData);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern bool PtInRect(ref RECT lprc, POINT pt);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(POINT point);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
        private static extern IntPtr GetWindowLongPtr32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
        private static extern IntPtr SetWindowLongPtr32(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        public static IntPtr GetWindowOwner(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return IntPtr.Zero;
            return IntPtr.Size == 8
                ? GetWindowLongPtr64(hWnd, GWLP_HWNDPARENT)
                : GetWindowLongPtr32(hWnd, GWLP_HWNDPARENT);
        }

        public static bool SetWindowOwner(IntPtr hWnd, IntPtr owner)
        {
            if (hWnd == IntPtr.Zero) return false;
            try
            {
                if (IntPtr.Size == 8)
                    SetWindowLongPtr64(hWnd, GWLP_HWNDPARENT, owner);
                else
                    SetWindowLongPtr32(hWnd, GWLP_HWNDPARENT, owner);
                return GetWindowOwner(hWnd) == owner;
            }
            catch
            {
                return false;
            }
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern uint RegisterWindowMessage(string lpString);

        [DllImport("user32.dll")]
        public static extern uint GetDpiForWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr dpiFlag);

        [DllImport("shell32.dll")]
        private static extern UIntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE pquns);

        public static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);

        public static void ApplyToolWindowStyles(IntPtr hwnd)
        {
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            exStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);
            // Disable DWM show/hide/resize transition animations so the pill snaps crisply with zero wobble
            try
            {
                int disable = 1;
                DwmSetWindowAttribute(hwnd, DWMWA_TRANSITIONS_FORCEDISABLED, ref disable, sizeof(int));
            }
            catch
            {
            }
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        }

        public static bool IsTaskbarAutoHiddenOrOffscreen(IntPtr taskbarHwnd, RECT taskbarRect)
        {
            if (taskbarHwnd == IntPtr.Zero || !IsWindowVisible(taskbarHwnd))
                return true;
            IntPtr hMon = MonitorFromWindow(taskbarHwnd, MONITOR_DEFAULTTOPRIMARY);
            MONITORINFO mi = new MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            if (GetMonitorInfo(hMon, ref mi))
            {
                if (taskbarRect.Top >= mi.rcMonitor.Bottom - 2 ||
                    taskbarRect.Bottom <= mi.rcMonitor.Top + 2 ||
                    taskbarRect.Left >= mi.rcMonitor.Right - 2 ||
                    taskbarRect.Right <= mi.rcMonitor.Left + 2)
                {
                    return true;
                }
            }
            return false;
        }

        public static void EnsurePositionedAboveTaskbar(IntPtr myHwnd, IntPtr taskbarHwnd, int x, int y, int cx, int cy, bool moveAndSize)
        {
            uint flags = SWP_NOACTIVATE | (moveAndSize ? 0u : (SWP_NOMOVE | SWP_NOSIZE));
            IntPtr prev = GetWindow(taskbarHwnd, GW_HWNDPREV);
            if (prev == myHwnd)
            {
                SetWindowPos(myHwnd, IntPtr.Zero, x, y, cx, cy, flags | SWP_NOZORDER);
                return;
            }
            SetWindowPos(myHwnd, prev == IntPtr.Zero ? HWND_TOPMOST : prev, x, y, cx, cy, flags);
        }

        public static void PublishDockAnchor(IntPtr myHwnd, int leftPx, int trayLeftPx)
        {
            if (myHwnd == IntPtr.Zero) return;
            try
            {
                SetPropW(myHwnd, DockLeftPropName, new IntPtr(leftPx + DockPropOffset));
                SetPropW(myHwnd, DockTrayLeftPropName, new IntPtr(trayLeftPx + DockPropOffset));
            }
            catch
            {
            }
        }

        public static void NotifyCodexTrayDockUpdated()
        {
            try
            {
                if (_dockUpdatedMsg == 0)
                    _dockUpdatedMsg = RegisterWindowMessage(DockUpdatedMsgName);
                if (_dockUpdatedMsg == 0) return;

                if (_cachedCodexTrayHwnd == IntPtr.Zero || !IsWindow(_cachedCodexTrayHwnd))
                {
                    _cachedCodexTrayHwnd = IntPtr.Zero;
                    EnumWindows(delegate(IntPtr h, IntPtr lp)
                    {
                        System.Text.StringBuilder sb = new System.Text.StringBuilder(64);
                        GetWindowText(h, sb, sb.Capacity);
                        if (sb.ToString() == "CodexTray")
                        {
                            RECT r;
                            if (GetWindowRect(h, out r) && r.Width > 20 && r.Height > 16 && r.Height <= 60)
                            {
                                _cachedCodexTrayHwnd = h;
                                return false;
                            }
                        }
                        return true;
                    }, IntPtr.Zero);
                }

                if (_cachedCodexTrayHwnd != IntPtr.Zero)
                    PostMessage(_cachedCodexTrayHwnd, _dockUpdatedMsg, IntPtr.Zero, IntPtr.Zero);
            }
            catch
            {
            }
        }

        public static bool IsRelevantCloakWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            if (hwnd == _lastFullscreenHwnd) return true;
            _classBuf.Length = 0;
            GetClassName(hwnd, _classBuf, _classBuf.Capacity);
            return IsStartOrSearchShellHost(hwnd, _classBuf.ToString());
        }

        public static bool IsSystemLightTheme()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object v = key.GetValue("SystemUsesLightTheme");
                        if (v != null) return Convert.ToInt32(v) != 0;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        public static double GetTaskbarDpiScale(IntPtr taskbarHwnd)
        {
            try
            {
                if (taskbarHwnd != IntPtr.Zero)
                {
                    uint dpi = GetDpiForWindow(taskbarHwnd);
                    if (dpi >= 72 && dpi <= 480)
                        return dpi / 96.0;
                }
            }
            catch
            {
            }
            return 1.0;
        }

        public static bool TryGetTaskbarAnchors(out IntPtr taskbarHwnd, out RECT taskbarRect, out RECT trayRect)
        {
            taskbarHwnd = FindWindow("Shell_TrayWnd", null);
            taskbarRect = new RECT();
            trayRect = new RECT();

            if (taskbarHwnd == IntPtr.Zero || !IsWindowVisible(taskbarHwnd))
                return false;

            if (!GetWindowRect(taskbarHwnd, out taskbarRect))
                return false;

            if (taskbarRect.Width <= 0 || taskbarRect.Height <= 0)
                return false;

            IntPtr trayHwnd = FindWindowEx(taskbarHwnd, IntPtr.Zero, "TrayNotifyWnd", null);
            if (trayHwnd == IntPtr.Zero || !GetWindowRect(trayHwnd, out trayRect) || trayRect.Left <= taskbarRect.Left)
            {
                // Fallback: dock near right edge leaving room for tray
                trayRect.Left = taskbarRect.Right - (int)(300 * GetTaskbarDpiScale(taskbarHwnd));
                trayRect.Top = taskbarRect.Top;
                trayRect.Right = taskbarRect.Right;
                trayRect.Bottom = taskbarRect.Bottom;
            }
            return true;
        }

        private static bool IsWindowCloaked(IntPtr hwnd)
        {
            try
            {
                int cloaked = 0;
                if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0)
                    return cloaked != 0;
            }
            catch
            {
            }
            return false;
        }

        private static bool IsStartOrSearchShellHost(IntPtr hwnd, string clsName)
        {
            if (clsName != "Windows.UI.Core.CoreWindow" && clsName != "XamlExplorerHostIslandWindow")
                return false;
            IntPtr hProc = IntPtr.Zero;
            try
            {
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0) return false;
                hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (hProc == IntPtr.Zero) return false;
                _procPathBuf.Length = 0;
                int cap = _procPathBuf.Capacity;
                if (QueryFullProcessImageName(hProc, 0, _procPathBuf, ref cap) && cap > 0)
                {
                    string exe = System.IO.Path.GetFileName(_procPathBuf.ToString());
                    return string.Equals(exe, "StartMenuExperienceHost.exe", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(exe, "SearchHost.exe", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(exe, "SearchApp.exe", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(exe, "ShellExperienceHost.exe", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch
            {
            }
            finally
            {
                if (hProc != IntPtr.Zero) CloseHandle(hProc);
            }
            return false;
        }

        private static bool IsDesktopOnlyClass(string clsName)
        {
            if (string.IsNullOrEmpty(clsName)) return false;
            return clsName == "Progman" ||
                   clsName == "WorkerW" ||
                   clsName == "Shell_TrayWnd" ||
                   clsName == "Shell_SecondaryTrayWnd" ||
                   clsName == "MultitaskingViewFrame" ||
                   clsName == "TaskListThumbnailWnd";
        }

        internal static bool IsWindowsInputHostIdentity(string className, string imagePath, string windowsDirectory)
        {
            if (className != "Windows.UI.Core.CoreWindow" || string.IsNullOrEmpty(imagePath) ||
                string.IsNullOrEmpty(windowsDirectory))
                return false;

            string systemApps = System.IO.Path.Combine(windowsDirectory, "SystemApps");
            return string.Equals(imagePath, System.IO.Path.Combine(systemApps,
                       @"MicrosoftWindows.Client.CBS_cw5n1h2txyewy\TextInputHost.exe"), StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsWindowsInputHost(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            _classBuf.Length = 0;
            GetClassName(hwnd, _classBuf, _classBuf.Capacity);
            if (_classBuf.ToString() != "Windows.UI.Core.CoreWindow") return false;

            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0) return false;
            IntPtr process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (process == IntPtr.Zero) return false;
            try
            {
                _procPathBuf.Length = 0;
                int capacity = _procPathBuf.Capacity;
                return QueryFullProcessImageName(process, 0, _procPathBuf, ref capacity) &&
                       IsWindowsInputHostIdentity("Windows.UI.Core.CoreWindow", _procPathBuf.ToString(),
                           Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            }
            finally
            {
                CloseHandle(process);
            }
        }

        internal static bool? InputHostOcclusionOverride(bool isInputHost, bool sameMonitor,
                                                        bool taskbarLeft, bool taskbarMiddle, bool taskbarRight,
                                                        bool hostLeft, bool hostMiddle, bool hostRight, bool wasHidden)
        {
            // The input switcher uses a monitor-sized host even when only a small flyout is drawn.
            // Preserve state only when every sample belongs to the taskbar or this exact host,
            // on the same monitor. Unrelated coverage falls through to normal fullscreen policy.
            return isInputHost && sameMonitor &&
                   (taskbarLeft || hostLeft) && (taskbarMiddle || hostMiddle) && (taskbarRight || hostRight)
                ? (bool?)wasHidden : null;
        }

        private static bool IsExplorerInputSwitchClass(string className)
        {
            return className == "Shell_InputSwitchDismissOverlay" ||
                   className == "Shell_InputSwitchTopLevelWindow";
        }

        internal static bool IsExplorerInputSwitchSurfaceIdentity(string className, string imagePath, string windowsDirectory,
                    uint overlayPid, uint taskbarPid, bool sameMonitor)
        {
            return sameMonitor && overlayPid != 0 && overlayPid == taskbarPid &&
                   IsExplorerInputSwitchClass(className) &&
                   !string.IsNullOrEmpty(imagePath) && !string.IsNullOrEmpty(windowsDirectory) &&
                   string.Equals(imagePath, System.IO.Path.Combine(windowsDirectory, "explorer.exe"),
                       StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsExplorerInputSwitchSurface(IntPtr hwnd, IntPtr monitor, uint taskbarPid)
        {
            if (hwnd == IntPtr.Zero || monitor == IntPtr.Zero || taskbarPid == 0) return false;
            _classBuf.Length = 0;
            GetClassName(hwnd, _classBuf, _classBuf.Capacity);
            string className = _classBuf.ToString();
            if (!IsExplorerInputSwitchClass(className)) return false;
            bool sameMonitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTOPRIMARY) == monitor;
            if (!sameMonitor) return false;

            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0 || pid != taskbarPid) return false;
            IntPtr process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (process == IntPtr.Zero) return false;
            try
            {
                _procPathBuf.Length = 0;
                int capacity = _procPathBuf.Capacity;
                return QueryFullProcessImageName(process, 0, _procPathBuf, ref capacity) &&
                       IsExplorerInputSwitchSurfaceIdentity(className,
                           _procPathBuf.ToString(), Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                           pid, taskbarPid, sameMonitor);
            }
            finally
            {
                CloseHandle(process);
            }
        }

        internal static bool? InputSwitchSurfaceOcclusionOverride(bool taskbarLeft, bool taskbarMiddle, bool taskbarRight,
                    bool overlayLeft, bool overlayMiddle, bool overlayRight, bool wasHidden)
        {
            // Explorer's input-switch top-level and transparent dismiss surfaces can cover the taskbar while the
            // previously active app remains foreground. Only exact verified surfaces on the
            // taskbar monitor counts, and unrelated physical coverage still follows normal policy.
            return (overlayLeft || overlayMiddle || overlayRight) &&
                   (taskbarLeft || overlayLeft) && (taskbarMiddle || overlayMiddle) && (taskbarRight || overlayRight)
                ? (bool?)wasHidden : null;
        }

        private static bool IsPointOnTaskbar(int x, int y, IntPtr taskbarHwnd, uint ignorePid, out IntPtr root)
        {
            POINT pt;
            pt.X = x;
            pt.Y = y;
            IntPtr hit = WindowFromPoint(pt);
            root = hit == IntPtr.Zero ? IntPtr.Zero : GetAncestor(hit, GA_ROOT);
            if (hit == IntPtr.Zero) return false;
            uint pid;
            GetWindowThreadProcessId(hit, out pid);
            if (pid == ignorePid) return true; // TempTray's own window sits on top of the taskbar, not a fullscreen game
            return root == taskbarHwnd;
        }

        public static bool IsTaskbarHiddenOrObscured(IntPtr taskbarHwnd, RECT taskbarRect, bool checkFullscreen, bool prevHidden, uint myPid)
        {
            LastForegroundWasStartOverlay = false;
            if (taskbarHwnd == IntPtr.Zero || !IsWindowVisible(taskbarHwnd))
                return true;

            IntPtr hMon = MonitorFromWindow(taskbarHwnd, MONITOR_DEFAULTTOPRIMARY);
            MONITORINFO mi = new MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            if (GetMonitorInfo(hMon, ref mi))
            {
                // Detect auto-hidden taskbar slid off the bottom/top edge
                if (taskbarRect.Top >= mi.rcMonitor.Bottom - 2 ||
                    taskbarRect.Bottom <= mi.rcMonitor.Top + 2 ||
                    taskbarRect.Left >= mi.rcMonitor.Right - 2 ||
                    taskbarRect.Right <= mi.rcMonitor.Left + 2)
                {
                    return true;
                }

                if (checkFullscreen)
                {
                    // 1) Physical ground truth: if NONE of 3 sample points along the taskbar actually hit Shell_TrayWnd,
                    //    something (fullscreen game, borderless app, exclusive overlay) is physically covering the taskbar!
                    int midY = (taskbarRect.Top + taskbarRect.Bottom) / 2;
                    int xLeft = taskbarRect.Left + Math.Min(80, Math.Max(12, taskbarRect.Width / 8));
                    int xMid = (taskbarRect.Left + taskbarRect.Right) / 2;
                    int xRight = taskbarRect.Right - Math.Min(28, Math.Max(10, taskbarRect.Width / 20));
                    IntPtr rootL, rootM, rootR;
                    bool hitL = IsPointOnTaskbar(xLeft, midY, taskbarHwnd, myPid, out rootL);
                    bool hitM = IsPointOnTaskbar(xMid, midY, taskbarHwnd, myPid, out rootM);
                    bool hitR = IsPointOnTaskbar(xRight, midY, taskbarHwnd, myPid, out rootR);
                    bool taskbarPhysicallyVisible = hitL || hitM || hitR;

                    // Inspect only missed sample roots, avoiding duplicate process queries.
                    uint taskbarPid = 0;
                    if (!(hitL && hitM && hitR)) GetWindowThreadProcessId(taskbarHwnd, out taskbarPid);
                    bool surfaceL = !hitL && IsExplorerInputSwitchSurface(rootL, hMon, taskbarPid);
                    bool surfaceM = !hitM && (rootM == rootL && !hitL ? surfaceL : IsExplorerInputSwitchSurface(rootM, hMon, taskbarPid));
                    bool surfaceR = !hitR && (rootR == rootL && !hitL ? surfaceL :
                        rootR == rootM && !hitM ? surfaceM : IsExplorerInputSwitchSurface(rootR, hMon, taskbarPid));
                    bool? surfaceOverride = InputSwitchSurfaceOcclusionOverride(hitL, hitM, hitR,
                        surfaceL, surfaceM, surfaceR, prevHidden);
                    if (surfaceOverride.HasValue)
                        return surfaceOverride.Value;

                    IntPtr fg = GetForegroundWindow();
                    bool? inputHostOverride = InputHostOcclusionOverride(IsWindowsInputHost(fg),
                        fg != IntPtr.Zero && MonitorFromWindow(fg, MONITOR_DEFAULTTOPRIMARY) == hMon,
                        hitL, hitM, hitR, rootL == fg, rootM == fg, rootR == fg, prevHidden);
                    if (inputHostOverride.HasValue)
                        return inputHostOverride.Value;

                    if (!taskbarPhysicallyVisible)
                        return true;

                    // 2) Active foreground window check
                    if (fg == IntPtr.Zero)
                        return prevHidden; // never flicker during exclusive DX mode switches

                    if (fg == taskbarHwnd)
                    {
                        _lastFullscreenHwnd = IntPtr.Zero;
                        return false;
                    }

                    uint fgPid;
                    GetWindowThreadProcessId(fg, out fgPid);
                    if (fgPid == myPid)
                        return false;

                    _classBuf.Length = 0;
                    GetClassName(fg, _classBuf, _classBuf.Capacity);
                    string clsName = _classBuf.ToString();

                    if (IsDesktopOnlyClass(clsName))
                    {
                        _lastFullscreenHwnd = IntPtr.Zero;
                        return false;
                    }

                    // If all 3 points physically hit the taskbar AND Shell_TrayWnd is already above the foreground window,
                    // show immediately (0 ms) — avoids Firefox fullscreen-exit blink while fgRect finishes shrinking!
                    if (hitL && hitM && hitR && IsWindowAboveAnother(taskbarHwnd, fg))
                    {
                        if (IsStartOrSearchShellHost(fg, clsName))
                            LastForegroundWasStartOverlay = true;
                        else
                            _lastFullscreenHwnd = IntPtr.Zero;
                        return false;
                    }

                    if (!IsWindowVisible(fg) || IsIconic(fg) || IsWindowCloaked(fg))
                        return false;

                    IntPtr fgMon = MonitorFromWindow(fg, MONITOR_DEFAULTTOPRIMARY);
                    if (fgMon != hMon)
                        return false;

                    RECT fgRect;
                    if (GetWindowRect(fg, out fgRect))
                    {
                        // 2px tolerance handles DPI rounding on borderless fullscreen windows / F11 video players.
                        bool coversMonitor =
                            fgRect.Left <= mi.rcMonitor.Left + 2 &&
                            fgRect.Top <= mi.rcMonitor.Top + 2 &&
                            fgRect.Right >= mi.rcMonitor.Right - 2 &&
                            fgRect.Bottom >= mi.rcMonitor.Bottom - 2;
                        if (coversMonitor)
                        {
                            _lastFullscreenHwnd = fg;
                            return true;
                        }
                    }

                    // Pressing Win / opening Start Menu or Search reveals the taskbar right over fullscreen games:
                    // show TempTray immediately without clearing _lastFullscreenHwnd so closing Start hides it instantly!
                    if (IsStartOrSearchShellHost(fg, clsName))
                    {
                        LastForegroundWasStartOverlay = true;
                        return false;
                    }

                    // 3) Exclusive fullscreen / stretched 4:3 games (even ones that keep WS_CAPTION!)
                    QUERY_USER_NOTIFICATION_STATE state;
                    if (SHQueryUserNotificationState(out state) == 0 &&
                        state == QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN)
                    {
                        if (fg == _lastFullscreenHwnd)
                            return true;

                        // If it's a non-Start overlay (Game Bar / CoreWindow) during a fullscreen game, keep hidden!
                        if (clsName == "Windows.UI.Core.CoreWindow" || clsName == "ForegroundStaging")
                            return prevHidden;

                        int style = GetWindowLong(fg, GWL_STYLE);
                        bool hasDesktopChrome = ((style & WS_CAPTION) == WS_CAPTION) || ((style & WS_THICKFRAME) == WS_THICKFRAME);
                        if (!hasDesktopChrome)
                        {
                            _lastFullscreenHwnd = fg;
                            return true;
                        }
                    }
                    else
                    {
                        _lastFullscreenHwnd = IntPtr.Zero;
                    }
                }
            }
            return false;
        }

        public static bool IsWindowAboveAnother(IntPtr hwndTop, IntPtr hwndBottom)
        {
            IntPtr cur = hwndBottom;
            int guard = 0;
            while (cur != IntPtr.Zero && guard < 512)
            {
                cur = GetWindow(cur, GW_HWNDPREV);
                if (cur == hwndTop) return true;
                guard++;
            }
            return false;
        }

        public static bool RunAutostartTask()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe", "/Run /TN \"TempTray\"");
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return false;
                    p.WaitForExit(5000);
                    return p.ExitCode == 0;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool IsAutostartTaskInstalled()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe", "/Query /TN \"TempTray\"");
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return false;
                    p.WaitForExit(3000);
                    return p.ExitCode == 0;
                }
            }
            catch
            {
                return false;
            }
        }

        private const string RunKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        private const string StartupApprovedRunKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        public const string StartupRunValueName = "TempTray";

        public static bool IsRunEntryInstalled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath))
                {
                    if (key == null) return false;
                    string val = key.GetValue(StartupRunValueName) as string;
                    return !string.IsNullOrWhiteSpace(val);
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool IsStartupApprovedEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(StartupApprovedRunKeyPath))
                {
                    if (key == null) return true;
                    byte[] data = key.GetValue(StartupRunValueName) as byte[];
                    if (data == null || data.Length == 0) return true;
                    // Windows convention: even first byte (0x02/0x06) = Enabled, odd (0x03/0x07) = Disabled
                    return (data[0] & 0x01) == 0;
                }
            }
            catch
            {
                return true;
            }
        }

        public static bool IsAutostartEnabledFast()
        {
            return IsRunEntryInstalled() && IsStartupApprovedEnabled();
        }

        public static bool SetRunEntryEnabled(string exePath, bool enabled, out string error)
        {
            error = "";
            try
            {
                using (RegistryKey runKey = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (runKey == null) { error = "Не удалось открыть HKCU\\...\\Run"; return false; }
                    runKey.SetValue(StartupRunValueName, "\"" + exePath + "\" --startup", RegistryValueKind.String);
                }

                using (RegistryKey appKey = Registry.CurrentUser.CreateSubKey(StartupApprovedRunKeyPath))
                {
                    if (appKey == null) { error = "Не удалось открыть StartupApproved\\Run"; return false; }
                    byte[] state = new byte[12];
                    if (enabled)
                    {
                        state[0] = 0x02;
                    }
                    else
                    {
                        state[0] = 0x03;
                        byte[] ft = BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc());
                        Array.Copy(ft, 0, state, 4, 8);
                    }
                    appKey.SetValue(StartupRunValueName, state, RegistryValueKind.Binary);
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static void RemoveStartupRegistryEntries()
        {
            try
            {
                using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (runKey != null) runKey.DeleteValue(StartupRunValueName, false);
                }
            }
            catch { }
            try
            {
                using (RegistryKey appKey = Registry.CurrentUser.OpenSubKey(StartupApprovedRunKeyPath, true))
                {
                    if (appKey != null) appKey.DeleteValue(StartupRunValueName, false);
                }
            }
            catch { }
        }

        public static bool RegisterAutostartTaskElevated(string exePath, out string error)
        {
            error = "";
            string xmlPath = null;
            try
            {
                string workDir = System.IO.Path.GetDirectoryName(exePath) ?? "";
                string userId = System.Security.Principal.WindowsIdentity.GetCurrent().Name;
                string xmlUser = System.Security.SecurityElement.Escape(userId);
                string xmlExe = System.Security.SecurityElement.Escape(exePath);
                string xmlDir = System.Security.SecurityElement.Escape(workDir);

                // On-demand elevated task WITHOUT LogonTrigger: actual login startup is controlled natively
                // via HKCU\...\Run + Task Manager Startup apps (StartupApproved\Run) for true two-way sync!
                string xml =
                    "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                    "<Task version=\"1.4\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                    "  <RegistrationInfo>\r\n" +
                    "    <Description>TempTray — виджет температуры CPU и GPU в панели задач</Description>\r\n" +
                    "    <URI>\\TempTray</URI>\r\n" +
                    "  </RegistrationInfo>\r\n" +
                    "  <Principals>\r\n" +
                    "    <Principal id=\"Author\">\r\n" +
                    "      <UserId>" + xmlUser + "</UserId>\r\n" +
                    "      <LogonType>InteractiveToken</LogonType>\r\n" +
                    "      <RunLevel>HighestAvailable</RunLevel>\r\n" +
                    "    </Principal>\r\n" +
                    "  </Principals>\r\n" +
                    "  <Settings>\r\n" +
                    "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
                    "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
                    "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
                    "    <AllowHardTerminate>true</AllowHardTerminate>\r\n" +
                    "    <StartWhenAvailable>false</StartWhenAvailable>\r\n" +
                    "    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n" +
                    "    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n" +
                    "    <Enabled>true</Enabled>\r\n" +
                    "    <Hidden>false</Hidden>\r\n" +
                    "    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n" +
                    "    <Priority>7</Priority>\r\n" +
                    "    <RestartOnFailure>\r\n" +
                    "      <Interval>PT1M</Interval>\r\n" +
                    "      <Count>3</Count>\r\n" +
                    "    </RestartOnFailure>\r\n" +
                    "  </Settings>\r\n" +
                    "  <Actions Context=\"Author\">\r\n" +
                    "    <Exec>\r\n" +
                    "      <Command>" + xmlExe + "</Command>\r\n" +
                    "      <WorkingDirectory>" + xmlDir + "</WorkingDirectory>\r\n" +
                    "    </Exec>\r\n" +
                    "  </Actions>\r\n" +
                    "</Task>\r\n";

                xmlPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "temptray_task_" + Guid.NewGuid().ToString("N") + ".xml");
                System.IO.File.WriteAllText(xmlPath, xml, System.Text.Encoding.Unicode);

                ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe",
                    "/Create /TN \"TempTray\" /XML \"" + xmlPath + "\" /F");
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) { error = "Не удалось запустить schtasks"; return false; }
                    string err = p.StandardError.ReadToEnd();
                    p.WaitForExit(5000);
                    if (p.ExitCode != 0)
                    {
                        error = string.IsNullOrEmpty(err) ? ("Exit code " + p.ExitCode) : err.Trim();
                        return false;
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                if (xmlPath != null)
                {
                    try { System.IO.File.Delete(xmlPath); } catch { }
                }
            }
        }

        public static bool DeleteAutostartTaskElevated(out string error)
        {
            error = "";
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe", "/Delete /TN \"TempTray\" /F");
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) { error = "Не удалось запустить schtasks"; return false; }
                    string err = p.StandardError.ReadToEnd();
                    p.WaitForExit(5000);
                    if (p.ExitCode != 0)
                    {
                        error = string.IsNullOrEmpty(err) ? ("Exit code " + p.ExitCode) : err.Trim();
                        return false;
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}

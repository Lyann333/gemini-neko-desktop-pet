using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace GeminiNekoPet.Services;

public record ActiveWindowInfo(string ProcessName, string WindowTitle, string ActivityKind);

public static class SystemAwarenessService
{
    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO
    {
        public uint cbSize;
        public uint dwTime;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int pquns);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    private const int GWL_STYLE = -16;
    private const int WS_CAPTION = 0x00C00000;
    private const int WS_THICKFRAME = 0x00040000;
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const int QUNS_RUNNING_D3D_FULL_SCREEN = 3;
    private const int QUNS_PRESENTATION_MODE = 4;
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOACTIVATE = 0x0010;

    public static void EnsureTopmostNoActivate(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero)
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    public static ActiveWindowInfo GetActiveWindowContext()
    {
        try
        {
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero)
                return new ActiveWindowInfo("explorer", "桌面", "desktop");

            var sb = new StringBuilder(256);
            GetWindowText(hwnd, sb, sb.Capacity);
            string title = sb.ToString().Trim();

            GetWindowThreadProcessId(hwnd, out uint pid);
            string proc = "";
            try
            {
                if (pid > 0)
                {
                    using var p = Process.GetProcessById((int)pid);
                    proc = p.ProcessName.ToLowerInvariant();
                }
            }
            catch { }

            string kind = ClassifyActivity(proc, title);
            return new ActiveWindowInfo(proc, string.IsNullOrEmpty(title) ? "桌面" : title, kind);
        }
        catch
        {
            return new ActiveWindowInfo("", "桌面", "desktop");
        }
    }

    private static string ClassifyActivity(string proc, string title)
    {
        string lowTitle = title.ToLowerInvariant();
        if (proc.Contains("antigravity") || proc.Contains("code") || proc.Contains("cursor") ||
            proc.Contains("devenv") || proc.Contains("rider") || proc.Contains("idea") ||
            proc.Contains("pycharm") || proc.Contains("webstorm") || proc.Contains("windsurf"))
            return "coding";

        if (proc.Contains("windowsterminal") || proc.Contains("powershell") || proc.Contains("cmd") || proc.Contains("wt"))
            return "terminal";

        if (lowTitle.Contains("bilibili") || lowTitle.Contains("哔哩哔哩") || lowTitle.Contains("youtube") ||
            lowTitle.Contains("爱奇艺") || lowTitle.Contains("腾讯视频") || proc.Contains("potplayer") || proc.Contains("vlc"))
            return "video";

        if (proc.Contains("steam") || proc.Contains("yuanshen") || proc.Contains("starrail") ||
            proc.Contains("valorant") || proc.Contains("league") || proc.Contains("minecraft") ||
            lowTitle.Contains("game") || lowTitle.Contains("游戏"))
            return "gaming";

        if (proc.Contains("wechat") || proc.Contains("weixin") || proc.Contains("qq") ||
            proc.Contains("telegram") || proc.Contains("discord") || proc.Contains("feishu") || proc.Contains("dingtalk"))
            return "chatting";

        if (proc.Contains("winword") || proc.Contains("excel") || proc.Contains("powerpnt") ||
            proc.Contains("wps") || proc.Contains("obsidian") || proc.Contains("notion") || proc.Contains("typora"))
            return "writing";

        if (proc.Contains("chrome") || proc.Contains("msedge") || proc.Contains("firefox") || proc.Contains("brave"))
            return "browsing";

        if (proc == "explorer" || proc == "shellexperiencehost" || proc == "searchhost" || string.IsNullOrEmpty(proc))
            return "desktop";

        return "other";
    }

    public static bool IsFullscreenAppRunning(IntPtr selfHwnd)
    {
        try
        {
            var fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == selfHwnd) return false;

            // Only hide when the fullscreen app is on the SAME monitor as the pet
            var fgScreen = Screen.FromHandle(fg);
            if (selfHwnd != IntPtr.Zero)
            {
                var selfScreen = Screen.FromHandle(selfHwnd);
                if (!string.Equals(fgScreen.DeviceName, selfScreen.DeviceName, StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            // Ignore Windows 10/11 desktop, taskbar, Start menu, Search, Alt+Tab & shell overlays
            var cls = new StringBuilder(128);
            GetClassName(fg, cls, cls.Capacity);
            string className = cls.ToString();
            if (className is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
                or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow"
                or "MultitaskingViewFrame" or "ForegroundStaging" or "Shell_InputSwitchTopLevelWindow"
                or "NotifyIconOverflowWindow" or "TaskListThumbnailWnd" or "ImmersiveLauncher")
                return false;

            GetWindowThreadProcessId(fg, out uint pid);
            if (pid > 0)
            {
                try
                {
                    using var p = Process.GetProcessById((int)pid);
                    string proc = p.ProcessName.ToLowerInvariant();
                    if (proc is "explorer" or "searchhost" or "startmenuexperiencehost" or "shellexperiencehost"
                        or "lockapp" or "textinputhost" or "screenclippinghost" or "snippingtool" or "gemininekopet")
                        return false;
                }
                catch { }
            }

            // Use DWM visible bounds (excludes invisible 8px Win11 drop-shadow borders)
            if (DwmGetWindowAttribute(fg, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT rect, Marshal.SizeOf<RECT>()) != 0)
            {
                if (!GetWindowRect(fg, out rect)) return false;
            }

            var bounds = fgScreen.Bounds;
            var workArea = fgScreen.WorkingArea;
            int w = rect.Right - rect.Left;
            int h = rect.Bottom - rect.Top;

            bool coversFullMonitor =
                w >= bounds.Width - 2 && h >= bounds.Height - 2 &&
                rect.Left <= bounds.Left + 2 && rect.Top <= bounds.Top + 2;
            if (!coversFullMonitor) return false;

            // True Direct3D fullscreen game or PowerPoint presentation mode
            if (SHQueryUserNotificationState(out int qstate) == 0 &&
                (qstate == QUNS_RUNNING_D3D_FULL_SCREEN || qstate == QUNS_PRESENTATION_MODE))
                return true;

            int style = GetWindowLong32(fg, GWL_STYLE);
            // Ignore standard windows with a visible title bar + resize frame
            if ((style & WS_CAPTION) == WS_CAPTION && (style & WS_THICKFRAME) == WS_THICKFRAME)
                return false;

            // Crucial Win11 fix: borderless maximized apps (Chrome/Edge/Electron/VSCode/Antigravity/WeChat)
            // have IsZoomed == true. Never treat a normal maximized window as fullscreen!
            // (Only if taskbar is visibly present AND the window covers right over the taskbar is it true fullscreen video.)
            if (IsZoomed(fg))
            {
                bool hasVisibleTaskbar = (bounds.Height - workArea.Height) >= 20 || (bounds.Width - workArea.Width) >= 20;
                bool coversTaskbar = hasVisibleTaskbar &&
                                     (rect.Bottom >= bounds.Bottom - 2 && workArea.Bottom < bounds.Bottom - 16);
                if (!coversTaskbar)
                    return false;
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    public static uint GetIdleMilliseconds()
    {
        try
        {
            var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
            if (GetLastInputInfo(ref info))
            {
                return unchecked((uint)Environment.TickCount - info.dwTime);
            }
        }
        catch { }
        return 0;
    }

    public static (int X, int Y) GetCursorScreenPoint()
    {
        if (GetCursorPos(out POINT pt))
            return (pt.X, pt.Y);
        var p = Cursor.Position;
        return (p.X, p.Y);
    }

    public static bool IsOnBatteryPower()
    {
        try
        {
            return SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline;
        }
        catch
        {
            return false;
        }
    }
}

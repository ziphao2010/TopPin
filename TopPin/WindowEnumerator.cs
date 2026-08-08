using System.Drawing;
using System.Text;

namespace TopPin;

public static class WindowEnumerator
{
    private static readonly uint OwnPid = (uint)Environment.ProcessId;
    private static readonly IntPtr DesktopHwnd = Win32.FindWindow("Progman", null);

    public static List<WindowInfo> Enumerate()
    {
        var list = new List<WindowInfo>();
        Win32.EnumWindows((hwnd, _) =>
        {
            if (TryBuild(hwnd) is { } info)
                list.Add(info);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public static WindowInfo? TryBuild(IntPtr hwnd)
    {
        if (hwnd == DesktopHwnd) return null;
        if (!Win32.IsWindowVisible(hwnd)) return null;
        if (IsCloaked(hwnd)) return null;
        if ((Win32.GetWindowLong(hwnd, Win32.GWL_EXSTYLE) & Win32.WS_EX_TOOLWINDOW) != 0) return null;

        var title = GetTitle(hwnd);
        if (string.IsNullOrWhiteSpace(title)) return null;

        Win32.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == OwnPid) return null;

        var path = GetProcessPath(pid);
        if (path is null) return null;

        return new WindowInfo { Hwnd = hwnd, Title = title.Trim(), ProcessId = pid, ProcessPath = path };
    }

    public static Bitmap? TryGetIcon(WindowInfo w)
    {
        try
        {
            using var icon = Icon.ExtractAssociatedIcon(w.ProcessPath);
            return icon is null ? null : new Bitmap(icon.ToBitmap(), new Size(16, 16));
        }
        catch
        {
            return null;
        }
    }

    private static bool IsCloaked(IntPtr hwnd)
        => Win32.DwmGetWindowAttribute(hwnd, Win32.DWMWA_CLOAKED, out bool cloaked, sizeof(bool)) == 0 && cloaked;

    private static string GetTitle(IntPtr hwnd)
    {
        int length = Win32.GetWindowTextLength(hwnd);
        if (length <= 0) return string.Empty;
        var buffer = new char[length + 1];
        Win32.GetWindowText(hwnd, buffer, buffer.Length);
        return new string(buffer).TrimEnd('\0');
    }

    private static string? GetProcessPath(uint pid)
    {
        var handle = Win32.OpenProcess(Win32.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            uint size = (uint)sb.Capacity;
            return Win32.QueryFullProcessImageName(handle, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally
        {
            Win32.CloseHandle(handle);
        }
    }
}

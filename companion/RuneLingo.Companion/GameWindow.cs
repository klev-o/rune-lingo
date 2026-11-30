using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RuneLingo.Companion;

internal sealed class GameWindow
{
    private nint lastWindow;
    private nint lastGame;
    private uint lastProcess;
    private uint lastGameProcess;
    private bool isGame;

    public bool TryGetForeground(out nint window, out Rectangle area)
    {
        window = GetForegroundWindow();
        area = Rectangle.Empty;
        if (!IsGameWindow(window))
        {
            window = 0;
            return false;
        }
        if (!TryGetClientArea(window, out area))
            return false;
        lastGame = window;
        lastGameProcess = lastProcess;
        return true;
    }

    public bool TryGetRecentArea(out Rectangle area) => TryGetRecentWindow(out _, out area);

    public bool TryGetRecentWindow(out nint window, out Rectangle area)
    {
        window = lastGame;
        area = Rectangle.Empty;
        if (window == 0 || GetWindowThreadProcessId(window, out var processId) == 0 || processId != lastGameProcess ||
            !IsWindowVisible(window) || !TryGetClientArea(window, out area))
            return false;
        const int cloakedAttribute = 14;
        return DwmGetWindowAttribute(window, cloakedAttribute, out var cloaked, sizeof(int)) < 0 || cloaked == 0;
    }

    public static bool IsForeground(nint window) => GetForegroundWindow() == window;

    private bool IsGameWindow(nint window)
    {
        if (window == 0 || GetWindowThreadProcessId(window, out var processId) == 0)
            return false;
        if (window == lastWindow && processId == lastProcess)
            return isGame;

        lastWindow = window;
        lastProcess = processId;
        try
        {
            using var process = Process.GetProcessById((int)processId);
            isGame = process.ProcessName.ToLowerInvariant() is "wow" or "wowb" or "wowforever";
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception)
        {
            isGame = false;
        }
        return isGame;
    }

    private static bool TryGetClientArea(nint window, out Rectangle area)
    {
        area = Rectangle.Empty;
        var origin = new NativePoint();
        if (IsIconic(window) || !GetClientRect(window, out var bounds) || !ClientToScreen(window, ref origin) ||
            bounds.Right <= 0 || bounds.Bottom <= 0)
            return false;
        area = new Rectangle(origin.X, origin.Y, bounds.Right, bounds.Bottom);
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(nint window);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(nint window, out NativeRect bounds);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClientToScreen(nint window, ref NativePoint point);
}

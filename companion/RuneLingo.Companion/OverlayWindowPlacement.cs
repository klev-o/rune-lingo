using System.Runtime.InteropServices;

namespace RuneLingo.Companion;

internal static class OverlayWindowPlacement
{
    public static bool KeepAbove(nint overlay, nint game, nint peer = 0)
    {
        if (!IsWindow(game))
            return false;
        const uint previousWindow = 3;
        var aboveGame = GetWindow(game, previousWindow);
        if (aboveGame == overlay || (peer != 0 && aboveGame == peer && GetWindow(peer, previousWindow) == overlay))
            return true;
        for (var index = 0; index < 64 && aboveGame != 0 && !IsWindowVisible(aboveGame); index++)
        {
            if (aboveGame == overlay)
                return true;
            aboveGame = GetWindow(aboveGame, previousWindow);
        }

        const uint noResize = 0x0001, noMove = 0x0002, noActivate = 0x0010, noOwnerReorder = 0x0200;
        const uint flags = noResize | noMove | noActivate | noOwnerReorder;
        if (SetWindowPos(overlay, aboveGame, 0, 0, 0, 0, flags))
            return true;

        // Keep the foreground fallback for desktops that deny ordering relative to a particular window.
        return GameWindow.IsForeground(game) && SetWindowPos(overlay, -1, 0, 0, 0, 0, flags);
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(nint window);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetWindow(nint window, uint command);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);

}

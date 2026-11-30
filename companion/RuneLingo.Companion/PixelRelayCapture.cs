using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using RuneLingo.Core;

namespace RuneLingo.Companion;

internal sealed class PixelRelayCapture : IChatCapture
{
    private static readonly Size StripSize = new(PixelRelayProtocol.Width, PixelRelayProtocol.Height);
    private static readonly Size LocatorSize = new(PixelRelayProtocol.LocatorWidth, PixelRelayProtocol.LocatorHeight);
    private readonly PixelRelayReceiver receiver = new();
    private readonly byte[] pixels = new byte[PixelRelayProtocol.Width * PixelRelayProtocol.Height * 4];
    private readonly byte[] locatorPixels = new byte[PixelRelayProtocol.LocatorWidth * PixelRelayProtocol.LocatorHeight * 4];
    private nint lastWindow;
    private uint lastProcess;
    private bool isGame;

    public PixelCaptureState State { get; private set; }
    public int Received { get; private set; }
    public int Rejected => receiver.RejectedFrames;
    public int Incomplete => receiver.IncompleteMessages;

    public Task<IReadOnlyList<ChatMessage>> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<ChatMessage>>(Read());
    }

    private IReadOnlyList<ChatMessage> Read()
    {
        var window = GetForegroundWindow();
        if (!IsGameWindow(window))
        {
            State = PixelCaptureState.WaitingForGame;
            return [];
        }
        if (!TryGetClientArea(window, out var area))
        {
            State = PixelCaptureState.Unavailable;
            return [];
        }

        try
        {
            if (!TryLocate(window, area, out var region))
            {
                State = PixelCaptureState.NoStrip;
                return [];
            }
            if (!Capture(window, region, pixels))
            {
                State = PixelCaptureState.Unavailable;
                return [];
            }
            if (GetForegroundWindow() != window)
            {
                State = PixelCaptureState.WaitingForGame;
                return [];
            }
        }
        catch (ExternalException)
        {
            State = PixelCaptureState.Unavailable;
            return [];
        }

        Span<byte> frame = stackalloc byte[PixelRelayProtocol.FrameLength];
        if (!PixelRelayProtocol.TryReadPixels(pixels, StripSize.Width * 4, frame))
        {
            State = PixelCaptureState.NoStrip;
            return [];
        }
        var decoded = receiver.ReadFrame(frame, out var message);
        State = decoded switch
        {
            RelayFrameState.Connected => PixelCaptureState.Connected,
            RelayFrameState.Corrupt => PixelCaptureState.Corrupt,
            RelayFrameState.UnsupportedVersion => PixelCaptureState.VersionMismatch,
            _ => PixelCaptureState.NoStrip
        };
        if (message is null)
            return [];
        Received++;
        return [message];
    }

    private bool TryLocate(nint window, Rectangle area, out Rectangle region)
    {
        var upper = new Rectangle(area.Location, LocatorSize);
        var lower = new Rectangle(area.Right - LocatorSize.Width, area.Bottom - LocatorSize.Height,
            LocatorSize.Width, LocatorSize.Height);
        if (TryReadLocator(window, upper, area, out region))
            return true;
        return TryReadLocator(window, lower, area, out region);
    }

    private bool TryReadLocator(nint window, Rectangle locator, Rectangle area, out Rectangle region)
    {
        region = Rectangle.Empty;
        if (!Capture(window, locator, locatorPixels) ||
            !PixelRelayProtocol.TryReadLocator(locatorPixels, LocatorSize.Width * 4, out var x, out var y) ||
            x > area.Width - StripSize.Width || y > area.Height - StripSize.Height)
            return false;
        region = new Rectangle(area.X + x, area.Y + y, StripSize.Width, StripSize.Height);
        return !region.IntersectsWith(locator);
    }

    private static bool Capture(nint window, Rectangle region, byte[] target)
    {
        if (GetForegroundWindow() != window || !Screen.FromRectangle(region).Bounds.Contains(region))
            return false;

        using var bitmap = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppRgb);
        using (var graphics = Graphics.FromImage(bitmap))
            graphics.CopyFromScreen(region.Location, Point.Empty, region.Size, CopyPixelOperation.SourceCopy);
        var bounds = new Rectangle(Point.Empty, region.Size);
        var bits = bitmap.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try
        {
            if (bits.Stride != region.Width * 4)
                return false;
            Marshal.Copy(bits.Scan0, target, 0, target.Length);
            return true;
        }
        finally
        {
            bitmap.UnlockBits(bits);
        }
    }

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
        if (!GetClientRect(window, out var bounds) || !ClientToScreen(window, ref origin) ||
            bounds.Right < StripSize.Width || bounds.Bottom < StripSize.Height + LocatorSize.Height * 2)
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
    private static extern bool GetClientRect(nint window, out NativeRect bounds);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClientToScreen(nint window, ref NativePoint point);
}

internal enum PixelCaptureState { WaitingForGame, Unavailable, NoStrip, Corrupt, VersionMismatch, Connected }

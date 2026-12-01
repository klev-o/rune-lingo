using System.Drawing.Imaging;
using System.Diagnostics;
using System.Runtime.InteropServices;
using RuneLingo.Core;

namespace RuneLingo.Companion;

internal sealed class PixelRelayCapture(GameWindow gameWindow) : IChatCapture
{
    private static readonly Size StripSize = new(PixelRelayProtocol.Width, PixelRelayProtocol.Height);
    private static readonly Size LocatorSize = new(PixelRelayProtocol.LocatorWidth, PixelRelayProtocol.LocatorHeight);
    private static readonly TimeSpan OverlayLifetime = TimeSpan.FromSeconds(8);
    private readonly PixelRelayReceiver receiver = new();
    private readonly byte[] pixels = new byte[PixelRelayProtocol.Width * PixelRelayProtocol.Height * 4];
    private readonly byte[] locatorPixels = new byte[PixelRelayProtocol.LocatorWidth * PixelRelayProtocol.LocatorHeight * 4];
    private RelayOverlayAnchor? overlayAnchor;
    private nint overlayWindow;
    private long overlayUpdatedAt;
    private long? overlayPausedAt;
    private (RelayDraft Draft, nint Window)? pendingDraft;
    private (nint Window, Rectangle Area) signalWindow;

    public PixelCaptureState State { get; private set; }
    public int Received { get; private set; }
    public int Rejected => receiver.RejectedFrames;
    public int Incomplete => receiver.IncompleteMessages;
    public TimeSpan? TimestampAge { get; private set; }
    public bool HasOverlayControl => overlayAnchor is not null;
    public int OverlayFontPixels => overlayAnchor?.FontPixels ?? 0;
    public bool OverlayFontBold => overlayAnchor?.FontBold ?? false;
    public RelayOverlayScroll? OverlayScroll => overlayAnchor?.Scroll;
    public RelaySignalRegions SignalRegions { get; private set; }
    public Func<RelaySignalRegions, bool>? SignalRegionsChanged { private get; init; }

    public (RelayDraft Draft, nint Window)? TakeDraft()
    {
        var draft = pendingDraft;
        pendingDraft = null;
        return draft;
    }

    public Rectangle? GetOverlayBounds(nint window, Rectangle area)
    {
        if (window != overlayWindow || overlayAnchor is not { IsOpen: true } anchor ||
            Stopwatch.GetElapsedTime(overlayUpdatedAt, overlayPausedAt ?? Stopwatch.GetTimestamp()) >= OverlayLifetime)
            return null;
        return ScreenRectangle(area, anchor.Left, anchor.Top, anchor.Right, anchor.Bottom);
    }

    public Rectangle[] GetOverlayOcclusions(Rectangle area) =>
        overlayAnchor?.Occlusions?.Select(cut => ScreenRectangle(area, cut.Left, cut.Top, cut.Right, cut.Bottom)).ToArray() ?? [];

    private static Rectangle ScreenRectangle(Rectangle area, int left, int top, int right, int bottom)
    {
        const double scale = PixelRelayProtocol.OverlayCoordinateScale;
        return Rectangle.FromLTRB(area.Left + (int)Math.Round(area.Width * left / scale),
            area.Top + (int)Math.Round(area.Height * top / scale),
            area.Left + (int)Math.Round(area.Width * right / scale),
            area.Top + (int)Math.Round(area.Height * bottom / scale));
    }

    public Task<IReadOnlyList<ChatMessage>> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        receiver.ExpireIncomplete();
        return Task.FromResult<IReadOnlyList<ChatMessage>>(Read());
    }

    private IReadOnlyList<ChatMessage> Read()
    {
        var foreground = gameWindow.TryGetForeground(out var window, out var area);
        UpdateOverlayCaptureClock(foreground ? window : 0, Stopwatch.GetTimestamp());
        if (!foreground)
        {
            UpdateSignalRegions(default);
            State = window == 0 ? PixelCaptureState.WaitingForGame : PixelCaptureState.Unavailable;
            return [];
        }
        if (area.Width < StripSize.Width || area.Height < StripSize.Height + LocatorSize.Height * 2)
        {
            UpdateSignalRegions(default);
            State = PixelCaptureState.Unavailable;
            return [];
        }

        try
        {
            var previousStrip = signalWindow == (window, area) ? SignalRegions.Strip : Rectangle.Empty;
            signalWindow = (window, area);
            var signals = new RelaySignalRegions(new Rectangle(area.Location, LocatorSize),
                new Rectangle(area.Right - LocatorSize.Width, area.Bottom - LocatorSize.Height,
                    LocatorSize.Width, LocatorSize.Height), previousStrip);
            UpdateSignalRegions(signals);
            if (!TryReadLocator(window, signals.UpperLocator, area, out var region) &&
                !TryReadLocator(window, signals.LowerLocator, area, out region))
            {
                UpdateSignalRegions(signals with { Strip = Rectangle.Empty });
                State = PixelCaptureState.NoStrip;
                return [];
            }
            UpdateSignalRegions(signals with { Strip = region });
            if (!Capture(window, region, pixels))
            {
                State = PixelCaptureState.Unavailable;
                return [];
            }
            if (!GameWindow.IsForeground(window))
            {
                UpdateSignalRegions(default);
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
        var decoded = receiver.ReadFrame(frame, out var message, out var overlay, out var draft);
        if (draft is not null)
            pendingDraft = (draft, window);
        if (overlay is { } anchor)
        {
            overlayAnchor = anchor;
            overlayWindow = window;
            overlayUpdatedAt = Stopwatch.GetTimestamp();
            overlayPausedAt = null;
        }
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
        var now = DateTimeOffset.UtcNow;
        TimestampAge = message.EmittedAt is { } sent && sent <= now
            ? now - sent
            : null;
        return [message];
    }

    private void UpdateOverlayCaptureClock(nint capturingWindow, long now)
    {
        if (overlayAnchor is null)
            return;
        if (capturingWindow != overlayWindow)
        {
            overlayPausedAt ??= now;
            return;
        }
        if (overlayPausedAt is not { } paused)
            return;
        overlayUpdatedAt += now - paused;
        overlayPausedAt = null;
    }

    private void UpdateSignalRegions(RelaySignalRegions signals)
    {
        if (SignalRegions == signals)
            return;
        SignalRegions = signals;
        // A new hole over the signal must reach the compositor before CopyFromScreen.
        if (SignalRegionsChanged?.Invoke(signals) == true && signals != default)
            DwmFlush();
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
        if (!GameWindow.IsForeground(window) || !Screen.FromRectangle(region).Bounds.Contains(region))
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

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmFlush();
}

internal readonly record struct RelaySignalRegions(Rectangle UpperLocator, Rectangle LowerLocator, Rectangle Strip);
internal enum PixelCaptureState { WaitingForGame, Unavailable, NoStrip, Corrupt, VersionMismatch, Connected }

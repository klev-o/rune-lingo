namespace RuneLingo.Companion;

internal sealed record OverlayPlacement(double X, double Y, double Width, double Height)
{
    private const string SettingsFile = "chat-overlay.json";

    public static OverlayPlacement? Load()
    {
        var placement = LocalSettings.Load<OverlayPlacement>(SettingsFile);
        return placement is { } value && InRange(value.X) && InRange(value.Y) &&
            value.Width is > 0 and <= 1 && value.Height is > 0 and <= 1 ? value : null;
    }

    public bool TrySave() => LocalSettings.TrySave(SettingsFile, this);

    public static OverlayPlacement FromBounds(Rectangle area, Rectangle bounds)
    {
        bounds = Fit(area, bounds);
        return new OverlayPlacement((bounds.Left - area.Left) / (double)area.Width,
            (bounds.Top - area.Top) / (double)area.Height,
            bounds.Width / (double)area.Width, bounds.Height / (double)area.Height);
    }

    public static Rectangle Resolve(Rectangle area, OverlayPlacement? placement)
    {
        if (placement is null)
        {
            var width = Math.Min(500, area.Width / 2);
            var height = Math.Min(205, area.Height / 3);
            return Fit(area, new Rectangle(area.Left + 18, area.Bottom - height - 66, width, height));
        }

        return Fit(area, new Rectangle(area.Left + Pixels(area.Width * placement.X),
            area.Top + Pixels(area.Height * placement.Y),
            Pixels(area.Width * placement.Width), Pixels(area.Height * placement.Height)));
    }

    private static Rectangle Fit(Rectangle area, Rectangle bounds)
    {
        var width = Math.Clamp(bounds.Width, Math.Min(250, area.Width), area.Width);
        var height = Math.Clamp(bounds.Height, Math.Min(100, area.Height), area.Height);
        return new Rectangle(Math.Clamp(bounds.X, area.Left, area.Right - width),
            Math.Clamp(bounds.Y, area.Top, area.Bottom - height), width, height);
    }

    private static int Pixels(double value) => (int)Math.Round(value);

    private static bool InRange(double value) => value is >= 0 and <= 1;
}

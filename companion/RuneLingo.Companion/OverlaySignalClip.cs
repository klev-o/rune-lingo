namespace RuneLingo.Companion;

internal sealed class OverlaySignalClip(Form window)
{
    private (Size Size, Rectangle Upper, Rectangle Lower, Rectangle Strip)? applied;

    public bool Apply(RelaySignalRegions signals)
    {
        var bounds = window.Bounds;
        var upper = LocalIntersection(signals.UpperLocator);
        var lower = LocalIntersection(signals.LowerLocator);
        var strip = LocalIntersection(signals.Strip);
        if (upper.IsEmpty && lower.IsEmpty && strip.IsEmpty)
        {
            if (applied is null)
                return false;
            applied = null;
            window.Region = null;
            return true;
        }

        var next = (bounds.Size, upper, lower, strip);
        if (applied == next)
            return false;

        var region = new Region(new Rectangle(Point.Empty, bounds.Size));
        if (!upper.IsEmpty) region.Exclude(upper);
        if (!lower.IsEmpty) region.Exclude(lower);
        if (!strip.IsEmpty) region.Exclude(strip);
        window.Region = region;
        applied = next;
        return true;

        Rectangle LocalIntersection(Rectangle signal)
        {
            var intersection = Rectangle.Intersect(bounds, signal);
            if (intersection.Width <= 0 || intersection.Height <= 0)
                return Rectangle.Empty;
            intersection.Offset(-bounds.X, -bounds.Y);
            return intersection;
        }
    }
}

namespace RuneLingo.Companion;

internal sealed class OverlaySignalClip(Form window)
{
    private Size appliedSize;
    private Rectangle[] applied = [];

    public bool Apply(RelaySignalRegions signals, IReadOnlyList<Rectangle> panelOcclusions)
    {
        var bounds = window.Bounds;
        var cuts = new List<Rectangle>(3 + panelOcclusions.Count);
        AddIntersection(signals.UpperLocator);
        AddIntersection(signals.LowerLocator);
        AddIntersection(signals.Strip);
        foreach (var panel in panelOcclusions)
            AddIntersection(panel);
        if (cuts.Count == 0)
        {
            if (applied.Length == 0)
                return false;
            applied = [];
            window.Region = null;
            return true;
        }

        if (appliedSize == bounds.Size && cuts.SequenceEqual(applied))
            return false;

        var region = new Region(new Rectangle(Point.Empty, bounds.Size));
        foreach (var cut in cuts)
            region.Exclude(cut);
        window.Region = region;
        appliedSize = bounds.Size;
        applied = cuts.ToArray();
        return true;

        void AddIntersection(Rectangle signal)
        {
            var intersection = Rectangle.Intersect(bounds, signal);
            if (intersection.Width <= 0 || intersection.Height <= 0)
                return;
            intersection.Offset(-bounds.X, -bounds.Y);
            cuts.Add(intersection);
        }
    }
}

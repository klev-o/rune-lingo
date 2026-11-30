using System.Drawing.Drawing2D;
using RuneLingo.Core;

namespace RuneLingo.Companion;

internal static class CaptureLinkLayout
{
    private static readonly Color LinkBlue = Color.FromArgb(116, 187, 255);

    internal static int MeasureHeight(Graphics graphics, Font font, WowChatDisplay display, int width)
        => MeasureHeight(graphics, font, display.Text, width);

    internal static int MeasureHeight(Graphics graphics, Font font, string text, int width)
        => MeasureText(graphics, font, text, width).Height;

    internal static (int Height, int Lines) MeasureText(Graphics graphics, Font font, string text, int width)
    {
        using var format = CreateFormat();
        var size = graphics.MeasureString(text, font, new SizeF(width, 65520), format, out _, out var lines);
        return ((int)Math.Ceiling(size.Height), lines);
    }

    internal static void Paint(Graphics graphics, Font font, WowChatDisplay display, RectangleF bounds, Color foreground, ChatAuthorStyle? author = null) =>
        Paint(graphics, font, display.Text, bounds, foreground, author, display.Links);

    internal static void Paint(Graphics graphics, Font font, string text, RectangleF bounds, Color foreground,
        ChatAuthorStyle? author = null, IReadOnlyList<WowChatLink>? links = null, PointF? shadowOffset = null)
    {
        using var format = CreateFormat();
        using var normal = new SolidBrush(foreground);
        var outer = graphics.Save();
        try
        {
            graphics.SetClip(bounds, CombineMode.Intersect);
            if (shadowOffset is { } offset)
            {
                var shadowBounds = bounds;
                shadowBounds.Offset(offset);
                graphics.DrawString(text, font, Brushes.Black, shadowBounds, format);
            }
            graphics.DrawString(text, font, normal, bounds, format);
            if (author is { } style)
                PaintRange(style.Start, style.Length, style.Color);
            if (links is not null)
            {
                foreach (var link in links)
                    PaintRange(link.Start, link.Length, LinkBlue);
            }
        }
        finally
        {
            graphics.Restore(outer);
        }

        void PaintRange(int start, int length, Color color)
        {
            using var ink = new SolidBrush(color);
            using var region = MeasureRange(graphics, font, text, bounds, format, start, length);
            var state = graphics.Save();
            try
            {
                graphics.SetClip(region, CombineMode.Intersect);
                graphics.DrawString(text, font, ink, bounds, format);
            }
            finally
            {
                graphics.Restore(state);
            }
        }
    }

    internal static Uri? HitTest(Graphics graphics, Font font, WowChatDisplay display, RectangleF bounds, Point point)
    {
        if (!bounds.Contains(point))
            return null;
        using var format = CreateFormat();
        foreach (var link in display.Links)
        {
            using var region = MeasureRange(graphics, font, display.Text, bounds, format, link.Start, link.Length);
            if (region.IsVisible(point, graphics))
                return link.Address;
        }
        return null;
    }

    private static StringFormat CreateFormat()
    {
        var format = StringFormat.GenericTypographic;
        format.Trimming = StringTrimming.None;
        format.FormatFlags = (format.FormatFlags | StringFormatFlags.MeasureTrailingSpaces) & ~StringFormatFlags.LineLimit;
        return format;
    }

    private static Region MeasureRange(Graphics graphics, Font font, string text, RectangleF bounds, StringFormat format,
        int start, int length)
    {
        format.SetMeasurableCharacterRanges([new CharacterRange(start, length)]);
        return graphics.MeasureCharacterRanges(text, font, bounds, format)[0];
    }
}

internal readonly record struct ChatAuthorStyle(int Start, int Length, Color Color);

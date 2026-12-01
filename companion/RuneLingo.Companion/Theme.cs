using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace RuneLingo.Companion;

internal static class Theme
{
    internal static readonly Color Background = Color.FromArgb(9, 16, 29);
    internal static readonly Color Panel = Color.FromArgb(19, 31, 49);
    internal static readonly Color Foreground = Color.FromArgb(236, 240, 247);
    internal static readonly Color Muted = Color.FromArgb(171, 187, 210);
    internal static readonly Color Gold = Color.FromArgb(232, 191, 114);
    internal static readonly Color Border = Color.FromArgb(56, 75, 100);
    internal static readonly Color Sidebar = Color.FromArgb(13, 22, 38);
    internal static readonly Color Hover = Color.FromArgb(29, 43, 62);
    internal static readonly Color Inactive = Color.FromArgb(122, 140, 164);
    internal static readonly Color Selected = Color.FromArgb(49, 45, 43);
    internal static readonly Color GoldHover = Color.FromArgb(248, 210, 141);
    internal static readonly Color GoldPressed = Color.FromArgb(214, 168, 89);
    internal static readonly Color Online = Color.FromArgb(123, 194, 159);

    internal static void DrawMark(Graphics graphics, Rectangle bounds)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var state = graphics.Save();
        graphics.TranslateTransform(bounds.X, bounds.Y);
        graphics.ScaleTransform(bounds.Width / 32f, bounds.Height / 32f);
        using var outline = new Pen(Gold, 2.25f) { LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(Background);
        Point[] bubble = [new(5, 5), new(27, 5), new(29, 7), new(29, 23), new(27, 25),
            new(20, 25), new(20, 30), new(13, 25), new(5, 25), new(3, 23), new(3, 7)];
        graphics.FillPolygon(fill, bubble);
        graphics.DrawPolygon(outline, bubble);
        graphics.DrawLines(outline, [new Point(12, 21), new(12, 9), new(20, 13), new(12, 17), new(20, 21)]);
        graphics.Restore(state);
    }

    internal static Icon CreateIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using var graphics = Graphics.FromImage(bitmap);
        DrawMark(graphics, new Rectangle(0, 0, 32, 32));
        var handle = bitmap.GetHicon();
        try
        {
            using var temporary = Icon.FromHandle(handle);
            return (Icon)temporary.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(nint icon);
}

using RuneLingo.Core;

namespace RuneLingo.Companion;

internal sealed class OverlayScrollCursor
{
    private const int LinesPerNotch = 3;
    private (nint Window, uint Session, ushort Reset) origin;
    private ushort previousCount;

    public int? EndRow { get; private set; }
    public int HiddenLines { get; private set; }

    public (int Notches, bool Reset) ReadWheel(nint window, RelayOverlayScroll request)
    {
        var current = (window, request.Session, request.Reset);
        var reset = origin != current;
        if (reset)
        {
            origin = current;
            previousCount = 0;
        }
        var notches = unchecked((short)(request.Count - previousCount));
        previousCount = request.Count;
        return (notches, reset);
    }

    public bool Scroll(int notches, int rowCount, Func<int, int> lineCount)
    {
        if (notches == 0 || rowCount <= 0)
            return false;
        var latest = rowCount - 1;
        var row = EndRow ?? latest;
        var lines = lineCount(row);
        var hidden = Math.Min(HiddenLines, lines - 1) + notches * LinesPerNotch;
        while (hidden >= lines && row > 0)
        {
            hidden -= lines;
            lines = lineCount(--row);
        }
        while (hidden < 0 && row < latest)
        {
            lines = lineCount(++row);
            hidden += lines;
        }
        return SetPosition(row, Math.Clamp(hidden, 0, lines - 1), latest);
    }

    public bool Seek(int row, int rowCount) => SetPosition(Math.Max(0, row), 0, rowCount - 1);

    private bool SetPosition(int row, int hidden, int latest)
    {
        int? endRow = row >= latest && hidden == 0 ? null : row;
        if (EndRow == endRow && HiddenLines == hidden)
            return false;
        (EndRow, HiddenLines) = (endRow, hidden);
        return true;
    }

    public void Reset()
    {
        origin = default;
        previousCount = 0;
        EndRow = null;
        HiddenLines = 0;
    }
}

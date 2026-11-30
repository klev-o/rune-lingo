using RuneLingo.Core;

namespace RuneLingo.Companion;

internal sealed class CaptureHistoryView : DataGridView
{
    private readonly List<(ChatMessage Message, bool Example)> entries = [];
    private readonly Dictionary<int, int> rowHeights = [];
    private int measuredWidth;
    private bool layoutQueued;

    public int CapturedCount { get; private set; }
    public ChatMessage? SelectedMessage => SelectedRows.Count > 0 ? entries[SelectedRows[0].Index].Message : null;

    public CaptureHistoryView()
    {
        Dock = DockStyle.Fill;
        BackgroundColor = Theme.Panel;
        GridColor = Theme.Background;
        BorderStyle = BorderStyle.FixedSingle;
        RowHeadersVisible = false;
        ColumnHeadersVisible = false;
        ScrollBars = ScrollBars.Vertical;
        AllowUserToAddRows = false;
        AllowUserToDeleteRows = false;
        AllowUserToResizeRows = false;
        ReadOnly = true;
        MultiSelect = false;
        SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        VirtualMode = true;
        DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Theme.Panel,
            ForeColor = Theme.Foreground,
            SelectionBackColor = Theme.Border,
            SelectionForeColor = Theme.Foreground,
            WrapMode = DataGridViewTriState.True,
            Padding = new Padding(6, 3, 6, 3)
        };
        Columns.Add(new DataGridViewTextBoxColumn
        {
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            HeaderText = "Chat"
        });
        CellValueNeeded += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.RowIndex < entries.Count)
                e.Value = entries[e.RowIndex].Message.ToString();
        };
        RowHeightInfoNeeded += MeasureRow;
        ColumnWidthChanged += (_, _) => RefreshRowHeights();
        FontChanged += (_, _) => RefreshRowHeights();
    }

    public void Append(IReadOnlyList<ChatMessage> batch, bool example = false)
    {
        var first = FirstDisplayedScrollingRowIndex;
        var followTail = first < 0 || first + DisplayedRowCount(false) >= RowCount;
        foreach (var message in batch)
            entries.Add((message, example));
        if (!example)
            CapturedCount += batch.Count;
        RowCount = entries.Count;
        if (followTail && Visible && RowCount > 0)
            FirstDisplayedScrollingRowIndex = RowCount - 1;
    }

    public ChatMessage[] Snapshot() => entries.Where(entry => !entry.Example).Select(entry => entry.Message).ToArray();

    private void MeasureRow(object? sender, DataGridViewRowHeightInfoNeededEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= entries.Count)
            return;
        var padding = DefaultCellStyle.Padding;
        var width = Math.Max(1, Columns[0].Width - padding.Horizontal - 6);
        if (measuredWidth != width)
        {
            measuredWidth = width;
            rowHeights.Clear();
        }
        if (!rowHeights.TryGetValue(e.RowIndex, out var height))
        {
            var measured = TextRenderer.MeasureText(entries[e.RowIndex].Message.ToString(), Font,
                new Size(width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix);
            height = Math.Max(RowTemplate.Height, measured.Height + padding.Vertical + 5);
            rowHeights.Add(e.RowIndex, height);
        }
        e.Height = height;
    }

    private void RefreshRowHeights()
    {
        rowHeights.Clear();
        if (layoutQueued || !IsHandleCreated || RowCount == 0)
            return;
        layoutQueued = true;
        BeginInvoke(() =>
        {
            layoutQueued = false;
            if (!IsDisposed && RowCount > 0)
                UpdateRowHeightInfo(0, true);
        });
    }
}

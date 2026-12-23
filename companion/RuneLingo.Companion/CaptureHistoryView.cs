using System.Drawing.Text;
using RuneLingo.Core;

namespace RuneLingo.Companion;

internal sealed class CaptureHistoryView : DataGridView
{
    private readonly List<Entry> entries = [];
    private readonly List<int> overlayRows = [];
    private readonly Dictionary<int, int> rowHeights = [];
    private int measuredWidth;
    private bool layoutQueued;

    public int CapturedCount { get; private set; }
    public int OverlayCount => overlayRows.Count;
    public ChatMessage? SelectedMessage => SelectedRows.Count > 0 ? entries[SelectedRows[0].Index].Message : null;
    public event Action? MessageActivated;
    public event Action<Uri>? LinkActivated;

    public CaptureHistoryView()
    {
        Dock = DockStyle.Fill;
        BackgroundColor = Theme.Panel;
        GridColor = Theme.Background;
        BorderStyle = BorderStyle.None;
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
            HeaderText = InterfaceLanguage.Text("Чат", "Chat")
        });
        CellValueNeeded += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.RowIndex < entries.Count)
                e.Value = entries[e.RowIndex].Display.Text;
        };
        RowHeightInfoNeeded += MeasureRow;
        ColumnWidthChanged += (_, _) => RefreshRowHeights();
        FontChanged += (_, _) => RefreshRowHeights();
    }

    public int Append(IReadOnlyList<ChatMessage> batch, bool example = false)
    {
        var start = entries.Count;
        var first = FirstDisplayedScrollingRowIndex;
        var followTail = first < 0 || first + DisplayedRowCount(false) >= RowCount;
        foreach (var message in batch)
        {
            if (!message.IsRelayTest)
                overlayRows.Add(entries.Count);
            entries.Add(new Entry(message, example));
        }
        if (!example)
            CapturedCount += batch.Count;
        RowCount = entries.Count;
        if (followTail && Visible && RowCount > 0)
            FirstDisplayedScrollingRowIndex = RowCount - 1;
        return start;
    }

    public void SetTranslation(int row, string? text) => UpdateTranslation(row, text, null);

    public void SetTranslationStatus(int row, Func<string> text) => UpdateTranslation(row, text(), text);

    private void UpdateTranslation(int row, string? text, Func<string>? status)
    {
        entries[row].Status = status;
        entries[row].SetTranslation(text, isStatus: status is not null);
        rowHeights.Remove(row);
        if (IsHandleCreated)
        {
            UpdateRowHeightInfo(row, false);
            InvalidateRow(row);
        }
    }

    public void RefreshInterfaceLanguage()
    {
        Columns[0].HeaderText = InterfaceLanguage.Text("Чат", "Chat");
        foreach (var entry in entries)
        {
            if (entry.Status is { } status)
                entry.SetTranslation(status(), isStatus: true);
        }
        RefreshRowHeights();
        Invalidate();
    }

    public (ChatMessage Message, string? Translation)[] Snapshot(bool includeTranslations) => entries
        .Where(entry => !entry.Example)
        .Select(entry => (entry.Message, includeTranslations ? entry.Translation : null))
        .ToArray();

    public ChatOverlayLine[] RecentChat() => OverlayPage(null);

    public ChatOverlayLine OverlayLineAt(int row) => entries[overlayRows[row]].OverlayLine;

    public ChatOverlayLine[] OverlayPage(int? lastRow)
    {
        var end = Math.Min(lastRow ?? (OverlayCount - 1), OverlayCount - 1);
        var start = Math.Max(0, end - 31);
        var page = new ChatOverlayLine[Math.Max(0, end - start + 1)];
        for (var index = 0; index < page.Length; index++)
            page[index] = OverlayLineAt(start + index);
        return page;
    }

    protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
    {
        base.OnCellPainting(e);
        if (e.Handled || e.ColumnIndex != 0 || e.RowIndex < 0 || e.RowIndex >= entries.Count ||
            e.Graphics is not { } graphics || e.CellStyle is not { } style)
            return;
        var entry = entries[e.RowIndex];
        var selected = (e.State & DataGridViewElementStates.Selected) != 0;
        e.PaintBackground(e.ClipBounds, true);
        var state = graphics.Save();
        try
        {
            graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            CaptureLinkLayout.Paint(graphics, Font, entry.Display, TextBounds(e.CellBounds),
                entry.MessageColor ?? (selected ? style.SelectionForeColor : style.ForeColor), entry.AuthorStyle);
        }
        finally
        {
            graphics.Restore(state);
        }
        e.Paint(e.ClipBounds, DataGridViewPaintParts.Focus);
        e.Handled = true;
    }

    protected override void OnCellMouseMove(DataGridViewCellMouseEventArgs e)
    {
        base.OnCellMouseMove(e);
        Cursor = LinkAt(e) is null ? Cursors.Default : Cursors.Hand;
    }

    protected override void OnCellMouseLeave(DataGridViewCellEventArgs e)
    {
        base.OnCellMouseLeave(e);
        Cursor = Cursors.Default;
    }

    protected override void OnCellMouseClick(DataGridViewCellMouseEventArgs e)
    {
        base.OnCellMouseClick(e);
        if (e.Button == MouseButtons.Left && e.Clicks == 1 && LinkAt(e) is { } link)
            LinkActivated?.Invoke(link);
    }

    protected override void OnCellMouseDoubleClick(DataGridViewCellMouseEventArgs e)
    {
        base.OnCellMouseDoubleClick(e);
        if (e.Button == MouseButtons.Left && e.RowIndex >= 0 && LinkAt(e) is null)
            MessageActivated?.Invoke();
    }

    private Uri? LinkAt(DataGridViewCellMouseEventArgs e)
    {
        if (e.ColumnIndex != 0 || e.RowIndex < 0 || e.RowIndex >= entries.Count)
            return null;
        var display = entries[e.RowIndex].Display;
        if (display.Links.Count == 0)
            return null;
        var cell = GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, cutOverflow: false);
        var bounds = TextBounds(new Rectangle(Point.Empty, cell.Size));
        using var graphics = CreateGraphics();
        graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        return CaptureLinkLayout.HitTest(graphics, Font, display, bounds, new Point(e.X, e.Y));
    }

    private RectangleF TextBounds(Rectangle cell)
    {
        var padding = DefaultCellStyle.Padding;
        return new RectangleF(cell.X + padding.Left + 2, cell.Y + padding.Top + 2,
            Math.Max(1, cell.Width - padding.Horizontal - 6), Math.Max(1, cell.Height - padding.Vertical - 5));
    }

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
            using var graphics = CreateGraphics();
            graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var contentHeight = CaptureLinkLayout.MeasureHeight(graphics, Font, entries[e.RowIndex].Display, width);
            height = Math.Max(RowTemplate.Height, contentHeight + padding.Vertical + 5);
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

    private sealed class Entry
    {
        private readonly WowChatDisplay original;
        private string? overlayTranslation;
        public ChatMessage Message { get; }
        public string? Translation { get; private set; }
        public Func<string>? Status { get; set; }
        public bool Example { get; }
        public WowChatDisplay Display { get; private set; }
        public ChatAuthorStyle? AuthorStyle { get; }
        public Color? MessageColor { get; }
        public ChatOverlayLine OverlayLine => new(original.Text, overlayTranslation, AuthorStyle, MessageColor);

        public Entry(ChatMessage message, bool example)
        {
            Message = message;
            Example = example;
            original = WowMarkup.Describe(message.ToString());
            Display = original;
            if (message.MessageRgb is { } ink)
                MessageColor = FromRgb(ink);
            if (message.AuthorRgb is { } rgb)
            {
                var prefix = WowMarkup.ToDisplayText(message.AuthorPrefix);
                var name = WowMarkup.ToDisplayText(message.Author);
                if (name.Length > 0 && original.Text.StartsWith(prefix + name, StringComparison.Ordinal))
                    AuthorStyle = new ChatAuthorStyle(prefix.Length, name.Length, FromRgb(rgb));
            }
        }

        private static Color FromRgb(int rgb) => Color.FromArgb(rgb | unchecked((int)0xff000000));

        public void SetTranslation(string? text, bool isStatus)
        {
            if (text is null)
            {
                Display = original;
                Translation = null;
                overlayTranslation = null;
                return;
            }
            var translation = WowMarkup.Describe(text);
            if (!isStatus)
            {
                Translation = text;
                overlayTranslation = translation.Text;
            }
            var prefix = original.Text + Environment.NewLine + "↳ ";
            var links = translation.Links.Count == 0 ? original.Links
                : original.Links.Concat(translation.Links.Select(link => link with { Start = link.Start + prefix.Length })).ToArray();
            Display = new WowChatDisplay(prefix + translation.Text, links);
        }
    }
}

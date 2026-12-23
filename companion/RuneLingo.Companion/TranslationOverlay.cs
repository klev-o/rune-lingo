using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace RuneLingo.Companion;

internal sealed class TranslationOverlay : Form
{
    private static readonly Color TransparentBackdrop = Color.FromArgb(9, 15, 24);
    private readonly ChatOverlayView chat;
    private readonly LayeredOverlaySurface surface = new();
    private readonly OverlaySignalClip signalClip;
    private OverlayScrollbar? scrollbar;
    private OverlaySignalClip? scrollbarSignalClip;
    private RelaySignalRegions relaySignals;
    private IReadOnlyList<Rectangle> panelOcclusions = [];
    private bool usesAddonBackground;
    private bool legacyRendering;
    private bool renderQueued;
    private int scrollRow;
    private int totalRows;

    public event Action<int>? ScrollRequested;
    public event Action<int>? WheelRequested;

    public TranslationOverlay(string emptyText)
    {
        Text = "RuneLingo";
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        BackColor = Theme.Background;
        chat = new ChatOverlayView(emptyText);
        chat.ContentChanged += QueueRender;
        chat.Visible = false;
        signalClip = new OverlaySignalClip(this);
        Controls.Add(chat);
        chat.Size = ClientSize;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            const int transparent = 0x00000020;
            const int layered = 0x00080000;
            const int noActivate = 0x08000000;
            var parameters = base.CreateParams;
            parameters.ExStyle |= transparent | noActivate;
            if (!legacyRendering)
                parameters.ExStyle |= layered;
            return parameters;
        }
    }

    public void SetMessages(ChatOverlayLine[] lines, int hiddenLines) => chat.SetMessages(lines, hiddenLines);
    public void SetEmptyText(string text) => chat.SetEmptyText(text);
    public bool ScrollWheel(OverlayScrollCursor cursor, int notches, int rowCount, Func<int, ChatOverlayLine> lineAt) =>
        chat.ScrollWheel(cursor, notches, rowCount, lineAt);
    public void SetChatFont(int pixels, bool bold, string? family) => chat.SetChatFont(pixels, bold, family);
    public void SetDraftPreview(string? text) => chat.SetDraftPreview(text);
    public void SetScrollPosition(int row, int total)
    {
        scrollRow = row;
        totalRows = total;
        if (scrollbar is { Visible: true })
            UpdateScrollbarThumb();
    }

    public void UseAddonBackground(bool enabled)
    {
        if (usesAddonBackground == enabled)
            return;
        usesAddonBackground = enabled;
        if (legacyRendering)
            ApplyLegacyAppearance();
        else
            QueueRender();
    }

    private void ApplyLegacyAppearance()
    {
        var background = usesAddonBackground ? TransparentBackdrop : Theme.Background;
        BackColor = background;
        chat.BackColor = background;
        Opacity = usesAddonBackground ? 1 : 0.84;
        TransparencyKey = usesAddonBackground ? background : Color.Empty;
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        QueueRender();
    }

    protected override void OnClientSizeChanged(EventArgs e)
    {
        base.OnClientSizeChanged(e);
        if (chat is not null && !legacyRendering)
            chat.Size = ClientSize;
        QueueRender();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        QueueRender();
    }

    private void QueueRender()
    {
        if (legacyRendering || renderQueued || !IsHandleCreated || !Visible || IsDisposed || Disposing)
            return;
        renderQueued = true;
        BeginInvoke((Action)RenderOverlay);
    }

    private void RenderOverlay()
    {
        renderQueued = false;
        if (legacyRendering || !IsHandleCreated || !Visible || IsDisposed || ClientSize.Width <= 0 || ClientSize.Height <= 0)
            return;

        // The game draws the backdrop. Per-pixel alpha blends glyph edges with that live backdrop.
        var background = usesAddonBackground ? Color.Transparent : Theme.Background;
        byte opacity = usesAddonBackground ? (byte)255 : (byte)214;
        if (!surface.Present(Handle, ClientSize, DeviceDpi, background, opacity,
            graphics => chat.PaintChat(graphics, usesAddonBackground)))
        {
            legacyRendering = true;
            surface.Dispose();
            ApplyLegacyAppearance();
            chat.Show();
        }
    }

    public bool SetRelaySignalRegions(RelaySignalRegions signals)
    {
        relaySignals = signals;
        var bodyChanged = signalClip.Apply(signals, panelOcclusions);
        return (scrollbarSignalClip?.Apply(signals, panelOcclusions) ?? false) || bodyChanged;
    }

    public void SetPanelOcclusions(IReadOnlyList<Rectangle> panels) => panelOcclusions = panels;

    public void Synchronize(Rectangle? gameArea, OverlayPlacement? placement) =>
        SynchronizeBounds(gameArea is { } area ? OverlayPlacement.Resolve(area, placement) : null);

    public void SynchronizeBounds(Rectangle? bounds)
    {
        if (bounds is not { Width: > 0, Height: > 0 } target)
        {
            if (Visible) Hide();
            if (scrollbar is { Visible: true }) scrollbar.Hide();
            return;
        }

        if (Bounds != target)
            Bounds = target;
        if (!Visible)
            Show();
    }

    public void SynchronizeForGame(nint game, Rectangle? bounds)
    {
        if (game == 0 || bounds is not { Width: > 0, Height: > 0 } area)
        {
            SynchronizeBounds(null);
            return;
        }

        var railWidth = totalRows > 1 && area.Width > 80 ? LogicalToDeviceUnits(13) : 0;
        var body = new Rectangle(area.X, area.Y, area.Width - railWidth, area.Height);
        if (Bounds != body)
            Bounds = body;
        signalClip.Apply(relaySignals, panelOcclusions);
        var peer = scrollbar is { Visible: true } ? scrollbar.Handle : 0;
        if (!Visible && OverlayWindowPlacement.KeepAbove(Handle, game, peer))
            Show();
        if (!Visible || !OverlayWindowPlacement.KeepAbove(Handle, game, peer))
        {
            SynchronizeBounds(null);
            return;
        }

        if (railWidth == 0)
        {
            if (scrollbar is { Visible: true }) scrollbar.Hide();
            return;
        }

        if (scrollbar is null)
        {
            scrollbar = new OverlayScrollbar();
            scrollbarSignalClip = new OverlaySignalClip(scrollbar);
            scrollbar.ScrollRequested += row => ScrollRequested?.Invoke(row);
            scrollbar.WheelRequested += notches => WheelRequested?.Invoke(notches);
        }
        var railBounds = new Rectangle(body.Right, area.Y, railWidth, area.Height);
        if (scrollbar.Bounds != railBounds)
            scrollbar.Bounds = railBounds;
        scrollbarSignalClip!.Apply(relaySignals, panelOcclusions);
        UpdateScrollbarThumb();
        if (!scrollbar.Visible && OverlayWindowPlacement.KeepAbove(scrollbar.Handle, game, Handle))
        {
            scrollbar.Show();
            // WinForms can expand a new top-level window to its default minimum width on the first Show.
            if (scrollbar.Bounds != railBounds)
            {
                scrollbar.Bounds = railBounds;
                scrollbarSignalClip.Apply(relaySignals, panelOcclusions);
            }
        }
        if (scrollbar.Visible && !OverlayWindowPlacement.KeepAbove(scrollbar.Handle, game, Handle))
            scrollbar.Hide();
    }

    private void UpdateScrollbarThumb()
    {
        if (scrollbar is { } rail && !rail.IsDisposed)
        {
            rail.SetPosition(scrollRow, totalRows,
                Math.Min(Math.Max(1, totalRows - 1), chat.EstimatedVisibleRows));
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            surface.Dispose();
            scrollbar?.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed class ChatOverlayView : Control
{
    private const string ChatFontFamily = "Bahnschrift SemiCondensed";
    private const string NarrowFallbackFontFamily = "Arial Narrow";
    private const float ArialWidthScale = 0.86f;
    private const float ArialNarrowSizeScale = 1.04f;
    private const float ArialNarrowWidthScale = 1.035f;
    private ChatOverlayLine[] lines = [];
    private string emptyText;
    private readonly Dictionary<ChatOverlayLine, RowLayout> rowLayouts = new();
    private string? draftPreview;
    private Font? chatFont;
    private int fontPixels;
    private bool fontBold;
    private string? fontFamily;
    private float fontWidthScale = 1;
    private int measuredWidth;
    private int hiddenLines;

    public event Action? ContentChanged;
    public int EstimatedVisibleRows => Math.Max(1, (ClientSize.Height - LogicalToDeviceUnits(20)) / Math.Max(1, (chatFont ?? Font).Height));

    public ChatOverlayView(string emptyText)
    {
        this.emptyText = emptyText;
        Dock = DockStyle.Fill;
        BackColor = Theme.Background;
        ForeColor = Theme.Foreground;
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    public void SetMessages(ChatOverlayLine[] messages, int hiddenLines = 0)
    {
        lines = messages;
        this.hiddenLines = hiddenLines;
        rowLayouts.Clear();
        Repaint();
    }

    public void SetEmptyText(string text)
    {
        emptyText = text;
        Repaint();
    }

    public bool ScrollWheel(OverlayScrollCursor cursor, int notches, int rowCount, Func<int, ChatOverlayLine> lineAt)
    {
        var width = TextWidth(LogicalToDeviceUnits(10));
        if (notches == 0 || rowCount <= 0 || width <= 0)
            return false;
        using var graphics = (Parent ?? this).CreateGraphics();
        PrepareLayout(graphics, width);
        return cursor.Scroll(notches, rowCount, row => GetRowLayout(graphics, width, lineAt(row)).Lines);
    }

    public void SetChatFont(int pixels, bool bold, string? family)
    {
        if (fontPixels == pixels && fontBold == bold && fontFamily == family)
            return;
        chatFont?.Dispose();
        chatFont = null;
        fontWidthScale = 1;
        var style = bold ? FontStyle.Bold : FontStyle.Regular;
        if (family is { Length: > 0 })
        {
            var size = pixels > 0 ? pixels : Font.SizeInPoints;
            var unit = pixels > 0 ? GraphicsUnit.Pixel : GraphicsUnit.Point;
            var otherWeight = bold ? FontStyle.Regular : FontStyle.Bold;
            chatFont = TryCreateFont(family, size, style, unit) ?? TryCreateFont(family, size, otherWeight, unit);
        }
        if (chatFont is null && pixels > 0)
        {
            chatFont = TryCreateFont(NarrowFallbackFontFamily, pixels, style, GraphicsUnit.Pixel)
                ?? TryCreateFont(ChatFontFamily, pixels, style, GraphicsUnit.Pixel);
            if (chatFont is null)
            {
                chatFont = new Font("Arial", pixels, style, GraphicsUnit.Pixel);
                fontWidthScale = ArialWidthScale;
            }
        }
        if (pixels > 0 && chatFont?.Name.Equals(NarrowFallbackFontFamily, StringComparison.OrdinalIgnoreCase) == true)
            fontWidthScale = ArialNarrowWidthScale;
        fontPixels = pixels;
        fontBold = bold;
        fontFamily = family;
        rowLayouts.Clear();
        Repaint();
    }

    private static Font? TryCreateFont(string family, float size, FontStyle style, GraphicsUnit unit)
    {
        try
        {
            if (unit == GraphicsUnit.Pixel && family.Equals(NarrowFallbackFontFamily, StringComparison.OrdinalIgnoreCase))
                size *= ArialNarrowSizeScale;
            var font = new Font(family, size, style, unit);
            if (font.Name.Equals(family, StringComparison.OrdinalIgnoreCase))
                return font;
            font.Dispose();
        }
        catch (ArgumentException)
        {
            // A Windows font may be unavailable in the requested weight.
        }
        return null;
    }

    public void SetDraftPreview(string? text)
    {
        if (draftPreview == text)
            return;
        draftPreview = text;
        Repaint();
    }

    private void Repaint()
    {
        Invalidate();
        ContentChanged?.Invoke();
    }

    protected override void OnPaint(PaintEventArgs e) => PaintChat(e.Graphics, shadow: false);

    internal void PaintChat(Graphics graphics, bool shadow)
    {
        var padding = LogicalToDeviceUnits(10);
        var width = TextWidth(padding);
        var bottom = ClientSize.Height - padding;
        if (width <= 0 || bottom <= padding)
            return;
        PrepareLayout(graphics, width);
        var left = padding / fontWidthScale;
        PointF? shadowOffset = shadow ? new PointF(1 / fontWidthScale, 1) : null;
        var textFont = chatFont ?? Font;
        if (draftPreview is { Length: > 0 } preview)
        {
            var previewHeight = Math.Min(Measure(preview), bottom - padding);
            DrawLine(preview, previewHeight, Theme.Gold);
            bottom -= LogicalToDeviceUnits(8);
        }

        if (lines.Length == 0 && draftPreview is null)
        {
            var bounds = new RectangleF(left, padding, width, bottom - padding);
            CaptureLinkLayout.Paint(graphics, textFont, emptyText, bounds, Theme.Muted, shadowOffset: shadowOffset);
            return;
        }

        var viewportHeight = bottom - padding;
        if (viewportHeight <= 0)
            return;
        graphics.SetClip(new RectangleF(left, padding, width, viewportHeight), CombineMode.Intersect);
        var gap = LogicalToDeviceUnits(5);
        if (hiddenLines > 0 && lines.Length > 0)
            bottom += GetRowLayout(graphics, width, lines[^1]).HiddenHeight(hiddenLines);

        for (var index = lines.Length - 1; index >= 0 && bottom > padding; index--)
        {
            var line = lines[index];
            var translated = line.Translation is null ? null : "↳ " + line.Translation;
            var layout = GetRowLayout(graphics, width, line);
            if (translated is not null)
                DrawLine(translated, layout.Translation.Height, Theme.Gold);
            DrawLine(line.Original, layout.Original.Height, line.MessageColor ?? Theme.Foreground, line.AuthorStyle);
            bottom -= gap;
        }

        int Measure(string text) =>
            CaptureLinkLayout.MeasureHeight(graphics, textFont, text, width);

        void DrawLine(string text, int height, Color color, ChatAuthorStyle? author = null)
        {
            if (height <= 0)
                return;
            bottom -= height;
            CaptureLinkLayout.Paint(graphics, textFont, text, new RectangleF(left, bottom, width, height), color, author,
                shadowOffset: shadowOffset);
        }
    }

    private int TextWidth(int padding) => (int)((ClientSize.Width - padding * 2) / fontWidthScale);

    private void PrepareLayout(Graphics graphics, int width)
    {
        if (width != measuredWidth)
        {
            measuredWidth = width;
            rowLayouts.Clear();
        }
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        graphics.ScaleTransform(fontWidthScale, 1);
    }

    private RowLayout GetRowLayout(Graphics graphics, int width, ChatOverlayLine line)
    {
        if (!rowLayouts.TryGetValue(line, out var layout))
        {
            var font = chatFont ?? Font;
            layout = new RowLayout(CaptureLinkLayout.MeasureText(graphics, font, line.Original, width),
                line.Translation is { } translation ? CaptureLinkLayout.MeasureText(graphics, font, "↳ " + translation, width) : default);
            rowLayouts.Add(line, layout);
        }
        return layout;
    }

    private readonly record struct RowLayout((int Height, int Lines) Original, (int Height, int Lines) Translation)
    {
        public int Lines => Math.Max(1, Original.Lines + Translation.Lines);

        public int HiddenHeight(int hiddenLines)
        {
            hiddenLines = Math.Min(hiddenLines, Lines - 1);
            if (hiddenLines <= Translation.Lines)
                return Portion(Translation, hiddenLines);
            return Translation.Height + Portion(Original, hiddenLines - Translation.Lines);
        }

        private static int Portion((int Height, int Lines) text, int lines) =>
            text.Lines == 0 ? 0 : (int)Math.Round(text.Height * (double)lines / text.Lines);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            chatFont?.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed record ChatOverlayLine(string Original, string? Translation, ChatAuthorStyle? AuthorStyle = null, Color? MessageColor = null);

using System.Drawing.Drawing2D;

namespace RuneLingo.Companion;

internal enum NavigationIcon { Outgoing, Capture, Game, Models, Glossary, Settings }

internal sealed class CaptureStatusLabel : Label
{
    public CaptureStatusLabel(string text)
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        Text = text;
        ForeColor = Theme.Muted;
        AutoEllipsis = true;
        UseMnemonic = false;
        TextAlign = ContentAlignment.MiddleLeft;
        Height = 40;
        Anchor = AnchorStyles.Left | AnchorStyles.Right;
        Margin = Padding.Empty;
    }
}

internal sealed class CompanionButton : Button
{
    private bool primary;
    private readonly NavigationIcon? icon;
    private bool hovered;
    private bool pressed;
    private bool current;

    public CompanionButton(string text, bool primary = false, NavigationIcon? icon = null)
    {
        this.primary = primary;
        this.icon = icon;
        Text = text;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        AutoSize = icon is null;
        MinimumSize = new Size(0, icon is null ? 36 : 43);
        Padding = new Padding(12, 0, 12, 0);
        Margin = new Padding(0, 0, 8, 0);
        Cursor = Cursors.Hand;
    }

    public void SetCurrent(bool selected)
    {
        if (current == selected) return;
        current = selected;
        AccessibleDescription = selected
            ? (System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru" ? "Текущий раздел" : "Current page")
            : null;
        Invalidate();
    }

    public void SetPrimary(bool value)
    {
        if (primary == value) return;
        primary = value;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; pressed = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); }
    }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture) { pressed = false; Invalidate(); }
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var navigation = icon is not null;
        var background = Parent?.BackColor ?? Theme.Background;
        e.Graphics.Clear(background);
        var fill = navigation
            ? current ? Theme.Selected : hovered ? Theme.Panel : background
            : !Enabled ? Theme.Sidebar
            : primary ? pressed ? Theme.GoldPressed : hovered ? Theme.GoldHover : Theme.Gold
            : pressed ? Theme.Border : hovered ? Theme.Hover : Theme.Panel;
        var color = !Enabled ? Theme.Inactive
            : navigation ? current ? Theme.Gold : Theme.Muted
            : primary ? Theme.Background : Theme.Foreground;
        var stroke = navigation ? fill : primary && Enabled ? fill : Theme.Border;
        var focus = Focused && ShowFocusCues;
        if (focus)
            stroke = primary && Enabled ? Theme.Foreground : Theme.Gold;
        var bounds = ClientRectangle;
        bounds.Width--;
        bounds.Height--;
        CompanionDrawing.Surface(e.Graphics, bounds, LogicalToDeviceUnits(8), fill, stroke);

        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine |
            (ShowKeyboardCues ? TextFormatFlags.Default : TextFormatFlags.HidePrefix);
        if (icon is { } menuIcon)
        {
            if (current)
            {
                var height = LogicalToDeviceUnits(18);
                using var rail = new SolidBrush(Theme.Gold);
                e.Graphics.FillRectangle(rail, 0, (Height - height) / 2, LogicalToDeviceUnits(3), height);
            }
            var size = LogicalToDeviceUnits(18);
            CompanionDrawing.Icon(e.Graphics, menuIcon, new Rectangle(LogicalToDeviceUnits(12), (Height - size) / 2, size, size), color);
            var left = LogicalToDeviceUnits(42);
            var textBounds = new Rectangle(left, 0, Math.Max(0, Width - left - LogicalToDeviceUnits(7)), Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, textBounds, color, flags | TextFormatFlags.Left);
        }
        else
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, color, flags | TextFormatFlags.HorizontalCenter);
    }
}

internal sealed class CompanionCheckBox : CheckBox
{
    public CompanionCheckBox(string text)
    {
        Text = text;
        AutoSize = true;
        Padding = new Padding(13, 0, 0, 0);
        MinimumSize = new Size(0, 34);
        Cursor = Cursors.Hand;
        Margin = new Padding(0, 0, 12, 0);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? Theme.Background);
        var size = LogicalToDeviceUnits(17);
        var box = new Rectangle(1, (Height - size) / 2, size, size);
        var border = !Enabled ? Theme.Border : Focused || Checked || ClientRectangle.Contains(PointToClient(MousePosition))
            ? Theme.Gold : Theme.Inactive;
        var fill = !Checked ? Theme.Panel : Enabled ? Theme.Gold : Theme.Border;
        CompanionDrawing.Surface(e.Graphics, box, LogicalToDeviceUnits(4), fill, border);
        if (Checked)
        {
            using var pen = new Pen(Enabled ? Theme.Background : Theme.Inactive, LogicalToDeviceUnits(2))
                { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            e.Graphics.DrawLines(pen, [new PointF(box.X + size * .24f, box.Y + size * .54f),
                new(box.X + size * .43f, box.Y + size * .72f), new(box.X + size * .77f, box.Y + size * .33f)]);
        }
        var left = size + LogicalToDeviceUnits(9);
        var bounds = new Rectangle(left, 0, Math.Max(0, Width - left), Height);
        TextRenderer.DrawText(e.Graphics, Text, Font, bounds, Enabled ? Theme.Foreground : Theme.Inactive,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine |
            (ShowKeyboardCues ? TextFormatFlags.Default : TextFormatFlags.HidePrefix));
    }
}

internal sealed class CompanionComboBox : ComboBox
{
    private const int PaintMessage = 0x000F;
    private const int PrintMessage = 0x0317;
    private const int PrintClientMessage = 0x0318;

    public CompanionComboBox()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        FlatStyle = FlatStyle.Flat;
        DrawMode = DrawMode.OwnerDrawFixed;
        BackColor = Theme.Panel;
        ForeColor = Theme.Foreground;
        Width = 172;
        Margin = Padding.Empty;
        IntegralHeight = false;
        MaxDropDownItems = 12;
        Cursor = Cursors.Hand;
        ResizeItems();
    }

    [System.ComponentModel.DefaultValue("")]
    internal string EmptyText { get; set; } = "";

    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); ResizeItems(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); ResizeItems(); }
    protected override void OnDropDown(EventArgs e)
    {
        var wanted = Items.Cast<object>().Select(item => TextRenderer.MeasureText(GetItemText(item), Font).Width)
            .DefaultIfEmpty(Width).Max() + LogicalToDeviceUnits(38);
        DropDownWidth = Math.Min(Screen.FromControl(this).WorkingArea.Width, Math.Max(Width, wanted));
        base.OnDropDown(e);
        Invalidate();
    }
    protected override void OnDropDownClosed(EventArgs e) { base.OnDropDownClosed(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
    protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if ((e.State & DrawItemState.ComboBoxEdit) != 0)
            return;
        var selected = (e.State & DrawItemState.Selected) != 0;
        using var fill = new SolidBrush(selected ? Theme.Selected : Theme.Panel);
        e.Graphics.FillRectangle(fill, e.Bounds);
        if (e.Index >= 0)
        {
            var bounds = Rectangle.Inflate(e.Bounds, -LogicalToDeviceUnits(10), 0);
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, bounds,
                selected ? Theme.Gold : Theme.Foreground,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix);
        }
    }

    protected override void WndProc(ref Message message)
    {
        // Keep the system's dropdown, focus, selection and keyboard handling. Paint the closed field
        // over the native border and arrow, which are outside the owner-drawn item rectangle.
        base.WndProc(ref message);
        if (message.Msg != PaintMessage && message.Msg != PrintMessage && message.Msg != PrintClientMessage)
            return;
        if (!IsHandleCreated || IsDisposed || Width <= 0 || Height <= 0)
            return;
        if (message.Msg != PaintMessage && message.WParam == 0)
            return;
        using var graphics = message.Msg == PaintMessage ? CreateGraphics() : Graphics.FromHdc(message.WParam);
        DrawField(graphics);
    }

    private void ResizeItems() => ItemHeight = Math.Max(Font.Height + LogicalToDeviceUnits(12), LogicalToDeviceUnits(29));

    private void DrawField(Graphics graphics)
    {
        using var background = new SolidBrush(Parent?.BackColor ?? Theme.Background);
        graphics.FillRectangle(background, ClientRectangle);
        var bounds = ClientRectangle;
        bounds.Width--;
        bounds.Height--;
        var border = Enabled && (Focused || DroppedDown) ? Theme.Gold : Theme.Border;
        CompanionDrawing.Surface(graphics, bounds, LogicalToDeviceUnits(7), Enabled ? Theme.Panel : Theme.Sidebar, border);
        var selected = SelectedItem is not null;
        var inset = LogicalToDeviceUnits(10);
        var arrowWidth = LogicalToDeviceUnits(30);
        var text = selected ? GetItemText(SelectedItem) : EmptyText;
        var textBounds = new Rectangle(inset, 0, Math.Max(0, Width - inset - arrowWidth), Height);
        TextRenderer.DrawText(graphics, text, Font, textBounds, Enabled && selected ? Theme.Foreground : Theme.Inactive,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        var centerX = Width - arrowWidth / 2f;
        var centerY = Height / 2f;
        var half = LogicalToDeviceUnits(4);
        using var pen = new Pen(Enabled ? Theme.Gold : Theme.Inactive, Math.Max(1f, 1.4f * DeviceDpi / 96f)) { LineJoin = LineJoin.Round };
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var drop = DroppedDown ? -1 : 1;
        graphics.DrawLines(pen, [new PointF(centerX - half, centerY - drop * half / 2f), new(centerX, centerY + drop * half / 2f),
            new(centerX + half, centerY - drop * half / 2f)]);
    }
}

internal static class CompanionDrawing
{
    public static void Surface(Graphics graphics, Rectangle bounds, int radius, Color fill, Color stroke)
    {
        if (bounds.Width < 1 || bounds.Height < 1) return;
        var diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        using var path = new GraphicsPath();
        if (diameter <= 0) path.AddRectangle(bounds);
        else
        {
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
        }
        var previous = graphics.SmoothingMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(fill);
        using var pen = new Pen(stroke);
        graphics.FillPath(brush, path);
        graphics.DrawPath(pen, path);
        graphics.SmoothingMode = previous;
    }

    public static void Icon(Graphics graphics, NavigationIcon icon, Rectangle bounds, Color color)
    {
        var saved = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.TranslateTransform(bounds.X, bounds.Y);
        graphics.ScaleTransform(bounds.Width / 18f, bounds.Height / 18f);
        using var pen = new Pen(color, 1.4f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        switch (icon)
        {
            case NavigationIcon.Outgoing:
                graphics.DrawPolygon(pen, [new(2, 8), new(16, 2), new(12, 16), new(8, 10)]);
                graphics.DrawLine(pen, 8, 10, 16, 2);
                break;
            case NavigationIcon.Capture:
                graphics.DrawLines(pen, [new(2, 3), new(16, 3), new(16, 12), new(8, 12), new(4, 15), new(4, 12), new(2, 12), new(2, 3)]);
                graphics.DrawLine(pen, 5, 6, 13, 6);
                graphics.DrawLine(pen, 5, 9, 10, 9);
                break;
            case NavigationIcon.Game:
                graphics.DrawRectangle(pen, 2, 3, 14, 10);
                graphics.DrawLine(pen, 6, 16, 12, 16);
                graphics.DrawLine(pen, 9, 13, 9, 16);
                break;
            case NavigationIcon.Models:
                graphics.DrawPolygon(pen, [new(9, 2), new(16, 6), new(9, 10), new(2, 6)]);
                graphics.DrawLines(pen, [new(2, 9), new(9, 13), new(16, 9)]);
                graphics.DrawLines(pen, [new(2, 12), new(9, 16), new(16, 12)]);
                break;
            case NavigationIcon.Glossary:
                graphics.DrawPolygon(pen, [new(2, 3), new(5, 3), new(9, 5), new(13, 3), new(16, 3),
                    new(16, 14), new(13, 14), new(9, 16), new(5, 14), new(2, 14)]);
                graphics.DrawLine(pen, 9, 5, 9, 16);
                break;
            case NavigationIcon.Settings:
                graphics.DrawLine(pen, 2, 5, 16, 5);
                graphics.DrawLine(pen, 2, 9, 16, 9);
                graphics.DrawLine(pen, 2, 13, 16, 13);
                graphics.DrawLine(pen, 6, 3, 6, 7);
                graphics.DrawLine(pen, 12, 7, 12, 11);
                graphics.DrawLine(pen, 7, 11, 7, 15);
                break;
        }
        graphics.Restore(saved);
    }
}

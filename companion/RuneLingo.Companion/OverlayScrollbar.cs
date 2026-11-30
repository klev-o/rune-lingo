namespace RuneLingo.Companion;

internal sealed class OverlayScrollbar : Form
{
    private const int WheelNotch = 120;
    private int total;
    private int row;
    private int page;
    private int wheelRemainder;
    private int? dragOffset;
    private readonly System.Windows.Forms.Timer dragTimer = new() { Interval = 16 };

    public event Action<int>? ScrollRequested;
    public event Action<int>? WheelRequested;

    public OverlayScrollbar()
    {
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        BackColor = Theme.Panel;
        DoubleBuffered = true;
        ResizeRedraw = true;
        Opacity = 0.88;
        dragTimer.Tick += (_, _) =>
        {
            if ((MouseButtons & MouseButtons.Left) == 0)
                EndDrag();
            else
                Seek(PointToClient(Cursor.Position).Y);
        };
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
            return parameters;
        }
    }

    public void SetPosition(int currentRow, int totalRows, int pageRows)
    {
        if ((row, total, page) == (currentRow, totalRows, pageRows))
            return;
        (row, total, page) = (currentRow, totalRows, pageRows);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var thumb = new SolidBrush(Theme.Gold);
        e.Graphics.FillRectangle(thumb, Thumb());
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || total < 2)
            return;
        var thumb = Thumb();
        dragOffset = e.Y >= thumb.Top && e.Y < thumb.Bottom ? e.Y - thumb.Top : thumb.Height / 2;
        dragTimer.Start();
        Seek(e.Y);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragOffset is not null)
            Seek(e.Y);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || dragOffset is null)
            return;
        Seek(e.Y);
        EndDrag();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible)
        {
            EndDrag();
            wheelRemainder = 0;
        }
    }

    private void EndDrag()
    {
        dragOffset = null;
        dragTimer.Stop();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            dragTimer.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        wheelRemainder += e.Delta;
        var notches = wheelRemainder / WheelNotch;
        wheelRemainder %= WheelNotch;
        if (notches != 0)
            WheelRequested?.Invoke(notches);
    }

    private Rectangle Thumb()
    {
        var track = Math.Max(1, ClientSize.Height - 4);
        var height = Math.Clamp((int)Math.Round(track * (page / (double)Math.Max(1, total))), Math.Min(16, track), track);
        var y = 2 + (int)Math.Round((track - height) * (row / (double)Math.Max(1, total - 1)));
        return new Rectangle(3, y, Math.Max(1, ClientSize.Width - 6), height);
    }

    private void Seek(int y)
    {
        var travel = ClientSize.Height - 4 - Thumb().Height;
        if (travel <= 0 || dragOffset is not { } offset)
            return;
        var fraction = Math.Clamp((y - offset - 2) / (double)travel, 0, 1);
        ScrollRequested?.Invoke((int)Math.Round(fraction * (total - 1)));
    }
}

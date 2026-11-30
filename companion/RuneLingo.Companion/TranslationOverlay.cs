namespace RuneLingo.Companion;

internal sealed class TranslationOverlay : Form
{
    private readonly TextBox text = new()
    {
        Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, WordWrap = true,
        ScrollBars = ScrollBars.Vertical, BackColor = Theme.Panel, ForeColor = Theme.Foreground,
        BorderStyle = BorderStyle.None, TabStop = false
    };

    public TranslationOverlay()
    {
        Text = "RuneLingo";
        ShowInTaskbar = false;
        TopMost = true;
        FormBorderStyle = FormBorderStyle.SizableToolWindow;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(430, 172);
        MinimumSize = new Size(310, 130);
        BackColor = Theme.Panel;
        Padding = new Padding(12);
        Opacity = 0.94;
        Controls.Add(text);
    }

    protected override bool ShowWithoutActivation => true;

    public void Display(string original, string translation)
    {
        text.Text = $"{translation}{Environment.NewLine}{Environment.NewLine}{original}";
        text.SelectionStart = 0;
        text.ScrollToCaret();
    }
}

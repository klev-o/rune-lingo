namespace RuneLingo.Companion;

internal sealed partial class MainWindow
{
    private readonly List<Action> languageBindings = [];
    private readonly Dictionary<Label, Func<string>> statusTexts = [];
    private bool updatingLanguage;

    private void RefreshInterfaceLanguage()
    {
        updatingLanguage = true;
        SuspendLayout();
        try
        {
            foreach (var apply in languageBindings)
                apply();
            foreach (var (label, text) in statusTexts)
                label.Text = text();
            messages.RefreshInterfaceLanguage();
            overlay?.SetEmptyText(T("Ожидаем сообщения WoW", "Waiting for WoW chat"));
            if (gameDraftText is { } preview)
            {
                gameDraftPreview = preview();
                if (overlay is not null)
                    UpdateGameTools();
            }
            if (currentDestination is { } destination)
                ShowView(destination.Content);
            UpdateControls();
        }
        finally
        {
            updatingLanguage = false;
            ResumeLayout(performLayout: true);
        }
    }

    private void BindLanguage(Action apply)
    {
        apply();
        languageBindings.Add(apply);
    }

    private TControl BindText<TControl>(TControl control, string ru, string en) where TControl : Control =>
        BindText(control, () => T(ru, en));

    private TControl BindText<TControl>(TControl control, Func<string> text) where TControl : Control
    {
        BindLanguage(() => control.Text = text());
        return control;
    }

    private ToolStripItem AddMenuItem(ContextMenuStrip menu, string ru, string en, EventHandler click)
    {
        var item = menu.Items.Add("", null, click);
        BindLanguage(() => item.Text = T(ru, en));
        return item;
    }

    private void BindOptions(ComboBox picker, Func<object[]> options, int defaultIndex)
    {
        BindLanguage(() =>
        {
            var selected = picker.SelectedIndex < 0 ? defaultIndex : picker.SelectedIndex;
            picker.BeginUpdate();
            try
            {
                picker.Items.Clear();
                picker.Items.AddRange(options());
                picker.SelectedIndex = selected;
            }
            finally
            {
                picker.EndUpdate();
            }
        });
    }

    private static object[] ChatLanguageLabels() => Languages
        .Select(language => T(language.RussianName, language.Name)).ToArray();

    private void SetStatus(Label label, Func<string>? text)
    {
        if (text is null)
            statusTexts.Remove(label);
        else
            statusTexts[label] = text;
        label.Text = text?.Invoke() ?? "";
    }
}

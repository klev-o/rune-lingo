using RuneLingo.Core;

namespace RuneLingo.Companion;

internal sealed partial class MainWindow
{
    private const string GlossarySettingsFile = "glossary.json";
    private readonly Panel glossaryView;
    private readonly ComboBox glossarySource = Combo();
    private readonly ComboBox glossaryTarget = Combo();
    private readonly Label glossaryStatus = Caption("");
    private readonly ListView glossaryList = new()
    {
        View = View.Details, Dock = DockStyle.Fill, FullRowSelect = true, MultiSelect = false,
        HideSelection = false, BackColor = Theme.Panel, ForeColor = Theme.Foreground, BorderStyle = BorderStyle.None
    };
    private readonly TextBox glossarySearch = new()
    {
        Dock = DockStyle.Fill, BackColor = Theme.Panel, ForeColor = Theme.Foreground,
        BorderStyle = BorderStyle.FixedSingle
    };
    private Dictionary<string, GlossaryEntry> glossaryOverrides = new(StringComparer.Ordinal);

    private void LoadGlossary()
    {
        var stored = LocalSettings.Load<GlossaryEntry[]>(GlossarySettingsFile);
        if (stored is null) return;
        foreach (var entry in stored)
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.Id) || entry.Forms is not { Count: > 0 } ||
                entry.Forms.Any(pair => pair.Value is not { Translation: { } translation, Aliases: { } aliases } ||
                    (translation.Length > 0 && !WowGlossary.IsValidText(translation)) ||
                    aliases.Any(alias => alias is null || !WowGlossary.IsValidText(alias))))
                continue;
            glossaryOverrides[entry.Id] = entry;
        }
        if (glossaryOverrides.Count > 0)
            ollama.Glossary = MergeGlossary(glossaryOverrides, 1);
    }

    private Panel BuildGlossary()
    {
        var labels = Languages.Select(language => Russian ? language.RussianName : language.Name).ToArray();
        glossarySource.Items.AddRange(labels);
        glossaryTarget.Items.AddRange(labels);
        glossarySource.SelectedIndex = 1;
        glossaryTarget.SelectedIndex = 0;
        glossarySource.AccessibleName = T("Язык выражения", "Expression language");
        glossaryTarget.AccessibleName = T("Язык перевода", "Translation language");
        glossarySearch.PlaceholderText = T("Найти сокращение или перевод", "Find an abbreviation or translation");
        glossarySearch.AccessibleName = T("Поиск по словарю", "Search the glossary");
        glossaryList.AccessibleName = T("Игровые выражения", "Game expressions");
        glossaryList.Columns.Add(T("Как пишут в чате", "What players type"));
        glossaryList.Columns.Add(T("Как переводить", "Preferred translation"));
        glossaryList.ShowItemToolTips = true;
        glossaryList.OwnerDraw = true;
        glossaryList.DrawColumnHeader += (_, e) => DrawGlossaryCell(e.Graphics, e.Bounds, e.Header?.Text ?? "", Theme.Hover, Theme.Muted);
        glossaryList.DrawItem += (_, e) => e.DrawDefault = false;
        glossaryList.DrawSubItem += (_, e) =>
        {
            var selected = e.Item?.Selected == true;
            var background = selected ? Theme.Selected : e.ItemIndex % 2 == 0 ? Theme.Panel : Theme.Sidebar;
            DrawGlossaryCell(e.Graphics, e.Bounds, e.SubItem?.Text ?? "", background, selected ? Theme.Gold : Theme.Foreground);
        };
        glossaryList.ClientSizeChanged += (_, _) =>
        {
            var available = Math.Max(0, glossaryList.Width - SystemInformation.VerticalScrollBarWidth - 5);
            glossaryList.Columns[0].Width = available / 2;
            glossaryList.Columns[1].Width = available - glossaryList.Columns[0].Width;
        };
        var add = Action(T("Добавить…", "Add…"), true);
        var edit = Action(T("Изменить…", "Edit…"));
        var reset = Action(T("Восстановить", "Restore"));
        edit.Enabled = reset.Enabled = false;
        glossarySource.SelectedIndexChanged += (_, _) => RefreshGlossaryList();
        glossaryTarget.SelectedIndexChanged += (_, _) => RefreshGlossaryList();
        glossarySearch.TextChanged += (_, _) => RefreshGlossaryList();
        glossaryList.SelectedIndexChanged += (_, _) =>
        {
            var selection = SelectedGlossaryEntry();
            edit.Enabled = selection is not null;
            reset.Enabled = selection is not null && glossaryOverrides.ContainsKey(selection.Id);
            reset.Text = selection is not null && WowGlossary.Default.Entries.Any(entry => entry.Id == selection.Id)
                ? T("Восстановить", "Restore") : T("Удалить", "Remove");
        };
        glossaryList.DoubleClick += (_, _) => edit.PerformClick();
        add.Click += (_, _) => EditGlossaryEntry(null);
        edit.Click += (_, _) =>
        {
            if (SelectedGlossaryEntry() is { } entry)
                EditGlossaryEntry(entry);
        };
        reset.Click += (_, _) =>
        {
            if (SelectedGlossaryEntry() is not { } entry) return;
            if (MessageBox.Show(this,
                    T("Убрать пользовательскую настройку для этого выражения?", "Remove the custom setting for this expression?"),
                    glossaryNav.Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                return;
            var updated = new Dictionary<string, GlossaryEntry>(glossaryOverrides);
            updated.Remove(entry.Id);
            SaveGlossary(updated);
        };
        RefreshGlossaryList();

        var filters = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
        filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        var from = LabeledField(T("Язык выражения", "Expression language"), glossarySource);
        var to = LabeledField(T("Перевод на", "Translate to"), glossaryTarget);
        from.Margin = to.Margin = new Padding(0, 0, 12, 0);
        filters.Controls.Add(from, 0, 0);
        filters.Controls.Add(to, 1, 0);
        filters.Controls.Add(LabeledField(T("Поиск", "Search"), TextField(glossarySearch)), 2, 0);
        var list = Section((glossaryList, 100), (Row(add, edit, reset), null), (StatusLine(glossaryStatus), null));
        return Page((Section((filters, null)), null), (list, 100));
    }

    private void DrawGlossaryCell(Graphics graphics, Rectangle bounds, string text, Color fill, Color color)
    {
        using var brush = new SolidBrush(fill);
        graphics.FillRectangle(brush, bounds);
        bounds.Inflate(-LogicalToDeviceUnits(8), 0);
        TextRenderer.DrawText(graphics, text, glossaryList.Font, bounds, color, TextFormatFlags.VerticalCenter |
            TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }

    private GlossaryEntry? SelectedGlossaryEntry() =>
        glossaryList.SelectedItems.Count == 1 ? glossaryList.SelectedItems[0].Tag as GlossaryEntry : null;

    private void RefreshGlossaryList(string? selectedId = null)
    {
        selectedId ??= SelectedGlossaryEntry()?.Id;
        var source = TranslationLanguages.TagFor(Languages[glossarySource.SelectedIndex].Name)!;
        var target = TranslationLanguages.TagFor(Languages[glossaryTarget.SelectedIndex].Name)!;
        var query = glossarySearch.Text.Trim();
        glossaryList.BeginUpdate();
        try
        {
            glossaryList.Items.Clear();
            foreach (var entry in ollama.Glossary.Entries.Where(entry => entry.Forms.ContainsKey(source))
                         .OrderBy(entry => string.Join(", ", WowGlossary.SearchForms(entry.Forms[source])), StringComparer.CurrentCultureIgnoreCase))
            {
                var forms = string.Join(", ", WowGlossary.SearchForms(entry.Forms[source]));
                var output = entry.Forms.GetValueOrDefault(target)?.Translation;
                if (!forms.Contains(query, StringComparison.CurrentCultureIgnoreCase) &&
                    output?.Contains(query, StringComparison.CurrentCultureIgnoreCase) != true)
                    continue;
                var translation = string.IsNullOrEmpty(output) ? "—" : output;
                var row = new ListViewItem([forms, translation]) { Tag = entry, ToolTipText = $"{forms}\n{translation}" };
                glossaryList.Items.Add(row);
                if (entry.Id == selectedId)
                {
                    row.Selected = true;
                    row.EnsureVisible();
                }
            }
        }
        finally { glossaryList.EndUpdate(); }
        glossaryStatus.Text = glossaryList.Items.Count == 0 ? T("Нет выражений для этого поиска.", "No matching expressions.") : "";
    }

    private void EditGlossaryEntry(GlossaryEntry? entry)
    {
        using var dialog = new Form
        {
            Text = entry is null ? T("Новое выражение", "New expression") : T("Изменить выражение", "Edit expression"),
            StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, ShowInTaskbar = false,
            AutoScaleMode = AutoScaleMode.Dpi, Font = bodyFont, BackColor = Theme.Background, ForeColor = Theme.Foreground,
            Padding = new Padding(12, 0, 12, 10), ClientSize = new Size(700, 500), MinimumSize = new Size(600, 440)
        };
        var exact = new CompanionCheckBox(T("Подставлять перевод в фразах точно по словарю", "Use the exact translation within sentences"))
            { Checked = entry?.ExactInSentences == true };
        var columns = new DataGridView
        {
            Dock = DockStyle.Fill, BackgroundColor = Theme.Panel, GridColor = Theme.Border, BorderStyle = BorderStyle.FixedSingle,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells,
            EnableHeadersVisualStyles = false, EditMode = DataGridViewEditMode.EditOnEnter
        };
        columns.AccessibleName = T("Варианты по языкам", "Forms by language");
        columns.DefaultCellStyle.BackColor = Theme.Panel;
        columns.DefaultCellStyle.ForeColor = Theme.Foreground;
        columns.DefaultCellStyle.SelectionBackColor = Theme.Border;
        columns.DefaultCellStyle.SelectionForeColor = Theme.Foreground;
        columns.ColumnHeadersDefaultCellStyle.BackColor = Theme.Background;
        columns.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Muted;
        columns.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = T("Язык", "Language"), ReadOnly = true, FillWeight = 65 });
        columns.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = T("Как пишут · через ;", "What players type · separate with ;"), FillWeight = 125 });
        columns.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = T("Как переводить", "Preferred translation"), FillWeight = 110, MaxInputLength = 100 });
        foreach (var language in Languages)
        {
            var tag = TranslationLanguages.TagFor(language.Name)!;
            var form = entry?.Forms.GetValueOrDefault(tag);
            columns.Rows.Add(Russian ? language.RussianName : language.Name, form is null ? "" : string.Join("; ", form.Aliases),
                form?.Translation ?? "");
        }

        var error = Caption("");
        var save = Action(T("Сохранить", "Save"), true);
        var cancel = Action(T("Отмена", "Cancel"));
        cancel.DialogResult = DialogResult.Cancel;
        dialog.CancelButton = cancel;
        dialog.Controls.Add(Page(
            (Caption(T("Укажи написание и перевод для нужных языков. Пустые строки можно оставить.",
                "Enter the wording and translation for the languages you need. Other rows can stay empty.")), null),
            (Caption(T("Перевод тоже распознаётся в чате как вариант написания.",
                "The preferred translation is also recognized as a form of the expression.")), null),
            (columns, 100), (exact, null), (error, null), (Row(save, cancel), null)));
        dialog.Shown += (_, _) =>
        {
            columns.CurrentCell = columns.Rows[glossarySource.SelectedIndex].Cells[1];
            columns.Focus();
        };
        save.Click += (_, _) =>
        {
            columns.EndEdit();
            var forms = new Dictionary<string, GlossaryForm>();
            for (var index = 0; index < Languages.Count; index++)
            {
                var row = columns.Rows[index];
                var output = WowGlossary.Normalize(row.Cells[2].Value?.ToString() ?? "");
                var aliases = (row.Cells[1].Value?.ToString() ?? "").Split(';')
                    .Select(WowGlossary.Normalize).Where(value => value.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (output.Length == 0 && aliases.Length == 0) continue;
                if ((output.Length > 0 && !WowGlossary.IsValidText(output)) || aliases.Any(alias => !WowGlossary.IsValidText(alias)))
                {
                    error.Text = T("Каждый вариант должен содержать букву или цифру и занимать до 100 знаков.",
                        "Each form needs a letter or digit and must be at most 100 characters.");
                    return;
                }
                var tag = TranslationLanguages.TagFor(Languages[index].Name)!;
                forms.Add(tag, new GlossaryForm(output, aliases));
            }
            if (forms.Count == 0 || !forms.Values.Any(form => form.Translation.Length > 0))
            {
                error.Text = T("Заполни хотя бы один перевод.", "Enter at least one translation.");
                return;
            }
            var value = new GlossaryEntry(entry?.Id ?? Guid.NewGuid().ToString("N"), exact.Checked, forms);
            foreach (var (tag, form) in forms)
            {
                var duplicates = ollama.Glossary.Entries.Where(other => other.Id != value.Id && other.Forms.ContainsKey(tag))
                    .SelectMany(other => WowGlossary.SearchForms(other.Forms[tag]));
                if (WowGlossary.SearchForms(form).Intersect(duplicates, StringComparer.OrdinalIgnoreCase).FirstOrDefault() is { } duplicate)
                {
                    error.Text = T($"«{duplicate}» уже есть для этого языка. Измени существующее выражение.",
                        $"“{duplicate}” already exists for this language. Edit the existing expression.");
                    return;
                }
            }
            var updated = new Dictionary<string, GlossaryEntry>(glossaryOverrides) { [value.Id] = value };
            if (SaveGlossary(updated, value.Id))
                dialog.DialogResult = DialogResult.OK;
            else
                error.Text = T("Не удалось сохранить словарь.", "Could not save the glossary.");
        };
        dialog.ShowDialog(this);
    }

    private static WowGlossary MergeGlossary(Dictionary<string, GlossaryEntry> updated, int revision) =>
        new(WowGlossary.Default.Entries.Where(entry => !updated.ContainsKey(entry.Id)).Concat(updated.Values), revision);

    private bool SaveGlossary(Dictionary<string, GlossaryEntry> updated, string? selectedId = null)
    {
        var dictionary = MergeGlossary(updated, ollama.Glossary.Revision + 1);
        if (!LocalSettings.TrySave(GlossarySettingsFile, updated.Values.ToArray()))
        {
            glossaryStatus.Text = T("Не удалось сохранить словарь.", "Could not save the glossary.");
            return false;
        }
        glossaryOverrides = updated;
        ollama.Glossary = dictionary;
        RefreshGlossaryList(selectedId);
        glossaryStatus.Text = T("Сохранено. Изменения действуют для новых переводов.", "Saved. Changes apply to new translations.");
        return true;
    }
}

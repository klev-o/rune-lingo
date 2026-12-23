using System.Text.Json;
using RuneLingo.Core;

namespace RuneLingo.Companion;

internal sealed partial class MainWindow
{
    private const string GlossaryStateFile = "glossary-state.json";
    private const int GlossaryPackLimit = 8;
    private readonly ContextMenuStrip glossaryPackagesMenu = new();
    private GlossaryPack[] importedGlossaries = [];
    private bool glossaryStartupWarning;
    private bool glossaryFileBusy;

    private void ConfigureGlossaryPackages(Control anchor)
    {
        var menu = glossaryPackagesMenu;
        AddMenuItem(menu, "Импорт из JSON…", "Import JSON…", async (_, _) => await ImportGlossaryAsync());
        var manage = AddMenuItem(menu, "Управление пакетами…", "Manage packs…", (_, _) => ManageGlossaryPacks());
        var share = AddMenuItem(menu, "Поделиться личными правками…", "Share personal entries…",
            async (_, _) => await ExportGlossaryAsync(false));
        var shareSelected = AddMenuItem(menu, "Поделиться выбранной записью…", "Share selected entry…",
            async (_, _) =>
            {
                if (SelectedGlossaryEntry() is { } selected)
                    await ExportGlossaryAsync(false, selected);
            });
        AddMenuItem(menu, "Резервная копия словаря…", "Back up glossary…", async (_, _) => await ExportGlossaryAsync(true));
        menu.Opening += (_, eventArgs) =>
        {
            eventArgs.Cancel = glossaryFileBusy;
            manage.Enabled = importedGlossaries.Length > 0;
            share.Enabled = glossaryOverrides.Count > 0;
            shareSelected.Enabled = SelectedGlossaryEntry() is not null;
        };
        anchor.Click += (_, _) => menu.Show(anchor, new Point(0, anchor.Height));
    }

    private async Task ImportGlossaryAsync()
    {
        if (glossaryFileBusy)
            return;
        using var picker = new OpenFileDialog { Filter = "JSON (*.json)|*.json", CheckFileExists = true, Multiselect = false };
        if (picker.ShowDialog(this) != DialogResult.OK)
            return;

        glossaryFileBusy = true;
        try
        {
            var file = await GlossaryPack.ReadAsync(picker.FileName);
            if (closed)
                return;
            if (file.Backup is { } backup)
            {
                var description = FormatText($"Пакетов: {backup.Packs.Length}. Личных записей: {backup.Personal.Length}.\n\nВосстановление заменит текущие подключённые пакеты и личные правки.",
                    $"Packs: {backup.Packs.Length}. Personal entries: {backup.Personal.Length}.\n\nRestoring replaces the current imported packs and personal edits.");
                if (ConfirmGlossaryImport(description))
                    SaveGlossaryState(backup.Packs, backup.Personal.ToDictionary(entry => entry.Id, StringComparer.Ordinal));
                return;
            }

            var pack = file.Pack!;
            var current = importedGlossaries.FirstOrDefault(item => item.PackId == pack.PackId);
            var installed = current ?? (pack.PackId == GlossaryPack.BuiltIn.PackId ? GlossaryPack.BuiltIn : null);
            if (installed is not null && pack.Version <= installed.Version)
            {
                SetStatus(glossaryStatus, () => FormatText($"Уже доступна версия {installed.Version} этого пакета.",
                    $"Version {installed.Version} of this pack is already available."));
                return;
            }
            if (current is null && importedGlossaries.Length >= GlossaryPackLimit)
            {
                SetStatus(glossaryStatus, () => T("Сначала отключите один из пакетов.", "Remove one of the installed packs first."));
                return;
            }
            var info = PreviewGlossaryPack(pack);
            if (!ConfirmGlossaryImport(info))
                return;
            var updated = current is null ? importedGlossaries.Append(pack).ToArray() :
                importedGlossaries.Select(item => item.PackId == pack.PackId ? pack : item).ToArray();
            SaveGlossaryState(updated, glossaryOverrides);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            if (!closed)
                SetStatus(glossaryStatus, () => T("Не удалось импортировать JSON. Проверьте формат и версию пакета.",
                    "Could not import JSON. Check the glossary format and version."));
        }
        finally { glossaryFileBusy = false; }
    }

    private string PreviewGlossaryPack(GlossaryPack pack)
    {
        var current = ollama.Glossary.Entries.ToDictionary(entry => entry.Id, StringComparer.Ordinal);
        var names = ollama.Glossary.Entries.SelectMany(entry => entry.Forms.SelectMany(form =>
            WowGlossary.SearchForms(form.Value).Select(name => (entry.Id, form.Key, Name: WowGlossary.Normalize(name)))))
            .ToLookup(item => (item.Key, item.Name.ToUpperInvariant()), item => item.Id);
        var newEntries = pack.Entries.Count(entry => !current.ContainsKey(entry.Id));
        var languages = pack.Entries.SelectMany(entry => entry.Forms.Keys).Distinct().Order().ToArray();
        var conflicts = pack.Entries.Count(entry => entry.Forms.Any(pair =>
            current.TryGetValue(entry.Id, out var existing) && existing.Forms.TryGetValue(pair.Key, out var original) &&
                !WowGlossary.SameForm(original, new GlossaryForm(pair.Value.Preferred, pair.Value.Aliases ?? [])) ||
            (pair.Value.Aliases ?? []).Prepend(pair.Value.Preferred).Where(name => name.Length > 0).Any(name =>
                names[(pair.Key, WowGlossary.Normalize(name).ToUpperInvariant())].Any(other => other != entry.Id))));
        var title = $"{pack.Title} · v{pack.Version}";
        var languageList = string.Join(", ", languages);
        return FormatText($"{title}\n\nЯзыки: {languageList}\nНовые записи: {newEntries}\nЗаписи с отличиями или совпадающими написаниями: {conflicts}\n\nЛичные правки имеют приоритет.",
            $"{title}\n\nLanguages: {languageList}\nNew entries: {newEntries}\nEntries with differences or overlapping forms: {conflicts}\n\nPersonal edits take priority.");
    }

    private bool ConfirmGlossaryImport(string description) => MessageBox.Show(this, description,
        T("Импорт словаря", "Import glossary"), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;

    private async Task ExportGlossaryAsync(bool backup, GlossaryEntry? selected = null)
    {
        if (glossaryFileBusy)
            return;
        var chosen = selected is null
            ? ollama.Glossary.Entries.Where(entry => glossaryOverrides.ContainsKey(entry.Id)).ToArray()
            : [selected];
        if (!backup && chosen.Length == 0)
            return;
        using var picker = new SaveFileDialog { Filter = "JSON (*.json)|*.json", DefaultExt = "json", AddExtension = true,
            FileName = backup ? "RuneLingo-glossary-backup.json" : "RuneLingo-glossary.json", OverwritePrompt = true };
        if (picker.ShowDialog(this) != DialogResult.OK)
            return;

        glossaryFileBusy = true;
        try
        {
            byte[] data;
            if (backup)
                data = GlossaryPack.Serialize(CurrentGlossaryState(importedGlossaries, glossaryOverrides));
            else
            {
                var packEntries = chosen.Select(entry => new GlossaryPackEntry(entry.Id,
                    entry.ExactInSentences ? "exact" : "hint", entry.Forms.ToDictionary(pair => pair.Key,
                        pair => new GlossaryPackForm(pair.Value.Translation, pair.Value.Aliases)),
                    entry.Guards.Where(guard => entry.Forms.TryGetValue(guard.Language, out var form) && guard.Forms.All(name =>
                        WowGlossary.SearchForms(form).Contains(name, StringComparer.OrdinalIgnoreCase))).ToArray(),
                    entry.Usage)).ToArray();
                var pack = new GlossaryPack(1, $"shared-{Guid.NewGuid():N}", 1, "wow-forever",
                    T("Словарь RuneLingo", "RuneLingo glossary"), packEntries);
                pack.Validate();
                data = GlossaryPack.Serialize(pack);
            }
            if (data.Length > GlossaryPack.MaxFileBytes)
                throw new InvalidDataException("Glossary export exceeds the file limit.");
            // Write next to the destination and replace it only after the complete file is available.
            var temporary = picker.FileName + $".{Guid.NewGuid():N}.tmp";
            try
            {
                await File.WriteAllBytesAsync(temporary, data);
                File.Move(temporary, picker.FileName, overwrite: true);
            }
            finally
            {
                try { File.Delete(temporary); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
            if (!closed)
                SetStatus(glossaryStatus, () => T("Словарь экспортирован.", "Glossary exported."));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            if (!closed)
                SetStatus(glossaryStatus, () => T("Не удалось экспортировать словарь.", "Could not export the glossary."));
        }
        finally { glossaryFileBusy = false; }
    }

    private void ManageGlossaryPacks()
    {
        using var dialog = new Form
        {
            Text = T("Пакеты словаря", "Glossary packs"), StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(585, 330), MinimumSize = new Size(520, 285), MinimizeBox = false,
            ShowInTaskbar = false, Padding = new Padding(12), Font = bodyFont, BackColor = Theme.Background,
            ForeColor = Theme.Foreground
        };
        var list = new ListBox { Dock = DockStyle.Fill, BackColor = Theme.Panel, ForeColor = Theme.Foreground };
        var priority = Action(T("Выше приоритет", "Raise priority"));
        var remove = Action(T("Отключить", "Remove pack"));
        var close = Action(T("Закрыть", "Close"));
        close.DialogResult = DialogResult.Cancel;
        dialog.CancelButton = close;
        void Refresh()
        {
            list.Items.Clear();
            foreach (var pack in importedGlossaries.Reverse())
                list.Items.Add($"{pack.Title} · v{pack.Version}");
            if (list.Items.Count > 0)
                list.SelectedIndex = 0;
            priority.Enabled = list.Items.Count > 1 && list.SelectedIndex > 0;
            remove.Enabled = list.Items.Count > 0;
        }
        list.SelectedIndexChanged += (_, _) =>
        {
            priority.Enabled = list.SelectedIndex > 0;
            remove.Enabled = list.SelectedIndex >= 0;
        };
        priority.Click += (_, _) =>
        {
            if (list.SelectedIndex <= 0)
                return;
            var index = importedGlossaries.Length - 1 - list.SelectedIndex;
            var updated = importedGlossaries.ToArray();
            (updated[index], updated[index + 1]) = (updated[index + 1], updated[index]);
            if (SaveGlossaryState(updated, glossaryOverrides))
            {
                Refresh();
                list.SelectedIndex = updated.Length - 2 - index;
            }
        };
        remove.Click += (_, _) =>
        {
            if (list.SelectedIndex < 0)
                return;
            var index = importedGlossaries.Length - 1 - list.SelectedIndex;
            if (ConfirmGlossaryImport(FormatText($"Отключить пакет «{importedGlossaries[index].Title}»?",
                $"Remove the pack “{importedGlossaries[index].Title}”?")) &&
                SaveGlossaryState(importedGlossaries.Where((_, position) => position != index).ToArray(), glossaryOverrides))
                Refresh();
        };
        Refresh();
        dialog.Controls.Add(Page(
            (Caption(FormatText($"Встроенный пакет v{GlossaryPack.BuiltIn.Version}. В списке выше — больший приоритет.",
                $"Built-in pack v{GlossaryPack.BuiltIn.Version}. Packs at the top take priority.")), null),
            (list, 100), (Row(priority, remove, close), null)));
        dialog.ShowDialog(this);
    }

    private void EditGlossaryUsage(GlossaryEntry entry)
    {
        var from = TranslationLanguages.TagFor(Languages[glossarySource.SelectedIndex].Name)!;
        var to = TranslationLanguages.TagFor(Languages[glossaryTarget.SelectedIndex].Name)!;
        var previous = entry.Usage.FirstOrDefault(usage => usage.From == from && usage.To == to);
        var examples = previous?.Examples ?? [];
        using var dialog = new Form
        {
            Text = T("Пояснение к переводу", "Translation usage"), StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(590, 335), MinimumSize = new Size(555, 325), MinimizeBox = false, ShowInTaskbar = false,
            Padding = new Padding(12), Font = bodyFont, BackColor = Theme.Background, ForeColor = Theme.Foreground
        };
        var note = new TextBox { Text = previous?.Note ?? "", MaxLength = 500 };
        var source = new TextBox { Text = examples.FirstOrDefault()?.Source ?? "", MaxLength = 320 };
        var translation = new TextBox { Text = examples.FirstOrDefault()?.Translation ?? "", MaxLength = 320 };
        var status = Caption("");
        var save = Action(T("Сохранить", "Save"), true);
        var cancel = Action(T("Отмена", "Cancel"));
        cancel.DialogResult = DialogResult.Cancel;
        dialog.CancelButton = cancel;
        save.Click += (_, _) =>
        {
            var original = source.Text.Trim();
            var translated = translation.Text.Trim();
            if ((original.Length == 0) != (translated.Length == 0))
            {
                status.Text = T("Заполните обе строки примера.", "Fill in both sides of the example.");
                return;
            }
            var first = original.Length == 0 ? [] : new[] { new GlossaryExample(original, translated) };
            var usage = new GlossaryUsage(from, to, note.Text.Trim() is { Length: > 0 } text ? text : null,
                first.Concat(examples.Skip(1)).ToArray());
            var updated = new Dictionary<string, GlossaryOverride>(glossaryOverrides);
            var personal = updated.GetValueOrDefault(entry.Id) ?? new GlossaryOverride(entry.Id, null, []);
            updated[entry.Id] = personal with { Usage = (personal.Usage ?? [])
                .Where(item => item.From != from || item.To != to).Append(usage).ToArray() };
            if (SaveGlossary(updated, entry.Id))
                dialog.DialogResult = DialogResult.OK;
            else
                status.Text = T("Не удалось сохранить пояснение.", "Could not save this usage.");
        };
        dialog.Controls.Add(Page(
            (LabeledField(T("Пояснение", "Note"), TextField(note)), null),
            (LabeledField(T("Пример на исходном языке", "Example in the source language"), TextField(source)), null),
            (LabeledField(T("Пример перевода", "Example translation"), TextField(translation)), null),
            (StatusLine(status), null), (Row(save, cancel), null)));
        dialog.ShowDialog(this);
    }

    private static GlossaryBackup CurrentGlossaryState(GlossaryPack[] packs, Dictionary<string, GlossaryOverride> personal) =>
        new(GlossaryPack.BackupKind, 1, packs, personal.Values.ToArray());

    private bool SaveGlossaryState(GlossaryPack[] packs, Dictionary<string, GlossaryOverride> personal, string? selectedId = null)
    {
        try
        {
            var state = CurrentGlossaryState(packs, personal);
            state.Validate();
            if (GlossaryPack.Serialize(state).Length > GlossaryPack.MaxFileBytes)
                throw new InvalidDataException("The saved glossary exceeds the file limit.");
            var revision = ollama.Glossary.Revision + 1;
            var dictionary = WowGlossary.FromPacks(packs, personal.Values, revision);
            var packages = ReferenceEquals(packs, importedGlossaries) ? packageGlossary :
                personal.Count == 0 ? dictionary : WowGlossary.FromPacks(packs, [], revision);
            if (!LocalSettings.TrySave(GlossaryStateFile, state))
                throw new IOException("Could not save the glossary.");
            importedGlossaries = packs;
            glossaryOverrides = personal;
            packageGlossary = packages;
            ollama.Glossary = dictionary;
            RefreshGlossaryList(selectedId);
            SetStatus(glossaryStatus, () => T("Сохранено. Изменения действуют для новых переводов.", "Saved. Changes apply to new translations."));
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            SetStatus(glossaryStatus, () => T("Не удалось сохранить словарь. Проверьте содержимое пакета и место на диске.",
                "Could not save the glossary. Check the pack contents and available disk space."));
            return false;
        }
    }
}

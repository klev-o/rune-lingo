using System.Net;
using RuneLingo.Core;

namespace RuneLingo.Companion;

internal sealed partial class MainWindow
{
    private const string ModelSettingsFile = "active-model.json";
    private static readonly bool Russian = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";
    private static readonly CatalogEntry[] Catalog =
    [
        new(OllamaTranslator.RecommendedModel, "Qwen3 4B Instruct",
            T("По умолчанию. Подходит для общения в группе, торговли и перевода своих реплик.",
                "Default choice for party chat, trade, and translating your own messages."),
            2.5, 3.2, 3.2),
        new("qwen3:0.6b", "Qwen3 0.6B",
            T("Для слабых ПК. Поможет уловить общий смысл, но иногда теряет детали и игровой сленг.",
                "For low-spec PCs. Gets the gist across, but may miss details and game slang."),
            0.52, 0.93, 0.93),
        new(OllamaModelName.HyMtSmall, "Tencent Hy-MT3 1.8B",
            T("Лёгкая модель для частых реплик. Подойдёт, если хочется переводить чат на лету и оставить игре больше памяти.",
                "A lightweight translator for busy chats and PCs that need more memory for the game."),
            1.35, 1.6, 2.8),
        new("qwen3.5:4b-q4_K_M", "Qwen3.5 4B",
            T("Вариант для сленга и реплик вперемешку на разных языках. Потребляет больше памяти, чем модель по умолчанию.",
                "An option for slang and mixed-language chat. Uses more memory than the default."),
            3.4, 3.5, 5.5),
        new(OllamaModelName.TranslateGemma, "Google TranslateGemma 4B",
            T("Для обычных фраз, например чтобы спросить дорогу или написать ответ. Сокращения из игры может переводить буквально.",
                "For everyday phrases like asking directions or writing a reply. May take game abbreviations literally."),
            3.3, 3.5, 5),
        new(OllamaModelName.HyMtLarge, "Tencent Hy-MT3 7B",
            T("Если есть запас видеопамяти. Можно попробовать для длинных реплик и фраз, смысл которых легко потерять.",
                "Worth trying for longer or ambiguous messages when there is plenty of video memory to spare."),
            5.15, 5.4, 7.2)
    ];

    private readonly ComboBox models = Combo();
    private readonly Label modelStatus = Caption("");
    private readonly Button reloadButton = Action(T("Обновить список", "Refresh list"));
    private readonly Button customModelButton = Action(T("Другая модель…", "Other model…"));
    private readonly Button cancelDownloadButton = Action(T("Отменить загрузку", "Cancel download"));
    private readonly List<(CatalogEntry Entry, Button Button, Label State)> catalogActions = [];
    private string? preferredModelName = LocalSettings.Load<string>(ModelSettingsFile);
    private CancellationTokenSource? downloadRequest;
    private bool modelsReady;
    private bool refreshing;

    private Panel BuildModels()
    {
        models.Dock = DockStyle.Fill;
        models.DropDownWidth = 490;
        models.DrawMode = DrawMode.OwnerDrawFixed;
        models.DrawItem += (_, e) =>
        {
            var selected = (e.State & DrawItemState.Selected) != 0;
            using var background = new SolidBrush(selected ? Theme.Border : Theme.Panel);
            e.Graphics.FillRectangle(background, e.Bounds);
            if (e.Index >= 0 && models.Items[e.Index] is ModelOption option)
                TextRenderer.DrawText(e.Graphics, option.DisplayName, e.Font, e.Bounds,
                    Theme.Foreground, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            e.DrawFocusRectangle();
        };
        models.AccessibleName = T("Активная модель", "Active model");
        models.SelectedIndexChanged += (_, _) =>
        {
            if (!refreshing) UpdateControls();
        };
        models.SelectionChangeCommitted += (_, _) => SaveModelChoice();
        reloadButton.Click += async (_, _) => await RefreshModelsAsync();
        customModelButton.Click += async (_, _) => await ChooseCustomModelAsync();
        cancelDownloadButton.Click += (_, _) => downloadRequest?.Cancel();

        var picker = new TableLayoutPanel
        {
            ColumnCount = 3, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 3, 0, 3)
        };
        picker.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        picker.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        picker.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        models.Margin = new Padding(3, 7, 5, 3);
        picker.Controls.Add(models, 0, 0);
        picker.Controls.Add(reloadButton, 1, 0);
        picker.Controls.Add(customModelButton, 2, 0);

        var status = TwoColumns();
        modelStatus.Anchor = AnchorStyles.Left;
        status.Controls.Add(modelStatus, 0, 0);
        status.Controls.Add(cancelDownloadButton, 1, 0);
        status.SizeChanged += (_, _) => ResizeStatusText();
        cancelDownloadButton.VisibleChanged += (_, _) => ResizeStatusText();
        void ResizeStatusText()
        {
            var buttonWidth = cancelDownloadButton.Visible
                ? cancelDownloadButton.PreferredSize.Width + cancelDownloadButton.Margin.Horizontal : 0;
            modelStatus.MaximumSize = new Size(Math.Max(1, status.ClientSize.Width - buttonWidth - modelStatus.Margin.Horizontal), 0);
        }

        var catalog = BuildCatalog();
        return Page(
            (Caption(T("Активная модель перевода", "Active translation model")), null),
            (picker, null),
            (status, null),
            (new Label
            {
                Text = T("Каталог моделей", "Model catalog"), AutoSize = true, ForeColor = Theme.Foreground,
                Margin = new Padding(3, 10, 3, 3)
            }, null),
            (Caption(T("Видеопамять указана для перевода. Оставьте запас для WoW.",
                "Video memory figures cover translation. Leave room for WoW.")), null),
            (catalog, 100));
    }

    private Panel BuildCatalog()
    {
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = new Padding(0, 7, 0, 0) };
        var cards = new TableLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
            ColumnCount = 1, RowCount = Catalog.Length,
            Margin = Padding.Empty, Padding = Padding.Empty
        };
        cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var wrapped = new List<Label>();
        foreach (var entry in Catalog)
        {
            var card = TwoColumns();
            card.BackColor = Theme.Panel;
            card.Padding = new Padding(10, 5, 10, 8);
            card.Margin = new Padding(0, 0, 0, 6);
            var title = new Label
            {
                Text = entry.Title, AutoSize = true,
                ForeColor = OllamaModelName.Matches(entry.Name, OllamaTranslator.RecommendedModel)
                    ? Theme.Gold : Theme.Foreground,
                Anchor = AnchorStyles.Left
            };
            var button = Action(T("Скачать", "Download"), title.ForeColor == Theme.Gold);
            button.AccessibleName = T($"Скачать {entry.Title}", $"Download {entry.Title}");
            button.Click += async (_, _) => await DownloadModelAsync(entry.Name, entry.Title);
            var state = Caption("");
            state.Margin = new Padding(3, 10, 3, 9);
            var actions = Row(button, state);
            actions.Dock = DockStyle.None;
            actions.Anchor = AnchorStyles.Right;
            actions.Margin = Padding.Empty;
            catalogActions.Add((entry, button, state));
            var description = Caption(entry.Description);
            var footprint = Caption(entry.Footprint);
            footprint.Margin = new Padding(3, 5, 3, 1);
            card.Controls.Add(title, 0, 0);
            card.Controls.Add(actions, 1, 0);
            card.Controls.Add(description, 0, 1);
            card.SetColumnSpan(description, 2);
            card.Controls.Add(footprint, 0, 2);
            card.SetColumnSpan(footprint, 2);
            wrapped.Add(description);
            wrapped.Add(footprint);
            cards.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            cards.Controls.Add(card, 0, cards.Controls.Count);
        }

        scroll.Controls.Add(cards);
        scroll.SizeChanged += (_, _) =>
        {
            var width = Math.Max(1, scroll.Width - SystemInformation.VerticalScrollBarWidth - 2);
            cards.SuspendLayout();
            foreach (var label in wrapped)
                label.MaximumSize = new Size(Math.Max(1, width - label.Parent!.Padding.Horizontal - label.Margin.Horizontal), 0);
            cards.ResumeLayout(performLayout: true);
        };
        return scroll;
    }

    private static TableLayoutPanel TwoColumns()
    {
        var table = new TableLayoutPanel
        {
            ColumnCount = 2, Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 3, 0, 0)
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        return table;
    }

    private async Task RefreshModelsAsync(string? downloadedName = null, string? downloadedTitle = null)
    {
        if (refreshing || closed)
            return;

        refreshing = true;
        modelsReady = false;
        UpdateControls();
        var previousName = (models.SelectedItem as ModelOption)?.Model.Name;
        try
        {
            var installed = await ollama.ListModelsAsync(lifetime.Token);
            if (closed) return;
            models.BeginUpdate();
            try
            {
                models.Items.Clear();
                foreach (var model in installed)
                    models.Items.Add(new ModelOption(model));
                var choice = InstalledModel(preferredModelName) ?? InstalledModel(OllamaTranslator.RecommendedModel) ??
                    InstalledModel(previousName) ?? models.Items.OfType<ModelOption>().FirstOrDefault();
                models.SelectedItem = choice;
            }
            finally { models.EndUpdate(); }
            modelsReady = true;
            modelStatus.Text = downloadedName is not null
                ? (InstalledModel(downloadedName) is not null
                    ? T($"Готово: {downloadedTitle}. Модель доступна в списке выше.",
                        $"Ready: {downloadedTitle}. The model is available in the list above.")
                    : T("Загрузка завершена. Обновите список, чтобы найти модель.",
                        "Download complete. Refresh the list to find the model."))
                : installed.Length == 0
                    ? T("Ollama подключена. Скачайте модель из каталога.", "Ollama is connected. Download a model from the catalog.")
                    : T("Ollama подключена. Выбор сохраняется между запусками.", "Ollama is connected. Your selection is saved.");
        }
        catch (Exception error) when (IsServiceError(error))
        {
            if (closed) return;
            modelStatus.Text = T("Запустите Ollama и обновите список моделей.", "Start Ollama and refresh the model list.");
        }
        finally
        {
            refreshing = false;
            UpdateControls();
        }
    }

    private ModelOption? InstalledModel(string? name) => name is null ? null :
        models.Items.OfType<ModelOption>().FirstOrDefault(option => OllamaModelName.Matches(option.Model.Name, name));

    private void SaveModelChoice()
    {
        if (!modelsReady || models.SelectedItem is not ModelOption selection)
            return;
        preferredModelName = selection.Model.Name;
        modelStatus.Text = LocalSettings.TrySave(ModelSettingsFile, preferredModelName)
            ? T($"{selection.DisplayName} выбрана для перевода.", $"{selection.DisplayName} selected for translation.")
            : T("Модель выбрана на этот сеанс. Сохранить выбор не удалось.",
                "Model selected for this session. The selection could not be saved.");
    }

    private async Task ChooseCustomModelAsync()
    {
        using var dialog = new Form
        {
            Text = T("Другая модель Ollama", "Other Ollama model"), StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
            AutoScaleMode = AutoScaleMode.Dpi, Font = bodyFont, BackColor = Theme.Background, ForeColor = Theme.Foreground,
            Padding = new Padding(12, 0, 12, 8), ClientSize = new Size(490, 166)
        };
        var nameBox = new TextBox
        {
            Dock = DockStyle.Fill, BackColor = Theme.Panel, ForeColor = Theme.Foreground,
            AccessibleName = T("Имя модели в Ollama", "Ollama model name"), MaxLength = 400,
            PlaceholderText = "name:tag"
        };
        var hint = Caption(T("Введите точное имя из Ollama. Можно указать имя с тегом\nили ссылку в формате hf.co/автор/модель:тег.",
            "Enter the exact Ollama model name. You can include a tag\nor use hf.co/author/model:tag."));
        var submit = Action(T("Скачать", "Download"), true);
        var cancel = Action(T("Отмена", "Cancel"));
        submit.DialogResult = DialogResult.OK;
        cancel.DialogResult = DialogResult.Cancel;
        submit.Enabled = false;
        nameBox.TextChanged += (_, _) =>
        {
            var name = nameBox.Text.Trim();
            var installed = InstalledModel(name) is not null;
            submit.Text = installed ? T("Выбрать", "Select") : T("Скачать", "Download");
            submit.Enabled = installed || OllamaModelName.CanDownload(name);
        };
        dialog.AcceptButton = submit;
        dialog.CancelButton = cancel;
        dialog.Controls.Add(Page((hint, null), (nameBox, null), (Row(submit, cancel), null)));
        dialog.ActiveControl = nameBox;
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        var name = nameBox.Text.Trim();
        if (InstalledModel(name) is { } model)
        {
            models.SelectedItem = model;
            SaveModelChoice();
            return;
        }
        await DownloadModelAsync(name, name);
    }

    private async Task DownloadModelAsync(string name, string title)
    {
        if (!modelsReady || refreshing || downloadRequest is not null || InstalledModel(name) is not null ||
            !OllamaModelName.CanDownload(name))
            return;

        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        downloadRequest = request;
        modelStatus.Text = T($"Подготовка загрузки {title}…", $"Preparing {title}…");
        UpdateControls();
        try
        {
            var progress = new Progress<ModelDownload>(update =>
            {
                if (closed || downloadRequest != request || request.IsCancellationRequested || refreshing)
                    return;
                modelStatus.Text = update.Total > 0
                    ? T($"{title} · загрузка файла {Math.Clamp((double)update.Completed / update.Total, 0, 1):P0}",
                        $"{title} · downloading file {Math.Clamp((double)update.Completed / update.Total, 0, 1):P0}")
                    : T($"{title} · загрузка и проверка…", $"{title} · downloading and verifying…");
            });
            await ollama.DownloadAsync(name, progress, request.Token);
            await RefreshModelsAsync(name, title);
        }
        catch (Exception error) when (IsServiceError(error))
        {
            if (closed) return;
            modelStatus.Text = error switch
            {
                _ when request.IsCancellationRequested => T("Загрузка отменена.", "Download canceled."),
                HttpRequestException { StatusCode: HttpStatusCode.NotFound } =>
                    T("Модель не найдена. Проверьте имя и тег.", "Model not found. Check the name and tag."),
                _ => T("Загрузка не завершилась. Проверьте версию Ollama, сеть и свободное место.",
                    "Download failed. Check the Ollama version, the network, and free disk space.")
            };
        }
        finally
        {
            downloadRequest = null;
            UpdateControls();
        }
    }

    private void UpdateModelControls(ModelOption? active)
    {
        var idle = !refreshing && downloadRequest is null;
        reloadButton.Enabled = idle;
        customModelButton.Enabled = modelsReady && idle;
        models.Enabled = modelsReady && models.Items.Count > 0;
        cancelDownloadButton.Visible = downloadRequest is not null;
        cancelDownloadButton.Enabled = !refreshing && downloadRequest is { IsCancellationRequested: false };
        foreach (var (entry, button, state) in catalogActions)
        {
            var installed = InstalledModel(entry.Name);
            var isActive = installed is not null && ReferenceEquals(installed, active) && modelsReady;
            state.Text = isActive ? T("Активна", "Active") : T("Установлена", "Installed");
            state.ForeColor = isActive ? Theme.Gold : Theme.Muted;
            state.Visible = installed is not null;
            button.Visible = installed is null;
            button.Enabled = modelsReady && idle && installed is null;
        }
    }

    private sealed record CatalogEntry(string Name, string Title, string Description, double Disk, double VramMin, double VramMax)
    {
        public string Footprint
        {
            get
            {
                var vram = VramMin == VramMax ? $"{VramMin:0.##}" : $"{VramMin:0.##}–{VramMax:0.##}";
                return T($"На диске ≈ {Disk:0.##} ГБ   ·   Видеопамять ≈ {vram} ГБ",
                    $"On disk ≈ {Disk:0.##} GB   ·   Video memory ≈ {vram} GB");
            }
        }
    }

    private sealed record ModelOption(LocalModel Model)
    {
        public string DisplayName { get; } =
            Catalog.FirstOrDefault(entry => OllamaModelName.Matches(Model.Name, entry.Name))?.Title ?? Model.Name;
        public override string ToString() => DisplayName;
    }
}

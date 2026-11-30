using System.Text.Json;
using RuneLingo.Core;

namespace RuneLingo.Companion;

internal sealed class MainWindow : Form
{
    private static readonly bool Russian = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";
    private static readonly (string Name, string RussianName)[] Languages =
    [
        ("Russian", "Русский"), ("English", "Английский"), ("German", "Немецкий"),
        ("French", "Французский"), ("Spanish", "Испанский"), ("Portuguese", "Португальский"),
        ("Italian", "Итальянский"), ("Polish", "Польский"), ("Ukrainian", "Украинский"),
        ("Simplified Chinese", "Упрощённый китайский"), ("Korean", "Корейский"), ("Japanese", "Японский")
    ];

    private readonly OllamaTranslator ollama;
    private readonly CancellationTokenSource lifetime = new();
    private readonly System.Windows.Forms.Timer captureTimer = new() { Interval = 450 };
    private readonly Icon mark = Theme.CreateIcon();
    private readonly NotifyIcon tray;
    private readonly ContextMenuStrip trayMenu = new();
    private readonly Font titleFont = new("Segoe UI Semibold", 20);
    private readonly Font bodyFont = new("Segoe UI", 10);
    private readonly Panel views = new() { Dock = DockStyle.Fill };
    private readonly TextBox sourceText = Editor(false);
    private readonly TextBox resultText = Editor(true);
    private readonly ComboBox languages = Combo();
    private readonly ComboBox models = Combo();
    private readonly CaptureHistoryView messages = new();
    private readonly Label engineStatus = Caption("");
    private readonly Label translationStatus = Caption("");
    private readonly Label modelStatus = Caption("");
    private readonly Label captureStatus = Caption(T("Захват выключен.", "Capture is off."));
    private readonly Label exportStatus = Caption("");
    private readonly Button translateButton = Action(T("Перевести", "Translate"), true);
    private readonly Button cancelTranslationButton = Action(T("Отменить", "Cancel"));
    private readonly Button copyButton = Action(T("Копировать", "Copy"));
    private readonly Button overlayButton = Action(T("Открыть поверх игры", "Open overlay"));
    private readonly Button reloadButton = Action(T("Обновить список", "Refresh list"));
    private readonly Button downloadButton = Action(T("Скачать Qwen3 4B Instruct", "Download Qwen3 4B Instruct"), true);
    private readonly Button cancelDownloadButton = Action(T("Отменить", "Cancel"));
    private readonly Button stopCaptureButton = Action(T("Остановить", "Stop"));
    private readonly Button useMessageButton = Action(T("В переводчик", "Use in translator"), true);
    private readonly Button exportHistoryButton = Action(T("Экспорт истории…", "Export history…"));
    private readonly Button translateNav = Action(T("Перевод", "Translate"));
    private readonly Button modelsNav = Action(T("Модели", "Models"));
    private readonly Button captureNav = Action(T("Источник", "Capture"));
    private readonly Panel translationView;
    private readonly Panel modelView;
    private readonly Panel captureView;
    private CancellationTokenSource? translationRequest;
    private CancellationTokenSource? downloadRequest;
    private CaptureSource? captureSource;
    private DateTime? lastCaptureBatchAt;
    private TranslationOverlay? overlay;
    private string currentOriginal = "";
    private bool modelsReady;
    private bool refreshing;
    private bool reading;
    private bool exporting;
    private bool closed;

    public MainWindow(OllamaTranslator ollama)
    {
        this.ollama = ollama;
        Text = "RuneLingo";
        Icon = mark;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = bodyFont;
        BackColor = Theme.Background;
        ForeColor = Theme.Foreground;
        ClientSize = new Size(760, 585);
        MinimumSize = new Size(650, 510);
        Padding = new Padding(20, 14, 20, 16);

        translationView = BuildTranslator();
        modelView = BuildModels();
        captureView = BuildCapture();
        views.Controls.AddRange([translationView, modelView, captureView]);
        translateNav.Click += (_, _) => ShowView(translationView);
        modelsNav.Click += (_, _) => ShowView(modelView);
        captureNav.Click += (_, _) => ShowView(captureView);
        var nav = Row(translateNav, modelsNav, captureNav);
        nav.Dock = DockStyle.Top;
        var header = BuildHeader();
        Controls.Add(views);
        Controls.Add(nav);
        Controls.Add(header);
        ShowView(translationView);

        trayMenu.Items.Add(T("Открыть RuneLingo", "Open RuneLingo"), null, (_, _) => RestoreWindow());
        trayMenu.Items.Add(T("Выйти", "Exit"), null, (_, _) => Close());
        tray = new NotifyIcon { Icon = mark, Text = "RuneLingo", Visible = true, ContextMenuStrip = trayMenu };
        tray.DoubleClick += (_, _) => RestoreWindow();
        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized)
                Hide();
        };
        Shown += async (_, _) => await RefreshModelsAsync();
        captureTimer.Tick += async (_, _) => await ReadCaptureAsync();
        UpdateControls();
    }

    private Panel BuildHeader()
    {
        var header = new Panel { Dock = DockStyle.Top, Height = 66 };
        var glyph = new Panel { Location = new Point(0, 5), Size = new Size(43, 43) };
        glyph.Paint += (_, e) => Theme.DrawMark(e.Graphics, glyph.ClientRectangle);
        var title = new Label
        {
            Text = "RuneLingo", Font = titleFont, ForeColor = Theme.Foreground,
            AutoSize = true, Location = new Point(55, 0)
        };
        engineStatus.Location = new Point(57, 37);
        engineStatus.Text = T("Поиск локального AI-движка…", "Checking the local AI engine…");
        header.Controls.AddRange([glyph, title, engineStatus]);
        return header;
    }

    private Panel BuildTranslator()
    {
        languages.Items.AddRange(Languages.Select(language => Russian ? language.RussianName : language.Name).ToArray());
        languages.SelectedIndex = Russian ? 0 : 1;
        sourceText.MaxLength = OllamaTranslator.MaxTextLength;
        sourceText.AccessibleName = T("Оригинал", "Original");
        resultText.AccessibleName = T("Перевод", "Translation");
        languages.AccessibleName = T("Язык перевода", "Target language");
        translateButton.Click += async (_, _) => await TranslateAsync();
        cancelTranslationButton.Click += (_, _) => translationRequest?.Cancel();
        sourceText.TextChanged += (_, _) => ClearResult();
        languages.SelectedIndexChanged += (_, _) => ClearResult();
        copyButton.Click += (_, _) => CopyResult();
        overlayButton.Click += (_, _) => ToggleOverlay();
        var modelLink = Action(T("Настроить модель", "Set up model"));
        modelLink.Click += (_, _) => ShowView(modelView);

        return Page(
            (Row(Caption(T("Язык перевода", "Target language")), languages, modelLink), null),
            (Caption(T("Оригинал", "Original")), null),
            (sourceText, 50),
            (Row(translateButton, cancelTranslationButton), null),
            (Caption(T("Перевод", "Translation")), null),
            (resultText, 50),
            (Row(copyButton, overlayButton), null),
            (translationStatus, null));
    }

    private Panel BuildModels()
    {
        models.Width = 290;
        models.AccessibleName = T("Активная модель", "Active model");
        reloadButton.Click += async (_, _) => await RefreshModelsAsync();
        models.SelectedIndexChanged += (_, _) => UpdateControls();
        downloadButton.Click += async (_, _) => await DownloadAsync();
        cancelDownloadButton.Click += (_, _) => downloadRequest?.Cancel();
        return Page(
            (Caption(T("Активная локальная модель", "Active local model")), null),
            (Row(models, reloadButton), null),
            (Caption(T("Рекомендуемая модель · Qwen3 4B Instruct · около 2,5 ГБ",
                "Recommended model · Qwen3 4B Instruct · about 2.5 GB")), null),
            (Row(downloadButton, cancelDownloadButton), null),
            (modelStatus, null));
    }

    private Panel BuildCapture()
    {
        var choose = Action(T("Выбрать WoWChatLog.txt", "Choose WoWChatLog.txt"));
        var pixel = Action("Pixel Relay", true);
        var demo = Action(T("Добавить пример", "Add sample"));
        choose.Click += async (_, _) => await ChooseLogAsync();
        pixel.Click += async (_, _) => await StartCaptureAsync(
            new CaptureSource("Pixel Relay", new PixelRelayCapture()));
        demo.Click += (_, _) => messages.Append([new ChatMessage("Party", "RuneLingo",
            "LFG Deadmines. Need one healer and a tank.", "")], example: true);
        stopCaptureButton.Click += (_, _) => StopCapture();
        useMessageButton.Click += (_, _) => UseMessage();
        exportHistoryButton.Click += async (_, _) => await ExportHistoryAsync();
        messages.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0) UseMessage();
        };
        messages.SelectionChanged += (_, _) => UpdateControls();
        return Page(
            (Row(pixel, stopCaptureButton), null),
            (Row(choose, demo), null),
            (captureStatus, null),
            (messages, 100),
            (Row(useMessageButton, exportHistoryButton, exportStatus), null));
    }

    private void ShowView(Panel target)
    {
        foreach (Control view in views.Controls)
            view.Visible = ReferenceEquals(view, target);
        translateNav.ForeColor = ReferenceEquals(target, translationView) ? Theme.Gold : Theme.Foreground;
        modelsNav.ForeColor = ReferenceEquals(target, modelView) ? Theme.Gold : Theme.Foreground;
        captureNav.ForeColor = ReferenceEquals(target, captureView) ? Theme.Gold : Theme.Foreground;
    }

    private async Task RefreshModelsAsync()
    {
        if (refreshing || closed)
            return;

        refreshing = true;
        modelsReady = false;
        UpdateControls();
        var selected = (models.SelectedItem as ModelOption)?.Model.Name;
        try
        {
            var installed = await ollama.ListModelsAsync(lifetime.Token);
            if (closed) return;
            models.Items.Clear();
            foreach (var model in installed)
                models.Items.Add(new ModelOption(model));
            var preferred = Array.FindIndex(installed, entry => entry.Name == selected);
            if (preferred < 0)
                preferred = Array.FindIndex(installed, entry => entry.Name == OllamaTranslator.RecommendedModel);
            models.SelectedIndex = preferred >= 0 || installed.Length == 0 ? preferred : 0;
            modelsReady = true;
            modelStatus.Text = installed.Length == 0
                ? T("Скачайте рекомендованную модель или установите другую в Ollama.",
                    "Download the recommended model or install another one in Ollama.")
                : T("Ollama подключена.", "Ollama is connected.");
        }
        catch (Exception error) when (IsServiceError(error))
        {
            if (closed) return;
            modelStatus.Text = T("Запустите Ollama и обновите список моделей.",
                "Start Ollama and refresh the model list.");
        }
        finally
        {
            refreshing = false;
            UpdateControls();
        }
    }

    private async Task TranslateAsync()
    {
        if (!translateButton.Enabled || models.SelectedItem is not ModelOption active)
            return;

        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        translationRequest = request;
        var original = sourceText.Text;
        var language = Languages[languages.SelectedIndex].Name;
        translationStatus.Text = T("Переводим на этом компьютере…", "Translating on this computer…");
        UpdateControls();
        try
        {
            var translated = await ollama.TranslateAsync(original, language, active.Model.Name, request.Token);
            if (closed || request.IsCancellationRequested) return;
            currentOriginal = original;
            resultText.Text = translated;
            overlay?.Display(original, translated);
            translationStatus.Text = "";
        }
        catch (Exception error) when (IsServiceError(error) || error is ModelMissingException)
        {
            if (closed) return;
            translationStatus.Text = error switch
            {
                OperationCanceledException when request.IsCancellationRequested => T("Перевод отменён.", "Translation canceled."),
                OperationCanceledException => T("Модель не успела ответить.", "The model took too long to respond."),
                ModelMissingException => T("Модель недоступна. Обновите список моделей.", "Model unavailable. Refresh the model list."),
                HttpRequestException => T("Проверьте, что Ollama запущена и модель доступна.", "Check that Ollama is running and the model is available."),
                _ => T("Не удалось получить перевод с сохранением игрового текста.", "Could not obtain a translation with the game text preserved.")
            };
        }
        finally
        {
            translationRequest = null;
            UpdateControls();
        }
    }

    private async Task DownloadAsync()
    {
        if (!downloadButton.Enabled)
            return;

        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        downloadRequest = request;
        modelStatus.Text = T("Подготовка загрузки…", "Preparing download…");
        UpdateControls();
        try
        {
            var progress = new Progress<ModelDownload>(update =>
            {
                if (closed || downloadRequest != request || request.IsCancellationRequested)
                    return;
                modelStatus.Text = update.Total > 0
                    ? T("Загрузка слоя", "Downloading layer") + $" · {Math.Clamp((double)update.Completed / update.Total, 0, 1):P0}"
                    : T("Загрузка и проверка модели…", "Downloading and verifying the model…");
            });
            await ollama.DownloadAsync(progress, request.Token);
            await RefreshModelsAsync();
        }
        catch (Exception error) when (IsServiceError(error))
        {
            if (closed) return;
            modelStatus.Text = request.IsCancellationRequested
                ? T("Загрузка отменена.", "Download canceled.")
                : T("Загрузка не завершилась. Проверьте Ollama, сеть и свободное место.",
                    "Download failed. Check Ollama, the network, and free disk space.");
        }
        finally
        {
            downloadRequest = null;
            UpdateControls();
        }
    }

    private async Task ChooseLogAsync()
    {
        using var picker = new OpenFileDialog
        {
            Title = T("Журнал обычного чата WoW", "Ordinary WoW chat log"),
            Filter = "WoWChatLog.txt|WoWChatLog.txt|*.txt|*.txt",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) != DialogResult.OK)
            return;

        await StartCaptureAsync(new CaptureSource(Path.GetFileName(picker.FileName), new ChatLogTail(picker.FileName)));
    }

    private async Task StartCaptureAsync(CaptureSource source)
    {
        captureSource = source;
        lastCaptureBatchAt = null;
        captureStatus.Text = T("Подключаем источник…", "Opening capture source…");
        captureTimer.Interval = source.Provider is PixelRelayCapture ? 60 : 450;
        captureTimer.Start();
        UpdateControls();
        await ReadCaptureAsync();
    }

    private async Task ReadCaptureAsync()
    {
        var active = captureSource;
        if (reading || active is null || closed)
            return;

        reading = true;
        try
        {
            var batch = await active.Provider.ReadAsync(lifetime.Token);
            if (closed || captureSource != active) return;
            if (batch.Count > 0)
            {
                lastCaptureBatchAt = DateTime.Now;
                messages.Append(batch);
                UpdateControls();
            }
            var status = active.Provider is PixelRelayCapture relay
                ? RelayStatus(relay)
                : T("Читаем новые строки", "Reading new lines") + $" · {active.Name}";
            if (lastCaptureBatchAt is { } received)
                status += T(" · Получено в ", " · Last received ") + received.ToString("HH:mm:ss");
            if (captureStatus.Text != status)
                captureStatus.Text = status;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            if (!closed && captureSource == active)
                captureStatus.Text = T("Источник пока недоступен. Повторяем подключение.", "Capture source unavailable. Retrying.");
        }
        finally
        {
            reading = false;
        }
    }

    private static string RelayStatus(PixelRelayCapture relay)
    {
        var status = relay.State switch
        {
            PixelCaptureState.Connected => T("Полоса найдена", "Signal detected"),
            PixelCaptureState.WaitingForGame => T("Переключитесь в окно WoW", "Switch to the WoW window"),
            PixelCaptureState.Unavailable => T("Область недоступна. Проверьте оконный режим", "Region unavailable. Check windowed mode"),
            PixelCaptureState.Corrupt => T("Повреждённый сигнал. Проверьте масштаб и видимость полосы",
                "Corrupted signal. Check UI scale and strip visibility"),
            PixelCaptureState.VersionMismatch => T("Версии протокола различаются", "Protocol versions differ"),
            _ => T("Ожидаем сообщение или тест из аддона", "Waiting for chat or an addon test")
        };
        return $"Pixel Relay · {status} · {T("Строк", "Rows")} {relay.Received} · {T("Ошибок", "Errors")} {relay.Rejected + relay.Incomplete}";
    }

    private void StopCapture()
    {
        captureTimer.Stop();
        captureSource = null;
        lastCaptureBatchAt = null;
        captureStatus.Text = T("Захват выключен.", "Capture is off.");
        UpdateControls();
    }

    private async Task ExportHistoryAsync()
    {
        if (exporting || messages.CapturedCount == 0)
            return;
        exporting = true;
        exportStatus.Text = "";
        UpdateControls();
        try
        {
            using var picker = new SaveFileDialog
            {
                Title = T("Экспорт истории сеанса", "Export session history"),
                Filter = T("Текст UTF-8 (*.txt)|*.txt", "UTF-8 text (*.txt)|*.txt"),
                DefaultExt = "txt",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = $"RuneLingo-chat-{DateTime.Now:yyyy-MM-dd-HHmmss}.txt"
            };
            if (picker.ShowDialog(this) != DialogResult.OK)
                return;
            await CaptureHistoryExport.WriteAsync(picker.FileName, messages.Snapshot(), lifetime.Token);
            if (!closed)
                exportStatus.Text = T("История сохранена.", "History saved.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            if (!closed)
                exportStatus.Text = T("Не удалось сохранить историю.", "Could not save history.");
        }
        finally
        {
            exporting = false;
            UpdateControls();
        }
    }

    private void UseMessage()
    {
        if (translationRequest is not null || messages.SelectedMessage is not ChatMessage message)
            return;
        ShowView(translationView);
        if (message.Text.Length > OllamaTranslator.MaxTextLength)
        {
            translationStatus.Text = T("Сообщение слишком длинное для перевода.", "The message is too long to translate.");
            return;
        }
        sourceText.Text = message.Text;
        sourceText.Focus();
        sourceText.SelectionStart = sourceText.TextLength;
        sourceText.SelectionLength = 0;
    }

    private void CopyResult()
    {
        if (resultText.Text.TrimStart().StartsWith('/'))
        {
            translationStatus.Text = T("Перевод начинается с команды чата. Проверьте текст.",
                "The translation starts with a chat command. Review the text.");
            return;
        }
        try
        {
            Clipboard.SetText(resultText.Text);
            translationStatus.Text = T("Скопировано.", "Copied.");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            translationStatus.Text = T("Буфер обмена занят. Повторите попытку.", "The clipboard is busy. Try again.");
        }
    }

    private void ClearResult()
    {
        resultText.Clear();
        currentOriginal = "";
        translationStatus.Text = "";
        UpdateControls();
    }

    private void ToggleOverlay()
    {
        if (overlay is not null)
        {
            overlay.Close();
            return;
        }
        var screen = Screen.FromControl(this).WorkingArea;
        overlay = new TranslationOverlay { Location = new Point(screen.Left + 20, Math.Max(screen.Top, screen.Bottom - 215)) };
        overlay.FormClosed += (_, _) =>
        {
            overlay = null;
            UpdateControls();
        };
        overlay.Display(currentOriginal, resultText.Text);
        overlay.Show();
        UpdateControls();
    }

    private void UpdateControls()
    {
        if (closed) return;
        var active = models.SelectedItem as ModelOption;
        engineStatus.Text = refreshing ? T("Поиск локального AI-движка…", "Checking the local AI engine…")
            : !modelsReady ? T("Локальный AI недоступен", "Local AI unavailable")
            : active is null ? T("Ожидает выбора модели", "Waiting for a model")
            : $"Ollama · {active.Model.Name}";
        translateButton.Enabled = translationRequest is null && modelsReady && active is not null &&
            !string.IsNullOrWhiteSpace(sourceText.Text) && sourceText.TextLength <= OllamaTranslator.MaxTextLength;
        sourceText.ReadOnly = translationRequest is not null;
        languages.Enabled = translationRequest is null;
        cancelTranslationButton.Visible = translationRequest is not null;
        copyButton.Enabled = resultText.TextLength > 0;
        overlayButton.Enabled = overlay is not null || resultText.TextLength > 0;
        overlayButton.Text = overlay is null ? T("Открыть поверх игры", "Open overlay") : T("Закрыть окно перевода", "Close overlay");
        reloadButton.Enabled = !refreshing && downloadRequest is null;
        downloadButton.Enabled = modelsReady && !refreshing && downloadRequest is null &&
            !models.Items.OfType<ModelOption>().Any(option => option.Model.Name == OllamaTranslator.RecommendedModel);
        cancelDownloadButton.Visible = downloadRequest is not null;
        stopCaptureButton.Enabled = captureSource is not null;
        useMessageButton.Enabled = translationRequest is null && messages.SelectedMessage is not null;
        exportHistoryButton.Enabled = !exporting && messages.CapturedCount > 0;
    }

    private void RestoreWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        closed = true;
        lifetime.Cancel();
        captureTimer.Dispose();
        overlay?.Close();
        tray.Dispose();
        trayMenu.Dispose();
        lifetime.Dispose();
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            mark.Dispose();
            titleFont.Dispose();
            bodyFont.Dispose();
        }
    }

    private static Panel Page(params (Control Control, float? Percent)[] rows)
    {
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = rows.Length, ColumnCount = 1 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            grid.RowStyles.Add(row.Percent is float percent ? new RowStyle(SizeType.Percent, percent) : new RowStyle(SizeType.AutoSize));
            grid.Controls.Add(row.Control, 0, index);
        }
        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 12, 0, 0) };
        panel.Controls.Add(grid);
        return panel;
    }

    private static FlowLayoutPanel Row(params Control[] items)
    {
        var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 3, 0, 3) };
        row.Controls.AddRange(items);
        return row;
    }

    private static Button Action(string text, bool primary = false)
    {
        var action = new Button
        {
            Text = text, AutoSize = true, MinimumSize = new Size(0, 32), TextAlign = ContentAlignment.MiddleCenter,
            Padding = new Padding(9, 0, 9, 0), FlatStyle = FlatStyle.Flat,
            ForeColor = primary ? Theme.Background : Theme.Foreground,
            BackColor = primary ? Theme.Gold : Theme.Panel, UseVisualStyleBackColor = false
        };
        action.FlatAppearance.BorderColor = primary ? Theme.Gold : Theme.Border;
        return action;
    }

    private static Label Caption(string text) => new() { Text = text, AutoSize = true, ForeColor = Theme.Muted };

    private static TextBox Editor(bool readOnly) => new()
    {
        Dock = DockStyle.Fill, Multiline = true, ReadOnly = readOnly, WordWrap = true,
        ScrollBars = ScrollBars.Vertical, BackColor = Theme.Panel, ForeColor = Theme.Foreground,
        BorderStyle = BorderStyle.FixedSingle
    };

    private static ComboBox Combo() => new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = 165,
        BackColor = Theme.Panel, ForeColor = Theme.Foreground
    };

    private static bool IsServiceError(Exception error) =>
        error is HttpRequestException or JsonException or InvalidDataException or IOException or OperationCanceledException;

    private static string T(string ru, string en) => Russian ? ru : en;

    private sealed record CaptureSource(string Name, IChatCapture Provider);
    private sealed record ModelOption(LocalModel Model)
    {
        public override string ToString() => $"{Model.Name} · {Model.Size / 1_000_000_000d:0.0} GB";
    }
}

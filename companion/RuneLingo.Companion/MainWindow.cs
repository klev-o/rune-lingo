using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using RuneLingo.Core;

namespace RuneLingo.Companion;

internal sealed class MainWindow : Form
{
    private const int DraftHotkeyId = 1;
    private const int SuggestedChatBytes = 255;
    private const int PixelRelayPollMs = 30;
    private const string OverlayFontSettingsFile = "chat-font.json";
    private static readonly bool Russian = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";
    private static readonly IReadOnlyList<(string Name, string RussianName)> Languages = TranslationLanguages.All;

    private readonly OllamaTranslator ollama;
    private readonly TranslationQueue translationQueue;
    private readonly CancellationTokenSource lifetime = new();
    private readonly System.Windows.Forms.Timer captureTimer = new() { Interval = 450 };
    private readonly System.Windows.Forms.Timer gameTimer = new() { Interval = 100 };
    private readonly GameWindow gameWindow = new();
    private readonly OverlayScrollCursor overlayScroll = new();
    private readonly Icon mark = Theme.CreateIcon();
    private readonly NotifyIcon tray;
    private readonly ContextMenuStrip trayMenu = new();
    private readonly Font titleFont = new("Segoe UI Semibold", 20);
    private readonly Font bodyFont = new("Segoe UI", 10);
    private readonly Panel views = new() { Dock = DockStyle.Fill };
    private readonly TextBox sourceText = Editor(false);
    private readonly TextBox resultText = Editor(true);
    private readonly ComboBox languages = Combo();
    private readonly ComboBox incomingLanguages = Combo();
    private readonly ComboBox models = Combo();
    private readonly CaptureHistoryView messages = new();
    private readonly CheckBox autoTranslate = new()
    {
        Text = T("Автоперевод входящих", "Auto-translate incoming"), ForeColor = Theme.Foreground, AutoSize = true,
        Margin = new Padding(12, 10, 0, 0)
    };
    private readonly CheckBox draftShortcut = new()
    {
        Text = T("Открывать в WoW по Ctrl+Alt+T", "Open from WoW with Ctrl+Alt+T"), AutoSize = true,
        ForeColor = Theme.Foreground, Margin = new Padding(10, 8, 0, 0)
    };
    private readonly Label engineStatus = Caption("");
    private readonly Label translationStatus = Caption("");
    private readonly Label modelStatus = Caption("");
    private readonly Label captureStatus = Caption(T("Захват выключен.", "Capture is off."));
    private readonly Label exportStatus = Caption("");
    private readonly Label overlayStatus = Caption("");
    private readonly Button translateButton = Action(T("Перевести", "Translate"), true);
    private readonly Button cancelTranslationButton = Action(T("Отменить", "Cancel"));
    private readonly Button copyButton = Action(T("Копировать для WoW", "Copy for WoW"));
    private readonly Button overlayButton = Action(T("Включить оверлей", "Enable overlay"));
    private readonly Button placeOverlay = Action(T("Разместить", "Position"));
    private readonly Button reloadButton = Action(T("Обновить список", "Refresh list"));
    private readonly Button downloadButton = Action(T("Скачать Qwen3 4B Instruct", "Download Qwen3 4B Instruct"), true);
    private readonly Button cancelDownloadButton = Action(T("Отменить", "Cancel"));
    private readonly Button stopCaptureButton = Action(T("Остановить", "Stop"));
    private readonly Button useMessageButton = Action(T("В переводчик", "Use in translator"), true);
    private readonly Button exportHistoryButton = Action(T("Экспорт истории…", "Export history…"));
    private readonly Button translateNav = Action(T("Исходящие", "Outgoing"));
    private readonly Button modelsNav = Action(T("Модели", "Models"));
    private readonly Button captureNav = Action(T("Источник", "Capture"));
    private readonly Panel translationView;
    private readonly Panel modelView;
    private readonly Panel captureView;
    private CancellationTokenSource? translationRequest;
    private CancellationTokenSource? gameDraftRequest;
    private nint gameDraftWindow;
    private string? gameDraftPreview;
    private (RelayDraft Draft, string Translation)? gameDraftResult;
    private CancellationTokenSource? automaticSession;
    private CancellationTokenSource? downloadRequest;
    private CaptureSource? captureSource;
    private DateTime? lastCaptureBatchAt;
    private TranslationOverlay? overlay;
    private OverlayPlacement? overlayPlacement = OverlayPlacement.Load();
    private string? overlayFontFamily = LocalSettings.Load<string>(OverlayFontSettingsFile);
    private bool manualOverlayEnabled;
    private string currentTranslation = "";
    private bool draftHotkeyRegistered;
    private bool draftHotkeyFailed;
    private bool modelsReady;
    private bool refreshing;
    private bool reading;
    private bool exporting;
    private bool closed;

    public MainWindow(OllamaTranslator ollama)
    {
        this.ollama = ollama;
        translationQueue = new TranslationQueue(ollama);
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
        gameTimer.Tick += (_, _) => UpdateGameTools();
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
        languages.SelectedIndex = 1;
        sourceText.AccessibleName = T("Черновик", "Draft");
        resultText.AccessibleName = T("Перевод", "Translation");
        languages.AccessibleName = T("Язык исходящих", "Outgoing language");
        translateButton.Click += async (_, _) => await TranslateAsync();
        cancelTranslationButton.Click += (_, _) => translationRequest?.Cancel();
        sourceText.TextChanged += (_, _) => ClearResult();
        resultText.TextChanged += (_, _) => UpdateControls();
        languages.SelectedIndexChanged += (_, _) => ClearResult();
        copyButton.Click += (_, _) => CopyResult();
        draftShortcut.CheckedChanged += (_, _) => UpdateGameTimer();
        var pasteButton = Action(T("Вставить черновик", "Paste draft"));
        pasteButton.Click += (_, _) => PasteDraft();
        var modelLink = Action(T("Настроить модель", "Set up model"));
        modelLink.Click += (_, _) => ShowView(modelView);

        return Page(
            (Row(Caption(T("Язык исходящих", "Outgoing language")), languages, modelLink), null),
            (Caption(T("Черновик", "Draft")), null),
            (sourceText, 50),
            (Row(translateButton, pasteButton, cancelTranslationButton), null),
            (Caption(T("Предпросмотр перевода", "Translation preview")), null),
            (resultText, 50),
            (Row(copyButton, draftShortcut), null),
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
        var chatFont = Action(T("Шрифт чата…", "Chat font…"));
        chatFont.Click += (_, _) => EditOverlayFont();
        incomingLanguages.Items.AddRange(Languages.Select(language => Russian ? language.RussianName : language.Name).ToArray());
        incomingLanguages.SelectedIndex = Russian ? 0 : 1;
        incomingLanguages.AccessibleName = T("Язык входящих", "Incoming language");
        incomingLanguages.SelectedIndexChanged += (_, _) => ResetAutomaticTranslation();
        overlayStatus.Visible = false;
        overlayStatus.TextChanged += (_, _) => overlayStatus.Visible = overlayStatus.Text.Length > 0;
        overlayButton.Click += (_, _) => ToggleOverlay();
        placeOverlay.Click += (_, _) => EditOverlayPlacement();
        choose.Click += async (_, _) => await ChooseLogAsync();
        pixel.Click += async (_, _) => await StartCaptureAsync(
            new CaptureSource("Pixel Relay", new PixelRelayCapture(gameWindow)
            {
                SignalRegionsChanged = signals => overlay?.SetRelaySignalRegions(signals) == true
            }));
        demo.Click += (_, _) =>
        {
            messages.Append([new ChatMessage("Party", "RuneLingo", "LFG Deadmines. Need one healer and a tank.", "")], example: true);
            RefreshOverlay();
        };
        stopCaptureButton.Click += (_, _) => StopCapture();
        autoTranslate.CheckedChanged += (_, _) => ResetAutomaticTranslation();
        useMessageButton.Click += (_, _) => UseMessage();
        exportHistoryButton.Click += async (_, _) => await ExportHistoryAsync();
        messages.MessageActivated += UseMessage;
        messages.LinkActivated += OpenGameLink;
        messages.SelectionChanged += (_, _) => UpdateControls();
        return Page(
            (Row(pixel, stopCaptureButton, overlayButton, placeOverlay), null),
            (Row(choose, demo, chatFont), null),
            (Row(autoTranslate, incomingLanguages), null),
            (captureStatus, null),
            (overlayStatus, null),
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

        var original = sourceText.Text;
        if (original.TrimStart().StartsWith('/'))
        {
            translationStatus.Text = T("Введите текст реплики. Канал выберите в чате WoW.",
                "Enter the message text. Choose its channel in WoW chat.");
            return;
        }

        ClearResult();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        translationRequest = request;
        var language = Languages[languages.SelectedIndex].Name;
        translationStatus.Text = T("Переводим на этом компьютере…", "Translating on this computer…");
        UpdateControls();
        try
        {
            var translated = await translationQueue.TranslateAsync(original, language, active.Model.Name, priority: true, request.Token);
            if (closed || request.IsCancellationRequested) return;
            currentTranslation = translated;
            var display = WowMarkup.ToDisplayText(translated);
            resultText.ReadOnly = !string.Equals(display, translated, StringComparison.Ordinal);
            resultText.Text = display;
            translationStatus.Text = LengthWarning(translated);
        }
        catch (Exception error) when (IsServiceError(error) || error is ModelMissingException)
        {
            if (closed) return;
            translationStatus.Text = error is OperationCanceledException && request.IsCancellationRequested
                ? T("Перевод отменён.", "Translation canceled.")
                : TranslationError(error);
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
        ResetGameDraft();
        overlayScroll.Reset();
        RefreshOverlay();
        captureSource = source;
        ResetAutomaticTranslation();
        lastCaptureBatchAt = null;
        captureStatus.Text = T("Подключаем источник…", "Opening capture source…");
        overlayStatus.Text = source.Provider is PixelRelayCapture
            ? T("В WoW откройте RuneLingo → Чат, чтобы разместить окно.", "In WoW, open RuneLingo → Chat to position the window.")
            : "";
        captureTimer.Interval = source.Provider is PixelRelayCapture ? PixelRelayPollMs : 450;
        captureTimer.Start();
        UpdateGameTools();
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
            if (active.Provider is PixelRelayCapture { HasOverlayControl: true } relayState)
            {
                if (overlayButton.Enabled)
                {
                    overlayStatus.Text = T("Окно чата управляется из аддона RuneLingo.", "The RuneLingo addon controls the chat window.");
                    UpdateControls();
                }
                UpdateGameTools();
                if (relayState.TakeDraft() is { } request)
                    _ = HandleGameDraftAsync(relayState, request.Draft, request.Window);
            }
            if (batch.Count > 0)
            {
                lastCaptureBatchAt = DateTime.Now;
                var firstRow = messages.Append(batch);
                RefreshOverlay();
                QueueAutomaticTranslations(batch, firstRow);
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
        var age = relay.TimestampAge is { } duration
            ? $" · {T("Возраст метки", "Timestamp age")} {duration.TotalSeconds:0.0} {T("с", "s")}"
            : "";
        return $"Pixel Relay · {status} · {T("Строк", "Rows")} {relay.Received} · {T("Ошибок", "Errors")} {relay.Rejected + relay.Incomplete}{age}";
    }

    private void StopCapture()
    {
        captureTimer.Stop();
        ResetGameDraft();
        overlayScroll.Reset();
        RefreshOverlay();
        captureSource = null;
        ResetAutomaticTranslation();
        lastCaptureBatchAt = null;
        captureStatus.Text = T("Захват выключен.", "Capture is off.");
        overlayStatus.Text = "";
        UpdateGameTools();
        UpdateControls();
    }

    private void ResetAutomaticTranslation()
    {
        automaticSession?.Cancel();
        automaticSession?.Dispose();
        automaticSession = captureSource is not null && autoTranslate.Checked && !closed
            ? CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token)
            : null;
    }

    private void QueueAutomaticTranslations(IReadOnlyList<ChatMessage> batch, int firstRow)
    {
        if (automaticSession is not { } session || !modelsReady || models.SelectedItem is not ModelOption model)
            return;
        var language = Languages[incomingLanguages.SelectedIndex].Name;
        for (var index = 0; index < batch.Count; index++)
        {
            var message = batch[index];
            if (message.Channel == "Test" || message.Text.Length > OllamaTranslator.MaxTextLength ||
                ChatLanguage.CanSkipTranslation(message.Text, language))
                continue;
            messages.SetTranslationStatus(firstRow + index, T("Ожидает перевода…", "Waiting for translation…"));
            _ = TranslateCapturedAsync(firstRow + index, message.Text, language, model.Model.Name, session.Token);
        }
    }

    private async Task TranslateCapturedAsync(int row, string text, string language, string model, CancellationToken token)
    {
        string? result;
        var isStatus = true;
        try
        {
            var translated = await translationQueue.TranslateAsync(text, language, model, priority: false, token);
            result = string.Equals(translated.Trim(), text.Trim(), StringComparison.Ordinal) ? null : translated;
            isStatus = false;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            result = T("Автоперевод отменён.", "Auto-translation canceled.");
        }
        catch (TranslationDiscardedException)
        {
            result = T("Пропущено. Очередь заполнена.", "Skipped. Queue full.");
        }
        catch (Exception error) when (IsServiceError(error) || error is ModelMissingException)
        {
            result = TranslationError(error);
        }
        if (closed)
            return;
        if (isStatus && result is not null)
            messages.SetTranslationStatus(row, result);
        else
        {
            messages.SetTranslation(row, result);
            if (result is not null)
                RefreshOverlay();
        }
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

    private void OpenGameLink(Uri address)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, T("Не удалось открыть ссылку Wowhead.", "Could not open the Wowhead link."), "RuneLingo");
        }
    }

    private void CopyResult()
    {
        var text = resultText.ReadOnly ? currentTranslation : resultText.Text;
        translationStatus.Text = CopyForWow(text);
    }

    private static string CopyForWow(string text, bool inGame = false)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";
        if (WowMarkup.ToDisplayText(text).TrimStart().StartsWith('/') || text.TrimStart().StartsWith('/'))
            return T("Перевод начинается с команды чата. Проверьте текст.",
                "The translation starts with a chat command. Review the text.");
        if (text.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0)
            return T("Для вставки в чат оставьте одну строку.", "Use one line for pasting into WoW chat.");
        try
        {
            Clipboard.SetText(text);
            var warning = LengthWarning(text);
            if (warning.Length > 0)
                return T("Скопировано. ", "Copied. ") + warning;
            return inGame ? T("Скопировано · Ctrl+V", "Copied · Ctrl+V")
                : T("Скопировано. В WoW вставьте Ctrl+V и нажмите Enter.", "Copied. In WoW, paste with Ctrl+V and press Enter.");
        }
        catch (ExternalException)
        {
            return T("Буфер обмена занят. Повторите попытку.", "The clipboard is busy. Try again.");
        }
    }

    private Task HandleGameDraftAsync(PixelRelayCapture source, RelayDraft draft, nint window)
    {
        var age = DateTimeOffset.UtcNow - draft.RequestedAt;
        if (age.TotalSeconds is < -10 or > 30 || !gameWindow.TryGetForeground(out var handle, out var area) ||
            handle != window || source.GetOverlayBounds(window, area) is null)
            return Task.CompletedTask;

        return HandleGameDraftCommandAsync(draft, window, text => CopyForWow(text, inGame: true));
    }

    private async Task HandleGameDraftCommandAsync(RelayDraft draft, nint window, Func<string, string> copy)
    {
        if (draft.CopyOnly)
        {
            if (gameDraftWindow == window && gameDraftResult is { } result &&
                result.Draft.Text == draft.Text && result.Draft.Language == draft.Language)
                ShowGameDraft(copy(result.Translation) + "\n" + WowMarkup.ToDisplayText(result.Translation));
            else if (gameDraftWindow == window && gameDraftRequest is not null)
                ShowGameDraft(T("Дождитесь перевода.", "Wait for the translation."));
            else
            {
                gameDraftWindow = window;
                gameDraftResult = null;
                ShowGameDraft(T("Сначала переведите этот черновик на выбранный язык.",
                    "Translate this draft into the selected language first."));
            }
            return;
        }

        ResetGameDraft();
        gameDraftWindow = window;
        if (!modelsReady || models.SelectedItem is not ModelOption model)
        {
            ShowGameDraft(T("Выберите локальную модель в Companion.", "Choose a local model in Companion."));
            return;
        }

        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        gameDraftRequest = request;
        ShowGameDraft(T("Переводим черновик…", "Translating draft…"));
        try
        {
            var translation = await translationQueue.TranslateAsync(draft.Text, draft.Language, model.Model.Name, true, request.Token);
            if (gameDraftRequest != request || request.IsCancellationRequested || closed)
                return;
            gameDraftResult = (draft, translation);
            ShowGameDraft(T("Перевод черновика", "Draft translation") + "\n" + WowMarkup.ToDisplayText(translation));
        }
        catch (Exception error) when (IsServiceError(error) || error is ModelMissingException)
        {
            if (gameDraftRequest == request && !request.IsCancellationRequested && !closed)
                ShowGameDraft(TranslationError(error));
        }
        finally
        {
            if (gameDraftRequest == request)
                gameDraftRequest = null;
        }
    }

    private void ShowGameDraft(string preview)
    {
        gameDraftPreview = preview;
        UpdateGameTools();
    }

    private void ResetGameDraft()
    {
        var request = gameDraftRequest;
        gameDraftRequest = null;
        request?.Cancel();
        gameDraftResult = null;
        gameDraftWindow = 0;
        gameDraftPreview = null;
    }

    private void PasteDraft()
    {
        if (translationRequest is not null)
            return;
        try
        {
            if (Clipboard.ContainsText())
            {
                sourceText.Text = Clipboard.GetText();
                sourceText.Focus();
                sourceText.SelectionStart = sourceText.TextLength;
            }
        }
        catch (ExternalException)
        {
            translationStatus.Text = T("Буфер обмена занят. Повторите попытку.", "The clipboard is busy. Try again.");
        }
    }

    private void ClearResult()
    {
        currentTranslation = "";
        resultText.ReadOnly = true;
        resultText.Clear();
        translationStatus.Text = sourceText.TextLength > OllamaTranslator.MaxTextLength
            ? T("Черновик слишком длинный. Разделите его на несколько сообщений.", "Draft is too long. Split it into several messages.")
            : "";
        UpdateControls();
    }

    private static string LengthWarning(string text)
    {
        var bytes = Encoding.UTF8.GetByteCount(text);
        return bytes <= SuggestedChatBytes ? "" : T($"{bytes} байт. WoW может обрезать текст при вставке.",
            $"{bytes} bytes. WoW may truncate the text when pasted.");
    }

    private void ToggleOverlay()
    {
        manualOverlayEnabled = !manualOverlayEnabled;
        if (!manualOverlayEnabled)
        {
            overlay?.Dispose();
            overlay = null;
            overlayStatus.Text = "";
        }
        else
        {
            EnsureOverlay();
            overlayStatus.Text = T("Переключитесь в WoW, чтобы увидеть оверлей.", "Switch to WoW to see the overlay.");
        }
        UpdateGameTimer();
        UpdateControls();
    }

    private TranslationOverlay EnsureOverlay()
    {
        if (overlay is null)
        {
            overlay = new TranslationOverlay(T("Ожидаем сообщения WoW", "Waiting for WoW chat"));
            overlay.ScrollRequested += row =>
            {
                if (overlayScroll.Seek(row, messages.OverlayCount))
                    RefreshOverlay();
            };
            overlay.WheelRequested += notches =>
            {
                if (ScrollOverlay(notches))
                    RefreshOverlay();
            };
            RefreshOverlay();
        }
        return overlay;
    }

    private int OverlayEndRow => overlayScroll.EndRow ?? Math.Max(0, messages.OverlayCount - 1);

    private bool ScrollOverlay(int notches) =>
        overlay?.ScrollWheel(overlayScroll, notches, messages.OverlayCount, messages.OverlayLineAt) == true;

    private void RefreshOverlay()
    {
        if (overlay is null)
            return;
        overlay.SetMessages(messages.OverlayPage(overlayScroll.EndRow), overlayScroll.HiddenLines);
        overlay.SetScrollPosition(OverlayEndRow, messages.OverlayCount);
    }

    private void EditOverlayFont()
    {
        using var dialog = new Form
        {
            Text = T("Шрифт игрового чата", "In-game chat font"), Font = bodyFont, Icon = mark,
            BackColor = Theme.Background, ForeColor = Theme.Foreground,
            FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            AutoScaleMode = AutoScaleMode.Dpi, ClientSize = new Size(455, 225), Padding = new Padding(14, 0, 14, 10),
            ShowInTaskbar = false, MinimizeBox = false, MaximizeBox = false
        };
        var fontLabel = T("Шрифт из Windows", "Windows font");
        var fonts = Combo();
        fonts.Width = 385;
        fonts.AccessibleName = fontLabel;
        fonts.Items.Add(T("Автоматически", "Automatic"));
        using (var installed = new InstalledFontCollection())
        {
            var families = installed.Families;
            try
            {
                fonts.Items.AddRange(families
                    .Where(family => family.IsStyleAvailable(FontStyle.Regular) || family.IsStyleAvailable(FontStyle.Bold))
                    .Select(family => family.Name).Distinct(StringComparer.CurrentCultureIgnoreCase)
                    .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToArray());
            }
            finally
            {
                foreach (var family in families)
                    family.Dispose();
            }
        }

        var preview = new ChatOverlayView("") { BackColor = Theme.Panel };
        preview.SetMessages([
            new ChatOverlayLine(T("[Группа] RuneLingo: Готовы к рейду?", "[Party] RuneLingo: Ready for the raid?"),
                T("Ready for the raid?", "Готовы к рейду?"), MessageColor: Color.FromArgb(170, 170, 255))
        ]);
        fonts.SelectedIndexChanged += (_, _) => preview.SetChatFont(preview.LogicalToDeviceUnits(17), false, SelectedFamily());
        fonts.SelectedIndex = overlayFontFamily is { Length: > 0 } ? Math.Max(0, fonts.FindStringExact(overlayFontFamily)) : 0;

        var save = Action(T("Сохранить", "Save"), true);
        save.DialogResult = DialogResult.OK;
        var cancel = Action(T("Отмена", "Cancel"));
        cancel.DialogResult = DialogResult.Cancel;
        dialog.AcceptButton = save;
        dialog.CancelButton = cancel;
        dialog.Controls.Add(Page((Caption(fontLabel), null), (Row(fonts), null), (preview, 100), (Row(save, cancel), null)));
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        overlayFontFamily = SelectedFamily();
        overlayStatus.Text = LocalSettings.TrySave(OverlayFontSettingsFile, overlayFontFamily)
            ? T("Шрифт игрового чата сохранён.", "In-game chat font saved.")
            : T("Шрифт применён до выхода из Companion. Не удалось сохранить настройку.",
                "Font applied for this session. Could not save the setting.");
        UpdateGameTools();

        string? SelectedFamily() => fonts.SelectedIndex > 0 ? (string?)fonts.SelectedItem : null;
    }

    private void EditOverlayPlacement()
    {
        if (!gameWindow.TryGetRecentArea(out var area))
        {
            overlayStatus.Text = T("Включите оверлей и переключитесь в WoW, затем вернитесь для размещения.",
                "Enable the overlay and switch to WoW, then return to position it.");
            return;
        }

        using var preview = new Form
        {
            Text = T("Расположение чата RuneLingo", "Position RuneLingo chat"),
            FormBorderStyle = FormBorderStyle.SizableToolWindow, StartPosition = FormStartPosition.Manual,
            Bounds = OverlayPlacement.Resolve(area, overlayPlacement), MinimumSize = new Size(260, 116),
            ShowInTaskbar = false, TopMost = true, BackColor = Theme.Background, Font = bodyFont
        };
        var view = new ChatOverlayView(T("Передвиньте окно за заголовок и измените размер.",
            "Drag the title bar to move the window. Drag its edges to resize."));
        view.SetChatFont(0, false, overlayFontFamily);
        view.SetMessages(messages.RecentChat());
        var buttons = Row(Action(T("Сохранить", "Save"), true), Action(T("Отмена", "Cancel")));
        buttons.Dock = DockStyle.Bottom;
        buttons.Controls.OfType<Button>().First().DialogResult = DialogResult.OK;
        buttons.Controls.OfType<Button>().Last().DialogResult = DialogResult.Cancel;
        preview.AcceptButton = (Button)buttons.Controls[0];
        preview.CancelButton = (Button)buttons.Controls[1];
        preview.Controls.Add(view);
        preview.Controls.Add(buttons);
        if (preview.ShowDialog(this) != DialogResult.OK)
            return;

        overlayPlacement = OverlayPlacement.FromBounds(area, preview.Bounds);
        if (!manualOverlayEnabled)
            ToggleOverlay();
        overlayStatus.Text = overlayPlacement.TrySave()
            ? T("Положение сохранено. Вернитесь в WoW.", "Position saved. Switch back to WoW.")
            : T("Положение применено на этот сеанс. Не удалось сохранить его.",
                "Position applied for this session. Could not save it.");
    }

    private void UpdateGameTimer()
    {
        gameTimer.Enabled = manualOverlayEnabled || draftShortcut.Checked;
        UpdateGameTools();
    }

    private void UpdateGameTools()
    {
        if (closed)
            return;
        var inGame = gameWindow.TryGetForeground(out var gameHandle, out var area);
        var gameVisible = inGame || gameWindow.TryGetRecentWindow(out gameHandle, out area);
        var pixelRelay = captureSource?.Provider as PixelRelayCapture;
        if (pixelRelay is { HasOverlayControl: true } relay)
        {
            var bounds = gameVisible ? relay.GetOverlayBounds(gameHandle, area) : null;
            if (bounds is not null)
            {
                var target = EnsureOverlay();
                target.SetRelaySignalRegions(inGame ? relay.SignalRegions : default);
                target.UseAddonBackground(true);
                target.SetChatFont(relay.OverlayFontPixels, relay.OverlayFontBold, overlayFontFamily);
                target.SetDraftPreview(gameHandle == gameDraftWindow ? gameDraftPreview : null);
                target.SynchronizeForGame(gameHandle, bounds);
                if (relay.OverlayScroll is { } request)
                {
                    var (notches, reset) = overlayScroll.ReadWheel(gameHandle, request);
                    var returnedToLatest = reset && overlayScroll.Seek(messages.OverlayCount - 1, messages.OverlayCount);
                    if (ScrollOverlay(notches) || returnedToLatest)
                        RefreshOverlay();
                }
            }
            else
                overlay?.SynchronizeBounds(null);
        }
        else if (overlay is { } target)
        {
            target.SetRelaySignalRegions(inGame ? pixelRelay?.SignalRegions ?? default : default);
            target.UseAddonBackground(false);
            target.SetChatFont(0, false, overlayFontFamily);
            target.SetDraftPreview(null);
            target.SynchronizeForGame(gameHandle, gameVisible && manualOverlayEnabled ? OverlayPlacement.Resolve(area, overlayPlacement) : null);
        }
        if (!inGame || !draftShortcut.Checked)
        {
            ReleaseDraftHotkey();
            draftHotkeyFailed = false;
            return;
        }

        if (draftHotkeyRegistered || draftHotkeyFailed)
            return;
        const uint controlAltNoRepeat = 0x4003;
        draftHotkeyRegistered = RegisterHotKey(Handle, DraftHotkeyId, controlAltNoRepeat, (uint)Keys.T);
        draftHotkeyFailed = !draftHotkeyRegistered;
        if (draftHotkeyFailed)
            translationStatus.Text = T("Ctrl+Alt+T занято другим приложением.", "Another application is using Ctrl+Alt+T.");
    }

    private void ReleaseDraftHotkey()
    {
        if (draftHotkeyRegistered && IsHandleCreated)
            UnregisterHotKey(Handle, DraftHotkeyId);
        draftHotkeyRegistered = false;
    }

    protected override void WndProc(ref Message m)
    {
        const int hotkeyMessage = 0x0312;
        if (m.Msg == hotkeyMessage && m.WParam == DraftHotkeyId && draftHotkeyRegistered &&
            gameWindow.TryGetForeground(out _, out _))
        {
            RestoreWindow();
            ShowView(translationView);
            sourceText.Focus();
            return;
        }
        base.WndProc(ref m);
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
        copyButton.Enabled = translationRequest is null && !string.IsNullOrWhiteSpace(resultText.Text);
        var addonControlsOverlay = captureSource?.Provider is PixelRelayCapture { HasOverlayControl: true };
        overlayButton.Enabled = placeOverlay.Enabled = !addonControlsOverlay;
        overlayButton.Text = addonControlsOverlay ? T("Оверлей в аддоне", "Overlay in addon")
            : manualOverlayEnabled ? T("Выключить оверлей", "Disable overlay") : T("Включить оверлей", "Enable overlay");
        reloadButton.Enabled = !refreshing && downloadRequest is null;
        downloadButton.Enabled = modelsReady && !refreshing && downloadRequest is null &&
            !models.Items.OfType<ModelOption>().Any(option => option.Model.Name == OllamaTranslator.RecommendedModel);
        cancelDownloadButton.Visible = downloadRequest is not null;
        stopCaptureButton.Enabled = captureSource is not null;
        autoTranslate.Enabled = modelsReady && active is not null;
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
        ResetGameDraft();
        ResetAutomaticTranslation();
        lifetime.Cancel();
        captureTimer.Dispose();
        gameTimer.Dispose();
        ReleaseDraftHotkey();
        overlay?.Dispose();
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

    private static string TranslationError(Exception error) => error switch
    {
        OperationCanceledException => T("Модель не успела ответить.", "The model took too long to respond."),
        ModelMissingException => T("Модель недоступна. Обновите список моделей.", "Model unavailable. Refresh the model list."),
        HttpRequestException => T("Ошибка связи с Ollama. Проверьте, что она запущена и модель доступна.",
            "Ollama request failed. Check that Ollama is running and the model is available."),
        GameMarkupException => T("Не удалось сохранить игровую разметку в переводе.", "Could not preserve game formatting in the translation."),
        JsonException or InvalidDataException => T("Модель вернула некорректный или неполный перевод.",
            "The model returned an invalid or incomplete translation."),
        _ => T("Перевод недоступен.", "Translation unavailable.")
    };

    private static string T(string ru, string en) => Russian ? ru : en;

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint window, int id);

    private sealed record CaptureSource(string Name, IChatCapture Provider);
    private sealed record ModelOption(LocalModel Model)
    {
        public override string ToString() => $"{Model.Name} · {Model.Size / 1_000_000_000d:0.0} GB";
    }
}

using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using RuneLingo.Core;

namespace RuneLingo.Companion;

internal sealed partial class MainWindow : Form
{
    private const int DraftHotkeyId = 1;
    private const int SuggestedChatBytes = 255;
    private const int PixelRelayPollMs = 30;
    private const string OverlayFontSettingsFile = "chat-font.json";
    private static readonly IReadOnlyList<(string Name, string RussianName)> Languages = TranslationLanguages.All;

    private readonly OllamaTranslator ollama;
    private readonly TranslationQueue translationQueue;
    private readonly CancellationTokenSource lifetime = new();
    private readonly System.Windows.Forms.Timer captureTimer = new() { Interval = PixelRelayPollMs };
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
    private readonly CaptureHistoryView messages = new();
    private readonly CheckBox autoTranslate = new CompanionCheckBox("");
    private readonly CheckBox draftShortcut = new CompanionCheckBox("");
    private readonly Label translationStatus = Caption("");
    private readonly Label captureStatus = new CaptureStatusLabel("");
    private readonly Label captureTestStatus = new() { AutoSize = true, ForeColor = Theme.Online };
    private readonly Label capturePowerStatus = new()
    {
        Size = new Size(215, 36), TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(4, 0, 0, 0)
    };
    private readonly Label exportStatus = Caption("");
    private readonly Label overlayStatus = Caption("");
    private readonly Button translateButton = Action("", true);
    private readonly Button cancelTranslationButton = Action("");
    private readonly Button copyButton = Action("");
    private readonly Button overlayButton = Action("");
    private readonly Button placeOverlay = Action("");
    private readonly CompanionButton captureToggleButton = new("", primary: true)
    {
        MinimumSize = new Size(182, 36)
    };
    private readonly Button useMessageButton = Action("");
    private readonly Button exportHistoryButton = Action("");
    private readonly CheckBox exportTranslations = new CompanionCheckBox("");
    private readonly Panel translationView;
    private readonly Panel modelView;
    private readonly Panel captureView;
    private readonly Panel gameView;
    private CancellationTokenSource? translationRequest;
    private CancellationTokenSource? gameDraftRequest;
    private nint gameDraftWindow;
    private Func<string>? gameDraftText;
    private string? gameDraftPreview;
    private (RelayDraft Draft, string Translation)? gameDraftResult;
    private CancellationTokenSource? automaticSession;
    private PixelRelayCapture? captureSource;
    private DateTime? lastCaptureBatchAt;
    private TranslationOverlay? overlay;
    private OverlayPlacement? overlayPlacement = OverlayPlacement.Load();
    private string? overlayFontFamily = LocalSettings.Load<string>(OverlayFontSettingsFile);
    private bool manualOverlayEnabled;
    private string currentTranslation = "";
    private bool draftHotkeyRegistered;
    private bool draftHotkeyFailed;
    private bool reading;
    private bool exporting;
    private bool closed;

    private readonly Panel settingsView;

    public MainWindow(OllamaTranslator ollama) : this(ollama, false) { }

    public MainWindow(OllamaTranslator ollama, bool startInTray)
    {
        this.ollama = ollama;
        translationQueue = new TranslationQueue(ollama, () => ollama.Glossary.Revision);
        LoadGlossary();
        Text = "RuneLingo";
        Icon = mark;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = bodyFont;
        BackColor = Theme.Background;
        ForeColor = Theme.Foreground;
        ClientSize = new Size(1040, 674);
        MinimumSize = new Size(828, 565);

        translationView = BuildTranslator();
        modelView = BuildModels();
        captureView = BuildCapture();
        gameView = BuildGamePage();
        glossaryView = BuildGlossary();
        settingsView = BuildSettings();
        Controls.Add(BuildShell());
        ShowView(translationView);

        AddMenuItem(trayMenu, "Открыть RuneLingo", "Open RuneLingo", (_, _) => RestoreWindow());
        AddMenuItem(trayMenu, "Выйти", "Exit", (_, _) => Close());
        tray = new NotifyIcon { Icon = mark, Text = "RuneLingo", Visible = true, ContextMenuStrip = trayMenu };
        tray.DoubleClick += (_, _) => RestoreWindow();
        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized)
                Hide();
        };
        Shown += async (_, _) =>
        {
            if (startInTray) Hide();
            if (Installation.IsInstalled) _ = CheckUpdatesAsync(interactive: false);
            if (Installation.IsInstalled && !startInTray && !LocalSettings.Load<bool>(SetupCompletedFile))
                await ShowSetupAsync();
            else
                await RefreshModelsAsync();
        };
        captureTimer.Tick += async (_, _) => await ReadCaptureAsync();
        gameTimer.Tick += (_, _) => UpdateGameTools();
        UpdateControls();
    }

    private Panel BuildTranslator()
    {
        BindOptions(languages, ChatLanguageLabels, defaultIndex: 1);
        BindLanguage(() => sourceText.AccessibleName = T("Черновик", "Draft"));
        BindLanguage(() => resultText.AccessibleName = T("Перевод", "Translation"));
        BindLanguage(() => languages.AccessibleName = T("Язык исходящих", "Outgoing language"));
        BindText(translateButton, "Перевести", "Translate");
        BindText(cancelTranslationButton, "Отменить", "Cancel");
        BindText(copyButton, "Копировать для WoW", "Copy for WoW");
        translateButton.Click += async (_, _) => await TranslateAsync();
        cancelTranslationButton.Click += (_, _) => translationRequest?.Cancel();
        sourceText.TextChanged += (_, _) => ClearResult();
        resultText.TextChanged += (_, _) => UpdateControls();
        languages.SelectedIndexChanged += (_, _) =>
        {
            if (!updatingLanguage) ClearResult();
        };
        copyButton.Click += (_, _) => CopyResult();
        draftShortcut.CheckedChanged += (_, _) => UpdateGameTimer();
        var pasteButton = BindText(Action(""), "Вставить", "Paste");
        BindLanguage(() => pasteButton.AccessibleName = T("Вставить черновик из буфера", "Paste draft from clipboard"));
        pasteButton.Click += (_, _) => PasteDraft();

        var editors = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, Margin = Padding.Empty };
        editors.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        editors.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        editors.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var draft = Section(
            (BindText(SectionTitle(""), "Черновик", "Draft"), null),
            (EditorSurface(sourceText), 100),
            (Row(pasteButton, translateButton, cancelTranslationButton), null));
        var result = Section(
            (BindText(SectionTitle(""), "Перевод", "Translation"), null),
            (EditorSurface(resultText), 100),
            (Row(copyButton), null));
        draft.Margin = new Padding(0, 0, 7, 0);
        result.Margin = new Padding(7, 0, 0, 0);
        editors.Controls.Add(draft, 0, 0);
        editors.Controls.Add(result, 1, 0);
        var status = StatusLine(translationStatus);
        return Page(
            (Row(InlineCaption("Перевести на", "Translate to"), languages), null),
            (editors, 100),
            (status, null));
    }

    private Panel BuildCapture()
    {
        var demo = BindText(Action(""), "Добавить пример", "Add sample");
        BindOptions(incomingLanguages, ChatLanguageLabels, InterfaceLanguage.DefaultToRussianChat ? 0 : 1);
        BindLanguage(() => incomingLanguages.AccessibleName = T("Язык входящих", "Incoming language"));
        BindText(autoTranslate, "Автоперевод", "Auto-translate");
        BindText(useMessageButton, "В черновик", "Use in draft");
        BindText(exportHistoryButton, "Экспорт истории…", "Export history…");
        BindText(exportTranslations, "С автопереводом", "Include auto-translations");
        SetStatus(captureStatus, CaptureIdleHint);
        incomingLanguages.SelectedIndexChanged += (_, _) =>
        {
            if (!updatingLanguage) ResetAutomaticTranslation();
        };
        captureToggleButton.Click += async (_, _) =>
        {
            if (captureSource is null)
                await StartCaptureAsync();
            else
                StopCapture();
        };
        demo.Click += (_, _) =>
        {
            messages.Append([new ChatMessage("Party", "RuneLingo", "LFG Deadmines. Need one healer and a tank.", "")], example: true);
            RefreshOverlay();
        };
        autoTranslate.CheckedChanged += (_, _) => ResetAutomaticTranslation();
        useMessageButton.Click += (_, _) => UseMessage();
        exportHistoryButton.Click += async (_, _) => await ExportHistoryAsync();
        messages.MessageActivated += UseMessage;
        messages.LinkActivated += OpenGameLink;
        messages.SelectionChanged += (_, _) => UpdateControls();
        var source = Section(
            (SectionTitle("Pixel Relay"), null),
            (Row(captureToggleButton, capturePowerStatus), null),
            (Row(autoTranslate, incomingLanguages), null),
            (captureStatus, null),
            (StatusLine(captureTestStatus), null));
        var historyTitle = TwoColumns();
        var title = BindText(SectionTitle(""), "История сеанса", "Session history");
        title.Anchor = AnchorStyles.Left;
        historyTitle.Controls.Add(title, 0, 0);
        historyTitle.Controls.Add(demo, 1, 0);
        demo.Margin = Padding.Empty;
        var history = Section(
            (historyTitle, null),
            (BuildHistory(), 100),
            (Row(useMessageButton, exportHistoryButton, exportTranslations), null),
            (StatusLine(exportStatus), null));
        return Page((source, null), (history, 100));
    }

    private async Task TranslateAsync()
    {
        if (!translateButton.Enabled || models.SelectedItem is not ModelOption active)
            return;

        var original = sourceText.Text;
        if (original.TrimStart().StartsWith('/'))
        {
            SetStatus(translationStatus, () => T("Введите текст реплики. Канал выберите в чате WoW.",
                "Enter the message text. Choose its channel in WoW chat."));
            return;
        }

        ClearResult();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        translationRequest = request;
        var language = Languages[languages.SelectedIndex].Name;
        SetStatus(translationStatus, () => T("Переводим на этом компьютере…", "Translating on this computer…"));
        UpdateControls();
        try
        {
            var translated = await translationQueue.TranslateAsync(original, language, active.Model.Name, priority: true, request.Token, draftVoice);
            if (closed || request.IsCancellationRequested) return;
            currentTranslation = translated;
            var display = WowMarkup.ToDisplayText(translated);
            resultText.ReadOnly = !string.Equals(display, translated, StringComparison.Ordinal);
            resultText.Text = display;
            SetStatus(translationStatus, () => LengthWarning(translated));
        }
        catch (Exception error) when (IsServiceError(error) || error is ModelMissingException)
        {
            if (closed) return;
            SetStatus(translationStatus, error is OperationCanceledException && request.IsCancellationRequested
                ? () => T("Перевод отменён.", "Translation canceled.")
                : TranslationError(error));
        }
        finally
        {
            translationRequest = null;
            UpdateControls();
        }
    }

    private async Task StartCaptureAsync()
    {
        ResetGameDraft();
        overlayScroll.Reset();
        RefreshOverlay();
        captureSource = new PixelRelayCapture(gameWindow)
        {
            SignalRegionsChanged = signals => overlay?.SetRelaySignalRegions(signals) == true
        };
        ResetAutomaticTranslation();
        lastCaptureBatchAt = null;
        SetStatus(captureTestStatus, null);
        SetStatus(captureStatus, () => T("Запускаем Pixel Relay…", "Starting Pixel Relay…"));
        SetStatus(overlayStatus, null);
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
            var batch = await active.ReadAsync(lifetime.Token);
            if (closed || captureSource != active) return;
            if (active.HasOverlayControl)
            {
                if (overlayButton.Enabled)
                {
                    SetStatus(overlayStatus, () => T("Окно чата управляется из аддона RuneLingo.", "The RuneLingo addon controls the chat window."));
                    UpdateControls();
                }
                UpdateGameTools();
                if (active.TakeDraft() is { } request)
                    _ = HandleGameDraftAsync(active, request.Draft, request.Window);
            }
            if (batch.Count > 0)
            {
                var receivedAt = DateTime.Now;
                lastCaptureBatchAt = receivedAt;
                if (batch.Any(message => message.IsRelayTest))
                    SetStatus(captureTestStatus, () => FormatText($"Тест пройден · сигнал от аддона получен в {receivedAt:HH:mm:ss}",
                        $"Test passed · signal from the addon received at {receivedAt:HH:mm:ss}"));
                var firstRow = messages.Append(batch);
                RefreshOverlay();
                QueueAutomaticTranslations(batch, firstRow);
                UpdateControls();
            }
            SetStatus(captureStatus, () => RelayStatus(active));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            if (!closed && captureSource == active)
                SetStatus(captureStatus, () => T("Источник пока недоступен. Повторяем подключение.", "Capture source unavailable. Retrying."));
        }
        finally
        {
            reading = false;
        }
    }

    private string RelayStatus(PixelRelayCapture relay)
    {
        var status = relay.State switch
        {
            PixelCaptureState.WaitingForGame => T("Переключитесь в окно WoW", "Switch to the WoW window"),
            PixelCaptureState.Unavailable => T("Область недоступна. Проверьте оконный режим", "Region unavailable. Check windowed mode"),
            PixelCaptureState.Corrupt => T("Повреждённый сигнал. Проверьте масштаб и видимость полосы",
                "Corrupted signal. Check UI scale and strip visibility"),
            PixelCaptureState.VersionMismatch => T("Версии протокола различаются", "Protocol versions differ"),
            // The addon hides the strip between messages and brief overlay updates.
            _ => T("Ожидаем сообщение или тест из аддона", "Waiting for chat or an addon test")
        };
        var age = relay.TimestampAge is { } duration
            ? $" · {T("Возраст метки", "Timestamp age")} {duration.TotalSeconds:0.0} {T("с", "s")}"
            : "";
        var lastReceived = lastCaptureBatchAt is { } received
            ? T(" · Получено в ", " · Last received ") + received.ToString("HH:mm:ss")
            : "";
        return $"{status} · {T("Строк", "Rows")} {relay.Received} · {T("Ошибок", "Errors")} {relay.Rejected + relay.Incomplete}{age}{lastReceived}";
    }

    private static string CaptureIdleHint() => T("Выберите каналы в настройках Pixel Relay в игре.",
        "Choose channels in the Pixel Relay settings in WoW.");

    private void StopCapture()
    {
        captureTimer.Stop();
        ResetGameDraft();
        overlayScroll.Reset();
        RefreshOverlay();
        captureSource = null;
        ResetAutomaticTranslation();
        lastCaptureBatchAt = null;
        SetStatus(captureStatus, CaptureIdleHint);
        SetStatus(overlayStatus, null);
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
            if (message.IsRelayTest || message.Text.Length > OllamaTranslator.MaxTextLength ||
                ollama.CanSkipTranslation(message.Text, language))
                continue;
            messages.SetTranslationStatus(firstRow + index, () => T("Ожидает перевода…", "Waiting for translation…"));
            _ = TranslateCapturedAsync(firstRow + index, message.Text, language, model.Model.Name, session.Token);
        }
    }

    private async Task TranslateCapturedAsync(int row, string text, string language, string model, CancellationToken token)
    {
        string? result = null;
        Func<string>? status = null;
        try
        {
            var translated = await translationQueue.TranslateAsync(text, language, model, priority: false, token);
            result = string.Equals(translated.Trim(), text.Trim(), StringComparison.Ordinal) ? null : translated;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            status = () => T("Автоперевод отменён.", "Auto-translation canceled.");
        }
        catch (TranslationDiscardedException)
        {
            status = () => T("Пропущено. Очередь заполнена.", "Skipped. Queue full.");
        }
        catch (Exception error) when (IsServiceError(error) || error is ModelMissingException)
        {
            status = TranslationError(error);
        }
        if (closed)
            return;
        if (status is not null)
            messages.SetTranslationStatus(row, status);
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
        SetStatus(exportStatus, null);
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
            await CaptureHistoryExport.WriteAsync(picker.FileName, messages.Snapshot(exportTranslations.Checked), lifetime.Token);
            if (!closed)
                SetStatus(exportStatus, () => T("История сохранена.", "History saved."));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            if (!closed)
                SetStatus(exportStatus, () => T("Не удалось сохранить историю.", "Could not save history."));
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
            SetStatus(translationStatus, () => T("Сообщение слишком длинное для перевода.", "The message is too long to translate."));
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
        SetStatus(translationStatus, CopyForWow(text));
    }

    private static Func<string> CopyForWow(string text, bool inGame = false)
    {
        if (string.IsNullOrWhiteSpace(text))
            return () => "";
        if (WowMarkup.ToDisplayText(text).TrimStart().StartsWith('/') || text.TrimStart().StartsWith('/'))
            return () => T("Перевод начинается с команды чата. Проверьте текст.",
                "The translation starts with a chat command. Review the text.");
        if (text.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0)
            return () => T("Для вставки в чат оставьте одну строку.", "Use one line for pasting into WoW chat.");
        try
        {
            Clipboard.SetText(text);
            if (Encoding.UTF8.GetByteCount(text) > SuggestedChatBytes)
                return () => T("Скопировано. ", "Copied. ") + LengthWarning(text);
            return inGame ? () => T("Скопировано · Ctrl+V", "Copied · Ctrl+V")
                : () => T("Скопировано. В WoW вставьте Ctrl+V и нажмите Enter.", "Copied. In WoW, paste with Ctrl+V and press Enter.");
        }
        catch (ExternalException)
        {
            return () => T("Буфер обмена занят. Повторите попытку.", "The clipboard is busy. Try again.");
        }
    }

    private Task HandleGameDraftAsync(PixelRelayCapture source, RelayDraft draft, nint window)
    {
        var age = DateTimeOffset.UtcNow - draft.RequestedAt;
        if (age.TotalSeconds is < -10 or > 30 || !gameWindow.TryGetForeground(out var handle, out var area) ||
            handle != window || (!draft.Clear && source.GetOverlayBounds(window, area) is null))
            return Task.CompletedTask;

        return HandleGameDraftCommandAsync(draft, window, text => CopyForWow(text, inGame: true));
    }

    private async Task HandleGameDraftCommandAsync(RelayDraft draft, nint window, Func<string, Func<string>> copy)
    {
        if (draft.Clear)
        {
            if (gameDraftWindow == window)
            {
                ResetGameDraft();
                UpdateGameTools();
            }
            return;
        }

        if (draft.CopyOnly)
        {
            if (gameDraftWindow == window && gameDraftResult is { } result &&
                result.Draft.Text == draft.Text && result.Draft.Language == draft.Language)
            {
                var copied = copy(result.Translation);
                var display = WowMarkup.ToDisplayText(result.Translation);
                ShowGameDraft(() => copied() + "\n" + display);
            }
            else if (gameDraftWindow == window && gameDraftRequest is not null)
                ShowGameDraft(() => T("Дождитесь перевода.", "Wait for the translation."));
            else
            {
                gameDraftWindow = window;
                gameDraftResult = null;
                ShowGameDraft(() => T("Сначала переведите этот черновик на выбранный язык.",
                    "Translate this draft into the selected language first."));
            }
            return;
        }

        ResetGameDraft();
        gameDraftWindow = window;
        if (!modelsReady || models.SelectedItem is not ModelOption model)
        {
            ShowGameDraft(() => T("Выберите локальную модель в Companion.", "Choose a local model in Companion."));
            return;
        }

        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        gameDraftRequest = request;
        ShowGameDraft(() => T("Переводим черновик…", "Translating draft…"));
        try
        {
            var translation = await translationQueue.TranslateAsync(draft.Text, draft.Language, model.Model.Name, true, request.Token, draftVoice);
            if (gameDraftRequest != request || request.IsCancellationRequested || closed)
                return;
            gameDraftResult = (draft, translation);
            var display = WowMarkup.ToDisplayText(translation);
            ShowGameDraft(() => T("Перевод черновика", "Draft translation") + "\n" + display);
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

    private void ShowGameDraft(Func<string> preview)
    {
        gameDraftText = preview;
        gameDraftPreview = preview();
        UpdateGameTools();
    }

    private void ResetGameDraft()
    {
        var request = gameDraftRequest;
        gameDraftRequest = null;
        request?.Cancel();
        gameDraftResult = null;
        gameDraftWindow = 0;
        gameDraftText = null;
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
            SetStatus(translationStatus, () => T("Буфер обмена занят. Повторите попытку.", "The clipboard is busy. Try again."));
        }
    }

    private void ClearResult()
    {
        currentTranslation = "";
        resultText.ReadOnly = true;
        resultText.Clear();
        SetStatus(translationStatus, sourceText.TextLength > OllamaTranslator.MaxTextLength
            ? () => T("Черновик слишком длинный. Разделите его на несколько сообщений.", "Draft is too long. Split it into several messages.")
            : null);
        UpdateControls();
    }

    private static string LengthWarning(string text)
    {
        var bytes = Encoding.UTF8.GetByteCount(text);
        return bytes <= SuggestedChatBytes ? "" : FormatText($"{bytes} байт. WoW может обрезать текст при вставке.",
            $"{bytes} bytes. WoW may truncate the text when pasted.");
    }

    private void ToggleOverlay()
    {
        manualOverlayEnabled = !manualOverlayEnabled;
        if (!manualOverlayEnabled)
        {
            overlay?.Dispose();
            overlay = null;
            SetStatus(overlayStatus, null);
        }
        else
        {
            EnsureOverlay();
            SetStatus(overlayStatus, () => T("Переключитесь в WoW, чтобы увидеть оверлей.", "Switch to WoW to see the overlay."));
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
                InterfaceLanguage.ActiveTag == "en" ? "Готовы к рейду?" : "Ready for the raid?",
                MessageColor: Color.FromArgb(170, 170, 255))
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
        SetStatus(overlayStatus, LocalSettings.TrySave(OverlayFontSettingsFile, overlayFontFamily)
            ? () => T("Шрифт игрового чата сохранён.", "In-game chat font saved.")
            : () => T("Шрифт применён до выхода из Companion. Не удалось сохранить настройку.",
                "Font applied for this session. Could not save the setting."));
        UpdateGameTools();

        string? SelectedFamily() => fonts.SelectedIndex > 0 ? (string?)fonts.SelectedItem : null;
    }

    private void EditOverlayPlacement()
    {
        if (!gameWindow.TryGetRecentArea(out var area))
        {
            SetStatus(overlayStatus, () => T("Включите оверлей и переключитесь в WoW, затем вернитесь для размещения.",
                "Enable the overlay and switch to WoW, then return to position it."));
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
        SetStatus(overlayStatus, overlayPlacement.TrySave()
            ? () => T("Положение сохранено. Вернитесь в WoW.", "Position saved. Switch back to WoW.")
            : () => T("Положение применено на этот сеанс. Не удалось сохранить его.",
                "Position applied for this session. Could not save it."));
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
        var pixelRelay = captureSource;
        if (pixelRelay is { HasOverlayControl: true } relay)
        {
            var bounds = gameVisible ? relay.GetOverlayBounds(gameHandle, area) : null;
            if (bounds is not null)
            {
                var target = EnsureOverlay();
                target.SetPanelOcclusions(relay.GetOverlayOcclusions(area));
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
            target.SetPanelOcclusions([]);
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
            SetStatus(translationStatus, () => T("Ctrl+Alt+T занято другим приложением.", "Another application is using Ctrl+Alt+T."));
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
        engineDot.ForeColor = refreshing ? Theme.Gold : modelsReady ? Theme.Online : Theme.Inactive;
        engineStatus.Text = refreshing ? T("Подключаемся…", "Connecting…")
            : !modelsReady ? T("Не подключена", "Not connected")
            : active is null ? T("Выберите модель", "Choose a model")
            : active.DisplayName;
        translateButton.Enabled = translationRequest is null && modelsReady && active is not null &&
            !string.IsNullOrWhiteSpace(sourceText.Text) && sourceText.TextLength <= OllamaTranslator.MaxTextLength;
        sourceText.ReadOnly = translationRequest is not null;
        languages.Enabled = translationRequest is null;
        translateButton.Visible = translationRequest is null;
        cancelTranslationButton.Visible = translationRequest is not null;
        copyButton.Enabled = translationRequest is null && !string.IsNullOrWhiteSpace(resultText.Text);
        var addonControlsOverlay = captureSource is { HasOverlayControl: true };
        overlayButton.Enabled = placeOverlay.Enabled = !addonControlsOverlay;
        overlayButton.Text = addonControlsOverlay ? T("Оверлей в аддоне", "Overlay in addon")
            : manualOverlayEnabled ? T("Выключить оверлей", "Disable overlay") : T("Включить оверлей", "Enable overlay");
        UpdateModelControls(active);
        var capturing = captureSource is not null;
        captureToggleButton.Text = capturing ? T("Выключить захват", "Turn off capture") : T("Включить захват", "Turn on capture");
        captureToggleButton.SetPrimary(!capturing);
        capturePowerStatus.Text = capturing ? T("Захват включён", "Capture is on") : T("Захват выключен", "Capture is off");
        capturePowerStatus.ForeColor = capturing ? Theme.Online : Theme.Muted;
        autoTranslate.Enabled = modelsReady && active is not null;
        useMessageButton.Enabled = translationRequest is null && messages.SelectedMessage is not null;
        exportHistoryButton.Enabled = exportTranslations.Enabled = !exporting && messages.CapturedCount > 0;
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
            glossaryPackagesMenu.Dispose();
            mark.Dispose();
            titleFont.Dispose();
            brandFont.Dispose();
            sectionFont.Dispose();
            bodyFont.Dispose();
        }
    }

    private static Panel Page(params (Control Control, float? Percent)[] rows)
    {
        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 8, 0, 0) };
        panel.Controls.Add(Stack(Padding.Empty, rows));
        return panel;
    }

    private static FlowLayoutPanel Row(params Control[] items)
    {
        var row = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill,
            WrapContents = false, Margin = new Padding(0, 3, 0, 8)
        };
        row.Controls.AddRange(items);
        return row;
    }

    private static Button Action(string text, bool primary = false) => new CompanionButton(text, primary);

    private static Label Caption(string text) => new() { Text = text, AutoSize = true, ForeColor = Theme.Muted };

    private static TextBox Editor(bool readOnly) => new()
    {
        Dock = DockStyle.Fill, Multiline = true, ReadOnly = readOnly, WordWrap = true,
        ScrollBars = ScrollBars.Vertical, BackColor = Theme.Panel, ForeColor = Theme.Foreground,
        BorderStyle = BorderStyle.None
    };

    private static CompanionComboBox Combo() => new();

    private static bool IsServiceError(Exception error) =>
        error is HttpRequestException or JsonException or InvalidDataException or IOException or OperationCanceledException;

    private static Func<string> TranslationError(Exception error) => error switch
    {
        OperationCanceledException => () => T("Модель не успела ответить.", "The model took too long to respond."),
        ModelMissingException => () => T("Модель недоступна. Обновите список моделей.", "Model unavailable. Refresh the model list."),
        HttpRequestException => () => T("Ошибка связи с Ollama. Проверьте, что она запущена и модель доступна.",
            "Ollama request failed. Check that Ollama is running and the model is available."),
        GameMarkupException => () => T("Не удалось сохранить игровую разметку в переводе.", "Could not preserve game formatting in the translation."),
        JsonException or InvalidDataException => () => T("Модель вернула некорректный или неполный перевод.",
            "The model returned an invalid or incomplete translation."),
        _ => () => T("Перевод недоступен.", "Translation unavailable.")
    };

    private static string T(string ru, string en) => InterfaceLanguage.Text(ru, en);
    private static string FormatText(FormattableString ru, FormattableString en) => InterfaceLanguage.Format(ru, en);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint window, int id);

}

using System.ComponentModel;
using System.Diagnostics;
using RuneLingo.Core;

namespace RuneLingo.Companion;

internal sealed partial class MainWindow
{
    private const string SetupCompletedFile = "setup-completed.json";
    private const string DraftVoiceFile = "draft-voice.json";
    private TranslationVoice draftVoice = LocalSettings.Load<TranslationVoice>(DraftVoiceFile);
    private readonly Label updateStatus = Caption("");
    private readonly Button checkUpdates = Action(T("Проверить обновления", "Check for updates"));
    private readonly Button installUpdate = Action(T("Установить обновление…", "Install update…"), true);
    private readonly Button cancelUpdate = Action(T("Отменить", "Cancel"));
    private CancellationTokenSource? updateRequest;
    private ReleasePackage? availableUpdate;
    private bool checkingUpdates;

    private Panel BuildSettings()
    {
        var voice = Combo();
        voice.Items.AddRange([
            T("Нейтрально по возможности", "Neutral where possible"),
            T("Мужской род", "Masculine"),
            T("Женский род", "Feminine")
        ]);
        if (!Enum.IsDefined(draftVoice))
            draftVoice = TranslationVoice.Neutral;
        voice.SelectedIndex = (int)draftVoice;
        voice.SelectedIndexChanged += (_, _) =>
        {
            var selected = (TranslationVoice)voice.SelectedIndex;
            if (selected == draftVoice)
                return;
            if (!LocalSettings.TrySave(DraftVoiceFile, selected))
            {
                voice.SelectedIndex = (int)draftVoice;
                MessageBox.Show(this, T("Не удалось сохранить настройку рода.", "Could not save the speaker setting."));
                return;
            }
            draftVoice = selected;
            translationRequest?.Cancel();
            ClearResult();
            ResetGameDraft();
        };
        var setup = Action(T("Открыть мастер", "Open setup wizard"));
        setup.Click += async (_, _) => await ShowSetupAsync();
        checkUpdates.Click += async (_, _) => await CheckUpdatesAsync(interactive: true);
        installUpdate.Click += async (_, _) => await InstallUpdateAsync();
        cancelUpdate.Click += (_, _) => updateRequest?.Cancel();
        installUpdate.Visible = cancelUpdate.Visible = false;
        var version = typeof(MainWindow).Assembly.GetName().Version!.ToString(3);
        checkUpdates.Enabled = ReleasePackage.IsRepository(Installation.ReleaseRepository);
        if (!checkUpdates.Enabled)
            updateStatus.Text = T("Для этой сборки источник обновлений не задан.", "This build has no update source.");
        return Page(
            (Section((SectionTitle(T("Первый запуск", "First run")), null), (Row(setup), null)), null),
            (Section((LabeledField(T("Род в исходящих черновиках", "Speaker gender in outgoing drafts"), voice), null)), null),
            (Section((SectionTitle($"Companion {version}"), null),
                (Row(checkUpdates, installUpdate, cancelUpdate), null), (StatusLine(updateStatus), null)), null),
            (new Panel(), 100));
    }

    private async Task CheckUpdatesAsync(bool interactive)
    {
        var repository = Installation.ReleaseRepository;
        if (!ReleasePackage.IsRepository(repository) || checkingUpdates || updateRequest is not null) return;
        checkingUpdates = true;
        checkUpdates.Enabled = false;
        if (interactive) updateStatus.Text = T("Проверяем GitHub Releases…", "Checking GitHub Releases…");
        try
        {
            using var client = ReleasePackage.CreateClient();
            var candidate = await ReleasePackage.LatestAsync(client, repository!, "RuneLingoSetup.exe", lifetime.Token);
            if (closed) return;
            availableUpdate = candidate is not null && Version.TryParse(candidate.Tag.TrimStart('v'), out var version) &&
                version > new Version(typeof(MainWindow).Assembly.GetName().Version!.ToString(3)) ? candidate : null;
            installUpdate.Visible = availableUpdate is not null;
            if (availableUpdate is { } update)
            {
                updateStatus.Text = T($"Доступна версия {update.Tag} · {update.SizeText} МБ", $"Version {update.Tag} is available · {update.SizeText} MB");
                if (!interactive && Installation.IsInstalled)
                    tray.ShowBalloonTip(5000, "RuneLingo",
                        T("Доступно обновление Companion. Откройте раздел «Настройки».",
                            "A Companion update is available. Open Settings."), ToolTipIcon.Info);
            }
            else
                updateStatus.Text = candidate is null
                    ? T("Опубликованный установщик пока не найден.", "No published installer was found.")
                    : T("Установлена актуальная версия.", "You have the current version.");
        }
        catch (Exception error) when (IsServiceError(error))
        {
            if (!closed)
                updateStatus.Text = T("Не удалось проверить обновления. Попробуйте позже.", "Could not check for updates. Try again later.");
        }
        finally
        {
            checkingUpdates = false;
            if (!closed) checkUpdates.Enabled = true;
        }
    }

    private async Task InstallUpdateAsync()
    {
        if (availableUpdate is not { } update || updateRequest is not null || checkingUpdates) return;
        if (MessageBox.Show(this, T(
            "После загрузки Companion закроется и запустится установщик. История текущего сеанса будет очищена.",
            "After the download, Companion will close and the installer will open. The current session history will be cleared."),
            "RuneLingo", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
            return;

        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        updateRequest = request;
        checkUpdates.Enabled = installUpdate.Enabled = false;
        cancelUpdate.Visible = true;
        updateStatus.Text = T("Загружаем обновление…", "Downloading update…");
        try
        {
            using var client = ReleasePackage.CreateClient();
            var progress = new Progress<int>(percent =>
            {
                if (!closed && updateRequest == request && !request.IsCancellationRequested)
                    updateStatus.Text = T($"Загрузка обновления · {percent}%", $"Downloading update · {percent}%");
            });
            var setup = await update.DownloadAsync(client, "RuneLingoSetup.exe", progress, request.Token);
            if (closed || request.IsCancellationRequested) return;
            var info = new ProcessStartInfo(setup) { UseShellExecute = true };
            info.ArgumentList.Add("/COMPANIONUPDATE=1");
            info.ArgumentList.Add(Russian ? "/LANG=ru" : "/LANG=en");
            using var process = Process.Start(info);
            if (process is null) throw new InvalidOperationException("Setup did not start.");
            Close();
        }
        catch (Exception error) when (InstallError(error))
        {
            if (!closed)
                updateStatus.Text = request.IsCancellationRequested
                    ? T("Загрузка отменена.", "Download canceled.")
                    : T("Обновление не установлено. Повторите загрузку или откройте GitHub Releases.",
                        "Update could not be installed. Retry or open GitHub Releases.");
        }
        finally
        {
            updateRequest = null;
            if (!closed)
            {
                checkUpdates.Enabled = installUpdate.Enabled = true;
                cancelUpdate.Visible = false;
            }
        }
    }

    private static bool InstallError(Exception error) => IsServiceError(error) ||
        error is UnauthorizedAccessException or Win32Exception or InvalidOperationException;
}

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
    private readonly Button checkUpdates = Action("");
    private readonly Button installUpdate = Action("", true);
    private readonly Button cancelUpdate = Action("");
    private CancellationTokenSource? updateRequest;
    private ReleasePackage? availableUpdate;
    private bool checkingUpdates;

    private Panel BuildSettings()
    {
        var voice = Combo();
        if (!Enum.IsDefined(draftVoice))
            draftVoice = TranslationVoice.Neutral;
        BindOptions(voice, () => [
            T("Нейтрально по возможности", "Neutral where possible"),
            T("Мужской род", "Masculine"),
            T("Женский род", "Feminine")
        ], (int)draftVoice);
        voice.SelectedIndexChanged += (_, _) =>
        {
            if (updatingLanguage) return;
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
        var setup = BindText(Action(""), "Открыть мастер", "Open setup wizard");
        BindLanguage(RefreshUpdateCheckButton);
        BindText(installUpdate, "Установить обновление…", "Install update…");
        BindText(cancelUpdate, "Отменить", "Cancel");
        setup.Click += async (_, _) => await ShowSetupAsync();
        checkUpdates.Click += async (_, _) => await CheckUpdatesAsync(interactive: true);
        installUpdate.Click += async (_, _) => await InstallUpdateAsync();
        cancelUpdate.Click += (_, _) => updateRequest?.Cancel();
        installUpdate.Visible = cancelUpdate.Visible = false;
        var version = typeof(MainWindow).Assembly.GetName().Version!.ToString(3);
        var repository = Installation.ReleaseRepository;
        var releases = Action("GitHub Releases");
        checkUpdates.Enabled = releases.Visible = ReleasePackage.IsRepository(repository);
        if (checkUpdates.Enabled)
            releases.Click += (_, _) => OpenReleasePage(repository!);
        else
            SetStatus(updateStatus, () => T("Для этой сборки источник обновлений не задан.", "This build has no update source."));
        return Page(
            (BuildInterfaceLanguageSetting(), null),
            (Section((BindText(SectionTitle(""), "Первый запуск", "First run"), null), (Row(setup), null)), null),
            (Section((LocalizedField("Род в исходящих черновиках", "Speaker gender in outgoing drafts", voice), null)), null),
            (Section((SectionTitle($"Companion {version}"), null),
                (Row(checkUpdates, installUpdate, cancelUpdate, releases), null), (StatusLine(updateStatus), null)), null),
            (new Panel(), 100));
    }

    private Control BuildInterfaceLanguageSetting()
    {
        var picker = Combo();
        BindLanguage(() => picker.AccessibleName = T("Язык интерфейса", "Interface language"));
        picker.Items.AddRange(InterfaceLanguage.All.ToArray());
        var saved = InterfaceLanguage.All.First(language => language.Tag == InterfaceLanguage.ActiveTag);
        picker.SelectedItem = saved;

        var status = Caption("");
        picker.SelectedIndexChanged += (_, _) =>
        {
            if (picker.SelectedItem is not InterfaceLanguage selected || selected == saved) return;
            if (!selected.TryApply())
            {
                picker.SelectedItem = saved;
                SetStatus(status, () => T("Не удалось сохранить язык интерфейса.", "Could not save the interface language."));
                return;
            }
            saved = selected;
            SetStatus(status, null);
            RefreshInterfaceLanguage();
        };
        return Section((LocalizedField("Язык интерфейса", "Interface language", picker), null), (StatusLine(status), null));
    }

    private async Task CheckUpdatesAsync(bool interactive)
    {
        var repository = Installation.ReleaseRepository;
        if (!ReleasePackage.IsRepository(repository) || checkingUpdates || updateRequest is not null) return;
        checkingUpdates = true;
        checkUpdates.Enabled = false;
        availableUpdate = null;
        installUpdate.Visible = false;
        RefreshUpdateCheckButton();
        SetStatus(updateStatus, null);
        try
        {
            using var client = ReleasePackage.CreateClient();
            var candidate = await ReleasePackage.LatestAsync(client, repository!, "RuneLingoSetup.exe", lifetime.Token);
            if (closed) return;
            if (candidate is not null)
            {
                if (!Version.TryParse(candidate.Tag.TrimStart('v'), out var version))
                    throw new InvalidDataException("Invalid Companion release version.");
                var installedVersion = new Version(typeof(MainWindow).Assembly.GetName().Version!.ToString(3));
                if (version > installedVersion)
                    availableUpdate = candidate;
            }
            installUpdate.Visible = availableUpdate is not null;
            if (availableUpdate is { } update)
            {
                SetStatus(updateStatus, () => FormatText($"Доступна версия {update.Tag} · {update.SizeText} МБ", $"Version {update.Tag} is available · {update.SizeText} MB"));
                if (!interactive && Installation.IsInstalled)
                    tray.ShowBalloonTip(5000, "RuneLingo",
                        T("Доступно обновление Companion. Откройте раздел «Настройки».",
                            "A Companion update is available. Open Settings."), ToolTipIcon.Info);
            }
            else
                SetStatus(updateStatus, candidate is null
                    ? () => T("Опубликованный установщик пока не найден.", "No published installer was found.")
                    : () => T("Установлена актуальная версия.", "You have the current version."));
        }
        catch (Exception error) when (IsServiceError(error))
        {
            if (!closed)
                SetStatus(updateStatus, () => T("Не удалось проверить обновления. Попробуйте позже.", "Could not check for updates. Try again later."));
        }
        finally
        {
            checkingUpdates = false;
            if (!closed)
            {
                RefreshUpdateCheckButton();
                checkUpdates.Enabled = true;
            }
        }
    }

    private void RefreshUpdateCheckButton() => checkUpdates.Text = checkingUpdates
        ? T("Проверяем GitHub Releases…", "Checking GitHub Releases…")
        : T("Проверить обновления", "Check for updates");

    private void OpenReleasePage(string repository)
    {
        var url = $"https://github.com/{repository}/releases/latest";
        try
        {
            using var process = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, url, "GitHub Releases", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
        checkUpdates.Enabled = installUpdate.Visible = false;
        cancelUpdate.Visible = true;
        SetStatus(updateStatus, () => T("Загружаем обновление…", "Downloading update…"));
        try
        {
            using var client = ReleasePackage.CreateClient();
            var progress = new Progress<int>(percent =>
            {
                if (!closed && updateRequest == request && !request.IsCancellationRequested)
                    SetStatus(updateStatus, () => FormatText($"Загрузка обновления · {percent}%", $"Downloading update · {percent}%"));
            });
            var setup = await update.DownloadAsync(client, "RuneLingoSetup.exe", progress, request.Token);
            if (closed || request.IsCancellationRequested) return;
            var info = new ProcessStartInfo(setup) { UseShellExecute = true };
            info.ArgumentList.Add("/COMPANIONUPDATE=1");
            info.ArgumentList.Add(InterfaceLanguage.DefaultToRussianChat ? "/LANG=ru" : "/LANG=en");
            using var process = Process.Start(info);
            if (process is null) throw new InvalidOperationException("Setup did not start.");
            Close();
        }
        catch (Exception error) when (InstallError(error))
        {
            if (!closed)
                SetStatus(updateStatus, request.IsCancellationRequested
                    ? () => T("Загрузка отменена.", "Download canceled.")
                    : () => T("Обновление не установлено. Повторите загрузку или откройте GitHub Releases.",
                        "Update could not be installed. Retry or open GitHub Releases."));
        }
        finally
        {
            updateRequest = null;
            if (!closed)
            {
                checkUpdates.Enabled = installUpdate.Visible = true;
                cancelUpdate.Visible = false;
            }
        }
    }

    private static bool InstallError(Exception error) => IsServiceError(error) ||
        error is UnauthorizedAccessException or Win32Exception or InvalidOperationException;
}

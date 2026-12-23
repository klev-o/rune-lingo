using System.Diagnostics;
using RuneLingo.Core;

namespace RuneLingo.Companion;

internal sealed partial class MainWindow
{
    private async Task ShowSetupAsync()
    {
        using var dialog = new Form
        {
            Text = T("Настройка RuneLingo", "Set up RuneLingo"), Icon = mark, Font = bodyFont,
            StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            ShowInTaskbar = false, MinimizeBox = false, MaximizeBox = false, AutoScaleMode = AutoScaleMode.Dpi,
            BackColor = Theme.Background, ForeColor = Theme.Foreground, ClientSize = new Size(645, 420)
        };
        var status = Caption("");
        var storage = Caption("");
        var picker = Combo();
        picker.Width = 380;
        picker.AccessibleName = T("Модель перевода", "Translation model");
        var browse = Action(T("Выбрать папку…", "Choose folder…"));
        var check = Action(T("Проверить Ollama", "Check Ollama"));
        var engine = Action("");
        var test = Action("");
        var stop = Action(T("Отменить операцию", "Cancel operation"));
        var finish = Action(T("Позже", "Later"));
        var result = Caption("");
        var game = Installation.Read("GamePath");
        var installed = Array.Empty<LocalModel>();
        var recommended = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes < 8L * 1024 * 1024 * 1024
            ? "qwen3:0.6b" : OllamaTranslator.RecommendedModel;
        string? testedModel = null;
        var connected = false;
        var checkedEngine = false;
        CancellationTokenSource? active = null;
        var enginePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "Ollama", "ollama app.exe");
        var defaultFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ollama", "models");
        var configuredFolder = Environment.GetEnvironmentVariable("OLLAMA_MODELS", EnvironmentVariableTarget.User) ??
            Environment.GetEnvironmentVariable("OLLAMA_MODELS", EnvironmentVariableTarget.Machine) ??
            Environment.GetEnvironmentVariable("OLLAMA_MODELS");
        var folder = string.IsNullOrWhiteSpace(configuredFolder) ? defaultFolder : configuredFolder;

        dialog.Controls.Add(Page(
            (SectionTitle(T("Локальный перевод", "Local translation")), null),
            (StatusLine(Caption(game is { Length: > 0 }
                ? $"WoW Forever · {game}"
                : T("Аддон можно установить через CurseForge или RuneLingoSetup.", "Install the addon through CurseForge or RuneLingoSetup."))), null),
            (Section((SectionTitle("Ollama"), null), (Row(engine, check), null),
                (StatusLine(storage), null), (Row(browse), null)), null),
            (Section((SectionTitle(T("Модель перевода", "Translation model")), null),
                (Row(picker), null), (Row(test), null), (StatusLine(result), null)), null),
            (StatusLine(status), null),
            (new Panel(), 100),
            (Row(finish, stop), null)));

        picker.SelectedIndexChanged += (_, _) => Render();
        check.Click += async (_, _) => await RunAsync(CheckEngineAsync);
        engine.Click += async (_, _) => await RunAsync(PrepareEngineAsync);
        test.Click += async (_, _) =>
        {
            if (picker.SelectedItem is SetupModel choice)
                await RunAsync(token => TryTranslationAsync(choice, token));
        };
        browse.Click += (_, _) =>
        {
            using var select = new FolderBrowserDialog
            {
                Description = T("Папка для моделей Ollama", "Ollama model folder"), SelectedPath = folder
            };
            if (select.ShowDialog(dialog) != DialogResult.OK) return;
            folder = select.SelectedPath;
            Render();
        };
        stop.Click += (_, _) => active?.Cancel();
        finish.Click += (_, _) => dialog.DialogResult = testedModel is not null ? DialogResult.OK : DialogResult.Cancel;
        dialog.FormClosing += (_, e) =>
        {
            if (active is null) return;
            active.Cancel();
            e.Cancel = true;
        };
        dialog.Shown += async (_, _) => await RunAsync(CheckEngineAsync);
        Render();
        var completed = dialog.ShowDialog(this) == DialogResult.OK && testedModel is not null;
        LocalSettings.TrySave(SetupCompletedFile, true);
        if (closed) return;
        if (completed)
        {
            preferredModelName = testedModel;
            LocalSettings.TrySave(ModelSettingsFile, testedModel);
        }
        await RefreshModelsAsync();
        if (completed) Hide();

        void Render()
        {
            var ready = active is null;
            check.Enabled = ready;
            engine.Visible = checkedEngine && !connected;
            engine.Enabled = ready;
            var engineInstalled = File.Exists(enginePath);
            engine.Text = engineInstalled ? T("Запустить Ollama", "Start Ollama") : T("Установить Ollama…", "Install Ollama…");
            browse.Visible = checkedEngine && !connected && !engineInstalled && string.IsNullOrWhiteSpace(configuredFolder);
            browse.Enabled = ready;
            storage.Text = FolderSummary(folder);
            picker.Enabled = connected && ready;
            var modelReady = picker.SelectedItem is SetupModel model && IsInstalledModel(model.Name);
            test.Text = modelReady ? T("Пробный перевод", "Test translation") : T("Скачать и проверить", "Download and test");
            test.Enabled = ready && connected && picker.SelectedItem is SetupModel;
            finish.Text = testedModel is not null ? T("Готово", "Done") : T("Позже", "Later");
            finish.Enabled = ready;
            stop.Visible = !ready;
        }

        async Task RunAsync(Func<CancellationToken, Task> action)
        {
            if (active is not null) return;
            using var operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            active = operation;
            Render();
            try { await action(operation.Token); }
            catch (Exception error) when (InstallError(error) || error is ModelMissingException)
            {
                status.Text = operation.IsCancellationRequested
                    ? T("Операция отменена.", "Operation canceled.")
                    : T("Операция не завершилась. Проверьте подключение и свободное место.",
                        "Could not finish. Check the connection and available disk space.");
            }
            finally
            {
                active = null;
                Render();
            }
        }

        bool IsInstalledModel(string name) => installed.Any(item => OllamaModelName.Matches(item.Name, name));

        async Task CheckEngineAsync(CancellationToken token)
        {
            status.Text = T("Проверяем Ollama…", "Checking Ollama…");
            try
            {
                installed = await ollama.ListModelsAsync(token);
                connected = true;
                status.Text = T("Ollama подключена. Выберите модель и выполните пробный перевод.",
                    "Ollama is connected. Choose a model and run a test translation.");
                var previous = (picker.SelectedItem as SetupModel)?.Name;
                var choices = installed.Select(model =>
                {
                    var catalog = Catalog.FirstOrDefault(entry => OllamaModelName.Matches(entry.Name, model.Name));
                    var name = catalog?.Title ?? model.Name;
                    return new SetupModel(model.Name, FormatText($"{name} · установлена", $"{name} · installed"));
                }).ToList();
                choices.AddRange(Catalog.Where(entry => !IsInstalledModel(entry.Name)).Select(entry =>
                {
                    var label = entry.Name == recommended ? T(" · рекомендуем", " · recommended") : "";
                    return new SetupModel(entry.Name, FormatText($"{entry.Title} · ~{entry.Disk:N2} ГБ{label}",
                        $"{entry.Title} · ~{entry.Disk:N2} GB{label}"));
                }));
                picker.Items.Clear();
                picker.Items.AddRange(choices.Cast<object>().ToArray());
                var preferred = choices.FindIndex(choice => OllamaModelName.Matches(choice.Name, previous ?? preferredModelName ?? ""));
                if (preferred < 0 && installed.Length == 0)
                    preferred = choices.FindIndex(choice => choice.Name == recommended);
                picker.SelectedIndex = Math.Max(preferred, 0);
            }
            catch (Exception error) when (!token.IsCancellationRequested && IsServiceError(error))
            {
                connected = false;
                status.Text = T("Ollama не отвечает. Запустите её или установите официальный движок.",
                    "Ollama is unavailable. Start it or install the official local engine.");
            }
            finally { checkedEngine = true; }
        }

        async Task PrepareEngineAsync(CancellationToken token)
        {
            if (File.Exists(enginePath))
            {
                using var process = Process.Start(new ProcessStartInfo(enginePath) { UseShellExecute = true });
                status.Text = T("Ollama запускается. Нажмите «Проверить Ollama», когда она откроется.",
                    "Ollama is starting. Select Check Ollama once it opens.");
                return;
            }
            using var client = ReleasePackage.CreateClient();
            status.Text = T("Проверяем официальный выпуск Ollama…", "Checking the official Ollama release…");
            var package = await ReleasePackage.LatestAsync(client, "ollama/ollama", "OllamaSetup.exe", token)
                ?? throw new InvalidDataException("Official Ollama package unavailable.");
            if (MessageBox.Show(dialog,
                FormatText($"Скачать официальный установщик Ollama (~{package.SizeText} МБ)?",
                    $"Download the official Ollama installer (~{package.SizeText} MB)?"),
                "Ollama", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                status.Text = T("Загрузка Ollama отменена.", "Ollama download canceled.");
                return;
            }
            var progress = new Progress<int>(percent =>
            {
                if (!dialog.IsDisposed && active is not null && !token.IsCancellationRequested)
                    status.Text = FormatText($"Загрузка Ollama · {percent}%", $"Downloading Ollama · {percent}%");
            });
            var executable = await package.DownloadAsync(client, "OllamaSetup.exe", progress, token);
            token.ThrowIfCancellationRequested();
            var customFolder = string.IsNullOrWhiteSpace(configuredFolder) && folder != defaultFolder;
            if (customFolder) Directory.CreateDirectory(folder);
            var start = new ProcessStartInfo(executable) { UseShellExecute = false };
            if (customFolder) start.Environment["OLLAMA_MODELS"] = folder;
            using (var installer = Process.Start(start) ?? throw new InvalidOperationException("Ollama Setup did not start."))
            {
                status.Text = T("Завершите установку в окне Ollama.", "Finish in the Ollama installer window.");
                await installer.WaitForExitAsync();
                if (installer.ExitCode != 0) throw new InvalidOperationException("Ollama Setup did not complete.");
            }
            if (customFolder)
            {
                Environment.SetEnvironmentVariable("OLLAMA_MODELS", folder, EnvironmentVariableTarget.User);
                configuredFolder = folder;
            }
            await CheckEngineAsync(token);
        }

        async Task TryTranslationAsync(SetupModel choice, CancellationToken token)
        {
            testedModel = null;
            result.Text = "";
            var fetched = false;
            status.Text = T("Готовим модель…", "Preparing the model…");
            installed = await ollama.ListModelsAsync(token);
            if (!IsInstalledModel(choice.Name))
            {
                var catalog = Catalog.Single(entry => entry.Name == choice.Name);
                if (MessageBox.Show(dialog,
                    FormatText($"Скачать {catalog.Title} (~{catalog.Disk:N2} ГБ)?", $"Download {catalog.Title} (~{catalog.Disk:N2} GB)?"),
                    "RuneLingo", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                {
                    status.Text = T("Загрузка модели отменена.", "Model download canceled.");
                    return;
                }
                var progress = new Progress<ModelDownload>(update =>
                {
                    if (dialog.IsDisposed || active is null || token.IsCancellationRequested) return;
                    status.Text = update.Total > 0
                        ? FormatText($"Загрузка файла модели · {(double)update.Completed / update.Total:P0}",
                            $"Downloading model file · {(double)update.Completed / update.Total:P0}")
                        : T("Загрузка и проверка модели…", "Downloading and verifying the model…");
                });
                await ollama.DownloadAsync(choice.Name, progress, token);
                status.Text = T("Модель загружена.", "Model downloaded.");
                fetched = true;
            }
            if (fetched) await CheckEngineAsync(token);
            var name = installed.FirstOrDefault(item => OllamaModelName.Matches(item.Name, choice.Name))?.Name
                ?? throw new InvalidOperationException("Downloaded model is unavailable.");
            var sample = InterfaceLanguage.DefaultToRussianChat
                ? "Hi! Are you ready to enter the dungeon?" : "Привет! Ты готов зайти в подземелье?";
            status.Text = T("Выполняем пробный перевод на этом компьютере…", "Running a local test translation…");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(3));
            var translation = await translationQueue.TranslateAsync(sample, InterfaceLanguage.DefaultToRussianChat ? "Russian" : "English",
                name, priority: true, timeout.Token);
            result.Text = sample + Environment.NewLine + WowMarkup.ToDisplayText(translation);
            testedModel = name;
            status.Text = T("Пробный перевод готов.", "Test translation complete.");
        }
    }

    private static string FolderSummary(string path)
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(path)!);
            if (drive.IsReady)
            {
                var free = drive.AvailableFreeSpace / (1024d * 1024 * 1024);
                return FormatText($"Модели · {path} · свободно {free:N1} ГБ", $"Models · {path} · {free:N1} GB free");
            }
        }
        catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException) { }
        return FormatText($"Папка моделей · {path}", $"Model folder · {path}");
    }

    private sealed record SetupModel(string Name, string Label)
    {
        public override string ToString() => Label;
    }
}

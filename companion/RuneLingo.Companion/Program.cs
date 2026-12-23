using RuneLingo.Core;

namespace RuneLingo.Companion;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        InterfaceLanguage.Initialize(Installation.IsInstalled ? Installation.Read("Language") : null);
        ApplicationConfiguration.Initialize();
        ApplyColorMode();
        using var client = OllamaTranslator.CreateLocalClient();
        var ollama = new OllamaTranslator(client);
        using var window = new MainWindow(ollama, args.Contains("--tray"));
        Application.Run(window);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try
        {
            ollama.UnloadUsedModelsAsync(timeout.Token).GetAwaiter().GetResult();
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
        {
            System.Diagnostics.Trace.TraceWarning("Could not unload Ollama models on exit: {0}", error.Message);
        }
    }

    internal static void ApplyColorMode()
    {
#pragma warning disable WFO5001 // WinForms dark native chrome is opt-in. The app supplies its own surface colors.
        Application.SetColorMode(SystemColorMode.Dark);
#pragma warning restore WFO5001
    }
}

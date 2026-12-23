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
        using var window = new MainWindow(new OllamaTranslator(client), args.Contains("--tray"));
        Application.Run(window);
    }

    internal static void ApplyColorMode()
    {
#pragma warning disable WFO5001 // WinForms dark native chrome is opt-in. The app supplies its own surface colors.
        Application.SetColorMode(SystemColorMode.Dark);
#pragma warning restore WFO5001
    }
}

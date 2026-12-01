using System.Globalization;
using RuneLingo.Core;

namespace RuneLingo.Companion;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (Installation.IsInstalled && Installation.Read("Language") is ("ru" or "en") and var language)
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language == "ru" ? "ru-RU" : "en-US");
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

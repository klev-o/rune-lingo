using RuneLingo.Core;

namespace RuneLingo.Companion;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var client = OllamaTranslator.CreateLocalClient();
        using var window = new MainWindow(new OllamaTranslator(client));
        Application.Run(window);
    }
}

using System.Reflection;
using Microsoft.Win32;

namespace RuneLingo.Companion;

internal static class Installation
{
    private const string Key = @"Software\RuneLingo\Companion";

    public static string? Read(string name) => Registry.GetValue(@"HKEY_CURRENT_USER\" + Key, name, null) as string;

    public static bool IsInstalled => Read("InstallPath") is { } folder &&
        string.Equals(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), folder, StringComparison.OrdinalIgnoreCase);

    public static string? ReleaseRepository => typeof(Installation).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(item => item.Key == "ReleaseRepository")?.Value;
}

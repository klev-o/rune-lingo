using System.Text.RegularExpressions;

namespace RuneLingo.Core;

public static partial class OllamaModelName
{
    public const string HyMtSmall = "hf.co/tencent/Hy-MT3-1.8B-GGUF:Q4_K_M";
    public const string HyMtLarge = "hf.co/tencent/Hy-MT3-7B-GGUF:Q4_K_M";
    public const string TranslateGemma = "translategemma:4b";

    public static bool Matches(string left, string right) =>
        string.Equals(Canonical(left), Canonical(right), StringComparison.OrdinalIgnoreCase);

    public static bool CanDownload(string name) =>
        OllamaTranslator.IsLocalModel(name) && DownloadName().IsMatch(name);

    internal static string Canonical(string name)
    {
        const string officialRegistry = "registry.ollama.ai/";
        const string defaultNamespace = "library/";
        if (name.StartsWith(officialRegistry, StringComparison.OrdinalIgnoreCase))
            name = name[officialRegistry.Length..];
        if (name.StartsWith(defaultNamespace, StringComparison.OrdinalIgnoreCase))
            name = name[defaultNamespace.Length..];
        // A colon in a registry address belongs to the host, not the tag.
        return name.LastIndexOf(':') > name.LastIndexOf('/') ? name : name + ":latest";
    }

    [GeneratedRegex(@"\A(?:(?:[a-zA-Z0-9][a-zA-Z0-9.-]*(?::[0-9]+)?)/)?(?:[a-zA-Z0-9_][a-zA-Z0-9_.-]*/)?[a-zA-Z0-9_][a-zA-Z0-9_.-]*(?::[a-zA-Z0-9_][a-zA-Z0-9_.-]*)?\z")]
    private static partial Regex DownloadName();
}

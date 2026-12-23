using System.Globalization;
using System.Text.Json;
using RuneLingo.Core;

namespace RuneLingo.Companion;

internal sealed record InterfaceLanguage(string Tag, string NativeName)
{
    private const string SettingsFile = "interface-language.json";
    private static Dictionary<string, string>? strings;

    public static IReadOnlyList<InterfaceLanguage> All { get; } = TranslationLanguages.All
        .Select(language => CultureInfo.GetCultureInfo(TranslationLanguages.TagFor(language.Name)!))
        .Select(culture => new InterfaceLanguage(culture.Name, culture.NativeName))
        .ToArray();

    public static string ActiveTag { get; private set; } = "en";
    public static bool DefaultToRussianChat { get; private set; }

    public static void Initialize(string? installerLanguage)
    {
        var savedTag = LocalSettings.Load<string>(SettingsFile);
        var systemCulture = CultureInfo.CurrentUICulture;
        var originalLanguage = installerLanguage is "ru" or "en" ? installerLanguage : null;
        var systemTag = SupportedTag(systemCulture.Name) ?? SupportedTag(systemCulture.Parent.Name)
            ?? SupportedTag(systemCulture.TwoLetterISOLanguageName);
        DefaultToRussianChat = (originalLanguage ?? systemCulture.TwoLetterISOLanguageName) == "ru";
        Apply(SupportedTag(savedTag) ?? originalLanguage ?? systemTag ?? "en");
    }

    public bool TryApply()
    {
        if (!LocalSettings.TrySave(SettingsFile, Tag))
            return false;

        Apply(Tag);
        return true;
    }

    private static void Apply(string tag)
    {
        using var resource = typeof(InterfaceLanguage).Assembly
            .GetManifestResourceStream($"RuneLingo.Localization.{tag}.json");
        strings = resource is null ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(resource);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(tag);
        ActiveTag = tag;
    }

    public override string ToString() => NativeName;

    public static string Text(string ru, string en) =>
        ActiveTag == "ru" ? ru : strings?.GetValueOrDefault(en) ?? en;

    public static string Format(FormattableString ru, FormattableString en) =>
        ActiveTag == "ru" ? ru.ToString() : string.Format(strings?.GetValueOrDefault(en.Format) ?? en.Format, en.GetArguments());

    private static string? SupportedTag(string? tag) => All.FirstOrDefault(language => language.Tag == tag)?.Tag;
}

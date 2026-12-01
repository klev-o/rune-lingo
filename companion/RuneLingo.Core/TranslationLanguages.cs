namespace RuneLingo.Core;

public static class TranslationLanguages
{
    public static string? TagFor(string language) => ChatLanguage.TagFor(language);

    public static IReadOnlyList<(string Name, string RussianName)> All { get; } = Array.AsReadOnly(new (string, string)[]
    {
        ("Russian", "Русский"), ("English", "Английский"), ("German", "Немецкий"),
        ("French", "Французский"), ("Spanish", "Испанский"), ("Portuguese", "Португальский"),
        ("Italian", "Итальянский"), ("Polish", "Польский"), ("Ukrainian", "Украинский"),
        ("Simplified Chinese", "Упрощённый китайский"), ("Korean", "Корейский"), ("Japanese", "Японский")
    });
}

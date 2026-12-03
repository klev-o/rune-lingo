using System.Text;
using System.Text.RegularExpressions;

namespace RuneLingo.Core;

public static partial class ChatLanguage
{
    private static readonly Dictionary<string, string> LanguageTags = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Russian"] = "ru", ["English"] = "en", ["German"] = "de", ["French"] = "fr",
        ["Spanish"] = "es", ["Portuguese"] = "pt", ["Italian"] = "it", ["Polish"] = "pl",
        ["Ukrainian"] = "uk", ["Simplified Chinese"] = "zh-Hans", ["Korean"] = "ko", ["Japanese"] = "ja"
    };

    private static readonly Dictionary<string, string[]> CommonReplies = new()
    {
        ["ru"] = ["спасибо", "привет", "пожалуйста", "понял", "поняла", "хорошо", "давай", "го", "ку", "пон", "кк"],
        ["uk"] = ["дякую", "привіт", "гаразд", "давай"],
        ["en"] = ["thanks", "hello", "thank you"],
        ["de"] = ["danke", "dankeschön", "vielen dank"],
        ["fr"] = ["bonjour", "merci", "merci beaucoup"],
        ["es"] = ["gracias", "muchas gracias"],
        ["pt"] = ["obrigado", "obrigada"],
        ["it"] = ["grazie", "grazie mille"],
        ["pl"] = ["dziękuję", "dziękujemy"]
    };

    private static readonly HashSet<string> RussianWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "что", "чтобы", "где", "кто", "мне", "тебя", "здесь", "этот", "этом", "эти", "сейчас", "сегодня",
        "после", "давайте", "спасибо", "привет", "пожалуйста", "почему", "потому", "зачем", "вообще", "взять"
    };

    public static bool CanSkipTranslation(string text, string targetLanguage) => Analyze(text, targetLanguage).Skip;

    internal static (bool Skip, string? SourceTag) Analyze(string text, string targetLanguage)
    {
        var plain = WowMarkup.WithoutFormatting(text);
        if (plain.EnumerateRunes().Any(rune => !rune.IsBmp && Rune.IsLetter(rune)))
            return default;
        var words = WordPattern().Matches(plain).Select(match => match.Value)
            .Where(word => !Laughter().IsMatch(word)).ToArray();
        if (words.Length == 0)
            return (true, null);

        var samples = string.Join(' ', words).Normalize();
        var targetTag = TagFor(targetLanguage);
        var replyTags = CommonReplies.Where(entry => entry.Value.Contains(samples, StringComparer.OrdinalIgnoreCase))
            .Select(entry => entry.Key).ToArray();
        if (replyTags.Contains(targetTag))
            return (true, targetTag);
        if (replyTags.Length == 1)
            return (false, replyTags[0]);
        if (replyTags.Length > 1)
            return default;

        if (targetTag == "ru" &&
            words.All(word => word.All(letter => letter is >= 'а' and <= 'я' or >= 'А' and <= 'Я' or 'ё' or 'Ё')) &&
            words.Distinct(StringComparer.OrdinalIgnoreCase).Count(RussianWords.Contains) >= 2)
            return (true, "ru");

        if (samples.Any(IsCyrillic) && samples.Any(char.IsAsciiLetter))
        {
            // Leave mixed-language chat to the model unless the Latin prefix looks like a player name.
            var nameLength = words.TakeWhile(word => char.IsAsciiLetterUpper(word[0]) && word.All(char.IsAsciiLetter)).Count();
            if (nameLength is 0 or > 2 || !words.Skip(nameLength).All(word => word.All(IsCyrillic)) ||
                WindowsLanguageDetection.Detect(string.Join(' ', words[..nameLength])) is not null)
                return default;
            samples = string.Join(' ', words[nameLength..]).Normalize();
        }

        // Short Polish chat containing ł can be misclassified as English by Windows.
        var sourceTag = !samples.Any(IsCyrillic) && samples.Any(letter => letter is 'ł' or 'Ł')
            ? "pl" : WindowsLanguageDetection.Detect(samples);
        sourceTag = LanguageTags.Values.FirstOrDefault(tag => tag.Equals(sourceTag, StringComparison.OrdinalIgnoreCase) ||
            sourceTag?.StartsWith(tag + "-", StringComparison.OrdinalIgnoreCase) == true);
        var sameLanguage = targetTag is not null && targetTag.Equals(sourceTag, StringComparison.OrdinalIgnoreCase);
        return (sameLanguage, sourceTag);
    }

    internal static string? TagFor(string language) => LanguageTags.GetValueOrDefault(language);

    private static bool IsCyrillic(char letter) => letter is >= '\u0400' and <= '\u052f';

    [GeneratedRegex(@"\p{L}[\p{L}\p{M}]*")]
    private static partial Regex WordPattern();

    [GeneratedRegex(@"^[xX][dD]+$")]
    private static partial Regex Laughter();
}

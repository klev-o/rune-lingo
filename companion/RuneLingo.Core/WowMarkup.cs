using System.Text.RegularExpressions;

namespace RuneLingo.Core;

internal sealed partial class WowMarkup
{
    private readonly List<string> tokens = [];
    private readonly string prefix;

    public WowMarkup(string original)
    {
        prefix = "RLTERM";
        while (original.Contains(prefix, StringComparison.Ordinal))
            prefix += "X";

        Text = MarkupPattern().Replace(original, match =>
        {
            var token = Marker(tokens.Count);
            tokens.Add(match.Value);
            return token;
        });
    }

    public string Text { get; }

    public string Restore(string translation)
    {
        if (MarkupPattern().IsMatch(translation))
            throw new InvalidDataException("The translation introduced game formatting.");

        var seen = 0;
        var result = Regex.Replace(translation, $@"{prefix}(\d+)END", match =>
        {
            if (seen >= tokens.Count || match.Value != Marker(seen))
                throw new InvalidDataException("The model changed the order of game formatting.");
            return tokens[seen++];
        });

        if (seen != tokens.Count)
            throw new InvalidDataException("The model omitted game formatting.");

        return result;
    }

    private string Marker(int index) => $"{prefix}{index}END";

    [GeneratedRegex(@"\|H[^|\r\n]+\|h.*?\|h|\|T[^|\r\n]+\|t|\|A[^|\r\n]+\|a|\|c[0-9a-fA-F]{8}|\|r|\|\||\{(?:rt[1-8]|skull|cross|square|moon|triangle|diamond|circle|star)\}|https?://[^\s|]+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MarkupPattern();
}

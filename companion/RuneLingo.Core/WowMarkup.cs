using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RuneLingo.Core;

public sealed partial class WowMarkup
{
    private readonly List<string> tokens = [];
    private readonly string prefix;
    private readonly string original;

    public WowMarkup(string original)
    {
        this.original = original;
        prefix = "RLTERM";
        while (original.Contains(prefix, StringComparison.Ordinal))
            prefix += "X";

        Text = MarkupPattern().Replace(original, match =>
        {
            var token = Marker(tokens.Count);
            tokens.Add(match.Value);
            HasQuestReference |= match.Groups["questText"].Success ||
                match.Groups["destination"].Value.StartsWith("quest:", StringComparison.OrdinalIgnoreCase);
            return token;
        });
    }

    public string Text { get; }
    internal bool HasQuestReference { get; private set; }

    internal async Task<string> TranslateTextAsync(Func<string, Task<string>> translate)
    {
        if (tokens.Count == 0)
            return Restore(await translate(Text).ConfigureAwait(false));

        var parts = new List<(string Value, bool Translate)>();
        var cursor = 0;
        foreach (Match match in MarkupPattern().Matches(original))
        {
            AddText(original[cursor..match.Index]);
            parts.Add((match.Value, false));
            cursor = match.Index + match.Length;
        }
        AddText(original[cursor..]);

        var partCount = parts.Count(part => part.Translate);
        if (partCount > 1 || HasQuestReference && partCount == 1)
        {
            try
            {
                return Restore(await translate(Text).ConfigureAwait(false));
            }
            catch (GameMarkupException) when (partCount <= 3)
            {
                // Retry only ordinary text so the model cannot alter or drop game links.
            }
        }

        var result = new StringBuilder(original.Length);
        foreach (var part in parts)
        {
            if (!part.Translate)
            {
                result.Append(part.Value);
                continue;
            }
            var text = part.Value.Trim();
            var start = part.Value.IndexOf(text, StringComparison.Ordinal);
            var plain = new WowMarkup(text);
            result.Append(part.Value, 0, start);
            result.Append(plain.Restore(await translate(plain.Text).ConfigureAwait(false)));
            result.Append(part.Value, start + text.Length, part.Value.Length - start - text.Length);
        }
        return result.ToString();

        void AddText(string text)
        {
            if (text.Length > 0)
                parts.Add((text, text.EnumerateRunes().Any(Rune.IsLetter)));
        }
    }

    public static string ToDisplayText(string text) => MarkupPattern().Replace(text, DisplayToken);

    internal static string WithoutFormatting(string text) => MarkupPattern().Replace(text, " ");

    public static WowChatDisplay Describe(string text)
    {
        var matches = MarkupPattern().Matches(text);
        if (matches.Count == 0)
            return new WowChatDisplay(text, []);

        var rendered = new StringBuilder(text.Length);
        var links = new List<WowChatLink>();
        var cursor = 0;
        foreach (Match match in matches)
        {
            rendered.Append(text, cursor, match.Index - cursor);
            var label = DisplayToken(match);
            if (label.Length > 0 && match.Groups["destination"].Success &&
                WowheadAddress(match.Groups["destination"].ValueSpan) is { } address)
                links.Add(new WowChatLink(rendered.Length, label.Length, address));
            rendered.Append(label);
            cursor = match.Index + match.Length;
        }
        rendered.Append(text, cursor, text.Length - cursor);
        return new WowChatDisplay(rendered.ToString(), links);
    }

    public static string ToExportText(string text)
    {
        var display = Describe(text);
        if (display.Links.Count == 0)
            return display.Text;
        var exported = new StringBuilder(display.Text);
        for (var index = display.Links.Count - 1; index >= 0; index--)
        {
            var link = display.Links[index];
            exported.Insert(link.Start + link.Length, $" ({link.Address.AbsoluteUri})");
        }
        return exported.ToString();
    }

    private static string DisplayToken(Match match)
    {
        if (match.Groups["label"].Success)
            return ToDisplayText(match.Groups["label"].Value);
        if (match.Value == "||")
            return "|";
        return match.Groups["plain"].Success ? match.Value : "";
    }

    private static Uri? WowheadAddress(ReadOnlySpan<char> destination)
    {
        var separator = destination.IndexOf(':');
        if (separator < 0)
            return null;
        var kind = destination[..separator];
        var route = kind.Equals("item", StringComparison.OrdinalIgnoreCase) ? "item"
            : kind.Equals("spell", StringComparison.OrdinalIgnoreCase) ? "spell" : null;
        if (route is null)
            return null;

        var idText = destination[(separator + 1)..];
        var suffix = idText.IndexOf(':');
        if (suffix >= 0)
            idText = idText[..suffix];
        if (idText.IsEmpty || idText.ContainsAnyExceptInRange('0', '9') ||
            !uint.TryParse(idText, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id == 0)
            return null;
        return new Uri($"https://www.wowhead.com/forever/ru/{route}={id.ToString(CultureInfo.InvariantCulture)}");
    }

    public string Restore(string translation)
    {
        if (MarkupPattern().IsMatch(translation))
            throw new GameMarkupException("The translation introduced game formatting.");

        var seen = 0;
        var result = Regex.Replace(translation, $@"{prefix}(\d+)END", match =>
        {
            if (seen >= tokens.Count || match.Value != Marker(seen))
                throw new GameMarkupException("The model changed the order of game formatting.");
            return tokens[seen++];
        });

        if (seen != tokens.Count)
            throw new GameMarkupException("The model omitted game formatting.");

        return result;
    }

    private string Marker(int index) => $"{prefix}{index}END";

    private const string Color = @"\|c(?:[0-9a-f]{8}|n[a-z0-9_]+:)";

    [GeneratedRegex(@"\|\|
        | (?:" + Color + @")? \|H(?<destination>[^|\r\n]+)\|h(?<label>[^\r\n]*?)\|h(?:\|r)?
        | \|T[^|\r\n]+\|t
        | \|A[^|\r\n]+\|a
        | " + Color + @"
        | \|r
        | (?<plain>(?<questText>\[\[\d{1,3}\][^\[\]\r\n|]{1,160}\(\d{1,10}\)[ \t]*\]))
        | (?:
            (?<=\b(?:гильдия|гільдія|guild|gilde|guilde|hermandad|gildia)[ \t]+) " + QuotedName + @"
          | " + QuotedName + @" (?=[ \t]+(?:вед(?:[её]т|ут)[ \t]+набор|набира(?:ет|ют)[ \t]+игроков|is[ \t]+recruiting)\b)
          )
        | (?<plain>\{(?:rt[1-8]|skull|cross|square|moon|triangle|diamond|circle|star)\}|https?://[^\s|]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex MarkupPattern();

    private const string QuotedName = @"(?<plain>""[^""\r\n|]{1,100}""|«[^»\r\n|]{1,100}»|“[^”\r\n|]{1,100}”)";
}

public sealed record WowChatDisplay(string Text, IReadOnlyList<WowChatLink> Links);
public sealed record WowChatLink(int Start, int Length, Uri Address);
public sealed class GameMarkupException(string message) : IOException(message);

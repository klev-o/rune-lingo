using System.Text;
using System.Text.RegularExpressions;

namespace RuneLingo.Core;

public sealed record GlossaryForm(string Translation, string[] Aliases);
public sealed record GlossaryEntry(string Id, bool ExactInSentences, Dictionary<string, GlossaryForm> Forms);

public sealed class WowGlossary
{
    public static WowGlossary Default { get; } = new(LoadBuiltIn());

    private readonly Dictionary<string, (GlossaryEntry Entry, string Tag)[]> index;
    private readonly Regex pattern;

    public IReadOnlyList<GlossaryEntry> Entries { get; }
    public int Revision { get; }

    public WowGlossary(IEnumerable<GlossaryEntry> entries, int revision = 0)
    {
        Entries = entries.ToArray();
        Revision = revision;
        index = Entries.SelectMany(entry => entry.Forms.SelectMany(form =>
                SearchForms(form.Value).Select(alias => (Alias: Normalize(alias), Entry: entry, Tag: form.Key))))
            .GroupBy(item => item.Alias, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Select(item => (item.Entry, item.Tag)).ToArray(),
                StringComparer.OrdinalIgnoreCase);
        var alternatives = index.Keys.OrderByDescending(alias => alias.Length).Select(alias =>
        {
            var escaped = string.Join(@"[^\S\r\n]+", alias.Split(' ').Select(Regex.Escape)).Replace("'", "['’]");
            const string word = @"[\p{L}\p{M}\p{N}_]";
            var start = IsCjk(alias[0]) ? "" : $"(?<!{word})";
            var end = IsCjk(alias[^1]) ? "" : $"(?!{word})";
            return start + escaped + end;
        });
        pattern = new Regex(index.Count == 0 ? "(?!)" : string.Join('|', alternatives),
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    }

    public static IEnumerable<string> SearchForms(GlossaryForm form) =>
        form.Aliases.Prepend(form.Translation).Where(value => !string.IsNullOrWhiteSpace(value));

    public static string Normalize(string value) =>
        string.Join(' ', value.Replace('’', '\'').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static bool IsValidText(string value) =>
        value.Length is > 0 and <= 100 && value.Any(char.IsLetterOrDigit) &&
        !value.Any(character => char.IsControl(character) || character == '|');

    internal GlossaryMatch[] Find(string source, string language, string? sourceTag)
    {
        var target = ChatLanguage.TagFor(language);
        if (target is null)
            return [];

        var matches = new List<GlossaryMatch>();
        foreach (Match match in pattern.Matches(source))
        {
            if (!index.TryGetValue(Normalize(match.Value), out var candidates))
                continue;
            var hinted = candidates.Where(candidate => candidate.Tag == sourceTag ||
                sourceTag?.StartsWith(candidate.Tag + "-", StringComparison.OrdinalIgnoreCase) == true).ToArray();
            var relevant = hinted.Length == 0 ? candidates : hinted;
            var entry = relevant[0].Entry;
            if (relevant.Any(candidate => candidate.Entry.Id != entry.Id) || !entry.Forms.TryGetValue(target, out var output))
                continue;

            var alreadyNative = candidates.Any(candidate => candidate.Entry.Id == entry.Id && candidate.Tag == target);
            if (alreadyNative)
            {
                matches.Add(new GlossaryMatch(match.Index, match.Value, match.Value, false));
                continue;
            }
            if (string.IsNullOrEmpty(output.Translation))
                continue;
            var separate = (match.Index == 0 || !char.IsLetterOrDigit(source[match.Index - 1])) &&
                (match.Index + match.Length == source.Length || !char.IsLetterOrDigit(source[match.Index + match.Length]));
            matches.Add(new GlossaryMatch(match.Index, match.Value, output.Translation, entry.ExactInSentences && separate));
        }
        return matches.ToArray();
    }

    internal static string Replace(string text, IEnumerable<GlossaryMatch> matches, Func<GlossaryMatch, string> replace)
    {
        var result = new StringBuilder(text.Length);
        var cursor = 0;
        foreach (var match in matches)
        {
            result.Append(text, cursor, match.Index - cursor);
            result.Append(replace(match));
            cursor = match.Index + match.Text.Length;
        }
        return result.Append(text, cursor, text.Length - cursor).ToString();
    }

    internal static bool IsTermOnly(string source, GlossaryMatch[] matches)
    {
        if (matches.Length != 1)
            return false;
        var match = matches[0];
        return IsPadding(source.AsSpan(0, match.Index)) && IsPadding(source.AsSpan(match.Index + match.Text.Length));
    }

    private static bool IsPadding(ReadOnlySpan<char> text)
    {
        foreach (var character in text)
            if (!char.IsWhiteSpace(character) && !"!?.,:;…¡¿".Contains(character))
                return false;
        return true;
    }

    private static bool IsCjk(char character) =>
        character is >= '\u3040' and <= '\u30ff' or >= '\u3400' and <= '\u9fff';

    private static IEnumerable<GlossaryEntry> LoadBuiltIn()
    {
        using var stream = typeof(WowGlossary).Assembly.GetManifestResourceStream("RuneLingo.Core.Resources.WowGlossary.txt")!;
        using var reader = new StreamReader(stream);
        var tags = reader.ReadLine()!.Split('|')[1..];
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            var columns = line.Split('|');
            var forms = new Dictionary<string, GlossaryForm>(StringComparer.Ordinal);
            for (var index = 0; index < tags.Length; index++)
            {
                var cell = columns[index + 1].Split(';');
                if (!string.IsNullOrEmpty(cell[0]))
                    forms.Add(tags[index], new GlossaryForm(cell[0], cell[1..]));
            }
            yield return new GlossaryEntry(columns[0].TrimEnd('!'), columns[0].EndsWith('!'), forms);
        }
    }
}

internal sealed record GlossaryMatch(int Index, string Text, string Translation, bool Exact);

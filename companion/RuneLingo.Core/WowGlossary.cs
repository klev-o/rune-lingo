using System.Globalization;
using System.Text;

namespace RuneLingo.Core;

public sealed record GlossaryForm(string Translation, string[] Aliases);
public sealed record GlossaryEntry(string Id, bool ExactInSentences, Dictionary<string, GlossaryForm> Forms)
{
    public GlossaryGuard[] Guards { get; init; } = [];
    public GlossaryUsage[] Usage { get; init; } = [];
}

public sealed class WowGlossary
{
    public static WowGlossary Default { get; } = FromPacks([], [], 0);
    public static IReadOnlyDictionary<string, GlossaryEntry> LegacyEntries { get; } =
        LoadLegacy().ToDictionary(entry => entry.Id, StringComparer.Ordinal);

    private readonly AliasNode index = new();
    private readonly Dictionary<(string Language, string Form), GlossaryAmbiguity> ambiguities = [];
    private readonly ILookup<string, GlossaryScenario> scenarios;
    private readonly ILookup<string, GlossaryParallelExample> parallel;
    private readonly IReadOnlyDictionary<string, GlossaryEntry> byId;

    public IReadOnlyList<GlossaryEntry> Entries { get; }
    public int Revision { get; }

    public WowGlossary(IEnumerable<GlossaryEntry> entries, int revision = 0) : this(entries, revision, [], []) { }

    private WowGlossary(IEnumerable<GlossaryEntry> entries, int revision, GlossaryPack[] packs,
        Dictionary<(string Id, string Tag), int> priority)
    {
        Entries = entries.ToArray();
        byId = Entries.ToDictionary(entry => entry.Id, StringComparer.Ordinal);
        Revision = revision;
        var candidates = Entries.SelectMany(entry => entry.Forms.SelectMany(form =>
                SearchForms(form.Value).Select(alias => new Candidate(entry, form.Key, Normalize(alias),
                    priority.GetValueOrDefault((entry.Id, form.Key))))))
            .GroupBy(item => item.Form, StringComparer.OrdinalIgnoreCase);
        foreach (var group in candidates)
        {
            var node = index;
            foreach (var character in group.Key)
                node = node.Add(CanonicalCharacter(character));
            node.Candidates = group.DistinctBy(item => (item.Entry.Id, item.Tag)).ToArray();
        }
        foreach (var ambiguity in packs.SelectMany(pack => pack.Ambiguities ?? []))
            ambiguities[(ambiguity.Language, Normalize(ambiguity.Form).ToUpperInvariant())] = ambiguity;
        scenarios = packs.SelectMany(pack => pack.Scenarios ?? []).GroupBy(item => item.Id).Select(group => group.Last())
            .SelectMany(item => item.AnyOf.SelectMany(group => group).Distinct().Select(id => (id, item)))
            .ToLookup(pair => pair.id, pair => pair.item);
        parallel = packs.SelectMany(pack => pack.ParallelExamples ?? []).GroupBy(item => item.Id).Select(group => group.Last())
            .SelectMany(item => item.EntryIds.Distinct().Select(id => (id, item)))
            .ToLookup(pair => pair.id, pair => pair.item);
    }

    public static WowGlossary FromPacks(IEnumerable<GlossaryPack> imported, IEnumerable<GlossaryOverride> personal, int revision)
    {
        var builtIn = GlossaryPack.BuiltIn;
        var packs = imported.Where(pack => pack.PackId != builtIn.PackId || pack.Version > builtIn.Version)
            .Prepend(builtIn).ToArray();
        var entries = new Dictionary<string, GlossaryEntry>(StringComparer.Ordinal);
        var priority = new Dictionary<(string, string), int>();
        for (var index = 0; index < packs.Length; index++)
        {
            foreach (var item in packs[index].Entries)
            {
                var previous = entries.GetValueOrDefault(item.Id);
                var forms = new Dictionary<string, GlossaryForm>(previous?.Forms ?? [], StringComparer.Ordinal);
                foreach (var (language, form) in item.Forms)
                {
                    forms[language] = new GlossaryForm(form.Preferred, form.Aliases ?? []);
                    priority[(item.Id, language)] = index;
                }
                entries[item.Id] = new GlossaryEntry(item.Id, item.MatchMode == "exact", forms)
                {
                    Guards = MergeGuards(previous?.Guards ?? [], item.Guards ?? [], forms),
                    Usage = MergeUsage(previous?.Usage ?? [], item.Usage ?? [])
                };
            }
        }
        foreach (var item in personal)
        {
            var previous = entries.GetValueOrDefault(item.Id);
            var forms = new Dictionary<string, GlossaryForm>(previous?.Forms ?? [], StringComparer.Ordinal);
            foreach (var (language, form) in item.Forms)
            {
                if (form is null)
                    forms.Remove(language);
                else
                {
                    forms[language] = form;
                    priority[(item.Id, language)] = packs.Length;
                }
            }
            if (forms.Count == 0)
                entries.Remove(item.Id);
            else
                entries[item.Id] = new GlossaryEntry(item.Id, item.Exact ?? previous?.ExactInSentences ?? false, forms)
                {
                    Guards = MergeGuards(previous?.Guards ?? [], [], forms),
                    Usage = MergeUsage(previous?.Usage ?? [], item.Usage ?? [])
                };
        }
        return new WowGlossary(entries.Values, revision, packs, priority);
    }

    public static bool SameForm(GlossaryForm? first, GlossaryForm? second) =>
        first is null ? second is null : second is not null && first.Translation == second.Translation &&
            first.Aliases.SequenceEqual(second.Aliases, StringComparer.Ordinal);

    private static GlossaryUsage[] MergeUsage(GlossaryUsage[] previous, GlossaryUsage[] added) =>
        previous.Concat(added).GroupBy(usage => (usage.From, usage.To)).Select(group => group.Last()).ToArray();

    private static GlossaryGuard[] MergeGuards(GlossaryGuard[] previous, GlossaryGuard[] added,
        Dictionary<string, GlossaryForm> forms)
    {
        var replaced = added.SelectMany(guard => guard.Forms.Select(form => (guard.Language, Form: Normalize(form).ToUpperInvariant())))
            .ToHashSet();
        var inherited = previous.Select(guard => guard with
        {
            Forms = guard.Forms.Where(form => !replaced.Contains((guard.Language, Normalize(form).ToUpperInvariant()))).ToArray()
        });
        return inherited.Concat(added).Where(guard => forms.ContainsKey(guard.Language))
            .Select(guard => guard with
            {
                Forms = guard.Forms.Intersect(SearchForms(forms[guard.Language]), StringComparer.OrdinalIgnoreCase).ToArray()
            }).Where(guard => guard.Forms.Length > 0).ToArray();
    }

    public static IEnumerable<string> SearchForms(GlossaryForm form) =>
        form.Aliases.Prepend(form.Translation).Where(value => !string.IsNullOrWhiteSpace(value));

    public static string Normalize(string value) =>
        string.Join(' ', value.Replace('’', '\'').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static bool IsValidText(string value) => GlossaryPack.ValidTerm(value);

    internal GlossaryMatch[] Find(string source, string language, string? sourceTag) =>
        Analyze(source, language, sourceTag).Terms;

    internal GlossaryAnalysis Analyze(string source, string language, string? sourceTag)
    {
        var target = ChatLanguage.TagFor(language);
        if (target is null)
            return new([], [], [], new HashSet<string>());
        var hits = new List<Hit>();
        foreach (var (position, text, candidates) in MatchAliases(source))
        {
            var hinted = candidates.Where(candidate => IsLanguage(candidate.Tag, sourceTag)).ToArray();
            var relevant = hinted.Length == 0 ? candidates : hinted;
            var key = candidates[0].Form.ToUpperInvariant();
            var ambiguity = relevant.Select(candidate => ambiguities.GetValueOrDefault((candidate.Tag, key)))
                .FirstOrDefault(item => item is not null);
            // Explicit meanings are resolved using context. Otherwise a higher-priority source may override a spelling.
            if (ambiguity is null)
            {
                var priority = relevant.Max(item => item.Priority);
                relevant = relevant.Where(candidate => candidate.Priority == priority).ToArray();
            }
            hits.Add(new Hit(position, text, relevant, candidates, ambiguity));
        }

        var facts = new HashSet<string>(StringComparer.Ordinal);
        bool changed;
        do
        {
            changed = false;
            foreach (var hit in hits)
                if (hit.Ambiguity is null && hit.Candidates.Select(candidate => candidate.Entry.Id).Distinct().Count() == 1 &&
                    hit.Candidates.Any(candidate => candidate.Eligible(facts)))
                    changed |= facts.Add(hit.Candidates[0].Entry.Id);
        } while (changed);

        var matches = new List<GlossaryMatch>();
        var contextual = new List<Candidate>();
        foreach (var hit in hits)
        {
            var eligible = hit.Candidates.Where(candidate => candidate.Eligible(facts, hit.Ambiguity is not null))
                .DistinctBy(candidate => candidate.Entry.Id).ToArray();
            if (eligible.Length != 1)
            {
                if (hit.Ambiguity?.WhenUnclear == "preserve")
                    matches.Add(new GlossaryMatch(hit.Index, hit.Text, hit.Text, true, true));
                continue;
            }
            var chosen = eligible[0];
            contextual.Add(chosen);
            if (!chosen.Entry.Forms.TryGetValue(target, out var output) || string.IsNullOrEmpty(output.Translation))
                continue;
            var alreadyNative = hit.AllCandidates.Any(candidate => candidate.Entry.Id == chosen.Entry.Id && candidate.Tag == target);
            var end = hit.Index + hit.Text.Length;
            var separate = (hit.Index == 0 || !char.IsLetterOrDigit(source[hit.Index - 1])) &&
                (end == source.Length || !char.IsLetterOrDigit(source[end]));
            // Inside a sentence a trade verb needs the model's tense and word order.
            var inlineTrade = chosen.Entry.Id is "wtb" or "wts" or "wtt" && !IsPadding(source.AsSpan(0, hit.Index));
            var importance = hit.Ambiguity is not null || inlineTrade || chosen.MatchingGuards().Any() ? 3 : hit.Text.Any(char.IsWhiteSpace) ? 2 :
                hit.Text.Any(char.IsUpper) && !hit.Text.Any(char.IsLower) ? 1 : 0;
            matches.Add(new GlossaryMatch(hit.Index, hit.Text, alreadyNative ? hit.Text : output.Translation,
                !alreadyNative && chosen.Entry.ExactInSentences && separate && !inlineTrade, Importance: importance,
                OutputAliases: output.Aliases, EntryId: chosen.Entry.Id));
        }
        var terms = new List<GlossaryMatch>();
        var next = 0;
        foreach (var match in matches.OrderBy(match => match.Index).ThenByDescending(match => match.Text.Length))
        {
            if (match.Index < next)
                continue;
            terms.Add(match);
            next = match.Index + match.Text.Length;
        }
        var sourceLanguage = GlossaryPack.Languages.FirstOrDefault(tag => IsLanguage(tag, sourceTag));
        if (sourceLanguage is null)
        {
            var possible = contextual.Select(candidate => candidate.Tag).Where(tag => tag != target).Distinct().Take(2).ToArray();
            if (possible.Length == 1)
                sourceLanguage = possible[0];
        }
        var ids = contextual.Select(candidate => candidate.Entry.Id).ToHashSet(StringComparer.Ordinal);
        if (sourceLanguage is null || sourceLanguage == target)
            return new(terms.ToArray(), [], [], ids);
        var matchingScenarios = ids.SelectMany(id => scenarios[id]).DistinctBy(scenario => scenario.Id)
            .Where(scenario => scenario.AnyOf.Any(group => group.All(ids.Contains))).ToArray();
        var selectedUsage = matchingScenarios.SelectMany(scenario => scenario.Usage)
            .Concat(matchingScenarios.SelectMany(scenario => scenario.ExampleEntryIds).Concat(ids).Distinct()
                .Where(byId.ContainsKey).SelectMany(id => byId[id].Usage))
            .Where(usage => usage.From == sourceLanguage && usage.To == target)
            .ToArray();
        var notes = selectedUsage.Select(usage => usage.Note).OfType<string>().Distinct().Take(2).ToArray();
        var examples = terms.Any(term => term.Preserve) ? [] : selectedUsage.SelectMany(usage => usage.Examples ?? [])
            .Concat(ids.SelectMany(id => parallel[id]).DistinctBy(example => example.Id)
                .Where(example => example.Texts.ContainsKey(sourceLanguage) && example.Texts.ContainsKey(target))
                .Select(example => new GlossaryExample(example.Texts[sourceLanguage], example.Texts[target])))
            .Where(example => !Normalize(example.Source).Equals(Normalize(source), StringComparison.OrdinalIgnoreCase))
            .DistinctBy(example => example.Source, StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
        return new(terms.ToArray(), notes, examples, ids);
    }

    private IEnumerable<(int Index, string Text, Candidate[] Candidates)> MatchAliases(string source)
    {
        for (var start = 0; start < source.Length; start++)
        {
            if (start > 0 && !IsCjk(source[start]) && IsWordCharacter(source[start - 1]))
                continue;
            var node = index;
            for (var end = start; end < source.Length;)
            {
                var character = source[end++];
                if (character is '\r' or '\n')
                    break;
                if (char.IsWhiteSpace(character))
                {
                    character = ' ';
                    while (end < source.Length && source[end] is not ('\r' or '\n') && char.IsWhiteSpace(source[end]))
                        end++;
                }
                if (!node.TryGet(CanonicalCharacter(character), out var next))
                    break;
                node = next;
                if (node.Candidates is { } candidates &&
                    (IsCjk(character) || end == source.Length || !IsWordCharacter(source[end])))
                    yield return (start, source[start..end], candidates);
            }
        }
    }

    private static char CanonicalCharacter(char character) => character == '’' ? '\'' : char.ToUpperInvariant(character);

    private static bool IsWordCharacter(char character) => char.IsLetterOrDigit(character) || character == '_' ||
        char.GetUnicodeCategory(character) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or
            UnicodeCategory.EnclosingMark or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber;

    private static bool IsLanguage(string tag, string? detected) =>
        tag.Equals(detected, StringComparison.OrdinalIgnoreCase) ||
        detected?.StartsWith(tag + "-", StringComparison.OrdinalIgnoreCase) == true;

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

    private static IEnumerable<GlossaryEntry> LoadLegacy()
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

    private sealed record Hit(int Index, string Text, Candidate[] Candidates, Candidate[] AllCandidates,
        GlossaryAmbiguity? Ambiguity);

    private sealed class AliasNode
    {
        private Dictionary<char, AliasNode>? children;
        public Candidate[]? Candidates { get; set; }

        public AliasNode Add(char character)
        {
            children ??= new();
            if (!children.TryGetValue(character, out var child))
            {
                child = new AliasNode();
                children.Add(character, child);
            }
            return child;
        }

        public bool TryGet(char character, out AliasNode child)
        {
            if (children is not null && children.TryGetValue(character, out var value))
            {
                child = value;
                return true;
            }
            child = null!;
            return false;
        }
    }

    private sealed record Candidate(GlossaryEntry Entry, string Tag, string Form, int Priority)
    {
        public IEnumerable<GlossaryGuard> MatchingGuards() => Entry.Guards.Where(guard => guard.Language == Tag &&
            guard.Forms.Any(form => Normalize(form).Equals(Form, StringComparison.OrdinalIgnoreCase)));

        public bool Eligible(HashSet<string> facts, bool requireGuard = false)
        {
            var applicable = MatchingGuards().ToArray();
            return applicable.Length == 0 ? !requireGuard :
                applicable.Any(guard => guard.RequiresAny.Any(facts.Contains));
        }
    }
}

internal sealed record GlossaryMatch(int Index, string Text, string Translation, bool Exact, bool Preserve = false,
    int Importance = 0, string[]? OutputAliases = null, string? EntryId = null);
internal sealed record GlossaryAnalysis(GlossaryMatch[] Terms, string[] Notes, GlossaryExample[] Examples, IReadOnlySet<string> RecognizedIds);

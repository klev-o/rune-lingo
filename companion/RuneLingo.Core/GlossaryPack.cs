using System.Text.Json;
using System.Text.RegularExpressions;

namespace RuneLingo.Core;

public sealed record GlossaryExample(string Source, string Translation);
public sealed record GlossaryUsage(string From, string To, string? Note, GlossaryExample[]? Examples);
public sealed record GlossaryGuard(string Language, string[] Forms, string[] RequiresAny);
public sealed record GlossaryScenario(string Id, string[][] AnyOf, GlossaryUsage[] Usage, string[] ExampleEntryIds);
public sealed record GlossaryParallelExample(string Id, string[] EntryIds, Dictionary<string, string> Texts);
public sealed record GlossaryAmbiguity(string Language, string Form, string[] Candidates, string WhenUnclear);
public sealed record GlossaryPackForm(string Preferred, string[]? Aliases);
public sealed record GlossaryPackEntry(string Id, string MatchMode, Dictionary<string, GlossaryPackForm> Forms,
    GlossaryGuard[]? Guards = null, GlossaryUsage[]? Usage = null);

public sealed record GlossaryPack(int SchemaVersion, string PackId, int Version, string Game, string Title,
    GlossaryPackEntry[] Entries, GlossaryScenario[]? Scenarios = null, GlossaryParallelExample[]? ParallelExamples = null,
    GlossaryAmbiguity[]? Ambiguities = null)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 24,
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All)
    };
    private static readonly Regex Identifier = new(@"\A[a-z0-9][a-z0-9.-]{0,79}\z", RegexOptions.CultureInvariant);
    internal static readonly HashSet<string> Languages =
        TranslationLanguages.All.Select(language => TranslationLanguages.TagFor(language.Name)!).ToHashSet(StringComparer.Ordinal);
    public const int MaxFileBytes = 8 * 1024 * 1024;
    internal const int MaxPacks = 8;
    public const string BackupKind = "runelingo-glossary-backup";

    public static GlossaryPack BuiltIn { get; } = LoadBuiltIn();

    public static async Task<GlossaryDocument> ReadAsync(string path)
    {
        await using var stream = File.OpenRead(path);
        if (stream.Length is <= 0 or > MaxFileBytes)
            throw new InvalidDataException("Glossary file size is outside the supported range.");
        var buffer = new byte[(int)stream.Length];
        await stream.ReadExactlyAsync(buffer);
        if (stream.ReadByte() != -1)
            throw new InvalidDataException("Glossary file changed while it was being read.");
        return Parse(buffer);
    }

    public static GlossaryDocument Parse(ReadOnlyMemory<byte> utf8)
    {
        if (utf8.Length is <= 0 or > MaxFileBytes)
            throw new InvalidDataException("Glossary file size is outside the supported range.");
        if (utf8.Span.StartsWith(new byte[] { 0xef, 0xbb, 0xbf }))
            utf8 = utf8[3..];
        using var document = JsonDocument.Parse(utf8, new JsonDocumentOptions { MaxDepth = 24 });
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Expected a glossary JSON object.");
        ValidateKeys(document.RootElement);
        if (document.RootElement.TryGetProperty("kind", out var kind))
        {
            if (kind.ValueKind != JsonValueKind.String || kind.GetString() != BackupKind)
                throw new InvalidDataException("Unknown glossary file type.");
            var backup = document.RootElement.Deserialize<GlossaryBackup>(Json)
                ?? throw new InvalidDataException("Missing glossary backup.");
            backup.Validate();
            return new(null, backup);
        }
        var pack = document.RootElement.Deserialize<GlossaryPack>(Json)
            ?? throw new InvalidDataException("Missing glossary pack.");
        pack.Validate();
        return new(pack, null);
    }

    public static byte[] Serialize(GlossaryPack pack) => JsonSerializer.SerializeToUtf8Bytes(pack, Json);
    public static byte[] Serialize(GlossaryBackup backup) => JsonSerializer.SerializeToUtf8Bytes(backup, Json);

    public void Validate()
    {
        if (SchemaVersion != 1 || Version < 1 || Game != "wow-forever" || !ValidId(PackId) ||
            !ValidReferenceText(Title, 120) || Entries is not { Length: > 0 and <= 4000 } ||
            Scenarios is { Length: > 300 } || ParallelExamples is { Length: > 300 } || Ambiguities is { Length: > 1000 })
            throw new InvalidDataException("Unsupported or invalid glossary pack.");
        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        var aliasCount = 0;
        foreach (var entry in Entries)
        {
            if (entry is null || !ValidId(entry.Id) || !identifiers.Add(entry.Id) ||
                entry.MatchMode is not ("hint" or "exact") || entry.Forms is not { Count: > 0 } ||
                entry.Guards is { Length: > 36 })
                throw new InvalidDataException("Invalid or duplicate glossary entry.");
            foreach (var (language, form) in entry.Forms)
            {
                if (!Languages.Contains(language) || form is null ||
                    !ValidForm(form.Preferred, form.Aliases ?? []) || form.Aliases is { Length: > 100 })
                    throw new InvalidDataException($"Invalid glossary forms in {entry.Id}.");
                aliasCount += 1 + (form.Aliases?.Length ?? 0);
            }
            foreach (var guard in entry.Guards ?? [])
            {
                if (guard is null || guard.Language is null || !entry.Forms.TryGetValue(guard.Language, out var form) ||
                    guard.Forms is not { Length: > 0 and <= 100 } || guard.Forms.Any(term =>
                        !ValidTerm(term) || !(form.Aliases ?? []).Prepend(form.Preferred).Contains(term, StringComparer.OrdinalIgnoreCase)) ||
                    !ValidIds(guard.RequiresAny) || guard.RequiresAny.Contains(entry.Id))
                    throw new InvalidDataException($"Invalid glossary context rule in {entry.Id}.");
            }
            ValidateUsage(entry.Usage ?? []);
        }
        if (aliasCount > 30000)
            throw new InvalidDataException("The glossary pack contains too many forms.");
        foreach (var scenario in Scenarios ?? [])
        {
            if (scenario is null || !ValidId(scenario.Id) || scenario.AnyOf is not { Length: > 0 and <= 30 } ||
                scenario.AnyOf.Any(group => !ValidIds(group)) || !ValidIds(scenario.ExampleEntryIds) || scenario.Usage is null)
                throw new InvalidDataException("Invalid glossary scenario.");
            ValidateUsage(scenario.Usage);
        }
        foreach (var example in ParallelExamples ?? [])
            if (example is null || !ValidId(example.Id) || !ValidIds(example.EntryIds) || example.Texts is not { Count: >= 2 } ||
                example.Texts.Any(pair => !Languages.Contains(pair.Key) || !ValidReferenceText(pair.Value, 320)))
                throw new InvalidDataException("Invalid multilingual glossary example.");
        foreach (var ambiguity in Ambiguities ?? [])
            if (ambiguity is null || ambiguity.Language is null || !Languages.Contains(ambiguity.Language) ||
                !ValidTerm(ambiguity.Form) || !ValidIds(ambiguity.Candidates) || ambiguity.Candidates.Length < 2 ||
                ambiguity.WhenUnclear is not ("preserve" or "defer-to-model"))
                throw new InvalidDataException("Invalid ambiguous glossary term.");
    }

    internal static bool ValidId(string? value) => value is not null && Identifier.IsMatch(value);

    internal static bool ValidForm(string? preferred, string[]? aliases) =>
        preferred is not null && aliases is not null && (preferred.Length > 0 || aliases.Length > 0) &&
        (preferred.Length == 0 || ValidTerm(preferred)) && aliases.All(ValidTerm);

    internal static bool ValidTerm(string? value) => value is { Length: > 0 and <= 100 } &&
        value.Any(char.IsLetterOrDigit) && !value.Any(character => char.IsControl(character) || character == '|');
    private static bool ValidIds(string[]? values) => values is { Length: > 0 and <= 60 } && values.All(ValidId);
    private static bool ValidReferenceText(string? value, int limit) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= limit && !value.Any(char.IsControl);

    internal static void ValidateUsage(GlossaryUsage[] usages)
    {
        if (usages.Length > 132 || usages.Any(usage =>
                usage is null || usage.From is null || usage.To is null || !Languages.Contains(usage.From) ||
                !Languages.Contains(usage.To) || usage.From == usage.To ||
                usage.Note is not null && !ValidReferenceText(usage.Note, 500) ||
                usage.Examples is { Length: > 12 } || (usage.Examples ?? []).Any(example => example is null ||
                    !ValidReferenceText(example.Source, 320) || !ValidReferenceText(example.Translation, 320))))
            throw new InvalidDataException("Invalid glossary usage or example.");
    }

    private static void ValidateKeys(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in element.EnumerateObject())
            {
                if (!keys.Add(property.Name))
                    throw new InvalidDataException("Duplicate glossary JSON property.");
                ValidateKeys(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in element.EnumerateArray())
                ValidateKeys(child);
        }
    }

    private static GlossaryPack LoadBuiltIn()
    {
        using var stream = typeof(GlossaryPack).Assembly.GetManifestResourceStream("RuneLingo.Core.Resources.CommunityGlossary.json")!;
        using var data = new MemoryStream();
        stream.CopyTo(data);
        return Parse(data.ToArray()).Pack!;
    }
}

public sealed record GlossaryDocument(GlossaryPack? Pack, GlossaryBackup? Backup);

public sealed record GlossaryOverride(string Id, bool? Exact, Dictionary<string, GlossaryForm?> Forms, GlossaryUsage[]? Usage = null);

public sealed record GlossaryBackup(string Kind, int SchemaVersion, GlossaryPack[] Packs, GlossaryOverride[] Personal)
{
    public void Validate()
    {
        if (Kind != GlossaryPack.BackupKind || SchemaVersion != 1 || Packs is not { Length: <= GlossaryPack.MaxPacks } ||
            Personal is not { Length: <= 4000 })
            throw new InvalidDataException("Unsupported or invalid glossary backup.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pack in Packs)
        {
            if (pack is null || !ids.Add(pack.PackId))
                throw new InvalidDataException("Duplicate glossary package.");
            pack.Validate();
        }
        ids.Clear();
        foreach (var entry in Personal)
        {
            if (entry is null || !GlossaryPack.ValidId(entry.Id) || !ids.Add(entry.Id) || entry.Forms is null ||
                entry.Forms.Any(pair => !GlossaryPack.Languages.Contains(pair.Key) || pair.Value is not null &&
                    (pair.Value.Aliases is not { Length: <= 100 } || !GlossaryPack.ValidForm(pair.Value.Translation, pair.Value.Aliases))))
                throw new InvalidDataException("Invalid personal glossary entry.");
            GlossaryPack.ValidateUsage(entry.Usage ?? []);
        }
    }
}

namespace RuneLingo.Core;

public sealed record ChatMessage(string Channel, string Author, string Text, string LogTime)
{
    public DateTimeOffset? EmittedAt { get; init; }
    public bool IsRelayTest { get; init; }
    public int? AuthorRgb { get; init; }
    public int? MessageRgb { get; init; }

    public string AuthorPrefix => (LogTime.Length == 0 ? "" : $"{LogTime}  ") + $"[{Channel}] ";

    public override string ToString() => $"{AuthorPrefix}{Author}: {Text}";
}

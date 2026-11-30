namespace RuneLingo.Core;

public sealed record ChatMessage(string Channel, string Author, string Text, string LogTime)
{
    public override string ToString()
    {
        var line = $"[{Channel}] {Author}: {Text}";
        return LogTime.Length == 0 ? line : $"{LogTime}  {line}";
    }
}

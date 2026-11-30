using System.Text;

namespace RuneLingo.Core;

public interface IChatCapture
{
    Task<IReadOnlyList<ChatMessage>> ReadAsync(CancellationToken cancellationToken);
}

public sealed class ChatLogTail(string path) : IChatCapture
{
    private const int ReadLimit = 64 * 1024;
    private const int AnchorLimit = 128;
    private const int LineLimit = 16 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    private long position;
    private DateTime creationTime;
    private byte[] anchor = [];
    private byte[] partial = [];
    private bool droppingLine;
    private bool started;
    private bool missing;

    // One caller owns the tail. Commit the cursor only after the whole batch has been read.
    public async Task<IReadOnlyList<ChatMessage>> ReadAsync(CancellationToken cancellationToken)
    {
        FileStream file;
        try
        {
            file = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.Asynchronous);
        }
        catch (IOException exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            missing = started;
            throw;
        }

        await using (file)
        {
            var created = File.GetCreationTimeUtc(file.SafeFileHandle);
            if (!started)
            {
                var end = file.Length;
                var initialAnchor = await ReadRangeAsync(file, Math.Max(0, end - AnchorLimit), end, cancellationToken);
                creationTime = created;
                position = end;
                anchor = initialAnchor;
                droppingLine = anchor.Length > 0 && anchor[^1] != (byte)'\n';
                started = true;
                return [];
            }

            var replaced = missing || file.Length < position || created != creationTime;
            if (!replaced && anchor.Length > 0)
            {
                var currentAnchor = await ReadRangeAsync(file, position - anchor.Length, position, cancellationToken);
                replaced = !currentAnchor.AsSpan().SequenceEqual(anchor);
            }

            var start = replaced ? 0 : position;
            var endPosition = Math.Min(file.Length, start + ReadLimit);
            if (endPosition < start)
                throw new IOException("The log was truncated while it was being read.");

            var added = await ReadRangeAsync(file, start, endPosition, cancellationToken);
            var nextAnchor = await ReadRangeAsync(file, Math.Max(0, endPosition - AnchorLimit),
                endPosition, cancellationToken);
            var buffer = new List<byte>(replaced ? [] : partial);
            var discard = !replaced && droppingLine;
            var messages = new List<ChatMessage>();
            foreach (var value in added)
            {
                if (value == (byte)'\n')
                {
                    if (!discard)
                        ParseLine(buffer, messages);
                    buffer.Clear();
                    discard = false;
                }
                else if (!discard && buffer.Count < LineLimit)
                {
                    buffer.Add(value);
                }
                else
                {
                    buffer.Clear();
                    discard = true;
                }
            }

            position = endPosition;
            creationTime = created;
            anchor = nextAnchor;
            partial = buffer.ToArray();
            droppingLine = discard;
            missing = false;
            return messages;
        }
    }

    private static async Task<byte[]> ReadRangeAsync(FileStream file, long start, long end, CancellationToken token)
    {
        file.Position = start;
        var bytes = new byte[checked((int)(end - start))];
        await file.ReadExactlyAsync(bytes, token);
        return bytes;
    }

    private static void ParseLine(List<byte> bytes, List<ChatMessage> messages)
    {
        try
        {
            var message = ChatLogParser.Parse(Utf8.GetString(bytes.ToArray()).TrimEnd('\r'));
            if (message is not null)
                messages.Add(message);
        }
        catch (DecoderFallbackException)
        {
            // Skip damaged lines instead of displaying altered text.
        }
    }
}

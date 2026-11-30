using System.Buffers.Binary;
using System.Text;

namespace RuneLingo.Core;

public static class PixelRelayProtocol
{
    public const int Columns = 32;
    public const int Rows = 12;
    public const int CellSize = 4;
    public const int Width = Columns * CellSize;
    public const int Height = Rows * CellSize;
    public const int LocatorColumns = 24;
    public const int LocatorWidth = LocatorColumns * CellSize;
    public const int LocatorHeight = CellSize;
    public const int LocatorLength = LocatorColumns * 3 / 8;
    public const int FrameLength = Columns * Rows * 3 / 8;
    public const int HeaderLength = 16;
    public const int PayloadCapacity = FrameLength - HeaderLength - sizeof(uint);
    public const int MaxAuthorBytes = 240;
    public const int MaxTextBytes = 4096;
    private const int MaxChannelBytes = 255;
    private const int MessageHeaderLength = 10;
    private const int MaxFragments = (MessageHeaderLength + MaxAuthorBytes + MaxTextBytes + MaxChannelBytes + PayloadCapacity - 1) / PayloadCapacity;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static bool TryReadPixels(ReadOnlySpan<byte> bgra, int stride, Span<byte> frame)
        => frame.Length == FrameLength && TryReadCells(bgra, stride, Columns, Rows, frame);

    public static bool TryReadLocator(ReadOnlySpan<byte> bgra, int stride, out int x, out int y)
    {
        x = y = 0;
        Span<byte> locator = stackalloc byte[LocatorLength];
        if (!TryReadCells(bgra, stride, LocatorColumns, 1, locator) ||
            !locator[..4].SequenceEqual("RLL2"u8))
            return false;
        var check = 0;
        foreach (var value in locator[..^1])
            check = (check * 31 + value) % 251;
        if (locator[^1] != check)
            return false;
        x = BinaryPrimitives.ReadUInt16BigEndian(locator[4..]);
        y = BinaryPrimitives.ReadUInt16BigEndian(locator[6..]);
        return true;
    }

    private static bool TryReadCells(ReadOnlySpan<byte> bgra, int stride, int columns, int rows, Span<byte> packet)
    {
        if (stride < columns * CellSize * 4 || bgra.Length / stride < rows * CellSize)
            return false;

        var bits = 0;
        var accumulator = 0;
        var output = 0;
        for (var row = 0; row < rows; row++)
        {
            var top = (row * CellSize + CellSize / 2) * stride;
            for (var column = 0; column < columns; column++)
            {
                var offset = top + (column * CellSize + CellSize / 2) * 4;
                var blue = Level(bgra[offset]);
                var green = Level(bgra[offset + 1]);
                var red = Level(bgra[offset + 2]);
                if ((red | green | blue) < 0)
                    return false;

                accumulator = (accumulator << 3) | (red << 2) | (green << 1) | blue;
                bits += 3;
                if (bits >= 8)
                {
                    bits -= 8;
                    packet[output++] = (byte)(accumulator >> bits);
                    accumulator &= (1 << bits) - 1;
                }
            }
        }
        return true;
    }

    public static RelayFrameState Decode(ReadOnlySpan<byte> frame, out RelayFragment fragment)
    {
        fragment = default;
        if (frame.Length != FrameLength || !frame[..3].SequenceEqual("RLP"u8))
            return RelayFrameState.NoSignal;
        if (frame[3] != (byte)'2')
            return RelayFrameState.UnsupportedVersion;
        if (Checksum(frame[..^4]) != BinaryPrimitives.ReadUInt32BigEndian(frame[^4..]))
            return RelayFrameState.Corrupt;

        var session = BinaryPrimitives.ReadUInt32BigEndian(frame[4..]);
        var sequence = BinaryPrimitives.ReadUInt32BigEndian(frame[8..]);
        var index = frame[12];
        var count = frame[13];
        var length = frame[14];
        var kind = frame[15];
        if (session == 0 || length > PayloadCapacity || frame[(HeaderLength + length)..^4].ContainsAnyExcept((byte)0))
            return RelayFrameState.Corrupt;
        if (kind == 0 && sequence == 0 && index == 0 && count == 0 && length == 0)
            return RelayFrameState.Connected;
        if (kind is not (1 or 2) || sequence == 0 || count == 0 || count > MaxFragments ||
            index >= count || length == 0 || (index + 1 < count && length != PayloadCapacity))
            return RelayFrameState.Corrupt;

        fragment = new RelayFragment(session, sequence, index, count, kind, frame.Slice(HeaderLength, length).ToArray());
        return RelayFrameState.Connected;
    }

    internal static ChatMessage? DecodeMessage(ReadOnlySpan<byte> message, byte kind)
    {
        if (message.Length < MessageHeaderLength)
            return null;
        var channelId = message[0];
        var channel = channelId switch
        {
            1 when kind == 1 => "Say",
            2 when kind == 1 => "Party",
            3 when kind == 1 => "Party Leader",
            4 when kind == 1 => "Guild",
            5 when kind == 1 => "Yell",
            6 when kind == 1 => "Officer",
            7 when kind == 1 => "Raid",
            8 when kind == 1 => "Raid Leader",
            9 when kind == 1 => "Raid Warning",
            10 when kind == 1 => "Instance",
            11 when kind == 1 => "Instance Leader",
            12 when kind == 1 => "Whisper",
            13 when kind == 1 => "Whisper →",
            14 when kind == 1 => "Battle.net",
            15 when kind == 1 => "Battle.net →",
            18 when kind == 1 => "Emote",
            19 when kind == 1 => "Guild Discord",
            0 when kind == 2 => "Test",
            _ => null
        };
        var authorLength = BinaryPrimitives.ReadUInt16BigEndian(message[5..]);
        var textLength = BinaryPrimitives.ReadUInt16BigEndian(message[7..]);
        var channelLength = message[9];
        var namedChannel = kind == 1 && channelId is (16 or 17);
        if ((namedChannel ? channelLength == 0 : channel is null || channelLength != 0) ||
            authorLength == 0 || authorLength > MaxAuthorBytes || textLength == 0 || textLength > MaxTextBytes ||
            message.Length != MessageHeaderLength + authorLength + textLength + channelLength)
            return null;

        try
        {
            var author = Utf8.GetString(message.Slice(MessageHeaderLength, authorLength));
            var textOffset = MessageHeaderLength + authorLength;
            var text = Utf8.GetString(message.Slice(textOffset, textLength));
            var label = namedChannel ? Utf8.GetString(message[(textOffset + textLength)..]) : channel!;
            var time = DateTimeOffset.FromUnixTimeSeconds(BinaryPrimitives.ReadUInt32BigEndian(message[1..]))
                .ToLocalTime().ToString("HH:mm:ss");
            return new ChatMessage(label, author, text, time);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    private static uint Checksum(ReadOnlySpan<byte> bytes)
    {
        uint a = 1;
        uint b = 0;
        foreach (var value in bytes)
        {
            a = (a + value) % 65521;
            b = (b + a) % 65521;
        }
        return (b << 16) | a;
    }

    private static int Level(byte value) => value < 64 ? 0 : value > 191 ? 1 : -1;
}

public enum RelayFrameState { NoSignal, UnsupportedVersion, Corrupt, Connected }

public readonly record struct RelayFragment(uint Session, uint Sequence, byte Index, byte Count, byte Kind, byte[]? Payload);

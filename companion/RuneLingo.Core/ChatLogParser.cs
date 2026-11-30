using System.Text.RegularExpressions;

namespace RuneLingo.Core;

public static partial class ChatLogParser
{
    private static readonly HashSet<string> AllowedChannels = new(StringComparer.OrdinalIgnoreCase)
    {
        "SAY", "PARTY", "PARTY_LEADER", "GUILD", "RAID", "RAID_LEADER", "INSTANCE_CHAT",
        "INSTANCE_CHAT_LEADER", "Группа", "Лидер группы", "Гильдия", "Рейд", "Лидер рейда",
        "Party Leader", "Raid Leader", "Instance", "Instance Leader"
    };

    public static ChatMessage? Parse(string line)
    {
        if (line.Length > 8192)
            return null;

        if (line.StartsWith('\uFEFF'))
            line = line[1..];
        var timestamp = LogTimestamp().Match(line);
        if (!timestamp.Success)
            return null;

        var body = line[timestamp.Length..];
        var player = SayPrefix().Match(body);
        var display = "Say";
        if (!player.Success)
        {
            var prefix = ChannelPrefix().Match(body);
            if (!prefix.Success)
                return null;

            var linkChannel = prefix.Groups["channel"];
            display = prefix.Groups["display"].Value;
            if (!AllowedChannels.Contains(linkChannel.Success ? linkChannel.Value : display))
                return null;

            body = body[prefix.Length..];
            player = PlayerPrefix().Match(body);
            if (!player.Success)
                return null;
        }
        var message = body[player.Length..].Trim();
        if (message.Length == 0)
            return null;

        return new ChatMessage(display, player.Groups["author"].Value, message, timestamp.Groups["time"].Value);
    }

    [GeneratedRegex(@"^(?<time>\d{1,2}/\d{1,2}(?:/\d{2,4})? \d{1,2}:\d{2}:\d{2}(?:\.\d{1,6})?)[ \t]+",
        RegexOptions.CultureInvariant)]
    private static partial Regex LogTimestamp();

    [GeneratedRegex(@"^(?:\|Hchannel:(?<channel>[A-Z_]+)\|h\[(?<display>[^\]\r\n]{1,40})\]\|h|\[(?<display>[^\]\r\n]{1,40})\])[ \t]+",
        RegexOptions.CultureInvariant)]
    private static partial Regex ChannelPrefix();

    [GeneratedRegex("""
        ^(?:
            (?<author>You)[ \t]+say
            |(?<author>Вы)[ \t]+говорите
            |(?:
                (?:\|c[0-9a-f]{8})?\|Hplayer:[^|\r\n]{1,280}\|h
                \[(?:\|c[0-9a-f]{8})?(?<author>[^|\]\r\n]{1,100})(?:\|r)?\]\|h(?:\|r)?
                |(?<author>\p{L}[\p{L}\p{M}'’\-\x20]{0,99}?)
            )[ \t]+(?:says|говорит)
        ):[ \t]+
        """, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex SayPrefix();

    [GeneratedRegex(@"^(?:\|Hplayer:[^|\r\n]{1,280}\|h\[(?<author>[^|\]\r\n]{1,100})\]\|h|\[(?<author>[^|\]\r\n]{1,100})\]|(?<author>[^:|\r\n]{1,100})):[ \t]+",
        RegexOptions.CultureInvariant)]
    private static partial Regex PlayerPrefix();
}

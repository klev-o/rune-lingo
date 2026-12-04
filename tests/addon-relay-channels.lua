local ns = {}
assert(loadfile("addon/RuneLingo/ChatSafety.lua"))("RuneLingo", ns)
assert(loadfile("addon/RuneLingo/RelayChannels.lua"))("RuneLingo", ns)
local channels = ns.RelayChannels
local db = { relayWhisperTarget = "  Sample Player-Realm  " }
channels.Initialize(db)
assert(db.relayWhisperTarget == "Sample Player")
assert(channels.Match(db, "CHAT_MSG_SAY", "Sample") == 1)
assert(channels.Match(db, "CHAT_MSG_WHISPER", "Sample") == nil)
assert(channels.Match(db, "CHAT_MSG_MONSTER_SAY", "Guard") == nil)
db.relayChannels.whisper = true
assert(channels.Match(db, "CHAT_MSG_WHISPER", "sample player") == 12)
assert(channels.Match(db, "CHAT_MSG_WHISPER_INFORM", "Sample Player") == 13)
assert(channels.Match(db, "CHAT_MSG_WHISPER", "Sample Player-Legacy") == 12)
assert(channels.Match(db, "CHAT_MSG_WHISPER", "Sample Other") == nil)
assert(channels.Match(db, "CHAT_MSG_WHISPER", "Sample") == nil)
db.relayWhisperTarget = ""
assert(channels.Match(db, "CHAT_MSG_WHISPER", "Any Player") == 12)
assert(channels.Match(db, "CHAT_MSG_BN_WHISPER", "Sample") == nil)
assert(channels.Match(db, "CHAT_MSG_INSTANCE_CHAT", "Sample") == nil)
db.relayChannels.instance = true
assert(channels.Match(db, "CHAT_MSG_INSTANCE_CHAT", "Sample") == 10)
assert(channels.Match(db, "CHAT_MSG_INSTANCE_CHAT_LEADER", "Sample") == 11)

GetChannelList = function() return 1, "Общий", false, 2, "Торговля", false, 4, "Выключен", true end
Enum = { ClubStreamType = { Voice = 2 } }
C_Club = {
    GetSubscribedClubs = function() return { { clubId = 4, name = "Клуб" } } end,
    GetStreams = function()
        return { { streamId = 5, name = "Зал" }, { streamId = 6, name = "Арена" },
            { streamId = 7, name = "Голос", streamType = 2 } }
    end,
    GetInfoFromLastCommunityChatLine = function() return {}, 4, 5 end,
}
local available = {}
for _, event in ipairs(channels.Events) do available[event] = true end
local listed = {}
for _, item in ipairs(channels.List(available, true)) do listed[item.key] = item.label end
assert(listed.instance == "Подземелья и поля боя (/i)")
assert(listed["channel:Общий"] == "1. Общий" and listed["channel:Выключен"] == "4. Выключен")
db.relayChannels["channel:Выключен"] = true
assert(channels.Match(db, "CHAT_MSG_CHANNEL", "Sample", 4) == nil)
assert(listed["club:4:5"] == "Клуб / Зал" and not listed["club:4:7"])
db.relayChannels["channel:Торговля"] = true
db.relayChannels["club:4:5"] = true
local code, name = channels.Match(db, "CHAT_MSG_CHANNEL", "Sample", 2)
assert(code == 16 and name == "Торговля")
assert(channels.Match(db, "CHAT_MSG_CHANNEL", "Sample", 1) == nil)
code, name = channels.Match(db, "CHAT_MSG_COMMUNITIES_CHANNEL", "Sample")
assert(code == 17 and name == "Клуб / Зал")
GetChannelList = function() return 1, "Торговля", false, 2, "Общий", false end
assert(channels.Match(db, "CHAT_MSG_CHANNEL", "Sample", 1) == 16)
assert(channels.Match(db, "CHAT_MSG_CHANNEL", "Sample", 2) == nil)
assert(channels.Match(db, "CHAT_MSG_CHANNEL", "Sample", 0) == nil)
print("PASS Lua channel combinations, numbering changes, communities and individual whispers")

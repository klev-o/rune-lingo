local _, ns = ...
local channels = {}
ns.RelayChannels = channels

local groups = {
    { "say", "Рядом (/s)", "Say (/s)", CHAT_MSG_SAY = 1 },
    { "yell", "Крик (/y)", "Yell (/y)", CHAT_MSG_YELL = 5 },
    { "emote", "Эмоции игроков (/e)", "Player emote (/e)", CHAT_MSG_EMOTE = 18 },
    { "party", "Группа", "Party", CHAT_MSG_PARTY = 2, CHAT_MSG_PARTY_LEADER = 3 },
    { "raid", "Рейд", "Raid", CHAT_MSG_RAID = 7, CHAT_MSG_RAID_LEADER = 8 },
    { "raid_warning", "Объявления рейда", "Raid warning", CHAT_MSG_RAID_WARNING = 9 },
    { "instance", "Подземелья и поля боя (/i)", "Dungeons and battlegrounds (/i)", CHAT_MSG_INSTANCE_CHAT = 10, CHAT_MSG_INSTANCE_CHAT_LEADER = 11 },
    { "guild", "Гильдия", "Guild", CHAT_MSG_GUILD = 4 },
    { "officer", "Офицеры", "Officer", CHAT_MSG_OFFICER = 6 },
    { "whisper", "Личные сообщения WoW", "WoW whispers", CHAT_MSG_WHISPER = 12, CHAT_MSG_WHISPER_INFORM = 13 },
    { "bnet", "Личные сообщения Battle.net", "Battle.net whispers", CHAT_MSG_BN_WHISPER = 14, CHAT_MSG_BN_WHISPER_INFORM = 15 },
    { "gdiscord", "Чат гильдии из Discord", "Guild Discord", CHAT_MSG_GUILD_DISCORD = 19 },
}

local events = { "CHAT_MSG_CHANNEL", "CHAT_MSG_COMMUNITIES_CHANNEL" }
local byEvent = {}
for _, group in ipairs(groups) do
    for event, code in pairs(group) do
        if type(event) == "string" then
            byEvent[event] = { key = group[1], code = code }
            events[#events + 1] = event
        end
    end
end
channels.Events = events

local numbered, communities = {}, {}

local function isReadable(value)
    if issecretvalue then
        local ok, secret = pcall(issecretvalue, value)
        if not ok or secret then return false end
    end
    return true
end

local function isPlainNumber(value)
    return isReadable(value) and type(value) == "number"
end

function channels.MessageColor(event, index)
    if not ChatTypeInfo then return end
    if event == "CHAT_MSG_CHANNEL" or event == "CHAT_MSG_COMMUNITIES_CHANNEL" then
        if isPlainNumber(index) and index > 0 and ChatTypeInfo["CHANNEL" .. index] then
            return ChatTypeInfo["CHANNEL" .. index]
        end
        return ChatTypeInfo.CHANNEL
    end
    return ChatTypeInfo[event:sub(10)]
end

local function rememberNumbered(list, ...)
    for i = 1, select("#", ...), 3 do
        local index, name, disabled = select(i, ...)
        if isPlainNumber(index) and index > 0 and ns.IsPlainString(name) and name ~= ""
            and not name:lower():match("^community:") and isReadable(disabled) then
            local item = { key = "channel:" .. name, label = name, disabled = disabled }
            numbered[index] = item
            if list then list[#list + 1] = { key = item.key, label = index .. ". " .. name } end
        end
    end
end

local function refreshNumbered(list)
    numbered = {}
    if GetChannelList then
        rememberNumbered(list, GetChannelList())
    end
end

local function communityKey(clubId, streamId)
    if isPlainNumber(clubId) and isPlainNumber(streamId) then
        return "club:" .. clubId .. ":" .. streamId
    end
end

local function refreshCommunities(list)
    communities = {}
    if not C_Club or not C_Club.GetSubscribedClubs or not C_Club.GetStreams then return end
    local ok, clubs = pcall(C_Club.GetSubscribedClubs)
    if not ok or not isReadable(clubs) or type(clubs) ~= "table" then return end
    local voiceType = Enum and Enum.ClubStreamType and Enum.ClubStreamType.Voice
    for _, club in ipairs(clubs) do
        if isPlainNumber(club.clubId) and ns.IsPlainString(club.name) then
            local loaded, streams = pcall(C_Club.GetStreams, club.clubId)
            if loaded and isReadable(streams) and type(streams) == "table" then
                for _, stream in ipairs(streams) do
                    local key = communityKey(club.clubId, stream.streamId)
                    if key and ns.IsPlainString(stream.name) and isReadable(stream.streamType) and
                        (voiceType == nil or stream.streamType ~= voiceType) then
                        local item = { key = key, label = club.name .. " / " .. stream.name }
                        communities[key] = item
                        if list then list[#list + 1] = item end
                    end
                end
            end
        end
    end
end

function channels.WhisperName(value)
    if type(value) ~= "string" then return "" end
    local name = value:match("^[^-]*")
    return (name:match("^%s*(.-)%s*$"):gsub("%s+", " "))
end

function channels.Initialize(database)
    if type(database.relayChannels) ~= "table" then
        database.relayChannels = { say = true, party = true, guild = true }
    end
    database.relayWhisperTarget = channels.WhisperName(database.relayWhisperTarget)
end

function channels.List(registered, russian)
    local list = {}
    for _, group in ipairs(groups) do
        for event in pairs(group) do
            if type(event) == "string" and registered[event] then
                list[#list + 1] = { key = group[1], label = group[russian and 2 or 3] }
                break
            end
        end
    end
    refreshNumbered(registered.CHAT_MSG_CHANNEL and list or nil)
    if registered.CHAT_MSG_COMMUNITIES_CHANNEL then refreshCommunities(list) end
    return list
end

local function samePlayer(target, author)
    if target == "" then return true end
    author = channels.WhisperName(author)
    if strcmputf8i then return strcmputf8i(target, author) == 0 end
    return target:lower() == author:lower()
end

function channels.Match(database, event, author, index)
    local selected = database.relayChannels
    local route = byEvent[event]
    if route then
        if selected[route.key] ~= true then return end
        if route.key == "whisper" and not samePlayer(database.relayWhisperTarget, author) then return end
        return route.code
    end

    if event == "CHAT_MSG_CHANNEL" and isPlainNumber(index) then
        -- WoW can reuse a number after leaving a channel.
        refreshNumbered()
        local item = numbered[index]
        if item and not item.disabled and selected[item.key] == true then return 16, item.label end
    elseif event == "CHAT_MSG_COMMUNITIES_CHANNEL" and C_Club and C_Club.GetInfoFromLastCommunityChatLine then
        local ok, _, clubId, streamId = pcall(C_Club.GetInfoFromLastCommunityChatLine)
        if not ok then return end
        local key = communityKey(clubId, streamId)
        if key and selected[key] == true then
            local item = communities[key]
            if not item then
                refreshCommunities()
                item = communities[key]
            end
            if item then return 17, item.label end
        end
    end
end

local _, ns = ...

local terms = {
    lfg = "ищу группу",
    lfm = "ищем игроков",
    lf1m = "ищем ещё одного игрока",
    wts = "продам",
    wtb = "куплю",
    wtt = "обменяю",
    oom = "закончилась мана",
    brb = "скоро вернусь",
    pst = "напишите в личку",
    dps = "боец",
    tank = "танк",
    healer = "целитель",
    full = "группа собрана",
    summ = "призыв",
    inv = "приглашение",
    mats = "материалы",
    gg = "хорошая игра",
    ty = "спасибо",
}

function ns.IsPlainString(value)
    if issecretvalue then
        local ok, secret = pcall(issecretvalue, value)
        if not ok or secret then
            return false
        end
    end
    return type(value) == "string"
end

function ns.TranslateDictionary(text, custom)
    if not ns.IsPlainString(text) or #text > 4096 then
        return nil
    end

    local changed = false
    local function translate(chunk)
        return (chunk:gsub("[%w_\128-\255]+", function(word)
            local key = word:lower()
            local entry = (custom and custom[key]) or terms[key]
            if entry then
                changed = true
                return entry
            end
        end))
    end

    local parts = {}
    local start = 1
    while true do
        local linkStart, linkEnd = text:find("|H[^|]*|h.-|h", start)
        if not linkStart then
            parts[#parts + 1] = translate(text:sub(start))
            break
        end
        parts[#parts + 1] = translate(text:sub(start, linkStart - 1))
        parts[#parts + 1] = text:sub(linkStart, linkEnd)
        start = linkEnd + 1
    end

    return changed and table.concat(parts) or nil
end

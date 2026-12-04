local _, ns = ...
local relay = {}
ns.PixelRelay = relay

local columns, rows, cellSize, margin = 32, 12, 4, 24
local locatorColumns = 24
local stripWidth, stripHeight = columns * cellSize, rows * cellSize
local locatorWidth = locatorColumns * cellSize
local frameBytes = columns * rows * 3 / 8
local payloadBytes = frameBytes - 20
local queueLimit = 32
local floor = math.floor
local byte, char = string.byte, string.char

local function u16(value)
    return char(floor(value / 256) % 256, value % 256)
end

local function u32(value)
    return u16(floor(value / 65536)) .. u16(value % 65536)
end

local function checksum(data)
    local a, b = 1, 0
    for index = 1, #data do
        a = (a + byte(data, index)) % 65521
        b = (b + a) % 65521
    end
    return b * 65536 + a
end

local function packFrame(session, sequence, index, count, kind, payload)
    local body = "RLP2" .. u32(session) .. u32(sequence) .. char(index, count, #payload, kind)
        .. payload .. string.rep("\0", payloadBytes - #payload)
    return body .. u32(checksum(body))
end

local function fragmentMessage(session, sequence, kind, data)
    local count = math.ceil(#data / payloadBytes)
    local frames = {}
    for index = 0, count - 1 do
        local start = index * payloadBytes
        frames[index + 1] = packFrame(session, sequence, index, count, kind, data:sub(start + 1, start + payloadBytes))
    end
    return frames
end

function relay.EncodeMessage(session, sequence, kind, channel, timestamp, author, text, label, colors)
    label = label or ""
    if #author == 0 or #author > 240 or #text == 0 or #text > 4096 or #label > 255 then
        return nil
    end
    local data = char(channel) .. u32(timestamp) .. u16(#author) .. u16(#text) .. char(#label) .. author .. text .. label
    return fragmentMessage(session, sequence, kind, data .. (colors or ""))
end

function relay.EncodeLocator(x, y)
    local data = "RLL2" .. u16(x) .. u16(y)
    local check = 0
    for index = 1, #data do
        check = (check * 31 + byte(data, index)) % 251
    end
    return data .. char(check)
end

function relay.FrameColors(data)
    local colors = {}
    local bits, value = 0, 0
    for index = 1, #data do
        value = value * 256 + byte(data, index)
        bits = bits + 8
        while bits >= 3 do
            bits = bits - 3
            local divisor = 2 ^ bits
            colors[#colors + 1] = floor(value / divisor)
            value = value % divisor
        end
    end
    return colors
end

local settings, ticker, strip, locator, session, heartbeat
local queue = {}
local sequence, sent, dropped = 0, 0, 0
local active, frameIndex, pass
local placing, dragging = false, false
local layout = {}
local overlayPayload, overlayPacket, overlayRepeats, overlayWait
local showingMessage = false

local function chatPauseReason()
    if C_ChatInfo and C_ChatInfo.InChatMessagingLockdown then
        local ok, restricted = pcall(C_ChatInfo.InChatMessagingLockdown)
        if not ok or type(restricted) ~= "boolean" then return "unknown" end
        if restricted then return "restricted" end
    end
end

function relay.PauseReason()
    if ticker then return chatPauseReason() end
end

local function clearQueue()
    dropped = dropped + #queue + (active and 1 or 0)
    queue = {}
    active = nil
end

local function clamp(value, maximum)
    return math.max(0, math.min(value, maximum))
end

local function position(value, maximum, default)
    if type(value) ~= "number" or value ~= value then
        return default
    end
    return floor(clamp(value, 1) * maximum + 0.5)
end

local function placeGrid(grid, gridColumns, gridRows, x, y, sx, sy)
    local frame = grid.frame
    frame:ClearAllPoints()
    frame:SetPoint("TOPLEFT", UIParent, "TOPLEFT", x * sx, -y * sy)
    frame:SetSize(gridColumns * cellSize * sx, gridRows * cellSize * sy)
    for index, texture in ipairs(grid.textures) do
        local column, row = (index - 1) % gridColumns, floor((index - 1) / gridColumns)
        texture:ClearAllPoints()
        texture:SetPoint("TOPLEFT", frame, "TOPLEFT", column * cellSize * sx, -row * cellSize * sy)
        texture:SetSize(cellSize * sx, cellSize * sy)
    end
end

local function configureLayout()
    local width, height = GetPhysicalScreenSize()
    local uiWidth, uiHeight = UIParent:GetSize()
    if not width or not height or width < stripWidth or height < stripHeight + 2 * cellSize
        or width > 65535 or height > 65535 or uiWidth <= 0 or uiHeight <= 0 then
        return false
    end
    local sx, sy = uiWidth / width, uiHeight / height
    local maxX, maxY = width - stripWidth, height - stripHeight
    local defaultX = clamp(margin, maxX)
    if settings.relayCorner == "right" then defaultX = maxX - defaultX end
    local x = position(settings.relayX, maxX, defaultX)
    local y = position(settings.relayY, maxY, clamp(margin, maxY))
    if sx == layout.sx and sy == layout.sy and x == layout.x and y == layout.y
        and width == layout.width and height == layout.height and not layout.needsAnchor then
        return true
    end
    local locatorX, locatorY = 0, 0
    if x < locatorWidth and y < cellSize then
        locatorX, locatorY = width - locatorWidth, height - cellSize
    end
    layout = { sx = sx, sy = sy, x = x, y = y, width = width, height = height, locator = relay.EncodeLocator(x, y) }
    placeGrid(strip, columns, rows, x, y, sx, sy)
    placeGrid(locator, locatorColumns, 1, locatorX, locatorY, sx, sy)
    return true
end

local function draw(grid, data)
    if data == grid.previous then return end
    grid.previous = data
    for index, value in ipairs(relay.FrameColors(data)) do
        if grid.colors[index] ~= value then
            grid.textures[index]:SetColorTexture(floor(value / 4), floor(value / 2) % 2, value % 2, 1)
            grid.colors[index] = value
        end
    end
end

local function hideSignal()
    showingMessage = false
    strip.frame:Hide()
    locator.frame:Hide()
end

function relay.ResetQueue()
    clearQueue()
    if strip and not placing then hideSignal() end
end

function relay.CancelPlacement()
    if not placing then return end
    if dragging then strip.frame:StopMovingOrSizing() end
    placing, dragging = false, false
    strip.frame:EnableMouse(false)
    layout.needsAnchor = true
    hideSignal()
end

local function savePlacement()
    if not dragging then return end
    strip.frame:StopMovingOrSizing()
    dragging = false
    local left, top = strip.frame:GetLeft(), strip.frame:GetTop()
    local originX, originY = UIParent:GetLeft(), UIParent:GetTop()
    if left and top and originX and originY then
        local maxX, maxY = layout.width - stripWidth, layout.height - stripHeight
        local x = clamp((left - originX) / layout.sx, maxX)
        local y = clamp((originY - top) / layout.sy, maxY)
        settings.relayX = maxX > 0 and x / maxX or 0
        settings.relayY = maxY > 0 and y / maxY or 0
        settings.relayCorner = nil
    end
    relay.CancelPlacement()
end

function relay.BeginPlacement()
    if not ticker or chatPauseReason() then return false end
    relay.CancelPlacement()
    if not configureLayout() then return false end
    placing = true
    if active then frameIndex, pass = 1, 1 end
    locator.frame:Hide()
    draw(strip, heartbeat)
    strip.frame:EnableMouse(true)
    strip.frame:Show()
    return true
end

function relay.SetCorner(right)
    relay.CancelPlacement()
    settings.relayX, settings.relayY = right and 1 or 0, 0
    settings.relayCorner = nil
end

local function nextOverlayFrame()
    local left, top, right, bottom, font, scroll, reset, bold, cuts
    if ns.ChatWindow then left, top, right, bottom, font, scroll, reset, bold, cuts = ns.ChatWindow.GetOverlayBounds() end
    local payload = left and right > left and bottom > top and
        (u16(left) .. u16(top) .. u16(right) .. u16(bottom) .. (font and char(font) or "")
            .. (scroll and u16(scroll) .. u16(reset) .. (bold and char(1) or "") or "")) or nil
    if payload and cuts and #cuts > 0 then
        local rectangles = {}
        for index, cut in ipairs(cuts) do
            rectangles[index] = u16(cut[1]) .. u16(cut[2]) .. u16(cut[3]) .. u16(cut[4])
        end
        payload = payload .. (bold and "" or char(0)) .. char(#rectangles) .. table.concat(rectangles)
    end
    if payload ~= overlayPayload then
        overlayPayload = payload
        overlayPacket = packFrame(session, 0, 0, 1, 3, payload or string.rep("\0", 8))
        overlayRepeats, overlayWait = 2, 20
    elseif overlayRepeats == 0 and payload then
        overlayWait = overlayWait - 1
        if overlayWait <= 0 then overlayRepeats, overlayWait = 1, 20 end
    end
    if overlayRepeats > 0 then
        overlayRepeats = overlayRepeats - 1
        return overlayPacket
    end
end

local function showSignal(packet, isMessage)
    showingMessage = isMessage
    draw(strip, packet)
    draw(locator, layout.locator)
    locator.frame:Show()
    strip.frame:Show()
end

function relay.SendScroll()
    -- Let a displayed message fragment complete its normal dwell time.
    if not ticker or placing or showingMessage or chatPauseReason() or not configureLayout() then return end
    local control = nextOverlayFrame()
    if control then showSignal(control, false) end
end

local function tick()
    if chatPauseReason() then
        relay.CancelPlacement()
        clearQueue()
        -- Refresh the companion's last open window as soon as the restriction lifts.
        if overlayPayload then overlayRepeats, overlayWait = 2, 20 end
        hideSignal()
        return
    end
    if placing then return end
    if not configureLayout() then
        clearQueue()
        hideSignal()
        return
    end
    local control = nextOverlayFrame()
    if control then
        showSignal(control, false)
        return
    end
    if not active then
        active = table.remove(queue, 1)
        frameIndex, pass = 1, 1
    end
    if active then
        showSignal(active.frames[frameIndex], true)
        frameIndex = frameIndex + 1
        if frameIndex > #active.frames then
            if pass == 2 then
                sent = sent + 1
                active = nil
            else
                frameIndex, pass = 1, pass + 1
            end
        end
    else
        hideSignal()
    end
end

local function enqueueFrames(kind, frames)
    if not frames then
        dropped = dropped + 1
        return false
    end
    if #queue == queueLimit then
        local discard
        for index, entry in ipairs(queue) do
            if entry.kind == 1 or entry.kind == 5 or entry.kind == 6 then
                discard = index
                break
            end
        end
        dropped = dropped + 1
        if not discard then return false end
        table.remove(queue, discard)
    end
    sequence = sequence + 1
    local entry = { frames = frames, kind = kind }
    if kind == 2 or kind == 4 then
        table.insert(queue, 1, entry)
    else
        queue[#queue + 1] = entry
    end
    return true
end

local function enqueue(kind, channel, author, text, label, color)
    return enqueueFrames(kind, relay.EncodeMessage(session, sequence + 1, kind, channel, time(), author, text, label, color))
end

function relay.SubmitDraft(language, text, copyOnly)
    if not ticker or chatPauseReason() or not ns.IsPlainString(text) or
        type(language) ~= "number" or language % 1 ~= 0 or language < 1 or language > 12 then
        return "unavailable"
    end
    if text:find("[%z\r\n]") then return "invalid" end
    text = text:match("^%s*(.-)%s*$")
    if text == "" then return "empty" end
    if text:sub(1, 1) == "/" then return "invalid" end
    if #text > 960 then return "long" end
    if not copyOnly then
        -- A newer translation request supersedes queued commands for the old draft.
        for index = #queue, 1, -1 do
            if queue[index].kind == 4 then table.remove(queue, index) end
        end
    end
    local data = u32(time()) .. char(language, copyOnly and 2 or 1) .. text
    return enqueueFrames(4, fragmentMessage(session, sequence + 1, 4, data)) and "queued" or "unavailable"
end

function relay.ClearDraft()
    if not ticker or chatPauseReason() then return false end
    for index = #queue, 1, -1 do
        if queue[index].kind == 4 then table.remove(queue, index) end
    end
    return enqueueFrames(4, fragmentMessage(session, sequence + 1, 4, u32(time()) .. char(1, 3)))
end

local function createGrid(size)
    local grid = { frame = CreateFrame("Frame", nil, UIParent), textures = {}, colors = {} }
    grid.frame:SetFrameStrata("TOOLTIP")
    grid.frame:EnableMouse(false)
    grid.frame:Hide()
    for index = 1, size do
        grid.textures[index] = grid.frame:CreateTexture(nil, "ARTWORK")
    end
    return grid
end

function relay.Configure(database)
    settings = database
    if not settings.relayEnabled then
        if ticker then ticker:Cancel() end
        ticker = nil
        relay.CancelPlacement()
        clearQueue()
        if strip then hideSignal() end
        return true
    end
    if ticker then return true end
    if not GetPhysicalScreenSize or not C_Timer or not C_Timer.NewTicker or not issecretvalue then
        return false
    end
    if not strip then
        strip = createGrid(columns * rows)
        locator = createGrid(locatorColumns)
        strip.frame:SetMovable(true)
        strip.frame:SetClampedToScreen(true)
        strip.frame:RegisterForDrag("LeftButton")
        strip.frame:SetScript("OnDragStart", function(frame)
            if not placing then return end
            dragging = true
            frame:StartMoving()
        end)
        strip.frame:SetScript("OnDragStop", savePlacement)
        strip.frame:SetScript("OnMouseUp", function(_, button)
            if button == "RightButton" then relay.CancelPlacement() end
        end)
    end
    session = (time() + math.random(1, 0xFFFFFF)) % 0xFFFFFFFF + 1
    sequence, sent, dropped = 0, 0, 0
    overlayPayload, overlayPacket, overlayRepeats, overlayWait = nil, nil, 0, 0
    heartbeat = packFrame(session, 0, 0, 0, 0, "")
    tick()
    ticker = C_Timer.NewTicker(0.14, tick)
    return true
end

local function rgb(color)
    if not color or type(color.r) ~= "number" or type(color.g) ~= "number" or type(color.b) ~= "number" then return end
    return char(floor(clamp(color.r, 1) * 255 + 0.5), floor(clamp(color.g, 1) * 255 + 0.5), floor(clamp(color.b, 1) * 255 + 0.5))
end

local function authorColor(guid)
    if not GetPlayerInfoByGUID or not RAID_CLASS_COLORS or not ns.IsPlainString(guid) or not guid:match("^Player%-") then
        return
    end
    local ok, _, class = pcall(GetPlayerInfoByGUID, guid)
    if not ok or not ns.IsPlainString(class) then return end
    return rgb(RAID_CLASS_COLORS[class])
end

function relay.Receive(event, author, message, lineId, channelIndex, guid)
    if not ticker or chatPauseReason() or not ns.IsPlainString(author) or not ns.IsPlainString(message) then
        return
    end
    local channel, label = ns.RelayChannels.Match(settings, event, author, channelIndex)
    if not channel then return end
    if C_ChatInfo and C_ChatInfo.IsChatLineCensored then
        local inspected, secret = pcall(issecretvalue, lineId)
        if not inspected or secret or type(lineId) ~= "number" then return end
        local checked, censored = pcall(C_ChatInfo.IsChatLineCensored, lineId)
        if not checked or censored then return end
    end
    local nick = authorColor(guid)
    local ink = rgb(ns.RelayChannels.MessageColor(event, channelIndex))
    if ink then
        enqueue(6, channel, author, message, label, (nick or "") .. ink .. char(nick and 1 or 0))
    else
        enqueue(nick and 5 or 1, channel, author, message, label, nick)
    end
end

function relay.Test()
    return ticker ~= nil and not chatPauseReason() and enqueue(2, 0, "RuneLingo", "Pixel Relay: Hello, Azeroth! Привет! こんにちは")
end

function relay.Status()
    return ticker ~= nil, #queue + (active and 1 or 0), sent, dropped
end

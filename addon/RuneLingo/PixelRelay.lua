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

function relay.EncodeMessage(session, sequence, kind, channel, timestamp, author, text, label)
    label = label or ""
    if #author == 0 or #author > 240 or #text == 0 or #text > 4096 or #label > 255 then
        return nil
    end
    local data = char(channel) .. u32(timestamp) .. u16(#author) .. u16(#text) .. char(#label) .. author .. text .. label
    local count = math.ceil(#data / payloadBytes)
    local frames = {}
    for index = 0, count - 1 do
        local start = index * payloadBytes
        frames[index + 1] = packFrame(session, sequence, index, count, kind, data:sub(start + 1, start + payloadBytes))
    end
    return frames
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

local function lockedDown()
    if C_ChatInfo and C_ChatInfo.InChatMessagingLockdown then
        local ok, restricted = pcall(C_ChatInfo.InChatMessagingLockdown)
        return not ok or restricted
    end
    return false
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
    if not ticker or lockedDown() then return false end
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

local function tick()
    if lockedDown() then
        relay.CancelPlacement()
        clearQueue()
        hideSignal()
        return
    end
    if placing then return end
    if not configureLayout() then
        clearQueue()
        hideSignal()
        return
    end
    if not active then
        active = table.remove(queue, 1)
        frameIndex, pass = 1, 1
    end
    if active then
        draw(strip, active.frames[frameIndex])
        draw(locator, layout.locator)
        locator.frame:Show()
        strip.frame:Show()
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

local function enqueue(kind, channel, author, text, label)
    local frames = relay.EncodeMessage(session, sequence + 1, kind, channel, time(), author, text, label)
    if not frames then
        dropped = dropped + 1
        return false
    end
    if #queue == queueLimit then
        local discard
        for index, entry in ipairs(queue) do
            if entry.kind == 1 then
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
    if kind == 2 then
        table.insert(queue, 1, entry)
    else
        queue[#queue + 1] = entry
    end
    return true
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
    heartbeat = packFrame(session, 0, 0, 0, 0, "")
    tick()
    ticker = C_Timer.NewTicker(0.14, tick)
    return true
end

function relay.Receive(event, author, message, lineId, channelIndex)
    if not ticker or lockedDown() or not ns.IsPlainString(author) or not ns.IsPlainString(message) then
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
    enqueue(1, channel, author, message, label)
end

function relay.Test()
    return ticker ~= nil and not lockedDown() and enqueue(2, 0, "RuneLingo", "Pixel Relay: Hello, Azeroth! Привет! こんにちは")
end

function relay.Status()
    return ticker ~= nil, #queue + (active and 1 or 0), sent, dropped
end

local addonName, ns = ...
local ru = GetLocale() == "ruRU"
local L = ru and {
    minimapHelp = "Клик открывает меню. Перетащите значок вдоль обода.",
    glossaryMoved = "Добавляйте термины в разделе «Словарь» в Companion.",
    relayOn = "Pixel Relay включён. Проверьте сигнал в Companion.",
    relayOff = "Pixel Relay выключен.",
    relayUnavailable = "Pixel Relay недоступен в этом клиенте.",
    restricted = "Передача на паузе. WoW ограничил доступ к чату.",
    unknown = "Передача на паузе. Не удалось проверить доступ к чату WoW.",
    relayTest = "Тест в очереди. Подождите секунду в WoW, затем проверьте «Входящие» в Companion.",
    relayBusy = "Тест недоступен. Проверьте, включена ли полоса и разрешён ли обычный чат.",
    relayCorner = "Полоса перемещена в угол. Companion найдёт её при передаче.",
    relayMove = "Перетащите полосу мышью. Отпустите для сохранения. Правый клик отменяет перемещение.",
    relayMoveUnavailable = "Сначала включите Pixel Relay. Полосу можно перемещать в обычном игровом режиме.",
    relayCounts = "В очереди %d, показано %d, отброшено %d.",
} or {
    minimapHelp = "Click to open. Drag to move along the rim.",
    glossaryMoved = "Add terms in the Companion glossary.",
    relayOn = "Pixel Relay is on. Check the signal in Companion.",
    relayOff = "Pixel Relay is off.",
    relayUnavailable = "Pixel Relay is unavailable on this client.",
    restricted = "Relay paused. WoW has restricted chat access.",
    unknown = "Relay paused. Could not check WoW chat access.",
    relayTest = "Test queued. Wait a second in WoW, then check Capture in Companion.",
    relayBusy = "Test unavailable. Check that the strip is on and ordinary chat is available.",
    relayCorner = "Strip moved to the corner. Companion will locate it during transmission.",
    relayMove = "Drag the strip and release to save. Right-click to cancel.",
    relayMoveUnavailable = "Turn on Pixel Relay first. Move the strip during ordinary play.",
    relayCounts = "%d queued, %d displayed, %d dropped.",
}

local function printStatus(text)
    print("|cffe8bf72RuneLingo|r  " .. text)
end

local relay = ns.PixelRelay
local function relayPauseMessage()
    return L[relay.PauseReason()]
end

local registeredChat = {}
local rune = { { 12, 21 }, { 12, 9 }, { 20, 13 }, { 12, 17 }, { 20, 21 } }
local bubble = { { 5, 5 }, { 27, 5 }, { 29, 7 }, { 29, 23 }, { 27, 25 }, { 20, 25 },
    { 20, 30 }, { 13, 25 }, { 5, 25 }, { 3, 23 }, { 3, 7 }, { 5, 5 } }

local function drawPath(frame, points, scale, centerY, thickness)
    for index = 2, #points do
        local previous, point = points[index - 1], points[index]
        local line = frame:CreateLine(nil, "ARTWORK")
        line:SetThickness(thickness)
        line:SetColorTexture(0.91, 0.75, 0.45, 1)
        line:SetStartPoint("CENTER", frame, (previous[1] - 16) * scale, (centerY - previous[2]) * scale)
        line:SetEndPoint("CENTER", frame, (point[1] - 16) * scale, (centerY - point[2]) * scale)
    end
end

local panel = CreateFrame("Frame", nil, UIParent, "BackdropTemplate")
ns.MainPanel = panel
panel:SetSize(438, 167)
panel:SetPoint("CENTER")
panel:SetFrameStrata("DIALOG")
panel:SetClampedToScreen(true)
panel:EnableMouse(true)
panel:SetMovable(true)
panel:RegisterForDrag("LeftButton")
panel:SetScript("OnDragStart", panel.StartMoving)
panel:SetScript("OnDragStop", panel.StopMovingOrSizing)
panel:SetBackdrop({ bgFile = "Interface/Buttons/WHITE8X8", edgeFile = "Interface/Buttons/WHITE8X8", edgeSize = 1 })
panel:SetBackdropColor(0.034, 0.060, 0.094, 0.98)
panel:SetBackdropBorderColor(0.62, 0.45, 0.24, 1)
panel:Hide()

local mark = CreateFrame("Frame", nil, panel)
mark:SetSize(26, 26)
mark:SetPoint("TOPLEFT", 15, -12)
drawPath(mark, bubble, 0.8, 17.5, 1.8)
drawPath(mark, rune, 0.8, 17.5, 1.8)
local title = panel:CreateFontString(nil, "OVERLAY", "GameFontNormalLarge")
title:SetPoint("LEFT", mark, "RIGHT", 7, 0)
title:SetText("RuneLingo")

local close = CreateFrame("Button", nil, panel, "UIPanelCloseButton")
close:SetPoint("TOPRIGHT", -3, -3)
close:SetScript("OnClick", function() panel:Hide() end)

local function label(text, template, x, y)
    local value = panel:CreateFontString(nil, "OVERLAY", template)
    value:SetPoint("TOPLEFT", x, y)
    value:SetJustifyH("LEFT")
    value:SetText(text)
    return value
end

local function menuButton(text, y)
    local control = CreateFrame("Button", nil, panel, "UIPanelButtonTemplate")
    control:SetSize(144, 25)
    control:SetPoint("TOPRIGHT", -16, y)
    control:SetText(text)
    return control
end

label(ru and "Чат и перевод" or "Chat and translation", "GameFontNormal", 17, -52)
label(ru and "Сообщения и исходящий черновик" or "Messages and outgoing drafts", "GameFontHighlightSmall", 17, -73)
local chatButton = menuButton(ru and "Открыть чат" or "Open chat", -54)

local divider = panel:CreateTexture(nil, "ARTWORK")
divider:SetPoint("TOPLEFT", 17, -99)
divider:SetPoint("TOPRIGHT", -17, -99)
divider:SetHeight(1)
divider:SetColorTexture(0.62, 0.45, 0.24, 0.55)

label(ru and "Захват чата" or "Chat capture", "GameFontNormal", 17, -112)
local relayStateLabel = label("", "GameFontHighlightSmall", 17, -133)
local relayButton = menuButton(ru and "Настройки захвата" or "Capture settings", -113)

local function updateChatButton()
    chatButton:SetText(ns.ChatWindow.IsShown() and (ru and "Закрыть чат" or "Close chat")
        or (ru and "Открыть чат" or "Open chat"))
end
ns.ChatWindow.OnVisibilityChanged = updateChatButton

local function toggleChat()
    ns.ChatWindow.Toggle(RuneLingoDB)
end
chatButton:SetScript("OnClick", toggleChat)

local function updateHome()
    local active = RuneLingoDB.relayEnabled
    relayStateLabel:SetText(active and (ru and "Передача в Companion включена" or "Sending to Companion is on")
        or (ru and "Передача в Companion выключена" or "Sending to Companion is off"))
    if active then relayStateLabel:SetTextColor(0.55, 0.83, 0.67)
    else relayStateLabel:SetTextColor(0.68, 0.75, 0.85) end
    updateChatButton()
end
panel:SetScript("OnShow", updateHome)

local function setRelay(enabled)
    RuneLingoDB.relayEnabled = enabled
    local available = relay.Configure(RuneLingoDB)
    if not available then
        RuneLingoDB.relayEnabled = false
    end
    updateHome()
    return available
end

local function changeRelay(active)
    if not setRelay(active) then
        printStatus(L.relayUnavailable)
    else
        printStatus(relayPauseMessage() or (RuneLingoDB.relayEnabled and L.relayOn or L.relayOff))
    end
end

local function moveRelay()
    if not relay.BeginPlacement() then
        printStatus(relayPauseMessage() or L.relayMoveUnavailable)
        return false
    end
    panel:Hide()
    ns.RelaySettings.Hide()
    printStatus(L.relayMove)
    return true
end

local function testRelay()
    return relayPauseMessage() or (relay.Test() and L.relayTest or L.relayBusy)
end

local relayActions = {
    toggle = function() changeRelay(not RuneLingoDB.relayEnabled) end,
    test = testRelay,
    move = moveRelay,
    pauseMessage = relayPauseMessage,
    back = function() panel:Show() end,
}

local function openRelaySettings()
    relay.CancelPlacement()
    panel:Hide()
    ns.RelaySettings.Show(RuneLingoDB, registeredChat, relayActions)
end

relayButton:SetScript("OnClick", openRelaySettings)

local function togglePanel()
    if ns.RelaySettings.IsShown() then
        ns.RelaySettings.Hide()
    elseif panel:IsShown() then
        panel:Hide()
    else
        panel:Show()
    end
end

local minimapButton
local function addMinimapButton()
    if minimapButton or not Minimap then return end
    local button = CreateFrame("Button", "RuneLingoMinimapButton", UIParent)
    minimapButton = button
    local angle = RuneLingoDB.minimapAngle
    if type(angle) ~= "number" or angle ~= angle or math.abs(angle) > math.pi then
        angle = math.pi
    end
    local dragging, skipClick = false, false

    local function position()
        local scale = Minimap:GetEffectiveScale() / button:GetEffectiveScale()
        local radiusX, radiusY = Minimap:GetWidth() * scale / 2, Minimap:GetHeight() * scale / 2
        button:ClearAllPoints()
        button:SetPoint("CENTER", Minimap, "CENTER", math.cos(angle) * radiusX, math.sin(angle) * radiusY)
    end

    local function moveToCursor()
        local centerX, centerY = Minimap:GetCenter()
        local width, height = Minimap:GetSize()
        if not centerX or not centerY or width <= 0 or height <= 0 then return end
        local scale = Minimap:GetEffectiveScale()
        local x, y = GetCursorPosition()
        local dx, dy = (x / scale - centerX) / width, (y / scale - centerY) / height
        if dx == 0 and dy == 0 then return end
        angle = math.atan2(dy, dx)
        position()
    end

    local function finishDrag()
        if not dragging then return end
        dragging = false
        button:SetScript("OnUpdate", nil)
        RuneLingoDB.minimapAngle = angle
    end

    button:SetSize(31, 31)
    button:SetFrameStrata("HIGH")
    button:SetClampedToScreen(true)
    button:EnableMouse(true)
    button:RegisterForClicks("LeftButtonUp")
    button:RegisterForDrag("LeftButton")
    button:SetHighlightTexture(136477, "ADD")
    local background = button:CreateTexture(nil, "BACKGROUND")
    background:SetSize(24, 24)
    background:SetPoint("CENTER")
    background:SetTexture(136467)
    background:SetVertexColor(0.25, 0.38, 0.50)
    local border = button:CreateTexture(nil, "OVERLAY")
    border:SetSize(50, 50)
    border:SetPoint("TOPLEFT")
    border:SetTexture(136430)
    drawPath(button, rune, 1.55, 15, 2.2)
    button:SetScript("OnMouseDown", function() skipClick = false end)
    button:SetScript("OnClick", function()
        if not dragging and not skipClick then togglePanel() end
    end)
    button:SetScript("OnDragStart", function()
        dragging, skipClick = true, true
        GameTooltip:Hide()
        moveToCursor()
        button:SetScript("OnUpdate", moveToCursor)
    end)
    button:SetScript("OnDragStop", function()
        if dragging then moveToCursor() end
        finishDrag()
    end)
    button:SetScript("OnHide", finishDrag)
    button:SetScript("OnEnter", function(self)
        if dragging then return end
        GameTooltip:SetOwner(self, "ANCHOR_LEFT")
        GameTooltip:SetText("RuneLingo")
        GameTooltip:AddLine(L.minimapHelp, 1, 1, 1, true)
        GameTooltip:Show()
    end)
    button:SetScript("OnLeave", function() GameTooltip:Hide() end)
    Minimap:HookScript("OnShow", function()
        position()
        button:Show()
    end)
    Minimap:HookScript("OnHide", function() button:Hide() end)
    Minimap:HookScript("OnSizeChanged", position)
    position()
    button:SetShown(Minimap:IsVisible())
end

local events = CreateFrame("Frame")
events:RegisterEvent("ADDON_LOADED")
events:SetScript("OnEvent", function(self, event, ...)
    local message, author = ...
    if event == "ADDON_LOADED" then
        if message ~= addonName then return end
        RuneLingoDB = type(RuneLingoDB) == "table" and RuneLingoDB or {}
        ns.RelayChannels.Initialize(RuneLingoDB)
        setRelay(RuneLingoDB.relayEnabled == true)
        addMinimapButton()
        self:UnregisterEvent("ADDON_LOADED")
        for _, chatEvent in ipairs(ns.RelayChannels.Events) do
            registeredChat[chatEvent] = pcall(self.RegisterEvent, self, chatEvent)
        end
        for _, updateEvent in ipairs({ "CHANNEL_UI_UPDATE", "CHAT_MSG_CHANNEL_NOTICE", "PLAYER_ENTERING_WORLD",
            "CLUB_ADDED", "CLUB_REMOVED", "CLUB_STREAM_ADDED", "CLUB_STREAM_REMOVED" }) do
            pcall(self.RegisterEvent, self, updateEvent)
        end
        return
    end
    if not registeredChat[event] then
        if event == "PLAYER_ENTERING_WORLD" then addMinimapButton() end
        ns.RelaySettings.Refresh()
        return
    end
    local index = select(8, ...)
    local senderGuid = select(12, ...)
    relay.Receive(event, author, message, select(11, ...), index, senderGuid)

end)

SLASH_RUNELINGO1 = "/runelingo"
SlashCmdList.RUNELINGO = function(input)
    if input:match("^%s*chat%s*$") then
        toggleChat()
        return
    end
    local action = input:match("^%s*relay%s+(%S+)%s*$")
    if action == "on" or action == "off" then
        changeRelay(action == "on")
        ns.RelaySettings.Refresh()
        return
    elseif action == "left" or action == "right" then
        relay.SetCorner(action == "right")
        printStatus(L.relayCorner)
        return
    elseif action == "move" then
        moveRelay()
        return
    elseif action == "test" then
        printStatus(testRelay())
        return
    elseif action == "status" then
        local running, queued, sent, dropped = relay.Status()
        printStatus(relayPauseMessage() or (running and L.relayOn or L.relayOff))
        printStatus(L.relayCounts:format(queued, sent, dropped))
        return
    elseif input:match("^%s*relay%s*$") then
        openRelaySettings()
        return
    elseif action then
        printStatus("/runelingo relay on|off|move|test|left|right|status")
        return
    end
    if input:match("^%s*add%s") or input:match("^%s*add%s*$") then
        printStatus(L.glossaryMoved)
    else
        togglePanel()
    end
end

local addonName, ns = ...
local ru = GetLocale() == "ruRU"
local L = ru and {
    hint = "Подсказка словаря · EN → RU",
    waiting = "Ожидание сообщения со словарным термином.",
    toggle = "Словарь для /s, группы и гильдии",
    test = "Пример",
    copyOwn = "Выделить моё /s",
    added = "Термин сохранён.",
    usage = "/runelingo add <слово> <подсказка>",
    minimapHelp = "Клик — открыть. Перетаскивание — переместить по ободу.",
    relayOn = "Pixel Relay включён. Проверьте сигнал в Companion.",
    relayOff = "Pixel Relay выключен.",
    relayUnavailable = "Pixel Relay недоступен в этом клиенте.",
    relayTest = "Тест поставлен в очередь. Проверьте строку [Test] в Companion.",
    relayBusy = "Тест недоступен. Проверьте, включена ли полоса и разрешён ли обычный чат.",
    relayCorner = "Полоса перемещена в угол. Companion найдёт её при передаче.",
    relayMove = "Перетащите полосу мышью. Отпустите для сохранения, правый клик — отмена.",
    relayMoveUnavailable = "Сначала включите Pixel Relay. Полосу можно перемещать в обычном игровом режиме.",
    relayCounts = "В очереди %d, показано %d, отброшено %d.",
} or {
    hint = "Dictionary hint · EN → RU",
    waiting = "Waiting for a message with a dictionary term.",
    toggle = "Dictionary for /s, party and guild",
    test = "Example",
    copyOwn = "Select my /s",
    added = "Term saved.",
    usage = "/runelingo add <word> <hint>",
    minimapHelp = "Click to open. Drag to move along the rim.",
    relayOn = "Pixel Relay is on. Check the signal in Companion.",
    relayOff = "Pixel Relay is off.",
    relayUnavailable = "Pixel Relay is unavailable on this client.",
    relayTest = "Test queued. Look for the [Test] line in Companion.",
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
local registeredChat = {}
local dictionaryEvents = { CHAT_MSG_SAY = true, CHAT_MSG_PARTY = true,
    CHAT_MSG_PARTY_LEADER = true, CHAT_MSG_GUILD = true }

local function safeLabel(text)
    return (text:gsub("|", "||"))
end

local panel = CreateFrame("Frame", nil, UIParent, "BackdropTemplate")
panel:SetSize(390, 268)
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

local title = panel:CreateFontString(nil, "OVERLAY", "GameFontNormalLarge")
title:SetPoint("TOPLEFT", 17, -17)
title:SetText("RuneLingo")

local close = CreateFrame("Button", nil, panel, "UIPanelCloseButton")
close:SetPoint("TOPRIGHT", -3, -3)
close:SetScript("OnClick", function() panel:Hide() end)

local function toggleChat()
    panel:Hide()
    ns.RelaySettings.Hide()
    ns.ChatWindow.Toggle(RuneLingoDB)
end

local chatButton = CreateFrame("Button", nil, panel, "UIPanelButtonTemplate")
chatButton:SetSize(80, 22)
chatButton:SetPoint("TOPRIGHT", -38, -12)
chatButton:SetText(ru and "Чат" or "Chat")
chatButton:SetScript("OnClick", toggleChat)

local enabled = CreateFrame("CheckButton", nil, panel, "UICheckButtonTemplate")
enabled:SetPoint("TOPLEFT", 11, -42)
local enabledLabel = panel:CreateFontString(nil, "OVERLAY", "GameFontHighlight")
enabledLabel:SetPoint("LEFT", enabled, "RIGHT", 4, 0)
enabledLabel:SetText(L.toggle)

local function bodyText(template, y)
    local label = panel:CreateFontString(nil, "OVERLAY", template)
    label:SetPoint("TOPLEFT", 17, y)
    label:SetPoint("RIGHT", panel, "RIGHT", -17, 0)
    label:SetHeight(43)
    label:SetJustifyH("LEFT")
    label:SetJustifyV("TOP")
    return label
end

local original = bodyText("GameFontHighlight", -88)
local mode = panel:CreateFontString(nil, "OVERLAY", "GameFontNormalSmall")
mode:SetPoint("TOPLEFT", 17, -133)
mode:SetText(L.hint)
local hint = bodyText("GameFontHighlight", -150)
hint:SetText(L.waiting)

local function showHint(text, author)
    if not ns.IsPlainString(text) or not ns.IsPlainString(author) then
        return
    end
    local translated = ns.TranslateDictionary(text, RuneLingoDB.terms)
    if translated then
        original:SetText(safeLabel(author .. ": " .. text))
        hint:SetText(safeLabel(translated))
    end
end

local testButton = CreateFrame("Button", nil, panel, "UIPanelButtonTemplate")
testButton:SetSize(94, 24)
testButton:SetPoint("BOTTOMRIGHT", -14, 12)
testButton:SetText(L.test)
testButton:SetScript("OnClick", function() showHint("LFG tank, PST.", "RuneLingo") end)

local lastOwnSay
local copyField = CreateFrame("EditBox", nil, panel, "InputBoxTemplate")
copyField:SetPoint("BOTTOMLEFT", 22, 46)
copyField:SetPoint("BOTTOMRIGHT", -20, 46)
copyField:SetHeight(24)
copyField:SetAutoFocus(false)
copyField:SetScript("OnEscapePressed", function(self) self:Hide() end)
copyField:SetScript("OnHide", function(self) self:ClearFocus() end)
copyField:Hide()

local copyButton = CreateFrame("Button", nil, panel, "UIPanelButtonTemplate")
copyButton:SetSize(135, 24)
copyButton:SetPoint("RIGHT", testButton, "LEFT", -7, 0)
copyButton:SetText(L.copyOwn)
copyButton:Disable()
copyButton:SetScript("OnClick", function()
    if not lastOwnSay then return end
    copyField:SetText(lastOwnSay)
    copyField:Show()
    copyField:SetFocus()
    copyField:HighlightText()
end)

local relayButton = CreateFrame("Button", nil, panel, "UIPanelButtonTemplate")
relayButton:SetSize(112, 24)
relayButton:SetPoint("BOTTOMLEFT", 14, 12)
relayButton:SetText("Pixel Relay")

local function setRelay(enabled)
    RuneLingoDB.relayEnabled = enabled
    local available = relay.Configure(RuneLingoDB)
    if not available then
        RuneLingoDB.relayEnabled = false
    end
    return available
end

local function changeRelay(active)
    if not setRelay(active) then
        printStatus(L.relayUnavailable)
    else
        printStatus(RuneLingoDB.relayEnabled and L.relayOn or L.relayOff)
    end
end

local function moveRelay()
    if not relay.BeginPlacement() then
        printStatus(L.relayMoveUnavailable)
        return false
    end
    panel:Hide()
    ns.RelaySettings.Hide()
    printStatus(L.relayMove)
    return true
end

local function testRelay()
    printStatus(relay.Test() and L.relayTest or L.relayBusy)
end

local relayActions = {
    toggle = function() changeRelay(not RuneLingoDB.relayEnabled) end,
    move = moveRelay,
    test = testRelay,
    back = function() panel:Show() end,
}

local function openRelaySettings()
    relay.CancelPlacement()
    panel:Hide()
    ns.RelaySettings.Show(RuneLingoDB, registeredChat, relayActions)
end

relayButton:SetScript("OnClick", openRelaySettings)

enabled:SetScript("OnClick", function(self)
    RuneLingoDB.enabled = self:GetChecked() and true or false
    if not RuneLingoDB.enabled then
        lastOwnSay = nil
        copyButton:Disable()
        copyField:SetText("")
        copyField:Hide()
    end
end)

local function togglePanel()
    if ns.RelaySettings.IsShown() then
        ns.RelaySettings.Hide()
    elseif panel:IsShown() then
        panel:Hide()
    else
        panel:Show()
    end
end

local function drawMark(button)
    local function drawPath(points, closed)
        local previous = points[1]
        local count = #points + (closed and 1 or 0)
        for index = 2, count do
            local point = points[index] or points[1]
            local line = button:CreateLine(nil, "ARTWORK")
            line:SetThickness(1.6)
            line:SetColorTexture(0.91, 0.75, 0.45, 1)
            line:SetStartPoint("CENTER", button, (previous[1] - 16) * 0.55, (16 - previous[2]) * 0.55)
            line:SetEndPoint("CENTER", button, (point[1] - 16) * 0.55, (16 - point[2]) * 0.55)
            previous = point
        end
    end

    drawPath({ { 5, 5 }, { 27, 5 }, { 29, 7 }, { 29, 23 }, { 27, 25 }, { 20, 25 },
        { 20, 30 }, { 13, 25 }, { 5, 25 }, { 3, 23 }, { 3, 7 } }, true)
    drawPath({ { 12, 21 }, { 12, 9 }, { 20, 13 }, { 12, 17 }, { 20, 21 } }, false)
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
    drawMark(button)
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
        RuneLingoDB.terms = type(RuneLingoDB.terms) == "table" and RuneLingoDB.terms or {}
        ns.RelayChannels.Initialize(RuneLingoDB)
        enabled:SetChecked(RuneLingoDB.enabled ~= false)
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
    if RuneLingoDB.enabled ~= false and dictionaryEvents[event] then
        if event == "CHAT_MSG_SAY" and ns.IsPlainString(message) and ns.IsPlainString(author) then
            local playerGuid = UnitGUID("player")
            if ns.IsPlainString(senderGuid) and ns.IsPlainString(playerGuid) and senderGuid == playerGuid then
                lastOwnSay = message
                copyButton:Enable()
            end
        end
        showHint(message, author)
    end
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
        testRelay()
        return
    elseif action == "status" then
        local running, queued, sent, dropped = relay.Status()
        printStatus(running and L.relayOn or L.relayOff)
        printStatus(L.relayCounts:format(queued, sent, dropped))
        return
    elseif input:match("^%s*relay%s*$") then
        openRelaySettings()
        return
    elseif action then
        printStatus("/runelingo relay on|off|move|test|left|right|status")
        return
    end
    local term, translation = input:match("^%s*add%s+([%w_]+)%s+(.+)$")
    if term and #term <= 40 and #translation <= 160 then
        RuneLingoDB.terms[term:lower()] = translation
        printStatus(L.added)
    elseif input:match("^%s*add") then
        printStatus(L.usage)
    else
        togglePanel()
    end
end

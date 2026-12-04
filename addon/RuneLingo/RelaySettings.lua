local _, ns = ...
local settings = {}
ns.RelaySettings = settings
local ru = GetLocale() == "ruRU"
local function T(russian, english) return ru and russian or english end

local panel, rows, list, toggle, move, test, testStatus, target
local database, registered, actions
local testResult, statusElapsed

local function refreshStatus()
    local active = database.relayEnabled == true
    local paused = active and actions.pauseMessage()
    if paused or not active then testResult = nil end
    move:SetEnabled(active and not paused)
    test:SetEnabled(active and not paused)
    testStatus:SetText(paused or testResult or "")
end

local function refreshButtons()
    toggle:SetText(database.relayEnabled and T("Выключить", "Turn off") or T("Включить", "Turn on"))
    refreshStatus()
end

local function saveTarget()
    local name = ns.RelayChannels.WhisperName(target:GetText())
    target:SetText(name)
    if database.relayWhisperTarget ~= name then
        database.relayWhisperTarget = name
        ns.PixelRelay.ResetQueue()
    end
end

function settings.Refresh()
    if not panel or not panel:IsShown() then return end
    local choices = ns.RelayChannels.List(registered, ru)
    for index, choice in ipairs(choices) do
        local row = rows[index]
        if not row then
            row = CreateFrame("CheckButton", nil, list, "UICheckButtonTemplate")
            row:SetPoint("TOPLEFT", 0, -(index - 1) * 27)
            local label = row:CreateFontString(nil, "OVERLAY", "GameFontHighlight")
            label:SetPoint("LEFT", row, "RIGHT", 3, 0)
            label:SetWidth(359)
            label:SetJustifyH("LEFT")
            label:SetWordWrap(false)
            row.label = label
            row:SetScript("OnClick", function(self)
                database.relayChannels[self.key] = self:GetChecked() and true or false
                ns.PixelRelay.ResetQueue()
            end)
            rows[index] = row
        end
        row.key = choice.key
        row.label:SetText((choice.label:gsub("|", "||")))
        row:SetChecked(database.relayChannels[choice.key] == true)
        row:Show()
    end
    for index = #choices + 1, #rows do rows[index]:Hide() end
    list:SetHeight(math.max(1, #choices * 27))
    refreshButtons()
end

local function button(text, width, x, onClick)
    local result = CreateFrame("Button", nil, panel, "UIPanelButtonTemplate")
    result:SetSize(width, 25)
    result:SetPoint("TOPLEFT", x, -49)
    result:SetText(text)
    result:SetScript("OnClick", onClick)
    return result
end

local function label(text, y, template)
    local result = panel:CreateFontString(nil, "OVERLAY", template or "GameFontHighlight")
    result:SetPoint("TOPLEFT", 16, y)
    result:SetText(text)
    return result
end

local function createPanel()
    panel = CreateFrame("Frame", nil, UIParent, "BackdropTemplate")
    ns.RelaySettingsPanel = panel
    panel:SetSize(448, 445)
    panel:SetPoint("CENTER")
    panel:SetFrameStrata("DIALOG")
    panel:EnableMouse(true)
    panel:SetClampedToScreen(true)
    panel:SetBackdrop({ bgFile = "Interface/Buttons/WHITE8X8", edgeFile = "Interface/Buttons/WHITE8X8", edgeSize = 1 })
    panel:SetBackdropColor(0.034, 0.060, 0.094, 0.98)
    panel:SetBackdropBorderColor(0.62, 0.45, 0.24, 1)
    panel:Hide()

    label("Pixel Relay", -16, "GameFontNormalLarge")
    local close = CreateFrame("Button", nil, panel, "UIPanelCloseButton")
    close:SetPoint("TOPRIGHT", -3, -3)
    close:SetScript("OnClick", function() panel:Hide() end)
    local back = CreateFrame("Button", nil, panel, "UIPanelButtonTemplate")
    back:SetSize(85, 23)
    back:SetPoint("RIGHT", close, "LEFT", -5, 0)
    back:SetText(T("Назад", "Back"))
    back:SetScript("OnClick", function()
        panel:Hide()
        actions.back()
    end)
    toggle = button("", 98, 16, function()
        actions.toggle()
        testResult = nil
        refreshButtons()
    end)
    move = button(T("Переместить полосу", "Move strip"), 156, 122, function()
        if actions.move() then panel:Hide() end
    end)
    test = button(T("Тест сигнала", "Test signal"), 126, 286, function()
        testResult = actions.test()
        refreshStatus()
    end)
    testStatus = label("", -82, "GameFontHighlightSmall")
    testStatus:SetWidth(415)
    testStatus:SetJustifyH("LEFT")

    label(T("Имя собеседника в WoW", "WoW whisper recipient"), -117)
    target = CreateFrame("EditBox", nil, panel, "InputBoxTemplate")
    target:SetPoint("TOPLEFT", 22, -138)
    target:SetSize(397, 24)
    target:SetMaxLetters(240)
    target:SetAutoFocus(false)
    target:SetScript("OnEditFocusLost", saveTarget)
    target:SetScript("OnEnterPressed", function(self) self:ClearFocus() end)
    target:SetScript("OnEscapePressed", function(self)
        self:SetText(database.relayWhisperTarget)
        self:ClearFocus()
    end)
    panel:SetScript("OnHide", function() target:ClearFocus() end)
    panel:SetScript("OnUpdate", function(_, elapsed)
        statusElapsed = statusElapsed + elapsed
        if statusElapsed >= 0.25 then
            statusElapsed = 0
            refreshStatus()
        end
    end)

    label(T("Каналы для передачи", "Channels to relay"), -176, "GameFontNormal")
    local scroll = CreateFrame("ScrollFrame", nil, panel, "UIPanelScrollFrameTemplate")
    scroll:SetPoint("TOPLEFT", 13, -199)
    scroll:SetPoint("BOTTOMRIGHT", -32, 13)
    list = CreateFrame("Frame", nil, scroll)
    list:SetSize(400, 1)
    scroll:SetScrollChild(list)
    rows = {}
end

function settings.IsShown()
    return panel and panel:IsShown()
end

function settings.Hide()
    if settings.IsShown() then panel:Hide() end
end

function settings.Show(db, available, callbacks)
    if not panel then createPanel() end
    if settings.IsShown() then return end
    database, registered, actions = db, available, callbacks
    testResult, statusElapsed = nil, 0
    target:SetText(database.relayWhisperTarget)
    panel:Show()
    settings.Refresh()
end

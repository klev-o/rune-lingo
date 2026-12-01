local _, ns = ...
local chat = {}
ns.ChatWindow = chat

local ru = GetLocale() == "ruRU"
local frame, settings, languageMenu, opacityPanel, opacitySlider, fontLabel, fontWeightButton
local adjusting = false
local headerHeight, bottomInset, sideInset = 28, 69, 3
local latestSize, latestGap = 18, 2
local messageBottomInset = bottomInset + latestSize + latestGap
local opacityPanelHeight = 38
local scrollCount, scrollReset = 0, 0
local minWidth, minHeight = 394, 202
local panelNames = { "AuctionFrame", "AuctionHouseFrame", "TradeFrame", "GossipFrame", "QuestFrame", "MerchantFrame",
    "BankFrame", "MailFrame", "GarrisonCapacitiveDisplayFrame", "ItemTextFrame", "LootFrame", "WorldMapFrame", "GameMenuFrame",
    "SettingsPanel", "StaticPopup1", "StaticPopup2", "StaticPopup3", "StaticPopup4", "ContainerFrameCombinedBags",
    "GameTooltip", "DropDownList1", "DropDownList2" }
local languages = { "Русский", "English", "Deutsch", "Français", "Español", "Português",
    "Italiano", "Polski", "Українська", "简体中文", "한국어", "日本語" }

local function clamp(value, maximum)
    return math.max(0, math.min(value, maximum))
end

local function scaled(value, total, fallback)
    if type(value) ~= "number" or value ~= value then return fallback end
    return clamp(value, 1) * total
end

local function position()
    local width, height = UIParent:GetSize()
    local saved = type(settings.chatWindow) == "table" and settings.chatWindow or {}
    local w = math.min(width, math.max(minWidth, scaled(saved.width, width, 440)))
    local h = math.min(height, math.max(minHeight, scaled(saved.height, height, 250)))
    frame:ClearAllPoints()
    frame:SetSize(w, h)
    frame:SetPoint("TOPLEFT", UIParent, "TOPLEFT",
        clamp(scaled(saved.x, width, 18), width - w), -clamp(scaled(saved.y, height, height - h - 55), height - h))
end

local function fontSize()
    local size = tonumber(settings.chatFontSize)
    if size and size == size then
        return math.floor(math.max(12, math.min(size, 30)))
    end

    local standardChat = DEFAULT_CHAT_FRAME or ChatFrame1
    if standardChat and standardChat.GetFont then
        local _, nativeSize = standardChat:GetFont()
        if type(nativeSize) == "number" and nativeSize > 0 then
            return nativeSize * standardChat:GetEffectiveScale() / UIParent:GetEffectiveScale()
        end
    end
    return 18
end

local function updateFontLabel(size)
    local text = tostring(math.floor(size + 0.5))
    if fontLabel:GetText() ~= text then fontLabel:SetText(text) end
end

local function targetLanguage()
    local index = settings.draftLanguage
    return type(index) == "number" and languages[index] and index or 2
end

local function button(parent, label, width, height)
    local control = CreateFrame("Button", nil, parent, "UIPanelButtonTemplate")
    control:SetSize(width, height)
    control:SetText(label)
    return control
end

local function backgroundOpacity()
    local opacity = tonumber(settings.chatBackgroundOpacity) or 88
    if opacity ~= opacity then return 88 end
    return math.floor(clamp(opacity, 100) + 0.5)
end

local function createOpacityControls()
    local toggle = button(frame, "", 88, 20)
    toggle:SetPoint("TOPRIGHT", -157, -4)
    opacityPanel = CreateFrame("Frame", nil, frame, "BackdropTemplate")
    opacityPanel:SetPoint("TOPLEFT", frame, "TOPLEFT", 3, -headerHeight)
    opacityPanel:SetPoint("TOPRIGHT", frame, "TOPRIGHT", -3, -headerHeight)
    opacityPanel:SetHeight(opacityPanelHeight)
    opacityPanel:SetBackdrop({ bgFile = "Interface/Buttons/WHITE8X8" })
    opacityPanel:SetBackdropColor(0.034, 0.060, 0.094, 1)
    opacityPanel:Hide()

    local label = opacityPanel:CreateFontString(nil, "OVERLAY", "GameFontHighlightSmall")
    label:SetPoint("LEFT", 10, 0)
    label:SetText(ru and "Непрозрачность фона" or "Background opacity")
    opacitySlider = CreateFrame("Slider", nil, opacityPanel, "BackdropTemplate")
    opacitySlider:SetPoint("LEFT", label, "RIGHT", 12, 0)
    opacitySlider:SetPoint("RIGHT", -12, 0)
    opacitySlider:SetHeight(12)
    opacitySlider:EnableMouse(true)
    opacitySlider:SetOrientation("HORIZONTAL")
    opacitySlider:SetMinMaxValues(0, 100)
    opacitySlider:SetValueStep(1)
    opacitySlider:SetObeyStepOnDrag(true)
    opacitySlider:SetThumbTexture("Interface/Buttons/UI-SliderBar-Button-Horizontal")
    opacitySlider:SetBackdrop({ bgFile = "Interface/Buttons/WHITE8X8", edgeFile = "Interface/Buttons/WHITE8X8", edgeSize = 1 })
    opacitySlider:SetBackdropColor(0.12, 0.16, 0.22, 1)
    opacitySlider:SetBackdropBorderColor(0.62, 0.45, 0.24, 1)

    local function apply(value)
        settings.chatBackgroundOpacity = math.floor(value + 0.5)
        frame:SetBackdropColor(0.034, 0.060, 0.094, settings.chatBackgroundOpacity / 100)
        toggle:SetText((ru and "Фон " or "BG ") .. settings.chatBackgroundOpacity .. "%")
    end
    opacitySlider:SetScript("OnValueChanged", function(_, value) apply(value) end)
    apply(backgroundOpacity())
    toggle:SetScript("OnClick", function()
        if opacityPanel:IsShown() then
            opacityPanel:Hide()
        else
            opacitySlider:SetValue(backgroundOpacity())
            opacityPanel:Show()
        end
    end)
end

local function updateFontWeightButton()
    if settings.chatFontBold == true then
        fontWeightButton:LockHighlight()
    else
        fontWeightButton:UnlockHighlight()
    end
end

local function createDraftControls()
    local draft = CreateFrame("EditBox", nil, frame, "InputBoxTemplate")
    draft:SetPoint("BOTTOMLEFT", 13, 43)
    draft:SetPoint("BOTTOMRIGHT", -13, 43)
    draft:SetHeight(22)
    draft:SetAutoFocus(false)
    draft:SetScript("OnEscapePressed", function(self) self:ClearFocus() end)
    draft:SetScript("OnEnterPressed", function(self) self:ClearFocus() end)

    local languageButton = button(frame, languages[targetLanguage()], 93, 23)
    languageButton:SetPoint("BOTTOMLEFT", 8, 14)
    local translate = button(frame, ru and "Перевести" or "Translate", 87, 23)
    translate:SetPoint("LEFT", languageButton, "RIGHT", 5, 0)
    local copy = button(frame, ru and "Копировать" or "Copy", 96, 23)
    copy:SetPoint("LEFT", translate, "RIGHT", 5, 0)
    local clear = button(frame, ru and "Очистить" or "Clear", 78, 23)
    clear:SetPoint("LEFT", copy, "RIGHT", 5, 0)
    local status = frame:CreateFontString(nil, "OVERLAY", "GameFontHighlightSmall")
    status:SetPoint("BOTTOMLEFT", 9, 2)
    status:SetPoint("BOTTOMRIGHT", -22, 2)
    status:SetJustifyH("LEFT")
    status:SetText(ru and "Для перевода включите Pixel Relay в Companion." or "For translations, start Pixel Relay in Companion.")

    languageMenu = CreateFrame("Frame", nil, frame, "BackdropTemplate")
    languageMenu:SetPoint("BOTTOMLEFT", frame, "BOTTOMLEFT", 5, bottomInset)
    languageMenu:SetSize(344, 101)
    languageMenu:SetBackdrop({ bgFile = "Interface/Buttons/WHITE8X8" })
    languageMenu:SetBackdropColor(0.034, 0.060, 0.094, 1)
    languageMenu:Hide()
    languageButton:SetScript("OnClick", function()
        if languageMenu:IsShown() then languageMenu:Hide() else languageMenu:Show() end
    end)
    for index, name in ipairs(languages) do
        local choice = button(languageMenu, name, 109, 22)
        choice:SetPoint("TOPLEFT", 5 + (index - 1) % 3 * 113, -4 - math.floor((index - 1) / 3) * 24)
        choice:SetScript("OnClick", function()
            settings.draftLanguage = index
            languageButton:SetText(name)
            languageMenu:Hide()
        end)
    end
    local function submit(copyOnly)
        local result = ns.PixelRelay.SubmitDraft(targetLanguage(), draft:GetText(), copyOnly)
        local messages = ru and {
            queued = "Запрос отправлен в Companion.", empty = "Введите черновик.",
            invalid = "Введите одну строку без команды чата.", long = "Сократите черновик.",
            unavailable = "Pixel Relay недоступен."
        } or {
            queued = "Request sent to Companion.", empty = "Enter a draft.",
            invalid = "Enter one line without a chat command.", long = "Shorten the draft.",
            unavailable = "Pixel Relay is unavailable."
        }
        status:SetText(messages[result])
        if result == "queued" then draft:ClearFocus(); languageMenu:Hide() end
    end
    translate:SetScript("OnClick", function() submit(false) end)
    copy:SetScript("OnClick", function() submit(true) end)
    clear:SetScript("OnClick", function()
        local queued = ns.PixelRelay.ClearDraft()
        draft:SetText("")
        draft:ClearFocus()
        languageMenu:Hide()
        status:SetText(queued and (ru and "Черновик очищен." or "Draft cleared.")
            or (ru and "Полоса недоступна для очистки перевода." or "Pixel Relay unavailable to clear the translation."))
    end)

end

local function createLatestButton()
    local latest = button(frame, "", latestSize, latestSize)
    latest:SetPoint("BOTTOMRIGHT", frame, "BOTTOMRIGHT", -sideInset, bottomInset)
    for _, y in ipairs({ 3, -2 }) do
        for _, x in ipairs({ -4, 4 }) do
            local line = latest:CreateLine(nil, "OVERLAY")
            line:SetThickness(1.3)
            line:SetColorTexture(0.94, 0.79, 0.49, 1)
            line:SetStartPoint("CENTER", latest, x, y)
            line:SetEndPoint("CENTER", latest, 0, y - 3)
        end
    end
    latest:SetScript("OnEnter", function(self)
        GameTooltip:SetOwner(self, "ANCHOR_TOPLEFT")
        GameTooltip:SetText(ru and "К новым сообщениям" or "Jump to latest messages")
        GameTooltip:Show()
    end)
    latest:SetScript("OnLeave", function() GameTooltip:Hide() end)
    latest:SetScript("OnClick", function()
        scrollCount = 0
        scrollReset = (scrollReset + 1) % 65536
        ns.PixelRelay.SendScroll()
    end)
end

local function geometry()
    local width, height = UIParent:GetSize()
    local left, top = frame:GetLeft(), frame:GetTop()
    local originX, originY = UIParent:GetLeft(), UIParent:GetTop()
    if not left or not top or not originX or not originY or width <= 0 or height <= 0 then return end
    return left - originX, originY - top, width, height
end

local function stopAdjusting()
    if not adjusting then return end
    frame:StopMovingOrSizing()
    adjusting = false
    local x, y, width, height = geometry()
    if x then
        local w, h = frame:GetSize()
        settings.chatWindow = { x = x / width, y = y / height, width = w / width, height = h / height }
        frame:SetUserPlaced(false)
        position()
    end
end

local function createWindow()
    frame = CreateFrame("Frame", nil, UIParent, "BackdropTemplate")
    frame:Hide()
    frame:SetFrameStrata("LOW")
    frame:SetClampedToScreen(true)
    frame:SetMovable(true)
    frame:SetResizable(true)
    frame:SetResizeBounds(minWidth, minHeight)
    frame:SetBackdrop({ bgFile = "Interface/Buttons/WHITE8X8", edgeFile = "Interface/Buttons/WHITE8X8", edgeSize = 1 })
    frame:SetBackdropBorderColor(0.62, 0.45, 0.24, 1)

    local messageArea = CreateFrame("Frame", nil, frame)
    messageArea:SetPoint("TOPLEFT", frame, "TOPLEFT", sideInset, -headerHeight)
    messageArea:SetPoint("BOTTOMRIGHT", frame, "BOTTOMRIGHT", -sideInset, messageBottomInset)
    if messageArea.SetMouseMotionEnabled then messageArea:SetMouseMotionEnabled(true) end
    messageArea:EnableMouseWheel(true)
    messageArea:SetScript("OnMouseWheel", function(_, delta)
        if not adjusting and delta ~= 0 then
            scrollCount = (scrollCount + (delta > 0 and 1 or -1)) % 65536
            ns.PixelRelay.SendScroll()
        end
    end)
    frame:SetScript("OnHide", function()
        stopAdjusting()
        if languageMenu then languageMenu:Hide() end
        if opacityPanel then opacityPanel:Hide() end
        if chat.OnVisibilityChanged then chat.OnVisibilityChanged() end
    end)
    frame:SetScript("OnShow", function()
        if chat.OnVisibilityChanged then chat.OnVisibilityChanged() end
    end)
    UIParent:HookScript("OnSizeChanged", function()
        if frame:IsShown() and not adjusting then position() end
    end)

    local header = CreateFrame("Frame", nil, frame)
    header:SetPoint("TOPLEFT")
    header:SetPoint("TOPRIGHT", -249, 0)
    header:SetHeight(headerHeight)
    header:EnableMouse(true)
    header:RegisterForDrag("LeftButton")
    header:SetScript("OnDragStart", function()
        adjusting = true
        frame:StartMoving()
    end)
    header:SetScript("OnDragStop", stopAdjusting)

    local title = header:CreateFontString(nil, "OVERLAY", "GameFontNormal")
    title:SetPoint("LEFT", 10, 0)
    title:SetText(ru and "Чат RuneLingo" or "RuneLingo chat")

    local close = CreateFrame("Button", nil, frame, "UIPanelCloseButton")
    close:SetPoint("TOPRIGHT", -1, 1)
    close:SetScript("OnClick", function() frame:Hide() end)

    fontWeightButton = button(frame, "B", 30, 20)
    fontWeightButton:SetPoint("TOPRIGHT", -123, -4)
    fontWeightButton:SetScript("OnClick", function()
        settings.chatFontBold = settings.chatFontBold ~= true
        updateFontWeightButton()
    end)
    fontWeightButton:SetScript("OnEnter", function(self)
        GameTooltip:SetOwner(self, "ANCHOR_TOP")
        GameTooltip:SetText(ru and "Жирный шрифт" or "Bold text")
        GameTooltip:Show()
    end)
    fontWeightButton:SetScript("OnLeave", function() GameTooltip:Hide() end)

    fontLabel = button(frame, "", 28, 20)
    fontLabel:SetPoint("TOPRIGHT", -61, -4)
    fontLabel:SetScript("OnClick", function()
        settings.chatFontSize = nil
        updateFontLabel(fontSize())
    end)
    fontLabel:SetScript("OnEnter", function(self)
        GameTooltip:SetOwner(self, "ANCHOR_TOP")
        GameTooltip:SetText(ru and "Использовать размер стандартного чата" or "Match the standard chat size")
        GameTooltip:Show()
    end)
    fontLabel:SetScript("OnLeave", function() GameTooltip:Hide() end)
    for index, direction in ipairs({ -1, 1 }) do
        local sizeButton = button(frame, direction < 0 and "A-" or "A+", 30, 20)
        sizeButton:SetPoint("TOPRIGHT", index == 1 and -90 or -31, -4)
        sizeButton:SetScript("OnClick", function()
            settings.chatFontSize = math.max(12, math.min(math.floor(fontSize() + 0.5) + direction, 30))
            updateFontLabel(settings.chatFontSize)
        end)
    end

    local grip = CreateFrame("Button", nil, frame)
    grip:SetPoint("BOTTOMRIGHT", -2, 2)
    grip:SetSize(18, 16)
    grip:SetNormalTexture("Interface/ChatFrame/UI-ChatIM-SizeGrabber-Up")
    grip:SetHighlightTexture("Interface/ChatFrame/UI-ChatIM-SizeGrabber-Highlight")
    grip:SetScript("OnMouseDown", function(_, button)
        if button ~= "LeftButton" then return end
        adjusting = true
        frame:StartSizing("BOTTOMRIGHT")
    end)
    grip:SetScript("OnMouseUp", stopAdjusting)
    createOpacityControls()
    createDraftControls()
    createLatestButton()
end

function chat.Toggle(database)
    settings = database
    if frame and frame:IsShown() then
        frame:Hide()
        return
    end
    if not frame then createWindow() end
    updateFontLabel(fontSize())
    updateFontWeightButton()
    position()
    frame:Show()
end

function chat.IsShown()
    return frame and frame:IsShown() or false
end

local function occlusions(left, top, right, bottom, width, height)
    local originX, originY, originScale = UIParent:GetLeft(), UIParent:GetTop(), UIParent:GetEffectiveScale()
    local seen, cuts = {}, {}
    local function add(panel)
        if (type(panel) ~= "table" and type(panel) ~= "userdata") or panel == frame or seen[panel] or
            not panel.GetRect or not panel.IsVisible or (panel.IsForbidden and panel:IsForbidden()) or not panel:IsVisible() then return end
        seen[panel] = true
        local ok, x, y, w, h = pcall(panel.GetRect, panel)
        if not ok or not x or not y or not w or not h then return end
        if issecretvalue and (issecretvalue(x) or issecretvalue(y) or issecretvalue(w) or issecretvalue(h)) then return end
        local scale = panel:GetEffectiveScale() / originScale
        local x1, y1 = x * scale - originX, originY - (y + h) * scale
        local x2, y2 = x1 + w * scale, y1 + h * scale
        x1, y1, x2, y2 = math.max(left, x1), math.max(top, y1), math.min(right, x2), math.min(bottom, y2)
        if x1 >= x2 or y1 >= y2 then return end
        local cut = { math.floor(x1 / width * 10000), math.floor(y1 / height * 10000),
            math.ceil(x2 / width * 10000), math.ceil(y2 / height * 10000) }
        if #cuts < 13 then cuts[#cuts + 1] = cut
        else
            -- Merge extra panels into the last rectangle to keep the overlay state in one frame.
            local last = cuts[#cuts]
            last[1], last[2] = math.min(last[1], cut[1]), math.min(last[2], cut[2])
            last[3], last[4] = math.max(last[3], cut[3]), math.max(last[4], cut[4])
        end
    end
    for _, name in ipairs(panelNames) do add(_G[name]) end
    if UIPanelWindows then for name in pairs(UIPanelWindows) do add(_G[name]) end end
    for _, names in ipairs({ UIChildWindows or {}, UISpecialFrames or {} }) do
        for _, name in ipairs(names) do add(_G[name]) end
    end
    for index = 1, 13 do add(_G["ContainerFrame" .. index]) end
    add(ns.MainPanel)
    add(ns.RelaySettingsPanel)
    return cuts
end

function chat.GetOverlayBounds()
    if not frame or not frame:IsShown() or adjusting or (languageMenu and languageMenu:IsShown()) then return end
    local x, y, width, height = geometry()
    if not x then return end
    local w, h = frame:GetSize()
    local function coordinate(value, total)
        return math.floor(clamp(value / total, 1) * 10000 + 0.5)
    end
    local pixels = height
    if GetPhysicalScreenSize then
        local _, physicalHeight = GetPhysicalScreenSize()
        pixels = physicalHeight or pixels
    end
    local logicalSize = fontSize()
    updateFontLabel(logicalSize)
    local size = math.max(8, math.min(128, math.floor(logicalSize * pixels / height + 0.5)))
    local topInset = headerHeight + (opacityPanel:IsShown() and opacityPanelHeight or 0)
    local left, top, right, bottom = x + sideInset, y + topInset, x + w - sideInset, y + h - messageBottomInset
    return coordinate(left, width), coordinate(top, height), coordinate(right, width), coordinate(bottom, height),
        size, scrollCount, scrollReset, settings.chatFontBold == true, occlusions(left, top, right, bottom, width, height)
end

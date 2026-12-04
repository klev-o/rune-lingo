local ns = {}
local all = {}
local ui = {}
local nilMethod = function() end

local function fakeWidget()
    local widget = { scripts = {}, events = {}, labels = {}, lines = {} }
    return setmetatable(widget, {
        __index = function(self, method)
            return ui[method] or nilMethod
        end,
    })
end

function ui:SetText(text) self.text = text end
function ui:GetText() return self.text end
function ui:Show()
    local changed = not self:IsShown()
    self.shown = true
    if changed and self.scripts.OnShow then self.scripts.OnShow(self) end
end
function ui:Hide()
    local changed = self:IsShown()
    self.shown = false
    if changed and self.scripts.OnHide then self.scripts.OnHide(self) end
end
function ui:IsShown() return rawget(self, "shown") == true end
function ui:IsVisible()
    local parent = rawget(self, "parent")
    return self.shown and (not parent or parent:IsVisible())
end
function ui:GetRect()
    local rect = rawget(self, "rect")
    if rect then return unpack(rect) end
end
function ui:SetFrameStrata(strata) self.strata = strata end
function ui:SetScript(event, callback) self.scripts[event] = callback end
function ui:HookScript(event, callback) self.scripts[event] = callback end
function ui:SetPoint(point, relative, relativePoint, x, y)
    self.anchor = { point, relative, relativePoint, x, y }
end
function ui:SetSize(width, height) self.width, self.height = width, height end
function ui:SetBackdropColor(_, _, _, alpha) self.backdropAlpha = alpha end
function ui:GetLeft() return rawget(self, "left") or self.anchor[4] end
function ui:GetTop() return rawget(self, "top") or UIParent.top + self.anchor[5] end
function ui:StartMoving() self.moving = true end
function ui:StartSizing(point) self.moving = point end
function ui:StopMovingOrSizing() self.moving = false end
function ui:GetEffectiveScale() return rawget(self, "scale") or 1 end
function ui:GetWidth() return self.width end
function ui:GetHeight() return self.height end
function ui:GetSize() return self.width, self.height end
function ui:GetCenter() return self.x, self.y end
function ui:CreateTexture() return fakeWidget() end
function ui:RegisterEvent(event) self.events[event] = true end
function ui:UnregisterEvent(event) self.events[event] = nil end
function ui:GetFrameLevel() return 1 end
function ui:GetNormalTexture() return fakeWidget() end
function ui:SetChecked(checked) self.checked = checked end
function ui:GetChecked() return self.checked end
function ui:Enable() self.enabled = true end
function ui:Disable() self.enabled = false end
function ui:SetEnabled(enabled) self.enabled = enabled end
function ui:SetFocus() self.focused = true end
function ui:ClearFocus() self.focused = false end
function ui:HighlightText() self.highlighted = true end
function ui:LockHighlight() self.highlightLocked = true end
function ui:UnlockHighlight() self.highlightLocked = false end
function ui:CreateFontString()
    local label = fakeWidget()
    self.labels[#self.labels + 1] = label
    return label
end
function ui:CreateLine()
    local line = fakeWidget()
    self.lines[#self.lines + 1] = line
    return line
end
function ui:SetStartPoint(_, _, x, y) self.start = { x, y } end
function ui:SetEndPoint(_, _, x, y) self.finish = { x, y } end

function CreateFrame(kind, name, parent, template)
    local frame = fakeWidget()
    frame.kind = kind
    frame.name = name
    frame.parent = parent
    frame.template = template
    all[#all + 1] = frame
    return frame
end

SlashCmdList = {}
UIParent, Minimap, GameTooltip = fakeWidget(), nil, fakeWidget()
UIParent.width, UIParent.height, UIParent.left, UIParent.top = 1200, 900, 0, 900
UIParent:Show()
GetLocale = function() return "ruRU" end
issecretvalue = function(value) return value == "secret" end
assert(loadfile("addon/RuneLingo/ChatSafety.lua"))("RuneLingo", ns)
assert(loadfile("addon/RuneLingo/RelayChannels.lua"))("RuneLingo", ns)
assert(loadfile("addon/RuneLingo/PixelRelay.lua"))("RuneLingo", ns)
assert(loadfile("addon/RuneLingo/RelaySettings.lua"))("RuneLingo", ns)
assert(loadfile("addon/RuneLingo/ChatWindow.lua"))("RuneLingo", ns)
assert(loadfile("addon/RuneLingo/RuneLingo.lua"))("RuneLingo", ns)
local panel, events = all[1], all[#all]
local mark = all[2]
assert(mark.parent == panel and #mark.lines == 15 and panel.labels[1].anchor[2] == mark)
RuneLingoDB = { enabled = false }
events.scripts.OnEvent(events, "ADDON_LOADED", "RuneLingo")
assert(events.events.CHAT_MSG_GUILD)
assert(events.events.CHAT_MSG_PARTY)
assert(events.events.CHAT_MSG_SAY)
assert(events.events.CHAT_MSG_WHISPER and not RuneLingoDB.relayChannels.whisper)
assert(events.events.CHAT_MSG_CHANNEL and events.events.CHAT_MSG_YELL)
assert(not events.events.CHAT_MSG_MONSTER_SAY)
Minimap = fakeWidget()
Minimap.width, Minimap.height, Minimap.scale = 200, 200, 0.8
Minimap.x, Minimap.y = 500, 300
events.scripts.OnEvent(events, "PLAYER_ENTERING_WORLD")
local minimap = all[#all]
assert(minimap.name == "RuneLingoMinimapButton" and minimap.parent == UIParent and #minimap.lines == 4)
assert(minimap.lines[1].finish[2] - minimap.lines[1].start[2] > 18, "The rune fills the round icon")
assert(minimap.anchor[1] == "CENTER" and minimap.anchor[2] == Minimap and minimap.anchor[4] == -80)
events.scripts.OnEvent(events, "PLAYER_ENTERING_WORLD")
assert(all[#all] == minimap)
minimap.scripts.OnClick(minimap)
assert(panel:IsShown())
minimap.scripts.OnClick(minimap)
assert(not panel:IsShown())
local cursorX, cursorY = 480, 240
GetCursorPosition = function() return cursorX, cursorY end
minimap.scripts.OnMouseDown(minimap)
minimap.scripts.OnDragStart(minimap)
cursorX, cursorY = 400, 320
minimap.scripts.OnUpdate(minimap)
minimap.scripts.OnDragStop(minimap)
assert(math.abs(RuneLingoDB.minimapAngle - math.pi / 2) < 0.001)
assert(math.abs(minimap.anchor[4]) < 0.001 and minimap.anchor[5] == 80)
assert(minimap.scripts.OnUpdate == nil)
minimap.scripts.OnClick(minimap)
assert(not panel:IsShown(), "Dragging does not toggle the main panel")
Minimap.height = 250
Minimap.scripts.OnSizeChanged(Minimap)
assert(minimap.anchor[5] == 100, "The icon follows the minimap rim after resizing")
SlashCmdList.RUNELINGO("")
assert(panel:IsShown())
for _, widget in ipairs(all) do
    assert(widget.kind ~= "CheckButton", "The main menu has no legacy dictionary switch")
end
local forward = ns.PixelRelay.Receive
local seen = {}
ns.PixelRelay.Receive = function(event, author, message)
    seen[#seen + 1] = { event, author, message }
end
for _, event in ipairs({ "CHAT_MSG_GUILD", "CHAT_MSG_SAY", "CHAT_MSG_WHISPER", "CHAT_MSG_CHANNEL" }) do
    events.scripts.OnEvent(events, event, "WTB", "Player")
end
ns.PixelRelay.Receive = forward
assert(#seen == 4 and seen[4][3] == "WTB", "The former dictionary setting never gates or rewrites Pixel Relay")

GetChannelList = function() return 2, "Торговля", false end
local relayButton
for _, widget in ipairs(all) do
    if widget.kind == "Button" and widget.text == "Настройки захвата" then relayButton = widget end
end
assert(relayButton and relayButton.template == "UIPanelButtonTemplate")
local firstSettingsFrame = #all + 1
panel:Show()
relayButton.scripts.OnClick(relayButton)
local settingsPanel = all[firstSettingsFrame]
assert(settingsPanel:IsShown() and not panel:IsShown(), "Settings replace the main panel")
local trade, whisper, filter, move, back, power, test
for _, widget in ipairs(all) do
    if widget.key == "channel:Торговля" then trade = widget end
    if widget.key == "whisper" then whisper = widget end
    if widget.kind == "EditBox" then filter = widget end
    if widget.text == "Переместить полосу" then move = widget end
    if widget.text == "Назад" then back = widget end
    if widget.text == "Включить" then power = widget end
    if widget.text == "Тест сигнала" then test = widget end
end
assert(trade and whisper and filter and move and back and power and test)
assert(settingsPanel.labels[3].text == "Имя собеседника в WoW")
trade:SetChecked(true)
trade.scripts.OnClick(trade)
whisper:SetChecked(true)
whisper.scripts.OnClick(whisper)
filter:SetText("  Solo  Player  ")
filter.scripts.OnEditFocusLost(filter)
assert(RuneLingoDB.relayChannels["channel:Торговля"] and RuneLingoDB.relayChannels.whisper)
assert(RuneLingoDB.relayWhisperTarget == "Solo Player" and filter:GetText() == "Solo Player")
GetPhysicalScreenSize = function() return 1200, 900 end
time = os.time
C_Timer = { NewTicker = function() return { Cancel = nilMethod } end }
local restricted = false
C_ChatInfo = { InChatMessagingLockdown = function() return restricted end }
local sendTest = ns.PixelRelay.Test
local testRequests = 0
ns.PixelRelay.Test = function()
    testRequests = testRequests + 1
    return RuneLingoDB.relayEnabled
end
power.scripts.OnClick(power)
assert(RuneLingoDB.relayEnabled and power.text == "Выключить")
test.scripts.OnClick(test)
assert(testRequests == 1 and settingsPanel.labels[2].text:find("Тест в очереди", 1, true))
restricted = true
settingsPanel.scripts.OnUpdate(settingsPanel, 0.25)
assert(not test.enabled and not move.enabled and RuneLingoDB.relayEnabled)
assert(settingsPanel.labels[2].text:find("WoW ограничил доступ к чату", 1, true))
restricted = false
settingsPanel.scripts.OnUpdate(settingsPanel, 0.25)
assert(test.enabled and move.enabled and settingsPanel.labels[2].text == "")
power.scripts.OnClick(power)
assert(not RuneLingoDB.relayEnabled and power.text == "Включить" and settingsPanel.labels[2].text == "")
ns.PixelRelay.Test = sendTest
back.scripts.OnClick(back)
assert(panel:IsShown() and not settingsPanel:IsShown(), "Back restores the main panel")

local chatButton
for _, widget in ipairs(all) do
    if widget.text == "Открыть чат" then chatButton = widget end
end
assert(chatButton and chatButton.template == "UIPanelButtonTemplate")
local firstChat = #all + 1
chatButton.scripts.OnClick(chatButton)
local chatFrame, messageArea, titleBar, closeChat = all[firstChat], all[firstChat + 1], all[firstChat + 2], all[firstChat + 3]
assert(chatFrame:IsShown() and panel:IsShown() and chatButton.text == "Закрыть чат")
chatButton.scripts.OnClick(chatButton)
assert(not chatFrame:IsShown() and panel:IsShown() and chatButton.text == "Открыть чат")
chatButton.scripts.OnClick(chatButton)
assert(chatFrame:IsShown() and panel:IsShown() and chatButton.text == "Закрыть чат")
assert(chatFrame.strata == "LOW", "The game draws normal interface panels above the Lua chat frame")
local left, top, right, bottom = ns.ChatWindow.GetOverlayBounds()
assert(left > 0 and top > 0 and right > left and bottom > top)
titleBar.scripts.OnDragStart(titleBar)
assert(chatFrame.moving and ns.ChatWindow.GetOverlayBounds() == nil)
chatFrame.left, chatFrame.top = 400, 600
titleBar.scripts.OnDragStop(titleBar)
assert(not chatFrame.moving and RuneLingoDB.chatWindow.x == 400 / 1200)
assert(select(1, ns.ChatWindow.GetOverlayBounds()) == math.floor(403 / 1200 * 10000 + 0.5))
closeChat.scripts.OnClick(closeChat)
assert(not chatFrame:IsShown() and ns.ChatWindow.GetOverlayBounds() == nil and chatButton.text == "Открыть чат")
SlashCmdList.RUNELINGO("chat")
assert(chatFrame:IsShown() and chatFrame.anchor[4] == 400, "The chat returns to its saved position")
local grip, larger, smaller, fontSizeReset, weight, outgoing, translate, copy, clear, language, german, background, slider, latest
for index = firstChat, #all do
    local widget = all[index]
    if widget.parent == chatFrame and widget.scripts.OnMouseUp then grip = widget end
    if widget.parent == chatFrame and widget.text == "A+" then larger = widget end
    if widget.parent == chatFrame and widget.text == "A-" then smaller = widget end
    if widget.parent == chatFrame and widget.text == "18" then fontSizeReset = widget end
    if widget.parent == chatFrame and widget.text == "B" then weight = widget end
    if widget.parent == chatFrame and widget.text == "Фон 88%" then background = widget end
    if widget.kind == "Slider" then slider = widget end
    if widget.parent == chatFrame and widget.kind == "Button" and #widget.lines == 4 then latest = widget end
    if widget.parent == chatFrame and widget.kind == "EditBox" then outgoing = widget end
    if widget.parent == chatFrame and widget.text == "Перевести" then translate = widget end
    if widget.parent == chatFrame and widget.text == "Копировать" then copy = widget end
    if widget.parent == chatFrame and widget.text == "Очистить" then clear = widget end
    if widget.parent == chatFrame and widget.text == "English" then language = widget end
    if widget.text == "Deutsch" then german = widget end
end
grip.scripts.OnMouseDown(grip, "LeftButton")
assert(chatFrame.moving == "BOTTOMRIGHT" and ns.ChatWindow.GetOverlayBounds() == nil)
chatFrame:SetSize(515, 200)
grip.scripts.OnMouseUp(grip)
assert(not chatFrame.moving and RuneLingoDB.chatWindow.width == 515 / 1200)
larger.scripts.OnClick(larger)
assert(RuneLingoDB.chatFontSize == 19 and select(5, ns.ChatWindow.GetOverlayBounds()) == 19)
smaller.scripts.OnClick(smaller)
assert(RuneLingoDB.chatFontSize == 18, "The visible ASCII minus decreases the font")
assert(weight.highlightLocked == false and select(8, ns.ChatWindow.GetOverlayBounds()) == false)
weight.scripts.OnClick(weight)
assert(RuneLingoDB.chatFontBold == true and weight.highlightLocked and select(8, ns.ChatWindow.GetOverlayBounds()) == true)
closeChat.scripts.OnClick(closeChat)
SlashCmdList.RUNELINGO("chat")
assert(weight.highlightLocked and select(8, ns.ChatWindow.GetOverlayBounds()) == true, "Reopening the chat restores saved weight")
weight.scripts.OnClick(weight)
assert(RuneLingoDB.chatFontBold == false and not weight.highlightLocked and select(8, ns.ChatWindow.GetOverlayBounds()) == false)
assert(select(5, ns.ChatWindow.GetOverlayBounds()) == 18, "Weight is independent of font size")
local standardSize = 20
DEFAULT_CHAT_FRAME = {
    GetFont = function() return "Fonts/ARIALN.TTF", standardSize, "" end,
    GetEffectiveScale = function() return 0.8 end,
}
fontSizeReset.scripts.OnClick(fontSizeReset)
assert(RuneLingoDB.chatFontSize == nil and fontSizeReset.text == "16")
assert(select(5, ns.ChatWindow.GetOverlayBounds()) == 16, "Automatic sizing follows the standard chat's scale")
standardSize = 25
assert(select(5, ns.ChatWindow.GetOverlayBounds()) == 20 and fontSizeReset.text == "20")
local normalTop = select(2, ns.ChatWindow.GetOverlayBounds())
background.scripts.OnClick(background)
assert(slider.parent:IsShown() and select(2, ns.ChatWindow.GetOverlayBounds()) > normalTop)
slider.scripts.OnValueChanged(slider, 0)
assert(chatFrame.backdropAlpha == 0 and background.text == "Фон 0%")
slider.scripts.OnValueChanged(slider, 75)
background.scripts.OnClick(background)
assert(RuneLingoDB.chatBackgroundOpacity == 75 and chatFrame.backdropAlpha == 0.75 and not slider.parent:IsShown())
assert(select(2, ns.ChatWindow.GetOverlayBounds()) == normalTop)
messageArea.scripts.OnMouseWheel(messageArea, 1)
assert(select(6, ns.ChatWindow.GetOverlayBounds()) == 1)
messageArea.scripts.OnMouseWheel(messageArea, -1)
messageArea.scripts.OnMouseWheel(messageArea, -1)
assert(select(6, ns.ChatWindow.GetOverlayBounds()) == 65535)
grip.scripts.OnMouseDown(grip, "LeftButton")
chatFrame:SetSize(394, 202)
grip.scripts.OnMouseUp(grip)
assert(chatFrame.width == 394 and chatFrame.height == 202)
assert(latest.anchor[1] == "BOTTOMRIGHT" and latest.anchor[2] == chatFrame and latest.anchor[4] == -3)
assert(latest.anchor[5] > translate.height + 14, "The latest button is above the draft actions even at minimum width")
assert(messageArea.anchor[5] - latest.anchor[5] == latest.height + 2, "The rail ends just above the latest button")
assert(select(4, ns.ChatWindow.GetOverlayBounds()) ==
    math.floor((UIParent.top - chatFrame.top + chatFrame.height - messageArea.anchor[5]) / UIParent.height * 10000 + 0.5),
    "Companion uses the same lower edge and cannot cover the latest button")
latest.scripts.OnClick(latest)
assert(select(6, ns.ChatWindow.GetOverlayBounds()) == 0 and select(7, ns.ChatWindow.GetOverlayBounds()) == 1)
local submitted = {}
ns.PixelRelay.SubmitDraft = function(index, text, copyOnly)
    submitted[#submitted + 1] = { index, text, copyOnly }
    return "queued"
end
language.scripts.OnClick(language)
assert(ns.ChatWindow.GetOverlayBounds() == nil, "Language choices can cover the body without the Windows overlay")
german.scripts.OnClick(german)
outgoing:SetText("Привет")
translate.scripts.OnClick(translate)
copy.scripts.OnClick(copy)
assert(#submitted == 2 and submitted[1][1] == 3 and submitted[1][2] == "Привет" and not submitted[1][3])
assert(submitted[2][3] and outgoing:GetText() == "Привет", "Copy is a separate action and preserves the draft")
local clears = 0
ns.PixelRelay.ClearDraft = function() clears = clears + 1; return true end
clear.scripts.OnClick(clear)
assert(outgoing:GetText() == "" and clears == 1, "Clear removes the local draft and requests removal of the preview")
AuctionFrame = fakeWidget()
AuctionFrame.rect = { 450, 450, 100, 100 }
AuctionFrame:Show()
local cuts = select(9, ns.ChatWindow.GetOverlayBounds())
assert(#cuts == 1 and cuts[1][1] == 3750 and cuts[1][3] == 4584, "An overlapping auction clips only the intersection")
AuctionFrame:Hide()
assert(#select(9, ns.ChatWindow.GetOverlayBounds()) == 0, "Closing the auction restores the body")
print("PASS Lua addon initialization, settings, chat window placement, and authorized chat samples")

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
function ui:Show() self.shown = true end
function ui:Hide() self.shown = false end
function ui:IsShown() return self.shown end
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

function CreateFrame(kind, name, parent)
    local frame = fakeWidget()
    frame.kind = kind
    frame.name = name
    frame.parent = parent
    all[#all + 1] = frame
    return frame
end

SlashCmdList = {}
UIParent, Minimap, GameTooltip = fakeWidget(), nil, fakeWidget()
UIParent.width, UIParent.height, UIParent.left, UIParent.top = 1200, 900, 0, 900
GetLocale = function() return "ruRU" end
issecretvalue = function(value) return value == "secret" end
UnitGUID = function(unit)
    assert(unit == "player")
    return "Player-1"
end

assert(loadfile("addon/RuneLingo/Dictionary.lua"))("RuneLingo", ns)
assert(loadfile("addon/RuneLingo/RelayChannels.lua"))("RuneLingo", ns)
assert(loadfile("addon/RuneLingo/PixelRelay.lua"))("RuneLingo", ns)
assert(loadfile("addon/RuneLingo/RelaySettings.lua"))("RuneLingo", ns)
assert(loadfile("addon/RuneLingo/ChatWindow.lua"))("RuneLingo", ns)
assert(loadfile("addon/RuneLingo/RuneLingo.lua"))("RuneLingo", ns)
local panel, events = all[1], all[#all]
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
assert(minimap.name == "RuneLingoMinimapButton" and minimap.parent == UIParent and #minimap.lines == 15)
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
SlashCmdList.RUNELINGO("add gg Молодцы!")
events.scripts.OnEvent(events, "CHAT_MSG_GUILD", "GG", "Player")
assert(panel.labels[#panel.labels].text == "Молодцы!")
events.scripts.OnEvent(events, "CHAT_MSG_GUILD", "LFG", "secret")
assert(panel.labels[#panel.labels].text == "Молодцы!")
events.scripts.OnEvent(events, "CHAT_MSG_SAY", "WTB", "NearbyPlayer")
assert(panel.labels[#panel.labels].text == "куплю")
events.scripts.OnEvent(events, "CHAT_MSG_SAY", "secret", "NearbyPlayer")
assert(panel.labels[#panel.labels].text == "куплю")

local copyButton, copyField, toggle
for _, frame in ipairs(all) do
    if frame.text == "Выделить моё /s" then copyButton = frame end
    if frame.kind == "EditBox" then copyField = frame end
    if frame.kind == "CheckButton" then toggle = frame end
end
assert(not copyButton.enabled)

local function say(text, guid)
    events.scripts.OnEvent(events, "CHAT_MSG_SAY", text, "SoloPlayer", "", "", "", "", 0, 0, "", 0, 1, guid)
end
say("Can you help me?", "Player-1")
assert(copyButton.enabled)
say("Someone else's message", "Player-2")
say("secret", "Player-1")
say("Unknown sender", "secret")
copyButton.scripts.OnClick(copyButton)
assert(copyField.text == "Can you help me?")
assert(copyField:IsShown() and copyField.focused and copyField.highlighted)
toggle:SetChecked(false)
toggle.scripts.OnClick(toggle)
assert(not copyField:IsShown() and copyField.text == "" and not copyButton.enabled)

GetChannelList = function() return 2, "Торговля", false end
local relayButton
for _, widget in ipairs(all) do
    if widget.kind == "Button" and widget.text == "Pixel Relay" then relayButton = widget end
end
assert(relayButton)
local firstSettingsFrame = #all + 1
panel:Show()
relayButton.scripts.OnClick(relayButton)
local settingsPanel = all[firstSettingsFrame]
assert(settingsPanel:IsShown() and not panel:IsShown(), "Settings replace the main panel")
local trade, whisper, filter, move, back
for _, widget in ipairs(all) do
    if widget.key == "channel:Торговля" then trade = widget end
    if widget.key == "whisper" then whisper = widget end
    if widget.kind == "EditBox" and widget ~= copyField then filter = widget end
    if widget.text == "Переместить полосу" then move = widget end
    if widget.text == "Назад" then back = widget end
end
assert(trade and whisper and filter and move and back)
trade:SetChecked(true)
trade.scripts.OnClick(trade)
whisper:SetChecked(true)
whisper.scripts.OnClick(whisper)
filter:SetText("  SoloPlayer-Home  ")
filter.scripts.OnEditFocusLost(filter)
assert(RuneLingoDB.relayChannels["channel:Торговля"] and RuneLingoDB.relayChannels.whisper)
assert(RuneLingoDB.relayWhisperTarget == "SoloPlayer-Home")
back.scripts.OnClick(back)
assert(panel:IsShown() and not settingsPanel:IsShown(), "Back restores the main panel")

local chatButton
for _, widget in ipairs(all) do
    if widget.parent == panel and widget.text == "Чат" then chatButton = widget end
end
assert(chatButton)
local firstChat = #all + 1
chatButton.scripts.OnClick(chatButton)
local chatFrame, messageArea, titleBar, closeChat = all[firstChat], all[firstChat + 1], all[firstChat + 2], all[firstChat + 3]
assert(chatFrame:IsShown() and not panel:IsShown())
local left, top, right, bottom = ns.ChatWindow.GetOverlayBounds()
assert(left > 0 and top > 0 and right > left and bottom > top)
titleBar.scripts.OnDragStart(titleBar)
assert(chatFrame.moving and ns.ChatWindow.GetOverlayBounds() == nil)
chatFrame.left, chatFrame.top = 400, 600
titleBar.scripts.OnDragStop(titleBar)
assert(not chatFrame.moving and RuneLingoDB.chatWindow.x == 400 / 1200)
assert(select(1, ns.ChatWindow.GetOverlayBounds()) == math.floor(403 / 1200 * 10000 + 0.5))
closeChat.scripts.OnClick(closeChat)
assert(not chatFrame:IsShown() and ns.ChatWindow.GetOverlayBounds() == nil)
SlashCmdList.RUNELINGO("chat")
assert(chatFrame:IsShown() and chatFrame.anchor[4] == 400, "The chat returns to its saved position")
local grip, larger, smaller, fontSizeReset, weight, outgoing, translate, copy, language, german, background, slider, latest
for index = firstChat, #all do
    local widget = all[index]
    if widget.parent == chatFrame and widget.scripts.OnMouseUp then grip = widget end
    if widget.parent == chatFrame and widget.text == "A+" then larger = widget end
    if widget.parent == chatFrame and widget.text == "A-" then smaller = widget end
    if widget.parent == chatFrame and widget.text == "18" then fontSizeReset = widget end
    if widget.parent == chatFrame and widget.text == "B" then weight = widget end
    if widget.parent == chatFrame and widget.text == "Фон 88%" then background = widget end
    if widget.kind == "Slider" then slider = widget end
    if widget.parent == chatFrame and widget.text == "К новым" then latest = widget end
    if widget.parent == chatFrame and widget.kind == "EditBox" then outgoing = widget end
    if widget.parent == chatFrame and widget.text == "Перевести" then translate = widget end
    if widget.parent == chatFrame and widget.text == "Копировать" then copy = widget end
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
print("PASS Lua addon initialization, settings, chat window placement, and authorized chat samples")

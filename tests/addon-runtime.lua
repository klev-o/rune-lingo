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
function ui:HighlightText() self.highlighted = true end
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
print("PASS Lua addon initialization, minimap mark, settings, and authorized chat samples")

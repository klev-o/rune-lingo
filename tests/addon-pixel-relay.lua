local ns = {}
assert(loadfile("addon/RuneLingo/ChatSafety.lua"))("RuneLingo", ns)
assert(loadfile("addon/RuneLingo/RelayChannels.lua"))("RuneLingo", ns)
assert(loadfile("addon/RuneLingo/PixelRelay.lua"))("RuneLingo", ns)
local relay = ns.PixelRelay

local function hex(data)
    return (data:gsub(".", function(value) return ("%02x"):format(value:byte()) end))
end

local expected = assert(io.open("tests/pixel-relay-v2.hex", "r"))
local text = ("Привет, Azeroth! こんにちは ☀ "):rep(8) .. "done"
local frames = relay.EncodeMessage(0x11223344, 7, 1, 1, 1764450000, "Алёна-Test", text)
for _, frame in ipairs(frames) do
    assert(hex(frame) == expected:read("*l"))
    assert(#relay.FrameColors(frame) == 384)
end
local named = relay.EncodeMessage(0x11223344, 8, 1, 16, 1764450000, "Алёна-Test", "Всем привет", "Торговля")
assert(hex(named[1]) == expected:read("*l"))
assert(hex(relay.EncodeLocator(1772, 1016)) == expected:read("*l"))
local openVector, closeVector = expected:read("*l"), expected:read("*l")
local fontVector, draftVector, copyVector = expected:read("*l"), expected:read("*l"), expected:read("*l")
local colorVector = expected:read("*l")
local scrollingVector, channelColorVector, plainChannelColorVector = expected:read("*l"), expected:read("*l"), expected:read("*l")
local boldVector = expected:read("*l")
local occlusionVector, clearVector, testVector = expected:read("*l"), expected:read("*l"), expected:read("*l")
assert(expected:read("*l") == nil)
expected:close()
assert(relay.EncodeMessage(1, 1, 1, 1, 0, "Test", ("x"):rep(4097)) == nil)

local callback
local surfaces = {}
local restricted = false
local width, height = 1920, 1080
UIParent = { GetSize = function() return 1536, 864 end, GetLeft = function() return 0 end, GetTop = function() return 864 end }
GetPhysicalScreenSize = function() return width, height end
time = function() return 1764450000 end
math.random = function() return 11 end
issecretvalue = function(value) return value == "secret" end
C_ChatInfo = {
    InChatMessagingLockdown = function() return restricted end,
    IsChatLineCensored = function(line) return line == 99 end,
}
C_Timer = {
    NewTicker = function(_, fn)
        callback = fn
        return { Cancel = function() callback = nil end }
    end,
}

function CreateFrame()
    local surface = {
        textures = {},
        scripts = {},
        SetFrameStrata = function() end,
        EnableMouse = function(self, enabled) self.mouse = enabled end,
        Show = function(self) self.visible = true end,
        Hide = function(self) self.visible = false end,
        ClearAllPoints = function() end,
        SetPoint = function(self, point, _, _, x, y) self.point, self.x, self.y = point, x, y end,
        SetSize = function(self, w, h) self.width, self.height = w, h end,
        SetMovable = function() end,
        SetClampedToScreen = function() end,
        RegisterForDrag = function() end,
        SetScript = function(self, script, fn) self.scripts[script] = fn end,
        StartMoving = function(self) self.moving = true end,
        StopMovingOrSizing = function(self) self.moving = false end,
        GetLeft = function(self) return self.x end,
        GetTop = function(self) return 864 + self.y end,
        CreateTexture = function(self)
            local texture = {
                SetColorTexture = function(t, r, g, b) t.color = r * 4 + g * 2 + b end,
                ClearAllPoints = function() end,
                SetPoint = function() end,
                SetSize = function() end,
            }
            self.textures[#self.textures + 1] = texture
            return texture
        end,
    }
    surfaces[#surfaces + 1] = surface
    return surface
end

local function displayed(surface)
    local output = {}
    local bits, value = 0, 0
    for _, texture in ipairs(surface.textures) do
        value = value * 8 + texture.color
        bits = bits + 3
        if bits >= 8 then
            bits = bits - 8
            output[#output + 1] = string.char(math.floor(value / 2 ^ bits))
            value = value % 2 ^ bits
        end
    end
    return table.concat(output)
end

local settings = {}
ns.RelayChannels.Initialize(settings)
assert(relay.Configure(settings))
assert(not callback, "Disabled by default")
settings.relayEnabled = true
assert(relay.Configure(settings) and callback)
local surface, locator = surfaces[1], surfaces[2]
assert(not surface.visible and not locator.visible, "Idle relay is hidden")
assert(math.abs(surface.width - 102.4) < 0.001 and surface.point == "TOPLEFT")

relay.Receive("CHAT_MSG_SAY", "Test", "secret", 1)
relay.Receive("CHAT_MSG_SAY", "secret", "Not visible", 1)
relay.Receive("CHAT_MSG_SAY", "Test", "Censored", 99)
relay.Receive("CHAT_MSG_SAY", "Test", "Bad line ID", "secret")
relay.Receive("CHAT_MSG_MONSTER_SAY", "Test", "NPC", 1)
assert(select(2, relay.Status()) == 0, "Unavailable or unsupported chat skipped")
relay.Receive("CHAT_MSG_SAY", "Test", "LFG", 1)
assert(relay.Test())
callback()
assert(hex(displayed(surface)) == testVector, "Manual test takes priority and transmits its diagnostic frame")
assert(locator.visible and displayed(locator) == relay.EncodeLocator(24, 24))
callback()
callback()
assert(displayed(surface):byte(16) == 1 and displayed(surface):find("LFG", 1, true))
callback()
assert(surface.visible and locator.visible, "Last repeat is held for a whole tick")
callback()
assert(not surface.visible and not locator.visible, "Signal hides after the last repeat")

assert(relay.BeginPlacement() and surface.visible and surface.mouse and not locator.visible)
surface.scripts.OnDragStart(surface)
surface.x, surface.y = 0, 0
surface.scripts.OnDragStop(surface)
assert(settings.relayX == 0 and settings.relayY == 0 and not surface.visible and not surface.mouse)
relay.Test()
callback()
assert(surface.x == 0 and surface.y == 0 and locator.x > 0 and locator.y < 0)
assert(displayed(locator) == relay.EncodeLocator(0, 0), "Locator avoids a strip at the very edge")

assert(relay.BeginPlacement())
surface.scripts.OnDragStart(surface)
surface.x, surface.y = 700 * 0.8, -510 * 0.8
surface.scripts.OnDragStop(surface)
assert(not surface.visible and not locator.visible)
callback()
assert(displayed(locator) == relay.EncodeLocator(700, 510), "Arbitrary drag saved")
width, height = 1536, 864
callback()
assert(surface.width == 128 and surface.x == math.floor(settings.relayX * (1536 - 128) + 0.5))
relay.Receive("CHAT_MSG_SAY", "Test", "Queued before lockdown", 1)
restricted = true
callback()
assert(relay.PauseReason() == "restricted")
assert(not surface.visible and not locator.visible and select(2, relay.Status()) == 0, "Lockdown hides signal and discards queue")
assert(not relay.Test())
settings.relayChannels.instance = true
relay.Receive("CHAT_MSG_INSTANCE_CHAT", "Test", "Not relayed during lockdown", 1)
assert(select(2, relay.Status()) == 0)
restricted = false
callback()
assert(not relay.PauseReason() and not surface.visible and not locator.visible)
relay.Receive("CHAT_MSG_INSTANCE_CHAT", "Test", "Ordinary /i", 1)
callback()
assert(displayed(surface):byte(17) == 10 and displayed(surface):find("Ordinary /i", 1, true))
relay.ResetQueue()

local showChat = true
ns.ChatWindow = { GetOverlayBounds = function()
    if showChat then return 3500, 4200, 7200, 8500 end
end }
relay.Receive("CHAT_MSG_SAY", "Test", "Queued alongside overlay", 1)
callback()
assert(hex(displayed(surface)) == openVector, "Overlay geometry matches the Companion vector")
callback()
assert(hex(displayed(surface)) == openVector, "New geometry is repeated")
callback()
assert(displayed(surface):byte(16) == 1, "Geometry leaves the regular chat queued")
callback()
callback()
assert(not surface.visible and not locator.visible, "Geometry leaves the idle strip hidden")
for _ = 1, 17 do callback() end
assert(surface.visible and hex(displayed(surface)) == openVector, "An open window periodically renews its geometry")
local checkLockdown = C_ChatInfo.InChatMessagingLockdown
C_ChatInfo.InChatMessagingLockdown = function() error("Chat state unavailable") end
callback()
assert(relay.PauseReason() == "unknown" and not surface.visible and not locator.visible)
C_ChatInfo.InChatMessagingLockdown = checkLockdown
callback()
assert(surface.visible and hex(displayed(surface)) == openVector, "The overlay resumes immediately")
showChat = false
callback()
assert(hex(displayed(surface)) == closeVector, "Closing the window sends an empty rectangle")
callback()
callback()
assert(not surface.visible and not locator.visible)
settings.relayEnabled = false
assert(relay.Configure(settings) and not callback and not surface.visible)
ns.ChatWindow.GetOverlayBounds = function() return 3500, 4200, 7200, 8500, 24 end
settings.relayEnabled = true
assert(relay.Configure(settings))
assert(hex(displayed(surface)) == fontVector, "The layout carries its font size in physical pixels")
callback()
assert(relay.SubmitDraft(2, " /say hello", false) == "invalid")
assert(relay.SubmitDraft(2, "secret", false) == "unavailable")
assert(relay.SubmitDraft(2, "  Привет  ", false) == "queued")
callback()
assert(hex(displayed(surface)) == draftVector)
callback()
assert(relay.SubmitDraft(2, "Привет", true) == "queued")
callback()
assert(hex(displayed(surface)) == copyVector)
callback()
RAID_CLASS_COLORS = { PALADIN = { r = 245 / 255, g = 140 / 255, b = 186 / 255 } }
local classQueries = 0
GetPlayerInfoByGUID = function(guid)
    classQueries = classQueries + 1
    assert(guid == "Player-3")
    return "Паладин", "PALADIN"
end
relay.Receive("CHAT_MSG_SAY", "Алёна-Test", "Свет!", 1, nil, "Player-3")
callback()
assert(hex(displayed(surface)) == colorVector and classQueries == 1, "The playable class uses the client's color")
relay.Receive("CHAT_MSG_SAY", "Test", "No class info", 1, nil, "secret")
callback()
callback()
assert(displayed(surface):byte(16) == 1 and classQueries == 1, "A protected GUID never reaches the class lookup")
callback()
ns.ChatWindow.GetOverlayBounds = function() return 3500, 4200, 7200, 8500, 24, 65535, 2 end
callback()
assert(hex(displayed(surface)) == scrollingVector, "Wheel state and latest marker travel with geometry")
callback()
ChatTypeInfo = { SAY = { r = 1, g = 1, b = 1 }, CHANNEL1 = { r = 1, g = 192 / 255, b = 192 / 255 },
    CHANNEL = { r = 0.4, g = 0.4, b = 0.4 } }
GetChannelList = function() return 1, "Торговля", false end
settings.relayChannels["channel:Торговля"] = true
relay.Receive("CHAT_MSG_CHANNEL", "Алёна-Test", "Свет!", 1, 1, "Player-3")
callback()
assert(hex(displayed(surface)) == channelColorVector, "Numbered channel color and class color are independent")
callback()
relay.Receive("CHAT_MSG_SAY", "Test", "Hello", 1)
callback()
assert(hex(displayed(surface)) == plainChannelColorVector, "Ordinary channel color is sent without a known class")
ns.ChatWindow.GetOverlayBounds = function() return 3500, 4200, 7200, 8500, 24, 65535, 2, true end
relay.SendScroll()
assert(hex(displayed(surface)) == plainChannelColorVector, "A wheel update must not cut a displayed chat fragment short")
callback()
assert(hex(displayed(surface)) == boldVector, "Weight changes are sent even when size, geometry and scroll are unchanged")
ns.ChatWindow.GetOverlayBounds = function() return 3500, 4200, 7200, 8500, 24, 65535, 2, false end
relay.SendScroll()
assert(hex(displayed(surface)) == scrollingVector, "The latest wheel state appears without waiting for the next tick")
callback()
assert(hex(displayed(surface)) == scrollingVector, "A fast wheel frame still has its normal repeated transmission")
callback()
callback()
assert(not surface.visible and not locator.visible)
ns.ChatWindow.GetOverlayBounds = function() return 3500, 4200, 7200, 8500, 24, 65535, 2, true end
relay.SendScroll()
assert(surface.visible and hex(displayed(surface)) == boldVector, "The idle strip transmits wheel state immediately")
ns.ChatWindow.GetOverlayBounds = function()
    return 3500, 4200, 7200, 8500, 24, 65535, 2, true, { { 3700, 4200, 5500, 7200 } }
end
callback()
assert(hex(displayed(surface)) == occlusionVector, "A panel intersection is carried with the overlay anchor")
callback()
assert(relay.ClearDraft())
callback()
assert(hex(displayed(surface)) == clearVector, "Clear is a separate command without chat text")
print("PASS Lua Pixel Relay vector, geometry, priority, secret handling and lockdown")

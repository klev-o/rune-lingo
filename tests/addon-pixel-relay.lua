local ns = {}
assert(loadfile("addon/RuneLingo/Dictionary.lua"))("RuneLingo", ns)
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
assert(displayed(surface):byte(16) == 2, "Manual test takes priority over queued chat")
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
assert(not surface.visible and select(2, relay.Status()) == 0, "Lockdown hides signal and discards queue")
assert(not relay.Test())
restricted = false
callback()
assert(not surface.visible and not locator.visible)
settings.relayEnabled = false
assert(relay.Configure(settings) and not callback and not surface.visible)
print("PASS Lua Pixel Relay vector, geometry, priority, secret handling and lockdown")

local ns = {}
assert(loadfile("addon/RuneLingo/ChatSafety.lua"))("RuneLingo", ns)

assert(ns.IsPlainString("LFG tank, PST."))
assert(not ns.IsPlainString(123))

issecretvalue = function(value)
    return value == "LFG"
end
assert(not ns.IsPlainString("LFG") and ns.IsPlainString("WTB"))
issecretvalue = function()
    error("cannot inspect")
end
assert(not ns.IsPlainString("LFG"))

assert(loadfile("addon/RuneLingo/RuneLingo.lua"))
print("PASS WoW chat safety, protected values and addon syntax")

local ns = {}
assert(loadfile("addon/RuneLingo/Dictionary.lua"))("RuneLingo", ns)

assert(ns.TranslateDictionary("LFG tank, PST.", {}) == "ищу группу танк, напишите в личку.")
assert(ns.TranslateDictionary("Thank you!", {}) == nil)
assert(ns.TranslateDictionary("lfg", { lfg = "своя фраза" }) == "своя фраза")
assert(ns.TranslateDictionary("WTB |Hitem:42|h[GG]|h", {}) == "куплю |Hitem:42|h[GG]|h")
assert(ns.TranslateDictionary("玩家tank", {}) == nil)

issecretvalue = function(value)
    return value == "LFG"
end
assert(ns.TranslateDictionary("LFG", {}) == nil)
issecretvalue = function()
    error("cannot inspect")
end
assert(ns.TranslateDictionary("LFG", {}) == nil)

assert(loadfile("addon/RuneLingo/RuneLingo.lua"))
print("PASS WoW dictionary, protected values and addon syntax")

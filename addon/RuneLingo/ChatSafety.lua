local _, ns = ...

function ns.IsPlainString(value)
    if issecretvalue then
        local ok, secret = pcall(issecretvalue, value)
        if not ok or secret then
            return false
        end
    end
    return type(value) == "string"
end

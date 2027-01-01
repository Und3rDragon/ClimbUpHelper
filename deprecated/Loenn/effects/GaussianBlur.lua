-- [DEPRECATED] 旧版 GaussianBlur 效果面板；仅保留参考，不再加载。
local gaussianBlur = {}

-- [DEPRECATED] GaussianBlur is deprecated and kept for compatibility.
gaussianBlur.name = "ChroniaHelper/GaussianBlur"
gaussianBlur.canBackground = true
gaussianBlur.canForeground = true

gaussianBlur.defaultData = {
    mode = 0,
    strength = 1.0,
    alpha = 1.0,
    blur = 1.0,
}

gaussianBlur.fieldOrder = {
    "only", "exclude", "tag", "flag", "notflag",
    "mode", "strength", "alpha", "blur",
}

gaussianBlur.fieldInformation = {
    mode = {
        options = {
            ["Additive"] = 0,
            ["Alpha"] = 1,
        },
        fieldType = "integer",
        editable = false,
    },
    strength = {
        minimumValue = 0.0,
    },
    alpha = {
        minimumValue = 0.0,
        maximumValue = 1.0,
    },
    blur = {
        minimumValue = 0.1,
        maximumValue = 4.0,
    },
}

return gaussianBlur

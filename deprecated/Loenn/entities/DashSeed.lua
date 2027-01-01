-- [DEPRECATED] 旧版 DashSeed 面板（花瓣环 / 复活 / HUD 版本）；仅保留参考，不再加载。
local utils = require("utils")
local drawableSprite = require("structs.drawable_sprite")

local seed = {}

seed.name = "ChroniaHelper/DashSeed"
seed.placements = {
    name = "seed",
    data = {
        depth = -12000,
        petals = 3,
        returnTime = 0.5,
        spriteColor = "ffffffff",
        --wiggleDuration = 0.5,
        --wiggleFrequency = 4.0,
        --waveFrequency = 0.5,
        --waveOffset = 0,
        bloomAlpha = 0.5,
        bloomRadius = 12.0,
        lightColor = "ffffffff",
        lightStartFade = 16,
        lightEndFade = 24,
        pulseSfx = "event:/game/general/seed_pulse",
        touchSfx = "event:/game/general/seed_touch",
        poofSfx = "event:/game/general/seed_poof",
        appearSfx = "event:/game/general/seed_reappear",
        particleSprite = "particles/shatter",
        particleColor1 = "ffffffff",
        particleColor2 = "808080ff",
        --seedDashes = 1,
    },
}

seed.fieldInformation = {
    depth = require("mods").requireFromPlugin("helpers.field_options", "ChroniaHelper").depths,
    petals = {
        fieldType = "number",
        minimumValue = 1,
    },
    returnTime = {
        minimumValue = 0,
    },
    spriteColor = {
        useAlpha = true,
    },
    lightColor = {
        fieldType = "color",
        useAlpha = true,
    },
    particleColor1 = {
        fieldType = "color",
        useAlpha = true,
    },
    particleColor2 = {
        fieldType = "color",
        useAlpha = true,
    },
    lightStartFade = {
        fieldType = "integer",
    },
    lightEndFade = {
        fieldType = "integer",
    },
    seedDashes = {
        fieldType = "integer",
        minimumValue = 1,
    },
}

seed.depth = function(room, entity)
    return entity.depth or -12000
end

-- 与游戏内一致的“按坐标生成初始角度”
local function initialRotation(x, y)
    local value = math.sin(x * 12.9898 + y * 78.233) * 43758.5453
    return (value - math.floor(value)) * math.pi * 2
end

seed.sprite = function(room, entity)
    local sprites = {}
    local x, y = entity.x or 0, entity.y or 0

    -- Normal 状态的 origin PetalRing：半径 8，petal 大小 6.4
    local radius = 8.0
    local petalSize = 6.4
    local count = entity.petals or 3
    local length = petalSize * 1.5
    local width = petalSize
    local baseRotation = initialRotation(x, y)

    if count > 0 then
        local baseCount = math.floor(count)
        local fraction = count - baseCount
        local step = math.pi * 2 / count
        local extraRotation = 2 * (count - 1) * math.pi / math.max(count, 1)
        local startAngle = baseRotation + extraRotation

        local function addPetal(index, petalAlpha, petalSizeScale)
            local angle = startAngle + step * index
            local px = x + math.cos(angle) * radius
            local py = y + math.sin(angle) * radius

            local sprite = drawableSprite.fromTexture("ClimbUpHelper/particles/petal", {
                x = px,
                y = py,
                rotation = angle + math.pi / 2,
                scaleX = (width * petalSizeScale) / 16,
                scaleY = (length * petalSizeScale) / 16,
                justificationX = 0.5,
                justificationY = 1.0,
            })

            if sprite then
                sprite:setAlpha(petalAlpha)
                table.insert(sprites, sprite)
            end
        end

        for i = 0, baseCount - 1 do
            addPetal(i, 1.0, 1.0)
        end

        if fraction > 0.0001 then
            addPetal(baseCount, fraction, fraction)
        end
    end

    table.insert(sprites, drawableSprite.fromTexture("collectables/strawberry/seed00", entity))

    return sprites
end

seed.selection = function(room, entity)
    local x, y = entity.x or 0, entity.y or 0
    local petalSize = 6.4
    local extent = 8.0 + petalSize * 1.5

    return utils.rectangle(x - extent, y - extent, extent * 2, extent * 2)
end

return seed

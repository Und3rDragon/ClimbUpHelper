local utils = require("utils")
local drawableSprite = require("structs.drawable_sprite")

local seed = {}

seed.name = "ChroniaHelper/DashSeed"
seed.placements = {
    name = "seed",
    data = {
        depth = -12000,
        petals = 3,
        respawnable = true,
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
        fieldType = "integer",
        minimumValue = 1,
    },
    spriteColor = {
        fieldType = "color",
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
    local respawnable = entity.respawnable
    if respawnable == nil then
        respawnable = true
    end

    -- DashSeed 重生点的 PetalRing：半径 8，petal 大小默认 6.4；
    -- 不重生型花瓣大小为重生型的 0.6 倍。
    local radius = 8.0
    local petalSize = 6.4 * (respawnable and 1.0 or 0.6)
    local count = entity.petals or 3
    local length = petalSize * 1.5
    local width = petalSize
    local baseRotation = initialRotation(x, y)

    for i = 0, count - 1 do
        local angle = baseRotation + (i / count) * math.pi * 2
        local px = x + math.cos(angle) * radius
        local py = y + math.sin(angle) * radius

        local sprite = drawableSprite.fromTexture("ClimbUpHelper/particles/petal", {
            x = px,
            y = py,
            rotation = angle + math.pi / 2,
            scaleX = width / 16,
            scaleY = length / 16,
            justificationX = 0.5,
            justificationY = 1.0,
        })

        if sprite then
            sprite:setAlpha(1.0)
            table.insert(sprites, sprite)
        end
    end

    local texture = respawnable
        and "collectables/strawberry/seed00"
        or "collectables/ghostberry/seed00"

    table.insert(sprites, drawableSprite.fromTexture(texture, entity))

    return sprites
end

seed.selection = function(room, entity)
    local x, y = entity.x or 0, entity.y or 0
    local petalSize = 6.4 * ((entity.respawnable == false) and 0.6 or 1.0)
    local extent = 8.0 + petalSize * 1.5

    return utils.rectangle(x - extent, y - extent, extent * 2, extent * 2)
end

return seed

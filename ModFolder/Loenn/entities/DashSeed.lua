local utils = require("utils")
local drawableSprite = require("structs.drawable_sprite")

local seed = {}

seed.name = "ChroniaHelper/DashSeed"
seed.placements = {
    name = "seed",
    data = {
        depth = -12000,
        sprite = "ghostberrySeed",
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
        particleSprite = "particles/shatter",
        particleColor1 = "ffffffff",
        particleColor2 = "808080ff",
        --seedDashes = 1,
    },
}

seed.fieldInformation = {
    depth = require("mods").requireFromPlugin("helpers.field_options", "ChroniaHelper").depths,
    sprite = {
        fieldType = "string",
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

seed.sprite = function(room, entity)
    local spriteName = entity.sprite or "ghostberrySeed"
    local texture = "collectables/ghostberry/seed00"

    if spriteName == "strawberrySeed" then
        texture = "collectables/strawberry/seed00"
    end

    return {
        drawableSprite.fromTexture(texture, entity),
    }
end

seed.selection = function(room, entity)
    return utils.rectangle(entity.x - 8, entity.y - 8, 16, 16)
end

return seed

local fakeTilesHelper = require("helpers.fake_tiles")

local customRidgeGate = {}

customRidgeGate.name = "ChroniaHelper/customRidgeGate"
customRidgeGate.depth = 0
customRidgeGate.canResize = { true, true }
customRidgeGate.minimumSize = { 8, 8 }
customRidgeGate.nodeLineRenderType = "line"
customRidgeGate.nodeLimits = { 0, 1 }
customRidgeGate.justification = { 0.0, 0.0 }

function customRidgeGate.placements()
    return {
        name = "custom_ridge_gate",
        data = {
            tiletype = fakeTilesHelper.getPlacementMaterial(),
            strawberries = "",
            keys = "",
            width = 16,
            height = 16,
        }
    }
end

customRidgeGate.sprite = fakeTilesHelper.getEntitySpriteFunction("tiletype", false)
customRidgeGate.fieldInformation = fakeTilesHelper.getFieldInformation("tiletype")

return customRidgeGate

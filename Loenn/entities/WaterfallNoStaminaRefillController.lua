local controller = {}

controller.name = "ChroniaHelper/RippleWaterfallNoStaminaRefillController"
controller.depth = -1000010

controller.placements = {
    {
        name = "controller",
        data = {
        }
    }
}

controller.fieldOrder = {
    "x", "y"
}

controller.ignoredFields = { "width", "height" }

controller.sprite = function(room, entity)
    return {
        require("structs.drawable_sprite").fromTexture("ChroniaHelper/LoennIcons/Waterfall", entity)
    }
end

return controller

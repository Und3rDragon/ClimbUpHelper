using System;

namespace ClimbUpHelper
{
    /// <summary>
    /// ClimbUpHelper 的模块主入口，负责 Mod 的加载与卸载。
    /// </summary>
    public class ClimbUpHelperModule : EverestModule
    {
        public static ClimbUpHelperModule Instance;

        public const string Name = "ClimbUpHelper";

        public override Type SettingsType => typeof(ClimbUpHelperSettings);
        public static ClimbUpHelperSettings Settings => (ClimbUpHelperSettings)Instance._Settings;

        public override Type SessionType => typeof(ClimbUpHelperSession);
        public static ClimbUpHelperSession Session => (ClimbUpHelperSession)Instance._Session;

        public override Type SaveDataType => typeof(ClimbUpHelperSaveData);
        public static ClimbUpHelperSaveData SaveData => (ClimbUpHelperSaveData)Instance._SaveData;

        public ClimbUpHelperModule()
        {
            Instance = this;
        }

        public override void Load()
        {
            // 瀑布内不回复冲刺
            On.Celeste.Player.Update += ChroniaHelper.Entities.RippleWaterfallNoDashRefillController.Player_Update;
            // 瀑布内任何方式回复体力都拦截
            On.Celeste.Player.RefillStamina += ChroniaHelper.Entities.RippleWaterfallNoStaminaRefillController.Player_RefillStamina;
            // 瀑布内不能开始/保持攀爬
            On.Celeste.Player.ClimbBegin += ChroniaHelper.Entities.RippleWaterfallNoGrabController.Player_ClimbBegin;
            On.Celeste.Player.ClimbUpdate += ChroniaHelper.Entities.RippleWaterfallNoGrabController.Player_ClimbUpdate;
        }

        public override void Unload()
        {
            On.Celeste.Player.Update -= ChroniaHelper.Entities.RippleWaterfallNoDashRefillController.Player_Update;
            On.Celeste.Player.RefillStamina -= ChroniaHelper.Entities.RippleWaterfallNoStaminaRefillController.Player_RefillStamina;
            On.Celeste.Player.ClimbBegin -= ChroniaHelper.Entities.RippleWaterfallNoGrabController.Player_ClimbBegin;
            On.Celeste.Player.ClimbUpdate -= ChroniaHelper.Entities.RippleWaterfallNoGrabController.Player_ClimbUpdate;
        }
    }
}

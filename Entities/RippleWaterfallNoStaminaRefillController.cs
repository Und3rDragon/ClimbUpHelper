using Celeste.Mod.Entities;
using ChroniaHelper.Utils;

namespace ChroniaHelper.Entities;

/// <summary>
/// 瀑布内玩家落地不回复体力。
/// 判定体积 = 房间里每个 RippleWaterfall 的范围（按 inset 左右收窄）。
/// </summary>
[CustomEntity("ChroniaHelper/RippleWaterfallNoStaminaRefillController")]
public sealed class RippleWaterfallNoStaminaRefillController : Entity
{
    [ExA.SelectiveLoadHook]
    public static void Load()
    {
        On.Celeste.Player.Update += Player_Update;
    }
    [ExA.SelectiveUnloadHook]
    public static void Unload()
    {
        On.Celeste.Player.Update -= Player_Update;
    }
    private readonly List<Rectangle> volumes = new();
    private readonly List<Rectangle> scratch = new();
    private readonly int inset;

    public RippleWaterfallNoStaminaRefillController(EntityData data, Vector2 offset)
        : base(data.Position + offset)
    {
        Visible = false;

        // 左右各收缩 inset 像素，避免擦边就被判定为在瀑布里
        inset = data.Int("inset", 0).ClampMin(0);

        // 比 Player（Depth 0）先更新，保证本帧判定体积是最新的
        Depth = 1;

        Ldm.LoadHookWithMethod(this, Load);
    }

    public override void Update()
    {
        base.Update();
        UpdateColliderIfChanged();
    }

    internal static bool PlayerInsideWaterfall(Player player)
    {
        foreach (Entity entity in player.Scene.Entities)
        {
            if (entity is RippleWaterfallNoStaminaRefillController controller
                && controller.Collider != null
                && player.CollideCheck(controller))
            {
                return true;
            }
        }

        return false;
    }

    internal static void Player_Update(On.Celeste.Player.orig_Update orig, Player self)
    {
        // 原版落地回复体力不是调用 RefillStamina()，而是在 Player.Update 里直接
        // this.Stamina = 110f。这里记录更新前的体力/地面/瀑布状态。
        float staminaBefore = self.Stamina;
        bool onGroundBefore = self.OnGround();
        bool insideBefore = PlayerInsideWaterfall(self);

        orig(self);

        // 狼跳/快速离开瀑布的帧：更新前在瀑布内、更新后已经在瀑布外，
        // 只检查更新后的位置会漏掉这一帧的落地回体力，因此 before/after 都要看。
        bool insideAfter = PlayerInsideWaterfall(self);

        if (self.Dead
            || staminaBefore >= 110f
            || self.Stamina != 110f
            || (!onGroundBefore && !self.OnGround())
            || (!insideBefore && !insideAfter))
        {
            return;
        }

        self.Stamina = staminaBefore;
    }

    private void UpdateColliderIfChanged()
    {
        scratch.Clear();

        foreach (Entity entity in Scene.Entities)
        {
            if (entity is not RippleWaterfall waterfall || !waterfall.Active)
                continue;

            float judgedWidth = waterfall.Width - inset * 2f;
            float judgedHeight = waterfall.RenderedHeight;

            if (judgedWidth <= 0f || judgedHeight <= 0f)
                continue;

            scratch.Add(new Rectangle(
                (int)MathF.Floor(waterfall.X + inset),
                (int)MathF.Floor(waterfall.Y),
                (int)MathF.Ceiling(judgedWidth),
                (int)MathF.Ceiling(judgedHeight)));
        }

        if (SameVolumes(scratch, volumes))
            return;

        volumes.Clear();
        volumes.AddRange(scratch);

        if (volumes.Count == 0)
        {
            Collider = null;
            return;
        }

        Collider[] colliders = new Collider[volumes.Count];

        for (int i = 0; i < volumes.Count; i++)
        {
            Rectangle volume = volumes[i];
            colliders[i] = new Hitbox(volume.Width, volume.Height, volume.X - X, volume.Y - Y);
        }

        Collider = new ColliderList(colliders);
    }

    private static bool SameVolumes(List<Rectangle> a, List<Rectangle> b)
    {
        if (a.Count != b.Count)
            return false;

        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
                return false;
        }

        return true;
    }
}

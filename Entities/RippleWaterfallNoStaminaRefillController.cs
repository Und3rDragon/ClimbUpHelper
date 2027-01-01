using Celeste.Mod.Entities;
using ChroniaHelper.Utils;

namespace ChroniaHelper.Entities;

/// <summary>
/// 瀑布内玩家不能回复体力。
/// 判定体积 = 房间里每个 RippleWaterfall 的范围。
/// </summary>
[CustomEntity("ChroniaHelper/RippleWaterfallNoStaminaRefillController")]
public sealed class RippleWaterfallNoStaminaRefillController : Entity
{
    [ExA.SelectiveLoadHook]
    public static void Load()
    {
        On.Celeste.Player.Update += Player_Update;
        On.Celeste.Player.RefillStamina += Player_RefillStamina;
    }

    [ExA.SelectiveUnloadHook]
    public static void Unload()
    {
        On.Celeste.Player.Update -= Player_Update;
        On.Celeste.Player.RefillStamina -= Player_RefillStamina;
    }

    private readonly List<Rectangle> volumes = new();
    private readonly List<Rectangle> scratch = new();

    // 落地等 Player.Update 内的直接 Stamina 赋值由 Player_Update hook 在同一个 Player.Update
    // 调用结束后立即恢复，不会把满体力显示出来；
    // 其它跟随物/外部系统直接写体力时，由这里的每帧兜底恢复。
    private float lastStamina = 110f;

    public RippleWaterfallNoStaminaRefillController(EntityData data, Vector2 offset)
        : base(data.Position + offset)
    {
        Visible = false;

        // 比 Player（Depth 0）先更新，保证本帧判定体积是最新的
        Depth = 1;

        Ldm.LoadHookWithMethod(this, Load);
    }

    public override void Update()
    {
        base.Update();
        UpdateColliderIfChanged();
        UpdateStaminaGuard();
    }

    internal static bool PlayerInsideWaterfall(Player player)
    {
        if (player.Scene == null)
            return false;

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
        float staminaBefore = self.Stamina;
        bool insideBefore = !self.Dead && PlayerInsideWaterfall(self);

        orig(self);

        if (self.Dead)
            return;

        bool insideAfter = PlayerInsideWaterfall(self);

        // 落地、墙角 boost 等直接改写发生在 Player.Update 内部；必须在同一帧内
        // 立即恢复到更新前的值，否则体力条会先显示满体力再被下一帧的兜底重置。
        if ((insideBefore || insideAfter) && self.Stamina > staminaBefore)
            self.Stamina = staminaBefore;
    }

    internal static void Player_RefillStamina(On.Celeste.Player.orig_RefillStamina orig, Player self)
    {
        // 弹簧、BadelineBoost、Cassette 等所有 RefillStamina 调用入口都跳过
        if (!self.Dead && PlayerInsideWaterfall(self))
            return;

        orig(self);
    }

    private void UpdateStaminaGuard()
    {
        Player player = Scene?.Tracker?.GetEntity<Player>();

        if (player == null)
        {
            lastStamina = 110f;
            return;
        }

        if (player.Dead)
        {
            lastStamina = player.Stamina;
            return;
        }

        // 玩家上一次 Update 的起点/终点任一在瀑布内，且体力比上次检查时高：
        // 说明这段时间里有回复体力（落地、boost、外部直接写）发生，恢复原值。
        bool inside = PlayerInsideWaterfallAt(player, player.Position)
            || PlayerInsideWaterfallAt(player, player.PreviousPosition);

        if (inside && player.Stamina > lastStamina)
            player.Stamina = lastStamina;

        lastStamina = player.Stamina;
    }

    private static bool PlayerInsideWaterfallAt(Player player, Vector2 position)
    {
        if (player.Position == position)
            return PlayerInsideWaterfall(player);

        Vector2 current = player.Position;
        player.Position = position;
        bool inside = PlayerInsideWaterfall(player);
        player.Position = current;
        return inside;
    }

    private void UpdateColliderIfChanged()
    {
        scratch.Clear();

        foreach (Entity entity in Scene.Entities)
        {
            if (entity is not RippleWaterfall waterfall || !waterfall.Active)
                continue;

            float judgedWidth = waterfall.Width;
            float judgedHeight = waterfall.RenderedHeight;

            if (judgedWidth <= 0f || judgedHeight <= 0f)
                continue;

            scratch.Add(new Rectangle(
                (int)MathF.Floor(waterfall.X),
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

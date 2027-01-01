using Celeste.Mod.Entities;
using ChroniaHelper.Utils;
using MonoMod.Utils;

namespace ChroniaHelper.Entities;

/// <summary>
/// 瀑布内玩家无法开始攀爬，也不能保持攀爬。
/// 判定体积 = 房间里每个 Waterfall 的范围。
/// </summary>
[CustomEntity("ChroniaHelper/RippleWaterfallNoGrabController")]
public sealed class RippleWaterfallNoGrabController : Entity
{
    private readonly List<Rectangle> volumes = new();
    private readonly List<Rectangle> scratch = new();

    // 只有玩家本体在瀑布内时才启用的攀爬阻挡器：
    // Blocking 由玩家真实位置控制，瀑布外靠近边缘时不会误拦 climb jump。
    private BlockerEntity blocker;

    public RippleWaterfallNoGrabController(EntityData data, Vector2 offset)
        : base(data.Position + offset)
    {
        Visible = false;

        // 比 Player（Depth 0）先更新，保证本帧判定体积是最新的
        Depth = 1;
    }

    [ChroniaHelper.Cores.ExtendedAttributes.LoadHook]
    public static void Load()
    {
        On.Celeste.Player.ClimbBegin += Player_ClimbBegin;
        On.Celeste.Player.ClimbUpdate += Player_ClimbUpdate;
    }

    [ChroniaHelper.Cores.ExtendedAttributes.UnloadHook]
    public static void Unload()
    {
        On.Celeste.Player.ClimbBegin -= Player_ClimbBegin;
        On.Celeste.Player.ClimbUpdate -= Player_ClimbUpdate;
    }

    public override void Added(Scene scene)
    {
        base.Added(scene);

        blocker = new BlockerEntity { Position = Position };
        scene.Add(blocker);
    }

    public override void Removed(Scene scene)
    {
        base.Removed(scene);

        blocker?.RemoveSelf();
        blocker = null;
    }

    private sealed class BlockerEntity : Entity
    {
        public readonly ClimbBlocker Blocker;

        public BlockerEntity()
        {
            Visible = false;
            Blocker = new ClimbBlocker(true) { Blocking = false };
            Add(Blocker);
        }
    }

    internal static void Player_ClimbBegin(On.Celeste.Player.orig_ClimbBegin orig, Player self)
    {
        orig(self);

        if (!self.Dead && PlayerInsideWaterfall(self))
        {
            if (DynamicData.For(self).Get("LiftBoost") is Vector2 liftBoost)
                self.Speed += liftBoost;

            self.StateMachine.State = Player.StNormal;
        }
    }

    internal static int Player_ClimbUpdate(On.Celeste.Player.orig_ClimbUpdate orig, Player self)
    {
        if (!self.Dead && PlayerInsideWaterfall(self))
        {
            if (DynamicData.For(self).Get("LiftBoost") is Vector2 liftBoost)
                self.Speed += liftBoost;

            return Player.StNormal;
        }

        return orig(self);
    }

    private static bool PlayerInsideWaterfall(Player player)
    {
        // 直接扫房间实体：Tracker 对房间里没出现过的类型会抛异常
        foreach (Entity entity in player.Scene.Entities)
        {
            if (entity is RippleWaterfallNoGrabController controller && player.CollideCheck(controller))
                return true;
        }

        return false;
    }

    public override void Update()
    {
        base.Update();
        UpdateColliderIfChanged();

        // 只有玩家本体和瀑布判定体积重叠时才启用 ClimbBlocker；
        // 玩家在瀑布外时彻底关闭，避免原版 3px 抓跳探测被瀑布边缘误拦。
        if (blocker != null)
        {
            Player player = Scene?.Tracker?.GetEntity<Player>();
            blocker.Blocker.Blocking = player != null && !player.Dead && player.CollideCheck(this);
        }

        // ClimbBlocker 阻止「开始抓」，已经抓着的玩家由这里踢回 StNormal，
        // 覆盖被移动实体带进瀑布的情况
        ForceReleaseGrabInside();
    }

    private void ForceReleaseGrabInside()
    {
        if (Collider == null)
            return;

        Player player = Scene?.Tracker?.GetEntity<Player>();

        if (player == null || player.Dead || player.StateMachine.State != Player.StClimb)
            return;

        if (!player.CollideCheck(this))
            return;

        if (DynamicData.For(player).Get("LiftBoost") is Vector2 liftBoost)
            player.Speed += liftBoost;

        // 切回普通状态会走 ClimbEnd，抓取立即松开；这一帧的 ClimbBlocker 会阻止重新抓回去
        player.StateMachine.State = Player.StNormal;
    }

    private void UpdateColliderIfChanged()
    {
        scratch.Clear();

        foreach (Entity entity in Scene.Entities)
        {
            if (entity is not RippleWaterfall waterfall || !waterfall.Active)
                continue;

            // 瀑布占据 [X, X + Width) × [Y, Y + 绘制高度)，直接与可见瀑布一致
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
            if (blocker != null)
                blocker.Collider = null;
            return;
        }

        Collider[] colliders = new Collider[volumes.Count];
        Collider[] blockerColliders = blocker != null ? new Collider[volumes.Count] : null;

        for (int i = 0; i < volumes.Count; i++)
        {
            Rectangle volume = volumes[i];
            colliders[i] = new Hitbox(volume.Width, volume.Height, volume.X - X, volume.Y - Y);

            if (blockerColliders != null)
            {
                blockerColliders[i] = new Hitbox(volume.Width, volume.Height, volume.X - blocker.X, volume.Y - blocker.Y);
            }
        }

        Collider = new ColliderList(colliders);

        if (blocker != null)
            blocker.Collider = new ColliderList(blockerColliders);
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

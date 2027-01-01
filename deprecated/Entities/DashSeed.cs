// [DEPRECATED] 旧版 DashSeed（花瓣环 / 遮蔽 / 复活 / 持有 HUD 版本），已由 Entities/DashSeed.cs 重写；仅保留参考，不参与编译。
using System.Collections;
using Celeste.Mod.Entities;
using ChroniaHelper;
using ChroniaHelper.Cores;
using ChroniaHelper.Utils;

namespace ChroniaHelper.Entities;

/// <summary>
/// 冲刺籽，拥有三个状态：
/// Normal：StrawberrySeed，alpha 1，花瓣环半径正常、alpha 1，可拾取。
/// Occluded：GhostberrySeed，alpha 0.8，花瓣环半径缩小、alpha 0.6，不可拾取；解除遮蔽立即 Normal。
/// Picked：留下 outline，花瓣环半径缩小、alpha 0.6；被消耗后经过 returnTime 回到 Normal。
/// 所有状态切换都会加速花瓣环旋转。
/// </summary>
[Tracked]
[CustomEntity("ChroniaHelper/DashSeed")]
[ExA.Credits("Inspiration and code provided by RogerNF")]
[System.Obsolete("Deprecated: 旧版 DashSeed（花瓣环 / 遮蔽 / 复活 / 持有 HUD 版本），仅保留参考；新实现见 Entities/DashSeed.cs。")]
public class DashSeed : BaseEntity
{
    private enum SeedState
    {
        Normal,
        Occluded,
        Picked,
    }

    private const float NormalRadius = 8f;
    private const float PickedRadius = 5f;
    private const float OccludedRadius = 9f;
    private const float NormalAlpha = 1f;
    private const float OccludedAlpha = 0.6f;
    private const float TransitionDuration = 0.3f;
    private const float OriginPetalSize = 6.4f;

    // 跟随玩家时的小花瓣环
    private const float FollowRadius = 4.5f;
    private const float FollowPetalSize = 3.8f;

    // 队首（最先拾取的那颗）的跟随花瓣环半径和花瓣大小更大，其余籽的 alpha 为 0.4
    private const float FollowHeadRadius = 6.5f;
    private const float FollowHeadPetalScale = 1.2f;
    private const float FollowOtherAlpha = 0.4f;

    // 跟随花瓣环展开/收起动画时长
    private const float FollowRingExpandDuration = 0.25f;
    private const float FollowRingCollapseDuration = 0.25f;

    // [DEPRECATED] 以下自动间距/避让参数仅由已停用的跟随逻辑使用；代码保留待调。
    private const float FollowMinSeparation = 16f;

    // [DEPRECATED] 沿轨迹搜索目标时的步长（PastPoints 点数；每点约 3px）
    private const int FollowSearchStep = 1;

    // [DEPRECATED] 队首临时槽位间距
    private const int FollowHeadPointStep = 5;

    // [DEPRECATED] 临时跟随速率；原版 Leader 使用自己的 1 - 0.01^dt。
    private const float FollowEaseRate = 4.60517f;

    private Sprite sprite;
    private Sprite ghostSprite;
    private Follower follower;
    private Wiggler wiggler;
    private SineWave sine;
    private Shaker shaker;
    private VertexLight light;
    private Tween lightTween;
    private BloomPoint bloom;
    private ParticleType burstParticle;

    private Player player;
    private Vector2 start;

    // 重生点世界坐标；籽固定在面板位置，不会粘在任何移动实体上
    private Vector2 Origin => start;

    private bool wasInWater;

    private float seedPetals;

    private PetalRing petalRing;
    private PetalRing followRing;
    private bool followRingShown;
    private float followRingTargetRadius = FollowRadius;
    private float followRingTargetAlpha = NormalAlpha;
    private float followRingTargetPetalScale = 1f;

    // [DEPRECATED] 非队首籽的目标槽位；仅由已停用的自动间距逻辑使用。
    private int followTargetIndex = -1;
    private readonly List<DashSeed> occludedSeeds = new();

    // Picked 尚未重生时就又被遮蔽：等重生完成后再转入 Occluded
    private bool pendingOcclusion;

    private SeedState state = SeedState.Normal;
    private bool showOutline;

    private float returnTime;

    private int seedDashes = 1;
    private int remainingDashes;

    private int initDepth;
    private int depthOnTouch = -1000000;

    private int sfxVariant;

    private string pulseSfx, touchSfx, poofSfx, appearSfx;
    private string particlePath;
    private CColor spriteColor, particleColor1, particleColor2;

    private Color seedColor;

    private float bloomAlpha;
    private float bloomRadius;

    private OriginMarker marker;
    private string outlineTexture;
    private int outlineDepth;

    public DashSeed(EntityData data, Vector2 offset)
        : base(data, offset)
    {
        start = Position;

        Depth = initDepth = data.Int("depth", -12000);
        seedPetals = Math.Max(1f, data.Float("petals", 3f));
        sfxVariant = Calc.Random.Next(4);
        seedDashes = data.Int("seedDashes", 1).ClampMin(1); // Temporary clamped for now
        remainingDashes = seedDashes;
        returnTime = data.Float("returnTime", 0.5f).ClampMin(0f);
        outlineTexture = data.Attr("outlineTexture", "ClimbUpHelper/DashSeed/seed_outline");
        outlineDepth = data.Int("outlineDepth", 0);
        Collider = new Hitbox(12f, 12f, -6f, -6f); // 可开放，暂时不开放

        Add(follower = new Follower(OnGainLeader, OnLoseLeader));
        follower.FollowDelay = 0.2f;
        follower.PersistentFollow = false;
        // 恢复原版 Leader 跟随：由 Leader 按原版 5 个 PastPoint 槽位和原版平滑系数移动。
        follower.MoveTowardsLeader = true;

        Add(new PlayerCollider(OnPlayer));

        // 保留开放属性但暂时不开放
        float wiggleDuration = data.Float("wiggleDuration", 0.5f).ClampMin(Engine.DeltaTime / 2f);
        float wiggleFrequency = data.Float("wiggleFrequency", 4f);

        Add(wiggler = Wiggler.Create(wiggleDuration, wiggleFrequency, v =>
        {
            if (sprite != null)
                sprite.Scale = Vector2.One * (1f + 0.2f * v);
        }));

        // 保留开放属性但暂时不开放
        float waveFrequency = data.Float("waveFrequency", 0.5f);
        float waveOffset = data.Float("waveOffset", 0f);
        Add(sine = new SineWave(waveFrequency, waveOffset).Randomize());
        Add(shaker = new Shaker(false));

        bloomAlpha = data.Float("bloomAlpha", 0.5f);
        bloomRadius = data.Float("bloomRadius", 12f);
        Add(bloom = new BloomPoint(bloomAlpha, bloomRadius));

        CColor lightColor = data.PackColor("lightColor", CColor.White);
        int startFade = data.Int("lightStartFade", 16);
        int endFade = data.Int("lightEndFade", 24);
        Add(light = new VertexLight(lightColor.color, lightColor.alpha, startFade, endFade));
        Add(lightTween = light.CreatePulseTween());

        spriteColor = data.PackColor("spriteColor", new CColor(Color.White, 1f));
        seedColor = spriteColor.Parsed();

        // Normal / Picked：普通草莓籽，alpha 1
        sprite = GFX.SpriteBank.Create("strawberrySeed");
        sprite.Color = new Color(seedColor.R, seedColor.G, seedColor.B, 1f);
        sprite.Position = new Vector2(sine.Value * 2f, sine.ValueOverTwo);
        Add(sprite);

        // Occluded：ghost 籽，alpha 1（本体不做 alpha 变化）
        ghostSprite = GFX.SpriteBank.Create("ghostberrySeed");
        ghostSprite.Color = new Color(seedColor.R, seedColor.G, seedColor.B, 1f);
        ghostSprite.Position = sprite.Position;
        ghostSprite.Visible = false;
        Add(ghostSprite);

        pulseSfx = data.Attr("pulseSfx", "event:/game/general/seed_pulse");
        touchSfx = data.Attr("touchSfx", "event:/game/general/seed_touch");
        poofSfx = data.Attr("poofSfx", "event:/game/general/seed_poof");
        appearSfx = data.Attr("appearSfx", "event:/game/general/seed_reappear");

        particlePath = data.Attr("particleSprite", "particles/shatter");
        particleColor1 = data.PackColor("particleColor1", CColor.White);
        particleColor2 = data.PackColor("particleColor2", new CColor(Color.Gray));
    }

    /// <summary>面板填写的花瓣数量（支持小数；HUD 显示时四舍五入）。</summary>
    public int Petals => Math.Max(1, (int)MathF.Round(seedPetals));

    /// <summary>实际的花瓣数量（可能为小数，用于花瓣环的过渡态）。</summary>
    public float PetalCount => seedPetals;

    // 每个籽的花瓣环初始角速度带一点随机（方向和大小都随机）
    private static float RandomRingSpeed()
    {
        // 基础旋转速度只取正值，避免出现逆时针
        return Calc.Random.Range(18f, 42f);
    }

    public override void Added(Scene scene)
    {
        base.Added(scene);

        marker = new OriginMarker(GFX.Game[outlineTexture], start, outlineDepth);
        scene.Add(marker);

        petalRing = new PetalRing(
            Origin,
            NormalRadius,
            OriginPetalSize,
            seedPetals,
            initDepth,
            NormalAlpha,
            bloomAlpha,
            bloomRadius);

        scene.Add(petalRing);
        petalRing.RotationSpeed = RandomRingSpeed();

        followRing = new PetalRing(
            Origin,
            FollowRadius,
            FollowPetalSize,
            seedPetals,
            depthOnTouch + 1,
            NormalAlpha,
            bloomAlpha,
            FollowRadius + FollowPetalSize * 1.5f,
            startHidden: true);
        followRing.Visible = false;
        // 和 origin 花瓣环使用同一个角速度
        followRing.RotationSpeed = petalRing.RotationSpeed;
        scene.Add(followRing);

        // [DEPRECATED] HUD 已弃用，不再由 DashSeed 创建；代码保留。
        // if (DashSeedInventoryHUD.Enabled && !DashSeedInventoryHUD.ExistsIn(scene))
        //     scene.Add(new DashSeedInventoryHUD());

        SetState(SeedState.Normal, false);
    }

    public override void Awake(Scene scene)
    {
        base.Awake(scene);
        level = SceneAs<Level>();

        float phase = 1f - seedPetals / (scene.Tracker.CountEntities<DashSeed>() + 1f);
        phase = Calc.Clamp(0.25f + phase * 0.75f, 0f, 1f);
        sprite.PlayOffset("idle", phase);
        ghostSprite.PlayOffset("idle", phase);

        // 播到第 19 帧时闪光、发粒子和音效（只对普通草莓籽）
        sprite.OnFrameChange = _ =>
        {
            if (Visible && state != SeedState.Occluded && sprite.CurrentAnimationID == "idle" && sprite.CurrentAnimationFrame == 19)
            {
                Audio.Play(pulseSfx, Position, "count", (float)sfxVariant);
                lightTween.Start();
                level.Displacement.AddBurst(Position, 0.6f, 8f, 20f, 0.2f);
            }
        };

        burstParticle = CreateBurstParticle(particlePath, particleColor1.Parsed(), particleColor2.Parsed());
    }

    public override void Update()
    {
        base.Update();

        // [DEPRECATED] 已恢复原版 Leader 跟随；临时跟随/自动间距逻辑停用，代码保留待调。
        // if (IsOldestHeld())
        //     UpdateSimpleFollow();
        // else
        //     UpdateFollowTarget();

        if (followRing != null)
        {
            bool shouldShow = state == SeedState.Picked && follower.HasLeader && Visible;

            if (shouldShow)
            {
                followRing.Visible = true;
                followRing.Position = Position;

                bool isHead = IsOldestHeld();
                // 队首花瓣环比其它跟随花瓣环前移一层，置于其它之上
                followRing.Depth = depthOnTouch + (isHead ? 2 : 1);
                float wantedRadius = isHead ? FollowHeadRadius : FollowRadius;
                float wantedAlpha = isHead ? NormalAlpha : FollowOtherAlpha;
                float wantedPetalScale = isHead ? FollowHeadPetalScale : 1f;

                if (!followRingShown)
                {
                    followRingShown = true;
                    followRingTargetRadius = wantedRadius;
                    followRingTargetAlpha = wantedAlpha;
                    followRingTargetPetalScale = wantedPetalScale;

                    // 拾取动画：原来的半径 / alpha / 花瓣大小展开 + 随机加速旋转
                    followRing.AnimateTo(
                        wantedRadius,
                        wantedAlpha,
                        FollowRingExpandDuration,
                        true,
                        wantedPetalScale);
                    followRing.SyncAngleAndSpinFrom(petalRing);
                }
                else if (wantedRadius != followRingTargetRadius
                    || wantedAlpha != followRingTargetAlpha
                    || wantedPetalScale != followRingTargetPetalScale)
                {
                    // 队首变化（前一颗被消耗/掉落）时，平滑切换半径、alpha 和花瓣大小
                    followRingTargetRadius = wantedRadius;
                    followRingTargetAlpha = wantedAlpha;
                    followRingTargetPetalScale = wantedPetalScale;
                    followRing.AnimateTo(
                        wantedRadius,
                        wantedAlpha,
                        FollowRingExpandDuration,
                        false,
                        wantedPetalScale);
                }
            }
            else if (followRingShown)
            {
                followRingShown = false;

                // 不再更新 Position：花瓣环留在原地收缩，不跟着籽瞬间回到出生点
                followRing.AnimateTo(0f, 0f, FollowRingCollapseDuration);
            }
            else if (followRing.Visible && !followRing.IsAnimating)
            {
                followRing.Visible = false;
            }
        }

        Vector2 spritePosition = new Vector2(sine.Value * 2f, sine.ValueOverTwo) + shaker.Value;
        sprite.Position = spritePosition;
        ghostSprite.Position = spritePosition;

        if (marker != null)
        {
            marker.Position = Origin;
            marker.Visible = showOutline && (follower.HasLeader || !Visible);
        }

        if (petalRing != null)
            petalRing.Position = Origin;

        // 遮蔽状态不可拾取，也不执行失去/冲刺逻辑
        if (state == SeedState.Occluded)
            return;

        UpdateLosing();
        UpdateDash();
    }

    /// <summary>
    /// [DEPRECATED] 队首的临时跟随逻辑：原版槽位间距 5、原版跟随速度。
    /// 已恢复原版 Leader 跟随，本方法停用，代码保留待调。
    /// </summary>
    [System.Obsolete("Deprecated: 已恢复原版 Leader 跟随，临时跟随逻辑停用；代码保留待调。")]
    private void UpdateSimpleFollow()
    {
        if (!follower.HasLeader || player == null || state != SeedState.Picked)
            return;

        if (follower.DelayTimer > 0f)
            return;

        List<Vector2> points = player.Leader?.PastPoints;

        if (points == null || points.Count == 0)
            return;

        int followIndex = follower.FollowIndex;

        if (followIndex < 0)
            return;

        int targetIndex = FollowHeadPointStep * (followIndex + 1);

        // 与原版 Leader 一样：路径还不够长时这一帧不动
        if (targetIndex >= points.Count)
            return;

        Vector2 target = points[targetIndex];
        Position += (target - Position) * (1f - MathF.Exp(-FollowEaseRate * Engine.DeltaTime));
    }

    /// <summary>
    /// [DEPRECATED] 非队首籽的自动跟随/避让（带目标槽位记忆）：
    /// 已恢复原版 Leader 跟随，本方法停用，代码保留待调。
    /// </summary>
    [System.Obsolete("Deprecated: 已恢复原版 Leader 跟随，自动间距/避让逻辑停用；代码保留待调。")]
    private void UpdateFollowTarget()
    {
        if (!follower.HasLeader || player == null || state != SeedState.Picked)
            return;

        if (follower.DelayTimer > 0f)
            return;

        List<Vector2> points = player.Leader?.PastPoints;

        if (points == null || points.Count == 0)
            return;

        List<Vector2> previousPositions = new();

        foreach (Follower other in player.Leader.Followers)
        {
            if (other == follower)
                break;

            if (other.Entity is DashSeed)
                previousPositions.Add(other.Entity.Position);
        }

        int startIndex = NearestPathIndex(points, Position);

        // 目标槽位初始化 / 轨迹重采样后越界时，从当前位置重新开始
        if (followTargetIndex < 0 || followTargetIndex >= points.Count)
            followTargetIndex = startIndex;

        if (IsTooClose(Position, previousPositions))
        {
            // 自己已经太靠近前面的籽：沿轨迹往回（更老的点）找安全点
            int safe = FindSafeBackwardIndex(points, startIndex, previousPositions);

            if (safe < 0)
                return;

            followTargetIndex = safe;
        }
        else if (IsTooClose(points[followTargetIndex], previousPositions))
        {
            // 目标点因前面的籽后退而变得不安全：往回找第一个安全点
            int safe = FindSafeBackwardIndex(points, followTargetIndex, previousPositions);

            if (safe < 0)
                return;

            followTargetIndex = safe;
        }
        else
        {
            // 目标安全时，逐点向前推进到最远安全点，间距自动调整
            while (followTargetIndex > 0)
            {
                int next = Math.Max(0, followTargetIndex - FollowSearchStep);

                if (IsTooClose(points[next], previousPositions))
                    break;

                followTargetIndex = next;
            }
        }

        Vector2 target = points[followTargetIndex];
        Position += (target - Position) * (1f - MathF.Exp(-FollowEaseRate * Engine.DeltaTime));
    }

    [System.Obsolete("Deprecated: 仅由已停用的自动间距逻辑使用；代码保留待调。")]
    private int FindSafeBackwardIndex(List<Vector2> points, int fromIndex, List<Vector2> previousPositions)
    {
        for (int i = Math.Max(0, fromIndex); i < points.Count; i += FollowSearchStep)
        {
            if (!IsTooClose(points[i], previousPositions))
                return i;
        }

        return -1;
    }

    [System.Obsolete("Deprecated: 仅由已停用的自动间距逻辑使用；代码保留待调。")]
    private static int NearestPathIndex(List<Vector2> points, Vector2 position)
    {
        int bestIndex = 0;
        float bestDistance = float.MaxValue;

        for (int i = 0; i < points.Count; i++)
        {
            float distance = Vector2.DistanceSquared(points[i], position);

            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestIndex = i;
            }
        }

        return bestIndex;
    }

    [System.Obsolete("Deprecated: 仅由已停用的自动间距逻辑使用；代码保留待调。")]
    private bool IsTooClose(Vector2 position, List<Vector2> previousPositions)
    {
        float minDistanceSquared = FollowMinSeparation * FollowMinSeparation;

        foreach (Vector2 other in previousPositions)
        {
            if (Vector2.DistanceSquared(position, other) < minDistanceSquared)
                return true;
        }

        return false;
    }

    /// <summary>切换三态并同步 sprite、花瓣环、outline、拾取判定。</summary>
    private void SetState(SeedState newState, bool spin = true)
    {
        state = newState;

        switch (newState)
        {
            case SeedState.Normal:
                sprite.Visible = true;
                ghostSprite.Visible = false;
                Collidable = true;
                showOutline = false;

                if (spin)
                    petalRing?.AnimateTo(NormalRadius, NormalAlpha, TransitionDuration, true, 1f);
                else if (petalRing != null)
                    petalRing.PetalScale = 1f;

                break;

            case SeedState.Occluded:
                sprite.Visible = false;
                ghostSprite.Visible = true;
                Collidable = false;
                showOutline = false;

                // Occluded: 半径 +1、花瓣 alpha 0.6、花瓣大小 0.7
                petalRing?.AnimateTo(OccludedRadius, OccludedAlpha, TransitionDuration, spin, 0.8f);
                break;

            case SeedState.Picked:
                sprite.Visible = true;
                ghostSprite.Visible = false;
                Collidable = false;
                showOutline = true;

                petalRing?.AnimateTo(PickedRadius, OccludedAlpha, TransitionDuration, spin, 1f);
                break;
        }
    }

    private void OnPlayer(Player player)
    {
        if (state != SeedState.Normal)
            return;

        Audio.Play(touchSfx, Position, "count", (float)sfxVariant);
        this.player = player;
        player.Leader.GainFollower(follower);
        Depth = depthOnTouch;

        SetState(SeedState.Picked);
        OccludeSamePetalSeeds();
    }

    /// <summary>拾取时把同花瓣数量的其他籽变为 Occluded；未重生的 Picked 籽立即重生后转入遮蔽。</summary>
    private void OccludeSamePetalSeeds()
    {
        occludedSeeds.Clear();

        if (Scene == null)
            return;

        foreach (Entity entity in Scene.Entities)
        {
            if (entity is not DashSeed other
                || other == this
                || other.seedPetals != seedPetals)
            {
                continue;
            }

            if (other.state == SeedState.Normal)
            {
                other.SetState(SeedState.Occluded);
                other.EmitOcclusionParticles();
                occludedSeeds.Add(other);
            }
            else if (other.state == SeedState.Picked)
            {
                // 还没重生完：等它完成重生后再转入 Occluded
                other.pendingOcclusion = true;
                occludedSeeds.Add(other);
            }
            else
            {
                // 已经是遮蔽状态，接管到当前组里，取消遮蔽时一起恢复
                occludedSeeds.Add(other);
            }
        }
    }

    /// <summary>不再被遮蔽时立即全部恢复 Normal。</summary>
    private void RestoreOccludedSeeds()
    {
        foreach (DashSeed seed in occludedSeeds)
        {
            if (seed == null || seed.Scene == null)
                continue;

            if (seed.state == SeedState.Picked)
            {
                // 还在重生中：取消“重生后遮蔽”，让它正常回到 Normal
                seed.pendingOcclusion = false;
                continue;
            }

            seed.SetState(SeedState.Normal);
            seed.EmitOcclusionParticles();
        }

        occludedSeeds.Clear();
    }

    /// <summary>遮蔽发生/解除时在籽的位置发射 3 颗粒子。</summary>
    private void EmitOcclusionParticles()
    {
        if (level == null || burstParticle == null)
            return;

        for (int i = 0; i < 3; i++)
        {
            float angle = Calc.Random.NextFloat(MathHelper.TwoPi);
            level.ParticlesFG.Emit(burstParticle, 1, Position + Calc.AngleToVector(angle, 4f), Vector2.Zero, angle);
        }
    }

    private void OnGainLeader()
    {
        followTargetIndex = -1;
        wiggler.Start();
        remainingDashes = seedDashes;
    }

    private void OnLoseLeader()
    {
        followTargetIndex = -1;

        if (state != SeedState.Picked)
            return;

        RestoreOccludedSeeds();
        Add(new Coroutine(ReturnRoutine()));
    }

    /// <summary>Picked 被消耗：经过 returnTime 后回到 Normal。</summary>
    private IEnumerator ReturnRoutine()
    {
        Audio.Play(poofSfx, Position);
        Collidable = false;
        sprite.Scale = Vector2.One * 2f;
        yield return 0.05f;
        Input.Rumble(RumbleStrength.Medium, RumbleLength.Medium);

        for (int i = 0; i < 6; i++)
        {
            float angle = Calc.Random.NextFloat(MathHelper.TwoPi);
            level.ParticlesFG.Emit(burstParticle, 1, Position + Calc.AngleToVector(angle, 4f), Vector2.Zero, angle);
        }

        Visible = false;
        Depth = initDepth;

        if (light != null)
            light.Visible = false;

        if (bloom != null)
            bloom.Visible = false;

        yield return returnTime;

        Audio.Play(appearSfx, Position, "count", (float)sfxVariant);

        Position = Origin;
        shaker.ShakeFor(0.4f, false);
        sprite.Scale = Vector2.One;
        Visible = true;

        if (light != null)
            light.Visible = true;

        if (bloom != null)
            bloom.Visible = true;

        // 重生完成后，如果期间又被同花瓣籽遮蔽，则立即转入 Occluded
        if (pendingOcclusion)
        {
            pendingOcclusion = false;
            SetState(SeedState.Occluded);
            EmitOcclusionParticles();
        }
        else
        {
            SetState(SeedState.Normal);
        }

        level.Displacement.AddBurst(Position, 0.2f, 8f, 28f, 0.2f);
    }

    private void UpdateLosing()
    {
        if (!follower.HasLeader || player == null)
            return;

        bool inWater = player.CollideCheck<Water>();

        // 与原版草莓的收集条件一致：OnSafeGround（安全地面）+ OnGround（脚下真的有 Solid / JumpThru）。
        bool onSafeGround = player.OnSafeGround && player.OnGround();

        // 原版草莓籽在玩家「接触过安全地面后起跳」的向上速度时也会掉。
        bool jumpedFromSafeGround = player.Speed.Y < 0f
            && player.OnSafeGround
            && !inWater
            && !wasInWater;

        if (onSafeGround || jumpedFromSafeGround)
            player.Leader.LoseFollower(follower);

        wasInWater = inWater;
    }

    private void UpdateDash()
    {
        if (follower.HasLeader && IsOldestHeld())
        {
            TrySeedDash();
        }
    }

    /// <summary>玩家没有冲刺却仍在按冲刺键时，消耗自己一点额度替玩家发起冲刺。</summary>
    private void TrySeedDash()
    {
        if (remainingDashes <= 0 || player.Dashes > 0 || !CanSeedDash())
        {
            return;
        }

        remainingDashes--;

        // 补一格冲刺给引擎扣，再走原版冲刺流程（方向由引擎按当前瞄准决定）
        player.Dashes = 1;
        player.StartDash();
        player.StateMachine.State = 2;

        if (remainingDashes <= 0)
        {
            player.Leader.LoseFollower(follower);
        }
    }

    /// <summary>是否到了可以替玩家发起冲刺的时机。</summary>
    private bool CanSeedDash()
    {
        bool inWater = player.CollideCheck<Water>();

        // 只接管理论上能起冲的状态（Normal / Climb / Swim / 红冲 / 受击 / 发射 / 星飞）；
        // 冲刺中、梦冲、飞行器、过场不接管，避免在这些状态里硬插一次冲刺
        int state = player.StateMachine.State;

        if (state is not (Player.StNormal
            or Player.StClimb
            or Player.StSwim
            or Player.StRedDash
            or Player.StHitSquash
            or Player.StLaunch
            or Player.StStarFly))
        {
            return false;
        }

        // 水里如果玩家自己还有冲刺（Dashes > 0），优先用水中的冲刺，籽不介入；
        // 但 Dashes == 0 时（例如序章 inventory）玩家无法冲刺，允许消耗籽发起冲刺。
        if (inWater && player.Dashes > 0)
        {
            return false;
        }

        return (Input.CrouchDashPressed || Input.DashPressed)
            && player.dashCooldownTimer <= 0f
            && !player.StateMachine.Locked
            && (TalkComponent.PlayerOver == null || !Input.Talk.Pressed);
    }

    /// <summary>该籽是否是玩家当前「最先捡起」的那一颗。</summary>
    private bool IsOldestHeld()
    {
        if (player?.Leader?.Followers == null)
            return false;

        foreach (Follower other in player.Leader.Followers)
        {
            if (other.Entity is DashSeed)
                return other == follower;
        }

        return false;
    }

    public override void Removed(Scene scene)
    {
        base.Removed(scene);

        marker?.RemoveSelf();
        petalRing?.RemoveSelf();
        followRing?.RemoveSelf();
    }

    private ParticleType CreateBurstParticle(string path, Color color1, Color color2) => new ParticleType
    {
        Source = GFX.Game[path],
        Color = color1,
        Color2 = color2,
        ColorMode = ParticleType.ColorModes.Fade,
        LifeMin = 0.3f,
        LifeMax = 0.4f,
        Size = 0.8f,
        SizeRange = 0.3f,
        ScaleOut = true,
        Direction = 0f,
        DirectionRange = 0f,
        SpeedMin = 100f,
        SpeedMax = 140f,
        SpeedMultiplier = 1E-05f,
        RotationMode = ParticleType.RotationModes.SameAsDirection
    };

    /// <summary>留在原位的虚线位置指示，籽被带走时显示。</summary>
    private sealed class OriginMarker : Entity
    {
        private readonly Image image;

        private float timer;

        public OriginMarker(MTexture texture, Vector2 position, int depth)
            : base(position)
        {
            Depth = depth;
            Visible = false;
            Collidable = false;

            Add(image = new Image(texture));
            image.CenterOrigin();
        }

        public override void Update()
        {
            base.Update();

            timer += Engine.DeltaTime;
            image.Color = Color.White * (0.55f + 0.2f * (float)Math.Sin(timer * 3f));
        }
    }
}

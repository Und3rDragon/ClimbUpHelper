using System.Collections;
using Celeste.Mod.Entities;
using ChroniaHelper;
using ChroniaHelper.Cores;
using ChroniaHelper.Utils;

namespace ChroniaHelper.Entities;

/// <summary>
/// 冲刺籽：
/// - 重生型使用普通草莓籽 sprite，拾取后跟随玩家；丢失后回到原位并重生。
/// - 不重生型使用 ghost sprite，拾取时花瓣收缩消失、不留下 outline；丢失后淡出并删除。
/// 两种类型都自带冲刺额度，玩家没有冲刺却按冲刺键时由最先捡起的籽替玩家起冲。
/// 持有队列由 DashSeedInventoryHUD 显示花瓣数量。
/// </summary>
[Tracked]
[CustomEntity("ChroniaHelper/DashSeed")]
[ExA.Credits("Inspiration and code provided by RogerNF")]
public class DashSeed : BaseEntity
{
    private const float RespawnDelay = 0.1f;
    private const float OriginRadius = 8f;
    private const float OriginPetalSize = 6.4f;
    private const float NonRespawnPetalScale = 0.6f;
    private const float PickupFadeDuration = 0.5f;
    private const float NonRespawnDeleteDuration = 0.5f;
    private const float AlphaAfterPickup = 0.8f;

    private Sprite sprite;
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

    // 上一帧玩家是否在水里，用于排除「从水里起跳」
    private bool wasInWater;

    // 不重生型花瓣半径正弦波动的时间
    private float radiusWaveTime;

    // 面板指定的花瓣数量（至少 1）
    private int seedPetals;

    // 重生点处的花瓣环（显示花瓣数量）
    private PetalRing petalRing;

    // 是否留下原位的虚线 outline
    private bool showOutline = true;

    // 同花瓣数量的籽：拾取其中一颗时，其余先被遮蔽；取消遮蔽后各自重生
    private readonly List<DashSeed> puffedSeeds = new();
    private bool puffed;

    // 不重生型：丢失后是否正在淡出删除
    private bool nonRespawnDeleting;

    // 重生型为 true；不重生型为 false
    private bool respawnable;

    // 面板指定的每颗籽的额度 / 这颗籽剩余的额度（耗尽即丢失）
    private int seedDashes = 1;
    private int remainingDashes;

    private int initDepth;
    private int depthOnTouch = -1000000;

    // 音效变体：生成时随机取 0~3，和花瓣数量无关
    private int sfxVariant;

    private string pulseSfx, touchSfx, poofSfx, appearSfx;
    private string particlePath;
    private CColor spriteColor, particleColor1, particleColor2;

    private float bloomAlpha;
    private float bloomRadius;

    // 留在原位的虚线位置指示
    private OriginMarker marker;
    private string outlineTexture;
    private int outlineDepth;

    public DashSeed(EntityData data, Vector2 offset)
        : base(data, offset)
    {
        start = Position;

        Depth = initDepth = data.Int("depth", -12000);
        respawnable = data.Bool("respawnable", true);
        seedPetals = Math.Max(1, data.Int("petals", 3));
        sfxVariant = Calc.Random.Next(4);
        seedDashes = data.Int("seedDashes", 1);
        remainingDashes = seedDashes;
        outlineTexture = data.Attr("outlineTexture", "ClimbUpHelper/DashSeed/seed_outline");
        outlineDepth = data.Int("outlineDepth", 0);
        Collider = new Hitbox(12f, 12f, -6f, -6f); // TODO: 后续可开放为面板属性

        Add(follower = new Follower(OnGainLeader, OnLoseLeader));
        follower.FollowDelay = 0.2f;

        // 切房间时籽不保留
        follower.PersistentFollow = false;

        // 像原版冲刺水晶一样固定在面板位置，永远不粘任何移动实体
        // （不使用 StaticMover，避免被 FallingBlock 或 helper 的移动平台带走）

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

        // 不提供 sprite 修改选项：重生型用普通草莓籽，不重生型用 ghost
        sprite = GFX.SpriteBank.Create(respawnable ? "strawberrySeed" : "ghostberrySeed");
        sprite.Position = new Vector2(sine.Value * 2f, sine.ValueOverTwo);
        spriteColor = data.PackColor("spriteColor", new CColor(Color.White, 0.8f));
        sprite.Color = spriteColor.Parsed();
        Add(sprite);

        pulseSfx = data.Attr("pulseSfx", "event:/game/general/seed_pulse");
        touchSfx = data.Attr("touchSfx", "event:/game/general/seed_touch");
        poofSfx = data.Attr("poofSfx", "event:/game/general/seed_poof");
        appearSfx = data.Attr("appearSfx", "event:/game/general/seed_reappear");

        particlePath = data.Attr("particleSprite", "particles/shatter");
        particleColor1 = data.PackColor("particleColor1", CColor.White);
        particleColor2 = data.PackColor("particleColor2", new CColor(Color.Gray));
    }

    /// <summary>面板填写的花瓣数量。</summary>
    public int Petals => seedPetals;

    /// <summary>是否为重生型。</summary>
    public bool Respawnable => respawnable;

    public override void Added(Scene scene)
    {
        base.Added(scene);

        marker = new OriginMarker(GFX.Game[outlineTexture], start, outlineDepth);
        scene.Add(marker);

        // 重生点处用花瓣环显示花瓣数量；不重生型的 petal 大小为重生型的 0.6 倍
        float originPetalSize = respawnable ? OriginPetalSize : OriginPetalSize * NonRespawnPetalScale;

        petalRing = new PetalRing(
            Origin,
            OriginRadius,
            originPetalSize,
            seedPetals,
            initDepth,
            spriteColor.alpha,
            bloomAlpha,
            bloomRadius);

        scene.Add(petalRing);

        // 房间里有籽就有 HUD：由第一颗籽创建；HUD 是 Global，切房间、死亡重载都不会被卸载
        if (!DashSeedInventoryHUD.ExistsIn(scene))
            scene.Add(new DashSeedInventoryHUD());
    }

    public override void Awake(Scene scene)
    {
        base.Awake(scene);
        level = SceneAs<Level>();

        float phase = 1f - (float)seedPetals / (scene.Tracker.CountEntities<DashSeed>() + 1f);
        phase = Calc.Clamp(0.25f + phase * 0.75f, 0f, 1f);
        sprite.PlayOffset("idle", phase);

        // 播到第 19 帧时闪光、发粒子和音效
        sprite.OnFrameChange = _ =>
        {
            if (Visible && sprite.CurrentAnimationID == "idle" && sprite.CurrentAnimationFrame == 19)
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

        // 不重生型：花瓣半径随时间做 ±1 的正弦波动（遮蔽期间也继续）
        if (!respawnable && petalRing != null)
        {
            radiusWaveTime += Engine.DeltaTime;
            petalRing.RadiusOffset = MathF.Sin(radiusWaveTime * MathHelper.TwoPi) * 1f;
        }

        // 被同花瓣数量的籽遮蔽：保持隐藏，但花瓣环和 outline 的表现与重生型一致
        if (puffed)
        {
            if (marker != null)
            {
                marker.Position = Origin;
                marker.Visible = showOutline;
            }

            if (petalRing != null)
            {
                petalRing.Position = Origin;
                petalRing.Visible = true;
            }

            return;
        }

        UpdateLosing();
        UpdateDash();

        if (marker != null)
        {
            marker.Position = Origin;
            marker.Visible = showOutline && (follower.HasLeader || !Visible);
        }

        // 重生点花瓣环钉在重生点
        if (petalRing != null)
            petalRing.Position = Origin;

        sprite.Position = new Vector2(sine.Value * 2f, sine.ValueOverTwo) + shaker.Value;
    }

    private void UpdateLosing()
    {
        if (!follower.HasLeader || player == null)
            return;

        bool inWater = player.CollideCheck<Water>();

        // 与原版草莓的收集条件一致：OnSafeGround（安全地面）+ OnGround（脚下真的有 Solid / JumpThru）。
        // 水虽然也是 safe ground，但不算地面，所以游泳、水中冲刺这些帧 OnGround 为 false，籽不会误掉。
        bool onSafeGround = player.OnSafeGround && player.OnGround();

        // 原版草莓籽在玩家「接触过安全地面后起跳」的向上速度时也会掉。
        // OnSafeGround 是 Player.Update 开头的快照，起跳那一帧它仍然是 true，正好能抓到这一帧；
        // OnSafeGround 为 false 时（非 safe ground）这条不生效；水里用当前/上一帧的水体碰撞排除，
        // 避免游泳上浮或从水里起跳时误掉。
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

    private void OnGainLeader()
    {
        wiggler.Start();
        remainingDashes = seedDashes;
    }

    private void OnPlayer(Player player)
    {
        if (nonRespawnDeleting)
            return;

        Audio.Play(touchSfx, Position, "count", (float)sfxVariant);
        this.player = player;
        player.Leader.GainFollower(follower);
        Depth = depthOnTouch;
        Collidable = false;

        // 拾取后的花瓣 alpha：
        // 重生型 fade to 0.8；不重生型向外扩大并 fade to 0，然后移除花瓣环。
        showOutline = respawnable;

        if (respawnable)
        {
            // 拾取与遮蔽共用同一套花瓣环表现：8→5 收缩、alpha→0.8、旋转
            ShrinkPetalRing(AlphaAfterPickup);
        }
        else
        {
            PetalRing ring = petalRing;

            if (petalRing != null)
            {
                petalRing.AnimateTo(OriginRadius + 8f, 0f, PickupFadeDuration);
            }

            if (ring != null)
                Add(new Coroutine(RemoveOriginRingAfter(ring, PickupFadeDuration)));

            if (marker != null)
                marker.Visible = false;
        }

        // 同花瓣数量的其他籽先被遮蔽
        PuffSamePetalSeeds();
    }

    private IEnumerator RemoveOriginRingAfter(PetalRing ring, float delay)
    {
        yield return delay;

        ring?.RemoveSelf();

        if (petalRing == ring)
            petalRing = null;
    }

    /// <summary>拾取/遮蔽共用的花瓣环收缩、alpha、旋转表现。</summary>
    private void ShrinkPetalRing(float alpha)
    {
        petalRing?.AnimateTo(5f, alpha, PickupFadeDuration, true);
    }

    /// <summary>拾取时把同房间内相同花瓣数量的其他籽遮蔽掉。</summary>
    private void PuffSamePetalSeeds()
    {
        puffedSeeds.Clear();

        if (Scene == null)
            return;

        foreach (Entity entity in Scene.Entities)
        {
            if (entity is DashSeed other
                && other != this
                && other.seedPetals == seedPetals
                && !other.puffed
                && !other.follower.HasLeader
                && other.Visible)
            {
                other.Puff();
                puffedSeeds.Add(other);
            }
        }
    }

    /// <summary>被拾取的那颗消失时，让所有被遮蔽的同组籽各自进入 0.1s 重生 cd。</summary>
    private void ReleasePuffedSeeds()
    {
        foreach (DashSeed seed in puffedSeeds)
        {
            if (seed != null && seed.Scene != null)
                seed.BeginRespawn();
        }

        puffedSeeds.Clear();
    }

    /// <summary>被同花瓣数量的籽遮蔽：隐藏并播放 puff，但保留 outline 和花瓣环的 0.5 透明状态。</summary>
    internal void Puff()
    {
        if (puffed)
            return;

        puffed = true;
        Visible = false;
        Collidable = false;
        showOutline = true;

        if (marker != null)
        {
            marker.Position = Origin;
            marker.Visible = true;
        }

        if (petalRing != null)
        {
            petalRing.Position = Origin;
            petalRing.Visible = true;

            // 与拾取共用同一个 ShrinkPetalRing，alpha 也一致
            ShrinkPetalRing(AlphaAfterPickup);
        }

        Audio.Play(poofSfx, Position);

        if (level != null && burstParticle != null)
        {
            for (int i = 0; i < 6; i++)
            {
                float angle = Calc.Random.NextFloat(MathHelper.TwoPi);
                level.ParticlesFG.Emit(burstParticle, 1, Position + Calc.AngleToVector(angle, 4f), Vector2.Zero, angle);
            }
        }
    }

    /// <summary>取消遮蔽后进入 0.1s 重生 cd。</summary>
    internal void BeginRespawn()
    {
        if (!puffed)
            return;

        puffed = false;
        Add(new Coroutine(RespawnRoutine()));
    }

    private IEnumerator RespawnRoutine()
    {
        yield return RespawnDelay;

        Audio.Play(appearSfx, Position, "count", (float)sfxVariant);

        Position = Origin;
        shaker.ShakeFor(0.4f, false);
        sprite.Scale = Vector2.One;
        Visible = true;
        Collidable = true;
        showOutline = true;
        petalRing?.ResetPickupAnimation();

        if (level != null)
            level.Displacement.AddBurst(Position, 0.2f, 8f, 28f, 0.2f);
    }

    private void OnLoseLeader()
    {
        if (respawnable)
            Add(new Coroutine(ReturnRoutine()));
        else
            Add(new Coroutine(DeleteRoutine()));

        ReleasePuffedSeeds();
    }

    /// <summary>重生型：丢失后回到原位，0.1s 后重生。</summary>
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

        yield return RespawnDelay;

        Audio.Play(appearSfx, Position, "count", (float)sfxVariant);

        Position = Origin;
        shaker.ShakeFor(0.4f, false);
        sprite.Scale = Vector2.One;
        Visible = true;
        Collidable = true;
        showOutline = true;
        petalRing?.ResetPickupAnimation();
        level.Displacement.AddBurst(Position, 0.2f, 8f, 28f, 0.2f);
    }

    /// <summary>不重生型：本体消失与普通草莓籽一致（poof + 隐藏），只是不重生、直接删除。</summary>
    private IEnumerator DeleteRoutine()
    {
        nonRespawnDeleting = true;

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

        // 普通草莓籽在隐藏后 0.1s 重新出现；不重生型隐藏后删除
        yield return RespawnDelay;
        RemoveSelf();
    }

    public override void Removed(Scene scene)
    {
        base.Removed(scene);

        marker?.RemoveSelf();
        petalRing?.RemoveSelf();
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

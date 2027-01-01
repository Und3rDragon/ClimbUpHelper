using System.Collections;
using Celeste.Mod.Entities;
using ChroniaHelper;
using ChroniaHelper.Cores;
using ChroniaHelper.Utils;

namespace ChroniaHelper.Entities;

/// <summary>
/// 冲刺籽基础版：
/// - 拾取后跟随玩家，由原版 Leader 移动；
/// - 玩家站在安全地面或从安全地面起跳时掉落并直接消失；
/// - 玩家没有冲刺时，由最先拾取的籽代替玩家发起冲刺，消耗 seedDashes 额度；
/// - 被消耗/掉落后直接消失，不再复活；
/// - 不包含花瓣环、Occluded 模式、持有 HUD 或 origin outline。
/// </summary>
[Tracked]
[CustomEntity("ChroniaHelper/DashSeed")]
[ExA.Credits("Inspiration and code provided by RogerNF")]
public class DashSeed : BaseEntity
{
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

    private bool wasInWater;
    private bool disappearing;

    private int seedDashes = 1;
    private int remainingDashes;

    private int initDepth;
    private int depthOnTouch = -1000000;

    private int sfxVariant;

    private string pulseSfx, touchSfx, poofSfx;
    private string particlePath;
    private CColor spriteColor, particleColor1, particleColor2;

    public DashSeed(EntityData data, Vector2 offset)
        : base(data, offset)
    {
        Depth = initDepth = data.Int("depth", -12000);
        sfxVariant = Calc.Random.Next(4);
        seedDashes = data.Int("seedDashes", 1).ClampMin(1);
        remainingDashes = seedDashes;
        Collider = new Hitbox(12f, 12f, -6f, -6f); // 可开放，暂时不开放

        Add(follower = new Follower(OnGainLeader, OnLoseLeader));
        follower.FollowDelay = 0.2f;
        follower.PersistentFollow = false;
        // 原版 Leader 跟随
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

        float bloomAlpha = data.Float("bloomAlpha", 0.5f);
        float bloomRadius = data.Float("bloomRadius", 12f);
        Add(bloom = new BloomPoint(bloomAlpha, bloomRadius));

        CColor lightColor = data.PackColor("lightColor", CColor.White);
        int startFade = data.Int("lightStartFade", 16);
        int endFade = data.Int("lightEndFade", 24);
        Add(light = new VertexLight(lightColor.color, lightColor.alpha, startFade, endFade));
        Add(lightTween = light.CreatePulseTween());

        spriteColor = data.PackColor("spriteColor", new CColor(Color.White, 1f));
        // 加回 sprite 选项，默认 ghostberry seed
        sprite = GFX.SpriteBank.Create(data.Attr("sprite", "ghostberrySeed"));
        sprite.Position = new Vector2(sine.Value * 2f, sine.ValueOverTwo);
        sprite.Color = spriteColor.Parsed();
        Add(sprite);

        pulseSfx = data.Attr("pulseSfx", "event:/game/general/seed_pulse");
        touchSfx = data.Attr("touchSfx", "event:/game/general/seed_touch");
        poofSfx = data.Attr("poofSfx", "event:/game/general/seed_poof");

        particlePath = data.Attr("particleSprite", "particles/shatter");
        particleColor1 = data.PackColor("particleColor1", CColor.White);
        particleColor2 = data.PackColor("particleColor2", new CColor(Color.Gray));
    }

    public override void Awake(Scene scene)
    {
        base.Awake(scene);
        level = SceneAs<Level>();

        float phase = 0.25f + sfxVariant / 4f * 0.75f;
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

        Vector2 spritePosition = new Vector2(sine.Value * 2f, sine.ValueOverTwo) + shaker.Value;
        sprite.Position = spritePosition;

        UpdateLosing();
        UpdateDash();
    }

    private void OnPlayer(Player player)
    {
        if (follower.HasLeader)
            return;

        Audio.Play(touchSfx, Position, "count", (float)sfxVariant);
        this.player = player;
        player.Leader.GainFollower(follower);
        Collidable = false;
        Depth = depthOnTouch;
    }

    private void OnGainLeader()
    {
        wiggler.Start();
        remainingDashes = seedDashes;
    }

    private void OnLoseLeader()
    {
        if (disappearing)
            return;

        disappearing = true;
        Add(new Coroutine(DisappearRoutine()));
    }

    /// <summary>被落地/消耗后播放消失效果并移除；不再复活。</summary>
    private IEnumerator DisappearRoutine()
    {
        Audio.Play(poofSfx, Position);
        Collidable = false;
        sprite.Scale = Vector2.One * 2f;
        yield return 0.05f;
        Input.Rumble(RumbleStrength.Medium, RumbleLength.Medium);

        if (level != null && burstParticle != null)
        {
            for (int i = 0; i < 6; i++)
            {
                float angle = Calc.Random.NextFloat(MathHelper.TwoPi);
                level.ParticlesFG.Emit(burstParticle, 1, Position + Calc.AngleToVector(angle, 4f), Vector2.Zero, angle);
            }
        }

        Visible = false;

        if (light != null)
            light.Visible = false;

        if (bloom != null)
            bloom.Visible = false;

        // 不再复活，直接移除
        RemoveSelf();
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
}

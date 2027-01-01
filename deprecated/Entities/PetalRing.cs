// [DEPRECATED] 花瓣环实体已废弃；仅保留参考，不参与编译。
using Celeste.Mod.Entities;
using ChroniaHelper.Utils;

namespace ChroniaHelper.Entities;

/// <summary>
/// 装饰用花瓣环：一圈白色卵形花瓣，贴图方向朝上，可整体旋转并带 bloom。
/// 面板属性：radius / petal_size / petal_count / rotation_speed / bloom_alpha / alpha / depth。
/// PetalScale 可在运行时整体缩放花瓣。
/// </summary>
[Tracked]
[CustomEntity("ChroniaHelper/PetalRing")]
[System.Obsolete("Deprecated: 花瓣环实体已废弃，仅保留参考，不再编译或加载。")]
public sealed class PetalRing : Entity
{
    private static MTexture petalTexture;

    // 拾取 / 恢复动画的时长
    private const float AnimationDuration = 0.5f;

    // 拾取 / 恢复时临时增加的转速（度/秒）及其衰减时间
    private const float SpinBoostMin = 150f;
    private const float SpinBoostMax = 230f;
    private const float SpinBoostDuration = 0.5f;

    private readonly float baseRadius;
    private readonly float baseAlpha;
    private readonly float petalSize;
    private float petalCount;
    private readonly float basePetalCount;
    private float rotationSpeed;
    private readonly float bloomAlpha;

    private float radius;
    private float alpha;
    private float rotation;

    private bool animating;
    private bool animatingPetalScale;
    private bool animatingPetalCount;
    private bool animatingPetalCountLinear;
    private float animTime;
    private float animDuration;
    private float animRadiusFrom;
    private float animRadiusTo;
    private float animAlphaFrom;
    private float animAlphaTo;
    private float animPetalScaleFrom;
    private float animPetalScaleTo;
    private float animPetalCountFrom;
    private float animPetalCountTo;

    private float spinBoost;
    private float spinBoostAmount = 180f;
    private float spinBoostTime;

    private BloomPoint bloom;
    private VertexLight light;

    public PetalRing(EntityData data, Vector2 offset)
        : base(data.Position + offset)
    {
        baseRadius = Math.Max(0f, data.Float("radius", 8f));
        petalSize = Math.Max(0f, data.Float("petal_size", 6.4f));
        petalCount = Math.Max(0f, data.Float("petal_count", 8f));
        basePetalCount = petalCount;
        rotationSpeed = data.Float("rotation_speed", 30f);
        bloomAlpha = data.Float("bloom_alpha", 1f).Clamp(0f, 1f);
        alpha = data.Float("alpha", 1f).Clamp(0f, 1f);
        baseAlpha = alpha;
        Depth = data.Int("depth", -50000);
        radius = baseRadius;

        Add(bloom = new BloomPoint(bloomAlpha, baseRadius + petalSize * 1.5f));
        int litRadius = (int)(baseRadius + petalSize * 1.5f);
        Add(light = new VertexLight(Color.White, 1f, litRadius, litRadius + 8));

        rotation = InitialRotation(data.Position);
        Collidable = false;
    }

    /// <summary>
    /// 供 DashSeed 等代码在运行时创建花瓣环。
    /// startHidden 为 true 时初始半径为 0、alpha 为 0，可用 AnimateTo 做展开动画。
    /// </summary>
    public PetalRing(
        Vector2 position,
        float radius,
        float petalSize,
        float petals,
        int depth,
        float alpha,
        float bloomAlpha,
        float bloomRadius,
        bool startHidden = false)
        : base(position)
    {
        baseRadius = Math.Max(0f, radius);
        this.petalSize = Math.Max(0f, petalSize);
        basePetalCount = Math.Max(0f, petals);
        petalCount = basePetalCount;
        rotationSpeed = 30f;
        this.bloomAlpha = Calc.Clamp(bloomAlpha, 0f, 1f);
        baseAlpha = Calc.Clamp(alpha, 0f, 1f);
        this.alpha = startHidden ? 0f : baseAlpha;
        this.radius = startHidden ? 0f : baseRadius;
        Depth = depth;

        Add(bloom = new BloomPoint(this.bloomAlpha, Math.Max(0f, bloomRadius)));
        int litRadius = (int)(baseRadius + this.petalSize * 1.5f);
        Add(light = new VertexLight(Color.White, 1f, litRadius, litRadius + 8));

        rotation = InitialRotation(position);
        Collidable = false;
    }

    /// <summary>花瓣大小倍率；外部动画可以每帧设置它。</summary>
    public float PetalScale { get; set; } = 1f;

    /// <summary>是否正在进行半径/透明度渐变动画。</summary>
    public bool IsAnimating => animating;

    /// <summary>基础旋转角速度（度/秒），可在运行时改成随机值。</summary>
    public float RotationSpeed
    {
        get => rotationSpeed;
        set => rotationSpeed = value;
    }

    /// <summary>半径的额外偏移，用来做正弦波动等效果；不影响 AnimateTo 的目标。</summary>
    public float RadiusOffset { get; set; }

    /// <summary>拾取时播放：环收缩、透明度不变，并短暂提高转速。</summary>
    public void PlayPickupAnimation()
    {
        AnimateTo(5f, baseAlpha, AnimationDuration, true);
    }

    /// <summary>籽回到原位时恢复初始半径和透明度，同样带短暂的转速提升。</summary>
    public void ResetPickupAnimation()
    {
        AnimateTo(baseRadius, baseAlpha, AnimationDuration, true);
    }

    /// <summary>只渐变 alpha，半径保持当前值。</summary>
    public void FadeTo(float targetAlpha, float duration, bool spin = false, float targetPetalScale = -1f)
    {
        AnimateTo(radius, targetAlpha, duration, spin, targetPetalScale);
    }

    /// <summary>收缩到 0 并淡出。</summary>
    public void ShrinkAndVanish(float duration)
    {
        AnimateTo(0f, 0f, duration);
    }

    /// <summary>淡出并缩到 0（跟随籽的花瓣环用）。</summary>
    public void Hide(float duration)
    {
        AnimateTo(0f, 0f, duration);
    }

    /// <summary>向外扩大半径，alpha 保持不变（不重生籽消失用）。</summary>
    public void ExpandTo(float targetRadius, float duration)
    {
        AnimateTo(targetRadius, alpha, duration);
    }

    /// <summary>立即设置半径和 alpha（不播动画）。</summary>
    public void SetRadiusAlpha(float radius, float alpha)
    {
        this.radius = radius;
        this.alpha = alpha;
    }

    /// <summary>只动画花瓣数量，半径/alpha/花瓣大小保持当前值。</summary>
    public void AnimatePetalCount(float targetPetals, float duration)
    {
        AnimateTo(radius, alpha, duration, false, PetalScale, targetPetals);
    }

    /// <summary>复制另一个花瓣环的当前角度与旋转状态，保证两个环同步转动。</summary>
    public void SyncAngleAndSpinFrom(PetalRing other)
    {
        if (other == null)
            return;

        rotation = other.rotation;
        rotationSpeed = other.rotationSpeed;
        spinBoost = other.spinBoost;
        spinBoostAmount = other.spinBoostAmount;
        spinBoostTime = other.spinBoostTime;
    }

    /// <summary>
    /// 从当前半径/alpha/花瓣大小/花瓣数量开始过渡到目标值；动画途中再次触发也不会跳变。
    /// targetPetalScale 小于 0 时保持当前花瓣大小；targetPetals 小于 0 时保持当前花瓣数量。
    /// </summary>
    public void AnimateTo(float targetRadius, float targetAlpha, float duration, bool spin = false, float targetPetalScale = -1f, float targetPetals = -1f)
    {
        animRadiusFrom = radius;
        animAlphaFrom = alpha;
        animRadiusTo = targetRadius;
        animAlphaTo = targetAlpha;
        animPetalScaleFrom = PetalScale;
        animPetalScaleTo = targetPetalScale >= 0f ? targetPetalScale : PetalScale;
        animatingPetalScale = targetPetalScale >= 0f;
        animPetalCountFrom = petalCount;
        animPetalCountTo = targetPetals >= 0f ? targetPetals : petalCount;
        animatingPetalCount = targetPetals >= 0f;
        // 花瓣数量动画统一按时间线性变化，避免缓动导致低花瓣数阶段停留过久
        animatingPetalCountLinear = targetPetals >= 0f;
        animTime = 0f;
        animDuration = Math.Max(0.01f, duration);
        animating = true;

        if (spin)
        {
            spinBoostAmount = Calc.Random.Range(SpinBoostMin, SpinBoostMax);
            spinBoost = spinBoostAmount;
            spinBoostTime = 0f;
        }
    }

    public override void Update()
    {
        base.Update();

        // 跟随环隐藏时，BloomPoint / VertexLight 也要一起隐藏，避免留光斑；
        // 同时让光强随花瓣 alpha 一起淡入淡出
        float alphaRatio = baseAlpha > 0f ? alpha / baseAlpha : 0f;

        if (bloom != null)
        {
            bloom.Visible = Visible;
            bloom.Alpha = bloomAlpha * alphaRatio;
        }

        if (light != null)
        {
            light.Visible = Visible;
            light.Alpha = alphaRatio;
        }

        if (animating)
        {
            animTime += Engine.DeltaTime;
            float t = Calc.Clamp(animTime / animDuration, 0f, 1f);
            float eased = Ease.SineInOut(t);
            radius = MathHelper.Lerp(animRadiusFrom, animRadiusTo, eased);
            alpha = MathHelper.Lerp(animAlphaFrom, animAlphaTo, eased);

            if (animatingPetalScale)
                PetalScale = MathHelper.Lerp(animPetalScaleFrom, animPetalScaleTo, eased);

            if (animatingPetalCount)
                petalCount = MathHelper.Lerp(
                    animPetalCountFrom,
                    animPetalCountTo,
                    animatingPetalCountLinear ? t : eased);

            if (t >= 1f)
            {
                animating = false;
                animatingPetalScale = false;
                animatingPetalCount = false;
                animatingPetalCountLinear = false;
            }
        }

        if (spinBoost > 0f)
        {
            spinBoostTime += Engine.DeltaTime;
            float t = Calc.Clamp(spinBoostTime / SpinBoostDuration, 0f, 1f);
            spinBoost = spinBoostAmount * (1f - Ease.SineInOut(t));

            if (t >= 1f)
                spinBoost = 0f;
        }

        rotation += MathHelper.ToRadians(rotationSpeed + spinBoost) * Engine.DeltaTime;
    }

    public override void Render()
    {
        base.Render();

        float scale = PetalScale;

        if (scale <= 0f)
            return;

        DrawPetals(scale);
    }

    private void DrawPetals(float scale)
    {
        if (alpha <= 0f || petalCount <= 0f)
            return;

        MTexture texture = PetalTexture;

        // 花瓣大小固定为 0.8 × baseRadius：籽的半径变化只影响环，不缩花瓣本身
        float currentPetalSize = petalSize;
        float drawRadius = Math.Max(0f, radius + RadiusOffset);

        // 长度 0→1.5 倍，宽度 0→1 倍
        float length = currentPetalSize * 1.5f * scale;
        float width = currentPetalSize * scale;
        Vector2 petalScale = new(width / texture.Width, length / texture.Height);

        // 小数花瓣数量：baseCount 个完整花瓣，外加一个随小数位渐入的过渡花瓣。
        // 整体角步长 = 2π / count，从整数 n 时的 2π/n 平滑过渡到 n+1 时的 2π/(n+1)，
        // 相当于新花瓣从“完全没有空间”（与第一个花瓣重合、不可见）逐步获得完整空间。
        int baseCount = (int)MathF.Floor(petalCount);
        float fraction = petalCount - baseCount;
        float step = MathHelper.TwoPi / petalCount;

        // 额外旋转：整朵花以目标花瓣数的居中量作为最终朝向，
        // 但随当前花瓣数量（petalCount / basePetalCount）线性变化，
        // 这样每增加/减少一片花瓣的旋转量恒定，不会越少花瓣转得越厉害。
        // 最终（petalCount == basePetalCount）仍等于目标数量的完整反向量 2π(target-1)/target。
        float targetPetals = basePetalCount > 0f ? basePetalCount : petalCount;
        float extraRotation = targetPetals > 0f
            ? 2f * (targetPetals - 1f) * MathHelper.Pi / targetPetals * (petalCount / targetPetals)
            : 0f;
        float startAngle = rotation;

        for (int i = 0; i < baseCount; i++)
        {
            float angle = startAngle + step * i;
            Vector2 position = Position + Calc.AngleToVector(angle, drawRadius);

            // 长度以花瓣根部（内侧）为锚点缩放，尖端向外伸展；宽度仍然居中缩放
            texture.Draw(
                position,
                new Vector2(texture.Width / 2f, texture.Height),
                Color.White * alpha,
                petalScale,
                angle + MathHelper.PiOver2);
        }

        if (fraction > 0.0001f)
        {
            float angle = startAngle + step * baseCount;
            Vector2 position = Position + Calc.AngleToVector(angle, drawRadius);

            texture.Draw(
                position,
                new Vector2(texture.Width / 2f, texture.Height),
                Color.White * (alpha * fraction),
                petalScale * fraction,
                angle + MathHelper.PiOver2);
        }
    }

    private static MTexture PetalTexture =>
        petalTexture ??= GFX.Game["ClimbUpHelper/particles/petal"];

    private static float InitialRotation(Vector2 position)
    {
        // 用坐标生成固定的初始角度：同一位置每次加载都得到同一个角度，不同位置则随机分布
        float value = MathF.Sin(position.X * 12.9898f + position.Y * 78.233f) * 43758.5453f;
        return (value - MathF.Floor(value)) * MathHelper.TwoPi;
    }
}

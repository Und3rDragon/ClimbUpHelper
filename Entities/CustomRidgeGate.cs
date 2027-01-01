using System.Collections;
using Celeste.Mod.Entities;

namespace ChroniaHelper.Entities;

/// <summary>
/// 原版 RidgeGate 的复刻版，使用 tileset 材质（tiletype）渲染，
/// 选择器/渲染方式与 DashBlock、FallingBlock 相同（helpers.fake_tiles）。
/// 行为与原版一致：作为实心块，可选节点用于入场移动动画。
/// </summary>
[CustomEntity("ChroniaHelper/customRidgeGate")]
public sealed class CustomRidgeGate : Solid
{
    private readonly Vector2? node;
    private readonly char tileType;
    private readonly float width;
    private readonly float height;
    private readonly string strawberries;
    private readonly string keys;

    public CustomRidgeGate(EntityData data, Vector2 offset)
        : base(data.Position + offset, data.Width, data.Height, true)
    {
        node = data.FirstNodeNullable(offset);
        tileType = data.Char("tiletype", '3');
        width = data.Width;
        height = data.Height;
        strawberries = data.Attr("strawberries", "");
        keys = data.Attr("keys", "");

        if (SurfaceIndex.TileToIndex.TryGetValue(tileType, out int surface))
            SurfaceSoundIndex = surface;
    }

    public override void Awake(Scene scene)
    {
        base.Awake(scene);

        Level level = SceneAs<Level>();

        // 与原版 RidgeGate 一致：只有指定草莓都已收集、指定钥匙都已拿到时才出现。
        if (level != null && !GotCollectables(level))
        {
            RemoveSelf();
            return;
        }

        int tilesX = Math.Max(1, (int)(width / 8f));
        int tilesY = Math.Max(1, (int)(height / 8f));
        TileGrid tileGrid = GFX.FGAutotiler.GenerateBox(tileType, tilesX, tilesY).TileGrid;
        Add(tileGrid);
        Add(new LightOcclude(1f));
        Add(new TileInterceptor(tileGrid, false));

        if (node != null && CollideCheck<Player>())
        {
            Visible = Collidable = false;
            Vector2 position = Position;
            Position = node.Value;
            Add(new Coroutine(EnterSequence(position), true));
        }
    }

    private bool GotCollectables(Level level)
    {
        if (!string.IsNullOrEmpty(strawberries))
        {
            foreach (string entry in strawberries.Split(','))
            {
                string[] parts = entry.Split(':');

                if (parts.Length < 2)
                    continue;

                EntityID id = new EntityID(parts[0], Convert.ToInt32(parts[1]));

                if (!level.Session.Strawberries.Contains(id))
                    return false;
            }
        }

        if (!string.IsNullOrEmpty(keys))
        {
            foreach (string entry in keys.Split(','))
            {
                string[] parts = entry.Split(':');

                if (parts.Length < 2)
                    continue;

                EntityID id = new EntityID(parts[0], Convert.ToInt32(parts[1]));

                if (!level.Session.DoNotLoad.Contains(id))
                    return false;
            }
        }

        return true;
    }

    private IEnumerator EnterSequence(Vector2 moveTo)
    {
        Visible = Collidable = true;
        yield return 0.25f;
        Audio.Play("event:/game/04_cliffside/stone_blockade", Position);
        yield return 0.25f;

        Vector2 start = Position;
        Tween tween = Tween.Create(Tween.TweenMode.Oneshot, Ease.CubeOut, 1f, true);
        tween.OnUpdate = delegate(Tween t)
        {
            MoveTo(Vector2.Lerp(start, moveTo, t.Eased));
        };
        Add(tween);
        yield break;
    }
}

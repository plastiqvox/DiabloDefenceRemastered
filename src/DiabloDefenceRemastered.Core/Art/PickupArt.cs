namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 획득물 바닥 그림 고르기 (설계서 6.9 "보석 그림"·6.19 "보상 물체 둘레 아이콘", 기획 11.1·11.4 — 소유 WP5, 단계 2 wp5). 게임 <c>WorldRenderer</c> 가 부른다.
/// <list type="bullet">
/// <item><see cref="PickupDef.Floor"/> 가 있으면 원작 그림: <c>frame</c> 이 없으면 떨어짐 애니 전부(<see cref="FrameTime"/>)를 한 번 돌리고 마지막 프레임에서 멈춤,
/// 있으면 그 프레임 하나만(보석 — 떨어짐 애니 없음). 비운 상자(<see cref="Pickup.Emptied"/>)는 <see cref="PickupDef.Opened"/>.</item>
/// <item>그림을 못 쓰면(가져오기에서 빠짐·자원 없는 실행) <see cref="PickupDef.Draw"/> 대체 — 그리는 쪽이 정한다.</item>
/// <item>빛: 경험치 보석만, <c>draw.color</c> 로 가산. 원작 돌을 그리면 마름모 빛의 <see cref="FloorGlow"/> 배(은은하게 — 기획 v0.9.3 첫 값).</item>
/// </list>
/// </summary>
public static class PickupArt
{
    public static readonly Rgb RejuvColor = new(186, 82, 255);

    /// <summary>병의 명암·유리 반사·투명도를 유지하고 유색 부분만 보라색으로 통일한다.</summary>
    public static void RecolorRejuv(Span<byte> rgba)
    {
        for (var i = 0; i < rgba.Length; i += 4)
        {
            if (rgba[i + 3] == 0) continue;
            var low = Math.Min(rgba[i], Math.Min(rgba[i + 1], rgba[i + 2]));
            var high = Math.Max(rgba[i], Math.Max(rgba[i + 1], rgba[i + 2]));
            var chroma = high - low;
            rgba[i] = (byte)(low + chroma * RejuvColor.R / 255);
            rgba[i + 1] = (byte)(low + chroma * RejuvColor.G / 255);
            rgba[i + 2] = high;
        }
    }

    /// <summary>바닥 아이템 떨어짐 애니 프레임 시간(초, 기획 11.1 V8 "0.05s"). <see cref="PickupDef.FloorFps"/> 가 있으면 그 간격.</summary>
    public const float FrameTime = 0.05f;
    /// <summary>물약이 정점에서 기울 때의 프레임(60fps). tools/LootModels/loot.py 의 tumble 에서 약 0.276초에 방향이 바뀐다.</summary>
    public const float PotionFallTime = 16f / 60f;
    /// <summary>직접 구운 전리품이 바닥에 처음 닿는 나이(초). tools/LootModels/loot.py 의 LAND 와 같다.</summary>
    public const float LandTime = 0.6f;

    /// <summary>금서가 열리면서 첫 박동, 뒤이어 약한 박동. 다음 박동까지는 잉크 빛만 낮게 남는다.</summary>
    public static float Heartbeat(float elapsed)
    {
        static float Beat(float d) => MathF.Exp(-d * d);
        var t = elapsed % 1.45f;
        return 0.50f + 0.95f * Beat((t - 0.32f) / 0.105f) + 0.52f * Beat((t - 0.59f) / 0.13f);
    }
    /// <summary>원작 돌 보석의 빛 배율(마름모 빛 대비, 기획 v0.9.3 "0.6배").</summary>
    public const float FloorGlow = 0.6f;

    /// <summary>값과 담긴 물약 수에 맞는 더미 단계. 0 = <see cref="PickupDef.Floor"/>, k = <see cref="PickupDef.Heaps"/> 의 k 번째.</summary>
    public static int Heap(PickupDef def, int value, int potions = 0)
    {
        ArgumentNullException.ThrowIfNull(def);
        for (var i = def.Heaps.Count; i > 0; i--)
            if (value >= def.Heaps[i - 1].From && potions >= def.Heaps[i - 1].Potions) return i;
        return 0;
    }

    /// <summary>바닥 그림: 비운 상자는 <see cref="PickupDef.Opened"/>, 금화·상자는 든 것에 맞는 단계(<see cref="Heap"/>), 그 밖은 <see cref="PickupDef.Floor"/>.</summary>
    public static IconDef? Floor(PickupDef def, int value, bool opened = false, int potions = 0)
    {
        ArgumentNullException.ThrowIfNull(def);
        if (opened && def.Opened is { } empty) return empty;
        return def.Floor is { } floor && Heap(def, value, potions) is > 0 and var heap ? floor with { Sprite = def.Heaps[heap - 1].Sprite } : def.Floor;
    }

    /// <summary>스스로 빛나는 부분만 구운 그림: 더미 단계의 것(<see cref="PickupHeapDef.Light"/>), 없으면 <see cref="PickupGlowDef.Light"/>.</summary>
    public static DefRef<SpriteDef>? Light(PickupDef def, int value, int potions = 0)
    {
        ArgumentNullException.ThrowIfNull(def);
        return Heap(def, value, potions) is > 0 and var heap && def.Heaps[heap - 1].Light is { } light ? light : def.Glow?.Light;
    }

    /// <summary>상자에 꽂힌 물약 그림의 방향 칸: (더미 단계 + 몇 번째 병) × 3 + 종류. tools/LootModels/loot.py 의 bottle 변형과 같은 차례.</summary>
    public static int BottleCell(int heap, int index, PickupKind kind) =>
        (heap + index) * 3 + kind switch { PickupKind.ManaPotionStack => 1, PickupKind.RejuvPotionStack => 2, _ => 0 };

    /// <summary>쏟아진 금화 더미 옆에 물약이 서는 자리(월드 px).</summary>
    public static Vector2 SpillSpot(int index) => index % 2 == 0 ? new Vector2(-17f, 7f) : new Vector2(16f, 9f);

    /// <summary>같은 그림이 나란히 놓이지 않게 획득물마다 고르는 변형. 그림 정의의 방향 칸을 변형 칸으로 쓴다.</summary>
    public static int Variant(IconDef floor, uint key)
    {
        ArgumentNullException.ThrowIfNull(floor);
        return floor.Dir ?? (int)(StableHash.Of(key, 53u) % (uint)Math.Max(1, floor.Sprite.Def.Directions));
    }

    /// <summary>바닥 그림 프레임(1부터). <paramref name="frames"/> = 그림 정의의 프레임 수, <paramref name="age"/> = 획득물 나이(초).</summary>
    public static int FloorFrame(IconDef floor, int frames, float age, float? fps = null)
    {
        ArgumentNullException.ThrowIfNull(floor);
        frames = Math.Max(1, frames);
        if (floor.Frame is { } f) return Math.Clamp(f, 1, frames);
        return Math.Min(frames, 1 + (int)(Math.Max(0f, age) * (fps ?? 1f / FrameTime)));
    }

    /// <summary>가산 빛 배율: 경험치 보석이 아니면 0, 원작 그림을 그리면 <see cref="FloorGlow"/>, 마름모면 1.</summary>
    public static float GlowScale(PickupDef def, bool floorDrawn)
    {
        ArgumentNullException.ThrowIfNull(def);
        if (def.Kind != PickupKind.Xp) return 0f;
        return floorDrawn ? FloorGlow : 1f;
    }
}

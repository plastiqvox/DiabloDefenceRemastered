using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using Microsoft.Xna.Framework.Graphics;

namespace DiabloDefenceRemastered.Rendering;

// PackOssuaryActions의 일반 2배, 보스 3배 원화. 발 축과 방향 순서는 모든 동작에서 같다.
internal static class OssuaryPose
{
    public const string Boss = "own/bosses/rotfeast_actions.png";
    public const string BossMoves = "own/bosses/boss_moves.png";
    public const string ArkenSlam = "own/bosses/arken_slam.png";
    public const string Troops = "own/monsters/ossuary_actions.png";
    public const string Motion = "own/monsters/ossuary_motion.png";
    public const string Heavy = "own/monsters/ossuary_heavy.png";
    public const string Stride = "own/monsters/ossuary_stride.png";
    public const string Wounds = "own/monsters/ossuary_wounds.png";

    public static void ApplyCombat(Texture2D sheet, CryptSheet layout, Core.Assets.SpriteRect rect,
        Vector2 foot, float scale, ref Texture2D tex, ref RectI src, ref RectF dest)
    {
        float pixel = scale / layout.Density;
        float left = foot.X + (rect.Ox - layout.Width / 2) * pixel;
        float top = foot.Y + (rect.Oy - layout.Ground) * pixel;
        tex = sheet;
        src = new RectI(rect.X, rect.Y, rect.X + rect.W, rect.Y + rect.H);
        dest = new RectF(left, top, left + rect.W * pixel, top + rect.H * pixel);
    }

    // 자세가 낮아진 만큼 흉터와 절단면도 함께 내린다. 복부 빛은 별도 배꼽 좌표를 쓴다.
    public static Vector2 MarkOffset(CryptPose pose)
    {
        if (pose.Sheet is not { } sheet) return Vector2.Zero;
        // 허리를 접으므로 가슴은 머리가 움직인 만큼의 절반 남짓만 따라간다.
        if (sheet == CryptSheet.Combo) return RoyalStaff.HeadOffset(pose.Index, pose.Direction) * .6f;
        var step = sheet.Step(pose.Index);
        var a = MarkOffset(sheet, step.From, pose.Direction);
        return step.T == 0 ? a : Vector2.Lerp(a, MarkOffset(sheet, step.To, pose.Direction), step.T);
    }

    private static Vector2 MarkOffset(CryptSheet sheet, int index, Vector2 direction)
    {
        if (sheet == CryptSheet.King)
        {
            ReadOnlySpan<int> lower = [1, 0, 3, 8, 16, 19, 22, 24, 11, 6, -8, 0, 8, 20, 0, 13];
            float lean = index is >= 5 and <= 7 ? 17f : index is 4 or 15 ? 8f : 0;
            return new Vector2(lean * direction.X, lower[index]);
        }
        if (sheet == CryptSheet.Bow && index is >= 1 and <= 3) return new Vector2(0, 13);
        if (sheet == CryptSheet.Guard) return new Vector2(0, index switch { 1 => 4, 2 => -2, 3 => 7, _ => 0 });
        if (sheet == CryptSheet.Bone || sheet == CryptSheet.Flesh)
            return new Vector2(0, index switch { 0 => 28, 1 => 15, 3 => -2, 4 => 4, _ => 0 });
        return Vector2.Zero;
    }

    public static int Living(Enemy e, PatternAbility? pattern, int airStep)
    {
        ref readonly var a = ref e.Action;
        if (e.Def.Id == "rotfeast") return RotfeastArt.Pose(e, pattern);
        if (!a.Active) return -1;
        return e.Kit.Part(e.PhaseIdx, a.PartIndex) switch
        {
            Knife => OssuaryMotion.Stab(a.T),
            Charge charge when e.Def.Id == "ghoul" && a is { Stage: 2, Sub: 1 } =>
                OssuaryMotion.Recover(a.T, charge.Params.Stun),
            Charge when airStep > 0 => OssuaryMotion.Air(airStep),
            _ => -1
        };
    }

    // 집결도 대장의 원래 검과 방패를 쓴다. 검을 든 채 신호를 기다린 뒤 목표를 가리킨다.
    public static int RallyFrame(float t) => t switch
    {
        < .12f => 1, < .22f => 2, < .31f => 3, < .38f => 4,
        < Rally.Signal => 5, < Rally.Signal + .06f => 6,
        < 1.04f => 7, < 1.13f => 11, _ => 12
    };

    // 추가 시트는 자세마다 8방향 순으로 저장한다. 발 기준점 (104,170), 2배.
    public static void ApplyMotion(Texture2D atlas, int pose, Vector2 facing, Vector2 foot, float scale,
        ref Texture2D tex, ref RectI src, ref RectF dest)
    {
        int slot = (pose - OssuaryMotion.First) * 8 + FacingMath.ToColumn(facing, 8);
        int x = slot % 19 * 208, y = slot / 19 * 204;
        tex = atlas;
        src = new RectI(x, y, x + 208, y + 204);
        dest = new RectF(foot.X - 52 * scale, foot.Y - 85 * scale, foot.X + 52 * scale, foot.Y + 17 * scale);
    }

    // PackOssuaryCadence와 같은 2배 발 기준점. 왕관과 왕홀은 두 번째 시트 아래의 큰 칸을 쓴다.
    public static void ApplyCadence(Texture2D atlas, int pose, Vector2 facing, Vector2 foot, float scale,
        ref Texture2D tex, ref RectI src, ref RectF dest)
    {
        bool heavy = pose < OssuaryCadence.WailStart;
        var (w, h, pivot) = heavy ? (256, 224, 196) : (192, 200, 184);
        int slot = (heavy ? pose : pose - OssuaryCadence.WailStart) * 8 + FacingMath.ToColumn(facing, 8);
        int x = slot % 16 * w, y = slot / 16 * h;
        tex = atlas;
        src = new RectI(x, y, x + w, y + h);
        float half = w * .25f * scale;
        dest = new RectF(foot.X - half, foot.Y - pivot * .5f * scale,
                         foot.X + half, foot.Y + (h - pivot) * .5f * scale);
    }

    // 점화 원화에서 발을 기준으로 잰 갈비뼈 높이. 방향마다 팔이 차지하는 면적은 무시한다.
    public static float IgnitionHeight(float progress)
    {
        ReadOnlySpan<float> heights = [47, 48, 50, 51, 49, 47, 46, 43];
        return heights[Math.Clamp((int)(progress * heights.Length), 0, heights.Length - 1)];
    }

    // PackBossMoves의 3배 원화. 도약 고도는 월드에서 한 번만 더한다.
    public static void ApplyBossMove(Texture2D atlas, Enemy e, int pose, Vector2 foot,
        ref Texture2D tex, ref RectI src, ref RectF dest)
    {
        int row = e.Def.Id == "rotfeast" ? pose - RotfeastArt.Maul : pose;
        int x = FacingMath.ToColumn(e.Facing, 8) * 384, y = row * 384;
        tex = atlas;
        src = new RectI(x, y, x + 384, y + 384);
        float scale = e.Def.Scale;
        dest = new RectF(foot.X - 64 * scale, foot.Y - 110 * scale, foot.X + 64 * scale, foot.Y + 18 * scale);
    }

    // PackArkenSlam의 2배 원화. 준비 중 정지하는 공격 클립 대신 예고 시계로 왕홀을 든다.
    public static void ApplySlam(Texture2D atlas, Enemy e, float warning, Vector2 foot,
        ref Texture2D tex, ref RectI src, ref RectF dest)
    {
        ref readonly var a = ref e.Action;
        // 판정 틱에 바로 찍고 공격 클립의 남은 시간 동안 몸을 일으킨다.
        int pose = OssuaryCadence.ArkenSlam(a.Stage == 0, a.T / warning, e.Anim.Time);
        int x = 288 * pose, y = 416 * FacingMath.ToColumn(a.Dir, 8);
        tex = atlas;
        src = new RectI(x, y, x + 288, y + 416);
        float scale = e.Def.Scale;
        dest = new RectF(foot.X - 72 * scale, foot.Y - 192 * scale, foot.X + 72 * scale, foot.Y + 16 * scale);
    }

    public static void Apply(Texture2D? atlas, int pose, Vector2 facing, Vector2 foot, float scale,
        ref Texture2D tex, ref RectI src, ref RectF dest)
    {
        if (atlas is null || pose < 0) return;
        bool boss = atlas.Width == 336 * 12;
        // 모르덴의 기존 페이지에서 머리 위 빈 공간만 줄여 8방향 돌진을 함께 담는다.
        var (width, height, pivot, density) = boss ? (336, 288, 252, 3) : (256, 256, 200, 2);
        int dir = FacingMath.ToColumn(facing, 8);
        int columns = atlas.Width / width;
        int slot = boss ? pose * 8 + dir : dir * columns + pose;
        int x = slot % columns * width, y = slot / columns * height;
        tex = atlas;
        src = new RectI(x, y, x + width, y + height);
        float pixel = scale / density, half = width * pixel * .5f;
        dest = new RectF(foot.X - half, foot.Y - pivot * pixel, foot.X + half, foot.Y + (height - pivot) * pixel);
    }
}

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
    public const string Wounds = "own/monsters/ossuary_wounds.png";

    public static int Living(Enemy e, PatternAbility? pattern)
    {
        ref readonly var a = ref e.Action;
        if (e.Def.Id == "rotfeast") return RotfeastArt.Pose(e, pattern);
        if (!a.Active) return -1;
        return e.Kit.Part(e.PhaseIdx, a.PartIndex) switch
        {
            Knife => a.T switch { < .15f => 0, < Knife.Impact - .05f => 1, < Knife.Impact + .14f => 2, < .78f => 3, _ => 0 },
            Rally => a.T switch { < .17f => 4, < .38f => 5, < Rally.Signal => 6, < 1.08f => 7, _ => 5 },
            Charge charge when e.Def.Id == "ghoul" && a is { Stage: 2, Sub: 1 } =>
                a.T < .12f ? 8 : a.T < .29f ? 9 : a.T < charge.Params.Stun + .15f ? 10 :
                a.T < charge.Params.Stun + .53f ? 11 : 12,
            _ => -1
        };
    }

    // PackBossMoves의 3배 원화. 도약 고도는 월드에서 한 번만 더한다.
    public static void ApplyBossMove(Texture2D atlas, Enemy e, int pose, Vector2 foot,
        ref Texture2D tex, ref RectI src, ref RectF dest)
    {
        ref readonly var a = ref e.Action;
        int row = e.Def.Id == "rotfeast" ? pose - RotfeastArt.Maul :
            a.Stage == 0 || a.T < .045f ? 8 : a.Hit ? 11 : a.T < .14f ? 9 : 10;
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
        int pose = a.Stage == 0
            ? (a.T / warning) switch { < .17f => 0, < .42f => 1, < .92f => 2, _ => 1 }
            : e.Anim.Time switch { < .56f => 3, < .71f => 4, _ => 0 };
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
        int w = boss ? 336 : 256, h = boss ? 336 : 224;
        int dir = FacingMath.ToColumn(facing, 8);
        // 기존 12개 자세 아래 네 줄에 돌진용 6개 자세를 방향 순서로 이어 붙였다.
        int slot = boss && pose >= 12 ? 96 + (pose - 12) * 8 + dir : dir * (atlas.Width / w) + pose;
        int x = slot % (atlas.Width / w) * w, y = slot / (atlas.Width / w) * h;
        tex = atlas;
        src = new RectI(x, y, x + w, y + h);
        float half = w == 336 ? 56 : 64;
        dest = new RectF(foot.X - half * scale, foot.Y - 100 * scale, foot.X + half * scale, foot.Y + 12 * scale);
    }
}

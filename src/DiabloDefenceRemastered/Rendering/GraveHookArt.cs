using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 무덤지기가 어깨에서 뽑아 던지는 갈고리와 사슬(2026-12-31). 돌리는 동안에는 손 둘레를 돌고, 던지면 판정(<see cref="ActionState.DashLength"/>)과 같은 자리를 날고,
/// 걸리면 팽팽해지고, 빗나가면 바닥에 박혀 두 번 당겨진 뒤 빠진다. 유닛 층에서 그려 방의 빛과 깊이를 그대로 받는다.
/// </summary>
/// <remarks>그림은 <c>art-previews/…/gravedigger-3d-1231/model/chain.py</c> 가 굽는다. 한 단위가 3화소다.</remarks>
internal static class GraveHookArt
{
    public const string File = "own/monsters/grave_chain.png";

    private const float Texel = 1.3f / 3f, Pitch = 6.1f, F = GraveBody.F;
    // 갈고리가 걸리거나 날아가는 높이, 손에 쥔 짧은 사슬의 길이, 박힌 갈고리가 빠지는 때, 되돌아오는 시간
    private const float Chest = 27f, Whirl = 24f, Free = 11.5f * F, Reel = .24f;
    private static readonly Rectangle Flat = new(0, 0, 32, 24), Edge = new(32, 0, 32, 24), Claw = new(0, 24, 72, 48);
    private static readonly Vector2 Eye = new(13.8f, 36.5f);        // 갈고리 그림에서 사슬이 걸리는 고리

    // 바닥 자리와 거기서 뜬 높이
    private readonly record struct Knot(Vector2 Foot, float Lift)
    {
        public Vector2 Seen => new(Foot.X, Foot.Y - Lift);
        public static Knot Lerp(Knot a, Knot b, float t) => new(Vector2.Lerp(a.Foot, b.Foot, t), MathX.Lerp(a.Lift, b.Lift, t));
    }

    /// <param name="origin">무덤지기의 발(월드 px).</param>
    public static void Draw(SpriteBatch batch, Texture2D sheet, WorldFrame frame, Enemy e, Vector2 origin, float alpha, float interpolation, GraveFleshArt body, bool room)
    {
        if (!Gravedigger.Acting(e, out var stage) || body.Hand(e.Id.Key, e.Def.Scale) is not { } palm) return;
        ref readonly var a = ref e.Action;
        float zoom = e.Def.Scale, now = a.T - (1f - interpolation) * World.Dt, clock = (frame.StageTick + interpolation) * World.Dt;
        var hand = new Knot(origin + new Vector2(palm.At.X, palm.At.Y + palm.Lift), palm.Lift);
        var ahead = Gravedigger.OnFloor(a.Dir, 1f);
        var side = MathX.NormalizeOr(new Vector2(ahead.Y, -ahead.X), Vector2.UnitX) * new Vector2(1f, .5f);
        Knot hook;
        Vector2? face = null;            // 갈고리가 향한 쪽. 없으면 사슬의 끝을 따른다
        float sag, wave = 0f;
        switch (stage)
        {
            case Gravedigger.Hook:
                float to = now - Gravedigger.Windup(Gravedigger.Hook);
                if (to < GraveBody.Unhook) return;
                if (!a.Hit)
                {
                    // 손이 도는 것(acts.py 의 whirl)보다 조금 늦게 따라 돈다. 던지기 직전에는 뒤로 처졌다가 채인다.
                    float turn = (.29f + .27f * (to / F + 7f)) * MathF.Tau - .8f, back = Math.Clamp((to + 2.3f * F) / (.7f * F), 0f, 1f), grown = Math.Clamp((to - GraveBody.Unhook) / (1.5f * F), .35f, 1f);
                    var spin = new Vector2(MathF.Sin(turn), MathF.Cos(turn)) * (Whirl * grown);
                    var held = Vector2.Lerp(spin, new Vector2(-Whirl, -5f), back) * zoom;
                    hook = new(hand.Foot + ahead * held.X, MathF.Max(2f, hand.Lift + held.Y * .866f));
                    sag = 0f;
                    break;
                }
                float far = MathF.Max(Gravedigger.HookFrom, a.DashLength - Gravedigger.HookSpeed * World.Dt * (1f - interpolation));
                hook = new(origin + a.Dir * far, MathX.Lerp(hand.Lift, Chest, Smooth((far - 60f) / 110f)));
                (sag, wave, face) = (5f + far * .03f, 5f, new Vector2(a.Dir.X, a.Dir.Y + .12f));
                break;
            case Gravedigger.Yank:
                hook = new(frame.HeroDraw, Chest);
                (sag, face) = (1.5f * MathF.Sin(clock * 70f), a.Dir);
                break;
            case Gravedigger.Drop when now < Gravedigger.Windup(Gravedigger.Drop):
                hook = Return(new(a.Point, Chest), now);
                sag = 14f * MathF.Max(0f, 1f - now / Reel);
                break;
            case Gravedigger.Miss when now < GraveBody.Rehook:
                var stuck = new Knot(a.Point, a.Count == 0 ? 3f * Math.Clamp(1f - now / .05f, 0f, 1f) * 8f + 1.5f : Chest);
                if (now < Free)
                {
                    // 당기는 장(2~5, 8~11)에는 팽팽하고, 그 사이에는 늘어져 바닥에 눕는다.
                    float beat = now / F, pull = MathF.Max(Smooth((beat - 1.6f) / 1.6f) * (1f - Smooth((beat - 5.4f) / 1.2f)), Smooth((beat - 7.4f) / 1.8f));
                    hook = stuck;
                    (sag, wave, face) = (MathX.Lerp(44f, 2.5f * MathF.Sin(clock * 60f), pull), 4f * (1f - pull), new Vector2(a.Dir.X, a.Dir.Y + (a.Count == 0 ? .9f : 0f)));
                }
                else
                {
                    hook = Return(stuck, now - Free);
                    sag = 10f * MathF.Max(0f, 1f - (now - Free) / Reel);
                }
                break;
            default:
                return;
        }

        // 사슬: 손에서 갈고리의 고리까지 고른 간격으로 마디를 놓는다. 마디는 하나씩 번갈아 눕고 선다.
        const int samples = 40;
        var color = Color.White * alpha;
        Knot last = hand;
        Vector2 along = MathX.NormalizeOr(hook.Seen - hand.Seen, a.Dir);
        float left = Pitch * .5f * zoom;
        int links = 0;
        for (int i = 1; i <= samples; i++)
        {
            float u = i / (float)samples, bow = 4f * u * (1f - u);
            var next = Knot.Lerp(hand, hook, u);
            float lift = next.Lift - sag * bow, lies = Math.Clamp(1f - lift / 6f, 0f, 1f);
            next = new(next.Foot + side * ((MathF.Sin(u * 15f - (stage == Gravedigger.Hook ? clock * 46f : 0f)) * wave + 3f * lies * MathF.Sin(u * 21f)) * bow), MathF.Max(1f, lift));
            float step = Vector2.Distance(last.Seen, next.Seen);
            if (step < 1e-3f) continue;
            along = (next.Seen - last.Seen) / step;
            for (; left <= step; left += Pitch * zoom)
            {
                var at = Knot.Lerp(last, next, left / step);
                Put(++links % 2 == 0 ? Flat : Edge, at, new Vector2(16f, 12f), along, false);
            }
            left -= step;
            last = next;
        }
        var toward = MathX.NormalizeOr(face ?? along, a.Dir);
        Put(Claw, hook, Eye, toward, toward.X < 0f);

        // 채여서 손으로 날아 돌아온 뒤에는 손 밑에 짧게 늘어진다.
        Knot Return(Knot from, float t)
        {
            var rest = new Knot(hand.Foot + side * (4f * MathF.Sin(clock * 7f)), MathF.Max(2f, hand.Lift - 13f * zoom));
            float k = Smooth(t / Reel);
            var at = Knot.Lerp(from, rest, k);
            return at with { Lift = at.Lift + 34f * k * (1f - k) };
        }

        void Put(Rectangle part, Knot at, Vector2 center, Vector2 way, bool flip)
        {
            if (flip) center.Y = part.Height - center.Y;
            batch.Draw(sheet, at.Seen.ToXna(), part, color, MathF.Atan2(way.Y, way.X), center.ToXna(), Texel * zoom, flip ? SpriteEffects.FlipVertically : SpriteEffects.None,
                room ? Math.Clamp((at.Foot.Y + 2f) / 4096f, 1e-5f, 1f) : 0f);
        }
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}

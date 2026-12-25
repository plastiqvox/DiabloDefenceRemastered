using System.Globalization;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Map;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 바닥 핏웅덩이 그리기(2026-11-15 — <c>BloodPool.fx</c>, 0층 바닥 바로 뒤·벽 앞). 자리는 <see cref="BloodPools.Place"/>(월드마다 한 번).
/// 웅덩이마다 가로 2r × 세로 r 사각형 하나, 정점 색 R 에 모양 씨앗. 셰이더를 못 읽으면 null(웅덩이 없음).
/// </summary>
public sealed class BloodPoolRenderer : IDisposable
{
    /// <summary>진하기(정점 알파).</summary>
    public const float Opacity = 0.92f;

    private readonly Effect _effect;

    /// <summary>3D 방이면 방 메시 깊이로 가린다(쓰지는 않음) — 앞에 선 벽·기둥 위로 피가 올라오지 않게(2026-11-24).</summary>
    private static readonly DepthStencilState DepthRead = new() { Name = "BloodRoom3DRead", DepthBufferEnable = true, DepthBufferWriteEnable = false, DepthBufferFunction = CompareFunction.LessEqual };

    private BloodPoolRenderer(Effect effect) => _effect = effect;

    /// <summary>방 메시(<paramref name="roomIso"/> 가 있으면)의 깊이 식 값을 넣고, 배치 깊이 상태를 돌려준다.</summary>
    private DepthStencilState? SetRoom(IsoMath? roomIso)
    {
        var p = _effect.Parameters;
        p["Depth3D"]?.SetValue(roomIso is null ? 0f : 1f);
        if (roomIso is not { } iso) return null;
        p["IsoH16"]?.SetValue(iso.H + 16f);
        p["IsoN"]?.SetValue((float)iso.N);
        return DepthRead;
    }

    public static BloodPoolRenderer? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "BloodPool.mgfxo")));
            log.Info("BLOOD shader=on");
            return new BloodPoolRenderer(effect);
        }
        catch (Exception e)
        {
            log.Info(string.Create(CultureInfo.InvariantCulture, $"BLOOD shader=off reason=\"{e.GetType().Name}: {e.Message}\""));
            return null;
        }
    }

    /// <summary>
    /// 지금 걸린 타깃에 웅덩이를 그린다(배치는 닫혀 있어야 함). 화면 밖 웅덩이는 건너뜀.
    /// 웅덩이마다 물결(<paramref name="ripples"/>)이 달라 웅덩이 하나씩 배치를 연다(방에 2~4개).
    /// </summary>
    public void Draw(SpriteBatch batch, Texture2D pixel, IReadOnlyList<BloodPool> pools, BloodRipples ripples, float time,
                     RectF view, Matrix toTarget, Int2 targetSize, IsoMath? roomIso = null)
    {
        if (pools.Count == 0) return;
        var depth = SetRoom(roomIso);
        var prm = _effect.Parameters;
        _effect.CurrentTechnique = _effect.Techniques["BloodPool"];
        prm["MatrixTransform"]?.SetValue(toTarget * Matrix.CreateOrthographicOffCenter(0, targetSize.X, targetSize.Y, 0, 0, -1));
        prm["Time"]?.SetValue(time);
        for (var i = 0; i < pools.Count; i++)
        {
            var p = pools[i];
            var r = p.Radius;
            if (p.Pos.X + r < view.X0 || p.Pos.X - r > view.X1 || p.Pos.Y + r < view.Y0 || p.Pos.Y - r > view.Y1) continue;
            var list = ripples.Of(i);
            for (var k = 0; k < _ripples.Length; k++)
            {
                var rp = k < list.Length ? list[k] : default;
                // 아직 없는 칸(-∞)은 아주 과거로 — 셰이더에서 수명 밖
                _ripples[k] = new Microsoft.Xna.Framework.Vector4(rp.Local.X, rp.Local.Y, float.IsFinite(rp.Start) && k < list.Length ? rp.Start : -1000f, 0f);
            }
            prm["Ripples"]?.SetValue(_ripples);
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, depth, null, _effect);
            var dest = new Rectangle((int)MathF.Floor(p.Pos.X - r), (int)MathF.Floor(p.Pos.Y - r * 0.5f), (int)MathF.Ceiling(r * 2f), (int)MathF.Ceiling(r));
            batch.Draw(pixel, dest, new Color(p.Seed, 0f, 0f, Opacity));
            batch.End();
        }
    }

    /// <summary>핏자국 발자국 반 크기(px — 바닥 공간 정사각형 2a, 화면 2a × a).</summary>
    public const float FootprintHalf = 10f;

    /// <summary>핏자국 발자국(기법 <c>Footprint</c>) — 한 배치. 방향은 바닥 공간 각도(세로 ×2)로 정점 색 G 에.</summary>
    public void DrawFootprints(SpriteBatch batch, Texture2D pixel, IReadOnlyList<BloodFootprint> prints, float time,
                               RectF view, Matrix toTarget, Int2 targetSize, IsoMath? roomIso = null)
    {
        if (prints.Count == 0) return;
        var depth = SetRoom(roomIso);
        _effect.CurrentTechnique = _effect.Techniques["Footprint"];
        _effect.Parameters["MatrixTransform"]?.SetValue(toTarget * Matrix.CreateOrthographicOffCenter(0, targetSize.X, targetSize.Y, 0, 0, -1));
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, depth, null, _effect);
        const float a = FootprintHalf;
        foreach (var p in prints)
        {
            var alpha = BloodFootprints.Alpha(p, time);
            if (alpha <= 0f || p.Pos.X + a < view.X0 || p.Pos.X - a > view.X1 || p.Pos.Y + a < view.Y0 || p.Pos.Y - a > view.Y1) continue;
            var angle = MathF.Atan2(p.Dir.Y * 2f, p.Dir.X);
            if (angle < 0f) angle += MathF.Tau;
            var dest = new Rectangle((int)MathF.Floor(p.Pos.X - a), (int)MathF.Floor(p.Pos.Y - a * 0.5f), (int)(a * 2f), (int)a);
            batch.Draw(pixel, dest, new Color(p.Seed, angle / MathF.Tau, 0f, alpha * Opacity));
        }
        batch.End();
    }

    /// <summary>
    /// 그을음·피 자국(2026-11-29 — <see cref="FloorMarks"/>). 웅덩이 앞(아래)에 그린다 — 그을음 위에 웅덩이가 고이고, 피 자국은 웅덩이와 같은 층.
    /// </summary>
    public void DrawMarks(SpriteBatch batch, Texture2D pixel, ReadOnlySpan<FloorMark> marks, float time, RectF view, Matrix toTarget, Int2 targetSize, IsoMath? roomIso = null)
    {
        if (marks.Length == 0) return;
        var depth = SetRoom(roomIso);
        _effect.Parameters["MatrixTransform"]?.SetValue(toTarget * Matrix.CreateOrthographicOffCenter(0, targetSize.X, targetSize.Y, 0, 0, -1));
        for (var kind = FloorMarkKind.Scorch; kind <= FloorMarkKind.Blood; kind++)
        {
            var begun = false;
            foreach (var m in marks)
            {
                if (m.Kind != kind) continue;
                var alpha = FloorMarks.Alpha(m, time);
                var r = m.Radius;
                if (alpha <= 0f || m.Pos.X + r < view.X0 || m.Pos.X - r > view.X1 || m.Pos.Y + r < view.Y0 || m.Pos.Y - r > view.Y1) continue;
                if (!begun)
                {
                    _effect.CurrentTechnique = _effect.Techniques[kind == FloorMarkKind.Scorch ? "Scorch" : "Splat"];
                    batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, depth, null, _effect);
                    begun = true;
                }
                var dest = new Rectangle((int)MathF.Floor(m.Pos.X - r), (int)MathF.Floor(m.Pos.Y - r * 0.5f), (int)MathF.Ceiling(r * 2f), (int)MathF.Ceiling(r));
                var drying = kind == FloorMarkKind.Blood ? Math.Clamp((time - m.Born) / 17f, 0f, 1f) : 0f;
                batch.Draw(pixel, dest, new Color(m.Seed, drying, 0f, alpha));
            }
            if (begun) batch.End();
        }
    }

    public void DrawSpells(SpriteBatch batch, Texture2D pixel, SpellSurface surface, float time, RectF view,
                           Matrix toTarget, Int2 targetSize, IsoMath? roomIso)
    {
        if (!surface.HasMarks) return;
        var depth = SetRoom(roomIso);
        _effect.Parameters["MatrixTransform"]?.SetValue(toTarget * Matrix.CreateOrthographicOffCenter(0, targetSize.X, targetSize.Y, 0, 0, -1));
        var src = new Rectangle(0, 0, 1, 1);
        bool Outside(Vector2 c, float r) => c.X + r < view.X0 || c.X - r > view.X1 || c.Y + r < view.Y0 || c.Y - r > view.Y1;
        if (surface.Scars.Count > 0)
        {
            _effect.CurrentTechnique = _effect.Techniques["LightningScar"];
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, depth, null, _effect);
            foreach (var scar in surface.Scars)
            {
                var c = (scar.From + scar.To) * 0.5f;
                var delta = (scar.To - scar.From) * 0.5f;
                var r = delta.Length() + 7f;
                if (Outside(c, r)) continue;
                var fade = Math.Clamp((SpellSurface.ScarLife - time + scar.Born) * 0.5f, 0f, 1f);
                var dir = delta * (0.5f / r);
                BatchX.Blit(batch, pixel, new RectF(c.X - r, c.Y - r, c.X + r, c.Y + r), src,
                    new Color(0.5f + dir.X, 0.5f + dir.Y, scar.Seed, fade));
            }
            batch.End();
        }
        if (surface.Ice.Count == 0) return;
        _effect.CurrentTechnique = _effect.Techniques["Frost"];
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, depth, null, _effect);
        foreach (var ice in surface.Ice)
        {
            var c = ice.Pos;
            var r = ice.Radius;
            if (Outside(c, r)) continue;
            var age = time - ice.Born;
            var fade = Math.Clamp((SpellSurface.FrostLife - age) / 3f, 0f, 1f);
            BatchX.Blit(batch, pixel, new RectF(c.X - r, c.Y - r * 0.5f, c.X + r, c.Y + r * 0.5f), src,
                new Color(ice.Seed, Math.Clamp(age * 3f, 0f, 1f), 0f, fade));
        }
        batch.End();
    }

    private void SetBuffers(WorldFrame frame, float time, Matrix toTarget, Texture2D ground, Texture2D normals)
    {
        var p = _effect.Parameters;
        p["MatrixTransform"].SetValue(toTarget * Matrix.CreateOrthographicOffCenter(0, ground.Width, ground.Height, 0, 0, -1));
        p["Depth3D"].SetValue(0f);
        p["Time"].SetValue(time);
        p["Camera"].SetValue(frame.Camera.ToXna());
        p["ViewSize"].SetValue(frame.World.ViewSize.ToXna());
        p["GroundTexture"].SetValue(ground);
        p["NormalTexture"].SetValue(normals);
    }

    /// <summary>가림과 법선이 확정된 뒤 석벽의 색에만 흔적을 남긴다. 방 조명과 시야 처리는 이 다음이다.</summary>
    public void DrawWallMarks(SpriteBatch batch, Texture2D pixel, SpellSurface surface, WorldFrame frame, float time,
                              Matrix toTarget, Texture2D ground, Texture2D normals)
    {
        SetBuffers(frame, time, toTarget, ground, normals);
        _effect.CurrentTechnique = _effect.Techniques["Wall"];
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, null, _effect);
        foreach (var mark in surface.Walls)
        {
            var t = Math.Clamp((time - mark.Tick * World.Dt) / SpellSurface.WallLife(mark.Element), 0f, 1f);
            var seed = StableHash.ToUnit(mark.Seed);
            var side = Math.Clamp(28f + mark.Radius * 1.5f, 31f, 48f);
            var c = mark.Pos - new Vector2(0f, 26f);
            var kind = mark.Element == Element.Fire ? 0f : mark.Element == Element.Cold ? 0.5f : 1f;
            BatchX.Blit(batch, pixel, new RectF(c.X - side, c.Y - side, c.X + side, c.Y + side), pixel.Bounds,
                new Color(seed, kind, side / 64f, t));
            if (mark.Element == Element.Lightning)
            {
                var pulse = 0.7f + 0.3f * MathF.Sin(time * 43f + seed * MathF.Tau);
                frame.ShortLights.Add(new PointLight(mark.Pos, 73f, new Rgb(117, 173, 255), 0.76f * pulse * (1f - t), 26f));
            }
        }
        batch.End();
    }

    public void DrawFractures(SpriteBatch batch, Texture2D pixel, RoomReactions reactions, WorldFrame frame, float time,
                              Matrix toTarget, Texture2D ground, Texture2D normals, Texture2D light)
    {
        SetBuffers(frame, time, toTarget, ground, normals);
        _effect.Parameters["RoomLight"].SetValue(light);
        _effect.CurrentTechnique = _effect.Techniques["Fracture"];
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, null, _effect);
        DrawPatches(batch, pixel, frame.View, time, reactions.Chips, 0.42f);
        batch.End();
    }

    /// <summary><paramref name="steps"/> = 바닥에 붙은 젖은 발자국만(냉기 안개가 덮는다), 아니면 물 위의 전류와 수증기.</summary>
    public void DrawWater(SpriteBatch batch, Texture2D pixel, RoomReactions reactions, WorldFrame frame, float time,
                          Matrix toTarget, Texture2D ground, Texture2D normals, Texture2D light, Texture2D? puddles, bool steps)
    {
        SetBuffers(frame, time, toTarget, ground, normals);
        _effect.Parameters["RoomLight"].SetValue(light);
        _effect.Parameters["WaterField"].SetValue(puddles ?? pixel);
        _effect.Parameters["HasPuddles"].SetValue(puddles is null ? 0f : 1f);
        _effect.CurrentTechnique = _effect.Techniques["Surface"];
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, null, _effect);
        if (steps) DrawPatches(batch, pixel, frame.View, time, reactions.Steps, RoomReactions.StepLife);
        else
        {
            DrawPatches(batch, pixel, frame.View, time, reactions.Sparks, RoomReactions.CurrentLife);
            DrawPatches(batch, pixel, frame.View, time, reactions.Steam, RoomReactions.SteamLife);
        }
        batch.End();
    }

    private static void DrawPatches(SpriteBatch batch, Texture2D pixel, RectF view, float time, IReadOnlyList<RoomReactions.Patch> patches, float life)
    {
        for (var i = 0; i < patches.Count; i++)
        {
            var mark = patches[i];
            var r = mark.Radius;
            var c = mark.Pos;
            var steam = mark.Kind is RoomReactions.Kind.Steam or RoomReactions.Kind.MixedSteam;
            var rect = new RectF(c.X - r, c.Y - r * (steam ? 1.5f : 0.5f), c.X + r, c.Y + r * 0.5f);
            if (rect.X1 < view.X0 || rect.X0 > view.X1 || rect.Y1 < view.Y0 || rect.Y0 > view.Y1) continue;
            var age = Math.Clamp((time - mark.Born) / life, 0f, 1f);
            BatchX.Blit(batch, pixel, rect, pixel.Bounds, new Color(mark.Seed, (int)mark.Kind * 0.25f, r / 128f, age));
        }
    }

    private readonly Microsoft.Xna.Framework.Vector4[] _ripples = new Microsoft.Xna.Framework.Vector4[BloodRipples.PerPool];

    public void Dispose() => _effect.Dispose();
}

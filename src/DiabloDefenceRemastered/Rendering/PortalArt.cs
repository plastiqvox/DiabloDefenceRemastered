using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 셰이더 포탈(2026-12-02 사용자 "포탈 그래픽도 디아2 레저렉션·디아4 같은 느낌 — 포탈 안에 다른 차원의 공간이 보이게").
/// 원화 연속 그림(portal_blue_*·portal_red_*) 대신 <c>Portal.fx</c> 가 카메라를 보는 타원 판 하나에 다른 차원 창(시차 나는 별·성운 층, 가운데로 빨려 드는 소용돌이)과
/// 흐르는 에너지 테두리를 그린다. 빛 곱한 뒤(7층 뒤 — 표시 색 구간)라 스스로 빛나고 블룸이 번진다. 바닥 y 버퍼로 앞에 선 유닛·벽 뒤는 가린다
/// (도착 포탈도 같은 차례 — 앞에 선 주인공이 가림). 바닥 빛·둘레 빛점은 그대로(<c>WorldRenderer.PortalLight</c>·<c>PortalMotes</c>).
/// 셰이더를 못 읽으면 null — 원화 그림.
/// </summary>
public sealed class PortalArt : IDisposable
{
    /// <summary>타원 반폭·반높이(px, 크기 배율 1 — 원화 칸 96×128·발 112 의 고리 크기), 타원 가운데의 발 위 높이, 판 여백 배(바깥 불꽃 자리). 셰이더와 같게.</summary>
    public const float HalfWidth = 30f, HalfHeight = 46f, CenterUp = 50f, Margin = 1.35f;
    /// <summary>열리는 시간(초 — 출구·도착·적 포탈 공통).</summary>
    public const float OpenTime = 0.45f;
    /// <summary>적 포탈(표시 이펙트 수명 끝)이 닫히는 시간(초). 도착 포탈은 rules.rooms.portals.arrival_close.</summary>
    public const float CloseTime = 0.6f;

    private readonly Effect _effect;
    private readonly List<Item> _items = new(8);
    private readonly record struct Item(Vector2 Foot, float Open, float Close, float Scale, float Alpha, bool Red);

    private PortalArt(Effect effect) => _effect = effect;

    public static PortalArt? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "Portal.mgfxo")));
            log.Info("PORTAL shader=on");
            return new PortalArt(effect);
        }
        catch (Exception e)
        {
            log.Info($"PORTAL shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    public void Begin() => _items.Clear();

    /// <summary>
    /// 포탈 하나(<paramref name="foot"/> = 바닥 자리, <paramref name="open"/> = 열림 0..1, <paramref name="close"/> = 닫힘 0..1, <paramref name="red"/> = 적 붉은 포탈).
    /// 닫힘(2026-12-02 사용자 "작아지는 게 그림이 작아지는 느낌")은 크기를 줄이지 않고 셰이더가 구멍을 조이며 빨아들인 뒤 터뜨린다 — 크기 배율은 그대로 넘긴다.
    /// </summary>
    public void Add(Vector2 foot, float open, float close, float scale, float alpha, bool red)
    {
        if (open <= 0.01f || alpha <= 0.01f || close >= 1f) return;
        _items.Add(new Item(foot, Math.Clamp(open, 0f, 1f), Math.Clamp(close, 0f, 1f), scale, Math.Clamp(alpha, 0f, 1f), red));
    }

    /// <summary>열림 곡선(나이 초 → 0..1, 끝에 살짝 넘쳤다 자리잡음).</summary>
    public static float Opening(float age)
    {
        var t = Math.Clamp(age / OpenTime, 0f, 1f);
        return 1f - MathF.Pow(1f - t, 3f) + 0.06f * MathF.Sin(t * MathF.PI);
    }

    /// <summary>모은 포탈(빛 곱한 뒤·표시 색 구간). <paramref name="ground"/> = 바닥 y 버퍼(없으면 안 가림).</summary>
    public void Draw(SpriteBatch batch, Texture2D pixel, Matrix world, Int2 size, Texture2D? ground, Vector2 camera, Vector2 viewSize, float time)
    {
        if (_items.Count == 0) return;
        _items.Sort(static (a, b) => a.Foot.Y.CompareTo(b.Foot.Y));
        var p = _effect.Parameters;
        p["MatrixTransform"]?.SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        p["Time"]?.SetValue(time);
        p["Camera"]?.SetValue(camera.ToXna());
        p["ViewSize"]?.SetValue(viewSize.ToXna());
        p["Occlude"]?.SetValue(ground is null ? 0f : 1f);
        if (ground is not null) p["GroundTexture"]?.SetValue(ground);
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, _effect);
        foreach (var it in _items)
        {
            // 꼭짓점 색: r = 종류(붉음 0.5) + 닫힘 × 0.49, g = 열림, b = 배율 ÷ 2, a = 세기(셰이더 머리말)
            var hw = HalfWidth * Margin * it.Scale;
            var hh = HalfHeight * Margin * it.Scale;
            var center = it.Foot - new Vector2(0f, CenterUp * it.Scale);
            batch.Draw(pixel, new XnaVector2(center.X - hw, center.Y - hh), null,
                new Color((byte)(((it.Red ? 0.5f : 0f) + it.Close * 0.49f) * 255f + 0.5f), (byte)(it.Open * 255f), (byte)(Math.Clamp(it.Scale * 0.5f, 0f, 1f) * 255f), (byte)(it.Alpha * 255f)), 0f, XnaVector2.Zero,
                new XnaVector2(hw * 2f / pixel.Width, hh * 2f / pixel.Height), SpriteEffects.None, 0f);
        }
        batch.End();
    }

    public void Dispose() => _effect.Dispose();
}

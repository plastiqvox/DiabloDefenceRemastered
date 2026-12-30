using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Assets;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 벽 뒤 유닛 윤곽선 (설계서 7.6 "가림" — 2026-11-13 사용자 결정: 앞 벽 반투명 대신 벽은 늘 불투명, 가려진 캐릭터는 경계선만).
/// 빛·안개를 곱한 뒤(6층 뒤, 7층 발광 앞) <c>WorldRT</c> 에 셰이더 없이 깊이·스텐실로 그린다:
/// <list type="number">
/// <item>깊이: 4층 항목(안쪽 벽·바닥 위 조각·아치 덧그림)은 정렬 키 y 로, 5층 앞둘레 턱은 가장 앞으로 — 알파 테스트로 그림의 불투명 픽셀만, 색은 쓰지 않음. 0b 뒷둘레는 늘 뒤라 뺀다.</item>
/// <item>스텐실 몸(0x80): 모든 대상의 그림 자리 — 윤곽이 몸 안쪽에 그려지지 않게.</item>
/// <item>스텐실 테(종류 값 1·2·3): 그림을 상하좌우로 1..두께 px 밀어, 몸이 아니고 그 대상보다 앞(깊이 작음)인 벽이 덮은 픽셀만. 나중 종류가 덮어씀(적 → 정예 → 주인공).</item>
/// <item>색: 종류마다 스텐실이 그 값인 픽셀을 한 색으로 칠함.</item>
/// </list>
/// 그래서 가려지지 않은 몸 둘레(바닥 위)에는 윤곽이 없고, 벽 뒤로 들어간 부분의 경계만 보인다.
/// <para>잡은 대상(2026-11-29 사용자 "타게팅 표시를 하나로 — 발밑은 오라, 머리 위는 디버프와 겹치지 않게"): <see cref="SetFocus"/> 의 한 적은 벽과 상관없이 몸 둘레 전체에
/// 붉은 테 — 소프트 대상은 1px·옅게, 잠근 대상은 2px·진하게. 같은 번짐을 타 어둠 속에서도 보인다.</para>
/// 3D 방 메시가 있으면(2026-11-27 사용자 "3D 벽 깊이로 판정") 1 은 방 메시를 그대로 그려 깊이를 채우고, 2·3 은 본 그리기와 같은 세로 판 깊이(<see cref="RoomDepth.Mask"/>)로 —
/// 벽 칸마다 상자로 대신하던 깊이는 무너진 낮은 벽 앞에서도 몸 가장자리에 윤곽을 냈다.
/// </summary>
public sealed class UnitOutlines : IDisposable
{
    public enum Kind : byte { Enemy = 1, Elite = 2, Hero = 3 }

    /// <summary>
    /// 3D 방 메시 깊이(<c>WorldRenderer</c> 본 그리기와 같은 값). <paramref name="Mask"/> = 발 y ÷ 4096 을 세로 판 깊이로 바꾸고 거의 불투명한 픽셀만 남기는 효과
    /// (<see cref="ShaderLight.OutlineMaskEffect"/>).
    /// </summary>
    public readonly record struct RoomDepth(RoomMeshRenderer Renderer, RoomMesh Mesh, Matrix ToClip, IsoMath Iso, float CameraY, Effect Mask);

    /// <param name="Depth">2D 벽 상자와 견줄 정렬 키 깊이.</param>
    /// <param name="FootDepth">3D 방 메시와 견줄 발 y ÷ 4096(<see cref="RoomDepth.Mask"/> 가 세로 판 깊이로 바꿈).</param>
    /// <param name="Rows">테를 두를 원본의 위쪽 줄 수. 그 아래(발치)는 가려져도 테를 두르지 않는다.</param>
    private readonly record struct Target(Texture2D Texture, Rectangle Source, RectF Dest, float Depth, float FootDepth, Kind Kind, int Rows);

    /// <summary>주인공 윤곽(밝은 금색, 2px)·적(붉은색, 1px)·중간 보스·보스(주황, 1px) — 월드 px.</summary>
    public static readonly Rgb HeroColor = new(255, 214, 110), EnemyColor = new(225, 45, 35), EliteColor = new(255, 150, 40);
    public const int HeroWidth = 2, EnemyWidth = 1;
    public const float Alpha = 0.9f;
    /// <summary>주인공의 발에서 이 높이(월드 px)까지는 테를 두르지 않는다. 낮은 난간이 신발만 가릴 때 발바닥이 금색으로 번쩍였다.</summary>
    public const float HeroClear = 13f;
    /// <summary>앞둘레 턱 깊이(가장 앞).</summary>
    public const float FrontDepth = 0.001f;

    private const int BodyStencil = 0x80;
    /// <summary>알파 테스트 기준(0..255, 이 값보다 커야 그림으로 침): 벽은 반쯤, 유닛은 거의 불투명만(원작 그림자 픽셀 제외).</summary>
    private const int WallAlphaRef = 96, UnitAlphaRef = 200;

    private static readonly BlendState NoColor = new() { Name = "NoColor", ColorWriteChannels = ColorWriteChannels.None };

    private static readonly DepthStencilState WriteDepth = new()
    {
        Name = "OutlineWriteDepth", DepthBufferEnable = true, DepthBufferWriteEnable = true, DepthBufferFunction = CompareFunction.LessEqual, StencilEnable = false,
    };

    private static readonly DepthStencilState WriteBody = new()
    {
        Name = "OutlineWriteBody", DepthBufferEnable = false, DepthBufferWriteEnable = false,
        StencilEnable = true, StencilFunction = CompareFunction.Always, StencilPass = StencilOperation.Replace, ReferenceStencil = BodyStencil,
    };

    private static readonly DepthStencilState[] WriteRing = [Ring(1), Ring(2), Ring(3)];
    private static readonly DepthStencilState[] PaintRing = [Paint(1), Paint(2), Paint(3)];
    private static readonly DepthStencilState FocusPaint = Paint(4);

    /// <summary>빛처럼 얹을 때 선 자체·번진 테 세기(가산).</summary>
    public const float LineAlpha = 0.55f, GlowAlpha = 0.9f;

    private readonly List<Target> _targets = new(256);
    private RenderTarget2D? _line, _half, _quarter;
    private AlphaTestEffect? _effect;

    public int Count => _targets.Count;

    /// <summary>잡은 대상 테 색·두께·진하기(소프트 / 잠금).</summary>
    public static readonly Rgb FocusColor = new(255, 60, 40);
    public const int FocusSoftWidth = 1, FocusLockedWidth = 2;
    public const float FocusSoftAlpha = 0.5f, FocusLockedAlpha = 1f;
    private const int FocusStencil = 4;

    private Target? _focus;
    private bool _focusLocked;

    public void Clear()
    {
        _targets.Clear();
        _focus = null;
    }

    /// <summary>이번 프레임 잡은 대상 하나(그린 그림 그대로). <paramref name="locked"/> = 잠근 대상(진한 테).</summary>
    public void SetFocus(Texture2D texture, Rectangle source, RectF dest, bool locked)
    {
        _focus = new Target(texture, source, dest, 0f, 0f, Kind.Enemy, source.Height);
        _focusLocked = locked;
    }

    /// <summary>정렬 키 y → 깊이(0 = 앞). 화면 위쪽(작은 y)일수록 뒤. 같은 프레임 안에서만 비교하므로 시야 위 끝 기준.</summary>
    public static float Depth(float sortY, RectF view) => Math.Clamp(0.5f - (sortY - view.Y0) / 8192f, 0.002f, 0.999f);

    /// <param name="footY">발 y(월드 px) — 3D 방 메시와 견줄 때.</param>
    /// <param name="clear"><paramref name="footY"/> 에서 이 높이까지는 테를 두르지 않는다(월드 px). 높은 자리에 서 있으면 그 높이를 더해 넘긴다.</param>
    public void Add(Texture2D texture, Rectangle source, RectF dest, float sortY, float footY, RectF view, Kind kind, float clear = 0f)
    {
        var rows = source.Height;
        if (clear > 0f && dest.Height > 0f) rows = Math.Clamp((int)((footY - clear - dest.Y0) / dest.Height * source.Height), 0, rows);
        if (rows > 0) _targets.Add(new Target(texture, source, dest, Depth(sortY, view), Math.Clamp(footY / 4096f, 1e-5f, 1f), kind, rows));
    }

    /// <summary>
    /// 윤곽을 자기 타깃(깊이·스텐실 있음)에 그린 뒤 <paramref name="world"/> 에 빛처럼 얹는다(2026-11-15 사용자 요청 "붉은 궤적도 붉은 조명처럼 — 지금은 픽셀로 그린 느낌"):
    /// 선 자체는 <see cref="LineAlpha"/> 로 약하게, ½·¼ 로 줄여 번진 테를 <see cref="GlowAlpha"/> 로 두 번 가산. 끝나면 <paramref name="world"/> 가 걸린 채로 돌아옴.
    /// </summary>
    /// <param name="cover">유닛 앞을 지나는 3D 물체(왕의 촉수)를 몸으로 찍는 그리기. 그 위에는 윤곽이 비치지 않는다.</param>
    public void Draw(GraphicsDevice device, SpriteBatch batch, Primitives prim, ArenaRenderer arena, RectF view, Matrix toTarget, RenderTarget2D world, RoomDepth? room = null,
                     Action<BlendState, DepthStencilState>? cover = null)
    {
        if (_targets.Count == 0 && _focus is null) return;
        var targetW = world.Width;
        var targetH = world.Height;
        EnsureTargets(device, targetW, targetH);
        device.SetRenderTarget(_line);
        device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer | ClearOptions.Stencil, Color.Transparent, 1f, 0);
        var fx = _effect ??= new AlphaTestEffect(device) { VertexColorEnabled = true, AlphaFunction = CompareFunction.Greater };
        fx.World = Matrix.Identity;
        fx.View = toTarget;
        fx.Projection = Matrix.CreateOrthographicOffCenter(0, targetW, targetH, 0, 0, -1);

        // 1. 벽 깊이(효과 값은 End 에서 적용되므로 패스마다 Begin 앞에 정한다)
        if (room is { } r)
        {
            // 3D 방: 본 그리기와 같은 메시·같은 가림 걷기 무늬로 깊이를 채우고 색만 지운다
            r.Renderer.Draw(device, r.Mesh, RoomMeshRenderer.Pass.Color, r.ToClip, r.Iso, r.CameraY);
            device.Clear(ClearOptions.Target, Color.Transparent, 1f, 0);
        }
        else
        {
            fx.ReferenceAlpha = WallAlphaRef;
            batch.Begin(SpriteSortMode.Deferred, NoColor, SamplerState.PointClamp, WriteDepth, null, fx);
            var items = arena.Items;
            for (var i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it.Kind == ArenaCellKind.Wall && it.Group == WallGroup.Back) continue;
                if (!WallFade.Overlaps(arena.ItemRect(it), view)) continue;
                var front = it.Kind == ArenaCellKind.Wall && it.Group == WallGroup.Front;
                arena.DrawItemDepth(batch, i, prim, front ? FrontDepth : Depth(arena.SortY(it), view));
            }
            batch.End();
        }
        // 몸·테 효과: 3D 방이면 세로 판 깊이 Mask(알파 기준은 셰이더 안 — UnitAlphaRef 와 같음), 아니면 알파 테스트
        fx.ReferenceAlpha = UnitAlphaRef;
        Effect unitFx = room is { } rm ? rm.Mask : fx;
        var useFoot = room is not null;

        // 2. 몸 — 반투명 그림자 픽셀은 몸으로 치지 않는다(발밑 그림자까지 윤곽이 퍼짐)
        batch.Begin(SpriteSortMode.Deferred, NoColor, SamplerState.PointClamp, WriteBody, null, unitFx);
        foreach (var t in _targets) BatchX.Blit(batch, t.Texture, t.Dest, t.Source, Color.White, useFoot ? t.FootDepth : 0f);
        batch.End();
        if (_focus is { } body)
        {
            batch.Begin(SpriteSortMode.Deferred, NoColor, SamplerState.PointClamp, WriteBody, null, fx);
            BatchX.Blit(batch, body.Texture, body.Dest, body.Source, Color.White, 0f);
            batch.End();
        }
        cover?.Invoke(NoColor, WriteBody);

        // 3·4. 종류마다 테 → 칠
        for (var k = Kind.Enemy; k <= Kind.Hero; k++)
        {
            var any = false;
            foreach (var t in _targets) if (t.Kind == k) { any = true; break; }
            if (!any) continue;
            var width = k == Kind.Hero ? HeroWidth : EnemyWidth;
            batch.Begin(SpriteSortMode.Deferred, NoColor, SamplerState.PointClamp, WriteRing[(int)k - 1], null, unitFx);
            foreach (var t in _targets)
            {
                if (t.Kind != k) continue;
                var depth = useFoot ? t.FootDepth : t.Depth;
                for (var d = 1; d <= width; d++)
                {
                    Blit(batch, t, d, 0, depth);
                    Blit(batch, t, -d, 0, depth);
                    Blit(batch, t, 0, d, depth);
                    Blit(batch, t, 0, -d, depth);
                }
            }
            batch.End();

            var shrine = k == Kind.Hero && room?.Mesh.Sky?.Valley is not null;
            var color = k switch { Kind.Hero => shrine ? new Rgb(155, 199, 232) : HeroColor, Kind.Elite => EliteColor, _ => EnemyColor };
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, PaintRing[(int)k - 1], null);
            batch.Draw(prim.Pixel, new Rectangle(0, 0, targetW, targetH), color.ToXna(shrine ? .61f : Alpha));
            batch.End();
        }

        // 4b. 잡은 대상: 벽과 상관없이 몸 둘레 전체(깊이 안 봄) — 벽 뒤 윤곽 값(1~3)보다 커서 덮어씀, 몸(0x80)은 못 덮음
        if (_focus is { } focus)
        {
            var width = _focusLocked ? FocusLockedWidth : FocusSoftWidth;
            batch.Begin(SpriteSortMode.Deferred, NoColor, SamplerState.PointClamp, FocusRing, null, fx);
            for (var d = 1; d <= width; d++)
            {
                Blit(batch, focus, d, 0, 0f);
                Blit(batch, focus, -d, 0, 0f);
                Blit(batch, focus, 0, d, 0f);
                Blit(batch, focus, 0, -d, 0f);
            }
            batch.End();
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, FocusPaint, null);
            batch.Draw(prim.Pixel, new Rectangle(0, 0, targetW, targetH), FocusColor.ToXna(_focusLocked ? FocusLockedAlpha : FocusSoftAlpha));
            batch.End();
        }

        // 5. 번짐: ½ → ¼ 선형 축소(테가 번짐) → world 에 가산(번진 테 두 겹 + 약한 선)
        Downsample(device, batch, _line!, _half!);
        Downsample(device, batch, _half!, _quarter!);
        device.SetRenderTarget(world);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp);
        var full = new Rectangle(0, 0, targetW, targetH);
        batch.Draw(_quarter, full, Color.White * GlowAlpha);
        batch.Draw(_half, full, Color.White * GlowAlpha);
        batch.Draw(_line, full, Color.White * LineAlpha);
        batch.End();
    }

    private static void Blit(SpriteBatch batch, in Target t, float dx, float dy, float depth)
    {
        var bottom = t.Dest.Y0 + t.Dest.Height * t.Rows / t.Source.Height;
        BatchX.Blit(batch, t.Texture, new RectF(t.Dest.X0 + dx, t.Dest.Y0 + dy, t.Dest.X1 + dx, bottom + dy),
            new Rectangle(t.Source.X, t.Source.Y, t.Source.Width, t.Rows), Color.White, depth);
    }

    /// <summary>잡은 대상 테: 깊이를 안 보고 몸이 아닌 픽셀(스텐실 &lt; 4)에 4.</summary>
    private static readonly DepthStencilState FocusRing = new()
    {
        Name = "OutlineFocusRing", DepthBufferEnable = false, DepthBufferWriteEnable = false,
        StencilEnable = true, StencilFunction = CompareFunction.Greater, StencilPass = StencilOperation.Replace, ReferenceStencil = FocusStencil,
    };

    /// <summary>테: 몸이 아니고(스텐실 &lt; 값 — 몸 0x80 은 큼) 이 대상보다 앞 벽이 덮은 픽셀(정점 깊이 &gt; 버퍼)에 값을 씀.</summary>
    private static DepthStencilState Ring(int value) => new()
    {
        Name = $"OutlineRing{value}", DepthBufferEnable = true, DepthBufferWriteEnable = false, DepthBufferFunction = CompareFunction.Greater,
        StencilEnable = true, StencilFunction = CompareFunction.Greater, StencilPass = StencilOperation.Replace, ReferenceStencil = value,
    };

    private static DepthStencilState Paint(int value) => new()
    {
        Name = $"OutlinePaint{value}", DepthBufferEnable = false, DepthBufferWriteEnable = false,
        StencilEnable = true, StencilFunction = CompareFunction.Equal, StencilPass = StencilOperation.Keep, ReferenceStencil = value,
    };

    private void EnsureTargets(GraphicsDevice device, int w, int h)
    {
        if (_line is not null && _line.Width == w && _line.Height == h) return;
        _line?.Dispose();
        _half?.Dispose();
        _quarter?.Dispose();
        _line = new RenderTarget2D(device, w, h, false, SurfaceFormat.Color, DepthFormat.Depth24Stencil8, 0, RenderTargetUsage.DiscardContents);
        _half = new RenderTarget2D(device, Math.Max(1, w / 2), Math.Max(1, h / 2), false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        _quarter = new RenderTarget2D(device, Math.Max(1, w / 4), Math.Max(1, h / 4), false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
    }

    private static void Downsample(GraphicsDevice device, SpriteBatch batch, RenderTarget2D src, RenderTarget2D dst)
    {
        device.SetRenderTarget(dst);
        device.Clear(Color.Transparent);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.LinearClamp);
        batch.Draw(src, new Rectangle(0, 0, dst.Width, dst.Height), Color.White);
        batch.End();
    }

    public void Dispose()
    {
        _effect?.Dispose();
        _line?.Dispose();
        _half?.Dispose();
        _quarter?.Dispose();
    }
}

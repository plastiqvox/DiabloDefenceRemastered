// 빛 하나 더하기 (설계서 7.7 ② — 2026-11-13 셰이더 빛). 빛 둘레 사각형 하나를 그리며 픽셀마다:
//  ① 월드 자리 = RectMin + 텍스처 좌표 × RectSize
//  ② 바닥 자리 = 바닥 y 버퍼에 값이 있으면 (월드 x, 그 y) — 벽·유닛은 서 있는 바닥에서 빛을 받는다, 없으면 월드 자리(바닥)
//  ③ 감쇠 = smoothstep(1 − 거리/반경) — 예전 빛 텍스처(Primitives.Light)와 같은 곡선. 뜬 빛(LightHeight > 0, 투사체)은 픽셀 높이와의 차까지 넣은 3D 거리
//  ④ 벽 그림자 = 바닥 자리 → 빛 사이 칸 막힘 지도(선형 표본 — 부드러운 가장자리)를 16번 보고 가장 큰 막힘 × ShadowStrength 만큼 어둡게(은은하게)
//     3D 방(OccHeight > 0 — 2026-11-29 "벽 그림자도 실시간 그림자로")은 막힘 지도 대신 방 메시 높이 지도(RoomHeightMap, 하위 칸당 8×8)를 32번 보고
//     그 자리 물체 높이가 빛줄기 높이(픽셀 높이 → 빛 높이로 곧게)보다 높은 만큼 가린다 — 벽·무너진 벽·기둥·석관이 제 모양·높이대로
//  ⑤ 법선(2026-11-22 3D 배경 A — 법선 버퍼에 값이 있는 픽셀만): 픽셀 3D 자리 P = (월드 x, 바닥 y × 2, 높이 ÷ cos30), 빛 L = (빛 x, 빛 y × 2, 빛 높이 ÷ cos30)
//     — 법선 축(화면 오른쪽·화면 아래 바닥·위)과 같은 틀. 밝기 배율 = (N·l) ÷ max(위·l, 0.2) 를 0..NormalMax 로 — 평평한 바닥이었을 때 대비라 바닥 전체 밝기는 그대로, 면 방향·요철만 산다.
// 출력 = 색 × 감쇠 × 그림자 × 법선 배율 — 더하기 혼합(One, One).
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float2 RectMin;          // 월드 px
float2 RectSize;
float2 Camera;           // 월드 px(흔들림 포함)
float2 ViewSize;         // 월드 px(960×540)
float2 LightPos;         // 월드 px(바닥 자리)
float LightHeight;       // 바닥에서 뜬 높이(월드 px) — 0 이면 예전처럼 바닥 거리만, 0 보다 크면 3D 거리(날아가는 투사체)
float LightRadius;
float3 LightColor;       // 0..1 × 세기
float4 Iso;              // (32N, H + 16, N, 가림 지도 칸 수 — 막힘 지도 N, 높이 지도는 메시가 닿는 칸 수)
float ShadowStrength;    // 0 = 그림자 없음, 1 = 완전히 막음
float ShadowSkip;        // 시작·끝에서 건너뛸 거리(월드 px) — 벽 자기 칸·벽에 붙은 횃불이 스스로를 가리지 않게
float FloorSkip;         // 바닥 픽셀의 바닥 쪽 끝 건너뛰기(월드 px — 작게, 벽 바로 뒤 바닥도 그림자)
float OccHeight;         // 0 = 칸 막힘 지도(값 = 막힘), 0 보다 크면 높이 지도 값 1 의 높이(월드 px)
float OccFlatHeight;     // 높이 0 인 빛(주인공 빛 말고 바닥 점 빛)을 높이 견주기에서 볼 높이(월드 px)
float OccSoft;           // 높이 그림자 가장자리 부드러움(월드 px)

// 0번 칸은 SpriteBatch 가 패스 적용 뒤 늘 그리는 텍스처(1px 흰색)로 덮는다 — 바닥·막힘 지도는 1·2번 칸에 고정하고, 0번 샘플러는 지워지지 않게 출력에 곱한다(값 1)
texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state { Texture = <SpriteTexture>; };

texture GroundTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

texture NormalTexture;
sampler2D NormalSampler : register(s3) = sampler_state
{
    Texture = <NormalTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
float NormalStrength;   // 0 = 법선 끔
float NormalHeight;     // 높이 0 인 빛(주인공 빛·점 빛)을 법선 계산에서 볼 높이(월드 px)
float NormalMax;        // 법선 배율 상한

texture OccTexture;
sampler2D OccSampler : register(s2) = sampler_state
{
    Texture = <OccTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Tex : TEXCOORD0;
};

VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 tex : TEXCOORD0)
{
    VSOut o;
    o.Position = mul(position, MatrixTransform);
    o.Color = color;
    o.Tex = tex;
    return o;
}

float2 CellUv(float2 world)
{
    float u = (world.x - Iso.x) / 32.0;
    float v = (world.y - Iso.y) / 16.0;
    float2 t = float2((v + u) * 0.5, (v - u) * 0.5);
    return (t + 0.5) / Iso.w;
}

float4 MainPS(VSOut input) : COLOR0
{
    float2 world = RectMin + input.Tex * RectSize;
    float2 screenUv = (world - Camera) / ViewSize;
    float4 g = tex2Dlod(GroundSampler, float4(screenUv, 0, 0));
    float2 ground = world;
    if (g.a > 0.5)
        ground.y = (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;

    float2 d = LightPos - ground;
    float dist = length(d);
    // 뜬 빛: 픽셀 높이(바닥선에서 위로 — 바닥은 0, 벽·유닛은 그림 위쪽일수록 높다)와 빛 높이의 차를 더한 3D 거리.
    // 바로 아래 바닥은 높이만큼 덜 세고, 벽은 빛 높이 부근이 가장 밝다
    float rise = LightHeight > 0.0 ? LightHeight - max(0.0, ground.y - world.y) : 0.0;
    float v = saturate(1.0 - length(float2(dist, rise)) / LightRadius);
    float fall = v * v * (3.0 - 2.0 * v);
    if (fall <= 0.0)
        return float4(0, 0, 0, 0);

    // 바닥 쪽 끝 건너뛰기: 벽·유닛 픽셀(바닥 y 버퍼에 값 있음)은 자기 칸에 가리지 않게 ShadowSkip, 바닥 픽셀은 FloorSkip 만
    // (2026-11-15 "벽그림자도 몬스터 그림자정도 어둡기로" — 바닥도 36px 를 건너뛰어 벽 바로 뒤 바닥이 밝게 남았다)
    float nearSkip = g.a > 0.5 ? ShadowSkip : FloorSkip;
    float occ = 0.0;
    float span = dist - nearSkip - ShadowSkip;
    if (span > 0.0 && OccHeight > 0.0)
    {
        // 빛줄기 높이 = 픽셀 높이(바닥 0, 벽·유닛은 서 있는 바닥에서 위로) → 빛 높이로 곧게
        float hp = g.a > 0.5 ? max(0.0, ground.y - world.y) : 0.0;
        float hl = LightHeight > 0.0 ? LightHeight : OccFlatHeight;
        for (int i = 0; i < 32; i++)
        {
            float s = nearSkip + span * (i + 0.5) / 32.0;
            float2 p = ground + d * (s / dist);
            float oh = tex2Dlod(OccSampler, float4(CellUv(p), 0, 0)).r * OccHeight;
            float ray = hp + (hl - hp) * (s / dist);
            occ = max(occ, saturate((oh - ray) / OccSoft));
        }
    }
    else if (span > 0.0)
    {
        for (int i = 0; i < 16; i++)
        {
            float s = nearSkip + span * (i + 0.5) / 16.0;
            float2 p = ground + d * (s / dist);
            occ = max(occ, tex2Dlod(OccSampler, float4(CellUv(p), 0, 0)).r);
        }
    }
    float shade = 1.0 - ShadowStrength * occ;
    if (NormalStrength > 0.0)
    {
        float4 nt = tex2Dlod(NormalSampler, float4(screenUv, 0, 0));
        if (nt.a > 0.5)
        {
            float3 n = normalize(nt.rgb * 2.0 - 1.0);
            float h = max(0.0, ground.y - world.y) / 0.866;
            float lh = (LightHeight > 0.0 ? LightHeight : NormalHeight) / 0.866;
            float3 l = float3(LightPos.x - world.x, 2.0 * (LightPos.y - ground.y), lh - h);
            float len = length(l);
            l = len > 0.001 ? l / len : float3(0, 0, 1);
            float k = saturate(dot(n, l)) / max(l.z, 0.2);
            shade *= lerp(1.0, min(k, NormalMax), NormalStrength);
        }
    }
    float keep = tex2Dlod(SpriteSampler, float4(input.Tex, 0, 0)).a;
    return float4(LightColor * (fall * shade * keep), 0);
}

technique Light
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};

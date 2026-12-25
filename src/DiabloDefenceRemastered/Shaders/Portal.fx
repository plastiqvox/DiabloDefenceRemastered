// 포탈(2026-12-02 사용자 "포탈 그래픽도 디아2 레저렉션·디아4 같은 느낌 — 포탈 안에 다른 차원의 공간이 보이게" — PortalArt).
// 원화 연속 그림 대신 판 하나(카메라를 보는 타원)를 픽셀마다 그린다:
//  안쪽 = 다른 차원 창: 깊은 하늘(먼 별 층) + 성운 두 층 + 가운데로 빨려 드는 소용돌이 — 층마다 카메라 자리에 따라 다르게 어긋나(시차) 창 너머 깊이가 보인다.
//         가운데 깊은 곳은 밝은 빛(건너편), 가장자리로 갈수록 소용돌이 기운이 짙다.
//  테두리 = 타원 둘레를 따라 흐르는 굵은 에너지 띠 — 굵기가 자리·시간에 따라 조금씩 출렁이고(원작처럼 고르지 않게, 2026-12-02 "굵었다 얇아졌다 약간만")
//           밝은 안쪽 선·바깥으로 튀는 불꽃 가닥·옅은 후광. 더하기라 블룸이 번진다.
//  열림·닫힘(2026-12-02 사용자 "작아지는 게 그림이 작아지는 느낌"): 안쪽 공간은 크기 고정, 구멍(창)만 울퉁불퉁한 가장자리로 넓어지고 좁아진다.
//         열림 = 가운데 빛점이 찢어지듯 벌어짐. 닫힘 = 소용돌이가 빨라지며 빛이 가운데로 빨려 들고 테두리가 조여 밝아진 뒤,
//         안으로 터지는 섬광 + 퍼지는 충격 고리 + 바깥으로 튀는 불꽃 줄기.
// 가림: 바닥 y 버퍼가 포탈 발보다 앞이면(앞에 선 주인공·적·벽) 그리지 않는다 — 도착 포탈 앞으로 주인공이 걸어 나온다.
// 꼭짓점 색: r = 종류(0.5 이상 붉은 적 입구) + 닫힘 × 0.49, g = 열림(0..1), b = 크기 배율 ÷ 2, a = 세기.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

// PortalArt 와 같게: 판 = 타원 × MARGIN, 타원 반높이(px, 배율 1), 발 자리(타원 좌표 — 가운데에서 아래로)
#define MARGIN 1.35
#define HALF_H 46.0
#define HALF_W 30.0
#define FOOT_P 1.087

float4x4 MatrixTransform;
float Time;
float2 Camera, ViewSize;
float Occlude;

texture GroundTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Tex : TEXCOORD0;
    float2 World : TEXCOORD1;
};

VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 uv : TEXCOORD0)
{
    VSOut o;
    o.World = position.xy;
    o.Position = mul(position, MatrixTransform);
    o.Color = color;
    o.Tex = uv;
    return o;
}

float Hash3(float3 p)
{
    p = frac(p * 0.3183099 + 0.1);
    p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}
float VNoise(float3 x)
{
    float3 i = floor(x);
    float3 f = frac(x);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(lerp(Hash3(i), Hash3(i + float3(1, 0, 0)), f.x), lerp(Hash3(i + float3(0, 1, 0)), Hash3(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(Hash3(i + float3(0, 0, 1)), Hash3(i + float3(1, 0, 1)), f.x), lerp(Hash3(i + float3(0, 1, 1)), Hash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
}
float Fbm(float3 p)
{
    return VNoise(p) * 0.55 + VNoise(p * 2.03 + 7.1) * 0.3 + VNoise(p * 4.1 + 13.7) * 0.15;
}

// 별: 칸마다 하나(밝기 문턱을 넘는 칸만), 반짝임
float Stars(float2 p, float seed, float density)
{
    float2 c = floor(p);
    float2 f = frac(p) - 0.5;
    float h = Hash3(float3(c, seed));
    if (h < 1.0 - density) return 0.0;
    float2 off = (float2(Hash3(float3(c, seed + 1.0)), Hash3(float3(c, seed + 2.0))) - 0.5) * 0.6;
    float d = length(f - off);
    float tw = 0.6 + 0.4 * sin(Time * (2.0 + 3.0 * h) + h * 40.0);
    return smoothstep(0.12, 0.0, d) * tw;
}

float4 MainPS(VSOut i) : COLOR0
{
    float red = step(0.5, i.Color.r);
    float close = saturate((i.Color.r - red * 0.5) / 0.49);
    float open = i.Color.g;
    float scale = max(i.Color.b * 2.0, 0.05);
    float strength = i.Color.a;
    float2 P = (i.Tex * 2.0 - 1.0) * MARGIN;
    float footY = i.World.y + (FOOT_P - P.y) * HALF_H * scale;
    float footX = i.World.x - P.x * HALF_W * scale;
    if (Occlude > 0.5)
    {
        float4 g = tex2Dlod(GroundSampler, float4((i.World - Camera) / ViewSize, 0, 0));
        if (g.a > 0.5)
        {
            float groundY = (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
            if (groundY > footY + 2.0) return float4(0, 0, 0, 0);
        }
    }
    float seed = frac(footX * 0.0137 + footY * 0.0071) * 50.0;
    float r0 = length(P);                // 안쪽 공간 좌표(크기 고정)
    float ang = atan2(P.y, P.x);

    // 색: 깊은 하늘 · 성운 1 · 성운 2 · 뜨거운 빛
    float3 deep = lerp(float3(0.01, 0.02, 0.07), float3(0.05, 0.0, 0.01), red);
    float3 neb1 = lerp(float3(0.08, 0.24, 0.75), float3(0.65, 0.09, 0.02), red);
    float3 neb2 = lerp(float3(0.38, 0.14, 0.62), float3(0.35, 0.02, 0.12), red);
    float3 hot = lerp(float3(0.65, 0.88, 1.0), float3(1.0, 0.62, 0.28), red);

    // 구멍 반지름: 열림 × 닫힘(0.75 까지 조여 듦), 가장자리는 잡음으로 울퉁불퉁 — 벌어지고 닫히는 동안 더 거칠게
    // 처음 smoothstep 두 번은 끝 무렵 한꺼번에 사라져 터지기 전 빈 틈이 생겼다 → 고르게 조이고(0.75 에 다 닫힘) 0.7 부터 터짐이 겹침
    float shut = saturate(close / 0.75);
    float R = open * (1.0 - pow(shut, 1.4) * 0.97);
    float moving = saturate((1.0 - open) * 3.0 + close * 2.0);
    float ragN = Fbm(float3(ang * 1.6 + Time * 0.8, Time * 0.6, seed + 40.0));
    float Re = max(R * (1.0 + (ragN - 0.5) * (0.05 + 0.3 * moving)), 0.0001);
    float e = r0 / Re;                   // 1 = 구멍 가장자리

    float3 col = float3(0, 0, 0);
    float a = 0.0;
    if (e < 1.0)
    {
        // 시차: 카메라가 포탈 정면에서 비켜난 만큼(화면 가운데 − 발) 먼 층일수록 반대로 어긋남
        float2 view = (Camera + ViewSize * 0.5 - float2(footX, footY)) / 260.0;
        // 닫힐수록 가운데로 빨려 듦: 안쪽 좌표를 가운데 쪽으로 당기고 소용돌이를 빠르게
        float pull = 1.0 + close * close * 2.5;
        float2 Q = P * pull;
        float s = Stars(Q * 9.0 - view * 3.0 + float2(Time * 0.05, 0), seed, 0.08) * 0.9
                + Stars(Q * 5.0 - view * 1.6 + float2(-Time * 0.08, Time * 0.03), seed + 5.0, 0.06) * 1.2;
        float n1 = Fbm(float3(Q * 1.6 - view * 1.2 + float2(Time * 0.07, 0), seed + Time * 0.05));
        float n2 = Fbm(float3(Q * 2.7 - view * 0.6 + float2(0, -Time * 0.11), seed + 9.0 + Time * 0.08));
        float depth = 0.3 / (r0 * pull + 0.06);
        float sw = ang + Time * (0.45 + close * 5.0) + depth * (0.9 + close * 2.0);
        float vort = Fbm(float3(cos(sw) * 1.4, sin(sw) * 1.4, depth * 1.1 + Time * (1.2 + close * 3.0) + seed));
        float swirlBand = smoothstep(0.2, 0.95, saturate(e + close * 0.4));
        float core = exp(-r0 * r0 * (5.0 + close * 30.0)) * (1.0 + close * 2.5);
        col = deep;
        col += neb1 * smoothstep(0.35, 0.85, n1) * 0.9;
        col += neb2 * smoothstep(0.45, 0.9, n2) * 0.7;
        col += s * hot;
        col += neb1 * smoothstep(0.45, 0.85, vort) * swirlBand * (1.1 + close) + hot * smoothstep(0.7, 0.95, vort) * swirlBand * (0.5 + close);
        col += hot * core * (0.55 + 0.15 * sin(Time * 2.3 + seed));
        col *= lerp(1.0, 0.55, smoothstep(0.6, 0.95, e));
        a = smoothstep(1.0, 0.92, e);
        col *= a;
    }
    // 열림: 가운데 빛점이 찢어지며 벌어짐
    col += hot * exp(-r0 * r0 * 40.0) * (1.0 - open) * 2.0 * step(0.001, open);

    // 테두리: 굵은 에너지 띠 — 자리·시간마다 굵기가 조금 출렁임(고르지 않게), 닫히며 조일수록 밝게
    float flow = Fbm(float3(ang * 2.6 + Time * 0.9, e * 3.0 - Time * 1.6, seed + 3.0));
    float flow2 = Fbm(float3(ang * 5.1 - Time * 1.3, e * 6.0 - Time * 2.4, seed + 21.0));
    float thick = Fbm(float3(ang * 1.9 - Time * 0.35, Time * 0.5, seed + 60.0));
    float w = (0.13 + 0.06 * (thick - 0.5) * 2.0) / max(Re, 0.15);   // 띠 굵기(구멍 반지름 비) — 약 ±45% 출렁임
    float inner = 1.0 - w;
    float outer = 1.0 + w * (0.35 + 0.5 * flow);
    float band = smoothstep(inner, inner + w * 0.6, e) * (1.0 - smoothstep(1.0, outer, e));
    float edgeLine = exp(-abs(e - 0.985) * 40.0 * max(Re, 0.3)) * (0.35 + 0.65 * flow2);
    float flicks = smoothstep(0.62, 0.9, flow2) * (1.0 - smoothstep(1.0, 1.0 + 0.3 / max(Re, 0.3), e)) * step(0.98, e);
    float halo = exp(-max(r0 - Re, 0.0) * 6.0) * step(1.0, e) * 0.12 * saturate(Re * 3.0);
    float3 rim = lerp(neb1, hot, 0.5);
    float tight = 1.0 + close * 1.5;
    float rimOn = saturate(Re * 6.0);
    col += (rim * band * (0.35 + 0.8 * smoothstep(0.35, 0.8, flow)) + hot * edgeLine * 0.55) * tight * rimOn;
    col += rim * flicks * 0.6 * rimOn;
    col += neb1 * halo;

    // 닫힘 끝(0.7~1): 다 조인 빛 매듭 → 안으로 터지는 섬광 + 퍼지는 충격 고리 + 바깥으로 튀는 불꽃 줄기
    float boom = saturate((close - 0.7) / 0.3);
    col += hot * exp(-r0 * r0 * 60.0) * smoothstep(0.35, 0.72, close) * (1.0 - boom) * 2.5;
    if (boom > 0.0)
    {
        float fade = 1.0 - boom;
        col += hot * exp(-r0 * r0 * 25.0) * sin(boom * 3.14159) * 3.0;
        float ringR = boom * 1.3;
        col += lerp(neb1, hot, 0.6) * exp(-abs(r0 - ringR) * 22.0) * fade * 1.4;
        float sector = ang / 6.2831853 * 28.0;
        float h = Hash3(float3(floor(sector), seed, 3.0));
        float across = 1.0 - abs(frac(sector) - 0.5) * 2.0;
        float sparkR = boom * (0.7 + 0.8 * h);
        float spark = step(0.45, h) * smoothstep(0.7, 1.0, across) * exp(-abs(r0 - sparkR) * 14.0) * fade;
        col += hot * spark * 1.6;
    }
    return float4(col, a) * strength;
}

technique Portal
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};

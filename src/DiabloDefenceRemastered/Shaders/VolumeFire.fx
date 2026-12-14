// 입체 불(VolumeFireArt). 파이어 월은 중심선을 따라 이어진 부피(FireWallPS), 메테오 잔불은 개별 불기둥(WallPS).
// 픽셀마다 시선을 따라 위로 흐르는 3D 잡음(NoiseVolume)으로 불 밀도를 쌓는다.
//  색    = 온도(밀도 × 높이 낮을수록 뜨거움) → 흰 노랑 심 · 주황 · 붉은 끝 · 어두운 꼭대기(흑체 근사).
//  합성  = 앞에서 뒤로 쌓아 미리 곱한 알파: 대부분 발광(더함), 조금은 뒤를 가림(불 몸). 빛 곱한 뒤에 그려 스스로 빛나고 블룸이 번진다.
// 가림: 방 메시 깊이(꼭짓점 — 판이 선 높이로 PoisonCloud.fx 와 같은 식), 앞에 선 유닛·벽은 바닥 y 버퍼(FrostNova.fx 와 같은 해독).
// 꼭짓점 색: r = 씨앗, g = 솟음(처음 번질 때 0 → 1), b = 벽 횃불 기울기, a = 세기(꺼질 때).
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

#define STEPS 10
#define FOOT 0.9      // 판 안 발 자리(위 0 · 아래 1)

float4x4 MatrixTransform;
float Time;
float Depth3D, IsoN, IsoH16;
float2 Camera, ViewSize;
float Occlude;
float FootY;          // 이 불기둥의 바닥 y(월드 px) — 이보다 앞(아래)에 선 것은 불 앞에 있다

texture3D NoiseVolume;
sampler3D NoiseSampler : register(s1) = sampler_state
{
    Texture = <NoiseVolume>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Wrap; AddressV = Wrap; AddressW = Wrap;
};

texture GroundTexture;
sampler2D GroundSampler : register(s2) = sampler_state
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
    if (Depth3D > 0.5)
    {
        float ground = position.z * 4096.0;
        float height = (ground - position.y) / 39.1918;
        float dmin = -0.6123724 * (2.0 * IsoN + 2.0) - 3.0;
        float dinv = 1.0 / (0.6123724 * 2.0 + 1.0 - dmin);
        float d = -0.6123724 * (ground - IsoH16) / 16.0 - 0.5 * height;
        d = min(d, -0.6123724 * (position.y - IsoH16) / 16.0 - 0.02);
        position.z = saturate((d - dmin) * dinv);
    }
    o.Position = mul(position, MatrixTransform);
    o.Color = color;
    o.Tex = uv;
    return o;
}

// 흑체 근사: 0 = 꺼짐(검붉음) → 1 = 가장 뜨거움(흰 노랑)
float3 Ramp(float t)
{
    float3 c = lerp(float3(0.35, 0.03, 0.00), float3(1.00, 0.24, 0.02), saturate(t / 0.35));
    c = lerp(c, float3(1.00, 0.55, 0.10), saturate((t - 0.35) / 0.35));
    return lerp(c, float3(1.00, 0.88, 0.55), saturate((t - 0.75) / 0.25));
}


float Age;            // 폭발 나이(0..1 — Burst)

float GroundAt(float2 world)
{
    if (Occlude < 0.5) return -100000.0;
    float4 g = tex2Dlod(GroundSampler, float4((world - Camera) / ViewSize, 0, 0));
    if (g.a < 0.5) return -100000.0;
    return (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
}

bool Hidden(float2 world) { return GroundAt(world) > FootY + 2.0; }

float Noise3(float3 q)
{
    float3 warp = tex3Dlod(NoiseSampler, float4(q * 0.45, 0)).rgb - 0.5;
    q += warp * 0.8;
    return tex3Dlod(NoiseSampler, float4(q * 0.55, 0)).r * 0.55
         + tex3Dlod(NoiseSampler, float4(q * 1.25, 0)).g * 0.30
         + tex3Dlod(NoiseSampler, float4(q * 2.6, 0)).b * 0.15;
}

// ── 메테오 착탄 뒤 남는 개별 불기둥 ──
// 처음엔 기둥 하나를 잡음으로 갈라 혀를 만들었다(밋밋한 커튼). 가닥 WALL_TONGUES 개가 각자 솟았다 잦아든다 —
// 높이·기울기가 시간 잡음이라 박자 없이 불규칙하게 일렁이고 가끔 치솟는다. 위로 가늘어지며 잡음으로 혀가 갈라진다. 온도에 따라 색을 정한다.
// 좌표는 장판 반지름 단위: 가로 X(판 폭 WALL_W), 발 위 높이 Y(판 높이 WALL_H × (0.9~1.1) × FOOT), 깊이 Z.
#define WALL_TONGUES 5
#define WALL_W 3.0
#define WALL_H 4.2

float4 WallPS(VSOut i) : COLOR0
{
    float seed01 = i.Color.r;
    float seed = seed01 * 37.0;
    float rise = max(i.Color.g, 0.02);
    float strength = i.Color.a;
    float X = (i.Tex.x * 2.0 - 1.0) * (WALL_W * 0.5);
    float top = WALL_H * (0.9 + 0.2 * seed01) * FOOT;
    float Y = (FOOT - i.Tex.y) / FOOT * top;
    if (Y < -0.45) return float4(0, 0, 0, 0);
    if (Hidden(i.World)) return float4(0, 0, 0, 0);
    float3 col = float3(0, 0, 0);
    float alpha = 0.0;
    // 가닥 값(깊이와 무관 — 훑기 밖에서 한 번): 높이·자리·기울기를 시간 잡음으로(2026-12-02 사용자 "불규칙하게 일렁이게").
    // 처음엔 가닥마다 정해진 주기로 솟았다 내려앉고 기울기는 사인파라 박자가 느껴졌다 →
    // 높이 = 느린 잡음 + 빠른 떨림 + 가끔 치솟음, 기울기 = 벽 전체 돌풍 + 가닥마다 흔들림(작게), 밑동은 거의 제자리.
    // 기울기·떠돎을 크게 줬더니 가닥이 옆으로 하늘거려 미역처럼 보였다 — 불은 밑동이 버티고 끝이 위로 날름거림(높이 떨림을 빠르게)
    float tH[WALL_TONGUES], tX[WALL_TONGUES], tZ[WALL_TONGUES], tLean[WALL_TONGUES], tR[WALL_TONGUES];
    float gust = (tex3Dlod(NoiseSampler, float4(Time * 0.21, 0.37, seed * 0.05, 0)).b - 0.5) * 1.1;
    [unroll] for (int k = 0; k < WALL_TONGUES; k++)
    {
        float h1 = frac(sin((k + 1) * 12.9898 + seed * 3.17) * 43758.5);
        float h2 = frac(sin((k + 1) * 78.233 + seed * 1.91) * 24634.6);
        float lane = seed * 0.05 + k * 0.37;
        float slow = tex3Dlod(NoiseSampler, float4(Time * (0.45 + 0.2 * h2), h1 * 7.1, lane, 0)).r;
        float fast = tex3Dlod(NoiseSampler, float4(Time * (1.7 + 0.6 * h1) + 3.1, h2 * 5.3, lane + 0.5, 0)).g;
        float flare = smoothstep(0.6, 0.85, slow);
        float pulse = saturate(0.15 + 0.85 * slow + 0.6 * (fast - 0.5) + 0.25 * flare);
        tH[k] = (1.5 + 1.3 * h1) * (0.45 + 0.55 * pulse) * rise;
        float drift = tex3Dlod(NoiseSampler, float4(Time * 0.17 + h1, lane + 0.25, 0.71, 0)).b - 0.5;
        tX[k] = (k - (WALL_TONGUES - 1) * 0.5) / ((WALL_TONGUES - 1) * 0.5) * 0.62 + (h2 - 0.5) * 0.2 + drift * 0.07;
        tZ[k] = (h1 - 0.5) * 0.7;
        tLean[k] = (h2 - 0.5) * 0.15 + gust * 0.15 + (fast - 0.5) * 0.1;
        tR[k] = 0.34 + 0.12 * h2;
    }
    [unroll] for (int s = 0; s < STEPS; s++)
    {
        float Z = 1.1 - (s + 0.5) * (2.2 / STEPS);
        float shape = 0.0;
        float hBest = 0.0;
        [unroll] for (int j = 0; j < WALL_TONGUES; j++)
        {
            float H = tH[j];
            float hh = Y / H;                                     // 0 = 밑동 · 1 = 끝
            float2 axis = float2(tX[j] + tLean[j] * saturate(hh) * H * 0.3, tZ[j]);
            float r = tR[j] * (1.0 - 0.8 * pow(saturate(hh), 1.2));
            float v = (1.0 - length(float2(X, Z) - axis) / max(r, 0.02)) * (1.0 - smoothstep(0.85, 1.12, hh)) * smoothstep(-0.3, 0.1, hh);
            if (v > shape) { shape = v; hBest = saturate(hh); }
        }
        if (shape > 0.0)
        {
            float3 q = float3(X * 1.8, Y * 1.8 - Time * 3.2, Z * 1.8) + float3(seed * 0.13, seed * 0.29, seed * 0.07);
            float n = Noise3(q);
            float v = sqrt(saturate(shape)) * 1.15 - hBest * 0.6 + (n - 0.5) * 1.7;
            // 밑동: 바닥 근처를 잡음으로 흐트러뜨려 사라지게(처음엔 가닥 밑이 일자로 잘려 보였다)
            float dens = smoothstep(0.0, 0.12, v) * smoothstep(-0.35, 0.3, Y + (n - 0.5) * 0.6);
            float hot = 1.0 - 0.7 * hBest;
            float t = saturate(saturate(v * 1.25) * (0.42 + 0.7 * hot));
            col += (1.0 - alpha) * Ramp(t) * dens * (0.17 + 0.15 * hot);
            alpha += (1.0 - alpha) * dens * 0.12;
        }
    }
    return float4(col, alpha * 0.8) * strength;
}

technique Wall { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL WallPS(); } };

// 파이어 월 한 줄 = 두 끝이 둥근 하나의 부피. 지면 좌표는 등각 투영의 세로를 두 배로 펴고 반경으로 나눈다.
float2 WallStart, WallAxis, WallSize; // 시작점(월드 px), 단위 방향, (중심선 길이, 반경 px)

float4 FireWallPS(VSOut i) : COLOR0
{
    float r = WallSize.y;
    float len = WallSize.x;
    float2 p = (i.World - WallStart) * float2(1, 2) / r;
    float2 normal = float2(-WallAxis.y, WallAxis.x);
    float along = dot(p, WallAxis);
    float across = dot(p, normal);
    float rise = max(0.05, i.Color.g);
    float seed = i.Color.r * 9.7;

    // 화면 한 점에서 높이 h를 따라가면 지면 y는 2h만큼 전진한다.
    // 벽·유닛 뒤쪽과 불길 폭 밖은 미리 잘라내 세로로 긴 벽도 같은 횟수로 적분한다.
    float front = GroundAt(i.World);
    float lo = max(0.0, (front - i.World.y - 1.5) / r);
    float hi = 3.22 * rise;
    lo = max(lo, (min(0.0, WallAxis.y * len) - 1.35 - p.y) * 0.5);
    hi = min(hi, (max(0.0, WallAxis.y * len) + 1.35 - p.y) * 0.5);
    if (abs(normal.y) > 0.001)
    {
        float mid = -across * 0.5 / normal.y;
        float halfSpan = 0.68 / abs(normal.y);
        lo = max(lo, mid - halfSpan);
        hi = min(hi, mid + halfSpan);
    }
    if (hi <= lo) return 0;

    float4 fire = 0;
    float stepH = (hi - lo) / 14.0;
    float flow = Time * 0.94 + seed;
    [unroll] for (int k = 0; k < 14; k++)
    {
        float h = hi - (k + 0.5) * stepH;
        float a = along + 2.0 * h * WallAxis.y;
        float b = across + 2.0 * h * normal.y;
        float u = h / rise;
        // 가닥이 같은 바람에 휘면서도 높이와 갈라지는 지점은 길이 전체에서 연속적으로 바뀐다.
        // 벽을 돌려도 불꽃 결은 위로 흐른다. 깊이 방향 주파수는 낮춰 세로 벽의 가로 줄무늬를 줄인다.
        float3 q = float3(p.x * 0.34 + seed, (p.y + 2.0 * h) * 0.135 + Time * 0.067, h * 0.19 - flow);
        float3 eddy = tex3Dlod(NoiseSampler, float4(q, 0)).rgb - 0.5;
        float3 detail = tex3Dlod(NoiseSampler, float4(q * 1.92 + eddy * 0.23, 0)).rgb - 0.5;
        float bend = eddy.r * 0.40 + detail.g * 0.17;
        float end = max(-a, a - len);
        float dist = length(float2(max(0.0, end), b - bend * u));
        float rough = eddy.g * 0.57 + eddy.b * 0.24 + detail.r * 0.50 + detail.b * 0.21;
        float fuel = 1.0 - dist * 1.06 - u * 0.48 + rough * (0.56 + 0.64 * u);
        float density = smoothstep(0.08, 0.48, fuel) * (1.0 - smoothstep(1.5, 3.18, u));
        float opacity = 1.0 - exp2(-density * stepH * 5.2);
        float heat = saturate(0.14 + fuel * 1.23 - u * 0.12 + detail.g * 0.42);
        float3 col = Ramp(heat) * (0.87 + 0.60 * heat);
        fire += (1.0 - fire.a) * float4(col, 1.0) * opacity;
    }
    return fire * i.Color.a;
}

technique FireWall { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL FireWallPS(); } };

// 불정령의 발과 소환 지점을 잇는 불길. 바닥에서 위로 흩어지는 가닥만 남긴다.
float4 SpiritSpan;
texture SpriteTexture;
sampler2D SpiritSampler : register(s0) = sampler_state { Texture = <SpriteTexture>; };

float4 HydraRootPS(VSOut i) : COLOR0
{
    float2 axis = SpiritSpan.zw - SpiritSpan.xy;
    float2 p = i.World - SpiritSpan.xy;
    float3 q = float3(i.World * float2(0.045, 0.061), i.Color.r * 3.0);
    q.y += Time * 1.7;
    float3 n = tex3Dlod(NoiseSampler, float4(q, 0)).rgb;
    p += float2((n.b - 0.5) * 5.0, 1.0 + 7.0 * n.g);
    float t = saturate(dot(p, axis) / max(dot(axis, axis), 0.01));
    clip(SpiritSpan.y + axis.y * t + 2.0 - GroundAt(i.World));
    float2 delta = p - axis * t;
    float width = 8.0 + 4.0 * t + 1.5 * i.Color.g;
    float fire = saturate(1.0 - length(delta * float2(1.0, 1.55)) / width + (n.r - 0.5) * 0.82);
    float a = fire * i.Color.a * (0.39 + t * 0.49);
    return float4(Ramp(fire * fire * 0.64) * a, a * 0.74);
}

// 8방향 원화가 얼굴과 목의 움직임을 결정한다. 밝은 불결만 흐르게 해 눈과 입은 선명하게 둔다.
float4 HydraPS(VSOut i) : COLOR0
{
    if (Hidden(i.World)) return 0;
    float4 sprite = tex2D(SpiritSampler, i.Tex);
    float h = saturate((FootY - i.World.y) / 68.0);
    float3 q = float3(i.World * float2(0.068, 0.044), i.Color.r * 3.0);
    q.y += Time * 2.1;
    float3 n = tex3Dlod(NoiseSampler, float4(q, 0)).rgb;
    float life = smoothstep(0.0, 0.25, i.Color.a * 1.3 - h * 0.75 - n.r * 0.3);
    float glow = smoothstep(0.2, 0.72, h) * i.Color.g;
    float3 color = sprite.rgb * (0.90 + 0.30 * n.g + glow * 0.18);
    color += float3(0.34, 0.14, 0.015) * sprite.r * (n.b * (1.0 - h) + glow);
    return float4(color, sprite.a * 0.92) * life;
}

technique HydraRoot { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL HydraRootPS(); } };
technique Hydra { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL HydraPS(); } };

// 벽 횃불. 심지 하나에서 시작해 위로 갈수록 휘어지는 불길을 등각 시선으로 적분한다.
// 깊이 d가 카메라 쪽으로 1px 가까워지면 화면에서는 0.5px 아래에 맺힌다.
float4 TorchPS(VSOut i) : COLOR0
{
    if (Hidden(i.World)) return 0;
    float x = (i.Tex.x - 0.5) * 24.0;
    float y = (FOOT - i.Tex.y) * 34.0;
    float seed = i.Color.r;
    float lean = i.Color.b * 2.0 - 1.0;
    float flow = Time * (1.12 + 0.38 * seed);
    // 헝겊 양옆에서 따로 올라오는 작은 불길. 한쪽이 먼저 꺼지면서 끝이 갈라진다.
    float2 side = tex3Dlod(NoiseSampler, float4(seed * 3.8, flow * 0.56, 0.71, 0)).rg;
    float4 fire = 0;
    [unroll] for (int s = 0; s < STEPS; s++)
    {
        float d = 6.0 - (s + 0.5) * (12.0 / STEPS);
        float h = y + 0.5 * d;
        float u = saturate(h / 26.0);
        // 큰 소용돌이로 중심선을 굽히고, 더 빠른 작은 소용돌이로 끝을 갈라 준다.
        float3 q = float3(x * 0.027 + seed, d * 0.029 + seed * 3.1, h * 0.022 - flow);
        float3 swirl = tex3Dlod(NoiseSampler, float4(q, 0)).rgb - 0.5;
        float2 axis = float2(lean * 5.4 * u, 0) + swirl.rg * (0.85 + u * 10.0);
        float2 local = float2(x, d) - axis;
        float width = (3.6 + 1.5 * smoothstep(-1.0, 4.0, h)) * (1.0 - 0.91 * u);
        float radial = length(local) / width;
        float curl = swirl.g + swirl.b + 0.75 * (tex3Dlod(NoiseSampler, float4(q * 1.8, 0)).g - 0.5);
        float tip = local.x < 0 ? side.x : side.y;
        float branch = length(float2(abs(local.x) - 1.6 - 5.3 * u, local.y + swirl.r * 3.0));
        float fringe = 1.0 - branch / (2.7 - 1.6 * u) - smoothstep(0.1, 0.2 + 0.64 * tip, u);
        float density = max(1.0 - radial, fringe) + curl * (0.33 + 1.12 * u);
        density *= smoothstep(-2.0, 1.8, h) * (1.0 - smoothstep(14.0, 27.0, h - swirl.r * 10.0));
        float alpha = smoothstep(0.08, 0.75, density) * 0.49;
        float heat = saturate(1.12 - 0.92 * u - 0.59 * min(radial, 1.0) + 0.52 * curl);
        float3 tint = lerp(float3(0.88, 0.097, 0.012), float3(1.0, 0.48, 0.046), smoothstep(0.0, 0.59, heat));
        tint = lerp(tint, float3(1.0, 0.94, 0.61), smoothstep(0.65, 1.0, heat));
        fire += (1.0 - fire.a) * float4(tint * (1.02 + 0.31 * heat), 1.0) * alpha;
    }
    return fire;
}

technique Torch { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL TorchPS(); } };

// 심지에 붙은 불꽃. 아래쪽은 둥글게 부풀고 위로 갈수록 바람을 따라 가늘어진다.
float4 CandlePS(VSOut i) : COLOR0
{
    if (Hidden(i.World)) return 0;
    float x = (i.Tex.x - 0.5) * 9.0;
    float y = (FOOT - i.Tex.y) * 17.0;
    float lean = i.Color.b * 2.0 - 1.0;
    float4 fire = 0;
    [unroll] for (int s = 0; s < 6; s++)
    {
        float d = 2.5 - s;
        float h = y + 0.5 * d;
        float u = saturate(h / 13.0);
        float radius = (0.85 + 1.32 * smoothstep(-0.5, 3.2, h)) * (1.0 - 0.94 * u);
        float r = length(float2(x - 2.25 * lean * u * u, d));
        float a = (1.0 - smoothstep(radius - 0.48, radius + 0.36, r))
            * smoothstep(-0.8, 1.4, h) * (1.0 - smoothstep(0.82, 1.0, u));
        float heat = saturate(1.32 - 0.87 * u - 0.46 * r);
        float3 col = lerp(float3(1, 0.23, 0.02), float3(1.5, 1.23, 0.67), heat);
        col = lerp(float3(0.35, 0.35, 0.9), col, smoothstep(0.0, 1.6, h));
        fire += (1.0 - fire.a) * float4(col, 1.0) * a * 0.73;
    }
    return fire * i.Color.a;
}

technique Candle { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL CandlePS(); } };

// 화로의 둥근 숯층에서 여러 갈래 불이 피어오른다. 잔 안쪽의 불씨는 고정하고 끝에서만 소용돌이를 키운다.
float4 BrazierPS(VSOut i) : COLOR0
{
    if (Hidden(i.World)) return 0;
    float x = (i.Tex.x - 0.5) * 42.0;
    float y = (FOOT - i.Tex.y) * 49.0;
    float seed = i.Color.r;
    float lean = i.Color.b * 2.0 - 1.0;
    float flow = Time * (0.91 + 0.24 * seed);
    float4 fire = 0;
    [unroll] for (int s = 0; s < STEPS; s++)
    {
        float d = 13.5 - s * 3.0;
        float h = y + d * 0.5;
        float u = saturate(h / 38.0);
        float3 q = float3(x * 0.024 + seed, d * 0.027 + seed * 2.7, h * 0.019 - flow);
        float3 curl = tex3Dlod(NoiseSampler, float4(q, 0)).rgb - 0.5;
        float detail = tex3Dlod(NoiseSampler, float4(q * 2.1 + curl * 0.14, 0)).r - 0.5;
        float2 p = float2(x - lean * 6.0 * u, d) - curl.xy * (1.2 + 11.0 * u);
        float r = length(p);
        float body = 1.0 - r / (12.6 - 9.6 * u) - 0.72 * u;
        float side = 1.0 - length(float2(abs(p.x) - 7.3, p.y + 2.0)) / 5.2 - 1.64 * u;
        float fuel = max(body, side) + (curl.z + detail * 0.65) * (0.53 + 1.65 * u);
        float a = smoothstep(0.04, 0.63, fuel) * smoothstep(-1.0, 2.0, h) * (1.0 - smoothstep(0.54, 1.0, u));
        float heat = saturate(0.34 + 0.92 * fuel - 0.42 * u);
        fire += (1.0 - fire.a) * float4(Ramp(heat) * (1.0 + 0.54 * heat), 1.0) * a * 0.64;
    }
    return fire;
}

technique Brazier { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL BrazierPS(); } };

// 불 주문 시전. 발 주변의 빈 고리를 앞에서 뒤로 훑는다. 시선 쪽은 낮게 열어 발과 옷자락이 보이게 한다.
float4 CastPS(VSOut i) : COLOR0
{
    float ground = GroundAt(i.World);
    float x = (i.Tex.x - 0.5) * 64.0;
    float y = FootY - i.World.y;
    float rise = i.Color.g;
    float seed = i.Color.r * 7.1;
    float radius = 16.0 + 5.0 * rise;
    float4 fire = 0;
    [loop] for (int s = 0; s < 20; s++)
    {
        float d = 27.0 - (s + 0.5) * 2.7;
        float h = y + d * 0.5;
        if (h < -0.8 || ground > FootY + d * 0.5 + 0.2) continue;
        float radial = length(float2(x, d)) - radius;
        if (abs(radial) > 8.0) continue;
        float side = smoothstep(0.0, 17.0, abs(x));
        float u = h / (1.5 + rise * (4.0 + 14.0 * side));
        float3 q = float3(x * 0.026 + seed, d * 0.021, h * 0.019 - Time * 1.05);
        float3 swirl = tex3Dlod(NoiseSampler, float4(q, 0)).rgb - 0.5;
        float detail = tex3Dlod(NoiseSampler, float4(q * 1.8 + swirl * 0.23, 0)).g - 0.5;
        float edge = abs(radial + swirl.r * (2.5 + 7.0 * u) + detail * 1.6);
        float density = 0.97 - edge * 0.29 - u + (swirl.g + swirl.b * 0.35 + detail * 0.55) * (0.72 + 0.65 * u);
        float a = smoothstep(0.02, 0.85, density) * smoothstep(-0.8, 1.4, h) * (1.0 - smoothstep(0.55, 1.15, u));
        a *= 0.12 + 0.42 * side;
        float heat = saturate(0.65 * density + 0.36 - 0.44 * u);
        fire += (1.0 - fire.a) * float4(Ramp(heat), 1.0) * a;
    }
    return float4(fire.rgb * 0.92, fire.a * 0.64) * i.Color.a;
}

technique Cast { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL CastPS(); } };

// 구체와 착탄 자국의 같은 암질. 큰 판 사이로 흐르는 용암과 가는 균열은 서로 다른 크기의 잡음으로 만든다.
float3 Magma(float3 p, float heat, float light)
{
    float3 warp = tex3Dlod(NoiseSampler, float4(p * 0.41, 0)).rgb - 0.5;
    float3 q = p + warp * 0.27;
    float3 n = tex3Dlod(NoiseSampler, float4(q, 0)).rgb;
    float3 grain = tex3Dlod(NoiseSampler, float4(q * 2.17, 0)).rgb;
    float fissure = abs(n.r - 0.50 + (n.g - 0.5) * 0.26 + (grain.g - 0.5) * 0.12);
    float fine = abs(n.g - 0.5 + (grain.r - 0.5) * 0.35);
    float width = heat * (0.16 + 0.25 * warp.z + 0.08 * (n.b - 0.5)) - (1.0 - heat) * 0.14;
    float gap = min(fissure - width, fine * 1.7 + 0.06 - width * 0.65);
    float molten = 1.0 - smoothstep(-0.028, 0.024, gap);
    float t = saturate(heat * (0.54 + 0.46 * grain.r - gap * 2.45) - 0.21);
    float3 rock = float3(0.135, 0.107, 0.10) * (0.25 + n.b * 1.8 + grain.g * 0.6) * light;
    rock += float3(0.54, 0.054, 0.008) * heat * exp(-max(gap, 0.0) * 18.0);
    return lerp(rock, Ramp(t) * (0.68 + 1.2 * t), molten);
}

// 접힌 화염의 그늘은 짙은 적갈색, 열이 비치는 얇은 경계는 황금색으로 남긴다.
// 밀도와 밝기를 분리해 어두운 앞쪽 불꽃이 뒤의 발광을 가릴 수 있게 한다.
float3 FlameFold(float heat, float fold)
{
    float edge = saturate(1.0 - abs(fold - 0.055) * 9.0);
    float lit = smoothstep(-0.17, 0.14, fold);
    float t = saturate(heat * (0.40 + lit * 0.88) + edge * 0.44);
    float3 c = lerp(float3(0.064, 0.023, 0.012), float3(0.54, 0.095, 0.012), smoothstep(0.06, 0.34, t));
    c = lerp(c, float3(1.22, 0.41, 0.052), smoothstep(0.31, 0.63, t));
    return lerp(c, float3(1.94, 1.38, 0.57), smoothstep(0.60, 1.0, t));
}

// 파이어 볼. 진행축을 따라 흘러가는 난류가 뜨거운 심을 감싸고 뒤로 풀린다.
// G는 실제 이동 거리로 제한한 꼬리 길이. 시전자의 등 뒤에서 불이 생기지 않는다.
float4 FireballPS(VSOut i) : COLOR0
{
    if (Hidden(i.World)) return 0;
    float x = i.Tex.x * 6.0 - 1.3;
    float y = (i.Tex.y - 0.5) * 2.6;
    float travel = i.Color.g * 4.7;
    float tail = saturate(x / 4.7);
    float mask = 1.0 - smoothstep(travel, travel + 0.45, x);
    if (mask <= 0.0 && x > 0.76) return 0;
    float seed = i.Color.r * 21.0;
    float spin = x * 2.5 - Time * 10.0 + seed;
    float2 curl = float2(cos(spin), sin(spin));
    float4 fire = 0;
    [unroll] for (int s = 0; s < STEPS; s++)
    {
        float z = 1.12 - (s + 0.5) * (2.24 / STEPS);
        float2 yz = float2(y, z);
        float3 uvw = float3(x * 0.28 - Time * 2.1, yz * 0.68 + seed);
        float3 flow = tex3Dlod(NoiseSampler, float4(uvw, 0)).rgb - 0.5;
        float3 grain = tex3Dlod(NoiseSampler, float4(uvw * 1.78 + flow * 0.24, 0)).rgb - 0.5;
        float2 q = yz + flow.xy * (0.26 + tail * 0.78);
        float head = 0.82 - length(float3(x, q));
        float shaft = 0.65 - length(q) - 0.67 * tail;
        float strand = 0.17 - length(q - curl * (0.62 + flow.z * 0.32)) - 0.24 * tail;
        float wake = max(shaft, strand) - max(0.0, -x) * 1.6;
        float density = max(head, wake) + flow.b * 0.33 + grain.g * 0.34;
        float t = saturate(0.39 + density * 1.20 - tail * 0.24);
        float fold = flow.r * 0.85 + grain.r * 0.38 + flow.b * 0.22 + density * 0.38 - 0.09;
        float a = smoothstep(-0.085, 0.14, density) * (0.82 - tail * 0.34);
        fire += (1.0 - fire.a) * float4(FlameFold(t, fold), 1.0) * a;
    }
    // 회전하는 돌 표면은 시선과 구의 교점에서 읽는다. 불꽃은 테두리와 뒤쪽에만 남긴다.
    float2 xy = float2(x, y);
    float radius = 0.67;
    float r = length(xy) / radius;
    if (r < 1.12)
    {
        float3 normal = float3(xy / radius, sqrt(saturate(1.0 - r*r)));
        float phase = Time * 5.6 + seed;
        float2 rot = float2(cos(phase), sin(phase));
        float3 surface = float3(dot(normal.xz, rot), normal.y, dot(normal.xz, float2(-rot.y,rot.x)));
        float rough = tex3Dlod(NoiseSampler, float4(surface * 0.43 + seed, 0)).g - 0.5;
        float edge = r + rough * 0.12;
        float3 stone = Magma(surface * 0.58 + seed, 0.98, 0.30 + normal.z * 0.9);
        stone *= 0.80 + 0.42 * normal.z;
        stone += float3(1.45, 0.34, 0.03) * smoothstep(0.79, 1.04, edge);
        fire = lerp(float4(stone, 1.0), fire, smoothstep(0.95, 1.04, edge));
    }
    fire.rgb += float3(0.19, 0.050, 0.007) * exp(-abs(r - 1.0) * 4.6);
    return fire * i.Color.a * max(mask, 1.0 - smoothstep(0.90, 1.10, r))
         * (1.0 - smoothstep(0.78, 1.0, tail)) * (1.0 - smoothstep(1.04, 1.3, abs(y)));
}

// 히드라의 작은 화염탄.
#define BALL_TONGUES 8
#define BALL_CORE 0.42

float4 BallPS(VSOut i) : COLOR0
{
    float seed = i.Color.r * 37.0;
    float strength = i.Color.a;
    if (Hidden(i.World)) return float4(0, 0, 0, 0);
    float X = i.Tex.x * 4.2 - 1.3;
    float Y = (i.Tex.y - 0.5) * 2.6;
    float3 col = float3(0, 0, 0);
    float alpha = 0.0;
    float spin = Time * 2.6 + seed;
    [unroll] for (int s = 0; s < STEPS; s++)
    {
        float Z = 1.3 - (s + 0.5) * (2.6 / STEPS);
        float3 P = float3(X, Y, Z);
        float shape = 1.0 - length(P) / BALL_CORE;   // 심
        float sBest = 0.0;
        for (int k = 0; k < BALL_TONGUES; k++)
        {
            float h1 = frac(sin((k + 1) * 12.9898 + seed * 3.17) * 43758.5);
            float h2 = frac(sin((k + 1) * 78.233 + seed * 1.91) * 24634.6);
            float phi = (k + 0.6 * h1) / BALL_TONGUES * 6.2831853 + spin * (0.6 + 0.5 * h2);
            float theta = k == 0 ? 0.0 : 0.45 + 0.75 * h2;   // 0번 = 곧장 뒤로 긴 꼬리
            float3 d = float3(cos(theta), sin(theta) * cos(phi), sin(theta) * sin(phi));
            d = normalize(d + float3(0.7, 0, 0));          // 진행에 끌려 뒤로 휨
            float c = frac(Time / (0.28 + 0.22 * h1) + h2);
            float pulse = c < 0.25 ? smoothstep(0.0, 1.0, c / 0.25) : 1.0 - 0.55 * smoothstep(0.0, 1.0, (c - 0.25) / 0.75);
            float L = lerp(2.3, 1.0, saturate(theta / 1.2)) * (0.6 + 0.4 * pulse);
            float3 base = d * BALL_CORE * 0.7;
            float3 rel = P - base;
            float sp = dot(rel, d) / L;                     // 0 = 밑동 · 1 = 끝
            if (sp < -0.15 || sp > 1.12) continue;
            float r = (0.3 + 0.1 * h1) * (1.0 - 0.85 * pow(saturate(sp), 1.1));
            float v = (1.0 - length(rel - d * sp * L) / max(r, 0.02)) * (1.0 - smoothstep(0.85, 1.12, sp));
            if (v > shape) { shape = v; sBest = saturate(sp); }
        }
        if (shape > 0.0)
        {
            float3 q = float3(X * 1.6 - Time * 5.0, Y * 1.6, Z * 1.6) + float3(seed * 0.13, seed * 0.29, seed * 0.07);
            float n = Noise3(q);
            float v = sqrt(saturate(shape)) * 1.15 - sBest * 0.6 + (n - 0.5) * 1.7;
            float dens = smoothstep(0.0, 0.12, v);
            float hot = 1.0 - 0.75 * sBest;
            float t = saturate(saturate(v * 1.25) * (0.45 + 0.75 * hot));
            col += (1.0 - alpha) * Ramp(t) * dens * (0.18 + 0.16 * hot);
            alpha += (1.0 - alpha) * dens * 0.1;
        }
    }
    // 빛나는 심·빛무리(더하기 — 블룸이 번짐)
    float r2 = X * X + Y * Y;
    col += float3(1.0, 0.92, 0.7) * exp(-r2 / (0.22 * 0.22)) * 1.1;
    col += float3(1.0, 0.6, 0.25) * exp(-r2 * 2.2) * 0.35;
    return float4(col, alpha * 0.7) * strength;
}

float2 HeroFoot;
bool OnHero(float2 world, float groundY)
{
    return abs(groundY - HeroFoot.y) < 0.1 && abs(world.x - HeroFoot.x) < 38.0;
}

// 착탄 지점에서 뿜어져 나온 용암의 막이 바깥쪽으로 접히며 주저앉는다.
// 셰이더와 광원이 같은 높이·퍼짐을 쓰도록 VolumeFireArt에서 계산해 넘긴다.
float2 Eruption;     // x = 퍼짐 반경, y = 분출 높이
float4 BurstPS(VSOut i) : COLOR0
{
    float groundY = GroundAt(i.World);
    if (groundY > FootY + 2.0) return 0;
    float a = saturate(Age);
    float seed = i.Color.r * 13.0;
    float2 screen = i.Tex * float2(4.8, 3.4) - float2(2.4, 2.45);
    float4 fire = 0;
    float cool = smoothstep(0.15, 0.96, a);
    float rise = Eruption.y;
    // 바닥과 만나는 곳에서 적분을 끝낸다. 고정 간격으로 자르면 바닥에 수평 단차가 생긴다.
    float floorY = screen.y * 2.0;
    float front = min(Eruption.x * 1.48, floorY + 1.73205 * rise * 1.64);
    float back = max(-Eruption.x * 1.48, floorY);
    float span = max(0.0, front - back);
    [unroll] for (int s = 0; s < STEPS; s++)
    {
        float y = front - (s + 0.5) * span / STEPS;
        float3 p = float3(screen.x, y, (y - floorY) * 0.57735);
        float d = length(p.xy);
        float h = p.z / rise;
        float r = d / Eruption.x;
        float3 q = float3(p.xy / (0.54 + Eruption.x), p.z * 0.35 - a * 1.5) + seed;
        float3 flow = tex3Dlod(NoiseSampler, float4(q, 0)).rgb - 0.5;
        float3 chip = tex3Dlod(NoiseSampler, float4(q * 1.53 + flow * 0.24, 0)).rgb - 0.5;
        // 중심부는 빠르게 무너지고, 가장자리는 굵은 용암 줄기로 갈라져 떨어진다.
        float column = 0.78 - r * 1.12 - h * 0.69 - a * 1.46;
        float lip = 0.21 - abs(r - 0.51 - h * 0.55) - h * 0.37;
        float shape = max(column, lip) + flow.r * 0.67 + chip.g * 0.34 - cool * 0.24;
        float density = smoothstep(-0.042, 0.115, shape) * saturate(span * 0.48);
        float t = saturate(0.58 + 0.70 * shape - 0.63 * cool + 0.18 * chip.r);
        float fold = flow.g + chip.r * 0.49 + shape * 0.42 - cool * 0.32;
        float3 col = FlameFold(t, fold);
        fire += (1.0 - fire.a) * float4(col, 1.0) * density * 0.81;
    }
    float2 hot = screen + float2(0.0, 0.62);
    fire.rgb += float3(2.6, 1.64, 0.63) * exp(-dot(hot, hot) * 2.6 - a * 20.0);
    float fade = 1.0 - smoothstep(0.55, 1.0, a);
    float edge = 1.0 - smoothstep(0.84, 1.0, max(abs(screen.x / 2.4), abs((screen.y + 0.75) / 1.7)));
    return fire * (fade * edge * (OnHero(i.World, groundY) ? 0.15 : 1.0));
}

// 고속으로 튀는 용암은 속도 방향으로 늘어나고 꼬리 끝에서 검게 식는다.
float4 SpatterPS(VSOut i) : COLOR0
{
    float groundY = GroundAt(i.World);
    if (groundY > FootY + 2.0 || OnHero(i.World, groundY)) return 0;
    float2 p = i.Tex * 2.0 - 1.0;
    float t = i.Color.g;
    float3 n = tex3Dlod(NoiseSampler, float4(p * 0.35, i.Color.r * 9.0 + t * 0.27, 0)).rgb;
    p.y += (n.r - 0.5) * 0.38;
    float d = length(float2(p.x, p.y * (1.38 - 0.68 * p.x))) + (n.g - 0.5) * 0.28;
    float heat = saturate(1.10 - 0.48 * d + 0.44 * (n.b - 0.5) - t * 0.62);
    float3 col = FlameFold(heat, n.r - 0.42 + p.y * 0.28);
    return float4(col, 1.0) * (1.0 - smoothstep(0.69, 1.0, d)) * i.Color.a;
}

// 불타는 해골은 가슴에서, 불비(G=0)는 화살촉이 닿는 바닥에서 시작한다.
// 등각 시선(고도 30도)을 따라 앞에서 뒤로 밀도를 쌓는다. 한 단위는 자폭 반경.
float4 DetonationPS(VSOut i) : COLOR0
{
    float groundY = GroundAt(i.World);
    if (groundY > FootY + 2.0) return 0;
    // 바로 옆에서 터져도 주인공의 자세를 읽을 수 있게 몸에 겹친 화염만 줄인다.
    float cover = OnHero(i.World, groundY) ? 0.32 : 1.0;
    float a = saturate(Age);
    float2 screen = i.Tex * float2(2.6, 2.5) - float2(1.3, 1.85);
    float seed = i.Color.r * 17.0;
    bool rain = i.Color.g < 0.5;
    float expand = 1.0 - pow(1.0 - saturate(a * 2.6), 3.0);
    float radius = 0.17 + 0.50 * expand + 0.12 * a;
    float height = rain ? 0.06 + 0.22 * expand + 0.43 * a : 0.46 + 0.48 * a;
    float flatten = rain ? 1.85 - smoothstep(0.02, 0.55, a) : 1.12 - 0.21 * a;
    float cool = smoothstep(0.12, 0.88, a);
    float4 cloud = 0;
    [unroll] for (int s = 0; s < STEPS; ++s)
    {
        float z = 1.2 - (s + 0.5) * (2.4 / STEPS);
        float3 q = float3(screen.x, screen.y * 0.5 + z * 0.8660254, z * 0.5 - screen.y * 0.8660254);
        if (q.z < 0.0) continue;
        float3 d = q - float3(0, 0, height);
        d.z *= flatten;
        float r = length(d) / radius;
        if (r > 1.28) continue;
        // 잡음도 폭발 중심에서 바깥으로 팽창한다. 상승류가 외곽을 찢어 불꽃 사이로 연기가 보인다.
        float3 uvw = d * (1.65 / radius) + float3(seed, seed * 0.37, -a * 1.9);
        float n = Noise3(uvw);
        float billow = tex3Dlod(NoiseSampler, float4(uvw * 0.075, 0)).b - 0.5;
        float density = (1.0 - r) + (n - 0.53) * 1.55 + billow * 0.5;
        float opacity = smoothstep(0.0, 0.38, density) * (0.55 - 0.21 * cool);
        float heat = 1.07 - 0.79 * r + 1.5 * (n - 0.5) + billow * 0.55 - cool * 1.2;
        float3 smoke = float3(0.16, 0.114, 0.094) * (0.3 + n + 0.24 * q.z);
        float3 color = lerp(smoke, Ramp(saturate(heat)) * 1.32, smoothstep(-0.12, 0.19, heat));
        cloud += (1.0 - cloud.a) * float4(color, 1.0) * opacity;
    }
    // 바닥을 따라 번지는 낮은 화염. 외곽은 피해 범위에서 식는다.
    float2 floorPos = screen * float2(1, 2);
    float wave = 1.0 - pow(1.0 - saturate(a * 2.0), 2.0);
    float edge = Noise3(float3(floorPos * 2.4, seed + a));
    float ring = saturate(1.0 - abs(length(floorPos) - wave + (edge - 0.5) * 0.17) * 8.0);
    ring *= (1.0 - smoothstep(0.24, 0.55, a)) * edge;
    cloud.rgb += float3(1.0, 0.32, 0.045) * ring * (1.0 - cloud.a);
    if (rain)
    {
        // 화살촉이 박히는 순간의 섬광과 돌바닥을 따라 갈라지는 짧은 불길.
        float flash = exp(-dot(screen,screen) * 21.0 - a * 14.0);
        float r = length(floorPos);
        float sparks = Noise3(float3(floorPos / max(0.1, r) * 0.62, seed));
        float reach = expand * (0.42 + 0.65 * sparks) + (edge - 0.5) * 0.23;
        float jets = smoothstep(0.42, 0.72, sparks) * saturate(1.0 - abs(r - reach) * 6.5);
        cloud.rgb += float3(1.5, 0.84, 0.24) * flash + float3(0.98, 0.39, 0.06) * jets * (1.0 - smoothstep(0.14, 0.48, a));
    }
    return cloud * cover * (1.0 - smoothstep(0.57, 1.0, a));
}

technique Detonation { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL DetonationPS(); } };

// 등각 바닥 위로 불규칙하게 퍼진 용암. 흘러나올 때만 좌표를 늘리고, 굳은 암반은 움직이지 않는다.
float4 LavaPS(VSOut i) : COLOR0
{
    if (GroundAt(i.World) > i.World.y + 2.0) return 0;
    float a = i.Color.g;
    float seed = i.Color.r * 13.0;
    float spread = 1.0 - pow(1.0 - saturate(a / 0.19), 3.0);
    float2 p = (i.Tex - 0.5) * 4.8;
    float3 n = tex3Dlod(NoiseSampler, float4(p * 0.29, seed, 0)).rgb - 0.5;
    float2 q = p / (0.54 + spread * 0.65) + n.rg * 0.55;
    float3 detail = tex3Dlod(NoiseSampler, float4(q * 0.46, seed + 0.37, 0)).rgb - 0.5;
    float d = length(q);
    float rim = 0.92 - d + n.b * 0.48 + detail.r * 0.76 + detail.g * 0.22;
    float cool = smoothstep(0.065, 0.80, a);
    float heat = saturate(1.12 - cool * 1.12 - d * 0.26 + n.b * 0.40);
    float3 col = Magma(float3(q * 0.93, seed), heat, 0.89);
    float glow = smoothstep(-0.08, 0.1, rim) * (1.0 - smoothstep(0.50, 0.95, a));
    float charred = smoothstep(-0.42, 0.14, rim) * 0.67;
    float alpha = max(charred, glow) * smoothstep(0.0, 0.055, a) * (1.0 - smoothstep(0.46, 1.0, a));
    return float4(lerp(float3(0.039,0.026,0.021), col, glow) * alpha, alpha);
}

// ── 열 아지랑이(2026-12-02 사용자 "파이어월 주변도 열기에 의한 왜곡") ──
// 불기둥을 다 그린 뒤 뜬 화면 사본(SceneTexture)을, 불기둥보다 조금 넓고 위로 높은 판 안에서 위로 흐르는 3D 잡음만큼 어긋나게 비춘다.
// 판 좌표: Tex.x 0..1 = 가로(가운데 0.5), Tex.y 0 = 꼭대기 · 1 = 발 아래 조금. 세기 = 가로 가장자리·꼭대기로 갈수록 0, 발 근처에서 가장 셈.
// 앞에 선 유닛·벽(바닥 y 버퍼가 발보다 앞)은 일렁이지 않게 원래 그대로. 꼭짓점 색: r = 씨앗, g × a = 세기. 파이어볼 터진 자리 불 둘레에도 같은 판.
texture SceneTexture;
sampler2D SceneSampler : register(s3) = sampler_state
{
    Texture = <SceneTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
#define HAZE_PX 4.0   // 가장 크게 어긋나는 거리(월드 px)

float4 HazePS(VSOut i) : COLOR0
{
    float seed = i.Color.r * 37.0;
    float strength = i.Color.g * i.Color.a;
    float2 uv = (i.World - Camera) / ViewSize;
    if (Hidden(i.World)) return float4(0, 0, 0, 0);
    float x = i.Tex.x * 2.0 - 1.0;
    float mask = (1.0 - smoothstep(0.45, 1.0, abs(x))) * smoothstep(0.0, 0.55, i.Tex.y) * (1.0 - smoothstep(0.9, 1.0, i.Tex.y));
    if (mask * strength <= 0.003) return float4(0, 0, 0, 0);
    // 결: 굵은 겹(R — 격자 4)만, 두 자리에서 — 잘게(0.04·G·B 겹) 하면 크게 어긋날 때 자글자글했다
    float3 q = float3(i.World.x * 0.022, i.World.y * 0.022 + Time * 0.9, Time * 0.2 + seed * 0.1);
    float nx = tex3Dlod(NoiseSampler, float4(q, 0)).r - 0.5;
    float ny = tex3Dlod(NoiseSampler, float4(q + float3(0.37, 0.61, 0.13), 0)).r - 0.5;
    float2 off = float2(nx, ny * 0.7) * 2.0 * HAZE_PX * mask * strength / ViewSize;
    float3 c = tex2Dlod(SceneSampler, float4(uv + off, 0, 0)).rgb;
    float a = saturate(mask * strength * 1.5);
    return float4(c * a, a);
}

technique Haze { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL HazePS(); } };
technique Lava { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL LavaPS(); } };
technique Fireball { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL FireballPS(); } };
technique Spatter { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL SpatterPS(); } };
technique Ball { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL BallPS(); } };
technique Burst { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL BurstPS(); } };

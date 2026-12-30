// 입체 불(VolumeFireArt). 파이어 월은 중심선을 따라 이어진 부피(FireWallPS)로 그린다.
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

// 파이어 월과 횃불·화로·촛불의 불색. 돌바닥의 색조에 맞춰 형광빛 주황을 피하고 녹슨 적갈색에서 호박색, 옅은 금빛으로 넘어간다.
float3 Blaze(float t)
{
    float3 c = lerp(float3(0.17, 0.028, 0.010), float3(0.44, 0.070, 0.018), smoothstep(0.02, 0.26, t));
    c = lerp(c, float3(0.86, 0.27, 0.052), smoothstep(0.22, 0.46, t));
    c = lerp(c, float3(1.16, 0.60, 0.17), smoothstep(0.42, 0.68, t));
    return lerp(c, float3(1.52, 1.18, 0.60), smoothstep(0.66, 0.98, t));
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
        // 검붉은 불길은 밝은 불길과 같은 부피 안에서 따로 흐르며 뒤의 밝은 불을 가린다. 밑동에는 거의 없고 위로 갈수록 는다.
        // 세로 벽은 불길 윗면이 길게 겹쳐 보여 얼룩지므로 덜 넣는다. 윤곽(fuel·density)은 건드리지 않는다.
        // 가로로 갈 때 잡음의 깊이도 함께 옮겨 긴 벽에서 같은 무늬가 되풀이되지 않게 한다.
        float3 s = float3(p.x * 0.74 + detail.g * 0.30 + eddy.b * 0.22, q.y * 1.7 + p.x * 0.29, q.z * 1.75 + detail.r * 0.16);
        float3 soot = tex3Dlod(NoiseSampler, float4(s, 0)).rgb - 0.5;
        float dark = smoothstep(0.10, 0.44, soot.r * 1.05 + soot.g * 0.46 - detail.r * 0.34) * smoothstep(0.15, 0.85, u) * (0.58 + 0.42 * abs(normal.y));
        float opacity = 1.0 - exp2(-density * stepH * (5.2 + 6.0 * density));
        float heat = saturate(0.46 + fuel * 0.56 - u * 0.12 + detail.g * 0.52 + soot.b * 0.26 - dark * 0.50);
        float3 col = Blaze(heat);
        fire += (1.0 - fire.a) * float4(col, 1.0) * opacity;
    }
    return fire * i.Color.a;
}

technique FireWall { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL FireWallPS(); } };

// 몸을 알아볼 자리의 불과 연기를 걷는다(Clearing.cs 와 같은 식). xy = 가운데(월드 px), zw = 반지름의 역수. 앞은 주인공의 머리와 어깨, 뒤는 쓰러진 보스.
float4 ClearHero, ClearFallen;
float2 ClearAmount;
float Clear(float2 world)
{
    float4 d = (world.xyxy - float4(ClearHero.xy, ClearFallen.xy)) * float4(ClearHero.zw, ClearFallen.zw);
    d.xy = 1.0 - ClearAmount * (1.0 - smoothstep(0.375, 1.0, sqrt(float2(dot(d.xy, d.xy), dot(d.zw, d.zw)))));
    return d.x * d.y;
}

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
    color *= lerp(1.0, Clear(i.World), 0.6);   // 불정령은 비치지 않고 밝기만 물러선다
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
        // 파이어 월처럼 위쪽에만 검붉은 불길이 따로 흐르며 뒤의 밝은 불을 가린다. 윤곽(density)은 건드리지 않는다.
        float3 soot = tex3Dlod(NoiseSampler, float4(q * float3(2.6, 2.0, 1.9) + float3(swirl.b * 0.24, 0.37, swirl.r * 0.14), 0)).rgb - 0.5;
        float dark = smoothstep(0.08, 0.42, soot.r * 1.05 + soot.g * 0.46) * smoothstep(0.12, 0.52, u);
        float alpha = smoothstep(0.08, 0.75, density) * (0.46 + 0.20 * saturate(density));
        float heat = saturate(1.08 - 0.80 * u - 0.50 * min(radial, 1.0) + 0.46 * curl + 0.36 * soot.b - 0.32 * dark);
        fire += (1.0 - fire.a) * float4(Blaze(heat), 1.0) * alpha;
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
        float3 col = lerp(float3(0.35, 0.35, 0.9), Blaze(0.30 + 0.80 * heat), smoothstep(0.0, 1.6, h));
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
        // 파이어 월처럼 위쪽에만 검붉은 불길이 따로 흐르며 뒤의 밝은 불을 가린다.
        float3 soot = tex3Dlod(NoiseSampler, float4(q * float3(2.2, 1.8, 1.7) + float3(curl.b * 0.24, 0.37, curl.r * 0.14), 0)).rgb - 0.5;
        float dark = smoothstep(0.06, 0.40, soot.r * 1.05 + soot.g * 0.46 - detail * 0.30) * smoothstep(0.08, 0.50, u);
        float a = smoothstep(0.04, 0.63, fuel) * smoothstep(-1.0, 2.0, h) * (1.0 - smoothstep(0.54, 1.0, u));
        float heat = saturate(0.45 + 0.52 * fuel - 0.36 * u + 0.66 * detail + 0.40 * soot.b - 0.40 * dark);
        // 플레이 중 제사장 화로와 숲 쉼터 모닥불은 G=0. 숯 위 연료가 진한 갈래는 안쪽부터 희게 빛난다.
        float core = (1 - i.Color.g) * smoothstep(0.32,0.86,fuel + detail*0.36 - u*0.72);
        float3 glow = Blaze(heat) + float3(0.44,0.84,1.08)*core;
        fire += (1.0 - fire.a) * float4(glow, 1.0) * a * 0.68;
    }
    return fire;
}

technique Brazier { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL BrazierPS(); } };

// 불 주문 시전. 파이어 월의 불길 한 줄을 발 둘레로 둥글게 말아 세운다. 지면 좌표를 펴는 식과 불길 결·검붉은 불길·색은 FireWallPS 와 같다.
// 등 뒤가 가장 높고 앞은 낮게 열어 발과 옷자락이 보인다. 꺼질 때는 흐려지기 전에 불감(fuel)이 줄어 가닥으로 갈라진다.
#define CAST_R 13.0    // 불길 결의 단위(월드 px)
#define CAST_W 96.0    // 판 폭(VolumeFireArt.CastSize 와 같게)

float4 CastPS(VSOut i) : COLOR0
{
    float2 p = float2((i.Tex.x - 0.5) * CAST_W, (i.World.y - FootY) * 2.0) / CAST_R;
    float rise = max(0.05, i.Color.g);
    float life = i.Color.a;
    float seed = i.Color.r * 9.7;
    float ring = 1.20 + 0.42 * rise;
    float reach = ring + 1.35;
    if (abs(p.x) > reach) return 0;

    // 높이 h 를 따라가면 지면 깊이는 2h 만큼 앞으로 온다. 고리 밖과 앞에 선 유닛 뒤는 미리 잘라낸다.
    float lo = max(max(0.0, (GroundAt(i.World) - i.World.y - 1.5) / CAST_R), (-reach - p.y) * 0.5);
    float hi = min(3.1 * rise, (reach - p.y) * 0.5);
    if (hi <= lo) return 0;

    float4 fire = 0;
    float stepH = (hi - lo) / 28.0;
    float flow = Time * 1.32 + seed;
    [loop] for (int k = 0; k < 28; k++)
    {
        float h = hi - (k + 0.5) * stepH;
        float2 g = float2(p.x, p.y + 2.0 * h);
        float away = length(g);
        float back = 0.5 - 0.5 * g.y / max(away, 0.2);           // 앞 0 · 옆 0.5 · 뒤 1
        // 불이 붙은 자리는 고르지 않다. 바닥에 붙박인 큰 잡음이 불길을 몇 무더기로 끊고 무더기마다 높이와 거리를 달리한다.
        float3 patch = tex3Dlod(NoiseSampler, float4(g * 0.135 + seed * 1.7, seed * 0.61 + Time * 0.10, 0)).rgb - 0.5;
        float heap = patch.r * 1.05 + patch.g * 0.65;
        float tall = rise * (0.16 + 0.84 * smoothstep(0.12, 0.72, back)) * clamp(1.02 + heap * 1.3, 0.62, 1.4);
        float u = h / tall;
        float around = ring + patch.b * 0.9;
        if (u > 2.7 || abs(away - around) > 1.05) continue;
        // 깊이 방향 주파수를 낮춰 물결무늬가 생기지 않게 한다(FireWallPS 와 같음).
        float3 q = float3(p.x * 0.42 + seed, g.y * 0.15 + Time * 0.067, h * 0.24 - flow);
        float3 eddy = tex3Dlod(NoiseSampler, float4(q, 0)).rgb - 0.5;
        float3 detail = tex3Dlod(NoiseSampler, float4(q * 1.92 + eddy * 0.23, 0)).rgb - 0.5;
        float dist = abs(away - around - (eddy.r * 0.52 + detail.g * 0.22) * u);
        float rough = eddy.g * 0.57 + eddy.b * 0.24 + detail.r * 0.50 + detail.b * 0.21;
        float fuel = 0.94 - dist * 1.55 - u * 0.44 + rough * (0.70 + 0.78 * u) - (1.0 - life) * 0.55 + min(heap, 0.30) * 0.85 - 0.85 * smoothstep(0.44, 0.04, back);
        float density = smoothstep(0.08, 0.48, fuel) * (1.0 - smoothstep(1.5, 2.7, u));
        float3 soot = tex3Dlod(NoiseSampler, float4(q.x * 2.1 + detail.g * 0.30, q.y * 1.9 + eddy.b * 0.22, q.z * 1.75 + detail.r * 0.16, 0)).rgb - 0.5;
        float dark = smoothstep(0.10, 0.44, soot.r * 1.05 + soot.g * 0.46 - detail.r * 0.34) * smoothstep(0.15, 0.85, u) * 0.62;
        float opacity = 1.0 - exp2(-density * stepH * (4.6 + 6.0 * density));
        float heat = saturate(0.44 + fuel * 0.60 - u * 0.13 + detail.g * 0.52 + soot.b * 0.26 - dark * 0.50);
        fire += (1.0 - fire.a) * float4(Blaze(heat), 1.0) * opacity;
    }
    return fire * smoothstep(0.0, 0.45, life);
}

technique Cast { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL CastPS(); } };

// ── 파이어 볼 ───────────────────────────────────────────────
// 2026-12-23 사용자 "파이어볼이 스킬 그림 느낌처럼": 스킬 아이콘의 재질을 비행·폭발·파편·바닥 용암이 함께 쓴다.
// 뭉글하게 부푼 용암 덩이 사이로 금빛 금이 흐르고, 굳은 바위 껍질이 비스듬한 띠를 이룬다.

// 스킬 그림에서 떼어 낸 용암 구체의 앞면. 원이 판을 꽉 채운다.
texture MoltenTexture;
sampler2D MoltenSampler : register(s3) = sampler_state
{
    Texture = <MoltenTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Clamp; AddressV = Clamp;
};

// 손으로 그린 불길 한 자락. 가로로 이어지고 알파가 미리 곱해져 있다.
texture LashTexture;
sampler2D LashSampler : register(s4) = sampler_state
{
    Texture = <LashTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Wrap; AddressV = Clamp;
};

// 그림의 밝은 자리를 표시 한계 위로 올려 금과 심에서 빛이 번지게 한다
float3 Kindle(float3 c) { return c * (0.92 + 0.95 * smoothstep(0.45, 0.95, dot(c, float3(0.35, 0.50, 0.15)))); }

// 그림에서 회색·분홍빛 껍질 자리(1). 흰 금빛 심과 주황 용암은 0.
float Ash(float3 c)
{
    float r = max(c.r, 0.04);
    return smoothstep(0.17, 0.32, c.b / r) * (1.0 - smoothstep(0.15, 0.25, (c.g - c.b) / r));
}

// 껍질은 불 속에서 검붉게 달궈진 바위로 가라앉힌다. 밝은 회색이 그대로 뜨면 살덩이처럼 보인다.
float3 Scorch(float3 c, float ash) { return lerp(c, c * float3(0.50, 0.24, 0.17) + float3(0.10, 0.009, 0.001), ash); }

// 구체 안쪽 결을 거울처럼 되풀이해 이어지는 용암 면으로 쓴다
float3 MoltenTile(float2 m, float lod)
{
    float2 t = abs(frac(m * 0.5) * 2.0 - 1.0);
    return tex2Dlod(MoltenSampler, float4(0.5 + (t - 0.5) * 0.62, 0, lod)).rgb;
}

float3 CellHash(float3 c)
{
    float3 q = float3(dot(c, float3(127.1, 311.7, 74.7)), dot(c, float3(269.5, 183.3, 246.1)), dot(c, float3(113.5, 271.9, 124.6)));
    return frac(sin(q) * 43758.5453);
}

// 가장 가까운 덩이의 중심(xyz)과 이웃 덩이와의 경계까지 거리(w)
float4 Lump(float3 p, out float3 id)
{
    float3 base = floor(p - 0.5);
    float near = 9.0, next = 9.0;
    float3 center = p;
    id = 0;
    [unroll] for (int k = 0; k < 8; k++)
    {
        float3 cell = base + float3(k % 2, (k / 2) % 2, k / 4);
        float3 h = CellHash(cell);
        float3 at = cell + 0.5 + (h - 0.5) * 0.74;
        float d = distance(p, at);
        next = min(next, max(d, near));
        if (d < near) { near = d; center = at; id = h; }
    }
    return float4(center, next - near);
}

float3 Gold(float t) { return lerp(float3(1.0, 0.36, 0.035), float3(1.75, 1.36, 0.60), saturate(t)); }

// p = 덩이 크기 1 인 표면 좌표, n = 화면 기준 법선, l = 빛 방향, heat = 1 끓음 → 0 굳음, focus = 가장 뜨거운 자리
float3 Molten(float3 p, float3 n, float3 l, float heat, float focus)
{
    float3 warp = tex3Dlod(NoiseSampler, float4(p * 0.13, 0)).rgb - 0.5;
    float3 grain = tex3Dlod(NoiseSampler, float4(p * 0.41, 0)).rgb - 0.5;
    float3 id;
    float4 lump = Lump(p + warp * 0.9 + grain * 0.22, id);
    float crease = lump.w;
    // 껍질은 덩이째 굳는다. 식을수록 굳은 덩이가 늘고 금은 마지막까지 남는다.
    float band = sin(dot(lump.xyz, float3(0.62, 1.55, 0.38)) + warp.x * 2.2);
    float crust = smoothstep(0.0, 0.10, band * 0.62 + (id.x - 0.5) * 0.70 - lerp(-1.2, 0.50, heat));
    float lit = saturate(dot(n, l));

    float dome = smoothstep(0.02, 0.62, crease + grain.g * 0.34);
    float3 lava = lerp(float3(0.62, 0.050, 0.008), float3(1.12, 0.36, 0.050), dome);
    lava = lerp(lava, float3(1.38, 0.78, 0.23), smoothstep(0.50, 1.10, dome * (0.60 + 0.52 * lit) + grain.r * 0.8 + focus * 0.62));
    lava *= (0.66 + 0.56 * lit) * lerp(0.35, 1.0, heat);

    // 덩이마다 다른 쪽으로 깎인 면. 빛을 받는 모서리에는 밝은 돌결이 선다.
    float3 facet = normalize(n + (id - 0.5) * 1.5);
    float cut = saturate(dot(facet, l));
    float3 rock = float3(0.150, 0.112, 0.106) * (0.22 + 1.75 * cut * cut) * (0.72 + grain.b * 1.5);
    rock += float3(0.42, 0.33, 0.29) * exp(-abs(crease - 0.115) * 34.0) * cut * lit;
    rock += float3(0.50, 0.060, 0.006) * exp(-crease * 9.0) * heat;

    float3 col = lerp(lava, rock, crust);
    float live = saturate(0.30 + focus + grain.g * 1.3 + warp.y * 0.9) * smoothstep(0.0, 0.35, heat);
    float vein = exp(-crease * lerp(24.0, 40.0, crust)) * (0.45 + 0.85 * live);
    return col + Gold(live * 1.15) * vein + float3(0.95, 0.24, 0.02) * exp(-crease * 8.0) * live * 0.42 * (1.0 - crust * 0.7);
}

// 불꽃 채찍의 색: 가장자리는 검붉고 심으로 갈수록 금빛
float3 Whip(float t)
{
    float3 c = lerp(float3(0.16, 0.012, 0.003), float3(0.70, 0.090, 0.010), smoothstep(0.0, 0.26, t));
    c = lerp(c, float3(1.12, 0.38, 0.040), smoothstep(0.20, 0.50, t));
    return lerp(c, float3(1.70, 1.22, 0.46), smoothstep(0.46, 0.90, t));
}

#define BALL 0.62      // 판 단위로 잰 구체 반지름
// 구르는 구체의 겉면. 앞뒤 반구에 같은 그림을 돌려 붙이고 이음매에서는 밝은 쪽이 이긴다.
float3 Shell(float3 s, float lod)
{
    float2 a = s.xy / sqrt(1.0 + max(s.z, -0.45)) * 0.43;
    float2 b = s.xy / sqrt(1.0 + max(-s.z, -0.45)) * 0.43;
    b = float2(b.x * -0.62 - b.y * 0.78, b.x * -0.78 + b.y * 0.62);
    float3 front = tex2Dlod(MoltenSampler, float4(a + 0.5, 0, lod)).rgb;
    float3 rear = tex2Dlod(MoltenSampler, float4(b + 0.5, 0, lod)).rgb;
    return lerp(rear, front, saturate(s.z * 3.2 + (front.g - rear.g) * 0.9 + 0.5));
}

// G는 실제 이동 거리로 제한한 꼬리 길이. 시전자의 등 뒤에서 불이 생기지 않는다.
float4 FireballPS(VSOut i) : COLOR0
{
    // 구체 반지름 = 1, x = 진행 반대쪽. 판이 진행 방향으로 돌아 있어 화면 위쪽을 미분으로 되찾는다.
    float2 unit = float2(6.0, 2.6) / BALL;
    float2 p = (i.Tex - float2(1.3 / 6.0, 0.5)) * unit;
    float2 up = -normalize(ddy(i.Tex) * unit / ddy(i.World.y));
    float2 right = normalize(ddx(i.Tex) * unit / ddx(i.World.x));
    float texel = log2(max(1.0, length(ddx(i.Tex) * unit) * 110.0)) - 0.6;
    if (Hidden(i.World)) return 0;
    float seed = i.Color.r * 21.0;
    float travel = i.Color.g * 4.7 / BALL;
    float grown = saturate(0.30 + travel * 0.45);
    float r = length(p);

    // 불길은 구체를 타고 흐르는 물살(원기둥 둘레의 퍼텐셜 흐름)을 따라 테를 감고 뒤에서 풀린다.
    float4 fire = 0;
    float back = saturate(p.x * 0.24);
    [unroll] for (int k = 0; k < 3; k++)
    {
        float layer = k * 0.37 + seed;
        // 뒤로 갈수록 크게 휘어 끝이 말린다
        float3 sway = tex3Dlod(NoiseSampler, float4(p.x * 0.10 - Time * 1.1, p.y * 0.11 + layer, Time * 0.35 + layer, 0)).rgb - 0.5;
        float2 q = p + (sway.rg * float2(0.5, 1.5) + float2(0.0, sway.b * 0.35)) * (0.10 + back) + up * 0.040 * max(0.0, p.x) * p.x;
        float r2 = max(dot(q, q), 0.90);
        float along = q.x * (1.0 + 1.0 / r2);
        float across = q.y * (1.0 - 1.0 / r2);
        // 물살 좌표에서 그림 한 자락을 흘린다. 층마다 배율·속도·뒤집기가 다르다.
        float wide = lerp(0.46, 1.22, smoothstep(-0.5, 1.5, q.x)) * (1.0 - 0.055 * max(0.0, q.x - 1.5)) * (0.75 + 0.25 * grown) * (1.10 - k * 0.18);
        float v = across / wide * (k == 1 ? -0.5 : 0.5) + 0.5;
        float2 uv = float2(along * (0.23 + k * 0.05) - Time * (1.5 + k * 0.45) + layer * 1.7, v + sway.b * 0.10);
        float4 lash = tex2Dlod(LashSampler, float4(uv, 0, texel + 0.3));
        float glow = dot(lash.rgb, float3(0.45, 0.55, 0.0));
        // 앞쪽은 얇게 달라붙고 뒤로 갈수록 어두운 자리부터 뜯겨 나간다
        float thin = max(0.0, length(q) - lerp(0.99, 1.17, smoothstep(-1.0, 0.4, q.x)) * (0.85 + 0.15 * grown)) * (1.0 - smoothstep(0.2, 1.7, q.x)) * 2.2;
        float wear = 0.20 + thin + pow(saturate(q.x / 6.4), 1.1) * 0.62 + smoothstep(0.45, 1.0, abs(v - 0.5) * 2.0) * 0.42 + (sway.r + sway.b) * 0.40;
        float a = smoothstep(wear, wear + 0.34, glow) * lash.a;
        float3 hue = lerp(lash.rgb / max(lash.a, 0.05), Whip(saturate(glow * 1.50 - 0.44 - back * 0.12 - 0.16 * (1.0 - smoothstep(-0.2, 1.4, q.x)))), 0.72);
        fire += (1.0 - fire.a) * float4(hue, 0.82) * a;
    }
    fire *= (1.0 - smoothstep(travel - 1.4, travel + 0.5, p.x)) * (1.0 - smoothstep(1.75, 2.08, abs(p.y))) * (1.0 - smoothstep(5.6, 7.2, p.x));

    // 구체. 진행 방향으로 구르는 표면을 시선과 구의 교점에서 읽는다.
    float2 rough = tex3Dlod(NoiseSampler, float4(p * 0.42, Time * 0.8 + seed, 0)).gr - 0.5;
    float edge = r + rough.x * 0.045;
    float3 n = float3(p, sqrt(max(1.0 - r * r, 0.0004)));
    float roll = Time * 3.6 + seed;
    float2 rot = float2(cos(roll), sin(roll));
    float3 s = float3(dot(n.xz, rot), n.y, dot(n.xz, float2(-rot.y, rot.x)));
    float2 side = normalize(up * 0.85 - right * 0.50);
    float lit = saturate(dot(n, normalize(float3(side * 0.80, 0.62))));
    float3 skin = Shell(s, texel);
    float3 col = Kindle(Scorch(skin, Ash(skin) * 0.55)) * (0.80 + 0.52 * lit);
    // 얇은 금테와 그 안쪽으로 스미는 붉은 빛
    col += float3(0.85, 0.20, 0.014) * smoothstep(0.70, 1.0, r) * 0.42;
    col = lerp(col, float3(1.95, 1.36, 0.48), saturate(exp(-abs(edge - 0.955) * 26.0) * (0.78 + rough.y * 2.2)));
    float cover = 1.0 - smoothstep(0.985, 1.035, edge);
    // 테에서 일어난 불길 몇 가닥은 구체 앞을 스친다
    float4 lick = fire * smoothstep(0.84, 1.0, r) * 0.36;
    fire = lerp(fire, float4(col, 1.0) * (1.0 - lick.a) + lick, cover);
    fire.rgb += float3(0.30, 0.050, 0.004) * exp(-max(r - 1.0, 0.0) * 2.3) * (1.0 - cover) * (1.0 - fire.a * 0.7);
    return fire * i.Color.a;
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
    float a = saturate(Age);
    float seed = i.Color.r * 13.0;
    float2 screen = i.Tex * float2(4.8, 3.4) - float2(2.4, 2.45);
    float4 fire = 0;
    float cool = smoothstep(0.10, 0.80, a);
    float rise = Eruption.y;
    // 바닥과 만나는 곳에서 적분을 끝낸다. 고정 간격으로 자르면 바닥에 수평 단차가 생긴다.
    float floorY = screen.y * 2.0;
    float front = min(Eruption.x * 1.48, floorY + 1.73205 * rise * 1.64);
    float back = max(-Eruption.x * 1.48, floorY);
    float span = max(0.0, front - back);
    float lod = log2(max(1.0, length(ddx(i.Tex)) * 4.8 / (0.56 + Eruption.x * 0.70) * 80.0)) - 0.5;
    float jitter = tex3Dlod(NoiseSampler, float4(screen * 0.9, seed, 0)).b;   // 적분 층이 가로줄로 보이지 않게
    [unroll] for (int s = 0; s < STEPS; s++)
    {
        float y = front - (s + jitter) * span / STEPS;
        float3 p = float3(screen.x, y, (y - floorY) * 0.57735);
        // 방향마다 솟는 높이가 달라 둥글게 부푼 덩이와 찢긴 혀가 섞인다
        float3 lobe = tex3Dlod(NoiseSampler, float4(p.xy / (0.35 + Eruption.x) * 0.17, seed * 0.7 + a * 0.35, 0)).rgb - 0.5;
        float h = p.z / (rise * (0.92 + lobe.g * 1.5));
        float r = length(p.xy) / Eruption.x;
        float3 q = float3(p.xy / (0.54 + Eruption.x), p.z * 0.35 - a * 1.5) + seed;
        float3 flow = tex3Dlod(NoiseSampler, float4(q, 0)).rgb - 0.5;
        float3 chip = tex3Dlod(NoiseSampler, float4(q * 1.53 + flow * 0.24, 0)).rgb - 0.5;
        // 중심부는 빠르게 무너지고, 가장자리는 굵은 용암 줄기로 갈라져 떨어진다.
        float column = 0.76 - sqrt(r * r * 1.25 + h * h * 0.62) - a * 1.40;
        float lip = 0.20 + lobe.r * 0.35 - abs(r - 0.51 - h * 0.34) - h * h * 0.52;
        float shape = max(column, lip) + flow.r * 0.67 + chip.g * 0.34 - cool * 0.24;
        float density = smoothstep(-0.03, 0.09, shape) * saturate(span * 0.48);
        // 터진 구체의 겉면이 그대로 부풀어 번진다. 식은 자리는 그림의 껍질처럼 가라앉는다.
        float3 skin = MoltenTile((screen + float2(0.0, 0.62)) / (0.56 + Eruption.x * 0.70) + flow.rg * 0.24 + s * 0.06 + seed, lod);
        float ash = Ash(skin);
        skin = Scorch(skin, ash);
        float heat = saturate(0.62 + shape * 0.95 + column * 0.45 - cool * 0.85);
        float3 col = lerp(skin * float3(0.62, 0.40, 0.34), Kindle(skin) * 1.18 + Whip(heat * 0.62) * 0.20 * (1.0 - ash * 0.8), heat);
        fire += (1.0 - fire.a) * float4(col, 1.0) * density * 0.86;
    }
    // 껍질이 깨지는 첫 순간의 섬광과 바닥을 훑으며 사방으로 뻗는 불길
    float2 hot = screen + float2(0.0, 0.62);
    fire.rgb += float3(2.3, 1.50, 0.58) * exp(-dot(hot, hot) * 4.6 - a * 30.0);
    float2 ground = screen * float2(1, 2);
    float reach = length(ground);
    float3 torn = tex3Dlod(NoiseSampler, float4(ground * 0.16, seed + a * 0.9, 0)).rgb - 0.5;
    float wave = 0.35 + 1.75 * (1.0 - pow(1.0 - saturate(a * 3.2), 2.0));
    float turn = atan2(ground.y, ground.x) * 0.4774648 + seed + torn.r * 0.55;     // 한 바퀴에 세 자락
    float4 lash = tex2Dlod(LashSampler, float4(reach * 0.30 - a * 2.6 + seed, 0.08 + 0.84 * abs(frac(turn) * 2.0 - 1.0), 0, lod + 0.5));
    float glow = dot(lash.rgb, float3(0.45, 0.55, 0.0));
    float wear = 0.26 + max(0.0, reach - wave * 0.55) * 0.60 + a * 1.25 + torn.g * 0.9 + torn.b * 0.4;
    float skim = smoothstep(wear, wear + 0.34, glow) * lash.a * (1.0 - smoothstep(0.16, 0.42, a));
    fire += (1.0 - fire.a) * float4(Whip(saturate(glow * 1.45 - 0.42)), 0.80) * skim;
    float fade = 1.0 - smoothstep(0.55, 1.0, a);
    float edge = 1.0 - smoothstep(0.84, 1.0, max(abs(screen.x / 2.4), abs((screen.y + 0.75) / 1.7)));
    if (groundY > FootY + 2.0) return 0;
    return fire * (fade * edge * (OnHero(i.World, groundY) ? 0.15 : 1.0) * Clear(i.World));
}

// 깨진 껍질. 앞쪽은 금 간 바윗덩이, 뒤쪽은 날아가며 끌리는 불꽃이다. 바닥에 닿을 무렵에는 검게 식는다.
float4 SpatterPS(VSOut i) : COLOR0
{
    float groundY = GroundAt(i.World);
    if (groundY > FootY + 2.0 || OnHero(i.World, groundY)) return 0;
    float2 p = i.Tex * 2.0 - 1.0;
    float t = i.Color.g;
    float seed = i.Color.r * 9.0;
    float3 n = tex3Dlod(NoiseSampler, float4(p * float2(0.22, 0.40) - float2(t * 1.1, 0), seed, 0)).rgb - 0.5;
    // 각진 윤곽: 방향이 다른 네 면으로 깎는다
    float2 c = (p - float2(0.42, 0.0)) * float2(1.55, 1.0);
    float turn = seed * 2.7;
    float2 d0 = float2(cos(turn), sin(turn)), d1 = float2(-d0.y, d0.x);
    float2 f = float2(dot(c, d0), dot(c, d1));
    float hull = max(max(abs(f.x) * 1.10, abs(f.y) * 1.32), abs(f.x + f.y) * 0.80) + n.g * 0.16;
    float chunk = 1.0 - smoothstep(0.60, 0.68, hull);
    float face = saturate(0.45 - f.y * 0.75 + (f.x > 0.12 ? 0.32 : -0.12));
    float hot = saturate(1.15 - t * 0.95);
    // 막 떨어져 나온 조각은 용암 자리, 날아가며 껍질 자리의 결로 옮아간다
    float3 skin = tex2Dlod(MoltenSampler, float4(lerp(float2(0.41, 0.66), float2(0.44, 0.38), saturate(hot * 1.2 - 0.25)) + f * 0.13, 0, 1.0)).rgb;
    float3 rock = Kindle(skin) * (0.45 + face * 0.95) * lerp(0.8, 1.15, hot);
    float tail = (1.0 - abs(p.y) * (1.25 + 0.6 * saturate(-p.x))) * saturate(1.0 - abs(p.x - 0.1) * 0.92) + n.g * 0.95 + n.r * 0.45 - 0.30 - t * 0.42;
    float flame = smoothstep(0.0, 0.16, tail) * (1.0 - smoothstep(0.55, 0.95, t));
    float4 col = float4(Whip(saturate(0.18 + tail * 1.15)), 1.0) * flame;
    col = lerp(col, float4(rock, 1.0), chunk);
    return col * (i.Color.a * smoothstep(0.02, 0.13, t));   // 분출 한가운데 뭉쳐 있는 첫 순간은 감춘다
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
    return cloud * cover * (1.0 - smoothstep(0.57, 1.0, a)) * Clear(i.World);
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
    // 폭발이 가라앉으면 바로 식어 그을음만 남는다. 오래 타는 주황 금은 보스가 터뜨릴 땅과 헷갈린다
    float cool = smoothstep(0.05, 0.36, a);
    float heat = saturate(1.12 - cool * 1.12 - d * 0.26 + n.b * 0.40);
    float3 normal = normalize(float3(n.rg * 0.9, 1.0));
    float3 col = Molten(float3(q * 2.5, seed), normal, normalize(float3(-0.40, -0.55, 0.73)), heat, heat * heat * 0.45);
    float glow = smoothstep(-0.08, 0.1, rim) * (1.0 - smoothstep(0.20, 0.42, a));
    float charred = smoothstep(-0.42, 0.14, rim) * 0.67;
    float alpha = max(charred, glow) * smoothstep(0.0, 0.055, a) * (1.0 - smoothstep(0.46, 1.0, a));
    alpha *= i.Color.a;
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

// 아르켄이 찍은 자리에서 퍼지는 파장(ShockRingArt). 길이는 모두 등각 바닥에서 잰 월드 px 이다(화면 세로는 절반).
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float2 Camera, ViewSize;
float Seed, Time;
float2 Center;          // 찍은 자리(화면)
float Head, Extent, Pace;   // 물마루까지의 바닥 반지름, 사거리, 속도(px/초)
float3 Stir;            // 치켜든 동안 들썩이는 자리(화면)와 세기
float StirReach;        // 들썩이는 바닥 반지름(파장이 닿을 범위)
texture3D NoiseVolume;
sampler3D NoiseSampler : register(s0) = sampler_state
{
    Texture = <NoiseVolume>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Wrap; AddressV = Wrap; AddressW = Wrap;
};
texture GroundTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
texture SceneTexture;
sampler2D SceneSampler : register(s2) = sampler_state
{
    Texture = <SceneTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
texture LaneTexture;    // 방향마다 벽까지의 거리(사거리 대비)
sampler2D LaneSampler : register(s3) = sampler_state
{
    Texture = <LaneTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Wrap; AddressV = Clamp;
};

struct VSOut { float4 Position : SV_POSITION; float2 World : TEXCOORD0; };
VSOut MainVS(float2 position : POSITION0)
{
    VSOut o;
    o.Position = mul(float4(position, 0, 1), MatrixTransform);
    o.World = position;
    return o;
}

float3 Noise(float3 p) { return tex3Dlod(NoiseSampler, float4(p, 0)).rgb - 0.5; }
float4 Ground(float2 world) { return tex2Dlod(GroundSampler, float4((world - Camera) / ViewSize, 0, 0)); }
float3 Scene(float2 world) { return tex2Dlod(SceneSampler, float4((world - Camera) / ViewSize, 0, 0)).rgb; }
float2 Flat(float2 world) { return world * float2(1.0, 2.0); }

// 이셀라의 검기는 같은 결을 불빛으로 물들인다.
float Tinder;
float3 Hue(float3 c) { return lerp(c, float3(c.r * 1.22, c.r * 0.40 + c.g * 0.62, c.r * 0.035 + c.b * 0.42), Tinder); }

// 왕의 붉은 기운(Meteor.fx, BladeWave.fx 와 같은 색)
float3 Royal(float t)
{
    float3 c = lerp(float3(0.075, 0.005, 0.008), float3(0.46, 0.026, 0.026), smoothstep(0.02, 0.34, t));
    c = lerp(c, float3(1.02, 0.145, 0.080), smoothstep(0.30, 0.64, t));
    return lerp(c, float3(1.42, 0.66, 0.42), smoothstep(0.68, 1.0, t));
}

float3 Hash3(float2 p)
{
    float3 k = frac(p.xyx * float3(0.1031, 0.1030, 0.0973));
    k += dot(k, k.yzx + 33.33);
    return frac((k.xxy + k.yzz) * k.zyx);
}

// 벽에 막힌 쪽에는 파장이 없다. 찍은 자리는 깨진 바닥이 따로 있어 비운다.
float Open(float2 q)
{
    float r = length(q), reach = tex2Dlod(LaneSampler, float4(atan2(q.y, q.x) / 6.2831853 + 0.5 / 96.0, 0.5, 0, 0)).r * Extent;
    return smoothstep(reach + 8.0, reach - 14.0, r) * smoothstep(30.0, 74.0, r) * smoothstep(Extent + 8.0, Extent - 28.0, r);
}

// 석판 하나가 물마루를 타고 들린 높이. 앞에서 급히 솟고 뒤에서 내려앉으며 한 번 더 들썩인다.
float Crest(float behind) { return smoothstep(-5.0, 11.0, behind) * exp(-max(behind - 13.0, 0.0) / 30.0) + 0.18 * exp(-(behind - 92.0) * (behind - 92.0) / 220.0); }

static const float Slab = 27.0;
float Lift(float2 at, float3 rnd)
{
    float2 q = at - Flat(Center);
    float wave = Head > 0.0 ? Crest(Head - length(q) + 7.0 * (rnd.z - 0.5)) * Open(q) * (0.74 + 0.52 * rnd.x) * (19.0 - 5.0 * length(q) / Extent) : 0.0;
    float near = saturate(1.0 - length(at - Flat(Stir.xy)) / max(StirReach, 1.0));
    float stir = Stir.z * smoothstep(0.0, 0.22, near) * (0.30 + 0.70 * rnd.y) * (6.2 + 2.0 * sin(Time * 43.0 + rnd.z * 39.0));
    return wave + stir;
}

// 그 자리의 석판. 이음새까지의 거리도 함께 돌려준다.
float Plate(float2 q, out float3 rnd, out float2 middle, out float seam)
{
    float2 cell = q / Slab, key = floor(cell), a = 0.0, b = 0.0;
    float da = 64.0, db = 64.0;
    rnd = 0.0;
    [unroll] for (int y = -1; y <= 1; ++y)
        [unroll] for (int x = -1; x <= 1; ++x)
        {
            float2 o = float2(x, y);
            float3 h = Hash3(key + o);
            float2 d = o + 0.10 + h.xy * 0.80 - (cell - key);
            float m = dot(d, d), first = step(m, da), second = (1.0 - first) * step(m, db);
            b = lerp(lerp(b, d, second), a, first);
            db = lerp(lerp(db, m, second), da, first);
            a = lerp(a, d, first);
            da = lerp(da, m, first);
            rnd = lerp(rnd, h, first);
        }
    rnd = Hash3(rnd.xy * 97.0 + rnd.z * 31.0);
    middle = q + a * Slab;
    seam = (db - da) * 0.5 / max(length(b - a), 0.05) * Slab;
    return Lift(middle, rnd);
}

// 들린 석판을 앞에서부터 훑어 처음 만나는 면을 그린다. 윗면은 원래 바닥 그림이고, 옆면은 깨진 돌이다.
float4 HeavePS(VSOut i) : COLOR0
{
    clip(0.5 - Ground(i.World).a);
    float r = length(Flat(i.World - Center)), stir = Stir.z * step(length(Flat(i.World - Stir.xy)), StirReach + 25.0);
    clip(max(stir, step(r, Head + 24.0) * step(Head - 175.0, r) * step(0.001, Head)) - 0.001);

    float found = 0.0, height = 0.0, at = 0.0, seam = 0.0;
    float3 rnd = 0.0;
    float2 middle = 0.0;
    [loop] for (int k = 0; k < 12; ++k)
    {
        float s = 24.2 - 2.2 * k, gap;
        float3 h;
        float2 m;
        float up = Plate(Flat(i.World + float2(0.0, s)), h, m, gap);
        float hit = (1.0 - found) * step(s, up);
        height = lerp(height, up, hit);
        at = lerp(at, s, hit);
        rnd = lerp(rnd, h, hit);
        middle = lerp(middle, m, hit);
        seam = lerp(seam, gap, hit);
        found = max(found, hit);
    }
    // 옆면은 석판의 가장자리를 만나는 높이를 마저 좁혀야 계단 무늬가 지지 않는다.
    float side = step(at + 2.8, height), high = at + 2.2;
    [loop] for (int j = 0; j < 4; ++j)
    {
        float s = (at + high) * 0.5, gap;
        float3 h;
        float2 m;
        float up = Plate(Flat(i.World + float2(0.0, s)), h, m, gap), within = step(s, up);
        at = lerp(at, s, within * side);
        high = lerp(s, high, within);
    }
    float top = lerp(height, at, side);          // 윗면이면 그 석판의 높이만큼 앞의 바닥이 보인다
    float2 foot = i.World + float2(0.0, top), q = Flat(foot) - Flat(Center);
    float behind = Head - length(middle - Flat(Center));
    float2 outward = normalize(q + 0.001);
    float raised = saturate(height / 9.0);
    float wake = Head > 0.0 ? saturate((behind + 2.0) / 8.0) * exp(-max(behind, 0.0) / 54.0) * Open(q) : 0.0;
    float loose = max(raised, max(wake, 0.0));

    float3 n = Noise(float3(Flat(foot) * 0.0105, Seed * 9.0));
    float3 grit = Noise(float3(Flat(foot) * 0.043, Seed * 5.0 + 0.3));
    float2 tex = lerp(foot, i.World, step(0.5, Ground(foot).a));
    float3 slab = Scene(tex);
    float value = dot(slab, float3(0.30, 0.55, 0.15));

    // 판은 물마루의 앞에서 바깥으로, 뒤에서 안으로 기운다.
    float lean = lerp(-0.26, 0.20, smoothstep(2.0, 22.0, behind)) * step(0.001, Head);
    float2 tilt = ((rnd.xy - 0.5) * 0.40 + outward * lean) * raised;
    float relief = 1.0 + clamp(dot(tilt, float2(3.0, 2.6)), -0.44, 0.52) + 0.16 * raised;
    float thin = loose * (1.0 - smoothstep(0.6, 2.4, seam - 1.1 * rnd.x));
    slab = lerp(slab, (value * 1.12 + 0.022) * float3(1.03, 1.0, 0.95), 0.45 * loose * saturate(0.35 + 2.4 * grit.g));
    slab *= relief * lerp(1.0, 0.34, thin);

    // 들린 이음새로만 붉은 빛이 샌다. 덩어리져 나오므로 그물처럼 고르게 이어지지 않는다.
    float hot = saturate(max(raised * (Head > 0.0 ? exp(-max(behind - 12.0, 0.0) / 30.0) : 0.0), 0.62 * Stir.z * raised));
    float mottle = saturate(0.20 + 2.1 * n.b + 1.6 * grit.b + 0.5 * rnd.z);
    slab += Hue(float3(0.74, 0.070, 0.044)) * hot * mottle * (0.62 * exp(-seam / 2.4) + 0.10 * exp(-seam / 9.0));

    // 옆면: 위쪽 모서리는 깨져 밝고, 아래는 틈에서 올라온 빛에 물든다.
    float depth = (height - at) / max(height, 4.0);
    float3 chip = Noise(float3(i.World.x * 0.071, i.World.y * 0.052, Seed * 5.0)), broad = Noise(float3(i.World * 0.016, Seed * 2.0));
    float3 rock = lerp(Scene(i.World) * 0.40, float3(0.085, 0.072, 0.065), 0.55) * saturate(0.62 + 1.9 * chip.r + 0.8 * chip.g) * (1.0 + 1.3 * exp(-depth * 9.0));
    float lit = saturate(hot * smoothstep(0.15, 1.0, depth) * saturate(0.55 + 2.2 * broad.b + 1.2 * chip.b));
    rock = lerp(rock, Hue(Royal(saturate(0.16 + 0.50 * lit))), saturate(1.15 * lit));

    float3 c = lerp(slab, rock, side);
    float alpha = saturate(max(max(side, loose * 1.8), saturate(height * 0.8)));
    return float4(c * alpha, alpha);
}

// 물마루가 밀어 올린 돌먼지. 낮은 층을 위에서 아래로 쌓고, 솟은 자리에 머무르며 가라앉는다.
float4 DustPS(VSOut i) : COLOR0
{
    float4 g = Ground(i.World);
    float standing = (g.r * 65280.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
    clip(g.a > 0.5 && standing > i.World.y + 18.0 ? -1.0 : 1.0);
    float4 sum = 0.0;
    [unroll] for (int k = 0; k < 6; ++k)
    {
        float h = 1.0 - (k + 0.5) / 6.0;
        float2 q = Flat(i.World + float2(0.0, h * 42.0) - Center);
        float r = length(q);
        // 덩이의 모양은 화면에서 고르게 잡는다. 눕힌 바닥에서 잡으면 털처럼 옆으로 결진다.
        float2 at = i.World * float2(1.0, 1.25);
        float3 n = Noise(float3(at * 0.0075, Seed * 7.0 + h * 0.30));
        float age = (Head - r) / Pace + 0.060 * n.r - 0.030;
        float live = step(0.0, age) * Open(q);
        float t = saturate(age / 0.46), grow = 1.0 - exp(-5.0 * t), top = 0.18 + 0.82 * grow;
        float3 puff = Noise(float3(at * 0.0165 + n.gb * 0.45, h * 0.50 - age * 0.60 + Seed * 3.0));
        float3 fine = Noise(float3(at * 0.0410 + puff.rb * 0.5, h * 1.0 - age * 1.10 + Seed * 11.0));
        float body = (1.0 - smoothstep(0.45, 1.0, h / top + 0.9 * puff.b)) * live;
        float dust = saturate(body * (0.22 + 4.0 * puff.r + 2.2 * n.g + 1.6 * fine.r)) * 0.68 * smoothstep(0.0, 0.10, age) * pow(1.0 - t, 1.3);
        float3 c = lerp(float3(0.150, 0.130, 0.117), float3(0.64, 0.570, 0.505), saturate(0.28 + 1.5 * puff.g + 1.2 * fine.b + 0.45 * h / top));
        c += Hue(float3(0.42, 0.055, 0.034)) * exp(-age * 12.0) * (1.0 - 0.75 * h);
        sum += (1.0 - sum.a) * float4(c * dust, dust);
    }
    clip(sum.a - 0.003);
    return sum;
}

technique Heave { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL HeavePS(); } };
technique Dust { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL DustPS(); } };

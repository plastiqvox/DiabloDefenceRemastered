// 아르켄 1·2타의 궤적(RoyalArcArt). 길이는 등각 바닥에서 잰 월드 px 이다.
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
float Seed, Since;   // Since = 날이 멈춘 뒤 지난 시간. 끊긴 휘두름은 아직 지나지 않은 자리를 그리지 않는다.
float Power;         // 빛의 세기. 검기가 떠나는 휘두름은 옅다.
float Turn;          // 도는 쪽(화면에서 시계 방향이 +1)
float2 Middle;       // 궤적의 중심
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

// Blade = 구슬(0)에서 날 끝(1), 날이 지나간 뒤 흐른 시간, 돈 각도, 진하기. Place = 바닥 y, 중심에서 잰 거리, 그 각도에서 날이 닿는 끝, 휘두름의 처음(0)에서 끝(1).
struct VSIn { float2 Position : POSITION0; float4 Blade : TEXCOORD0; float4 Place : TEXCOORD1; };
struct VSOut { float4 Position : SV_POSITION; float2 World : TEXCOORD0; float4 Blade : TEXCOORD1; float4 Place : TEXCOORD2; };
VSOut MainVS(VSIn i)
{
    VSOut o;
    o.Position = mul(float4(i.Position, 0, 1), MatrixTransform);
    o.World = i.Position;
    o.Blade = i.Blade;
    o.Place = i.Place;
    return o;
}

float3 Noise(float3 p) { return tex3Dlod(NoiseSampler, float4(p, 0)).rgb - 0.5; }
float4 Ground(float2 world) { return tex2Dlod(GroundSampler, float4((world - Camera) / ViewSize, 0, 0)); }

// 앞에 선 몸과 벽이 가린다.
float Cover(float2 world, float floorY)
{
    float4 g = Ground(world);
    float y = (g.r * 65280.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
    return g.a < 0.5 || y <= floorY + 2.0 ? 1.0 : 0.0;
}

// 왕의 붉은 기운(Meteor.fx 와 같은 색)
float3 Royal(float t)
{
    float3 c = lerp(float3(0.075, 0.005, 0.008), float3(0.46, 0.026, 0.026), smoothstep(0.02, 0.34, t));
    c = lerp(c, float3(1.02, 0.145, 0.080), smoothstep(0.30, 0.64, t));
    return lerp(c, float3(1.42, 0.66, 0.42), smoothstep(0.68, 1.0, t));
}

// 날이 지나간 자리. 결은 도는 쪽을 따라 길게 뻗고, 저마다 다른 때에 식어 끊어진다.
float4 ArcPS(VSOut i) : COLOR0
{
    float u = i.Blade.x, age = i.Blade.y, turned = i.Blade.z;
    clip(min(age, age - Since));
    float cover = Cover(i.World, i.Place.x) * i.Blade.w;
    clip(cover - 0.004);
    float r = i.Place.y, outer = i.Place.z - r;
    float ends = smoothstep(0.0, 0.14, i.Place.w) * smoothstep(1.0, 0.80, i.Place.w);
    float3 broad = Noise(float3(r * 0.0085, turned * 0.32, Seed * 7.0));
    float3 grain = Noise(float3(r * 0.0360 + broad.r * 0.45, turned * 0.52, Seed * 3.0));
    float3 fine = Noise(float3(r * 0.0900 + grain.g * 0.6, turned * 1.05, Seed * 5.0 + 0.4));

    float life = lerp(0.055, 0.215, saturate(0.42 + 1.3 * broad.g + 1.5 * grain.r + 0.25 * u));
    float x = age / life;
    float alive = 1.0 - smoothstep(0.30, 1.0, x);
    float strand = saturate(0.56 + 2.5 * grain.r + 1.9 * fine.r - 0.55 * smoothstep(0.0, 0.8, x) + 0.55 * exp(-age * 70.0));
    float body = alive * strand * smoothstep(-0.10, 0.34, u) * (0.45 + 0.55 * u);

    // 날 끝이 그은 가장자리. 굵기와 밝기가 결마다 달라 그어 놓은 선처럼 보이지 않는다.
    float lifted = outer - 2.5 - 9.0 * saturate(0.4 + 1.6 * broad.b) * smoothstep(0.0, 0.16, age);
    float rim = exp(-lifted * lifted / (2.0 + 16.0 * saturate(0.5 + 1.8 * grain.b))) * (1.0 - smoothstep(0.05, 0.20, age + 0.10 * fine.g)) * saturate(0.70 + 2.2 * grain.g + 1.2 * fine.b);
    float keen = exp(-age / 0.0055) * smoothstep(0.10, 0.75, u);

    float heat = saturate(0.44 * exp(-age * 20.0) + 0.13 + 1.15 * fine.g + 0.95 * grain.b) * saturate(0.25 + body);
    float3 c = Royal(heat) * body * 0.85 + rim * float3(0.92, 0.135, 0.082) + (rim * rim * exp(-age * 24.0) + 0.55 * keen * strand) * float3(0.95, 0.66, 0.46);
    float a = saturate(0.80 * body + 0.7 * rim + 0.5 * keen);
    return float4(c, a) * cover * ends * Power;
}

// 궤적 아래 바닥에 비친 붉은 빛
float4 CastPS(VSOut i) : COLOR0
{
    float u = i.Blade.x, age = i.Blade.y;
    clip(min(age, age - Since));
    clip(0.5 - Ground(i.World).a);
    float ends = smoothstep(0.0, 0.16, i.Place.w) * smoothstep(1.0, 0.78, i.Place.w);
    float3 n = Noise(float3(i.Place.y * 0.012, i.Blade.z * 0.6, Seed * 4.0));
    float near = smoothstep(0.0, 0.7, u) * smoothstep(1.0, 0.86, u) * exp(-age * 15.0) * saturate(0.75 + 1.4 * n.r);
    return float4(float3(0.60, 0.050, 0.034) * near * 0.42 * i.Blade.w * ends, 0.0);
}

// 뒤로 비치는 것을 비튼다(Distortion.fx 의 왜곡 지도: 네 채널 = +x, −x, +y, −y). 빛보다 오래 남아 갈라진 공기처럼 가라앉는다.
float4 BendPS(VSOut i) : COLOR0
{
    float u = i.Blade.x, age = i.Blade.y, turned = i.Blade.z;
    clip(min(age, age - Since));
    float cover = Cover(i.World, i.Place.x) * i.Blade.w;
    clip(cover - 0.004);
    float r = i.Place.y, outer = i.Place.z - r;
    float ends = smoothstep(0.0, 0.16, i.Place.w) * smoothstep(1.0, 0.78, i.Place.w);
    float3 broad = Noise(float3(r * 0.0075, turned * 0.45 - age * 0.9, Seed * 6.0));
    float3 grain = Noise(float3(r * 0.0210, turned * 0.90 - age * 1.6, Seed * 2.0));
    float fade = 1.0 - smoothstep(0.08, 0.36, age);
    // 가장자리는 둥근 유리의 테처럼 안팎을 반대로 민다.
    float k = saturate(outer / 62.0), lens = sin(k * 3.14159) * (1.0 - k);
    float2 away = normalize(i.World - Middle), along = normalize(float2(-away.y * 2.0, away.x * 0.5)) * Turn;
    float2 push = away * (1.25 * lens + 0.9 * broad.r) + along * (1.1 * exp(-age / 0.026) + 2.0 * broad.g + 0.9 * grain.r) * smoothstep(0.0, 0.45, u);
    push *= fade * lerp(0.35, 1.0, Power * 2.0 - 1.0) * smoothstep(0.0, 14.0, outer) * smoothstep(0.0, 0.25, u) * ends * cover;
    return float4(max(push.x, 0.0), max(-push.x, 0.0), max(push.y, 0.0), max(-push.y, 0.0));
}

technique Arc { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL ArcPS(); } };
technique Cast { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL CastPS(); } };
technique Bend { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL BendPS(); } };

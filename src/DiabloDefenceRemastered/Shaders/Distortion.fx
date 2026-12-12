// 열 왜곡·충격파(2026-11-29 사용자 "열 왜곡·충격파 넣자" — Distortion.cs).
// 왜곡 지도(WorldRT 의 1/Div, 더하기 혼합): 부호 있는 밀림을 네 채널로 — R = +x, G = −x, B = +y, A = −y(각 0..1 = 0..MaxPx 월드 px).
// Heat: 빛 하나 위 사각형 — 위로 흐르는 잡음 두 겹을 밀림으로, 아래(불꽃 자리)가 세고 위로 옅어지는 타원 안에서만.
// Wave: 이펙트 하나 둘레 사각형 — 바닥에 누운 타원 고리(y 를 2배로 봄)가 Progress 만큼 퍼지고, 고리 띠에서 바깥으로 민다.
// Apply: WorldRT 사본을 왜곡 지도만큼 비틀어 읽는다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float Time;          // 초
float Strength;      // 0..1(이 원천의 세기 — 이미 MaxPx 로 나눈 값)
float WaveRadius;    // 안개·먼지와 공유하는 현재 반경
float2 WaveSize;     // 충격파 사각형 반지름(월드 px, x = 고리 끝 반지름, y = 그 절반)
float WaveWidth;     // 고리 띠 두께(월드 px)
float2 MaxUv;        // Apply: 채널 1 = 이만큼 uv

texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state
{
    Texture = <SpriteTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

texture DistortTexture;
sampler2D DistortSampler : register(s1) = sampler_state
{
    Texture = <DistortTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Tex : TEXCOORD0;
    float2 World : TEXCOORD1;
};

VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 tex : TEXCOORD0)
{
    VSOut o;
    o.Position = mul(position, MatrixTransform);
    o.Color = color;
    o.Tex = tex;
    o.World = position.xy;
    return o;
}

float Hash(float2 p)
{
    return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
}

float Noise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = Hash(i), b = Hash(i + float2(1, 0)), c = Hash(i + float2(0, 1)), d = Hash(i + float2(1, 1));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

float4 Pack(float2 v)
{
    return float4(max(v.x, 0.0), max(-v.x, 0.0), max(v.y, 0.0), max(-v.y, 0.0));
}

float4 HeatPS(VSOut input) : COLOR0
{
    // Tex: x 0..1 가로, y 0(위)..1(아래 — 불꽃 자리)
    float2 c = input.Tex * 2.0 - 1.0;
    float mask = saturate(1.0 - dot(c, c));
    mask *= mask * lerp(0.35, 1.0, input.Tex.y);
    // 월드에 붙은 무늬가 위로 흐름(아지랑이) — 가로로 촘촘, 세로로 길게
    float2 q = input.World * float2(0.11, 0.06) + float2(0.0, Time * 2.4);
    float nx = Noise(q) - 0.5;
    float ny = Noise(q * 1.7 + float2(5.2, 1.3) + float2(0.0, Time * 1.3)) - 0.5;
    return Pack(float2(nx * 2.0, ny * 1.2) * mask * Strength * input.Color.a);
}

float4 WavePS(VSOut input) : COLOR0
{
    float2 d = (input.Tex * 2.0 - 1.0) * WaveSize;     // 가운데부터(월드 px)
    float2 g = float2(d.x, d.y * 2.0);                 // 바닥 평면(등각 y 2배)
    float r = length(g);
    float k = (r - WaveRadius) / WaveWidth;
    if (abs(k) >= 1.0 || r < 1e-3)
        return float4(0, 0, 0, 0);
    // 띠 안: 앞쪽은 밖으로, 뒤쪽은 안으로(굴절 테 — 가운데가 0)
    float amp = sin(k * 3.14159) * sqrt(1.0 - abs(k));
    float2 dir = normalize(float2(g.x, g.y * 0.5));
    float angle = atan2(g.y, g.x);
    float open = tex2Dlod(SpriteSampler, float4(angle/6.2831853 + 0.5,0.5,0,0)).r;
    return Pack(-dir * amp * Strength * open);
}

float4 ApplyPS(VSOut input) : COLOR0
{
    float4 m = tex2D(DistortSampler, input.Tex);
    float2 off = float2(m.r - m.g, m.b - m.a) * MaxUv;
    return tex2D(SpriteSampler, input.Tex + off);
}

technique Heat
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL HeatPS();
    }
};

technique Wave
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL WavePS();
    }
};

technique Apply
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL ApplyPS();
    }
};

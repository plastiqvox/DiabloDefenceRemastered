// 불 주문 재질(2026-11-29): 고온 머리는 고정하고 꼬리의 출렁임·불길 말림·가는 불꽃의 소멸과 재생을 연속적으로 보인다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float FlowTime;
float Seed;
float Turbulence;
float Casting;
float Emission;
texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state
{
    Texture = <SpriteTexture>;
    MinFilter = Linear; MagFilter = Linear;
    AddressU = Clamp; AddressV = Clamp;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Tex : TEXCOORD0;
};
VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 uv : TEXCOORD0)
{
    VSOut o;
    o.Position = mul(position, MatrixTransform);
    o.Color = color;
    o.Tex = uv;
    return o;
}

float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
float Noise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(Hash(i), Hash(i + float2(1,0)), f.x), lerp(Hash(i + float2(0,1)), Hash(i + 1), f.x), f.y);
}

float4 CastPS(VSOut i)
{
    float2 uv = i.Tex;
    float height = saturate((0.84 - uv.x) / 0.84);
    float t = FlowTime;
    // 밑동은 고정하고 위로 갈수록 좌우로 갈라지는 혀를 만든다. 시간은 실제 초 단위다.
    float sway = sin(height * 9.0 - t * 11.0 + Seed) * 0.17
               + sin(height * 17.0 - t * 16.0 + Seed * 1.7) * 0.06;
    uv.y += sway * height;
    uv.x += sin(uv.y * 12.0 + t * 13.0 + Seed) * height * 0.035;

    // 원화의 결을 계속 위로 흘린다. 두 위상을 교차 합성해 좌표가 되감길 때 튀지 않게 한다.
    float phase = frac(t * 1.8 + Seed);
    float other = frac(phase + 0.5);
    float2 a = uv + float2(phase * 0.40 * height, 0);
    float2 b = uv + float2(other * 0.40 * height, 0);
    float blend = abs(phase * 2.0 - 1.0);
    float4 c = lerp(tex2D(SpriteSampler, a), tex2D(SpriteSampler, b), blend);

    // 낮은 곳에서 생긴 불의 마디가 위로 지나가며 가는 혀를 끊었다 다시 만든다.
    float flow = Noise(float2(height * 8.0 - t * 10.0, i.Tex.y * 9.0 + Seed));
    float tongues = lerp(0.12, 1.0, smoothstep(0.24, 0.68, flow));
    float tip = 0.055 + 0.035 * sin(t * 12.0 + i.Tex.y * 13.0 + Seed);
    float edge = smoothstep(0.025, 0.20, c.a);
    c *= edge * smoothstep(tip, tip + 0.10, i.Tex.x) * lerp(1.0, tongues, smoothstep(0.03, 0.35, height));
    if (Emission > 0.5)
    {
        float heat = smoothstep(0.12, 0.72, max(c.r, max(c.g, c.b)));
        c.rgb *= heat * 0.20;
        c.a = 0;
    }
    return c * i.Color;
}

float4 MainPS(VSOut i) : COLOR0
{
    if (Casting > 0.5) return CastPS(i);
    float2 uv = i.Tex;
    float broad = saturate((Turbulence - 0.65) / 0.35);
    float t = FlowTime * lerp(4.6, 3.2, broad) + Seed;
    float n = Noise(float2(uv.x * 6.0 - t, uv.y * 4.0 + Seed));
    float fine = Noise(float2(uv.x * 17.0 - t * 1.7, uv.y * 11.0 + t * 0.35));
    float anchored = sin(saturate(uv.x) * 3.14159265);
    // 진행 방향의 머리(원점 U=0.84)는 흔들지 않는다. 낮은 온도의 꼬리·중간 불길만 큰 물결과 작은 결을 섞는다.
    float tail = 1.0 - smoothstep(0.66, 0.88, uv.x);
    float wave = sin(uv.x * 15.0 - t * 3.2);
    float roll = sin(t * 2.3 - uv.x * 6.0) * broad * 0.16 * anchored;
    float2 curl = float2(-(uv.y - 0.5), uv.x - 0.55) * roll;
    uv.y += ((n - 0.5) * 0.28 + wave * 0.065 + (fine - 0.5) * 0.035) * Turbulence * anchored * tail;
    uv.x += ((fine - 0.5) * 0.055 + sin(uv.y * 13.0 - t * 2.4) * 0.020) * anchored * tail;
    uv += curl * tail;
    float4 c = tex2D(SpriteSampler, uv);
    // 낮은 알파의 생성 배경·넓은 후광을 줄이고 불꽃의 얇은 가장자리를 남긴다.
    float edge = smoothstep(0.025, 0.20, c.a);
    // 어두운 가장자리의 가는 혀는 흐르며 끊겼다가 다시 난다. 밝은 심 전체를 점멸시키지 않는다.
    float heatCore = smoothstep(0.32, 0.85, max(c.r, max(c.g, c.b)));
    float breakup = lerp(0.50, 1.0, smoothstep(0.23, 0.72, fine));
    float flicker = 0.94 + 0.06 * sin(t * 5.0 + uv.x * 14.0);
    c *= edge * lerp(breakup, 1.0, max(heatCore, 1.0 - tail));
    c.rgb *= flicker;
    if (Emission > 0.5)
    {
        float heat = smoothstep(0.12, 0.72, max(c.r, max(c.g, c.b)));
        c.rgb *= heat * 0.38;
        c.a = 0;
    }
    return c * i.Color;
}

technique Fire
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};

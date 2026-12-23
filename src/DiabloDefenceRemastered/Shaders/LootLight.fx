// 바닥에 떨어진 전리품이 내는 빛.
// Beam: 신화급 전리품의 빛기둥. 물건이 바닥에 닿는 순간 발밑에서 솟아올라, 먼지가 떠다니는 가는 빛으로 남는다.
// Liquid: 병 속 약액의 빛. 약액만 켜고 구운 그림을 어둠 위에 더한다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float2 Camera, ViewSize, Foot;
float Time, Age, Seed, Height, Occlude, Strength;
texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state { Texture = <SpriteTexture>; };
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
    float2 World : TEXCOORD0;
    float2 Uv : TEXCOORD1;
};
VSOut MainVS(float4 p : POSITION0, float4 color : COLOR0, float2 uv : TEXCOORD0)
{
    VSOut o;
    o.Position = mul(p, MatrixTransform);
    o.Color = color;
    o.World = p.xy;
    o.Uv = uv;
    return o;
}

float3 Noise(float3 p) { return tex3Dlod(NoiseSampler, float4(p, 0)).rgb; }

// 이 픽셀에 서 있는 것이 물건의 발보다 얼마나 앞에 있는지(월드 px). 물건보다 앞에 선 유닛과 벽은 빛을 가린다.
float Front(float2 world)
{
    if (Occlude < .5) return -10000;
    float4 g = tex2Dlod(GroundSampler, float4((world - Camera) / ViewSize, 0, 0));
    return g.a > .5 ? (g.r * 65280 + g.g * 255) / 16 - 512 + Camera.y - Foot.y : -10000;
}

float4 BeamPS(VSOut i) : COLOR0
{
    float2 p = i.World - Foot;
    float front = Front(i.World);
    float open = 1 - step(2, front);
    // 물건 그림이 놓인 픽셀. 기둥은 물건 뒤에서 솟아야 책과 병의 모양이 남는다.
    float self = 1 - step(1, abs(front));

    float up = -p.y;
    float flash = exp(-Age * 5.2);
    float reach = Height * (1 - exp(-Age * 8.5));
    float h = saturate(up / max(reach, 1));
    float3 tint = i.Color.rgb;
    float3 hot = lerp(tint, float3(1, .95, .86), .52);

    // 연기처럼 천천히 오르는 결. 좁은 결은 빛살로, 넓은 결은 짙고 옅은 구간으로 읽힌다.
    float3 slow = Noise(float3(p.x * .021 + Seed, up * .0062 - Time * .085, Time * .045));
    float3 fine = Noise(float3(p.x * .115 + Seed * 3.1, up * .0085 - Time * .19, Time * .07 + .4));
    float sway = (slow.g - .5) * 5.5 * h;
    float x = p.x + sway;

    float rise = smoothstep(-1.5, 3, up);
    float fade = pow(1 - h, 1.35) * rise;
    float wide = 1 + .9 * h + .8 * flash;                 // 위로 갈수록 풀어지고, 켜질 때 한 번 부푼다
    float core = exp(-x * x / (1.5 * wide * wide));
    float shaft = exp(-x * x / (21 * wide * wide));
    float veil = exp(-abs(x) / (8.5 * wide));
    float ray = .42 + 1.15 * smoothstep(.34, .74, fine.r);
    float drift = .55 + .9 * smoothstep(.30, .72, slow.r);
    float breath = .93 + .07 * sin(Time * 1.7 + Seed * 9);
    float3 col = hot * core * (.44 + .8 * flash) * (.6 + .6 * drift)
               + tint * shaft * ray * (.44 + .55 * flash)
               + tint * veil * drift * (.18 + .2 * flash);
    col *= fade * breath * (1 - .90 * self);

    // 바닥에 고인 빛. 돌바닥 위로 번진 먼지에 결이 생기고, 떨어진 순간에는 고리 하나가 퍼져 나간다.
    float2 q = float2(p.x, p.y * 2);
    float d = length(q);
    float2 dir = q / max(d, .001);
    float3 dust = Noise(float3(dir * .33 + Seed, Time * .05));
    float pool = exp(-d * d / 330) * .13 + exp(-d / (11 + 15 * dust.g)) * .20 * smoothstep(.25, .75, dust.r);
    float r = 7 + 62 * (1 - exp(-Age * 4.6));
    float w = 2.2 + 9 * (1 - flash);
    float wave = exp(-(d - r) * (d - r) / (w * w)) * flash * (.55 + .9 * dust.b);
    col += (tint * pool * (1 + 1.2 * flash) + hot * wave * .5) * smoothstep(0, .05, Age) * (1 - .82 * self);

    // 빛 속을 떠오르는 티끌. 크기와 빠르기가 저마다 다르고 기둥 밖으로 조금씩 흘러 나간다.
    [unroll] for (int k = 0; k < 11; ++k)
    {
        float rate = .13 + .035 * (k % 4);
        float life = frac(Time * rate + k * .618 + Seed);
        float a = k * 2.4 + Seed * 6 + Time * (.35 + .1 * (k % 3));
        float2 at = float2(sin(a) * (4 + 1.4 * (k % 5) + 7 * life), -life * (46 + 9 * (k % 6)) + cos(a) * 2);
        float2 m = p - at;
        float size = .8 + .35 * (k % 3);
        float mote = exp(-dot(m, m) / size) * .85 + exp(-dot(m, m) / 11) * .13;
        float twinkle = .6 + .4 * sin(Time * (3 + k % 4) + k);
        col += hot * mote * sin(life * 3.14159) * twinkle * smoothstep(.1, .7, Age);
    }

    float edge = 1 - smoothstep(.82, 1, abs(p.x) / 72);
    return float4(col * open * edge * i.Color.a, 0);
}

float4 LiquidPS(VSOut i) : COLOR0
{
    // 병이 멈춘 뒤에도 약이 살아 있도록 밝은 결이 속에서 천천히 휘돈다.
    float2 p = i.World - Foot;
    float3 a = Noise(float3(p * .052 + Seed, Time * .10));
    float3 b = Noise(float3(p * .105 + (a.rg - .5) * .5 + Seed * 2.3, Time * .17 + .5));
    float vein = smoothstep(.42, .72, b.r);
    float swirl = .26 + .34 * smoothstep(.30, .70, a.b) + .62 * vein;
    float3 light = tex2D(SpriteSampler, i.Uv).rgb;
    // 밝은 약은 원색 그대로 두지 않고 조금 바랜 빛깔로, 가장 밝은 결은 옅은 온색으로 푼다.
    float hot = max(light.r, max(light.g, light.b));
    light = lerp(light, hot * float3(1, .84, .74), .20 * hot);
    light = (light * swirl + float3(.95, .86, .72) * hot * hot * vein * .42) * Strength;
    return float4(light * (1 - step(2, Front(i.World))) * i.Color.a, 0);
}

technique Beam { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL BeamPS(); } };
technique Liquid { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL LiquidPS(); } };

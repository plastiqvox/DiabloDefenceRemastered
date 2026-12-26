// 고정 배경·원래 몸·투명 망토를 합성한다. 시간에 따라 UV가 변하는 것은 망토 샘플뿐이다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float2 TextureSize;
float Time;

texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state { Texture = <SpriteTexture>; };
texture CleanPlate;
sampler2D PlateSampler : register(s1) = sampler_state { Texture = <CleanPlate>; };
texture CapeLayer;
sampler2D CapeSampler : register(s2) = sampler_state { Texture = <CapeLayer>; };
texture CastingPose;
sampler2D CastingSampler : register(s3) = sampler_state { Texture = <CastingPose>; };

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

// 시전 원화에서 들어 올린 팔과 반사광, 원래 손이 가렸던 망토만 가져온다.
float ArmMask(float2 p)
{
    float palm = length((p - float2(1327, 304)) / float2(99, 102));
    float sleeve = length((p - float2(1361, 327)) / float2(66, 102));
    float lowered = length((p - float2(1361, 422)) / float2(51, 118));
    return 1.0 - smoothstep(0.80, 1.0, min(min(palm, sleeve), lowered));
}

float4 MainPS(VSOut input) : COLOR0
{
    float2 p = input.Tex * TextureSize;
    float4 original = tex2D(SpriteSampler, input.Tex);
    if (p.x > 1228.0 && p.x < 1427.0 && p.y > 202.0 && p.y < 540.0)
        original = lerp(original, tex2D(CastingSampler, input.Tex), ArmMask(p));
    if (p.x < 1320.0 || p.x > 1600.0 || p.y < 120.0 || p.y > 800.0)
        return original * input.Color;

    // 오른쪽 팔꿈치와 허리의 책, 장화 바깥에서만 망토를 갈아 끼운다.
    float edge = 1332.0 + 76.0 * smoothstep(190.0, 278.0, p.y)
                        - 54.0 * smoothstep(352.0, 445.0, p.y)
                        - 26.0 * smoothstep(480.0, 560.0, p.y);
    float patch = smoothstep(edge, edge + 36.0, p.x) * smoothstep(140.0, 177.0, p.y);
    patch *= (1.0 - smoothstep(1584.0, 1600.0, p.x)) * (1.0 - smoothstep(768.0, 800.0, p.y));

    // 바람이 어깨부터 깃을 따라 전달된다. 위쪽 깃은 위아래로 들리고 긴 밑단은 옆으로 쏠린다.
    float hem = smoothstep(420.0, 740.0, p.y);
    float reach = smoothstep(edge + 10.0, 1560.0 - 208.0 * hem, p.x);
    float span = (p.x - 1320.0) * 0.008 + (p.y - 170.0) * 0.007;
    float phase = Time * 1.85 - span;
    float gust = 0.8 + 0.2 * sin(Time * 0.78);
    float lift = sin(phase) + 0.22 * sin(Time * 3.6 - 2.1 * span + p.y * 0.024);
    float sway = sin(phase - 0.85) + 0.15 * sin(Time * 3.1 - span);
    float2 drift = float2(lerp(3.8, 12.0, hem) * sway, lerp(11.0, 3.0, hem) * lift) * reach * gust;

    float4 cloth = tex2D(CapeSampler, (p - drift) / TextureSize);
    cloth.rgb *= 1.0 + 0.055 * reach * gust * cos(phase);
    float4 plate = tex2D(PlateSampler, input.Tex);
    return lerp(original, cloth + plate * (1.0 - cloth.a), patch) * input.Color;
}

technique Sprite
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};

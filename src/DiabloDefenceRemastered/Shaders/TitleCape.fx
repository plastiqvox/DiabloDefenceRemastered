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

float4 MainPS(VSOut input) : COLOR0
{
    float2 p = input.Tex * TextureSize;
    float4 original = tex2D(SpriteSampler, input.Tex);
    if (p.x < 880.0 || p.x > 1170.0 || p.y < 280.0 || p.y > 805.0)
        return original * input.Color;

    // 팔·몸 앞쪽은 원래 그림을 유지한다. 망토 뿌리는 원화와 부드럽게 잇는다.
    float bodyEdge = lerp(1104.0, 1152.0, smoothstep(355.0, 415.0, p.y));
    float rear = 1.0 - smoothstep(bodyEdge - 1.0, bodyEdge + 1.0, p.x);
    float root = smoothstep(310.0, 355.0, p.y);
    float patch = smoothstep(890.0, 915.0, p.x) * (1.0 - smoothstep(1140.0, 1160.0, p.x));
    patch *= root * (1.0 - smoothstep(775.0, 800.0, p.y)) * rear;
    float4 plate = tex2D(PlateSampler, input.Tex);
    float4 fixedBackground = lerp(original, plate, patch);

    // 원래의 이동 범위는 유지하되 배경에는 적용하지 않는다.
    float fall = saturate((p.y - 370.0) / 190.0);
    float center = lerp(1095.0, 1034.0, fall);
    float halfWidth = lerp(36.0, 94.0, fall);
    float across = 1.0 - smoothstep(0.65, 1.1, abs(p.x - center) / halfWidth);
    float hanging = smoothstep(350.0, 455.0, p.y) * (1.0 - smoothstep(680.0, 735.0, p.y));
    float bodyLock = 1.0 - smoothstep(1098.0, 1130.0, p.x);
    float mask = across * hanging * bodyLock;

    // 위에서 아래로 전해지는 큰 물결에 작은 바람을 겹친다. 시간에 따라 끊김 없이 이어진다.
    float phase = Time * 1.65 - (p.y - 350.0) * 0.027;
    float gust = 0.82 + 0.18 * sin(Time * 0.73);
    float wave = sin(phase) + 0.24 * sin(phase * 2.1 + p.x * 0.025);
    float freeEnd = lerp(0.3, 1.0, saturate((p.y - 365.0) / 300.0));
    float2 drift = float2(4.5 * wave, 1.3 * sin(phase + 0.9)) * mask * gust * freeEnd;
    float4 cloth = tex2D(CapeSampler, (p - drift) / TextureSize);
    cloth *= root * rear;
    cloth.rgb *= 1.0 + 0.012 * mask * sin(phase + 0.5);
    return (cloth + fixedBackground * (1.0 - cloth.a)) * input.Color;
}

technique Sprite
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};

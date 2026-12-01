// 파이어볼트 비행 재질: 원래 머리는 고정하고 꼬리의 실제 연속 그림을 교차 합성한다. UV 왜곡은 쓰지 않는다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float Animated, FrameBlend;
float4 FrameRect, NextFrameRect;
float Emission;
texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state
{
    Texture = <SpriteTexture>;
    MinFilter = Linear; MagFilter = Linear;
    AddressU = Clamp; AddressV = Clamp;
};
texture AnimationTexture;
sampler2D AnimationSampler : register(s1) = sampler_state
{
    Texture = <AnimationTexture>;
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

float4 MainPS(VSOut i) : COLOR0
{
    float2 uv = i.Tex;
    float4 c = tex2D(SpriteSampler, uv);
    if (Animated > 0.5)
    {
        float4 current = tex2D(AnimationSampler, FrameRect.xy + uv * FrameRect.zw);
        float4 next = tex2D(AnimationSampler, NextFrameRect.xy + uv * NextFrameRect.zw);
        // U=0.78보다 앞은 원래 머리 재질만 쓴다. 꼬리의 갈라짐·소멸은 16장의 서로 다른 그림에서 나온다.
        float tail = 1.0 - smoothstep(0.60, 0.78, uv.x);
        c = lerp(c, lerp(current, next, FrameBlend), tail);
    }
    // 낮은 알파의 생성 배경·넓은 후광을 줄이고 불꽃의 얇은 가장자리를 남긴다.
    float edge = smoothstep(0.025, 0.20, c.a);
    c *= edge;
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

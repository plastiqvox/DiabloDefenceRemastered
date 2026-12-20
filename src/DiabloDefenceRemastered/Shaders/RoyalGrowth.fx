// 왕묘 침식용 젖은 살결. 결은 표면을 따라 휘고 점막만 그 위를 느리게 흐른다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float4 RoomDepth; // 최소 깊이, 깊이 범위 역수, 방 높이 + 16, 카메라 y
float PhaseAge;
texture SkinTexture;
sampler2D SkinSampler : register(s0) = sampler_state
{
    Texture = <SkinTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Clamp; AddressV = Clamp;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Surface : TEXCOORD0;
    float3 UV : TEXCOORD1;
};

VSOut MainVS(float4 pos : POSITION0, float4 data : COLOR0, float2 uv : TEXCOORD0)
{
    VSOut o;
    // 정점 z에는 촉수가 붙은 벽면을 따라 달라지는 바닥 y를 넣는다.
    float ground = max(pos.y, pos.z);
    float depth = -.6123724 * (ground - RoomDepth.z) / 16 - .5 * (ground - pos.y) / 39.19;
    pos.z = saturate((depth - RoomDepth.x) * RoomDepth.y);
    o.Position = mul(pos, MatrixTransform);
    o.Surface = float4(data.xy * 2 - 1, data.z, data.w);
    o.UV = float3(uv, ground - RoomDepth.w);
    return o;
}

float3 Membrane(VSOut i, out float2 skin, out float wet)
{
    float bulb = step(1.5, i.UV.x);
    float u = i.UV.x - 2 * bulb, v = i.UV.y;
    float phase = i.Surface.z * 6.283185;
    float2 axis = i.Surface.xy;
    float curl = sin(5 * u + phase + .49 * sin(PhaseAge * 1.32 + phase - 6 * u));
    // 뒤틀릴 때 안쪽 빨판이 보인다. 뿌리의 결절에는 가장자리의 살결만 입힌다.
    float2 tex = float2(u, .52 + .235 * v + .265 * curl + .054 * sin(phase * 3));
    tex = lerp(tex, float2(.32 * u + .55 * i.Surface.z, .139 + .114 * v), bulb);
    float4 detail = tex2D(SkinSampler, tex);
    skin = detail.ba;
    float2 slope = (detail.rg * 2 - 1) * (1 - .6 * bulb);
    float flow = 13 * u - 1.55 * PhaseAge + phase + .8 * curl;
    float channel = v + .16 * sin(flow) + .08 * curl;
    float ridge = sin(12 * channel + phase + 1.3 * sin(5 * u + phase));
    wet = saturate(.43 + .31 * sin(flow + 3 * v) + .17 * ridge + .31 * skin.x) * (1 - skin.y);
    float side = clamp(v + (1 - v * v) * (.07 * ridge + .08 * sin(flow) + .66 * slope.y), -1, 1);
    float along = clamp((2 * u - 1) * bulb + .55 * slope.x, -1, 1);
    float2 xy = axis * side * sqrt(saturate(1 - along * along)) + float2(axis.y, -axis.x) * along;
    return float3(xy, sqrt(saturate(1 - dot(xy, xy))));
}

float4 SkinPS(VSOut i) : COLOR0
{
    float v = i.UV.y, opacity = i.Surface.w;
    if (i.UV.x > 3.5)
    {
        float u = i.UV.x - 4;
        float glint = 1 - smoothstep(.0, .09, abs(u - i.Surface.z));
        float filament = 1 - smoothstep(.0, .72, abs(v + .23));
        float alpha = opacity * (.36 + .4 * filament + .19 * glint) * (1 - smoothstep(.64, 1, abs(v)));
        return float4(float3(.43,.17,.15) + float3(.52,.55,.5) * filament * (.72 + glint), 1) * alpha;
    }
    float2 skin;
    float wet;
    float3 n = Membrane(i, skin, wet);
    float3 meat = lerp(float3(.078,.011,.053), float3(.46,.135,.18), saturate(1.53 * skin.x));
    meat = lerp(meat, float3(.73,.45,.42), smoothstep(.58,1,skin.x));
    float light = saturate(dot(n, float3(-.32, -.62, .716)));
    float glaze = saturate(dot(n, float3(-.29, -.51, .809)));
    float rim = pow(1 - n.z, 3) * saturate(.4 - n.y);
    float shine = (.15 * pow(glaze, 9) + .96 * pow(glaze, 68) + .42 * rim) * (.12 + wet);
    // 얇은 점막의 반대쪽 가장자리에도 끊어지는 반사광을 남긴다.
    float film = saturate(dot(n, float3(.66, -.22, .718)));
    shine += .66 * pow(film, 46) * wet + .24 * wet * wet * (1 - smoothstep(.02,.18,abs(v + .56)));
    float3 color = meat * (.28 + .25 * n.z + .51 * light);
    color += float3(.53, .86, 1) * shine;
    color *= 1 - .86 * skin.y;
    return float4(color, 1) * opacity;
}

float4 GroundPS(VSOut i) : COLOR0
{
    clip(min(3.5 - i.UV.x, i.Surface.w - .5));
    float v = clamp((i.UV.z + 512) * 16, 0, 65535);
    float hi = floor(v / 256);
    return float4(hi / 255, (v - hi * 256) / 255, 0, 1);
}

float4 NormalPS(VSOut i) : COLOR0
{
    clip(min(3.5 - i.UV.x, i.Surface.w - .5));
    float2 skin;
    float wet;
    float3 n = Membrane(i, skin, wet);
    // LightAdd의 감싸는 조명 규약. 점액이 모인 부분만 거칠기가 낮아진다.
    float3 world = float3(n.x, .5 * n.y + .8660254 * n.z, .5 * n.z - .8660254 * n.y);
    return float4(.5 + world * .25, .86 - .16 * wet);
}

technique Skin
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL SkinPS();
    }
};
technique Ground
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL GroundPS();
    }
};
technique Normal
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL NormalPS();
    }
};

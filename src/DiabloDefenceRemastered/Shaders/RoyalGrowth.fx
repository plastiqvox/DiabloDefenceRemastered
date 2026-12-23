// 왕묘를 침식한 촉수의 젖은 살결. TentacleMesh가 만든 3D 관에 구운 살결을 입히고 점막은 그 위를 느리게 흐른다.
// Skin·Ground·Normal: 배경 촉수의 색·바닥 y·법선 패스. Body*: 유닛보다 나중에 그리는 왕의 촉수. 바닥 y 버퍼와 견줘 앞에 선 유닛 뒤로 들어간다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform; // 카메라 공간(화면 x, y, 앞쪽 깊이) → 클립. 깊이는 3D 방과 같은 값이 나온다
float2 Camera, ViewSize;
float Time;
texture SkinTexture;
sampler2D SkinSampler : register(s0) = sampler_state
{
    Texture = <SkinTexture>;
    MinFilter = Anisotropic; MagFilter = Linear; MipFilter = Linear; MaxAnisotropy = 4;
    AddressU = Wrap; AddressV = Wrap;
};
texture GroundTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

struct VSIn
{
    float3 Position : POSITION0;
    float3 Normal : NORMAL0;
    float2 Skin : TEXCOORD0;
    float3 Tangent : TEXCOORD1;
    float4 Data : TEXCOORD2;
};
struct VSOut
{
    float4 Position : SV_POSITION;
    float3 World : TEXCOORD0;   // 화면 x, y, 바닥 y
    float3 Normal : TEXCOORD1;
    float3 Tangent : TEXCOORD2;
    float2 Skin : TEXCOORD3;
    float4 Data : TEXCOORD4;    // 뿌리→끝(2 = 점액, 4 = 그림자), 불투명도, 속불(점액이면 액적 자리), 독
};

VSOut MainVS(VSIn i)
{
    VSOut o;
    o.Position = mul(float4(i.Position, 1), MatrixTransform);
    o.World = float3(i.Position.xy, .4330127 * i.Position.z + .25 * i.Position.y);
    o.Normal = i.Normal;
    o.Tangent = i.Tangent;
    o.Skin = i.Skin;
    o.Data = i.Data;
    return o;
}

// 살결의 굴곡까지 넣은 법선. skin = (살빛, 빨판 구멍)
float3 Membrane(VSOut i, out float2 skin, out float wet)
{
    float3 n = normalize(i.Normal);
    float3 t = normalize(i.Tangent - n * dot(n, i.Tangent));
    float3 b = cross(t, n);
    float q = i.Skin.x, v = i.Skin.y;
    float4 detail = tex2D(SkinSampler, float2(q * .1591549, v));
    skin = detail.ba;
    // 타일 한 장보다 길게 흔들리는 얼룩. 살결이 되풀이되는 것을 감춘다.
    float blotch = sin(q * .71 + 1.9 * sin(q * .23 + 3 * v)) * sin(q * .37 - 6.283185 * v + 1.3);
    skin.x = saturate(skin.x + .13 * blotch - .05);
    float2 slope = detail.rg * 2 - 1;
    n = normalize(n + 1.15 * (t * slope.x + b * slope.y));
    float flow = .9 * q - 1.55 * Time + 2 * sin(6.283185 * v + .4 * q);
    wet = saturate(.46 + .27 * sin(flow) + .16 * sin(2.3 * q + 9 * v) + .30 * skin.x) * (1 - skin.y);
    return n;
}

float4 Shade(VSOut i)
{
    float opacity = i.Data.y;
    if (i.Data.x > 3)
    {
        float edge = 1 - i.Skin.y * i.Skin.y;
        return float4(0, 0, 0, opacity * edge * edge);
    }
    if (i.Data.x > 1.5)
    {
        float v = i.Skin.y;
        float glint = 1 - smoothstep(.0, .09, abs(i.Skin.x - i.Data.z));
        float filament = 1 - smoothstep(.0, .72, abs(v + .23));
        float alpha = opacity * (.36 + .4 * filament + .19 * glint) * (1 - smoothstep(.64, 1, abs(v)));
        return float4(float3(.43,.17,.15) + float3(.52,.55,.5) * filament * (.72 + glint), 1) * alpha;
    }
    float2 skin;
    float wet;
    float3 n = Membrane(i, skin, wet);
    float3 meat = lerp(float3(.078,.011,.053), float3(.46,.135,.18), saturate(1.53 * skin.x));
    meat = lerp(meat, float3(.73,.45,.42), smoothstep(.58, 1, skin.x));
    // 힘이 들어가면 피가 몰린다. 독주머니는 얇은 막 너머로 비친다.
    meat = lerp(meat, meat * float3(1.5, .92, .8) + float3(.05, 0, 0), i.Data.z);
    meat = lerp(meat, float3(.52,.60,.16), .85 * i.Data.w);
    float light = saturate(dot(n, float3(-.32, -.62, .716)));
    float glaze = saturate(dot(n, float3(-.29, -.51, .809)));
    float rim = pow(1 - saturate(n.z), 3) * saturate(.4 - n.y);
    float shine = (.15 * pow(glaze, 9) + .96 * pow(glaze, 68) + .42 * rim) * (.12 + wet);
    // 얇은 점막의 반대쪽 가장자리에도 끊어지는 반사광을 남긴다.
    float film = saturate(dot(n, float3(.66, -.22, .718)));
    shine += .5 * pow(film, 46) * wet;
    float3 color = meat * (.24 + .27 * saturate(n.z) + .55 * light);
    color += float3(.53, .86, 1) * shine;
    color *= 1 - .84 * skin.y;
    // 살에서 돋아난 뿌리 둘레는 그늘진다.
    color *= .5 + .5 * smoothstep(-.02, .11, i.Data.x);
    return float4(color, 1) * opacity;
}

float4 SkinPS(VSOut i) : COLOR0 { return Shade(i); }

// 바닥 y 버퍼에는 방과 유닛, 촉수 자신이 찍혀 있다. 더 앞에 선 것이 있는 픽셀은 버린다.
void Behind(VSOut i)
{
    float4 g = tex2D(GroundSampler, (i.World.xy - Camera) / ViewSize);
    float front = (g.r * 65280 + g.g * 255) / 16 - 512 + Camera.y;
    clip(g.a > .5 ? i.World.z + 1.5 - front : 1);
}

float4 BodyPS(VSOut i) : COLOR0
{
    Behind(i);
    return Shade(i);
}

float4 Ground(VSOut i)
{
    clip(min(1.5 - i.Data.x, i.Data.y - .5));
    float v = clamp((i.World.z - Camera.y + 512) * 16, 0, 65535);
    float hi = floor(v / 256);
    return float4(hi / 255, (v - hi * 256) / 255, 0, 1);
}

float4 GroundPS(VSOut i) : COLOR0 { return Ground(i); }
float4 BodyGroundPS(VSOut i) : COLOR0
{
    Behind(i);
    return Ground(i);
}

float4 Facing(VSOut i)
{
    clip(min(1.5 - i.Data.x, i.Data.y - .5));
    float2 skin;
    float wet;
    float3 n = Membrane(i, skin, wet);
    // LightAdd의 감싸는 조명 규약. 점액이 모인 부분만 거칠기가 낮아진다.
    float3 world = float3(n.x, .5 * n.y + .8660254 * n.z, .5 * n.z - .8660254 * n.y);
    return float4(.5 + world * .25, .86 - .16 * wet);
}

float4 NormalPS(VSOut i) : COLOR0 { return Facing(i); }
float4 BodyNormalPS(VSOut i) : COLOR0
{
    Behind(i);
    return Facing(i);
}

// 적의 최소 밝기를 받을 자리(LightRenderer ④).
float4 MaskPS(VSOut i) : COLOR0
{
    Behind(i);
    return i.Data.y;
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
technique Body
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL BodyPS();
    }
};
technique BodyGround
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL BodyGroundPS();
    }
};
technique BodyNormal
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL BodyNormalPS();
    }
};
technique Mask
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MaskPS();
    }
};

// 림라이트(2026-11-29 사용자 "림라이트 추가" — 셰이더 빛일 때, RimLight.cs).
// 유닛 그림 하나 × 빛 하나마다 그린다(더하기 혼합, 빛 지도 곱한 뒤): 몸 픽셀에서 빛 쪽(화면 방향 LightDir)으로 RimPixels 안에 빈 칸이 있으면
// 그 픽셀은 빛을 받는 가장자리 — 빈 표본이 많을수록(가장자리에 가까울수록) 밝다. 색 = 정점 색(CPU 가 빛 색 × 감쇠로 셈).
// 원작 구운 그림자 같은 반투명 픽셀은 몸으로 치지 않는다. 원본 사각형 밖은 빈 칸(아틀라스 옆 그림을 읽지 않게).
// 그 픽셀에 보이는 면의 바닥 y(GroundTexture)가 이 유닛 발 y 보다 앞이면 버린다 — 벽·앞 유닛에 가린 몸에 테가 비치지 않게.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;   // 월드 px → 클립
float2 Camera;              // 월드 px
float2 ViewSize;            // 월드 px
float2 SrcMin;              // 원본 사각형(텍스처 uv)
float2 SrcMax;
float2 LightDir;            // 화면 방향(단위 벡터, y 아래로)
float RimPixels;            // 테 두께(타깃 px)
float FootY;                // 이 유닛 발 y(월드 px)
float Time;
float PhaseSeed;
float Discharge;
float GhoulGlow;
float2 BurnAnchor;

texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state
{
    Texture = <SpriteTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

texture GroundTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

// 보스 화상에만 쓰는 화염 주문의 입체 잡음.
texture3D NoiseVolume;
sampler3D NoiseSampler : register(s2) = sampler_state
{
    Texture = <NoiseVolume>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Wrap; AddressV = Wrap; AddressW = Wrap;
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

float GroundY(float4 g)
{
    return (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
}

// 몸 정도(0..1): 원본 사각형 밖 0, 반투명(그림자) 픽셀 0
float Body(float2 uv)
{
    float inside = step(SrcMin.x, uv.x) * step(SrcMin.y, uv.y) * step(uv.x, SrcMax.x) * step(uv.y, SrcMax.y);
    return inside * saturate((tex2Dlod(SpriteSampler, float4(uv, 0, 0)).a - 0.55) / 0.35);
}

float4 RimPS(VSOut input) : COLOR0
{
    // 타깃 1px 당 uv(그림 확대와 상관없이 테 두께가 화면에서 같게)
    float2 step1 = float2(ddx(input.Tex.x), ddy(input.Tex.y)) * RimPixels;
    float a = Body(input.Tex);
    float2 off = LightDir * step1;
    float empty = (3.0 - Body(input.Tex + off * 0.34) - Body(input.Tex + off * 0.67) - Body(input.Tex + off)) / 3.0;
    float rim = a * empty;
    float2 screenUv = (input.World - Camera) / ViewSize;
    float4 g = tex2Dlod(GroundSampler, float4(screenUv, 0, 0));
    float surface = g.a > 0.5 ? GroundY(g) : input.World.y;
    if (surface > FootY + 2.0)
        rim = 0.0;
    return float4(input.Color.rgb * rim, 0);
}

// 그림의 현재 프레임에 고정한 좌표. 카메라와 몬스터가 움직여도 균열이 몸에서 미끄러지지 않는다.
float HashCell(float2 p)
{
    float3 h = frac(float3(p.xyx) * float3(0.1031, 0.11369, 0.13787));
    h += dot(h, h.yzx + 19.19);
    return frac((h.x + h.y) * h.z);
}

// 몸에 남는 숯불과 그 위로 짧게 피어나는 불길. 그림 칸 크기가 동작마다 달라져도 불씨의 크기는 일정하다.
float3 Smoulder(VSOut input, float body)
{
    float2 local = input.World - BurnAnchor;
    float3 bed = float3(local / 83.0, Time * 0.062) + PhaseSeed * 3.7;
    float3 coal = tex3Dlod(NoiseSampler, float4(bed, 0)).rgb;
    float3 flow = float3(local * float2(0.030, 0.012), Time * 0.31) + PhaseSeed * 7.9;
    flow.y += Time * 0.46;
    float3 curl = tex3Dlod(NoiseSampler, float4(flow, 0)).rgb - 0.5;
    float3 fire = tex3Dlod(NoiseSampler, float4(flow + curl * 0.23, 0)).rgb;

    // 위쪽 윤곽에서만 불끝이 조금 넘어간다. 아틀라스 경계와 벽 뒤는 그리지 않는다.
    float2 stepUV = float2(ddx(input.Tex.x) / ddx(input.World.x), ddy(input.Tex.y) / ddy(input.World.y));
    float2 rise = float2(curl.r * 6.0, 3.0 + fire.r * 11.0) * stepUV;
    float below = Body(input.Tex + rise * 0.24) * 0.44 + Body(input.Tex + rise * 0.56) * 0.35
                + Body(input.Tex + rise) * 0.21;
    float2 margin = min(input.Tex - SrcMin, SrcMax - input.Tex) / stepUV;
    float outside = (1.0 - body) * below * saturate(min(margin.x, margin.y) / 4.0);
    float skin = dot(tex2Dlod(SpriteSampler, float4(input.Tex, 0, 0)).rgb, float3(0.33,0.54,0.13));
    float fuel = coal.r * 0.69 + coal.g * 0.31;
    float heat = fuel * 0.46 + dot(fire, float3(0.21,0.21,0.12)) + outside * 0.06;
    float glow = smoothstep(0.50, 0.74, heat);
    float hot = smoothstep(0.59, 0.75, heat + (coal.b - 0.5) * 0.17);
    float3 embers = float3(0.53,0.060,0.004) * glow * (0.35 + 1.40 * skin);
    float3 flame = float3(0.90,0.34,0.018) * hot + float3(0.25,0.46,0.13) * hot * hot * hot;
    return embers * body + flame * (body * (0.53 + 0.63 * skin) + outside * glow * 0.78);
}

float4 StatusLight(VSOut input, bool bossBurn)
{
    float2 uv = (input.Tex - SrcMin) / max(SrcMax - SrcMin, 0.00001);
    float2 pixel = float2(ddx(input.Tex.x), ddy(input.Tex.y)) * RimPixels;
    float4 g = tex2Dlod(GroundSampler, float4((input.World - Camera) / ViewSize, 0, 0));
    float mask = Body(input.Tex);
    float visible = input.Color.a;
    if (g.a > 0.5 && GroundY(g) > FootY + 2.0) visible = 0;
    float2 p = uv * 9.0 + PhaseSeed * 23.0;
    float grain = HashCell(floor(p * 4.0));
    float3 light = 0;

    // 구울은 피부 명암을 남기고 어깨와 팔의 윗선을 밝힌다. 눈빛이 가려져도 돌진 예고가 보인다.
    if (GhoulGlow > 0)
    {
        float3 skin = tex2Dlod(SpriteSampler, float4(input.Tex, 0, 0)).rgb;
        float value = dot(skin, float3(0.4,0.5,0.1));
        float edge = 1 - 0.5 * (Body(input.Tex - pixel) + Body(input.Tex + float2(pixel.x,-pixel.y)));
        // 평소에는 바랜 뼈색, 돌진 예고부터는 호박색. 푸른빛은 빙결에만 쓴다.
        float warn = smoothstep(0.20, 0.58, GhoulGlow);
        float3 skinLight = lerp(float3(0.48,0.42,0.29), float3(0.76,0.31,0.065), warn);
        float3 rim = lerp(float3(0.39,0.34,0.235), float3(0.62,0.34,0.105), warn);
        light += GhoulGlow * (skinLight * (0.08 + value * value * 1.45) + rim * edge);
    }

    // 불규칙하게 꺾이는 두 줄기. 같은 틱에서는 같은 모양을 유지한다.
    if (input.Color.r > 0)
    {
        float y = uv.y * 15.0;
        float phase = floor(Time * 18.0 + PhaseSeed * 7.0);
        float2 key = float2(floor(y), phase + PhaseSeed * 17.0);
        float x = lerp(HashCell(key), HashCell(key + float2(1,0)), frac(y));
        float fork = lerp(HashCell(key + float2(0,7)), HashCell(key + float2(1,7)), frac(y));
        float d = abs(uv.x - 0.33 - x * 0.34);
        float side = abs(uv.x - 0.26 - fork * 0.48);
        float arc = max(saturate(1.0 - d * 85.0), saturate(1.0 - side * 105.0) * 0.65);
        light += input.Color.r * (float3(0.08,0.32,0.85) * saturate(1.0 - min(d,side) * 18.0)
                                + float3(0.66,0.83,1.0) * arc);
        // 감전사 직후 몸 안에서 바깥쪽으로 번지는 방전. 살아 있는 적의 감전에는 쓰지 않는다.
        if (Discharge > 0)
        {
            float2 q = uv - float2(0.5,0.48);
            float r = length(q);
            float angle = atan2(q.y,q.x+0.00001);
            float spokes = abs(sin(4*angle + PhaseSeed*6 + 0.95*x + 0.8*sin(r*68+phase)));
            float filaments = 1-smoothstep(0.025,0.22,spokes);
            float front = 1-smoothstep(0.02,0.16,abs(r-Discharge*0.56));
            light += input.Color.r * (filaments+0.16) * front * float3(0.55,0.88,1.12);
        }
    }

    // 비스듬히 교차한 결정면. 일반 적의 불은 틈새만 빛나고 서리는 아래에서부터 면을 채운다.
    float2 plane = float2(p.x + p.y * 0.61, p.y - p.x * 0.45);
    // 평행선이 반복되지 않게 면의 꼭짓점을 흔든다. 몸에 붙은 무늬라 시간은 섞지 않는다.
    plane += 0.20 * sin(p.yx * 3.1 + p * 1.7) + 0.075 * sin(p * 7.7 - p.yx * 4.1);
    float2 f = frac(plane);
    float face = HashCell(floor(plane));
    float seam = min(min(f.x,1.0-f.x), min(f.y,1.0-f.y));
    float diagonal = abs(f.x + (face < 0.5 ? f.y : 1.0 - f.y) - 1.0);
    float crack = min(seam + 0.025, diagonal) + grain * 0.045;
    if (!bossBurn && input.Color.g > 0)
    {
        float ember = saturate(0.44 + 0.44 * sin(Time * 5.0 + face * 6.28) + (face - 0.5) * 0.8);
        light += input.Color.g * ember * (float3(0.82,0.16,0.015) * saturate(1.0 - crack * 7.5)
                                      + float3(0.55,0.38,0.08) * saturate(1.0 - crack * 18.0));
    }
    if (input.Color.b > 0)
    {
        float frost = saturate((uv.y + input.Color.b * 0.86 - 0.78 + (face - 0.5) * 0.12) * 13.0);
        float edge = 1.0 - Body(input.Tex - pixel);
        float glint = saturate(1.0 - diagonal * 12.0);
        light += frost * (float3(0.07,0.28,0.43) * (0.3 + face * 0.52)
                        + float3(0.44,0.76,0.98) * (edge * 0.58 + glint * face * 0.52));
    }
    light = min(light,1.1) * mask;
    if (bossBurn) light = min(light + input.Color.g * Smoulder(input, mask), 1.1);
    return float4(light * visible, 0);
}

float4 StatusPS(VSOut input) : COLOR0 { return StatusLight(input, false); }
float4 SmoulderPS(VSOut input) : COLOR0 { return StatusLight(input, true); }

technique Rim
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL RimPS();
    }
};

technique Status
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL StatusPS();
    }
};

technique Smoulder
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL SmoulderPS();
    }
};

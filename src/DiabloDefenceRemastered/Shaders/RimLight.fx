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
float4 Folds;               // 어두운 몸에서 드는 면의 색(rgb)과 발에서 어깨까지의 높이(월드 px)
float2 BurnAnchor;
float BurnScale;            // 불씨와 불꽃의 크기(보스 = 1)
float FlameReach;           // 윤곽 위로 솟는 높이(크기 1에서 월드 px)
float Soot;                 // 검댕의 짙기
float Flare;                // 불길의 기세. 1 = 활활 탄다(일반 적), 0 = 군데군데 잔불만 인다(보스)
float3 Bare;                // 그을지 않는 자리(월드 px)와 반지름. 아르켄의 드러난 눈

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

// 화상에 쓰는 화염 주문의 입체 잡음.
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

// 그림의 밝기. 몸 밖은 가운데 밝기로 채워 윤곽을 주름으로 잘못 보지 않게 한다.
float Tone(float2 uv, float middle)
{
    return lerp(middle, dot(tex2Dlod(SpriteSampler, float4(uv, 0, 0)).rgb, float3(0.33,0.54,0.13)), Body(uv));
}

// 검게 그을린 몸(a = 검댕)과 그 틈에서 달아오르는 불씨, 윤곽 위로 피어나는 불길.
// 금은 따로 긋지 않고 그림에 있는 주름과 뼈 틈을 쓴다. 그래야 자세가 바뀌어도 몸에 붙어 있다.
// 불끝은 원본 사각형 밖으로 나간다. 그만큼 넓힌 사각형을 RimLight.cs가 넘긴다.
float4 Smoulder(VSOut input, float body)
{
    float2 local = (input.World - BurnAnchor) / BurnScale;
    float3 bed = float3(local / 83.0, Time * 0.062) + PhaseSeed * 3.7;
    float3 coal = tex3Dlod(NoiseSampler, float4(bed, 0)).rgb;
    float3 flow = float3(local * float2(0.030, 0.012), Time * 0.31) + PhaseSeed * 7.9;
    flow.y += Time * 0.46;
    float3 curl = tex3Dlod(NoiseSampler, float4(flow, 0)).rgb - 0.5;
    float3 fire = tex3Dlod(NoiseSampler, float4(flow + curl * 0.23, 0)).rgb;

    // 바로 아래 몸까지의 거리(0 = 윤곽, 1 = 닿지 않음). 멀수록 센 불만 남아 끝이 갈라진 혀가 된다.
    float2 texel = float2(ddx(input.Tex.x) / ddx(input.World.x), ddy(input.Tex.y) / ddy(input.World.y));
    float2 stepUV = texel * BurnScale;
    float2 climb = float2(curl.r * 15.0, FlameReach) * stepUV;
    float height = 1.0;
    for (int i = 6; i >= 1; i--)
        height = lerp(height, i / 6.0, step(0.5, Body(input.Tex + climb * float2(i / 6.0, 1.0) * (i / 6.0))));
    // 여섯 칸으로 찾은 거리를 다시 반씩 좁힌다. 그대로 쓰면 불꽃에 가로 단이 진다.
    float span = 1.0 / 12.0;
    height -= span;
    for (int j = 0; j < 3; j++)
    {
        span *= 0.5;
        height += span - 2.0 * span * step(0.5, Body(input.Tex + climb * float2(height, 1.0) * height));
    }
    // 숯불이 몰린 자리에 뿌리내린 불길만 솟는다. 온몸을 감싸면 여럿이 탈 때 몸을 알아볼 수 없다.
    float3 root = tex3Dlod(NoiseSampler, float4(bed + float3(float2(curl.r * 15.0 * height, FlameReach) * height / 83.0, 0), 0)).rgb;
    float lick = dot(fire, float3(0.46,0.36,0.18)) - lerp(0.40, 0.69, saturate(height)) + (dot(root, float3(0.69,0.31,0)) - 0.53) * 0.55;
    float tongue = (1.0 - body) * saturate((0.96 - height) * 7.0);

    float skin = dot(tex2Dlod(SpriteSampler, float4(input.Tex, 0, 0)).rgb, float3(0.33,0.54,0.13));
    float heat = (coal.r * 0.69 + coal.g * 0.31) * 0.46 + dot(fire, float3(0.21,0.21,0.12));
    float glow = smoothstep(0.50, 0.74, heat);
    float hot = smoothstep(0.59, 0.75, heat + (coal.b - 0.5) * 0.17);
    // 둘레보다 어두운 자리가 틈이다. 불씨가 몰린 곳일수록 깊은 속까지 노랗게 단다.
    float2 near = texel * 1.5;
    float around = (Tone(input.Tex + float2(near.x, 0), skin) + Tone(input.Tex - float2(near.x, 0), skin)
                  + Tone(input.Tex + float2(0, near.y), skin) + Tone(input.Tex - float2(0, near.y), skin)) * 0.25;
    float crease = smoothstep(0.06, 0.46, (around - skin) / (around + 0.05));
    float seam = crease * (0.22 + 1.15 * smoothstep(0.42, 0.62, heat));
    float3 fissure = float3(0.88,0.17,0.010) * seam + float3(0.42,0.40,0.07) * seam * seam * seam;
    float3 embers = float3(0.53,0.060,0.004) * glow * lerp(0.35 + 1.40 * skin, 0.20 + 0.90 * skin, Flare) + fissure * lerp(0.28, 1.0, Flare);
    float3 flame = float3(0.90,0.34,0.018) * hot + float3(0.25,0.46,0.13) * hot * hot * hot;
    // 속은 노랗고 얇은 끝은 붉게 식는다.
    float3 tip = float3(0.58,0.070,0.004) * smoothstep(0.0, 0.10, lick) + float3(0.44,0.34,0.025) * smoothstep(0.05, 0.19, lick)
               + float3(0.08,0.36,0.17) * smoothstep(0.15, 0.31, lick);
    tip *= tongue * lerp(0.8 * hot, 1.0, Flare);
    // 얼룩덜룩하게 그을고, 밝은 뼈와 쇠붙이는 재를 뒤집어쓴 듯 조금 남는다. 얼굴과 무기를 알아볼 수 있어야 한다.
    // 잔불만 이는 몸에는 그을린 얼룩만 군데군데 남는다.
    float scorch = smoothstep(0.42, 0.58, coal.b * 0.6 + coal.g * 0.4);
    float soot = Soot * lerp(lerp(0.10, 0.70, Flare), 1.0, scorch) * (1.0 - 0.42 * smoothstep(0.34, 0.80, skin)) * (1.0 - 0.45 * hot);
    float bare = smoothstep(0.80, 1.15, length(input.World - Bare.xy) / Bare.z);
    return float4((embers + flame * lerp(0.53 + 0.63 * skin, 0.42 + 0.50 * skin, Flare)) * body * bare + tip, soot * body * bare);
}

// 몸을 알아볼 자리의 불을 걷는다(Clearing.cs 와 같은 식). xy = 가운데(월드 px), zw = 반지름의 역수. 주인공의 머리와 어깨다.
float4 ClearHero;
float2 ClearAmount;
float Clear(float2 world)
{
    return 1.0 - ClearAmount.x * (1.0 - smoothstep(0.375, 1.0, length((world - ClearHero.xy) * ClearHero.zw)));
}

// 밝은 불 앞에서 검은 깃이 한 덩이로 뭉치지 않게 머리와 어깨의 깃 가운데 빛을 받는 면만 중간 밝기로 든다. 윤곽에는 아무것도 더하지 않는다.
// 정점 색 = 둘레 불빛의 색 × 세기
float4 PlumagePS(VSOut input) : COLOR0
{
    float3 skin = tex2Dlod(SpriteSampler, float4(input.Tex, 0, 0)).rgb;
    float tone = dot(skin, float3(0.33,0.54,0.13));
    // 가장 밝은 깃 끝까지 들면 흰 줄이 테두리처럼 뜬다. 중간 밝기의 면을 주로 든다.
    float feather = 0.45 + 1.05 * smoothstep(0.07, 0.24, tone) * (1.0 - 0.62 * smoothstep(0.26, 0.60, tone));
    float high = smoothstep(16.0, 46.0, FootY - input.World.y);
    float4 g = tex2Dlod(GroundSampler, float4((input.World - Camera) / ViewSize, 0, 0));
    float seen = g.a > 0.5 && GroundY(g) > FootY + 2.0 ? 0.0 : 1.0;
    // 깃의 색이 드러나되 주황에 물들지 않게 반쯤 바랜 빛으로 든다.
    return float4(lerp(tone.xxx, skin, 0.55) * input.Color.rgb * (feather * high * Body(input.Tex) * seen), 0);
}

float4 StatusLight(VSOut input, bool burning)
{
    float2 uv = (input.Tex - SrcMin) / max(SrcMax - SrcMin, 0.00001);
    float2 pixel = float2(ddx(input.Tex.x), ddy(input.Tex.y)) * RimPixels;
    float4 g = tex2Dlod(GroundSampler, float4((input.World - Camera) / ViewSize, 0, 0));
    float mask = Body(input.Tex);
    float visible = input.Color.a;
    if (g.a > 0.5 && GroundY(g) > FootY + 2.0) visible = 0;
    float2 p = uv * 9.0 + PhaseSeed * 23.0;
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

    // 어두운 옷과 살가죽이 바닥에 묻히지 않게, 위를 보는 면(바로 아래보다 밝은 자리)만 한 단계 든다. 어깨로 갈수록 세다.
    if (Folds.w > 0)
    {
        float3 skin = tex2Dlod(SpriteSampler, float4(input.Tex, 0, 0)).rgb;
        float tone = dot(skin, float3(0.33,0.54,0.13));
        float drop = tone - 0.5 * (Tone(input.Tex + float2(0, pixel.y * 1.6), tone) + Tone(input.Tex + float2(0, pixel.y * 3.4), tone));
        float plane = 0.30 + 0.95 * smoothstep(-0.02, 0.11, drop);
        float high = 0.42 + 0.58 * smoothstep(0.25, 0.85, (FootY - input.World.y) / Folds.w);
        light += Folds.rgb * (plane * high * smoothstep(0.035, 0.20, tone) * (1.0 - 0.55 * smoothstep(0.34, 0.70, tone)) * (0.45 + 1.1 * tone));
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

    // 비스듬히 교차한 결정면. 서리는 아래에서부터 면을 채운다.
    float2 plane = float2(p.x + p.y * 0.61, p.y - p.x * 0.45);
    // 평행선이 반복되지 않게 면의 꼭짓점을 흔든다. 몸에 붙은 무늬라 시간은 섞지 않는다.
    plane += 0.20 * sin(p.yx * 3.1 + p * 1.7) + 0.075 * sin(p * 7.7 - p.yx * 4.1);
    float2 f = frac(plane);
    float face = HashCell(floor(plane));
    float diagonal = abs(f.x + (face < 0.5 ? f.y : 1.0 - f.y) - 1.0);
    if (input.Color.b > 0)
    {
        float frost = saturate((uv.y + input.Color.b * 0.86 - 0.78 + (face - 0.5) * 0.12) * 13.0);
        float edge = 1.0 - Body(input.Tex - pixel);
        float glint = saturate(1.0 - diagonal * 12.0);
        light += frost * (float3(0.07,0.28,0.43) * (0.3 + face * 0.52)
                        + float3(0.44,0.76,0.98) * (edge * 0.58 + glint * face * 0.52));
    }
    light = min(light,1.1) * mask;
    float soot = 0;
    if (burning)
    {
        // 얼어붙은 몸에서는 불이 사그라든다.
        float4 fire = Smoulder(input, mask) * input.Color.g * (1.0 - 0.7 * input.Color.b);
        light = min(light + fire.rgb * Clear(input.World), 1.1);
        soot = fire.a;
    }
    return float4(light, soot) * visible;
}

float4 StatusPS(VSOut input) : COLOR0 { return StatusLight(input, false); }
float4 SmoulderPS(VSOut input) : COLOR0 { return StatusLight(input, true); }

// 화로를 향한 깃털과 어깨에 얇은 테보다 넓은 반사광을 얹는다.
float Lift;
float4 HearthPS(VSOut input) : COLOR0
{
    float2 off = LightDir * float2(ddx(input.Tex.x),ddy(input.Tex.y)) * RimPixels;
    float4 g = tex2Dlod(GroundSampler, float4((input.World-Camera)/ViewSize,0,0));
    if (g.a > 0.5 && GroundY(g) > FootY + 2) return 0;
    float high = smoothstep(8,45,FootY-Lift-input.World.y);
    float edge = 1 - 0.45*Body(input.Tex+off*2) - 0.35*Body(input.Tex+off*4) - 0.20*Body(input.Tex+off*7);
    float fiber = tex2Dlod(SpriteSampler, float4(input.Tex,0,0)).g;
    return float4(input.Color.rgb * Body(input.Tex) * high * (edge + fiber*0.54),0);
}

technique Hearth { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL HearthPS(); } };

technique Rim
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL RimPS();
    }
};

technique Plumage
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL PlumagePS();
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

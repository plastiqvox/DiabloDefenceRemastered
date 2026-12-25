// 녹은 얼음 물웅덩이(2026-12-01 사용자 "얼음 알갱이가 녹고 나면 픽셀 셰이더로 물웅덩이", "검은 얼룩 말고 투명한 물웅덩이", "지나가면 피웅덩이처럼 물결" — MeltPuddles).
// 두 단계:
//  Field: 웅덩이마다 물 양(가운데 1 → 일그러진 가장자리 0)·밟기 물결의 밀림(xy)·고리를 반정밀 대상에 더한다 — 겹친 웅덩이는 물 양이 합쳐져 한 덩이가 된다
//         (처음엔 웅덩이마다 따로 테두리를 그려 겹친 곳이 그물처럼 보였다).
//  Water: 웅덩이들을 덮는 사각형 하나 — 물 양이 문턱을 넘는 곳만 물. 빛 곱한 뒤 화면 사본(SceneTexture)을 잔물결 기울기만큼 비틀어 읽어(굴절) 바닥이 비치고,
//         조금 어둡고 차갑게, 잔물결 면의 빛 맺힘·물 테두리·밟기 고리를 그 자리 밝기에 비례해 더한다(어두운 곳은 덜 빛남). 처음엔 빛 곱하기 앞에 짙은 색을 덮어 검은 얼룩이었다.
// 가림: 바닥 y 버퍼(ShaderLight.GroundRT)가 이 바닥 점보다 앞(아래)이면 그 벽·유닛이 가린 자리 — 그리지 않는다(웅덩이에 선 유닛 발이 물에 덮이지 않게).
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

#define RIPPLE_LIFE 1.2
#define RIPPLE_SPEED 0.85
// 반사: 위로 훑는 칸 수·한 칸(월드 px — 80 × 3 = 화면 240px, 높이 120px 까지 비침)·섞는 세기(바닥 위 얕은 물이라 거울보다 흐리게 — 처음 0.35 는 너무 옅음)
#define REFLECT_STEPS 80
#define REFLECT_STEP 3.0
#define REFLECT_STRENGTH 0.45

float4x4 MatrixTransform;
float Time;           // 초(잔물결)
float2 Camera;        // 월드 px
float2 ViewSize;      // 월드 px
float Occlude;        // 1 = 바닥 y 버퍼로 가림
float2 RefractUv;     // 기울기 1 = 이만큼 화면 uv 밀림
float2 FieldTexel;    // 물 양 대상 한 칸(uv)
float4 Ripples[4];    // Field: 이 웅덩이 물결(웅덩이 안 자리 xy, 생긴 때 z)

texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state { Texture = <SpriteTexture>; };

texture GroundTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

texture SceneTexture;
sampler2D SceneSampler : register(s2) = sampler_state
{
    Texture = <SceneTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

texture FieldTexture;
sampler2D FieldSampler : register(s3) = sampler_state
{
    Texture = <FieldTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Tex : TEXCOORD0;
    float2 World : TEXCOORD1;
    float2 Screen : TEXCOORD2;
};

VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 uv : TEXCOORD0)
{
    VSOut o;
    o.Position = mul(position, MatrixTransform);
    o.Color = color;
    o.Tex = uv;
    o.World = position.xy;
    o.Screen = float2(o.Position.x * 0.5 + 0.5, 0.5 - o.Position.y * 0.5);
    return o;
}

// ── Field: 꼭짓점 색 r = 씨앗, g = 자람(번짐), a = 세기(마름) ──
float4 FieldPS(VSOut i) : COLOR0
{
    float2 p = (i.Tex - 0.5) * 2.0;
    float seed = i.Color.r * 61.0;
    float grow = i.Color.g;
    float strength = i.Color.a;
    float ang = atan2(p.y, p.x);
    float edge = (0.80 + 0.09 * sin(ang * 3.0 + seed * 1.7) + 0.06 * sin(ang * 5.0 + seed * 2.9) + 0.035 * sin(ang * 8.0 + seed * 0.7)) * grow;
    float r = length(p);
    float f = smoothstep(edge * 1.08, edge * 0.30, r) * strength;
    if (f <= 0.0) return float4(0, 0, 0, 0);

    float ring = 0.0;
    float2 push = float2(0.0, 0.0);
    for (int k = 0; k < 4; k++)
    {
        float age = Time - Ripples[k].z;
        if (age >= 0.0 && age < RIPPLE_LIFE)
        {
            float2 v = p - Ripples[k].xy;
            float variation = Ripples[k].w;
            float dist = length(v) + (v.x*v.y)*(variation-0.5)*0.36;
            float life = 1.0 - age / RIPPLE_LIFE;
            float r1 = age * RIPPLE_SPEED * (0.85 + 0.33*variation);
            float w = 0.035 + age * 0.05;
            float g1 = exp(-((dist - r1) * (dist - r1)) / (w * w));
            float r2 = max(0.0, r1 - 0.12 - 0.08*variation);
            float g2 = exp(-((dist - r2) * (dist - r2)) / (w * w)) * (0.18 + 0.32*variation);
            float g = (g1 + g2) * life * life;
            ring += g;
            push += (dist > 0.0001 ? v / dist : float2(0.0, 0.0)) * g;
        }
    }
    float inside = saturate(f * 3.0);
    return float4(f, push * inside, ring * inside);
}

float Hash(float2 p)
{
    return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
}

float Noise(float2 p)
{
    float2 c = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(Hash(c), Hash(c + float2(1, 0)), f.x), lerp(Hash(c + float2(0, 1)), Hash(c + float2(1, 1)), f.x), f.y);
}

// ── Water ──
// 촛농처럼 보이던 것(2026-12-01 사용자 "경계선 때문에 너무 촛농처럼"): 밝은 물 테두리·우윳빛 겉면·가장자리 렌즈 휨이 불투명한 덩어리처럼 보였다 →
// 테두리는 젖은 자국처럼 살짝 어둡게만, 겉면 색 없음, 가장자리 휨 약하게. 가장자리는 잡음 + 바닥의 어두운 틈(줄눈)으로 스며들게 들쭉날쭉.
float4 WaterPS(VSOut i) : COLOR0
{
    float4 F = tex2Dlod(FieldSampler, float4(i.Screen, 0, 0));
    if (F.r < 0.12) return float4(0, 0, 0, 0);
    // 바닥 틈: 둘레 평균보다 어두운 자리(줄눈·갈라짐)로 물이 먼저 번진다
    float2 tap = RefractUv * 2.0;
    float lumC = dot(tex2Dlod(SceneSampler, float4(i.Screen, 0, 0)).rgb, float3(0.299, 0.587, 0.114));
    float lumB = (dot(tex2Dlod(SceneSampler, float4(i.Screen + float2(tap.x, 0), 0, 0)).rgb, float3(0.299, 0.587, 0.114))
               + dot(tex2Dlod(SceneSampler, float4(i.Screen - float2(tap.x, 0), 0, 0)).rgb, float3(0.299, 0.587, 0.114))
               + dot(tex2Dlod(SceneSampler, float4(i.Screen + float2(0, tap.y), 0, 0)).rgb, float3(0.299, 0.587, 0.114))
               + dot(tex2Dlod(SceneSampler, float4(i.Screen - float2(0, tap.y), 0, 0)).rgb, float3(0.299, 0.587, 0.114))) * 0.25;
    float crack = saturate((lumB - lumC) / max(lumB, 0.03) * 3.0);
    float n = Noise(i.World * float2(0.16, 0.32)) * 0.65 + Noise(i.World * float2(0.45, 0.9)) * 0.35;
    float thr = 0.31 + (n - 0.5) * 0.14 - crack * 0.12;
    float m = smoothstep(thr, thr + 0.07, F.r);
    clip(m - 0.003);

    if (Occlude > 0.5)
    {
        float4 gnd = tex2Dlod(GroundSampler, float4((i.World - Camera) / ViewSize, 0, 0));
        if (gnd.a > 0.5)
        {
            float groundY = (gnd.r * 255.0 * 256.0 + gnd.g * 255.0) / 16.0 - 512.0 + Camera.y;
            if (groundY > i.World.y + 2.0) return float4(0, 0, 0, 0);
        }
    }

    // 물 양 기울기(가장자리에서 빛이 휘는 물 테두리)
    float fx = tex2Dlod(FieldSampler, float4(i.Screen + float2(FieldTexel.x * 2.0, 0), 0, 0)).r - tex2Dlod(FieldSampler, float4(i.Screen - float2(FieldTexel.x * 2.0, 0), 0, 0)).r;
    float fy = tex2Dlod(FieldSampler, float4(i.Screen + float2(0, FieldTexel.y * 2.0), 0, 0)).r - tex2Dlod(FieldSampler, float4(i.Screen - float2(0, FieldTexel.y * 2.0), 0, 0)).r;
    float deep = saturate((F.r - thr) / 0.6);
    float rim = 1.0 - smoothstep(thr + 0.03, thr + 0.14, F.r);   // 가장자리 띠(젖은 자국 — 살짝 어둡게)

    // 겹친 웅덩이는 한 수면을 공유한다. 서로 다른 크기의 흐름을 섞어 격자 무늬를 피한다.
    float2 q = i.World * float2(0.049, 0.098);
    float2 skew = float2(q.x*0.8+q.y*0.6,q.y*0.8-q.x*0.6);
    float2 flow = float2(Noise(q+Time*float2(0.24,-0.16)), Noise(skew+Time*float2(-0.13,0.31)))-0.5;
    float2 fine = skew*2.33 + flow*0.77 + Time*float2(-0.38,-0.22);
    float2 slope = flow*0.82 + (float2(Noise(fine),Noise(fine.yx+7.19))-0.5)*0.46;
    slope = slope * smoothstep(0.0, 0.4, deep) + F.gb * 1.6 - float2(fx, fy) * 1.0;

    float2 uv = i.Screen + slope * float2(1.0, 0.5) * RefractUv;
    float3 under = tex2Dlod(SceneSampler, float4(uv, 0, 0)).rgb;
    float lum = dot(under, float3(0.299, 0.587, 0.114));

    // 물 몸: 젖은 바닥처럼 비치되 조금 어둡고(가운데 조금 더) 아주 살짝 차갑게, 가장자리는 젖은 자국처럼 살짝 더 어둡게
    float3 water = under * lerp(0.85, 0.67, deep) * float3(0.89, 0.96, 1.02) * (1.0 - rim * 0.10);

    // 반사(2026-12-01 사용자 "물웅덩이에 반사"): 서 있는 것(벽·기둥·유닛)의 바닥선 거울상. 등각 정사영이라 바닥 F 위 높이 h 인 점은 화면 F.y − hK,
    // 거울상은 F.y + hK — 이 웅덩이 픽셀(y)에 비치는 것은 화면 y_s = 2·F.y − y 인 물체 픽셀. 바닥 y 버퍼(그 픽셀이 선 바닥 y)로 위쪽을 훑어
    // 2·바닥y − y_s − y 가 0 을 넘는 첫 자리를 찾는다(물체를 지나쳐 빈 바닥이면 그 높이는 없음 — 안 비침). 잔물결만큼 흔들고, 멀리(높이) 갈수록 흐리게.
    float3 refl = float3(0, 0, 0);
    float reflA = 0.0;
    if (Occlude > 0.5)
    {
        float y = i.World.y;
        for (int s = 1; s <= REFLECT_STEPS; s++)
        {
            float sy = y - s * REFLECT_STEP;
            float4 g = tex2Dlod(GroundSampler, float4((float2(i.World.x, sy) - Camera) / ViewSize, 0, 0));
            if (g.a > 0.5)
            {
                float foot = (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
                if (foot <= y + 2.0 && 2.0 * foot - sy - y >= -REFLECT_STEP * 0.5)
                {
                    float2 ruv = i.Screen + float2(0.0, -(y - sy) / ViewSize.y) + slope * float2(1.6, 0.8) * RefractUv;
                    refl = tex2Dlod(SceneSampler, float4(ruv, 0, 0)).rgb;
                    float far = (float)s / REFLECT_STEPS;
                    reflA = 1.0 - far * far;
                    break;
                }
            }
        }
    }
    water = lerp(water, refl * float3(0.80, 0.86, 0.95), reflA * REFLECT_STRENGTH * smoothstep(0.0, 0.3, deep));
    // 빛 맺힘: 기울어진 잔물결 면의 작은 반짝임(그 자리 밝기 비례)·밟기 고리
    float3 nrm = normalize(float3(-slope.x, -slope.y * 2.0, 2.2));
    float spec = pow(saturate(dot(nrm, normalize(float3(-0.35, -0.55, 0.76)))), 90.0);
    float shine = 0.15 + 1.4 * lum;
    float3 hi = float3(0.80, 0.88, 1.0) * (spec * 0.6 + F.a * 0.18) * shine * smoothstep(0.0, 0.25, deep);
    // 얕은 가장자리 중 한쪽과 물결의 마루에만 빛이 끊겨 맺힌다.
    float lip = rim * saturate((fy+0.35*fx)*3.5);
    float crest = smoothstep(0.10,0.42,flow.y+0.47*flow.x);
    hi += float3(0.59,0.78,0.95)*smoothstep(0.0006,0.018,lum)*(0.058*lip+0.044*crest*crest*deep);
    return float4((water + hi) * m, m);
}

technique Field { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL FieldPS(); } };
technique Water { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL WaterPS(); } };

// 바깥 방의 고인 물(2026-12-26 사용자 "픽셀셰이더 물로 바꾸자"). 예전에는 방 메시에 납작한 단색 판을 깔아 쇠판처럼 보였다.
// 빛을 곱한 월드에 웅덩이마다 네모 하나를 그린다. 물 그림(tools/Room3D/forest.py 의 water_sheet)이 깊이와 물낯에 비치는 숲을 담고, 흙 질감의 밝기가 물가를 알갱이 크기로 흐트러뜨린다.
//  안에서 밖으로: 잔물결만큼 비틀어 읽은 바닥 → 깊을수록 짙은 흙탕 → 숲과 서 있는 것의 반사 → 등불과 주문 빛의 윤슬 → 젖은 둘레.
// 반사는 두 겹이다. 움직이지 않는 숲은 방 메시를 되비친 시선으로 눌러 미리 구웠고, 화면에 보이는 것(유닛, 불 켜진 물건)은 화면에서 찾아 덮는다.
// 그 위에 낙엽 몇 장을 띄운다(LeafPS).
// 자리는 모두 바닥 위 거리(칸)로 셈한다: 화면 가로 45.25px, 세로 22.63px 이 한 칸이라 무늬가 바닥에 누워 보인다.
// 가림: 바닥 y 버퍼에 서 있는 것(나무·풀·유닛)이 적힌 픽셀은 그리지 않는다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

#define UNIT float2(45.2548, 22.6274)     // 바닥 한 칸(월드 px)
#define REFLECT_STEPS 56

float4x4 MatrixTransform;
float2 Camera, ViewSize;  // 월드 px
float3 Iso;               // (32N, H + 16, 맵 가운데 칸)
float Time;
float Deep;               // 물 그림 한 단계의 깊이(칸)
float2 Texel;             // 물 그림 한 점(uv)
float Pitch;              // 물 그림 한 점의 폭(칸)
float Afar;               // 물 그림이 담는 가장 먼 반사 거리(칸)
float4 Frame;             // 이 웅덩이가 물 그림에서 차지한 네모(uv)
float3 Fill;
float Span;               // 우듬지 그림이 덮는 반폭(칸)
// 물결 고리와 빛은 넷씩 묶어 한 번에 셈한다
float4 RingX[2], RingY[2], RingFront[2], RingTight[2], RingPower[2];
float4 LampX[2], LampY[2], LampZ[2], LampNear[2], LampRed[2], LampGreen[2], LampBlue[2];

texture SpriteTexture;    // 물 그림: R = 깊이, G = 비치는 밝기(하늘 = 1), B = 비치는 것까지의 거리
sampler2D MapSampler : register(s0) = sampler_state { Texture = <SpriteTexture>; };
texture SceneTexture;
sampler2D SceneSampler : register(s1) = sampler_state
{
    Texture = <SceneTexture>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp;
};
texture GroundTexture;
sampler2D GroundSampler : register(s2) = sampler_state
{
    Texture = <GroundTexture>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp;
};
texture LightTexture;
sampler2D LightSampler : register(s3) = sampler_state
{
    Texture = <LightTexture>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp;
};
texture SoilTexture;
sampler2D SoilSampler : register(s4) = sampler_state
{
    Texture = <SoilTexture>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; AddressU = Wrap; AddressV = Wrap;
};
texture MaskTexture;
sampler2D MaskSampler : register(s5) = sampler_state
{
    Texture = <MaskTexture>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp;
};

static const float3 Luma = float3(0.299, 0.587, 0.114);

struct VSOut
{
    float4 Position : SV_POSITION;
    float2 Tex : TEXCOORD0;
    float2 World : TEXCOORD1;
    float4 Color : COLOR0;
};

VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 tex : TEXCOORD0)
{
    VSOut o;
    o.Position = mul(position, MatrixTransform);
    o.Tex = tex;
    o.World = position.xy;
    o.Color = color;
    return o;
}

float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

// 부드러운 잡음의 기울기(xy)와 값(z)
float3 Swell(float2 p)
{
    float2 c = floor(p), f = p - c;
    float2 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0), du = 30.0 * f * f * (f * (f - 2.0) + 1.0);
    float a = Hash(c), b = Hash(c + float2(1, 0)), d = Hash(c + float2(0, 1)), e = Hash(c + float2(1, 1));
    return float3(du * float2(lerp(b - a, e - d, u.y), lerp(d - a, e - b, u.x)), lerp(lerp(a, b, u.x), lerp(d, e, u.x), u.y));
}

// 바람에 이는 잔물결의 기울기. 바람은 고르게 불지 않아 잠잠한 데와 이는 데가 천천히 옮겨 다닌다
float2 Breeze(float2 p)
{
    float gust = smoothstep(0.34, 0.78, Swell(p * 0.55 - Time * float2(0.17, 0.06)).z);
    float2 s = Swell(p * 1.7 + Time * float2(0.22, 0.09)).xy * 0.0036;
    float2 q = float2(0.8 * p.x + 0.6 * p.y, 0.8 * p.y - 0.6 * p.x);
    float2 t = Swell(q * 5.2 + s * 40.0 + Time * float2(-0.55, 0.83)).xy;
    return s + float2(0.8 * t.x - 0.6 * t.y, 0.6 * t.x + 0.8 * t.y) * lerp(0.0011, 0.0090, gust);
}

// 디딘 발과 떨어진 물방울에서 번지는 고리의 기울기
float2 Circles(float2 p)
{
    float2 s = 0;
    [unroll] for (int k = 0; k < 2; k++)
    {
        float4 x = p.x - RingX[k], y = p.y - RingY[k];
        float4 r = sqrt(x * x + y * y + 0.0004);
        float4 t = (r - RingFront[k]) * RingTight[k];
        float4 w = t * (1.5 - t * t) * exp2(-1.1 * t * t) * RingPower[k] / r;
        s += float2(dot(x, w), dot(y, w));
    }
    return s;
}

// 물낯에 비친 등불과 주문 빛. 거울이 될 기울기와 이 자리 물결의 기울기가 가까울수록 밝다
float3 Glints(float2 p, float2 slope)
{
    float3 sum = 0;
    [unroll] for (int k = 0; k < 2; k++)
    {
        float4 x = LampX[k] - p.x, y = LampY[k] - p.y, z = LampZ[k];
        float4 inv = rsqrt(x * x + y * y + z * z + 0.0001);
        float4 h = 1.0 / (z * inv + 0.5);
        float4 dx = slope.x + x * inv * h, dy = slope.y + (y * inv + 0.8660254) * h;
        float4 d = dx * dx + dy * dy;
        float4 fall = saturate(1.0 - LampNear[k] / inv);
        float4 g = (exp2(-420.0 * d) + 0.16 * exp2(-46.0 * d)) * fall * fall;
        sum += float3(dot(g, LampRed[k]), dot(g, LampGreen[k]), dot(g, LampBlue[k]));
    }
    return sum;
}

float3 Sheet(float2 uv) { return tex2Dlod(MapSampler, float4(clamp(uv, Frame.xy, Frame.zw), 0, 0)).rgb; }

// 물에 비친 숲의 밝기. 기운 물낯은 시선을 가로로 한 배, 세로로 네 배 돌리고, 멀리 있는 것일수록 그만큼 크게 흔들려 번진다
float Woods(float2 uv, float2 slope)
{
    float2 off = slope * float2(-1.0, -4.0) * (Sheet(uv).b * Afar);
    off *= Texel / (Pitch * (1.0 + 1.6 * length(off)));
    return 0.4 * Sheet(uv + off).g + 0.3 * Sheet(uv + off * 0.72).g + 0.3 * Sheet(uv + off * 1.28).g;
}

// a 가 1 보다 작으면 그만큼 발보다 앞에 뻗어 있다(GroundWrite.fx 의 Reach)
float Foot(float4 g) { return (g.r * 65280.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y + (1.0 - g.a) * 512.0; }

float4 WaterPS(VSOut i) : COLOR0
{
    float2 uv = (i.World - Camera) / ViewSize;
    float4 g = tex2Dlod(GroundSampler, float4(uv, 0, 0));
    if (g.a > 0.5 && Foot(g) > i.World.y - 1.0) return float4(0, 0, 0, 0);

    float2 iso = (i.World - Iso.xy) / float2(32.0, 16.0);
    float2 cell = float2(iso.y + iso.x, iso.y - iso.x) * 0.5;
    // 땅 셰이더(RoomMesh.fx GroundLayers)의 흙과 같은 자리를 읽는다. 밝은 알갱이일수록 솟아 있다
    float2 at = float2(0.9553 * cell.x + 0.2955 * cell.y, -0.2955 * cell.x + 0.9553 * cell.y) * 0.46;
    float grain = dot(tex2Dlod(SoilSampler, float4(at, 0, 2.8)).rgb, Luma) - dot(tex2Dlod(SoilSampler, float4(at, 0, 9)).rgb, Luma);
    float d = (tex2Dlod(MapSampler, float4(i.Tex, 0, 0)).r * 255.0 - 128.0) * Deep, bank = d - 0.055 * grain;
    float soak = smoothstep(-0.024, 0.0, bank);
    clip(soak - 0.004);

    float3 scene = tex2Dlod(SceneSampler, float4(uv, 0, 0)).rgb;
    float3 shore = scene * lerp(1.0, float3(0.78, 0.75, 0.72), soak);
    float edge = smoothstep(0.0, 0.0035, bank);
    if (edge <= 0.0) return float4(shore, 1);
    d = max(d, bank);

    float2 p = i.World / UNIT;
    float open = smoothstep(0.0, 0.020, d);
    float2 slope = Breeze(p) * open + Circles(p);

    // 바닥. 비틀어 읽은 자리에 서 있는 것이 있으면 그 색이 물에 묻어나지 않게 제자리를 읽는다
    float2 bend = uv - slope / (1.0 + 9.0 * length(slope)) * open * float2(150.0, 75.0) / ViewSize;
    if (tex2Dlod(GroundSampler, float4(bend, 0, 0)).a > 0.5) bend = uv;
    float3 clear = exp2(-max(d, 0.0) * float3(12.0, 13.5, 18.0));
    float3 light = tex2Dlod(LightSampler, float4(uv, 0, 0)).rgb;
    float3 water = tex2Dlod(SceneSampler, float4(bend, 0, 0)).rgb * float3(0.72, 0.69, 0.66) * clear + float3(0.0300, 0.0275, 0.0200) * light * (1.0 - clear);

    // 반사: 등각 정사영이라 물낯에서 되비친 시선은 어디서나 같은 쪽이고 물결만큼만 흔들린다
    float3 n = normalize(float3(-slope, 1.0)), v = float3(0, 0.8660254, 0.5);
    float facing = saturate(dot(n, v));
    float3 r = 2.0 * facing * n - v;
    float mirror = saturate(0.10 + 8.0 * (0.02 + 0.98 * pow(1.0 - facing, 5.0))) * smoothstep(0.0, 0.010, d);
    float shade = tex2Dlod(MaskSampler, float4((cell - Iso.z) / (2.0 * Span) + 0.5, 0, 0)).g;
    // 물결이 시선을 하늘 높이 돌리면 밝고 숲 아래로 돌리면 어둡다
    float woods = Woods(i.Tex, slope);
    float3 mirrored = Fill * float3(0.79, 0.80, 0.83) * (woods * (0.35 + 0.65 * woods) * lerp(0.55, 1.0, shade) * clamp(1.0 + 4.0 * (r.z - 0.5), 0.4, 2.0));
    // 서 있는 것: 발치 y 가 F 이고 화면 y 가 S 인 점은 2F − S 에 거꾸로 비친다. 위로 훑어 이 픽셀에 비칠 점을 찾는다.
    // 훑는 자리의 색을 그대로 쓰면 걸음 폭만큼 톱니가 진다. 걸린 것의 발치로 정확한 높이를 되구해 그 자리를 읽는다.
    float reach = 0.0;
    for (int k = 0; k < REFLECT_STEPS; k++)
    {
        float stride = 2.0 + 0.09 * k;
        reach += stride;
        float2 to = i.World - float2(slope.x * reach * 1.15, reach);
        float2 tuv = (to - Camera) / ViewSize;
        float4 s = tex2Dlod(GroundSampler, float4(tuv, 0, 0));
        // 시선이 그 겉면을 막 지났을 때만 맞은 것이다. 훨씬 뒤로 지나갔으면 공중에 뜬 가지를 비켜 간 것이다
        float foot = Foot(s), tilt = 1.0 + 2.3 * slope.y, exact = 2.0 * (i.World.y - foot) / tilt;
        // 가는 칼처럼 걸음 사이에 낀 것도 놓치지 않게 두 걸음까지 살핀다
        if (s.a > 0.5 && tuv.y > 0.0 && foot <= i.World.y + 2.0 && abs(reach - exact) * tilt <= 2.0 * stride + 2.0)
        {
            to = i.World - float2(slope.x * exact * 1.15, exact);
            tuv = (to - Camera) / ViewSize;
            s = tex2Dlod(GroundSampler, float4(tuv, 0, 0));
            if (s.a > 0.5 && tuv.y > 0.0 && abs(2.0 * Foot(s) - to.y - i.World.y + slope.y * exact * 2.3) <= stride + 2.0)
            {
                // 화면 위 끝에 걸린 것은 스크롤에 따라 불쑥 나타나지 않게 서서히 비친다
                mirrored = lerp(mirrored, tex2Dlod(SceneSampler, float4(tuv, 0, 0)).rgb, smoothstep(0.0, 26.0, to.y - Camera.y));
                break;
            }
        }
    }
    water = lerp(water, mirrored, mirror);
    // 달은 이 각도에서 곧바로 비치지 않는다. 바람이 스친 잔물결이 어쩌다 그쪽으로 기울 때만 잘게 반짝인다
    float2 crest = slope - float2(0.0050, -0.0042);
    water += Glints(p, slope) * open + light * (0.15 * exp2(-1800000.0 * dot(crest, crest)) * open);
    return float4(lerp(shore, water, edge), 1);
}

// 물에 뜬 낙엽 한 장. 정점 색 = (돌린 각(2π = 1), 잎마다 다른 값)
float4 LeafPS(VSOut i) : COLOR0
{
    float2 uv = (i.World - Camera) / ViewSize;
    float4 g = tex2Dlod(GroundSampler, float4(uv, 0, 0));
    if (g.a > 0.5 && Foot(g) > i.World.y - 1.0) return float4(0, 0, 0, 0);
    float2 q = i.Tex * 2.4 - 1.2, turn = float2(cos(i.Color.r * 6.2831853), sin(i.Color.r * 6.2831853));
    float soft = 0.8 * fwidth(q.x), seed = i.Color.g;
    // 잎몸은 가운데가 넓고 두 끝이 뾰족하며 가장자리가 조금 찢겨 있다. 둘째는 물에 진 그늘
    float2 u = float2(q.x * turn.x + (q.y - float2(0.0, 0.34)) * turn.y);
    float2 v = float2((q.y - float2(0.0, 0.34)) * turn.x - q.x * turn.y);
    float2 wide = 0.62 * pow(saturate(1.0 - u * u), 0.85) * (1.0 + 0.15 * sin(u * 7.0 + seed * 40.0) + 0.05 * sin(u * 17.0 + seed * 17.0));
    float2 on = smoothstep(-soft, soft, wide - abs(v));
    float vein = 0.72 + 0.28 * smoothstep(0.0, 0.16, abs(v.x));
    float3 c = lerp(float3(0.310, 0.112, 0.042), float3(0.170, 0.076, 0.036), seed) * (vein * (v.x > 0.0 ? 1.0 : 0.76));
    float3 light = tex2Dlod(LightSampler, float4(uv, 0, 0)).rgb;
    return float4(c * light * on.x, on.x + (1.0 - on.x) * 0.45 * on.y);
}

technique Water { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL WaterPS(); } };
technique Leaf { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL LeafPS(); } };

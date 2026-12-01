// 빛줄기·떠다니는 먼지 (2026-11-29 사용자 "빛줄기 떠다니는 먼지 적용하자" — 3D 방, 방 메시 높이 지도가 있을 때만).
// Shaft 기법: 낮은 해상도 타깃에 빛마다 둘레 사각형을 더하기 혼합으로. 픽셀마다 카메라 쪽으로 올라가는 공기 기둥(등각이라 화면 한 점 = 바닥 y 가 높이만큼 앞인 점들)을
//   보이는 면(바닥 y 버퍼 — 벽·유닛이면 그 높이부터, 바닥이면 0)부터 FogTop 까지 10번 보고, 점마다
//   빛까지 3D 거리 감쇠 × 높이 지도 가림(그 점 → 빛 8번, 줄기 높이 견주기 — 기둥·벽 뒤 공기는 어둡다) × 안개 짙기(위로 갈수록 옅고, 천천히 흐르는 구름 무늬)를 더한다.
//   기둥 사이로 새는 빛이 공기에 줄무늬로 남는다. 픽셀마다 잡음으로 표본 자리를 흔들고 늘려 그릴 때 선형으로 번진다.
// Mote 기법: 먼지 한 알(빛 텍스처 작은 점) — 정점 색 rgb = 빛 받은 색(CPU 가 빛 목록으로 셈), a = 바닥에서 뜬 높이 ÷ MoteHeightScale.
//   그 점의 바닥 y(화면 y + 높이)가 그 픽셀에 보이는 면의 바닥 y 보다 뒤(작음)면 버린다 — 벽 뒤 먼지가 벽 위에 비치지 않게.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float2 RectMin;          // 월드 px
float2 RectSize;
float2 Camera;           // 월드 px
float2 ViewSize;         // 월드 px(960×540)
float2 LightPos;         // 월드 px(바닥 자리)
float LightHeight;       // 빛 높이(월드 px — 높이 0 인 빛은 C# 이 FlatLightHeight 로 바꿔 넣음)
float LightRadius;
float3 LightColor;       // 0..1 × 세기 × 빛줄기 세기
float4 Iso;              // (32N, H + 16, N, 높이 지도 칸 수)
float OccHeight;         // 높이 지도 값 1 의 높이(월드 px)
float OccSoft;           // 높이 견주기 가장자리(월드 px)
float FogTop;            // 공기 기둥 꼭대기(월드 px)
float FogFall;           // 짙기가 1/e 로 줄어드는 높이(월드 px)
float Time;              // 초(안개 무늬 흐름)
float MoteHeightScale;   // 먼지 정점 알파 1 의 높이(월드 px)
// 바닥 안개(2026-11-29 — GroundFog 기법)
float GroundFogHeight;   // 안개 두께(월드 px)
float GroundFogDensity;  // 짙기 배율
float3 GroundFogColor;   // 안개 색(빛 지도에 곱함)
float GroundFogAmbient;  // 빛 지도에 더하는 바닥값 — 어두운 곳에서도 아주 옅게 보이게

texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state { Texture = <SpriteTexture>; };

texture GroundTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

texture LightTexture;
sampler2D LightSampler : register(s3) = sampler_state
{
    Texture = <LightTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

texture OccTexture;
sampler2D OccSampler : register(s2) = sampler_state
{
    Texture = <OccTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Tex : TEXCOORD0;
    float2 World : TEXCOORD1;
};

// SpriteBatch 정점 자리는 월드 px 로 넣는다(MatrixTransform = 월드 → 타깃)
VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 tex : TEXCOORD0)
{
    VSOut o;
    o.Position = mul(position, MatrixTransform);
    o.Color = color;
    o.Tex = tex;
    o.World = position.xy;
    return o;
}

float2 CellUv(float2 world)
{
    float u = (world.x - Iso.x) / 32.0;
    float v = (world.y - Iso.y) / 16.0;
    float2 t = float2((v + u) * 0.5, (v - u) * 0.5);
    return (t + 0.5) / Iso.w;
}

float GroundY(float4 g)
{
    return (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
}

float Ign(float2 p)
{
    return frac(52.9829189 * frac(dot(floor(p), float2(0.06711056, 0.00583715))));
}

float Hash(float2 p)
{
    return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
}

// 값 잡음(0..1, 부드러움)
float Noise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = Hash(i), b = Hash(i + float2(1, 0)), c = Hash(i + float2(0, 1)), d = Hash(i + float2(1, 1));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

// 기존 공기 효과는 표시 색 기준으로 조정됐다. HDR 월드에 그대로 더하면
// 마지막 sRGB 변환이 낮은 산란광을 끌어올려 화면 전체가 뿌옇게 보인다.
float3 AirToLinear(float3 color)
{
    color = max(0.0, color);
    return lerp(color / 12.92, pow((color + 0.055) / 1.055, 2.4), step(0.04045, color));
}

// 안개 짙기: 높이로 옅어지고, 바닥 자리에 붙은 두 겹 구름 무늬가 천천히 흐른다
float Density(float2 ground, float h)
{
    float2 q = ground / 110.0 + float2(Time * 0.05, Time * 0.02);
    float n = 0.65 * Noise(q) + 0.35 * Noise(q * 2.3 - float2(Time * 0.04, 0.0));
    return exp(-h / FogFall) * (0.35 + 1.3 * n);
}

float4 ShaftPS(VSOut input) : COLOR0
{
    float2 world = RectMin + input.Tex * RectSize;
    float2 screenUv = (world - Camera) / ViewSize;
    float4 g = tex2Dlod(GroundSampler, float4(screenUv, 0, 0));
    float h0 = g.a > 0.5 ? max(0.0, GroundY(g) - world.y) : 0.0;   // 보이는 면 높이(그 앞 공기만)
    float keep = tex2Dlod(SpriteSampler, float4(input.Tex, 0, 0)).a;
    if (h0 >= FogTop)
        return float4(0, 0, 0, 0);
    float span = FogTop - h0;
    float j = Ign(world * 1.7);
    float sum = 0.0;
    [loop] for (int i = 0; i < 10; i++)
    {
        float h = h0 + span * (i + j) / 10.0;
        float2 p = float2(world.x, world.y + h);                   // 그 높이 공기 점의 바닥 자리
        float2 d = LightPos - p;
        float dist = length(d);
        float v = saturate(1.0 - length(float2(dist, LightHeight - h)) / LightRadius);
        float fall = v * v;
        if (fall <= 0.0)
            continue;
        float occ = 0.0;
        if (dist > 8.0)
        {
            [loop] for (int k = 0; k < 8; k++)
            {
                float s = (k + 0.5) / 8.0;
                float oh = tex2Dlod(OccSampler, float4(CellUv(p + d * s), 0, 0)).r * OccHeight;
                occ = max(occ, saturate((oh - lerp(h, LightHeight, s)) / OccSoft));
            }
        }
        sum += fall * (1.0 - occ) * Density(p, h);
    }
    sum *= span / (10.0 * FogTop);
    return float4(AirToLinear(LightColor * sum * keep), 0);
}

float4 MotePS(VSOut input) : COLOR0
{
    float a = tex2D(SpriteSampler, input.Tex).a;
    float2 screenUv = (input.World - Camera) / ViewSize;
    float4 g = tex2Dlod(GroundSampler, float4(screenUv, 0, 0));
    float surface = g.a > 0.5 ? GroundY(g) : input.World.y;
    float moteGround = input.World.y + input.Color.a * MoteHeightScale;
    if (moteGround < surface - 2.0)
        a = 0.0;
    return float4(AirToLinear(input.Color.rgb) * a, 0);
}

// 바닥 안개(2026-11-29 사용자 "바닥 안개 층 적용하자"): 바닥에 낮게 깔려 천천히 흐르는 안개. 화면 전체 사각형(1/Div 타깃), 픽셀마다
// 보이는 면 높이 h0(바닥 0 — 벽·유닛은 서 있는 바닥에서 그 높이)부터 GroundFogHeight 까지 공기 기둥을 8번 본다(빛줄기와 같은 등각 — 높이 h 의 점 = 바닥 y 가 h 만큼 앞).
// 짙기 = 바닥에서 지수로 옅어짐 × 흐르는 두 겹 무늬 × 큰 얼룩(군데군데 끊김). 색 = 안개 색 × 그 픽셀 빛 지도(횃불 둘레는 따뜻하게 물들고 어둠 속에선 거의 안 보임).
// 벽 높은 곳(h0 ≥ 두께)은 안개 없음 — 벽 밑동·유닛 발목만 잠긴다. 출력은 미리 곱한 알파(늘려 알파 혼합으로 덮음).
float GroundFogDens(float2 ground, float h)
{
    float2 q = ground / 85.0 + float2(Time * 0.035, Time * 0.012);
    float n = 0.6 * Noise(q) + 0.4 * Noise(q * 2.7 - float2(Time * 0.05, -Time * 0.02));
    float patch = Noise(ground / 380.0 + float2(Time * 0.006, Time * 0.004));
    float d = smoothstep(0.35, 0.9, n * 0.55 + patch * 0.7);
    return d * exp(-h / (GroundFogHeight * 0.35));
}

float4 GroundFogPS(VSOut input) : COLOR0
{
    float2 world = RectMin + input.Tex * RectSize;
    float2 screenUv = (world - Camera) / ViewSize;
    float4 g = tex2Dlod(GroundSampler, float4(screenUv, 0, 0));
    float h0 = g.a > 0.5 ? max(0.0, GroundY(g) - world.y) : 0.0;
    if (h0 >= GroundFogHeight)
        return float4(0, 0, 0, 0);
    float span = GroundFogHeight - h0;
    float j = Ign(world * 1.3);
    float sum = 0.0;
    [loop] for (int i = 0; i < 8; i++)
    {
        float h = h0 + span * (i + j) / 8.0;
        sum += GroundFogDens(float2(world.x, world.y + h), h);
    }
    sum *= span / 8.0;
    float a = 1.0 - exp(-sum * GroundFogDensity);
    float3 light = tex2Dlod(LightSampler, float4(screenUv, 0, 0)).rgb;
    // 안개의 색만 선형화하고 광학 두께로 구한 알파는 그대로 유지한다.
    float3 color = AirToLinear(GroundFogColor * (light + GroundFogAmbient));
    return float4(color * a, a);
}

technique GroundFog
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL GroundFogPS();
    }
};

technique Shaft
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL ShaftPS();
    }
};

technique Mote
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MotePS();
    }
};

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
float4 Sky;              // 천장 빛이 닿는 바닥 중심 xy, 반경, 세기
float SkySlope;
float SkyHeight;
float FloorIndex;
// 바닥 안개(2026-11-29 — GroundFog 기법)
float GroundFogHeight;   // 안개 두께(월드 px)
float GroundFogDensity;  // 짙기 배율
float3 GroundFogColor;   // 안개 색(빛 지도에 곱함)
float GroundFogAmbient;  // 빛 지도에 더하는 바닥값 — 어두운 곳에서도 아주 옅게 보이게

texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state { Texture = <SpriteTexture>; };

float HasFlow;
texture FlowTexture;
sampler2D FlowSampler : register(s4) = sampler_state
{
    Texture = <FlowTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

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
    // 이웃 격자가 공유하는 꼭짓점은 같은 값이어야 한다. 정수로 내적한 뒤 소수 배율을 적용해 반올림 차이를 막는다.
    float seed = floor(dot(p, float2(1271.0, 3117.0)));
    return frac(sin(seed * 0.1) * 43758.5453);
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

// 천장 돌 사이의 넓은 틈 하나와 가는 틈 두 개. 바닥을 향해 빛이 퍼진다.
float Slits(float x)
{
    return 0.64 * (1.0 - smoothstep(0.06, 0.42, abs(x + 0.07)))
         + 0.38 * (1.0 - smoothstep(0.02, 0.17, abs(x - 0.41)))
         + 0.24 * (1.0 - smoothstep(0.01, 0.12, abs(x + 0.56)))
         + 0.14 * (1.0 - smoothstep(0.18, 1.0, abs(x)));
}

float SkyVisible(float2 ground, float height)
{
    float occ = 0.0;
    [unroll] for (int i = 1; i <= 6; i++)
    {
        float dz = i * 24.0;
        float2 p = ground - float2(SkySlope * dz, 0);
        float blocker = tex2Dlod(OccSampler, float4(CellUv(p), 0, 0)).r * OccHeight;
        occ = max(occ, smoothstep(-8.0, 8.0, blocker - height - dz));
    }
    return 1.0 - occ;
}

// 위쪽 창의 그림자는 천장 채광에만 곱한다. 횃불, 캐릭터 등불과 주문 빛은 독립적이다.
float3 VaultLight(float2 d)
{
    float2 p = float2(d.x - .72*d.y, 1.98*d.y);
    float farEdge = 1-smoothstep(.68,1.04,length(p));
    float3 color;
    if (FloorIndex == 1)
    {
        // 부서진 장미창. 두 겹의 장식살 사이로 한쪽 호와 몇 장의 꽃잎만 남긴다.
        float r = length(p);
        float a = atan2(p.y, p.x+.0001);
        float lens = abs(sin(4*a))*r;
        float rim = abs(r-.63);
        float lead = smoothstep(.018,.066,min(abs(r-.238),rim));
        float lobes = smoothstep(.034,.126,lens) * smoothstep(.018,.085,abs(r-.44-.135*cos(8*a)));
        float pattern = lead * lerp(.89,lobes,smoothstep(.14,.265,r));
        float missing = smoothstep(.45,.85,p.x-p.y*.53+Noise(p*4)*.38);
        float pane = lerp(pattern,.68,missing);
        color = float3(.53,.73,.99)*(.09+1.04*pane)*lerp(1,.52,missing);
    }
    else if (FloorIndex == 2)
    {
        // 침수된 묘실. 녹슨 격자창을 가로지르는 사슬은 고리가 번갈아 옆면을 보인다.
        float2 bar = abs(frac(float2(p.x*.92+p.y*.47,p.y*.56-p.x*.18)*4)-.5);
        float gate = smoothstep(.035,.185,min(bar.x,bar.y*1.7));
        float u = p.x-.28*p.y-.18+.075*sin(Time*1.08)*(1+.3*p.y);
        float v = p.y*4.6;
        float2 link = float2(u*(13+7*step(.5,frac(v*.5))), (frac(v)-.5)*1.88);
        float chain = smoothstep(.135,.49,abs(length(link)-.72));
        color = float3(.24,.55,.68)*(.22+.69*gate)*(.18+.82*chain);
    }
    else
    {
        // 왕묘의 뾰족창 세 칸과 작은 세잎 장식. 보스전은 바닥의 공격 표식을 가리지 않게 줄인다.
        float x = abs(frac(p.x*2.16+.5)-.5)*2;
        float y = p.y + .19 - abs(p.x)*.24;
        float arch = smoothstep(.01,.16,min(.87-x,y+.51-.36*x*x));
        float quatre = abs(length(float2(x*.22,y+.09))-.13);
        float panes = arch * smoothstep(.01,.055,quatre) * smoothstep(.012,.079,abs(y-.36));
        color = lerp(float3(.63,.43,.235),float3(.59,.26,.185),step(3.5,FloorIndex))
                 *(.16+.82*panes)*(Iso.z>36 ? .55 : 1);
    }
    return color*farEdge*(.65+.55*Noise(p*3.2+Sky.xy*.05));
}

float4 SkySurfacePS(VSOut input) : COLOR0
{
    float2 uv = (input.World - Camera) / ViewSize;
    float4 g = tex2Dlod(GroundSampler, float4(uv, 0, 0));
    float h = g.a > 0.5 ? max(0.0, GroundY(g) - input.World.y) : 0.0;
    float2 ground = input.World + float2(0, h);
    float2 d = (ground + float2(SkySlope * h, 0) - Sky.xy) / Sky.z;
    float3 color = FloorIndex > 0 ? VaultLight(d)
        : float3(.20,.31,.48)*Slits(d.x)*(1-smoothstep(.08,.54,abs(d.y)));
    return float4(color * SkyVisible(ground, h) * Sky.w * tex2D(SpriteSampler, input.Tex).a, 0);
}

float4 SkyAirPS(VSOut input) : COLOR0
{
    float2 uv = (input.World - Camera) / ViewSize;
    float4 g = tex2Dlod(GroundSampler, float4(uv, 0, 0));
    float surface = g.a > 0.5 ? max(0.0, GroundY(g) - input.World.y) : 0.0;
    float h = Sky.y - input.World.y;
    float t = saturate(h / SkyHeight);
    float x = (input.World.x - Sky.x + SkySlope * h) / (Sky.z * (1.0 - 0.35 * t));
    // 창 무늬는 바닥에만 남긴다. 공기 중에는 부드러운 기둥 하나를 아래의 결로 갈라 보인다.
    float beam = 0.78 * (1.0 - smoothstep(0.04, 0.56, abs(x + 0.07)));
    float k = beam * smoothstep(-0.42, 0.45, (h - surface) / Sky.z) * (1.0 - smoothstep(0.46, 1.0, t));
    float2 center = input.World + float2(0, h);
    k *= SkyVisible(center, max(0.0, h)) * Sky.w;
    // 창살 사이로 갈라진 결. 줄기를 따라 곧게 이어지고 아주 느리게 옆으로 흐른다.
    float along = x * (1.0 - 0.10 * t);
    float comb = Noise(float2(along * 9.0 + Time * 0.045 + Sky.x * 0.13, Sky.y * 0.07))
               * (0.62 + 0.76 * Noise(float2(along * 23.0 - Time * 0.03, Sky.x * 0.11)));
    k *= 0.34 + 1.30 * comb;
    k *= 0.72 + 0.50 * Noise(input.World / 77.0 + Time * float2(0.05, -0.022));
    k *= tex2D(LightSampler, uv).a * tex2D(SpriteSampler, input.Tex).a;
    // 바닥 바로 위는 얇게, 위로 올라갈수록 긴 광로를 보이게 한다.
    float3 tint = FloorIndex >= 3 ? float3(.062,.043,.029)
                 : FloorIndex == 2 ? float3(.027,.050,.056) : float3(.039,.050,.066);
    return float4(tint * k * smoothstep(-0.16, 0.36, t), 0);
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

// 바닥 안개 — 1/Div 타깃에는 천천히 흐르는 무늬만 담고, 벽·유닛의 높이와 빛은 원래 해상도에서 적용한다.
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
    // 아래부터 네 층의 광학 두께를 RGBA에 저장한다. 표본을 구간 중앙에 고정해 확대되는 잡음을 막는다.
    float dh = GroundFogHeight / 8.0;
    float4 layers = 0.0;
    [loop] for (int i = 0; i < 4; i++)
    {
        float h = (2.0 * i + 0.5) * dh;
        float d = GroundFogDens(world + float2(0, h), h) + GroundFogDens(world + float2(0, h + dh), h + dh);
        layers = float4(layers.yzw, d);
    }
    return layers * (dh * GroundFogDensity);
}

float4 FlowPS(VSOut input) : COLOR0
{
    float2 p = input.Tex * 2.0 - 1.0;
    float r = length(p);
    float strength = input.Color.a * (1.0 - smoothstep(0.95,1.0,r));
    if (input.Color.b < 0.48)
    {
        // 진행 축 양옆에 서로 반대로 도는 두 소용돌이.
        float2 dir = input.Color.rg * 2.0 - 1.0;
        float2 side = float2(-dir.y, dir.x);
        float x = dot(p,dir), y = dot(p,side);
        float age = input.Color.b / 0.45;
        float2 q = float2(x,abs(y) - 0.28 - 0.22*age);
        float fall = saturate(1.0 - r*r);
        float2 advect = dir*q.y - side*sign(y)*q.x;
        float curl = exp(-dot(q,q)*5.0);
        float2 v = advect * curl * (40.0 + 65.0*age) + side*y*11.0;
        v.y *= 0.5;
        return float4(v, (abs(y)-0.32)*1.5, 0) * (strength*fall);
    }
    float k = (r-input.Color.r) / max(input.Color.g,0.01);
    float angle = atan2(p.y,p.x+0.00001);
    strength *= tex2Dlod(SpriteSampler, float4(angle/6.2831853 + 0.5,0.5,0,0)).r;
    float rough = Noise(input.World * float2(0.055,0.11) + Time*0.65);
    float rim = saturate(1.0 - abs(k + (rough-0.5)*0.65));
    float2 radial = float2(p.x,p.y*0.5) / max(r,0.001);
    float density = rim*1.5 - saturate(-k)*0.92;
    // 전기 고리와 먼지 띠가 겹치지 않도록 먼지는 파면보다 뒤에서 퍼뜨린다.
    float dustFront = saturate(1.0 - abs(k + 0.84 + (rough-0.5)*1.4)*0.76);
    float dust = dustFront * saturate(input.Color.b*2.0-1.01) * smoothstep(0.12,0.80,rough);
    return float4(radial*rim*33.0, density, dust) * strength;
}

float4 GroundFogCompositePS(VSOut input) : COLOR0
{
    float4 g = tex2D(GroundSampler, input.Tex);
    float h0 = g.a > 0.5 ? max(0.0, GroundY(g) - (Camera.y + input.Tex.y * ViewSize.y)) : 0.0;
    // 보이는 면이 걸친 층은 그 위에 남은 비율만 더한다.
    float4 visible = saturate(float4(1, 2, 3, 4) - h0 * (4.0 / GroundFogHeight));
    float4 flow = 0;
    if (HasFlow > 0.5) flow = tex2Dlod(FlowSampler, float4(input.Tex,0,0));
    float2 uv = input.Tex - clamp(flow.xy,-36.0,36.0) / ViewSize;
    float density = dot(tex2D(SpriteSampler, uv), visible) * clamp(1.0 + flow.z, 0.12, 2.5);
    float a = 1.0 - exp(-density);
    float3 light = tex2D(LightSampler, input.Tex).rgb;
    // 안개의 색만 선형화하고 광학 두께로 구한 알파는 그대로 유지한다.
    float3 color = AirToLinear(GroundFogColor * (light + GroundFogAmbient));
    float dust = saturate(flow.w * 0.94) * visible.x;
    float3 earth = float3(0.48,0.35,0.23) * (0.18 + min(light,1.6));
    return lerp(float4(color*a,a),float4(earth,1.0),dust);
}

technique Flow
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL FlowPS();
    }
};

technique GroundFog
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL GroundFogPS();
    }
};

technique GroundFogComposite
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL GroundFogCompositePS();
    }
};

technique SkySurface
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL SkySurfacePS();
    }
};

technique SkyAir
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL SkyAirPS();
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

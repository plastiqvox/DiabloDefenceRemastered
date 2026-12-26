// 바깥 방의 달빛(2026-12-26 숲과 섬). 방 메시 옆 sky.json 이 있을 때만 쓴다.
//  Surface: 빛 지도에 달빛(COLOR0)과 젖은 면의 반짝임(COLOR1)을 더한다.
//    픽셀마다 서 있는 바닥 자리와 높이(바닥 y 버퍼)·법선을 읽고, 달 쪽으로 높이 지도를 따라가 낮은 물건의 또렷한 그림자를,
//    미리 구운 그림(Mask)에서 나뭇가지 사이로 새는 무늬(R)·줄기 그림자(B)·하늘빛(G)을 얻는다.
//  Air: 1/4 해상도에서 가지 사이로 떨어지는 옅은 빛줄기. 바닥에 깔리는 안개는 없다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float2 Camera, ViewSize;  // 월드 px
float4 Iso;               // (32N, H + 16, N, 높이 지도 칸 수)
float3 Moon;              // 달 쪽 방향(Tx, Ty, 위)
float3 MoonColor, Fill, Under;
float2 Span;              // Mask 가 덮는 가운데 칸 좌표, 반폭
float MaxZ;               // 높이 지도 값 1 의 높이(칸)
float Time;
float Air;
float Canopy;             // 1 = 머리 위에 가지가 있는 숲, 0 = 트인 섬
float Sink;               // 바닥보다 낮은 면이 깊을수록 어두워지는 빠르기

texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state { Texture = <SpriteTexture>; };
texture GroundTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture = <GroundTexture>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp;
};
texture NormalTexture;
sampler2D NormalSampler : register(s2) = sampler_state
{
    Texture = <NormalTexture>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp;
};
texture OccTexture;
sampler2D OccSampler : register(s3) = sampler_state
{
    Texture = <OccTexture>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp;
};
texture MaskTexture;
sampler2D MaskSampler : register(s4) = sampler_state
{
    Texture = <MaskTexture>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp;
};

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

float GroundY(float4 g) { return (g.r * 65280.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y; }

float2 Cell(float2 ground)
{
    float u = (ground.x - Iso.x) / 32.0, v = (ground.y - Iso.y) / 16.0;
    return float2(v + u, v - u) * 0.5;
}

// 가지는 밤바람에 조금씩 흔들린다. 그림을 천천히 밀어 바닥의 빛 무늬도 함께 일렁이게 한다.
float3 Shade(float2 cell)
{
    float2 sway = float2(sin(Time * 0.7 + cell.x * 0.21 + cell.y * 0.17), sin(Time * 0.53 + cell.y * 0.26)) * 0.05;
    float2 q = (cell - Span.x) / (2.0 * Span.y) + 0.5;
    float3 still = tex2Dlod(MaskSampler, float4(q, 0, 0)).rgb;
    float moving = tex2Dlod(MaskSampler, float4(q + sway / (2.0 * Span.y), 0, 0)).r;
    return float3(moving, still.gb);
}

struct Lit { float4 Light : COLOR0; float4 Spec : COLOR1; };

Lit SurfacePS(VSOut i)
{
    Lit o;
    o.Light = 0; o.Spec = 0;
    float4 g = tex2D(GroundSampler, i.Tex);
    float4 nt = tex2D(NormalSampler, i.Tex);
    if (g.a < 0.5 && nt.a < 0.05) return o;
    float2 world = Camera + i.Tex * ViewSize;
    float h = g.a > 0.5 ? (GroundY(g) - world.y) / 39.1918 : 0.0;
    float2 cell = Cell(world + float2(0, h * 39.1918));
    float3 raw = nt.rgb * 2.0 - 1.0;
    float len = length(raw);
    bool unit = nt.a < 0.05 || len < 0.63;      // 캐릭터 그림: 방향 없이 고르게 받는다
    float3 n = raw / max(len, 0.001);
    float3 l = float3((Moon.x - Moon.y) * 0.7071068, (Moon.x + Moon.y) * 0.7071068, Moon.z);
    float2 slope = Moon.xy / Moon.z;

    // 관·바위·뿌리처럼 낮은 것의 그림자. 멀리 떨어질수록 가장자리가 부드럽다
    float block = 0.0, z = max(h, 0.0) + (unit ? 0.25 : 0.03);
    // 선 면은 높이 지도에서 제 몸이 차지한 점을 벗어나 출발한다. 아니면 비스듬한 면에 점 크기의 톱니 그림자가 진다
    float2 from = unit ? cell : cell + float2(n.x + n.y, n.y - n.x) * (0.7071068 * 0.20);
    float2 side = float2(-slope.y, slope.x) / max(length(slope), 0.001);
    // 비석처럼 얇은 것도 건너뛰지 않게 높이 지도 한두 점 간격으로 따라간다
    [unroll] for (int k = 0; k < 22; k++)
    {
        float dz = 0.03 + 0.07 * k + 0.0035 * k * k;
        // 멀어질수록 옆으로도 번지게 두 점을 벌려 읽는다
        float2 at = from + slope * dz + 0.5, wide = side * (0.03 + 0.09 * dz);
        float2 top = float2(tex2Dlod(OccSampler, float4((at + wide) / Iso.w, 0, 0)).r, tex2Dlod(OccSampler, float4((at - wide) / Iso.w, 0, 0)).r) * MaxZ;
        // 높이 0 인 칸(바닥이나 허공)은 절벽을 가리지 않는다. 키 큰 줄기의 먼 그림자는 Mask 가 맡으므로 여기서는 끝에 닿기 전에 사라진다
        float2 cover = step(0.02, top) * saturate((top - z - dz) / (0.05 + 0.20 * dz));
        block = max(block, dot(cover, 0.5) * (1.0 - smoothstep(1.2, 2.9, dz)));
    }
    float3 m = Shade(cell - slope * max(h, 0.0) * (unit ? 0.0 : 1.0));
    float flat = unit ? 1.0 : max(1.0 - smoothstep(0.10, 0.40, h), smoothstep(0.35, 0.7, n.z) * (1.0 - smoothstep(1.0, 2.0, h)));
    float trunk = lerp(1.0, m.b, flat);
    float leaf = lerp(1.0, lerp(m.r, 0.72, smoothstep(1.6, 3.6, h)), Canopy);
    float deep = exp(min(0.0, h) * 2.6 * Sink);        // 꺼진 자리에는 달이 들지 않는다
    float ndl = unit ? 0.55 : saturate(dot(n, l) * 0.92 + 0.08);
    // 줄기 뒤쪽 면이 테두리에 한 픽셀씩만 걸려 점선처럼 반짝이지 않게, 거의 옆으로 선 면의 달빛을 거둔다
    if (!unit) ndl *= smoothstep(0.02, 0.30, dot(n, float3(0, 0.8660254, 0.5)));
    float k0 = leaf * trunk * (1.0 - block) * deep;
    // 하늘을 보는 면일수록 하늘빛을, 아래를 보는 면은 바닥 아래의 빛을 받는다
    float up = unit ? 0.62 : 0.5 + 0.5 * n.z;
    float3 sky = Fill * m.g * (0.25 + 0.75 * up) * (0.72 + 0.28 * leaf) * exp(min(0.0, h) * 1.5 * Sink);
    o.Light = float4(MoonColor * (k0 * ndl) + sky + Under * (1.0 - up), 0);
    if (!unit)
    {
        // 달을 등지고 보는 화면이라 젖은 잎과 흙이 달 쪽에서 번들거린다
        float gloss = saturate((1.0 - nt.a) / 0.4);
        float3 half3 = normalize(l + float3(0, 0.8660254, 0.5));
        float s = pow(saturate(dot(n, half3)), lerp(8.0, 70.0, gloss)) * gloss * gloss;
        o.Spec = float4(MoonColor * (s * k0 * m.g * 0.30), 0);
    }
    return o;
}

float Ign(float2 p) { return frac(52.9829189 * frac(dot(floor(p), float2(0.06711056, 0.00583715)))); }

float4 AirPS(VSOut i) : COLOR0
{
    float4 g = tex2D(GroundSampler, i.Tex);
    float2 world = Camera + i.Tex * ViewSize;
    float h0 = g.a > 0.5 ? max(0.0, (GroundY(g) - world.y) / 39.1918) : 0.0;
    float2 slope = Moon.xy / Moon.z;
    float j = Ign(i.Tex * ViewSize * 0.5), sum = 0.0;
    const float top = 7.5;
    [loop] for (int k = 0; k < 14; k++)
    {
        float h = h0 + (top - h0) * (k + j) / 14.0;
        float2 cell = Cell(world + float2(0, h * 39.1918));
        float3 m = Shade(cell - slope * h);
        // 가지 그림자가 있는 숲 안쪽에서만, 땅에 가까울수록 옅게
        sum += smoothstep(0.35, 0.95, m.r) * m.b * smoothstep(0.35, 0.85, m.g) * smoothstep(0.2, 2.6, h) * (1.0 - smoothstep(5.0, top, h));
    }
    return float4(MoonColor * (sum / 14.0 * (top - h0) / top * Air), 0);
}

technique Surface { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL SurfacePS(); } };
technique AirLight { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL AirPS(); } };

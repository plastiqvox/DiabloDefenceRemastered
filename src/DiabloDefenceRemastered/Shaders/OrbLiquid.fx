// 체력·마나 구슬 속 액체. 유리 테와 반사는 ReliquaryOrbArt 가 따로 그린다.
// 수면은 살짝 위에서 본 타원이라 뒤 가장자리와 앞 가장자리 사이로 액체 윗면이 보인다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float Time;
float Level;      // 수위 0~1
float Target;     // 회복이 끝날 수위(없으면 Level 이하)
float Pulse;      // 회복 예정 띠의 짙기
float Tilt;       // 수면 기울기(OrbSlosh)
float Chop;       // 잔물결 세기(OrbSlosh)
float Mana;       // 0 = 체력, 1 = 마나
float RadiusPx;   // 화면에서의 구슬 반지름

#define SURFACE_DEPTH 0.15   // 윗면 타원의 세로 반지름 비율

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

float Hash(float2 p)
{
    p = frac(p * float2(0.1031, 0.1030));
    p += dot(p, p.yx + 33.33);
    return frac((p.x + p.y) * p.x);
}

float Noise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x),
                lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
}

float Fbm(float2 p)
{
    float n = Noise(p) * 0.6;
    p = float2(p.x * 1.62 - p.y * 1.17, p.x * 1.17 + p.y * 1.62) + 7.3;
    return n + Noise(p) * 0.4;
}

// 가로 자리 x 의 수면 높이(아래가 양수). 거의 비거나 가득 차면 물결을 줄여 끝 수위가 정확히 보이게 한다.
float Surface(float level, float x, float phase)
{
    float calm = saturate(min(level, 1.0 - level) * 9.0);
    float wave = sin(x * 4.7 + Time * 2.1 + phase) * 0.6 + sin(x * 8.9 - Time * 3.2 + phase * 1.7) * 0.4;
    return 1.0 - 2.0 * level + Tilt * x + wave * (0.012 * calm + Chop);
}

float4 MainPS(VSOut input) : COLOR0
{
    float2 n = input.Tex * 2.0 - 1.0;
    float rr = dot(n, n);
    float r = sqrt(rr);
    float cover = saturate((1.0 - r) * RadiusPx + 0.5);
    float z = sqrt(saturate(1.0 - rr));

    float mid = 1.0 - 2.0 * Level;
    float depth = SURFACE_DEPTH * sqrt(saturate(1.0 - mid * mid - n.x * n.x));
    float back = Surface(Level, n.x, 0.0) - depth;
    float front = Surface(Level, n.x, 1.9) + depth;
    float filled = saturate((n.y - back) * RadiusPx + 0.5) * step(0.0005, Level);
    float body = saturate((n.y - front) * RadiusPx + 0.5);

    // 둥근 유리 안쪽을 따라 도는 두 겹의 흐름. 앞 겹과 깊은 겹이 반대로 흐른다.
    float lon = atan2(n.x, z + 0.12);
    float2 q = float2(lon * 1.7 + Time * 0.23, n.y * 2.3 - Time * 0.07);
    float bend = Fbm(q * 0.9 + 3.1) - 0.5;
    float nearFlow = Fbm(q + float2(bend * 2.2, bend * 1.6 + Time * 0.05));
    float deepFlow = Fbm(float2(lon * 1.2 - Time * 0.14, n.y * 1.7 + 11.0) - bend * 1.5);
    float strand = smoothstep(0.52, 0.78, nearFlow) * z;
    float murk = smoothstep(0.62, 0.30, deepFlow) * z;

    // 빛은 구운 그림과 같은 식(가운데가 밝고 가장자리가 어두운 구)에 흐름을 얹는다.
    float well = exp(-2.4 * (n.x * n.x + (n.y - 0.25) * (n.y - 0.25)));
    float light = saturate(0.10 + 0.58 * z + 0.20 * well + strand * 0.20 - murk * 0.24 + Chop * 1.6);
    float lowerRing = (r - 0.87) * 12.0;
    float lower = exp(-lowerRing * lowerRing) * max(0.0, n.y);
    float3 blood = float3(19 + 165 * light + 26 * lower, 4 + 20 * light, 9 + 28 * light) + strand * float3(38, 13, 8);
    float3 arcane = float3(5 + 24 * light, 12 + 82 * light + 20 * lower, 27 + 151 * light) + strand * float3(16, 44, 40);
    float3 liquid = lerp(blood, arcane, Mana) / 255.0;

    // 윗면: 뒤쪽은 어둡고 앞 가장자리에 빛이 맺힌다.
    float3 topTint = lerp(float3(214, 74, 66), float3(74, 158, 206), Mana) / 255.0;
    float across = saturate((n.y - back) / max(0.001, front - back));
    float glint = 0.5 + 0.5 * sin(n.x * 6.3 - Time * 1.7 + bend * 5.0);
    float3 top = topTint * (0.42 + 0.34 * across + 0.10 * glint);
    float3 rgb = lerp(top, liquid, body);
    float edge = (n.y - front) * RadiusPx;
    rgb += lerp(float3(0.50, 0.24, 0.20), float3(0.22, 0.42, 0.46), Mana) * exp(-edge * edge * 0.9) * step(0.001, depth);
    // 유리에 맞닿은 액체 아래의 얕은 그늘
    rgb *= 1.0 - 0.16 * body * exp(-max(0.0, edge) * 0.22);

    // 회복 예정량은 지금 수위 위에 옅게 비친다.
    float ahead = saturate((n.y - Surface(max(Level, Target), n.x, 0.0)) * RadiusPx + 0.5) * step(Level + 0.0005, Target);
    float alpha = max(filled, ahead * Pulse) * cover;
    rgb = lerp(liquid, rgb, filled);
    return float4(saturate(rgb) * alpha, alpha) * input.Color;
}

technique OrbLiquid
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};

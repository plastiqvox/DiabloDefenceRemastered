// 로트피스트 부식액. 액막의 경계는 실제 장판 반경, 공중의 방울은 지면 좌표와 높이로 가린다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float Time, Occlude;
float2 Camera, ViewSize;
float4 Pools[10]; // xy = 중심, z = 피해 반경, w = 퍼짐(0..1) 또는 소멸(0..-1)
float4 Flows[10]; // xy = 주로 흐르는 방향, zw = 좌우 갈래의 편차
texture LightTexture;
sampler2D LightSampler : register(s4) = sampler_state
{
    Texture = <LightTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
float4 Iso;
texture HeightMap;
sampler2D HeightSampler : register(s3) = sampler_state
{
    Texture = <HeightMap>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
texture3D NoiseVolume;
sampler3D NoiseSampler : register(s1) = sampler_state
{
    Texture = <NoiseVolume>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Wrap; AddressV = Wrap; AddressW = Wrap;
};
texture GroundTexture;
sampler2D GroundSampler : register(s2) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Tex : TEXCOORD0;
    float3 World : TEXCOORD1;
};

VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 uv : TEXCOORD0)
{
    VSOut o;
    o.World = float3(position.xy, position.z * 4096.0);
    o.Position = mul(float4(position.xy, 0, 1), MatrixTransform);
    o.Color = color;
    o.Tex = uv * 2.0 - 1.0;
    return o;
}

float GroundAt(float2 world)
{
    if (Occlude < 0.5) return -100000.0;
    float4 g = tex2Dlod(GroundSampler, float4((world - Camera) / ViewSize, 0, 0));
    if (g.a < 0.5) return -100000.0;
    return (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
}

float3 Noise(float3 q) { return tex3Dlod(NoiseSampler, float4(q, 0)).rgb; }

// 바닥과 벽을 비춘 조명을 액면에도 반영한다. 그늘에서도 위험 범위는 읽히게 한다.
float3 LightAt(float2 world)
{
    float3 l = tex2Dlod(LightSampler, float4((world - Camera) / ViewSize, 0, 0)).rgb;
    return 0.42 + 0.64 * sqrt(saturate(l));
}

// 끓어오르는 기포. 셀마다 다른 시각에 부풀고 터진 자리에 고리가 잠시 남는다.
float3 Bubbles(float2 pos, float seed)
{
    float2 cell = floor(pos);
    float3 h = Noise(float3(cell * 0.173, seed * 4.0));
    float phase = frac(Time * (0.58 + h.g * 0.84) + h.b * 8.0);
    float2 q = frac(pos) - 0.5 - (h.rg - 0.5) * 0.26;
    float full = 0.15 + 0.15 * h.r;
    float radius = full * smoothstep(0.04, 0.72, phase);
    float pop = smoothstep(0.69, 0.76, phase);
    float d = length(q);
    // 액막은 부풀수록 위로 솟고, 터진 뒤 물결은 바닥 원근을 따라 퍼진다.
    float2 cap = (q + float2(0.0, radius * 0.24)) / max(0.04, radius);
    float dist = length(cap);
    float dome = (1.0 - smoothstep(0.83, 1.04, dist)) * (1.0 - pop) * smoothstep(0.10, 0.32, phase);
    float shine = 1.0 - smoothstep(0.08, 0.38, length(cap + float2(0.32, 0.39)));
    float rim = smoothstep(0.58, 0.93, dist) * saturate(0.46 - cap.x * 0.56 - cap.y * 0.62);
    float3 film = float3(0.86, 0.82, 0.63) * shine + float3(0.42, 0.45, 0.19) * rim
                + float3(0.13, 0.14, 0.036) * saturate(0.5 - cap.y) - float3(0.075, 0.069, 0.031);
    float wave = full + 0.095 * smoothstep(0.69, 1.0, phase);
    float ring = (1.0 - smoothstep(0.0, 0.034, abs(d - wave))) * pop * (1.0 - smoothstep(0.76, 1.0, phase));
    return smoothstep(0.30, 0.53, h.b) * (film * dome + float3(0.34, 0.33, 0.16) * ring);
}

float4 PoolPS(VSOut i) : COLOR0
{
    clip(i.World.y + 1.5 - GroundAt(i.World.xy));
    if (Iso.w > 0.0)
    {
        float2 uv = (i.World.xy - Iso.xy) / float2(32.0, 16.0);
        float2 tile = float2(uv.y + uv.x, uv.y - uv.x) * 0.5 + 0.5;
        clip(min(tile, Iso.z - tile));
        clip(0.06 - tex2Dlod(HeightSampler, float4(tile / Iso.w, 0, 0)).r);
    }
    float2 xy = i.World.xy * float2(1.0, 1.7);
    // 석판의 굴곡은 월드에 고정한다. 퍼진 뒤 가장자리가 끓어 움직이지 않는다.
    float3 stone = Noise(float3(xy * 0.012, 0.77));
    float3 grain = Noise(float3(xy * 0.044 + stone.rg * 0.08, 0.31));
    float2 bend = (stone.rg - 0.5) * 0.54 + (grain.gb - 0.5) * 0.14;
    float r = 100.0, wetDist = 100.0;
    float fade = 0.0;
    for (int k = 0; k < 10; k++)
    {
        float4 pool = Pools[k];
        float2 delta = (i.World.xy - pool.xy) / pool.z;
        float d = length(delta);
        float4 flow = Flows[k];
        float spread = pool.w < 0.0 ? 1.0 : 0.09 + 0.91 * pool.w;
        float2 v = delta + bend * min(d * 2.0, 1.0);
        float along = dot(v, flow.xy);
        float across = dot(v, float2(-flow.y, flow.x));
        // 비대칭으로 뻗는 주 물길과 옆 갈래. 퍼지기 시작할 때는 주 물길이 먼저 흐른다.
        float bias = (0.23 - 0.11 * spread) * flow.z;
        float2 channel = float2(along - bias, across * (1.42 + 0.21 * flow.w));
        float branch = length(float2(along * 1.84, across - 0.26 * flow.w)) + 0.22 * (1.0 - spread);
        float field = min(length(channel), branch + 0.19);
        wetDist = min(wetDist, max(field - 0.86 * spread, d - 1.05));
        r = min(r, d);
        fade = max(fade, saturate(1.0 + pool.w) * saturate((1.12 - d) * 14.0));
    }
    clip(1.12 - r);
    float3 n = Noise(float3(xy * 0.008, Time * 0.042));
    float3 f = Noise(float3(xy * 0.026 + n.rg * 0.14, -Time * 0.081));
    float outline = r + (stone.b - 0.5) * 0.18 + (grain.r - 0.5) * 0.10;
    float mask = 1.0 - smoothstep(0.935, 1.045, outline);
    clip(mask - 0.001);
    float seam = 1.0 - smoothstep(0.01, 0.092, abs(stone.g + 0.19 * grain.r - 0.63));
    float boundary = max(wetDist + (stone.b - 0.5) * 0.34 + (grain.r - 0.5) * 0.21 - 0.19 * seam, outline - 1.0);
    float wet = 1.0 - smoothstep(-0.022, 0.027, boundary);
    float edge = saturate(1.0 - abs(boundary + 0.026) * 27.0);
    // 사이사이 드러나는 침전물과 얇은 올리브색 기름막.
    float sediment = smoothstep(0.31, 0.72, n.g * 0.39 + f.r * 0.37 + stone.b * 0.24);
    float scum = smoothstep(0.5, 0.77, n.r * 0.54 + f.g * 0.33 + grain.b * 0.13);
    float3 liquid = lerp(float3(0.058, 0.051, 0.033), float3(0.191, 0.183, 0.081), sediment);
    liquid = lerp(liquid, float3(0.27, 0.32, 0.066), scum * 0.89);
    float3 normal = normalize(float3((n.rb - 0.5) * 1.45 + (f.rg - 0.5) * 0.48, 1.0));
    float spec = pow(saturate(dot(normal, float3(-0.27, -0.33, 0.905))), 178.0);
    float3 light = LightAt(i.World.xy);
    float3 glint = float3(0.88, 0.87, 0.79) * (spec * 0.58 + edge * smoothstep(0.48, 0.83, f.b) * 0.91);
    float3 bubbles = Bubbles(i.World.xy * float2(0.047, 0.061) + n.rg * 0.05, 0.78)
                   + Bubbles(xy * 0.102, 0.41) * 0.51;
    glint += bubbles * wet / max(light, 0.46);
    float a = mask * smoothstep(0.0, 0.85, fade) * (0.23 + wet * 0.68);
    return float4(max(liquid * light + glint * light * light, 0.0) * a, a);
}

float4 GlobPS(VSOut i) : COLOR0
{
    clip(i.World.z + 2.0 - GroundAt(i.World.xy));
    float2 q = i.Tex * 1.5;
    float3 n = Noise(float3(q * 0.24, Time * 0.9 + i.Color.r * 5.0));
    q *= 1.0 + (n.rg - 0.5) * 0.35;
    float d = dot(q, q);
    float z = sqrt(saturate(1.0 - d));
    float3 normal = normalize(float3(q + (n.gb - 0.5) * 0.25, z + 0.01));
    float2 dir = i.Color.gb * 2.0 - 1.0;
    normal.xy = dir * normal.x + float2(-dir.y, dir.x) * normal.y;
    float shine = pow(saturate(dot(normal, float3(-0.38, -0.49, 0.784))), 40.0);
    float rim = pow(1.0 - z, 2.0);
    float core = smoothstep(0.36, 0.85, n.b * 0.44 + n.r * 0.26 + z * 0.41);
    float3 color = lerp(float3(0.065, 0.060, 0.034), float3(0.40, 0.44, 0.115), core * (0.72 + 0.52 * normal.y));
    color += float3(0.32, 0.27, 0.15) * rim + float3(1.12, 1.08, 0.92) * shine;
    color *= 0.36 + 0.73 * LightAt(i.World.xy);
    float a = (1.0 - smoothstep(0.91, 1.08, d)) * i.Color.a;
    return float4(color * a, a);
}

technique Pool { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL PoolPS(); } };
technique Glob { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL GlobPS(); } };

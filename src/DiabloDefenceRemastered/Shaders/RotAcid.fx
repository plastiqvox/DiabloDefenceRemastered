// 로트피스트 부식액. 액막의 경계는 실제 장판 반경, 공중의 방울은 지면 좌표와 높이로 가린다.
// 웅덩이와 독늪은 같은 담즙 재질(Bile)을 쓴다. 튀는 독물은 두께(Thickness)를 모아 한 액면(Film)으로 그린다.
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
float4 Path;      // 돌진길 독늪: xy = 시작, zw = 다른 끝까지
float4 Swamp;     // x = 피해 반경, y = 차오른 높이(0..1), z = 막 솟는 중(1..0), w = 가운데로 빨려 드는 세기(0..1)
float4 Burst;     // 내려찍은 자리: xy = 중심, z = 맞는 반경, w = 고인 높이(0..1)
float2 Struck;    // x = 내려찍은 뒤 지난 시간(초), y = 젖은 자국의 짙기(0..1)
float Joints;     // 1 = 법선 버퍼에서 석판 이음새를 읽는다
float4 Splashes[8]; // xy = 디딘 자리, z = 지난 시간(초), w = 세기(0이면 빈 칸)
texture LightTexture;
sampler2D LightSampler : register(s4) = sampler_state
{
    Texture = <LightTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
texture FilmTexture;
sampler2D FilmSampler : register(s5) = sampler_state
{
    Texture = <FilmTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
float2 FilmTexel;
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

texture NormalTexture;
sampler2D NormalSampler : register(s6) = sampler_state
{
    Texture = <NormalTexture>;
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

// 바닥에만 고인다. 유닛과 벽에 가린 곳, 방 바깥, 높은 돌 위를 걷어낸다.
void KeepToFloor(float2 world)
{
    clip(world.y + 1.5 - GroundAt(world));
    if (Iso.w > 0.0)
    {
        float2 uv = (world - Iso.xy) / float2(32.0, 16.0);
        float2 tile = float2(uv.y + uv.x, uv.y - uv.x) * 0.5 + 0.5;
        clip(min(tile, Iso.z - tile));
        clip(0.06 - tex2Dlod(HeightSampler, float4(tile / Iso.w, 0, 0)).r);
    }
}

// 독늪과 웅덩이가 함께 쓰는 담즙. boundary는 물가에서 0, 안쪽으로 음수. rising은 바닥에서 솟는 중(1..0).
float4 Bile(float2 world, float3 stone, float3 grain, float boundary, float mask, float stain, float2 slope, float crest, float rising)
{
    float2 xy = world * float2(1.0, 1.7);
    float3 n = Noise(float3(xy * 0.008, Time * 0.042));
    float3 f = Noise(float3(xy * 0.026 + n.rg * 0.14, -Time * 0.081));
    float wet = 1.0 - smoothstep(-0.026, 0.020, boundary);
    float deep = smoothstep(0.0, 0.34, -boundary);
    float edge = saturate(1.0 - abs(boundary + 0.030) * 23.0);
    float sediment = smoothstep(0.31, 0.72, n.g * 0.39 + f.r * 0.37 + stone.b * 0.24);
    float scum = smoothstep(0.46, 0.75, n.r * 0.54 + f.g * 0.33 + grain.b * 0.13);
    float3 liquid = lerp(float3(0.118, 0.124, 0.040), float3(0.235, 0.246, 0.074), sediment);
    liquid = lerp(liquid, float3(0.33, 0.42, 0.070), scum * 0.92) * (0.72 + 0.42 * deep);
    float3 normal = normalize(float3((n.rb - 0.5) * 1.45 + (f.rg - 0.5) * 0.48 + slope * 0.62, 1.0));
    float spec = pow(saturate(dot(normal, float3(-0.27, -0.33, 0.905))), 90.0);
    float3 light = max(LightAt(world), 0.66);   // 담즙은 그늘에서도 스스로 조금 빛난다
    float3 glint = float3(0.88, 0.87, 0.72) * (spec * 0.52 + edge * smoothstep(0.42, 0.80, f.b) * (0.80 + 0.5 * rising));
    glint += float3(0.34, 0.39, 0.13) * saturate(crest) * (0.35 + 0.65 * f.g);
    // 솟는 동안에는 굵은 거품이 바닥에서 밀고 올라온다.
    float3 bubbles = Bubbles(world * float2(0.047, 0.061) + n.rg * 0.05, 0.78)
                   + Bubbles(xy * 0.102, 0.41) * 0.51
                   + Bubbles(world * float2(0.031, 0.043) + f.rg * 0.06, 0.13) * (0.35 + 1.05 * rising);
    glint += bubbles * wet / max(light, 0.46);
    float a = mask * lerp(stain, 0.58 + 0.35 * deep, wet);
    return float4(max(liquid * light + glint * light * light, 0.0) * a, a);
}

float4 PoolPS(VSOut i) : COLOR0
{
    KeepToFloor(i.World.xy);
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
    float outline = r + (stone.b - 0.5) * 0.18 + (grain.r - 0.5) * 0.10;
    float mask = 1.0 - smoothstep(0.935, 1.045, outline);
    clip(mask - 0.001);
    float seam = 1.0 - smoothstep(0.01, 0.092, abs(stone.g + 0.19 * grain.r - 0.63));
    float boundary = max(wetDist + (stone.b - 0.5) * 0.34 + (grain.r - 0.5) * 0.21 - 0.19 * seam, outline - 1.0);
    return Bile(i.World.xy, stone, grain, boundary, mask, 0.20, 0.0, 0.0, 0.0) * smoothstep(0.0, 0.85, fade);
}

// 돌진길에 차오르는 독늪. 원형 웅덩이처럼 흘러 퍼지지 않고 석판의 이음새와 낮은 골에서 솟아 길을 덮는다.
// 물가는 도형이 아니라 바닥 높낮이가 정한다(2026-12-23 사용자 "둥근사각형으로 표시되는거 자체가 이질감이"). 폭이 넓어졌다 좁아지고
// 가장자리에서는 높은 돌이 드러나며 이음새를 따라 바깥으로 샌다. 가장 넓은 곳도 발이 닿으면 다치는 거리(반경 26 + 몸 14) 안이다.
// 빠질 때도 같은 골로 스며든다. 디딘 자리는 잠깐 파이고 물결이 번진다.
float4 SwampPS(VSOut i) : COLOR0
{
    KeepToFloor(i.World.xy);
    float2 rel = i.World.xy - Path.xy;
    float len = max(length(Path.zw), 1.0);
    float t = saturate(dot(rel, Path.zw) / (len * len));
    float reach = length(rel - Path.zw * t) / Swamp.x;
    clip(1.55 - reach);
    float2 xy = i.World.xy * float2(1.0, 1.7);
    float3 broad = Noise(float3(xy * 0.0058, 0.77));
    float3 stone = Noise(float3(xy * 0.012, 0.77));
    float3 grain = Noise(float3(xy * 0.044 + stone.rg * 0.08, 0.31));

    float2 slope = 0.0;
    float crest = 0.0, hole = 0.0;
    for (int k = 0; k < 8; k++)
    {
        float4 s = Splashes[k];
        float2 q = (i.World.xy - s.xy) * float2(1.0, 1.55);
        float r = length(q);
        float w = r - 12.0 - 104.0 * s.z;
        float env = s.w * exp(-3.1 * s.z - w * w * 0.011);
        slope += q / max(r, 1.0) * sin(w * 0.40) * env;
        crest += env * smoothstep(-0.2, 1.0, cos(w * 0.40));
        hole = max(hole, s.w * saturate(1.0 - 3.4 * s.z) * (1.0 - smoothstep(6.0, 17.0, r)));
    }

    // 솟기 직전: 물결이 가운데로 감겨 들고 한복판이 꺼지며 가장자리가 물러난다
    float2 inner = (rel - Path.zw * 0.5) * float2(1.0, 1.55);
    float far = length(inner), coil = far * 0.26 + Time * 26.0 + 2.0 * atan2(inner.y, inner.x);
    float whirl = Swamp.w * smoothstep(0.0, 14.0, far) * (1.0 - smoothstep(0.7, 1.5, far / Swamp.x));
    slope += inner / max(far, 1.0) * sin(coil) * whirl * 0.8;
    crest += whirl * smoothstep(0.1, 1.0, cos(coil)) * 0.7;
    hole = max(hole, Swamp.w * 0.8 * (1.0 - smoothstep(5.0, 24.0, far)));

    float seam = 1.0 - smoothstep(0.01, 0.092, abs(stone.g + 0.19 * grain.r - 0.63));
    float ends = smoothstep(-0.2, 2.6, min(t, 1.0 - t) * len / Swamp.x + (stone.r - 0.5) * 1.6);
    float d = reach / ((1.30 - 0.62 * smoothstep(0.34, 0.64, broad.r)) * lerp(0.66, 1.0, ends));
    float bed = stone.b * 0.72 + grain.r * 0.36 + 1.45 * smoothstep(0.30, 1.45, d) - seam * 0.42;
    float outline = reach + (stone.b - 0.5) * 0.24 + (grain.r - 0.5) * 0.13;
    float boundary = max(bed - 1.30 * Swamp.y + hole * 0.95 + Swamp.w * 0.55 * smoothstep(0.55, 1.1, reach), (outline - 1.42) * 0.8);
    float mask = 1.0 - smoothstep(0.92, 1.50, outline);   // 젖은 돌이 마른 돌로 서서히 넘어간다
    clip(mask - 0.001);
    mask = lerp(mask, 1.0, 1.0 - smoothstep(-0.10, 0.0, boundary));
    return Bile(i.World.xy, stone, grain, boundary, mask, 0.30 * saturate(Swamp.y * 2.0), slope, crest, Swamp.z);
}

// 석판 이음새: 마주 보는 두 비탈이 서로를 향하는 골(GroundGlow.fx 의 Groove 와 같은 방법).
float Groove(float2 suv, float px)
{
    float2 d = px / ViewSize;
    float4 l = tex2Dlod(NormalSampler, float4(suv - float2(d.x, 0), 0, 0));
    float4 r = tex2Dlod(NormalSampler, float4(suv + float2(d.x, 0), 0, 0));
    float4 u = tex2Dlod(NormalSampler, float4(suv - float2(0, d.y), 0, 0));
    float4 b = tex2Dlod(NormalSampler, float4(suv + float2(0, d.y), 0, 0));
    return ((l.r - r.r) + (u.g - b.g)) * step(0.70, min(min(l.b, r.b), min(u.b, b.b)));
}

// 내려찍은 주먹에서 터져 나온 담즙. 물마루가 밖으로 밀려나며 바닥을 덮고, 맞는 반경 바로 안쪽에서 들쭉날쭉하게 멎는다. 밖으로는 나가지 않는다.
// 높은 돌은 드러난 채라 원판으로 보이지 않고, 빠질 때는 낮은 돌과 석판 이음새에 끝까지 남는다.
float4 CrushPS(VSOut i) : COLOR0
{
    KeepToFloor(i.World.xy);
    float2 rel = (i.World.xy - Burst.xy) * float2(1.0, 1.4);   // 판정과 같이 바닥 세로를 편다(MordenBody.Depth)
    float dist = length(rel);
    float r = dist / Burst.z;
    clip(1.0 - r);
    float2 xy = i.World.xy * float2(1.0, 1.7);
    float3 broad = Noise(float3(xy * 0.0070, 0.21));
    float3 stone = Noise(float3(xy * 0.012, 0.77));
    float3 grain = Noise(float3(xy * 0.044 + stone.rg * 0.08, 0.31));
    float2 suv = (i.World.xy - Camera) / ViewSize;
    float joint = Joints * saturate(smoothstep(0.05, 0.18, Groove(suv, 0.7)) + 0.8 * smoothstep(0.04, 0.16, Groove(suv, 1.8)));
    float2 relief = (tex2Dlod(NormalSampler, float4(suv, 0, 0)).rg - 0.5) * Joints;
    float seam = 1.0 - smoothstep(0.01, 0.092, abs(stone.g + 0.19 * grain.r - 0.63));

    float front = Burst.z * 1.12 * (1.0 - exp(-7.0 * Struck.x - 0.12));
    float q = dist - front + (stone.r - 0.5) * 34.0;
    float env = exp(-q * q * 0.0034 - 2.3 * Struck.x);
    float2 slope = rel / max(dist, 1.0) * sin(q * 0.21) * env * 1.5 + relief * 1.3;   // 얇은 액막이라 잠긴 돌의 굴곡이 비친다
    float crest = env * smoothstep(-0.1, 1.0, cos(q * 0.21));
    float hole = saturate(1.25 - 2.6 * Struck.x) * (1.0 - smoothstep(-34.0, -8.0, q));   // 물마루가 지나간 가운데는 잠깐 빈다

    float outline = r + 0.13 * stone.b + 0.06 * grain.r;
    float level = saturate(Burst.w * 1.40 - 0.40 * r);
    float bed = broad.g * 0.60 + stone.b * 0.34 + grain.r * 0.09 - seam * 0.14 - joint * 0.40 + 0.34 * smoothstep(0.80, 1.04, outline);
    float boundary = max(bed - 0.98 * level + hole * 0.9, max((outline - 1.05) * 1.2, q * 0.03));
    float mask = (1.0 - smoothstep(0.98, 1.07, outline)) * (1.0 - smoothstep(0.0, 12.0, q)) * Struck.y;
    clip(mask - 0.001);
    float4 bile = Bile(i.World.xy, stone, grain, boundary, mask, 0.26, slope, crest, 0.0);
    bile.rgb *= 1.0 - 0.42 * joint * (1.0 - smoothstep(-0.05, 0.03, boundary));   // 이음새는 깊어 짙게 비친다
    return bile;
}

// 바닥에 떨어져 눌린 얼룩.
float4 StainPS(VSOut i) : COLOR0
{
    KeepToFloor(i.World.xy);
    float2 q = i.Tex * 1.12;
    float d = dot(q, q);
    float3 color = lerp(float3(0.066, 0.076, 0.021), float3(0.235, 0.280, 0.060), sqrt(saturate(1.0 - d)) * (0.55 + 0.45 * i.Color.r));
    color *= 0.55 + 0.55 * LightAt(i.World.xy);
    float a = (1.0 - smoothstep(0.80, 1.05, d)) * i.Color.a;
    return float4(color * a, a);
}

// 공중에 뜬 독물의 두께. r = 두께, g·b·a = 두께를 곱한 색조, 엉긴 정도(1이면 살점 섞인 덩어리, 0이면 묽은 독물), 속에서 나는 빛. 유닛 뒤로 넘어간 몫은 여기서 빠진다.
float4 ThicknessPS(VSOut i) : COLOR0
{
    clip(i.World.z + 2.0 - GroundAt(i.World.xy));
    float k = saturate(1.0 - dot(i.Tex, i.Tex));
    k *= k * i.Color.a;
    return float4(k, k * i.Color.r, k * i.Color.g, k * i.Color.b);
}

// 탄으로 날아가는 덩어리가 바닥에 비추는 빛. 어두운 바닥에서도 탄이 있는 자리가 보인다. 알파 0이라 더해지기만 한다.
float4 GlowPS(VSOut i) : COLOR0
{
    KeepToFloor(i.World.xy);
    float k = saturate(1.0 - dot(i.Tex, i.Tex));
    return float4(float3(0.36, 0.44, 0.070) * k * k * i.Color.a, 0.0);
}

// 모은 두께가 문턱을 넘는 곳이 액면이다. 기울기로 볼록한 면을 세워 방울이든 막이든 같은 빛을 받는다.
// 매끈한 덩어리로 부풀지 않게 물결로 휘고, 얇은 막은 난류를 따라 찢는다.
float4 FilmPS(VSOut i) : COLOR0
{
    float3 curl = Noise(float3(i.World.xy * 0.031, Time * 1.3)) - 0.5;
    float3 tear = Noise(float3(i.World.xy * 0.060 + curl.rg * 0.25, 0.4 + Time * 1.9)) - 0.5;
    float2 uv = (i.World.xy - Camera) / ViewSize;
    // 엉긴 덩어리의 윤곽은 조각이 만든다. 바닥에 고정된 난류로 휘면 날아가는 동안 떨린다.
    float4 rest = tex2Dlod(FilmSampler, float4(uv, 0, 0));
    float loose = 1.0 - saturate(1.3 * rest.b / max(rest.r, 0.01));
    uv += (curl.rg * 3.5 + tear.rg * 1.4) * loose / ViewSize;
    float4 f = tex2Dlod(FilmSampler, float4(uv, 0, 0));
    float h = f.r - 0.27 - loose * max(0.0, tear.b * 0.8 + curl.b * 0.5) * f.r * exp(-0.9 * f.r);
    clip(h);
    float2 slope = float2(tex2Dlod(FilmSampler, float4(uv + FilmTexel * float2(1.25, 0), 0, 0)).r - tex2Dlod(FilmSampler, float4(uv - FilmTexel * float2(1.25, 0), 0, 0)).r,
                          tex2Dlod(FilmSampler, float4(uv + FilmTexel * float2(0, 1.25), 0, 0)).r - tex2Dlod(FilmSampler, float4(uv - FilmTexel * float2(0, 1.25), 0, 0)).r);
    float3 normal = normalize(float3(-slope * 1.5 / (0.28 + h) + (tear.gb * 0.45 + curl.rb * 0.5) * loose, 0.80));
    float thick = 1.0 - exp(-1.25 * h);
    float lit = saturate(dot(normal, float3(-0.38, -0.49, 0.784)));
    float shine = pow(lit, 34.0);
    // 얇은 막은 빛이 비쳐 밝고 누렇고, 두꺼운 덩어리는 짙다.
    float3 color = lerp(float3(0.43, 0.50, 0.105), float3(0.185, 0.220, 0.050), saturate(thick * 1.15 + (f.g / f.r - 0.5) * 0.5));
    // 덩어리는 검누런 찌꺼기와 묵은 담즙이 얼룩지고, 얇은 가장자리만 빛이 비친다.
    float clot = f.b / f.r;
    float3 murk = lerp(float3(0.058, 0.036, 0.018), float3(0.310, 0.325, 0.070), smoothstep(0.34, 0.80, f.g / f.r)) + float3(0.36, 0.38, 0.09) * (1.0 - thick) * (1.0 - thick);
    color = lerp(color, murk, clot * 0.92);
    color *= 0.42 + 0.78 * lit;
    color += float3(0.92, 0.92, 0.68) * shine * 0.55;
    color *= 0.50 + 0.24 * clot + 0.58 * LightAt(i.World.xy);   // 날아오는 덩어리는 그늘에서도 읽혀야 한다
    color += float3(0.62, 0.72, 0.090) * (f.a / f.r) * smoothstep(0.12, 0.75, thick);   // 탄은 찌꺼기 틈으로 속이 빛난다
    float a = smoothstep(0.0, 0.11, h) * lerp(0.50, 0.94, thick);
    return float4(color * a, a);
}

// 매끈한 독방울. r = 방울마다의 씨, g·b = 나아가는 방향(0.5 가 0), a = 짙기.
float4 DropPS(VSOut i) : COLOR0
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
technique Swamp { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL SwampPS(); } };
technique Crush { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL CrushPS(); } };
technique Stain { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL StainPS(); } };
technique Glow { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL GlowPS(); } };
technique Thickness { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL ThicknessPS(); } };
technique Film { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL FilmPS(); } };
technique Drop { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL DropPS(); } };

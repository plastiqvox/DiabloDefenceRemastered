// 메테오의 위치와 크기는 월드 좌표, 시간은 실제 투사체·효과·장판의 진행률이다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif
float4x4 MatrixTransform;
float Progress, Seed, Time, FootY, Occlude;
float2 Camera, ViewSize, HeroFoot;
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
    float2 World : TEXCOORD1;
};
VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 uv : TEXCOORD0)
{
    VSOut o;
    o.World = position.xy;
    o.Position = mul(position, MatrixTransform);
    o.Color = color;
    o.Tex = uv;
    return o;
}
float3 Noise(float3 p) { return tex3Dlod(NoiseSampler, float4(p, 0)).rgb - 0.5; }

float Cover(float2 world)
{
    if (Occlude < 0.5) return 1.0;
    float4 g = tex2Dlod(GroundSampler, float4((world-Camera)/ViewSize,0,0));
    if (g.a < 0.5) return 1.0;
    float y = (g.r*65280.0 + g.g*255.0)/16.0 - 512.0 + Camera.y;
    if (y > FootY + 2.0) return 0.0;
    return (abs(y-HeroFoot.y) < 0.1 && abs(world.x-HeroFoot.x) < 38.0) ? 0.16 : 1.0;
}

// 몸을 알아볼 자리의 불과 연기를 걷는다(Clearing.cs 와 같은 식). xy = 가운데(월드 px), zw = 반지름의 역수. 앞은 주인공의 머리와 어깨, 뒤는 쓰러진 보스.
float4 ClearHero, ClearFallen;
float2 ClearAmount;
float Clear(float2 world)
{
    float4 d = (world.xyxy - float4(ClearHero.xy, ClearFallen.xy)) * float4(ClearHero.zw, ClearFallen.zw);
    d.xy = 1.0 - ClearAmount * (1.0 - smoothstep(0.375, 1.0, sqrt(float2(dot(d.xy, d.xy), dot(d.zw, d.zw)))));
    return d.x * d.y;
}

// 짙은 재와 불꽃 사이에 달아오른 주황색 띠가 드러난다.
float3 Heat(float h)
{
    float3 c = lerp(float3(0.052,0.038,0.032),float3(0.36,0.061,0.012),smoothstep(0.10,0.39,h));
    c = lerp(c, float3(1.21,0.42,0.036), smoothstep(0.36,0.60,h));
    return lerp(c, float3(1.95,1.48,0.68),smoothstep(0.59,0.96,h));
}

// VolumeFire.fx 와 같은 불색
float3 Blaze(float t)
{
    float3 c = lerp(float3(0.17, 0.028, 0.010), float3(0.44, 0.070, 0.018), smoothstep(0.02, 0.26, t));
    c = lerp(c, float3(0.86, 0.27, 0.052), smoothstep(0.22, 0.46, t));
    c = lerp(c, float3(1.16, 0.60, 0.17), smoothstep(0.42, 0.68, t));
    return lerp(c, float3(1.52, 1.18, 0.60), smoothstep(0.66, 0.98, t));
}

// 충돌로 깨진 석판 한 장. f 는 바닥 좌표(화면 세로의 2배)다. 가운데 조각은 잘고 바깥 조각은 방사형으로 길다.
// 가장 가까운 두 중심의 수직이등분선까지 재므로 조각의 변이 곧고 모서리가 날카롭다.
#define BREAK_REACH 2.05
#define BREAK_COUNT 4.1
float Plate(float2 f, out float2 center, out float3 rnd)
{
    float r = max(length(f), 0.03);
    float squeeze = pow(r / BREAK_REACH, 0.62) * BREAK_COUNT / r;
    float2 q = f * squeeze + 0.5;
    float2 cell = floor(q);
    float2 at = q - cell;
    float2 key = cell + floor(Seed * float2(61.0, 47.0));
    float2 a = 0.0, b = 0.0;
    float da = 64.0, db = 64.0;
    rnd = 0.0;
    [loop] for (int y = -1; y <= 1; ++y)
    {
        [unroll] for (int x = -1; x <= 1; ++x)
        {
            float2 o = float2(x, y);
            float3 k = frac((key + o).xyx * float3(0.1031, 0.1030, 0.0973));
            k += dot(k, k.yzx + 33.33);
            float3 h = frac((k.xxy + k.yzz) * k.zyx);
            float2 d = o + 0.07 + h.xy * 0.86 - at;
            float v = dot(d, d);
            float first = step(v, da);
            float second = (1.0 - first) * step(v, db);
            b = lerp(lerp(b, d, second), a, first);
            db = lerp(lerp(db, v, second), da, first);
            a = lerp(a, d, first);
            da = lerp(da, v, first);
            rnd = lerp(rnd, h, first);
        }
    }
    float2 c = q + a - 0.5;
    float cr = max(length(c), 0.02);
    center = c / cr * BREAK_REACH * pow(cr / BREAK_COUNT, 1.0 / 0.62);
    float edge = (db - da) * 0.5 / max(length(b - a), 0.05) / (squeeze * 0.82);
    // 안쪽 판의 절반 남짓은 가운데에서 뻗는 결을 따라 한 번 더 갈라져 모난 조각이 섞인다. 두 쪽은 높이와 기울기가 다르다.
    float turn = (rnd.x - 0.5) * 1.7;
    float2 grain = float2(cos(turn), sin(turn)) / max(length(center), 0.05);
    float v = dot(f - center, float2(-center.y * grain.x - center.x * grain.y, center.x * grain.x - center.y * grain.y)) + (rnd.y - 0.5) * 0.12;
    float split = step(rnd.z, 0.58) * step(length(center), 1.45);
    rnd = lerp(rnd, frac(rnd * 5.7 + step(0.0, v) * float3(0.37, 0.61, 0.53)), split);
    return lerp(edge, min(edge, abs(v)), split);
}

texture StoneTexture;
float HasStone;
sampler2D StoneSampler : register(s3) = sampler_state
{
    Texture = <StoneTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Wrap; AddressV = Wrap;
};

float TickAge;
float Ember;          // 찍힌 자리의 붉은 기운(아르켄의 지팡이 1, 문지기 기사 0)
float Hollow;         // 찍은 손이 덮고 있어 먼지가 비는 반경(먼지 그림의 단위 길이). 없으면 0

// 용암 위에서 피어오른 가는 연무. 분출 직후에는 아래쪽에만 주황빛이 남는다.
float4 VaporPS(VSOut i) : COLOR0
{
    float fade = smoothstep(0.18, 0.36, Progress) * (1.0 - smoothstep(0.84, 1.0, Progress));
    float cover = Cover(i.World);
    if (fade * cover <= 0.0) return 0;
    float2 p = (i.Tex - 0.5) * float2(2.95, 3.35) - float2(0.0, 0.55);
    float t = Progress * 3.0;
    float3 q = float3(p.x * 0.51, p.y * 0.39 + t * 0.47, Seed * 13.0 + t * 0.17);
    float3 wind = Noise(q);
    float3 curl = Noise(q * 2.08 + wind * 0.43);
    float3 fine = Noise(q * 3.81 + curl * 0.35);
    float4 smoke = 0;
    [unroll] for (int j = 0; j < 4; j++)
    {
        float angle = Seed * 6.28 + j * 1.57;
        float2 root = float2(cos(angle), sin(angle)) * 0.61;
        float h = root.y - p.y;
        float width = 0.13 + saturate(h) * 0.29;
        float dx = p.x - root.x + (wind.r * 0.57 + curl.g * 0.21 + 0.13 * sin(t * 2.4 + j)) * (0.38 + h);
        float density = smoothstep(0.0, 0.25, h) * (1.0 - smoothstep(0.54, 1.53, h));
        density *= 1.0 - smoothstep(0.0, width, abs(dx));
        density *= saturate(0.54 + 1.22 * curl.r + 0.67 * fine.g + 0.39 * wind.b);
        float3 soot = lerp(float3(0.05,0.042,0.038), float3(0.61,0.56,0.51), saturate(0.52 + wind.g + fine.b));
        soot += float3(0.52,0.124,0.012) * exp(-h * 3.5) * (0.48 + 0.52 * sin(Progress * 3.14159));
        smoke += (1.0 - smoke.a) * float4(soot, 1.0) * density * 0.82;
    }
    return smoke * (fade * cover) * i.Color * Clear(i.World);
}

// 빛 합성까지 끝난 바닥 그림. 깨진 조각이 이 그림을 그대로 싣고 꺼지거나 들린다.
texture SceneTexture;
float HasScene, Unit;   // Unit = 반경(월드 px)
sampler2D SceneSampler : register(s4) = sampler_state
{
    Texture = <SceneTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

// 깨진 판의 윗면 높이. 바닥이 0, 단위는 피해 반경이다.
float Slab(float2 f, float2 center, float3 rnd, float lift, out float2 tilt)
{
    float rc = length(center);
    float2 dir = center / max(rc, 0.05);
    float inner = 1.0 - smoothstep(0.30, 1.05, rc);
    float rim = exp(-(rc - 1.18) * (rc - 1.18) * 7.0);
    float far = 1.0 - smoothstep(1.25, 1.95, rc);
    // 가운데는 꺼지며 안쪽으로 기울고, 둘레는 안쪽 끝이 들려 바깥으로 젖혀진다.
    float height = -0.115 * inner - 0.12 * (1.0 - smoothstep(0.32, 0.62, rc + rnd.x * 0.22)) + 0.060 * rim + (rnd.z - 0.5) * 0.085 * far;
    tilt = (dir * (0.11 * inner - 0.10 * rim) + (rnd.xy - 0.5) * 0.15 * far) * lift;
    return height * lift + dot(tilt, f - center);
}

float4 CraterPS(VSOut i) : COLOR0
{
    if (Occlude > 0.5)
        clip(0.5 - tex2Dlod(GroundSampler, float4((i.World - Camera) / ViewSize, 0, 0)).a);
    float2 p = (i.Tex - 0.5) * 4.6;
    float span = length(p * float2(1.0, 2.0));
    clip(2.45 - span);
    float secs = Progress * 3.0;
    float3 n = Noise(float3(p * float2(0.42, 0.84), Seed * 13.0));
    float3 grit = Noise(float3(p * float2(1.55, 3.1), Seed * 6.0));

    // 충돌 순간 판이 크게 튀었다가 주저앉는다. 피해 구역이 끝나면 단차와 틈이 함께 닫힌다.
    float close = 1.0 - smoothstep(0.88, 1.0, Progress);
    float open = smoothstep(0.0, 0.016, Progress) * close;
    float lift = open * (1.0 + 0.85 * exp(-secs * 7.5) * cos(secs * 20.0));
    float beat = smoothstep(0.0, 0.06, TickAge) * (1.0 - smoothstep(0.06, 0.38, TickAge));
    // 실제 피해 구역은 월드 좌표의 원이다. 구덩이는 바닥에 눕히고, 붉은 실금으로 원의 끝까지 알린다.
    float zone = 1.0 - smoothstep(0.93, 1.09, length(p) + 0.10 * n.b);
    // 맞은 순간 가장 뜨겁고 가장자리부터 식는다. 실금에는 끝날 때까지 붉은 기운이 남는다.
    float heat = 0.37 + 0.73 * exp(-secs * (0.62 + 0.50 * smoothstep(0.4, 1.6, span))) + 0.10 * beat;
    heat *= 1.0 - smoothstep(0.85, 0.985, Progress);
    // 가운데는 웅덩이가 가라앉고, 바깥 틈에는 용암이 윗면 가까이 비집고 올라와 있다.
    float level = lerp(-0.105 - 0.055 * (1.0 - exp(-secs * 1.1)), -0.030, smoothstep(0.55, 1.25, span + n.g * 0.3));

    // 위에서 아래로 내려가며 처음 만나는 판을 찾고, 그 사이를 다시 좁힌다.
    float2 center = 0.0, tilt = 0.0;
    float3 rnd = 0.0;
    float before = 0.18, surface = -0.4, edge = 0.0, width = 0.0, top = 0.0, hit = 0.0;
    [loop] for (int k = 0; k < 26; ++k)
    {
        float z = hit > 0.5 ? (before + surface) * 0.5 : 0.162 - k * 0.018;
        float2 f = float2(p.x, (p.y + z) * 2.0);
        float2 c, t;
        float3 h;
        float e = Plate(f, c, h);
        float y = Slab(f, c, h, lift, t);
        float reach = smoothstep(0.0, 0.5, 2.0 - length(f) + n.r * 1.5 + 0.35 * zone);
        float w = open * reach * max(lerp(0.008, 0.040, 1.0 - smoothstep(0.45, 1.6, length(c))) * (0.45 + h.y), 0.027 * zone);
        float inside = step(w, e) * step(z, y + 0.0005);
        before = lerp(z, before, inside);
        surface = lerp(surface, z, inside);
        center = lerp(center, c, inside);
        tilt = lerp(tilt, t, inside);
        rnd = lerp(rnd, h, inside);
        edge = lerp(edge, e, inside);
        width = lerp(width, w, inside);
        top = lerp(top, y, inside);
        hit = max(hit, inside);
    }
    // 윗면보다 한참 아래에서 만났으면 틈을 지나 옆면에 닿은 것이다.
    float side = smoothstep(0.006, 0.014, top - surface);

    // 얕은 곳부터 검은 딱지가 앉고, 남은 틈이 붉게 버틴다.
    float2 pool = float2(p.x, (p.y + level) * 2.0);
    float2 drift = float2(cos(Seed * 6.2832), sin(Seed * 6.2832)) * secs * 0.045;
    float3 stream = Noise(float3(pool * 0.52 - drift, Seed * 9.0 + secs * 0.05));
    float3 ripple = Noise(float3(pool * 1.35 + stream.xy * 0.55 - drift * 1.7, Seed + secs * 0.08));
    float vein = 1.0 - smoothstep(0.0, 0.10 + 0.16 * heat, abs(stream.g + ripple.r * 0.42));
    float melt = heat * (1.04 - 0.12 * length(pool)) + 0.55 * ripple.b * (0.35 + heat) + 0.22 * vein - 0.10;
    float skin = smoothstep(-0.10, 0.12, stream.b * 0.9 + ripple.g * 0.55 + 0.40 - heat * 0.72) * (1.0 - 0.88 * vein);
    skin *= 1.0 - smoothstep(0.9, 1.4, span);
    float3 lava = lerp(Blaze(saturate(melt)), float3(0.052, 0.031, 0.024) * (0.7 + ripple.b) + Blaze(heat * 0.35) * 0.20, skin * 0.92);
    lava = lerp(float3(0.016, 0.013, 0.012), lava, zone);
    hit *= 1.0 - step(surface, level) * zone;

    // 판 윗면은 원래 바닥을 그대로 옮겨 온 그림이다. 밀려난 만큼 되짚어 읽는다.
    float far = 1.0 - smoothstep(1.25, 1.95, length(center));
    float2 push = center / max(length(center), 0.05) * (0.030 + 0.050 * rnd.z) * far * lift;
    float2 from = i.World + (float2(0.0, surface * (1.0 - side)) - push * float2(1.0, 0.5)) * Unit;
    float busy = tex2Dlod(GroundSampler, float4((from - Camera) / ViewSize, 0, 0)).a;
    from = lerp(from, i.World, step(0.5, busy));
    float grain = tex2D(StoneSampler, p * 0.13 + rnd.xy + Seed).g;
    float rock = lerp(1.0, clamp((grain - 0.45) * 3.6 + 1.0, 0.42, 1.79), HasStone);
    float3 here = tex2Dlod(SceneSampler, float4((i.World - Camera) / ViewSize, 0, 0)).rgb;
    float3 slab = lerp(float3(0.146, 0.137, 0.126) * rock, tex2Dlod(SceneSampler, float4((from - Camera) / ViewSize, 0, 0)).rgb, HasScene);
    float broken = open * (1.0 - smoothstep(1.55, 2.1, span + n.g * 0.5));
    float relief = 1.0 + broken * clamp(dot(tilt, float2(4.2, 3.4)), -0.55, 0.75);
    float bevel = 1.0 - smoothstep(0.0, 0.055, edge - width);
    // 깨진 모서리는 군데군데 이가 빠져 밝은 속살이 드러난다.
    relief *= 1.0 + broken * bevel * (0.55 * saturate(0.4 + 2.2 * grit.r) - 0.24);
    float soot = open * (1.0 - smoothstep(0.35, 1.75, span + n.r * 1.1 + grit.g * 0.35));
    float shade = lerp(1.0, 0.42 + 0.58 * smoothstep(-0.16, 0.02, surface), broken) * lerp(1.0, 0.40, soot);
    float3 stone = slab * relief * shade;

    // 판의 옆면은 어두운 돌 단면이다. 용암빛은 틈 바닥에 닿은 아래쪽에만 든다.
    float below = exp(-max(surface - level, 0.0) * 26.0);
    float3 cut = lerp(here * 0.34, float3(0.050, 0.042, 0.037), 0.45) * rock * (0.7 + 0.8 * saturate(0.5 + grit.b));
    cut += zone * Blaze(saturate(heat * (0.35 + 0.65 * below) + 0.10 * grit.r)) * below * saturate(heat * 2.6);
    stone += zone * float3(0.80, 0.215, 0.038) * heat * open
           * (0.55 * exp(-max(edge - width, 0.0) * 17.0) + 0.20 * smoothstep(0.02, -0.14, surface)) * (0.55 + 0.9 * saturate(0.5 + grit.g));
    float3 col = lerp(lava, lerp(stone, cut, side), hit);

    float a = 1.0 - smoothstep(0.94, 1.0, Progress);
    a *= lerp(max(broken, zone * open), 1.0 - smoothstep(2.25, 2.45, span), HasScene);
    return float4(col * a, a) * i.Color;
}

// 불이 도화선처럼 선을 따라 달린다. x = 선 위의 자리(0..1), head = 불머리 자리. 지나간 자리는 달아오른 채 남는다.
float Fuse(float x, float head)
{
    float behind = head - x;
    return smoothstep(0.0, 0.025, behind) * (0.55 + 1.75 * exp(-max(behind, 0.0) * 8.0));
}

float Stroke(float2 p, float2 a, float2 b)
{
    float2 ab = b - a;
    return length(p - a - ab * saturate(dot(p - a, ab) / dot(ab, ab)));
}

// 바닥에 새기는 불의 문양. 바깥 원이 실제 폭발 범위다. f = 바닥 좌표(바깥 원의 반지름이 1), width = 선의 폭.
float Lines(float2 f, float t, float width)
{
    float r = length(f);
    float ang = atan2(f.y, f.x) / 6.28318;
    float k = 1.0 / (width * width);
    // 두 불씨가 한 점에서 갈라져 반대편에서 만난다.
    float run = 1.0 - abs(frac(ang - Seed + 1.0) - 0.5) * 2.0;
    float d = r - 0.975;
    float heat = Fuse(run, t / 0.24) * exp(-d * d * k);
    d = r - 0.735;
    heat = max(heat, Fuse(1.0 - run, (t - 0.09) / 0.22) * exp(-d * d * k * 1.7));
    // 안쪽 원에 걸친 일곱 획. 한 획이 끝나 갈 때 다음 획이 붙는다.
    [loop] for (int i = 0; i < 7; ++i)
    {
        float a = (i / 7.0 + Seed) * 6.28318;
        float2 n = float2(cos(a), sin(a));
        d = dot(f, n) - 0.4583;
        float s = dot(f, float2(-n.y, n.x)) / 1.1493 + 0.5;
        float on = step(0.0, s) * step(s, 1.0);
        heat = max(heat, on * Fuse(s, (t - 0.13 - i * 0.030) / 0.15) * exp(-d * d * k * 1.35));
    }
    return heat;
}

// 두 원 사이의 글자. 칸마다 획이 다르고 차례 없이 하나씩 붙는다.
float Glyphs(float2 f, float t)
{
    float r = length(f);
    float slot = (atan2(f.y, f.x) / 6.28318 + 1.0 + Seed * 0.37) * 17.0;
    float id = floor(slot);
    float2 p = float2((frac(slot) - 0.5) * 3.85, (r - 0.855) / 0.080);
    float3 h = frac(sin((fmod(id, 17.0) + Seed * 91.0) * float3(12.99, 78.23, 37.72)) * 43758.5);
    // 세로 기둥에 꺾인 획을 한쪽으로 붙이고, 절반쯤은 두 번째 기둥이나 가로획이 더 있다.
    float hand = h.y < 0.5 ? -1.0 : 1.0;
    float d = Stroke(p, float2(-0.30 * hand, -0.86), float2(-0.30 * hand, 0.86));
    float2 knee = float2(0.52 * hand, 0.55 - 0.85 * h.x);
    d = min(d, Stroke(p, float2(-0.30 * hand, 0.86 - 0.35 * h.z), knee));
    d = min(d, Stroke(p, knee, float2(lerp(-0.30, 0.52, step(0.55, h.z)) * hand, -0.20 - 0.66 * h.z)));
    d = min(d, Stroke(p, float2(-0.78 * hand, -0.30 + 0.5 * h.x), float2(-0.30 * hand, -0.62 + 0.9 * h.z)) + step(h.x, 0.5));
    return Fuse(0.0, (t - 0.17 - 0.20 * h.z) / 0.16) * exp(-d * d * 74.0) * step(abs(p.y), 1.2);
}

#define SEAL_STEPS 20
float4 SealPS(VSOut i) : COLOR0
{
    float t = Progress;
    float2 p = (i.Tex - 0.5) * float2(2.2, 1.38) - float2(0.0, 0.14);
    float radius = Unit * 2.0909;   // Unit 은 판 폭을 4.6 으로 나눈 값이다.
    float4 g = tex2Dlod(GroundSampler, float4((i.World - Camera) / ViewSize, 0, 0));
    float hidden = Occlude * step(0.5, g.a);
    float unitY = (g.r * 65280.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
    // 운석이 가까워지면 문양 전체가 하얗게 달아오르고 불꽃이 높아진다.
    float call = smoothstep(0.62, 1.0, t);

    // 선에서 피어오르는 낮은 불꽃. 위에서 아래로 내려가며 앞쪽 불부터 겹친다.
    float grain = frac(sin(dot(floor(i.Tex * 900.0), float2(12.99, 78.23))) * 43758.5);
    float4 fire = 0;
    [loop] for (int k = 0; k < SEAL_STEPS; ++k)
    {
        float z = 0.262 - (k + grain * 0.35) * 0.0133;
        float2 f = float2(p.x, (p.y + z) * 2.0);
        // 불꽃 높이는 바닥 자리마다 정해지고 결만 위로 흐른다. 높이까지 흐르면 불꽃이 선에서 떨어져 뭉친다.
        float3 root = Noise(float3(f * float2(1.9, 1.5), Seed * 7.0 + t * 1.9));
        float3 fine = Noise(float3(f.x * 1.7, f.y * 0.85 - z * 2.1 + t * 3.6, Seed * 3.0 + root.b * 0.2));
        float2 sway = float2(fine.r * 1.25 + root.r * 0.5, fine.g * 0.5) * z;
        float hot = min(Lines(f + sway, t, lerp(0.044, 0.016, saturate(z * 4.6))), 1.15);
        float tongue = saturate(0.40 + 1.9 * root.g);
        float tall = hot * (0.040 + 0.27 * tongue * tongue * (0.80 + 0.55 * call)) + fine.b * 0.050;
        float body = smoothstep(0.0, 0.060, tall - z) * saturate(hot * 1.4);
        float core = saturate((tall - z) / max(tall, 0.01));
        float behind = 1.0 - hidden * step(i.World.y + z * radius + 2.0, unitY);
        fire += (1.0 - fire.a) * float4(Blaze(0.30 + 0.48 * core + 0.42 * fine.b + 0.16 * call), 1.0) * body * behind * 0.34;
    }

    // 바닥에 새겨진 홈. 돌이 거칠어 선의 굵기와 밝기가 고르지 않다.
    float2 ground = float2(p.x, p.y * 2.0);
    float3 rough = Noise(float3(ground * 2.1, Seed * 5.0));
    float3 wide = Noise(float3(ground * 0.55 + float2(0.0, t * 0.35), Seed * 11.0 + t * 0.5));
    float2 worn = ground + rough.xy * 0.020;
    float r = length(ground);
    float groove = Lines(worn, t, 0.0135);
    float bed = Lines(worn, t, 0.052);
    float rune = Glyphs(worn, t);
    float ember = max(groove, rune * 1.10) * saturate(0.62 + 1.25 * rough.b + 0.7 * wide.r + 0.35 * call);
    float3 lit = Blaze(saturate(0.50 + 0.30 * ember + 0.14 * call)) * ember * (1.05 + 0.55 * call);
    lit += float3(0.86, 0.36, 0.075) * bed * (0.17 + 0.16 * call) * saturate(0.6 + 1.4 * wide.g);
    float within = 1.0 - smoothstep(0.90, 1.0, r);
    lit += float3(0.80, 0.36, 0.10) * within * (0.045 + 0.20 * call * call) * saturate(0.45 + 1.5 * wide.b);
    float dark = saturate(bed * 0.50 + rune * 0.25 + within * 0.20 * smoothstep(0.05, 0.3, t));

    // 돌가루와 불티가 문양에서 떠올라 천천히 하늘로 끌려 올라간다.
    float2 q = float2(p.x * 8.0 + 0.5 * wide.r, p.y * 6.5 + t * (4.0 + 6.0 * call));
    float2 cell = floor(q);
    float3 h = frac(sin(dot(cell, float2(127.1, 311.7)) + Seed * 57.0 + float3(0.0, 2.1, 4.7)) * 43758.5);
    float2 mote = (frac(q) - 0.25 - 0.5 * h.xy) * float2(1.0, 0.92);
    float spark = exp(-dot(mote, mote) * lerp(620.0, 240.0, h.x)) * step(0.66, h.z) * (0.5 + 0.8 * h.y)
                * (1.0 - smoothstep(0.62, 0.98, length(float2(p.x, (p.y + 0.12) * 1.9)))) * smoothstep(0.12, 0.35, t);

    float seen = 1.0 - hidden;
    float4 floorLayer = float4(lit, saturate(dark + ember)) * seen;
    float4 c = fire + (1.0 - fire.a) * floorLayer;
    c.rgb += float3(1.35, 0.72, 0.24) * spark * (1.0 - hidden * step(i.World.y + 0.12 * radius, unitY));
    return c * i.Color.a;
}

// 떨어지는 앞쪽에서 갈라져 돌을 감싸고 뒤로 빨려 가는 불길. 돌 가운데는 비워 바위가 보이게 한다.
float4 SheathPS(VSOut i) : COLOR0
{
    float cover = Cover(i.World);
    if (cover <= 0.0) return 0;
    float2 p = (i.Tex - 0.5) * float2(3.6, 4.3) + float2(-0.15, -0.55);
    const float2 fall = float2(0.2785, 0.9604);
    float front = dot(p, fall);
    float across = dot(p, float2(fall.y, -fall.x));
    float r = length(p);
    float rear = smoothstep(0.95, -0.75, front);
    float flow = Progress * 4.6;
    float3 q = float3(across * 0.40, front * 0.21 + flow, Seed * 13.0);
    float3 n = Noise(q);
    float3 fine = Noise(float3(across * 1.02 + n.r * 0.5, front * 0.46 + flow * 1.75, Seed * 5.0 + n.b * 0.35));
    float3 hair = Noise(float3(across * 2.3 + n.g * 0.6, front * 0.80 + flow * 2.6, Seed * 3.0 + fine.b * 0.3));
    float d = r - 1.00 + (n.r * 0.60 + fine.g * 0.42) * (0.52 + 0.63 * rear) + hair.r * 0.13;
    float thick = lerp(0.17, 0.50, rear * rear);
    float shell = smoothstep(thick, thick * 0.12, d) * smoothstep(-0.34 - 0.18 * rear, -0.015, d);
    // 돌 위를 스치는 가는 불줄기. 옆으로 갈수록 많다.
    float lick = smoothstep(0.06, 0.30, n.g + fine.r * 0.75 + hair.g * 0.45 - 0.10) * smoothstep(0.35, 1.0, r) * step(d, 0.0) * 0.62;
    float a = max(shell * saturate(0.50 + 1.3 * fine.r + 1.1 * hair.r + 0.16 * (1.0 - rear)), lick);
    a *= smoothstep(-2.0, -0.9, front) * (1.0 - smoothstep(1.45, 1.75, max(abs(p.x) * 0.98, abs(p.y + 0.55) * 0.80)));
    float heat = 0.32 + 0.27 * (1.0 - rear) + 0.62 * fine.b + 0.42 * hair.b + 0.25 * (1.0 - saturate(abs(d) * 3.5)) + 0.10 * Progress;
    return float4(Blaze(saturate(heat)) * a, a * 0.86) * cover * i.Color;
}

// 본체에서 떨어져 나가는 불꽃과 연기. 위로 갈수록 흐름이 느려지며 넓게 흩어진다.
float4 PlumePS(VSOut i) : COLOR0
{
    float2 p = (i.Tex-0.5)*float2(5.4,7.7) + float2(-0.9,-2.45);
    float up = -p.y;
    float h = saturate(up/6.15);
    p.x += up * (0.29 / (0.39 + 1.22 * Progress));
    float4 fire = 0;
    float flow = Progress * 2.85;
    [unroll] for (int j=0; j<10; ++j)
    {
        float z = 1.55 - (j+0.5)*0.31;
        float3 q = float3(p.x*0.38,up*0.215-flow,z*0.4+Seed*19.0);
        float3 n = Noise(q);
        float3 fine = Noise(q*1.83 + n*0.29);
        float r = length(float2(p.x,z)+n.rg*(0.36+1.05*h));
        float tip = max(0.0,0.26-up);
        float body = 1.05-r-0.95*h - 0.56*tip*tip;
        float shape = body + n.g*0.57 + fine.r*0.37;
        float a = smoothstep(-0.12,0.22,shape)*(0.78-0.48*h);
        float fold = abs(n.r+fine.g*0.38);
        float t = 0.39+0.57*shape+0.55*n.b+0.38*fine.r-0.58*h+0.37*exp(-fold*12.0);
        // 불색이 식은 끝자락은 검붉은 그을음으로 풀린다.
        fire += (1.0-fire.a)*float4(Blaze(saturate(t*0.92-0.05)),1.0)*a;
    }
    float edge = 1.0-smoothstep(0.80,1.0,max(abs(i.Tex.x-0.5),abs(i.Tex.y-0.5))*2.0);
    return fire * edge * (1.0-smoothstep(0.59,1.0,h)) * i.Color;
}

// 왕의 붉은 기운. 깊은 틈은 검붉고 막 갈라진 자리만 밝다.
float3 Royal(float t)
{
    float3 c = lerp(float3(0.075, 0.005, 0.008), float3(0.46, 0.026, 0.026), smoothstep(0.02, 0.34, t));
    c = lerp(c, float3(1.02, 0.145, 0.080), smoothstep(0.30, 0.64, t));
    return lerp(c, float3(1.42, 0.66, 0.42), smoothstep(0.68, 1.0, t));
}

// 지팡이 구슬에 찍힌 판의 윗면 높이. 구슬 밑은 움푹 꺼지고 둘레 판은 그쪽으로 기울며 바깥 끝이 들린다.
float Dent(float2 f, float2 center, float3 rnd, float lift, out float2 tilt)
{
    float rc = length(center);
    float2 dir = center / max(rc, 0.05);
    float bowl = 1.0 - smoothstep(0.25, 1.15, rc);
    float rim = exp(-(rc - 1.05) * (rc - 1.05) * 9.0);
    float far = 1.0 - smoothstep(1.05, 1.75, rc);
    float height = -0.060 * bowl - 0.070 * (1.0 - smoothstep(0.22, 0.70, rc + rnd.x * 0.25)) + 0.052 * rim * (0.25 + 1.5 * rnd.x) + (rnd.z - 0.5) * (0.034 + 0.062 * bowl) * far;
    tilt = (dir * (0.15 * bowl - 0.10 * rim * (0.3 + 1.4 * rnd.y)) + (rnd.xy - 0.5) * (0.09 + 0.09 * bowl) * far) * lift;
    return height * lift + dot(tilt, f - center);
}

// 내려찍힌 돌바닥. 메테오 구덩이와 같은 판을 쓰지만 용암과 피해 구역이 없다. TickAge 는 찍힌 뒤 지난 초다.
// 금은 찍힌 자리에서 바깥으로 번지고 휘두른 쪽으로 더 길게 뻗는다. 틈에 비친 붉은 기운은 곧 식는다.
float2 Aim;
float4 BreakPS(VSOut i) : COLOR0
{
    if (Occlude > 0.5)
        clip(0.5 - tex2Dlod(GroundSampler, float4((i.World - Camera) / ViewSize, 0, 0)).a);
    float2 p = (i.Tex - 0.5) * 4.6;
    float2 ground = p * float2(1.0, 2.0);
    float span = length(ground);
    clip(2.3 - span);
    float secs = TickAge;
    float3 n = Noise(float3(p * float2(0.42, 0.84), Seed * 13.0));
    float3 grit = Noise(float3(p * float2(1.55, 3.1), Seed * 6.0));

    float close = 1.0 - smoothstep(0.72, 0.97, Progress);
    float open = smoothstep(0.0, 0.020, secs) * close;
    float lift = open * (1.0 + 0.90 * exp(-secs * 9.0) * cos(secs * 25.0));
    float front = 2.6 * (1.0 - exp(-secs * 24.0));

    float2 center = 0.0, tilt = 0.0;
    float3 rnd = 0.0;
    float before = 0.18, surface = -0.34, edge = 0.0, width = 0.0, top = 0.0, hit = 0.0;
    [loop] for (int k = 0; k < 26; ++k)
    {
        float z = hit > 0.5 ? (before + surface) * 0.5 : 0.162 - k * 0.018;
        float2 f = float2(p.x, (p.y + z) * 2.0);
        float2 c, t;
        float3 h;
        float e = Plate(f, c, h);
        float y = Dent(f, c, h, lift, t);
        float r = length(f);
        float ahead = dot(f / max(r, 0.05), Aim);
        float reach = smoothstep(0.0, 0.70, 1.45 + 0.42 * ahead - r + n.r * 2.3) * smoothstep(0.0, 0.35, front - r);
        float w = open * reach * lerp(0.008, 0.062, 1.0 - smoothstep(0.30, 1.35, length(c))) * (0.30 + 1.1 * h.y);
        float inside = step(w, e) * step(z, y + 0.0005);
        before = lerp(z, before, inside);
        surface = lerp(surface, z, inside);
        center = lerp(center, c, inside);
        tilt = lerp(tilt, t, inside);
        rnd = lerp(rnd, h, inside);
        edge = lerp(edge, e, inside);
        width = lerp(width, w, inside);
        top = lerp(top, y, inside);
        hit = max(hit, inside);
    }
    float side = smoothstep(0.006, 0.014, top - surface);

    // 판은 원래 바닥 그림을 싣고 밀려난다.
    float far = 1.0 - smoothstep(1.05, 1.75, length(center));
    float2 push = center / max(length(center), 0.05) * (0.025 + 0.055 * rnd.z) * far * lift;
    float2 from = i.World + (float2(0.0, surface * (1.0 - side)) - push * float2(1.0, 0.5)) * Unit;
    float busy = tex2Dlod(GroundSampler, float4((from - Camera) / ViewSize, 0, 0)).a;
    from = lerp(from, i.World, step(0.5, busy));
    float grain = tex2D(StoneSampler, p * 0.17 + rnd.xy + Seed).g;
    float rock = lerp(1.0, clamp((grain - 0.45) * 3.6 + 1.0, 0.42, 1.79), HasStone);
    float3 here = tex2Dlod(SceneSampler, float4((i.World - Camera) / ViewSize, 0, 0)).rgb;
    float3 slab = lerp(float3(0.146, 0.137, 0.126) * rock, tex2Dlod(SceneSampler, float4((from - Camera) / ViewSize, 0, 0)).rgb, HasScene);
    float broken = open * (1.0 - smoothstep(1.35, 1.95, span + n.g * 0.5));
    float relief = 1.0 + broken * clamp(dot(tilt, float2(4.6, 3.8)), -0.50, 0.52);
    float bevel = 1.0 - smoothstep(0.0, 0.060, edge - width);
    relief *= 1.0 + broken * bevel * (0.95 * saturate(0.35 + 2.2 * grit.r) - 0.22);
    // 구슬 밑은 돌가루가 덮여 바랜다.
    float crush = open * (1.0 - smoothstep(0.10, 0.95, span + n.b * 0.9 + grit.g * 0.6));
    float value = dot(slab, float3(0.30, 0.55, 0.15));
    slab = lerp(slab, (value * 1.08 + 0.022) * float3(1.03, 1.0, 0.95) * lerp(1.0, rock, 0.55), 0.55 * crush);
    float shade = lerp(1.0, 0.56 + 0.44 * smoothstep(-0.18, 0.02, surface), broken);
    float3 stone = slab * relief * shade;

    // 붉은 기운은 찍힌 자리에서 금을 타고 번졌다가 바깥부터 식는다.
    float late = secs - span * 0.035;
    float heat = smoothstep(0.0, 0.03, late) * exp(-max(late, 0.0) * (1.25 + 0.95 * span)) * (1.0 - smoothstep(1.0, 2.0, span + n.r)) * close * Ember;
    float mottle = saturate(0.55 + 1.5 * grit.b + 0.8 * n.b);
    // 틈 속은 텅 빈 검정이 아니라 부서진 돌이 찬 그늘이다.
    float3 deep = lerp(here * 0.30 * rock + 0.004, Royal(saturate(heat * (0.55 + 0.75 * mottle))), saturate(heat * 2.4) * (0.35 + 0.65 * mottle));
    float below = smoothstep(0.004, 0.075, top - surface);
    float3 cut = lerp(here * 0.44, float3(0.056, 0.050, 0.046), 0.35) * rock * (0.7 + 0.8 * saturate(0.5 + grit.b));
    cut = lerp(cut, Royal(saturate(heat * (0.42 + 0.50 * below + 0.35 * grit.r))), saturate(heat * 2.2) * (0.30 + 0.70 * below) * mottle);
    stone += float3(0.72, 0.085, 0.056) * heat * open * mottle * (0.80 * exp(-max(edge - width, 0.0) * 20.0) + 0.22 * smoothstep(0.02, -0.10, surface));
    float3 col = lerp(deep, lerp(stone, cut, side), hit);

    float a = 1.0 - smoothstep(0.96, 1.0, Progress);
    a *= lerp(broken, 1.0 - smoothstep(2.1, 2.3, span), HasScene);
    return float4(col * a, a) * i.Color;
}

// 폭발과 같이 퍼지고 상승하는 와류. 깊이마다 같은 결을 따라가야 얇은 불꽃이 합성 중에 뭉개지지 않는다.
float3 Eddies(float2 p, float t, float radius)
{
    float2 uv = (p + float2(0.0, t*0.84)) / (0.72 + 0.28*radius);
    float3 q = float3(uv*float2(1.16,0.87), Seed*19.0+t*0.36);
    float3 bend = Noise(q);
    q.xy = float2(dot(q.xy,float2(0.8,0.6)),dot(q.xy,float2(-0.6,0.8)));
    float3 curl = Noise(q*1.93 + bend*0.46);
    float3 fine = Noise(q*3.74 + curl*0.38 + bend*0.60);
    return bend*0.54 + curl*0.54 + fine*0.32;
}

// 등각 시선에서 바닥 위쪽만 적분한다. 충돌이 중앙 기둥에서 바깥으로 퍼지며 가장자리부터 재로 식는다.
#define IMPACT_STEPS 24
float4 ImpactPS(VSOut i) : COLOR0
{
    float cover = Cover(i.World);
    if (cover <= 0.0) return 0;
    float2 p = (i.Tex-0.5)*float2(3.2,2.7) - float2(0.0,0.60);
    float t = Progress;
    float open = 1.0-pow(1.0-saturate(t*2.65),3.0);
    float radius = 0.28+0.72*open;
    float3 eddy = Eddies(p,t,radius);
    float2 plume = p + eddy.xy * (0.16 + 0.06*open);
    float floorY = plume.y*2.0;
    float front = min(1.40,floorY+3.4);
    float span = max(0.0,front-max(-1.40,floorY));
    float4 cloud = 0;
    // 밀도가 높은 곳은 뒤쪽을 생략한다. 층 수가 늘어도 총 불투명도가 커지지 않도록 간격을 반영한다.
    float stepSize = span / IMPACT_STEPS;
    [loop] for (int k=0;k<IMPACT_STEPS;++k)
    {
        if (cloud.a > 0.985) break;
        float y = front-(k+0.5)*stepSize;
        float3 v = float3(plume.x,y,(y-floorY)*0.57735);
        float r = length(v.xy)/radius;
        if (r > 1.67) continue;
        float3 q = float3(v.xy/(0.65+radius),v.z*0.39 - t*1.16) + Seed*15.0;
        float3 n = Noise(q);
        float3 detail = Noise(q*1.86 + n*0.32);
        float h = v.z;
        float column = 0.47-r*1.03 - abs(h-(0.24+0.91*t))*0.52 + 0.16*open - t*0.51;
        float skirt = 0.22-abs(r-0.56-h*0.47)-h*0.42-t*0.22;
        float d = max(column,skirt) + n.r*0.69 + detail.g*0.39 + eddy.g*0.32;
        float a = smoothstep(-0.029,0.13,d)*stepSize*4.35;
        float t0 = 0.55+0.65*d-0.77*t - 0.18*h + 0.92*n.g + 0.49*detail.r + 0.64*eddy.b;
        float fold = abs(n.b+detail.g*0.32+eddy.r*0.49);
        float3 col = Heat(t0 + 0.45*exp(-17.0*fold));
        cloud += (1.0-cloud.a)*float4(col,1.0)*a;
    }
    float2 floorPos = float2(p.x,p.y*2.0);
    float d = length(floorPos);
    float3 fragments = Noise(float3(floorPos*1.25,Seed));
    float ridge = abs(d-open*1.03 + fragments.g*0.28 + eddy.g*0.15);
    float shock = (1.0-smoothstep(0.0,0.055,ridge))*(1.0-smoothstep(0.06,0.40,t));
    cloud.rgb += float3(1.24,0.58,0.16)*shock*saturate(0.34+fragments.r*1.83);
    float2 core = p + float2(0.0,0.27);
    cloud.rgb += float3(2.4,1.74,0.82)*exp(-dot(core,core)*4.2-t*17.0);
    float fade = 1.0-smoothstep(0.43,1.0,t);
    float edge = 1.0-smoothstep(0.82,1.0,max(abs(i.Tex.x-0.5),abs(i.Tex.y-0.5))*2.0);
    return cloud*cover*fade*edge*i.Color*lerp(1.0,Clear(i.World),smoothstep(0.05,0.22,t));
}

// 독액이 용암에 닿으면 황색 섬광이 터지고 탁한 올리브색 가장자리만 남는다.
float4 IgnitionPS(VSOut i) : COLOR0
{
    float4 burst = ImpactPS(i);
    float hot = smoothstep(0.19, 0.89, burst.g);
    burst.rgb = lerp(burst.rgb * float3(0.60, 0.90, 0.38) + burst.rrr * float3(0.0, 0.32, 0.04),
                     burst.rgb * float3(1.0, 1.22, 0.67), hot);
    return burst;
}

// 바닥의 먼지는 양옆으로 흩어지고, 그을음은 불빛을 받다가 위로 피어오르며 식는다.
float4 SmokePS(VSOut i) : COLOR0
{
    float t = Progress;
    float cover = Cover(i.World);
    if (cover <= 0.0) return 0;
    float2 p = (i.Tex - 0.5) * float2(3.5,2.85);
    float2 floorPos = p - float2((Seed-0.5)*t, 0.48+1.18*t);
    float spread = 1.0 - exp(-11.0*t);
    float3 q = float3(p*0.75 + float2(0.0,t*0.53),Seed*23.0+t*0.38);
    float3 wind = Noise(q);
    float3 detail = Noise(q*2.48 + wind*0.34);
    float2 plume = p + wind.xy*0.49 + detail.xy*0.17;
    float4 smoke = 0;
    [unroll] for (int k=0;k<6;++k)
    {
        float z = 0.90 - (k+0.5)*0.30;
        float3 n = Noise(q*1.24 + float3(wind.xy*0.25,z*0.77));
        float r = length(float3(plume.x,plume.y*0.88,z));
        float body = 0.38 + 0.44*spread + 0.11*t - r + n.r*0.62 + detail.g*0.24;
        float density = smoothstep(-0.08,0.38,body);
        float rim = saturate(0.35 + 0.9*n.g - plume.y*0.32 - body*0.45);
        float3 soot = lerp(float3(0.042,0.036,0.033),float3(0.30,0.285,0.26),rim);
        float warmth = saturate(1.0+floorPos.y*0.71)*(1.0-smoothstep(0.22,0.65,t));
        soot += float3(0.54,0.151,0.026)*warmth*(0.48+rim);
        smoke += (1.0-smoke.a)*float4(soot,1.0)*density*0.41;
    }
    smoke *= smoothstep(0.06,0.30,t)*(1.0-smoothstep(0.32,1.0,t))*0.81;
    float dustR = length(floorPos*float2(1.0,2.0)+wind.xy*0.27);
    float dust = smoothstep(0.02,0.12,t)*(1.0-smoothstep(0.12,0.40,t))
        * saturate(0.45+detail.b) * (1.0-smoothstep(0.0,0.38,abs(dustR-1.27*spread)));
    smoke += (1.0-smoke.a)*float4(0.34,0.21,0.12,1.0)*dust;
    float edge = 1.0-smoothstep(0.80,1.0,max(abs(i.Tex.x-0.5),abs(i.Tex.y-0.5))*2.0);
    return smoke * edge * cover * i.Color * Clear(i.World);
}

// 튄 돌 밑의 접지 그늘
float4 ContactPS(VSOut i) : COLOR0
{
    float2 p = i.Tex * 2.0 - 1.0;
    float a = saturate(1.0 - dot(p, p));
    return float4(0.0, 0.0, 0.0, a * sqrt(a) * Cover(i.World)) * i.Color.a;
}

// 돌이 떨어진 자리에서 낮게 밀려나는 바닥 먼지. 가운데부터 비고 바깥 고리가 뭉게뭉게 흩어진다.
float4 DustPS(VSOut i) : COLOR0
{
    float t = Progress;
    float2 p = (i.Tex - 0.5) * float2(2.0, 2.0);
    float open = 1.0 - exp(-4.6 * t);
    float3 n = Noise(float3(p * float2(0.62, 0.50) / (0.55 + 0.45 * open) + float2(0.0, t * 0.10), Seed * 17.0));
    float3 fine = Noise(float3(p * float2(1.45, 1.20) + n.xy * 0.35, Seed * 5.0 + t * 0.2));
    float r = length(p * float2(1.0, 1.25)) + n.r * 0.42 + fine.g * 0.20;
    float edge = 0.20 + 0.60 * open;
    float body = (1.0 - smoothstep(edge - 0.26, edge + 0.06, r)) * lerp(1.0, smoothstep(edge - 0.95, edge - 0.20, r), t);
    float a = body * saturate(0.55 + 1.3 * fine.r + 0.7 * n.b) * pow(saturate(1.0 - t), 1.35) * 0.95;
    a *= 1.0 - smoothstep(0.78, 1.0, max(abs(p.x), abs(p.y)));
    a *= Cover(i.World);
    float3 dust = float3(0.345, 0.285, 0.228) * (0.60 + 0.80 * saturate(0.5 + n.g - p.y * 0.35));
    return float4(dust * a, a) * i.Color.a;
}

// 내려찍힌 자리에서 바닥을 따라 구르며 밀려나는 돌먼지. 낮은 층 여섯을 위에서 아래로 쌓아 두께를 준다.
// 앞섶은 또렷하고 지나간 자리는 성기게 풀린다. 방향마다 나아간 거리가 달라 고리로 보이지 않는다.
float4 SkirtPS(VSOut i) : COLOR0
{
    float cover = Cover(i.World);
    if (cover <= 0.0) return 0;
    float t = Progress;
    float2 p = (i.Tex - 0.5) * float2(5.2, 3.2) - float2(0.0, 0.45);
    float spread = 1.0 - exp(-6.4 * t);
    float top = 0.20 + 0.34 * spread;
    float4 dust = 0;
    [unroll] for (int k = 0; k < 6; ++k)
    {
        float h = top * (1.0 - (k + 0.5) / 6.0);
        float2 g = float2(p.x, (p.y + h) * 2.0);
        float r = max(length(g), 0.04);
        float2 dir = g / r;
        float3 lobe = Noise(float3(dir * 0.55, Seed * 11.0));
        float front = (0.30 + 1.50 * spread) * (0.94 + 0.20 * dot(dir, Aim) + 1.05 * lobe.r);
        float x = front - r;
        // 결은 바닥이 아니라 화면 비율로 읽는다. 바닥처럼 눌러 읽으면 먼지가 가로 실처럼 갈라진다.
        float2 roll = dir * float2(1.0, 0.5) * spread;
        float3 n = Noise(float3(p * float2(0.60, 0.72) - roll * 0.55, h * 1.1 - t * 0.40 + Seed * 7.0));
        float3 fine = Noise(float3(p * float2(1.42, 1.70) - roll * 1.15 + n.xy * 0.42, h * 1.9 - t * 0.65 + Seed * 3.0));
        x += fine.g * 0.22 + n.g * 0.26;
        float band = smoothstep(-0.02, 0.16, x) * (1.0 - smoothstep(0.22, 0.80 + 0.35 * t, x));
        float body = band * (1.0 - smoothstep(0.35, 1.0, h / top + n.b * 0.9));
        float a = saturate(body * (0.80 + 2.7 * n.r + 2.2 * fine.r)) * 0.74;
        float3 c = lerp(float3(0.185, 0.163, 0.146), float3(0.760, 0.688, 0.610), saturate(0.34 + 1.4 * n.b + 1.5 * fine.b + 0.52 * h / top));
        c += Ember * float3(0.80, 0.16, 0.10) * exp(-t * 8.0) * exp(-r * 1.3) * (0.35 + 0.65 * (1.0 - h / top));
        dust += (1.0 - dust.a) * float4(c, 1.0) * a;
    }
    float fade = pow(saturate(1.0 - t), 1.10) * smoothstep(0.0, 0.03, t);
    float2 rim = abs(i.Tex - 0.5) * 2.0;
    fade *= 1.0 - smoothstep(0.86, 1.0, max(rim.x, rim.y));
    // 먼지는 손 밑에서 밀려 나온다. 손등 위로는 덮지 않는다.
    float palm = length(float2(p.x, (p.y + 0.12) * 1.7)) + 0.16 * Noise(float3(p * 0.8, Seed * 9.0)).r;
    fade *= Hollow > 0.0 ? smoothstep(0.72 * Hollow, 1.12 * Hollow, palm) : 1.0;
    return dust * (fade * cover) * i.Color.a;
}

// 들려 터진 땅 한 자리의 흙먼지. Ember 0 은 위로 뭉쳐 솟는 먼지, 1 은 Aim(바닥 방향) 쪽으로 길게 쏟아지는 흙이다.
// 한가운데까지 차 있고, 옅어지기보다 성긴 데부터 뜯겨 나가며 사라진다.
float4 UpheavePS(VSOut i) : COLOR0
{
    float cover = Cover(i.World);
    if (cover <= 0.0) return 0;
    float t = Progress;
    float2 p = (i.Tex - 0.5) * float2(5.2, 3.9) - float2(0.0, 0.80);
    float spread = 1.0 - exp(-5.2 * t);
    float top = lerp(0.30 + 0.95 * spread, 0.22 + 0.30 * spread, Ember);
    float far = 0.50 + 2.60 * spread;
    float4 dust = 0;
    [unroll] for (int k = 0; k < 6; ++k)
    {
        float up = 1.0 - (k + 0.5) / 6.0;
        float h = top * up;
        float2 g = float2(p.x, (p.y + h) * 2.0);
        float along = dot(g, Aim), across = dot(g, float2(-Aim.y, Aim.x));
        float2 heap = (g - Aim * (0.55 * spread * up)) / ((0.55 + 1.05 * spread) * (1.0 - 0.52 * up));
        float2 fan = float2((along - 0.40 * far) / (0.62 * far), across / (0.30 + 0.62 * spread * saturate(0.2 + along / far)));
        float2 roll = lerp(float2(0.0, -0.9 * spread), Aim * float2(1.0, 0.5) * 1.3 * spread, Ember);
        float3 n = Noise(float3(p * float2(0.34, 0.42) - roll * 0.32, h * 0.9 - t * 0.35 + Seed * 9.0));
        float3 fine = Noise(float3(p * float2(0.86, 1.05) - roll * 0.70 + n.xy * 0.40, h * 1.7 - t * 0.60 + Seed * 4.0));
        float x = 1.05 - length(lerp(heap, fan, Ember)) + n.r * 1.35 + fine.g * 0.55 - 0.55 * t * t;
        float a = saturate(smoothstep(0.0, 0.80, x) * (0.95 + 1.8 * n.b + 1.4 * fine.r)) * (0.84 - 0.30 * up);
        float3 c = lerp(float3(0.120, 0.102, 0.088), float3(0.590, 0.512, 0.436), saturate(0.28 + 1.3 * n.b + 1.5 * fine.b + 0.40 * up));
        c += float3(0.80, 0.16, 0.10) * (0.45 * exp(-t * 9.0) * (1.0 - up));
        dust += (1.0 - dust.a) * float4(c, 1.0) * a;
    }
    float fade = (1.0 - smoothstep(0.45, 1.0, t)) * smoothstep(0.0, 0.04, t);
    float2 rim = abs(i.Tex - 0.5) * 2.0;
    fade *= 1.0 - smoothstep(0.82, 1.0, max(rim.x, rim.y));
    return dust * (fade * cover) * i.Color.a;
}

// 깊이 메시를 쓸 수 없는 2D 화면용 운석.
float4 CorePS(VSOut i) : COLOR0
{
    float2 xy = (i.Tex-0.5)*2.2;
    float z = sqrt(saturate(1.0-dot(xy,xy)));
    float3 n = Noise(float3(xy,z)*0.53 + Seed + Time*0.16);
    float a = 1.0-smoothstep(0.91,1.04,length(xy)+n.b*0.18);
    float t = (1.0-smoothstep(0.02,0.17,abs(n.r+n.g*0.18))) * Progress;
    return float4(Heat(t)*a,a)*i.Color;
}
technique Seal { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL SealPS(); } };
technique Sheath { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL SheathPS(); } };
technique Vapor { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL VaporPS(); } };
technique Crater { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL CraterPS(); } };
technique Break { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL BreakPS(); } };
technique Plume { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL PlumePS(); } };
technique Ignition { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL IgnitionPS(); } };
technique Impact { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL ImpactPS(); } };
technique Smoke { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL SmokePS(); } };
technique Contact { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL ContactPS(); } };
technique Dust { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL DustPS(); } };
technique Skirt { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL SkirtPS(); } };
technique Upheave { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL UpheavePS(); } };
technique Core { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL CorePS(); } };

// 라이트닝 센트리·볼 라이트닝·노바(LightningSentryArt·BallLightningArt·NovaArt·StormOrbs). 선으로 그린 공이 아니라 작은 폭풍을 부피로 쌓는다.
//  Orb   = 세로축으로 도는 먹빛 연기를 시선 따라 훑는다(STEPS). 속의 흰 심이 연기 틈으로 새어 나오고, 세 겹 구면을 따라 가는 전류가 튄다.
//          연기는 뒤를 가려 어둡게 한다 — 어두운 살이 있어야 심이 뜨겁게 보인다. 나아가는 구체는 연기가 뒤로 끌린다.
//  Beam  = 구체에서 뻗는 방전. 점마다 줄기까지의 거리로 밝기를 셈해 굵은 심·감긴 가닥·번짐이 이어진다. 식으면 구슬처럼 끊기고 옅은 연기가 남는다.
//  Shard = 떠올라 도는 돌조각(정점 색).   Floor = 구체 밑 바닥을 기는 전류.
//  Shell = 라이트닝 실드. 몸을 감싼 막의 앞뒤 반쪽을 따로 그린다. 속은 비워 주인공이 보이고, 겉을 따라 전류가 끊기며 긴다.
//  Wave  = 노바. 바닥에서 솟은 연기 둑이 고리로 밀려 나간다. 화소마다 높이를 위에서 아래로 훑고(LAYERS), 지나간 바닥에는 전류가 긴다.
// 정점: Pos = 화면에 놓인 월드 px + 서 있는 바닥 y / 4096. 출력은 모두 미리 곱한 알파(빛만 더할 때 a = 0).
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

#define STEPS 26
#define LAYERS 14
#define CREST 46.0

float4x4 MatrixTransform;
float Depth3D, IsoN, IsoH16;
float Occlude;
float2 Camera, ViewSize;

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

// 방향(−π..π)마다 고리가 닿는 거리 / 끝 반경
texture ReachTexture;
sampler2D ReachSampler : register(s3) = sampler_state
{
    Texture = <ReachTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Wrap; AddressV = Clamp;
};

struct VSIn
{
    float3 Pos : POSITION0;
    float4 A : TEXCOORD0;
    float4 B : TEXCOORD1;
    float4 C : TEXCOORD2;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 A : TEXCOORD0;
    float4 B : TEXCOORD1;
    float4 C : TEXCOORD2;
    float3 World : TEXCOORD3;
};

VSOut MainVS(VSIn i)
{
    VSOut o;
    float4 position = float4(i.Pos, 1);
    o.World = float3(i.Pos.xy, i.Pos.z * 4096.0);
    if (Depth3D > 0.5)
    {
        float ground = position.z * 4096.0;
        float height = (ground - position.y) / 39.1918;
        float dmin = -0.6123724 * (2.0 * IsoN + 2.0) - 3.0;
        float dinv = 1.0 / (0.6123724 * 2.0 + 1.0 - dmin);
        float d = -0.6123724 * (ground - IsoH16) / 16.0 - 0.5 * height;
        d = min(d, -0.6123724 * (position.y - IsoH16) / 16.0 - 0.02);
        position.z = saturate((d - dmin) * dinv);
    }
    o.Position = mul(position, MatrixTransform);
    o.A = i.A;
    o.B = i.B;
    o.C = i.C;
    return o;
}

static const float3 Blue = float3(0.48, 0.68, 1.00), Deep = float3(0.15, 0.25, 0.55), Violet = float3(0.30, 0.26, 0.62);
static const float3 Soot = float3(0.050, 0.056, 0.078);

float3 Noise(float3 p) { return tex3Dlod(NoiseSampler, float4(p, 0)).rgb; }
float Hash(float x) { return frac(sin(x * 12.9898) * 43758.5453); }

// 앞에 선 유닛·벽이 가리는가. 발 y 가 더 아래(화면 앞쪽)면 앞이다
float4 GroundAt(float2 world) { return tex2Dlod(GroundSampler, float4((world - Camera) / ViewSize, 0, 0)); }
void ClipFront(float3 world)
{
    float4 g = GroundAt(world.xy);
    float y = (g.r * 65280.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
    clip(Occlude > 0.5 && g.a > 0.5 && y > world.z + 2.0 ? -1 : 1);
}

// ── 구체 ─────────────────────────────────────────────
// 좌표: 반지름 1. x 오른쪽, y 위, z 보는 쪽. 폭풍의 축은 바닥에 선 세로축이라 화면에서는 앞으로 기운다.
static const float3 AxisUp = float3(0.0, 0.8660254, 0.5), AxisIn = float3(0.0, -0.5, 0.8660254);

float3 Swirl(float3 p, float turn)
{
    float3 q = float3(p.x, dot(p, AxisUp), dot(p, AxisIn));
    float rho = length(q.xz);
    float s, c;
    sincos(turn + 2.1 * rho, s, c);              // 바깥이 뒤처져 감긴다
    return float3(q.x * c - q.z * s, q.y, q.x * s + q.z * c);
}

// loose = 흩어진 정도(0 단단 → 1 풀려 사라짐)
float Smoke(float3 p, float turn, float seed, float loose)
{
    float r = length(p);
    float body = smoothstep(0.50, 0.80, r) * (1.0 - smoothstep(0.94, 1.36 + 0.9 * loose, r));   // 껍질 — 속은 비어 심이 틈으로 샌다
    float3 q = Swirl(p, turn);
    float3 at = float3(q.x, q.y * 1.9, q.z) * 0.46 + float3(seed, seed * 1.7, seed * 2.3 - turn * 0.05);
    float3 n = Noise(at + (Noise(at * 0.7 + 0.31) - 0.5) * 0.16);                // 한 번 뒤틀어 덩이가 아니라 찢긴 자락이 되게
    float v = dot(n, float3(0.44, 0.35, 0.21));
    return saturate((v - 0.550 + 0.06 * body - 0.05 * loose) * lerp(13.0, 5.0, saturate(loose * 2.5))) * body;
}

// 구면을 따라 튀는 가는 전류. 잡음의 0 되는 자리를 선으로 쓴다 — 끊기고 꺾이며 갈라지지 않는 곡선이 된다
float Spark(float3 p, float turn, float seed, float beat)
{
    float3 q = Swirl(p, turn * 0.8);
    float slot = floor(beat), life = frac(beat);
    float3 off = float3(Hash(slot + seed), Hash(slot * 1.7 + seed + 3.1), Hash(slot * 2.3 + seed + 7.7));
    float3 n = Noise(q * 0.36 + off) - 0.5;
    float3 m = Noise(q * 0.21 + off.zxy);
    float v = n.r + 0.55 * n.g + 0.36 * n.b;
    float px = abs(v) / max(fwidth(v), 1e-4);
    float thread = exp(-px * px * 0.55) + 0.22 * exp(-px * 0.42);
    return thread * smoothstep(0.47, 0.60, m.g) * (1.0 - 0.72 * life);
}

// 뒤로 끌린 연기: 뒤쪽을 눌러 담아 껍질을 길게 늘인다. drag = 뒤쪽(화면, y 위) × 끌림 0..1. 돌려주는 w = 뒤로 간 거리
float4 Trail(float3 p, float2 drag)
{
    float amount = length(drag);
    float2 back = drag / max(amount, 1e-3);
    float b = max(0.0, dot(p.xy, back));
    float3 side = p - float3(back * b, 0);
    float3 q = side * (1.0 + 0.15 * b * amount) + float3(back * b / (1.0 + 0.62 * b * amount), 0);
    return float4(q, b * amount);
}

// 끌린 연기를 뒤로 흐르는 자락으로 찢는다 — 그대로 두면 매끈한 원뿔로 보인다
float Tatter(float3 p, float2 drag, float w, float seed, float time)
{
    float2 back = normalize(drag);
    float b = dot(p.xy, back);
    float3 n = Noise((p - float3(back * b, 0)) * 0.60 + float3(back * (b * 0.20 - time * 0.62), seed * 1.3));
    float v = dot(n, float3(0.46, 0.34, 0.20));
    return lerp(1.0, 1.35 * smoothstep(0.43 + 0.05 * w, 0.55 + 0.06 * w, v), saturate(w * 1.1)) * exp(-0.22 * w);
}

// A = 자리(반지름 배) xy, 씨앗, 모인 정도 · B = 달아오름, 세기, 흩어짐, 시간 · C = 끌림 xy
float4 OrbPS(VSOut i) : COLOR0
{
    ClipFront(i.World);
    float seed = i.A.z, gather = i.A.w, heat = i.B.x, power = i.B.y, loose = i.B.z, time = i.B.w;
    float2 s = i.A.xy / (1.02 + 0.30 * (1.0 - gather) - 0.10 * heat + 0.5 * loose);
    float turn = time * (3.2 + 2.0 * (1.0 - gather)) + seed * 9.0;
    float jump = frac(52.9829189 * frac(dot(floor(i.World.xy * 2.0), float2(0.06711056, 0.00583715))));
    float ember = smoothstep(0.0, 0.75, gather) * (1.0 - smoothstep(0.0, 0.30, loose));         // 심의 세기
    float glow = ember * (0.72 + 1.4 * heat);
    float thick = 11.0 * gather * gather * (1.0 - 0.80 * smoothstep(0.0, 0.5, loose));   // 뭉칠 때는 옅은 데서 짙어지고, 풀리면 옅어진다
    float stride = 2.8 / STEPS, through = 1.0, mid = 1.0;
    float3 sum = 0;
    [loop] for (int k = 0; k < STEPS; k++)
    {
        float z = 1.4 - (k + 0.5 + 0.45 * (jump - 0.5) * (1.0 - loose)) * stride;
        float3 p = float3(s, z);
        float4 q = Trail(p, i.C.xy);
        float dens = Smoke(q.xyz, turn, seed, loose);
        [branch] if (q.w > 0.02) dens *= Tatter(p, i.C.xy, q.w, seed, time);
        float rr = dot(p, p);
        float shade = Smoke(q.xyz * 0.84, turn, seed, loose);                       // 심과 이 자리 사이의 연기 — 얇은 데는 비치고 두꺼운 데는 역광으로 검다
        float lit = glow * 0.95 / (rr + 0.25) * exp(-2.6 * shade - 0.9 * dens);
        float cover = 1.0 - exp(-dens * stride * thick);
        float top = saturate(0.35 + 0.5 * dot(p, AxisUp));
        sum += (Soot * (0.4 + 2.2 * top * top) + lerp(Deep, Blue, saturate(lit * 0.7)) * lit * 0.72) * cover * through;
        through *= 1.0 - cover;
        if (z > 0.0) mid = through;
    }
    float r = length(s);
    // 심: 작고 희게. 번짐은 좁게 두어 덩어리가 푸른 원판이 되지 않게 한다
    float c = 0.15 + 0.15 * heat;
    float3 col = sum;
    float flick = 0.86 + 0.14 * Hash(floor(time * 30.0) + seed);
    col += (float3(1.0, 1.0, 1.0) * 1.9 * exp(-r * r / (c * c)) + Blue * 1.05 * exp(-r / (0.24 + 0.12 * heat))) * ember * (0.35 + 0.65 * mid) * flick * (0.75 + 0.6 * heat);
    // 전류 세 겹: 안쪽·겉·바깥. 뒤로 돈 것은 연기에 묻힌다
    float live = smoothstep(0.05, 0.70, gather) * (1.0 - smoothstep(0.05, 0.45, loose));
    // 나아가는 구체는 전류의 껍질도 뒤로 밀리고 일그러진다. 둥근 채 두면 유리공의 테두리로 보인다
    float dragged = length(i.C.xy);
    float2 e = s;
    [branch] if (dragged > 0.01) e = lerp(s, Trail(float3(s, 0), i.C.xy).xy, 0.5) * (1.0 + dragged * 0.50 * (Noise(float3(s * 0.34, seed + time * 0.45)).g - 0.5));
    float rs = dot(e, e);
    float3 zs = sqrt(max(0.0, float3(0.36, 0.77, 1.21) - rs));
    float3 inShell = step(rs, float3(0.35, 0.75, 1.18));
    float3 front = float3(Spark(float3(e, zs.x), turn, seed + 0.13, time * 11.0), Spark(float3(e, zs.y), turn, seed + 0.41, time * 8.0 + 0.4), Spark(float3(e, zs.z), turn, seed + 0.77, time * 9.0 + 0.7));
    float3 back = float3(0.0, Spark(float3(e, -zs.y), turn, seed + 0.41, time * 8.0 + 0.4), Spark(float3(e, -zs.z), turn, seed + 0.77, time * 9.0 + 0.7));
    float arcs = dot(front * inShell, float3(0.55, 1.0, 0.85)) * lerp(mid, 1.0, 0.6) + dot(back * inShell, float3(0, 0.5, 0.5)) * through;
    arcs *= live * (0.75 + 0.7 * heat);
    col += lerp(Blue, 1.0, saturate(arcs * 0.7)) * arcs * 1.05;
    // 둘레 공기의 옅은 빛
    float air = exp(-r * 1.9) * saturate(2.3 - r);
    col += Deep * air * (0.42 + 0.85 * heat) * ember;
    float2 edge = saturate((2.3 - abs(i.A.xy - i.C.xy * 0.8)) * 3.0);
    float fade = power * edge.x * edge.y;
    return float4(col, 1.0 - through) * fade;
}

// ── 방전 ─────────────────────────────────────────────
// 줄기의 옆으로 비낀 정도(대략 -0.5..0.5). shape = 큰 꺾임, beat = 잔떨림
float Jag(float u, float shape, float beat)
{
    float3 a = Noise(float3(u * 0.0046, shape, 0.37)) - 0.5;
    float3 b = Noise(float3(u * 0.021, shape * 1.9 + 0.2, beat)) - 0.5;
    return a.r + 0.60 * a.g + 0.42 * a.b + 0.30 * b.r + 0.23 * b.g + 0.12 * b.b;
}

// 심을 감는 가닥의 길 — 큰 굽이 위에 잔 꺾임
float Wisp(float u, float shape, float beat)
{
    float3 a = Noise(float3(u * 0.0085, shape, beat * 0.35)) - 0.5;
    float3 b = Noise(float3(u * 0.034, shape * 1.3, beat)) - 0.5;
    return a.r + 0.70 * a.g + 0.42 * a.b + 0.20 * b.g + 0.12 * b.b;
}

// A = 길이 px, 옆 px, 전체 길이, 띠 반폭 · B = 씨앗, 심 반폭, 세기(밝기), 끝이 열림 · C = 닿은 뒤 초, 꺾임 폭, 연기 세기, 떨림 씨앗
float4 BeamPS(VSOut i) : COLOR0
{
    ClipFront(i.World);
    float u = i.A.x, v = i.A.y, len = i.A.z, seed = i.B.x, power = i.B.z, open = i.B.w;
    float age = i.C.x, amp = i.C.y, beat = i.C.w;
    float pin = smoothstep(-4.0, min(44.0, len * 0.3), u) * lerp(smoothstep(-2.0, min(30.0, len * 0.3), len - u), 1.0, open);
    float y0 = Jag(u, seed, beat) * amp * pin;
    float y1 = Jag(u + 1.5, seed, beat) * amp * pin;
    float slope = (y1 - y0) / 1.5;
    float d = abs(v - y0) / sqrt(1.0 + slope * slope);
    float along = saturate(u / max(len, 1.0));
    float3 pulse = Noise(float3(u * 0.010 - age * 0.8, seed * 3.1, beat * 0.5));
    float w = i.B.y * (0.30 + 1.45 * pulse.g * pulse.r * 2.0) * (1.0 + 0.8 * (1.0 - saturate(age * 9.0)) * exp(-(u - 15.0) * (u - 15.0) / 170.0)) * lerp(0.35, 1.0, smoothstep(-4.0, 13.0, u)) * (1.0 - 0.62 * open * along * along);
    // 식을 때는 구슬처럼 끊긴다. 구체가 먼저 풀리므로 뿌리 쪽부터 걷혀야 허공에 뾰족한 끝이 남지 않는다
    float cool = saturate((age - 0.09) / 0.17);
    float root = smoothstep(-6.0 + 70.0 * cool, 60.0 * saturate(age * 9.0) + 90.0 * cool, u);
    float bead = lerp(1.0, smoothstep(cool * 0.50 + 0.18, cool * 0.50 + 0.36, pulse.b * 0.6 + pulse.g * 0.4), saturate(cool * 2.5));
    float on = power * bead * (1.0 - smoothstep(0.85, 1.0, along) * open) * root * smoothstep(-3.0, 1.0, len - u);
    float white = exp(-d * d / (w * w));
    float skin = w / (d + w);
    float3 col = lerp(Blue, 1.0, 1.0 - 0.75 * cool) * white * 1.85;
    float wide = i.C.y * 0.42;
    col += Blue * skin * skin * 0.72 + lerp(Deep, Violet, cool) * (exp(-d / wide) * 0.62 + exp(-d / (wide * 3.0)) * 0.20);
    // 심을 감고 도는 가는 가닥 — 떨어졌다 다시 붙는다. 앞으로 자라는 가지는 치지 않는다
    [loop] for (int k = 0; k < 4; k++)
    {
        float own = seed + 0.23 * (k + 1);
        float yk = y0 + Wisp(u + 57.0 * k, own, beat + 0.21 * k) * (0.75 + 0.42 * k) * amp * pin;
        float dk = abs(v - yk);
        float patch = smoothstep(0.42, 0.60, Noise(float3(u * 0.0075, own * 2.0, beat * 0.4)).g);
        float thin = 0.40 - 0.04 * k;
        col += (lerp(Blue, 1.0, 0.45) * exp(-dk * dk / (thin * thin)) * 0.95 + Blue * 0.16 * thin / (dk + thin)) * patch * (1.0 - 0.16 * k);
    }
    // 지나간 길에 남는 옅은 연기
    float3 n = Noise(float3(u * 0.0085, v * 0.020 + age * 0.10, seed + age * 0.16));
    float off = (v - y0 + age * 14.0) / (5.0 + 16.0 * age);
    float haze = saturate(n.r * 0.6 + n.g * 0.5 + n.b * 0.25 - 0.50) * exp(-off * off);
    col = col * on + lerp(Blue * 0.42, Violet * 0.36, saturate(age * 3.0)) * haze * i.C.z * smoothstep(-4.0, 20.0, u) * smoothstep(-2.0, 24.0, len - u);
    float edge = saturate((1.0 - abs(v) / i.A.w) * 3.0);
    return float4(col * edge, 0);
}

// ── 돌조각 ───────────────────────────────────────────
float4 ShardPS(VSOut i) : COLOR0
{
    ClipFront(i.World);
    return float4(i.A.rgb * i.A.a, i.A.a);
}

// ── 바닥 ─────────────────────────────────────────────
// A = 자리(바닥 반지름 배) xy, 씨앗, 세기 · B = 달아오름, 퍼지는 고리의 반지름(0 = 고리 아님), -, 시간
float4 FloorPS(VSOut i) : COLOR0
{
    clip(Occlude > 0.5 ? 0.5 - GroundAt(i.World.xy).a : 1);                     // 유닛·벽 위에는 칠하지 않는다
    float r = length(i.A.xy), time = i.B.w, heat = i.B.x;
    float slot = floor(time * 10.0 + i.A.z * 7.0), life = frac(time * 10.0 + i.A.z * 7.0);
    float3 off = float3(Hash(slot + i.A.z), Hash(slot * 1.3 + 5.0), i.A.z);
    float3 n = Noise(float3(i.A.xy * 0.30, 0.0) + off) - 0.5;
    float v = n.r + 0.6 * n.g + 0.42 * n.b;
    float px = abs(v) / max(fwidth(v), 1e-4);
    float thread = (exp(-px * px * 0.6) + 0.20 * exp(-px * 0.35)) * smoothstep(0.50, 0.62, Noise(float3(i.A.xy * 0.17, 0.5) + off.yzx).g);
    // 퍼지는 고리: 앞 가장자리가 들쭉날쭉해야 도형으로 보이지 않는다
    float ring = i.B.y, rough = r + (Noise(float3(i.A.xy * 0.42, i.A.z)).r - 0.5) * 0.55;
    float reach = ring > 0.0 ? smoothstep(ring - 0.60, ring - 0.06, rough) * (1.0 - smoothstep(ring - 0.06, ring + 0.10, rough)) * (1.0 - smoothstep(0.86, 1.0, r)) : 1.0 - smoothstep(0.25, 1.0, r);
    float3 col = lerp(Blue, 1.0, 0.25) * thread * reach * (1.0 - 0.7 * life) * (0.40 + 0.7 * heat);
    col += Deep * pow(reach, 2.0) * (0.16 + 0.34 * heat) * (ring > 0.0 ? 0.55 : 1.0);
    return float4(col * i.A.w, 0);
}

// ── 노바 ─────────────────────────────────────────────
// A = 가운데에서 화면 px xy, 앞선 반경, 씨앗 · B = 전기 세기, 멎은 뒤 초, 끝 반경, 시간 · C = 빠르기, 연기 세기
float4 WavePS(VSOut i) : COLOR0
{
    float front = i.A.z, seed = i.A.w, energy = i.B.x, since = i.B.y, range = i.B.z, time = i.B.w, speed = i.C.x, smoke = i.C.y;
    float4 g = GroundAt(i.World.xy);
    float foot = Occlude > 0.5 && g.a > 0.5 ? (g.r * 65280.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y : -1e5;   // 이 화소에 선 것의 발 y
    float2 f = float2(i.A.x, i.A.y * 2.0);
    float reach = tex2Dlod(ReachSampler, float4(atan2(f.y + 24.0, f.x) / 6.2831853 + 0.5, 0.5, 0, 0)).r * range;
    float jump = frac(52.9829189 * frac(dot(floor(i.World.xy * 2.0), float2(0.06711056, 0.00583715))));
    float through = 1.0, girth = 0.9 + 0.0050 * front, grain = girth / max(front, 40.0);
    float3 sum = 0;
    // 연기 속 번쩍임: 방향마다 때를 달리해 켜졌다 식는다. 고르게 밝으면 연기가 아니라 네온 띠로 보인다
    float2 way = f / max(length(f), 1.0);
    float beat = time * 7.0 + seed * 5.0;
    float2 flash = float2(Noise(float3(way * 0.55 * girth, 0.31 + Hash(floor(beat)))).g, Noise(float3(way * 0.55 * girth, 0.31 + Hash(floor(beat + 0.5) + 0.5))).g);
    flash = smoothstep(0.42, 0.66, flash) * (1.0 - frac(float2(beat, beat + 0.5)));
    float hot = energy * (0.16 + 1.25 * max(flash.x, flash.y));
    [loop] for (int k = 0; k < LAYERS; k++)
    {
        float h = CREST * (1.0 - (k + 0.5 + 0.9 * (jump - 0.5)) / LAYERS);
        float2 q = float2(i.A.x, (i.A.y + h) * 2.0);
        float r = length(q), d = r - front;
        // 잡음은 화면 자리에 붙어 고리와 함께 커진다. 바닥 자리에 붙이면 높이를 훑는 동안 뭉개져 세로줄 커튼이 된다
        float gate = step(foot, i.World.y + h + 2.0) * smoothstep(reach + 3.0, reach - 5.0, r) * smoke;
        [branch] if (d < 26.0 && d > -120.0 && gate > 0.0)
        {
            float3 at = float3(i.A.xy * grain, h * 0.007 - time * 0.45) + seed * float3(1.0, 1.7, 2.3);
            float3 n = Noise(at), m = Noise(at * float3(2.6, 2.6, 1.8) + 0.37), u = Noise(at * float3(6.1, 6.1, 3.9) + 0.71);
            float v = dot(n, float3(0.44, 0.35, 0.21)) * 0.52 + dot(m, float3(0.4, 0.4, 0.2)) * 0.31 + dot(u, 0.3333) * 0.17;
            float edge = d + 40.0 * (n.g - 0.5) + 22.0 * (m.r - 0.5) - 0.12 * h;
            float top = CREST * saturate(0.34 + 1.9 * (n.r - 0.30) + 0.6 * (m.g - 0.5)) * lerp(0.5, 1.0, smoothstep(-70.0, -10.0, d));
            float body = smoothstep(6.0, -6.0, edge) * smoothstep(-82.0, -12.0, edge) * (1.0 - smoothstep(0.5, 1.0, h / max(top, 1.0)));
            float dens = saturate((v - 0.45 - 0.16 * since) * 11.0) * body * gate;
            // 전류(앞선 바로 뒤, 바닥 위 11px)에서 나온 빛. 그 사이의 연기가 가로막아 덩어리마다 밝은 볼과 어두운 등이 생긴다
            float2 l = float2(d + 5.0, h - 11.0);
            float2 toward = float2(0, l.y) - q / max(r, 1.0) * float2(1.0, 0.5) * l.x;
            float3 w = Noise((at + float3(toward * 0.45 * grain, 0)) * float3(2.6, 2.6, 1.8) + 0.37);
            float shade = exp(-2.6 * saturate((dot(w, float3(0.4, 0.4, 0.2)) - 0.42) * 7.0) - 0.7 * dens);
            float lit = (hot * 380.0 / (dot(l, l) + 95.0) + energy * 0.62 * exp(-length(l) / 34.0)) * shade;   // 가까운 번쩍임 + 덩어리의 볼을 드러내는 넓고 약한 빛
            float cover = 1.0 - exp(-dens * 1.5);
            sum += (Soot * (0.5 + 3.4 * h / CREST * (0.35 + 1.3 * u.g)) + lerp(Deep, Blue, saturate(lit * 0.6)) * lit * 0.8) * cover * through;
            through *= 1.0 - cover;
        }
    }
    // 지나간 바닥: 금세 식는 전류
    float r0 = length(f), passed = max(0.0, front - r0) / speed + since;
    float slot = floor(time * 11.0 + seed * 7.0), life = frac(time * 11.0 + seed * 7.0);
    float3 off = float3(Hash(slot + seed), Hash(slot * 1.3 + 5.0), seed);
    float3 t = Noise(float3(f * 0.0125, 0.0) + off) - 0.5, t2 = Noise(float3(f * 0.034, 0.4) + off.zxy) - 0.5;
    float vein = t.r + 0.16 * t2.g + 0.08 * t2.b;   // 큰 흐름 하나에 잔떨림만 얹는다. 잔결이 세면 줄이 닫혀 낙서 같은 고리가 된다
    float px = abs(vein) / max(fwidth(vein), 1e-4);
    float thread = (exp(-px * px * 0.6) + 0.22 * exp(-px * 0.35)) * smoothstep(0.50, 0.66, Noise(float3(f * 0.0105, 0.5) + off.yzx).g) * (1.0 - 0.65 * life);
    float bare = (1.0 - (Occlude > 0.5 ? g.a : 0.0)) * smoothstep(4.0, -6.0, r0 - front) * smoothstep(reach + 2.0, reach - 6.0, r0);
    float3 col = sum + (lerp(Blue, 1.0, 0.25) * thread * 0.9 * exp(-passed * 7.0) + Deep * 0.55 * exp(-passed * 13.0) * energy) * bare * through * saturate(front / 40.0);
    return float4(col, 1.0 - through);
}

// ── 전기 막 ──────────────────────────────────────────
// A = 자리(반지름 배) xy, 씨앗, 앞(+1)·뒤(−1) 반쪽 · B = 달아오름, 세기, 받아친 뒤 초(음수 = 없음), 시간 · C = 받아친 쪽(보는 좌표)
float4 ShellPS(VSOut i) : COLOR0
{
    ClipFront(i.World);
    float seed = i.A.z, side = i.A.w, heat = i.B.x, power = i.B.y, since = i.B.z, time = i.B.w;
    // 둘레는 아주 조금만 일렁인다. 크게 일그러뜨리면 구겨진 비닐로 보인다
    float3 warp = Noise(float3(i.A.xy * 0.16, seed + time * 0.8)) - 0.5;
    float2 s = i.A.xy * (1.0 + 0.16 * warp.r);
    float rr = dot(s, s), r = sqrt(rr);
    float inside = 1.0 - smoothstep(0.96, 1.02, r);
    float3 p = float3(s, sqrt(max(0.0, 1.0 - rr)) * side);
    float turn = time * 3.4 + seed * 9.0;
    // 굵은 전류 두 겹. 가장자리에서는 구면이 눌려 줄이 한데 몰리므로 미리 지우고, 몸 앞은 옅게 해 주인공이 보이게 한다
    float arcs = Spark(p * 1.05, turn, seed + 0.13, time * 13.0) + 0.7 * Spark(p * 1.75, -turn * 0.8, seed + 0.51, time * 17.0 + 0.4);
    arcs *= (1.0 - smoothstep(0.80, 0.97, r)) * lerp(side > 0.0 ? 0.55 : 0.8, 1.15, smoothstep(0.15, 0.75, r));
    // 받아친 자리에서 막을 타고 퍼지는 물결
    float far = acos(clamp(dot(p, i.C.xyz), -1.0, 1.0));
    float on = step(0.0, since);
    float ripple = on * exp(-pow((far - 7.0 * since) / 0.34, 2.0)) * exp(-7.0 * since);
    float struck = on * exp(-far * far * 3.5) * exp(-10.0 * since);
    // 막: 가장자리로 갈수록 짙어지는 폭풍 연기 자락. 찢긴 틈이 돌아가며 이어진 테두리로 읽히지 않는다
    float3 q = Swirl(p, turn * 0.7);
    float3 n = Noise(q * 0.34 + float3(seed, time * 0.5, seed * 2.3)), m = Noise(q * float3(0.95, 0.7, 0.95) + seed + 0.37);
    float v = dot(n, float3(0.46, 0.34, 0.20)) * 0.68 + dot(m, float3(0.4, 0.4, 0.2)) * 0.32;
    float rim = smoothstep(0.52, 0.93, r) * (1.0 - smoothstep(0.93, 1.13, r + 0.20 * (m.g - 0.5)));
    float rag = smoothstep(0.445, 0.60, v + 0.07 * (ripple + struck));
    float veil = rag * rim, lit = saturate((m.r - 0.36) * 2.6);          // 자락의 볼과 등
    float back = side > 0.0 ? 1.0 : 0.6;
    float live = arcs * (0.62 + 0.85 * heat + 1.9 * ripple + 1.8 * struck);
    float3 col = lerp(Blue, 1.0, saturate(live * 0.8)) * live * 1.35;
    col += veil * (Soot * 1.2 + lerp(Deep, Blue, lit * 0.75) * lit * (0.60 + 1.0 * heat));
    col += (Blue * (ripple * 0.42 + struck * 0.75) + Deep * 0.10) * inside * lerp(0.35, 1.0, rr);
    float dim = saturate(0.62 * veil * (1.0 - 0.6 * lit) + 0.10 * inside * rr);
    float2 edge = saturate((1.5 - abs(i.A.xy)) * 4.0);
    return float4(col * back, dim) * power * edge.x * edge.y;
}

technique Shell { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL ShellPS(); } }
technique Wave { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL WavePS(); } }
technique Orb { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL OrbPS(); } }
technique Beam { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL BeamPS(); } }
technique Shard { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL ShardPS(); } }
technique Floor { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL FloorPS(); } }

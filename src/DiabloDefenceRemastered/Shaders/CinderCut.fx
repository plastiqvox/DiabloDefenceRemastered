// 이셀라의 불(CinderArt). 공중에 남은 베인 자리, 사라질 때 흩어지는 재와 불티, 떨어지는 불꼬리, 화살이 꽂힌 바닥의 금과 폭발. 길이는 월드 px 이다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float2 Camera, ViewSize;
float Time;
texture3D NoiseVolume;
sampler3D NoiseSampler : register(s0) = sampler_state
{
    Texture = <NoiseVolume>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Wrap; AddressV = Wrap; AddressW = Wrap;
};
texture GroundTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

struct VSIn { float2 Position : POSITION0; float4 A : TEXCOORD0; float4 B : TEXCOORD1; float4 C : TEXCOORD2; };
struct VSOut { float4 Position : SV_POSITION; float2 World : TEXCOORD0; float4 A : TEXCOORD1; float4 B : TEXCOORD2; float4 C : TEXCOORD3; };
VSOut MainVS(VSIn i)
{
    VSOut o;
    o.Position = mul(float4(i.Position, 0, 1), MatrixTransform);
    o.World = i.Position;
    o.A = i.A;
    o.B = i.B;
    o.C = i.C;
    return o;
}

float3 Noise(float3 p) { return tex3Dlod(NoiseSampler, float4(p, 0)).rgb - 0.5; }
float4 Ground(float2 world) { return tex2Dlod(GroundSampler, float4((world - Camera) / ViewSize, 0, 0)); }

// 앞에 선 몸과 벽이 가린다.
float Cover(float2 world, float floorY)
{
    float4 g = Ground(world);
    float y = (g.r * 65280.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
    return g.a < 0.5 || y <= floorY + 2.0 ? 1.0 : 0.0;
}

// 식은 검붉은색에서 주황, 금빛을 지나 희게. 밝은 쪽은 1을 넘겨 번지게 한다.
float3 Ember(float t)
{
    float3 c = lerp(float3(0.012, 0.0030, 0.0022), float3(0.30, 0.022, 0.006), smoothstep(0.02, 0.30, t));
    c = lerp(c, float3(1.35, 0.235, 0.022), smoothstep(0.26, 0.58, t));
    c = lerp(c, float3(2.30, 1.02, 0.21), smoothstep(0.56, 0.84, t));
    return lerp(c, float3(3.20, 2.55, 1.55), smoothstep(0.84, 1.0, t));
}

// ── 베인 자리 ─────────────────────────────────────────────
// A = 처음(0)에서 끝(1), 칼끝이 지나간 선에서 잰 거리(안쪽이 +), 길이, 씨앗. B = 바닥 y, 칼이 지난 뒤 시간, 터진 뒤 시간(음수면 아직), 달아오른 정도. C = 선에 수직인 쪽, 진하기, 칼이 지나는 빠르기.
float4 CutPS(VSOut i) : COLOR0
{
    float s = i.A.x, d = i.A.y, along = s * i.A.z, seed = i.A.w;
    float age = i.B.y, burst = i.B.z, charge = i.B.w;
    clip(age);
    float cover = Cover(i.World, i.B.x) * i.C.z;
    clip(cover - 0.004);
    float taper = pow(saturate(sin(3.14159 * s)), 0.62);
    float3 broad = Noise(float3(along * 0.0070, d * 0.0060, seed * 7.0));
    float3 grain = Noise(float3(along * 0.0110, d * 0.0420 + broad.r * 0.4, seed * 3.0));
    float3 fine = Noise(float3(along * 0.0420, d * 0.0900 + grain.g * 0.6, seed * 5.0 + 0.4));
    float3 color = 0.0;
    float alpha = 0.0;

    // 칼이 지나가는 순간: 날이 지난 바깥 선만 가늘고 희게 빛나고, 안쪽으로는 칼이 간 쪽을 따라 길게 늘어난 불의 결이 옅어진다.
    float3 comb = Noise(float3(along * 0.0032, d * 0.115 + 0.8 * broad.r, seed * 11.0));
    float3 hair = Noise(float3(along * 0.0070, d * 0.310 + 1.1 * broad.r, seed * 13.0));
    // 앞머리는 선 하나로 뾰족하고, 지나간 뒤에 안쪽으로 벌어진다.
    float spread = sqrt(saturate(age / 0.034));
    float reach = 50.0 * taper * saturate(0.72 + 1.1 * broad.g) * spread;
    float x = max(d, 0.0) / max(reach, 1.0);
    float life = 0.060 + 0.150 * saturate(0.42 + 1.9 * comb.r + 0.8 * hair.g) * (1.0 - 0.45 * saturate(x));
    float fade = 1.0 - smoothstep(0.10, 1.0, age / life);
    float outer = smoothstep(-3.5, 0.6, d);
    float sheet = pow(saturate(1.0 - x), 1.5) * saturate(0.30 + 2.7 * comb.g + 1.9 * hair.r) * outer * fade * smoothstep(0.0, 0.25, taper);
    float edge = exp(-abs(d - 0.6) / ((0.9 + 1.7 * taper) * (0.25 + 0.75 * spread))) * taper * (1.0 - smoothstep(0.05, 0.13, age));
    float head = exp(-age / 0.016) * taper * exp(-max(d, 0.0) / (0.35 + (1.65 + 3.5 * taper) * spread * spread)) * outer;
    color += Ember(saturate(0.36 + 0.36 * exp(-age * 20.0) + 0.75 * hair.b + 0.5 * comb.b - 0.34 * x)) * sheet
           + float3(2.6, 1.35, 0.42) * edge * 0.75 + float3(3.4, 2.5, 1.45) * head;
    alpha = max(alpha, saturate(0.62 * sheet + 0.7 * edge + head));

    // 멈춰 있는 금: 공기가 갈라진 채 달아 있다. 굵기가 고르지 않고 군데군데 끊긴다.
    float hold = 1.0 - smoothstep(-0.02, 0.05, burst);
    float wander = 4.5 * broad.r + 2.4 * grain.b;
    float wd = abs(d - wander), pulse = saturate(0.58 + 1.9 * Noise(float3(along * 0.016, Time * 0.9, seed * 9.0)).r);
    float thick = (0.35 + 1.9 * charge) * taper * saturate(0.50 + 2.2 * fine.b + 1.2 * grain.g);
    float seam = smoothstep(thick + 1.1, max(thick - 0.5, 0.0), wd) * smoothstep(0.02, 0.35, taper) * hold * smoothstep(0.03, 0.12, age);
    float halo = exp(-wd / (2.6 + 8.0 * charge)) * taper * hold * (0.10 + 0.34 * charge) * pulse * smoothstep(0.05, 0.16, age);
    float char0 = exp(-wd / 5.5) * taper * hold * 0.42 * smoothstep(0.06, 0.22, age) * saturate(0.6 + 1.6 * grain.r);
    float warm = saturate(lerp(0.36, 0.93, charge * charge) * (0.55 + 0.6 * pulse));
    color = color * (1.0 - 0.5 * char0) + Ember(warm) * seam + float3(1.05, 0.17, 0.018) * halo;
    alpha = max(alpha, max(seam * 0.9, char0));

    // 터지는 순간: 금이 벌어지며 안이 희게 드러나고, 가장자리는 찢겨 검게 식는다.
    if (burst >= 0.0)
    {
        float b = burst / 0.42;
        float open = 1.0 - exp(-burst * 34.0);
        float3 roll = Noise(float3(along * 0.0130, d * 0.0170 - sign(d) * burst * 0.55, seed * 2.0 + burst * 0.35));
        float3 shred = Noise(float3(along * 0.0350 + roll.r * 0.5, d * 0.0330 - sign(d) * burst * 1.2, seed * 6.0 + burst * 0.7));
        float wide = (13.0 + 30.0 * saturate(0.5 + 1.5 * broad.b)) * taper * open * (1.0 + 0.55 * saturate(b));
        float q = (abs(d - wander * (1.0 - open)) + (30.0 * roll.g + 17.0 * shred.g) * open * (0.35 + 0.65 * saturate(b * 2.0))) / max(wide, 0.5);
        float body = (1.0 - smoothstep(0.62, 1.0, q)) * (1.0 - smoothstep(0.42, 1.0, b + 0.55 * shred.r));
        float inner = (1.0 - smoothstep(0.0, 0.62, q * (1.0 + 2.6 * b))) * (1.0 - smoothstep(0.10, 0.62, b));
        float heat = saturate(0.98 * inner + (0.60 - 0.62 * b) * saturate(0.70 + 1.5 * shred.b + 0.9 * roll.b));
        float rim = saturate(1.0 - abs(q - 0.72) * 5.0) * exp(-burst * 9.0);
        float3 blaze = Ember(heat) * body + float3(1.5, 0.42, 0.05) * rim * body * 0.6;
        float veil = saturate(body * (1.15 - 0.35 * b));
        color = color * (1.0 - veil) + blaze;
        alpha = max(alpha * (1.0 - veil), veil);
    }
    return float4(color, saturate(alpha)) * cover;
}

// 벤 자리가 바닥에 남긴 탄 금. 몸과 벽에는 묻지 않는다. A·B 는 위와 같고 B.w = 식은 정도(1 = 막 새겨짐)
float4 ScarPS(VSOut i) : COLOR0
{
    clip(0.5 - Ground(i.World).a);
    float s = i.A.x, d = i.A.y, along = s * i.A.z, seed = i.A.w, hot = i.B.w;
    float taper = pow(saturate(sin(3.14159 * s)), 0.7);
    float3 n = Noise(float3(along * 0.0160, d * 0.030, seed * 4.0)), fine = Noise(float3(along * 0.060, d * 0.080, seed * 8.0));
    float wd = abs(d + 7.0 * n.r + 3.0 * fine.r);
    float gash = (1.0 - smoothstep(0.4, 1.0 + 3.4 * taper * saturate(0.55 + 1.9 * n.b), wd)) * smoothstep(0.05, 0.35, taper);
    float burn = exp(-wd / (4.0 + 6.0 * taper)) * taper * saturate(0.55 + 1.8 * fine.g + n.g);
    float fade = i.C.z;
    float glow = saturate(hot * (0.72 + 1.6 * n.g + 1.1 * fine.b));
    float3 c = Ember(glow * 0.86) * gash * smoothstep(0.02, 0.2, hot) + float3(0.62, 0.085, 0.008) * burn * hot * hot * 0.55;
    return float4(c, saturate(0.80 * gash + 0.55 * burn)) * fade;
}

// ── 불티 ─────────────────────────────────────────────────
// A = 꼬리(-1)에서 머리(1), 옆(-1~1), 열, 진하기. B.x = 바닥 y
float4 SparkPS(VSOut i) : COLOR0
{
    float cover = Cover(i.World, i.B.x) * i.A.w;
    clip(cover - 0.004);
    float u = i.A.x, v = i.A.y;
    float wide = 0.30 + 0.70 * smoothstep(-1.0, 0.7, u);
    float body = saturate(1.0 - abs(v) / wide) * smoothstep(-1.0, 0.4, u) * smoothstep(1.0, 0.72, u);
    body *= body;
    return float4(Ember(saturate(i.A.z)) * body * 1.25, body * 0.35) * cover;
}

// ── 재 연기 ───────────────────────────────────────────────
// A = 칸 안의 자리(-1~1), 나이(0~1), 씨앗. B = 바닥 y, 짙기, 속불, 흙먼지(1)인지 재(0)인지
float4 SmokePS(VSOut i) : COLOR0
{
    float cover = Cover(i.World, i.B.x);
    float2 p = i.A.xy;
    float age = i.A.z, seed = i.A.w;
    clip(min(cover - 0.5, 1.0 - dot(p, p)));
    float3 slow = Noise(float3(p * 0.21 + seed * 13.0, seed * 5.0 + age * 0.16));
    float3 curl = Noise(float3(p * 0.52 + slow.rg * 0.55 + seed * 7.0, seed * 9.0 - age * 0.30));
    float3 fine = Noise(float3(p * 1.25 + curl.gb * 0.5, seed * 3.0 - age * 0.45));
    float r = length(p) + 0.62 * slow.b + 0.50 * curl.r + 0.20 * fine.r;
    float mass = 1.0 - smoothstep(0.20, 0.84, r);
    float dens = saturate(mass * (0.55 + 2.0 * curl.g + 1.4 * fine.g)) * i.B.y;
    clip(dens - 0.003);
    float lit = saturate(0.40 - 0.42 * p.y + 1.7 * curl.b + 1.0 * fine.b);
    float3 ash = lerp(float3(0.0065, 0.0050, 0.0046), float3(0.060, 0.044, 0.036), lit);
    float3 dust = lerp(float3(0.022, 0.017, 0.014), float3(0.185, 0.142, 0.108), lit);
    float3 c = lerp(ash, dust, i.B.w);
    float ember = saturate(i.B.z * (0.55 + 2.4 * curl.r + 1.8 * fine.b) * (1.0 - 0.6 * saturate(r)));
    c += Ember(0.75 * ember) * ember;
    return float4(c * dens, dens);
}

// ── 불꼬리 ────────────────────────────────────────────────
// A = 머리(0)에서 꼬리(1), 옆(-1~1), 길이, 씨앗. B = 바닥 y, 흐르는 시간, 세기
float4 TrailPS(VSOut i) : COLOR0
{
    float cover = Cover(i.World, i.B.x) * i.B.z;
    clip(cover - 0.004);
    float u = i.A.x, v = i.A.y, along = u * i.A.z, flow = i.B.y;
    float3 broad = Noise(float3(v * 0.16, along * 0.0060 - flow * 1.9, i.A.w * 7.0));
    float3 lick = Noise(float3(v * 0.42 + broad.r * 0.5, along * 0.0150 - flow * 3.4, i.A.w * 3.0 + flow * 0.3));
    float3 fine = Noise(float3(v * 1.05 + lick.g * 0.4, along * 0.0330 - flow * 5.0, i.A.w * 5.0));
    float wide = (0.26 + 0.60 * smoothstep(0.0, 0.18, u)) * (1.0 - 0.62 * u);
    float edge = (abs(v + 0.55 * broad.g * u) + (0.75 * lick.r + 0.45 * fine.r) * (0.25 + 0.75 * u)) / max(wide, 0.02);
    float body = (1.0 - smoothstep(0.45, 1.0, edge)) * (1.0 - smoothstep(0.35, 1.0, u + 0.55 * lick.b)) * smoothstep(0.0, 0.04, u);
    float heat = saturate((1.06 - 1.05 * u) * (1.0 - 0.52 * edge) + 0.75 * lick.g + 0.45 * fine.b);
    float a = saturate(body * (1.05 - 0.35 * u));
    return float4(Ember(heat) * body * (0.55 + 0.6 * (1.0 - u)), a) * cover;
}

// ── 갈라진 바닥 ───────────────────────────────────────────
// 가장 가까운 두 조각의 거리 차. 0 에 가까우면 깨진 금이다.
float Shatter(float2 p, float seed)
{
    float2 cell = floor(p), at = p - cell;
    float first = 8.0, second = 8.0;
    [unroll] for (int y = -1; y <= 1; y++)
        [unroll] for (int x = -1; x <= 1; x++)
        {
            float2 o = float2(x, y), q = cell + o;
            float2 h = frac(sin(float2(dot(q, float2(127.1, 311.7)), dot(q, float2(269.5, 183.3))) + seed * 57.0) * 43758.5453);
            float d = length(o + 0.12 + 0.76 * h - at);
            second = min(second, max(first, d));
            first = min(first, d);
        }
    return second - first;
}

// A = 한가운데에서 잰 자리(반경 1), 금이 뻗은 정도, 씨앗. B = 달아오른 정도, 진하기, 터진 뒤인지, 반경(px)
float4 ScorchPS(VSOut i) : COLOR0
{
    clip(0.5 - Ground(i.World).a);
    float2 p = i.A.xy;
    float r = length(p), open = i.A.z, seed = i.A.w, heat = i.B.x, after = i.B.z, R = i.B.w;
    clip(1.22 - r);
    float2 g = float2(p.x, p.y * 1.6) * R;
    float3 broad = Noise(float3(g * 0.0075, seed * 7.0));
    float3 fine = Noise(float3(g * 0.0330 + broad.gb * 0.3, seed * 3.0 + 0.3));
    // 돌이 조각나며 금이 번진다. 굵기는 한가운데에서 멀수록, 또 자리마다 달라 군데군데 끊긴다.
    float front = open * (0.92 + 1.1 * broad.r) - r;
    float live = smoothstep(0.0, 0.16, front);
    float gap = Shatter(g / 25.0 + broad.rg * 1.5 + fine.rg * 0.42, seed) * 12.0;
    float thick = lerp(1.9, 0.05, saturate(r / max(open, 0.05))) * saturate(0.45 + 2.4 * broad.b + 1.4 * fine.b);
    float crack = (1.0 - smoothstep(thick * 0.5, thick + 0.75, gap)) * live * smoothstep(0.0, 0.35, thick);
    float bleed = exp(-gap / 2.6) * live * saturate(thick);
    // 화살이 박힌 구멍 둘레는 돌이 녹아 이글거린다.
    float pool = 1.0 - smoothstep(0.02, 0.30, r + 0.55 * fine.g + 0.35 * broad.g + 0.20 * (1.0 - open));
    float hot = saturate(heat * (1.02 - 0.46 * r / max(open, 0.05)) + 0.50 * fine.b * heat);
    float3 c = Ember(hot * 0.97) * crack * smoothstep(0.03, 0.22, heat) + Ember(saturate(heat * 0.80 + 0.8 * fine.r)) * pool * heat * 0.8;
    c += float3(1.05, 0.17, 0.018) * heat * heat * (0.30 * bleed + 0.22 * live * exp(-r * 2.6));
    // 떨어질 자리는 터지기 전부터 그을고, 터진 뒤에는 검게 탄다. 가장자리는 튄 재로 흐트러진다.
    float soot = (1.0 - smoothstep(0.30, 1.0, r + 0.85 * broad.g + 0.45 * fine.g)) * after;
    float a = saturate(0.80 * crack + 0.60 * pool * live + 0.44 * soot);
    return float4(c + float3(0.020, 0.015, 0.012) * soot, a) * i.B.y;
}

// 저격이 지나갈 길. 겨눈 쪽을 따라 바닥의 금이 활에서부터 달아오른다. 금은 바닥에 붙어 있고 빛만 훑고 지나간다.
// A = 활에서 잰 거리(px), 옆으로 벗어난 거리(px), 진행률, 씨앗. B = 길이, 판정 폭의 반, 진하기, 조준이 멈춘 번쩍임
float4 LanePS(VSOut i) : COLOR0
{
    clip(0.5 - Ground(i.World).a);
    float along = i.A.x, d = i.A.y, progress = i.A.z, seed = i.A.w, flash = i.B.w;
    float2 g = float2(i.World.x, i.World.y * 1.6);
    float3 broad = Noise(float3(g * 0.0075, 0.37));
    float3 fine = Noise(float3(g * 0.0330 + broad.gb * 0.3, 0.81));
    float live = smoothstep(0.0, 70.0, progress * 1.30 * i.B.x + 60.0 * broad.r - along) * smoothstep(-4.0, 16.0, along) * smoothstep(0.0, 50.0, i.B.x - along + 40.0 * broad.b);
    float side = abs(d) / i.B.y + 0.42 * broad.g + 0.22 * fine.r;
    float inside = 1.0 - smoothstep(0.62, 1.12, side);
    float gap = Shatter(g / 25.0 + broad.rg * 1.5 + fine.rg * 0.42, 0.5) * 12.0;
    float heat = 0.34 + 0.26 * progress * progress + 0.24 * flash;
    float thick = (0.35 + 1.00 * progress) * saturate(0.34 + 2.8 * broad.b + 1.7 * fine.b);
    float crack = (1.0 - smoothstep(thick * 0.4, thick + 1.1, gap)) * smoothstep(0.0, 0.35, thick);
    // 한가운데를 따라 표적 쪽으로 내달리는 불길
    float3 run = Noise(float3(along * 0.0060 - Time * 1.35, d * 0.030, seed * 7.0));
    float3 fleck = Noise(float3(along * 0.0190 - Time * 2.6, d * 0.085 + run.r * 0.4, seed * 3.0));
    float core = exp(-pow(d / (i.B.y * (0.20 + 0.28 * progress)), 2.0));
    float stream = smoothstep(0.02, 0.34, run.g + 0.7 * fleck.r + 0.22 * progress - 0.16) * core;
    float3 c = Ember(saturate(heat + 0.55 * fine.b)) * crack * inside * 0.85;
    c += Ember(saturate(0.32 + 0.24 * progress + 0.8 * fleck.g + 0.25 * flash)) * stream * (0.24 + 0.30 * progress);
    c += float3(1.05, 0.17, 0.018) * (exp(-gap / 4.0) * inside * 0.26 + core * 0.16) * (0.35 + 0.75 * progress + 0.8 * flash);
    return float4(c, saturate(0.55 * crack * inside + 0.35 * stream)) * live * i.B.z;
}

// ── 바닥에서 솟는 폭발 ─────────────────────────────────────
// A = 터진 자리에서 잰 자리(반경 1, 위가 −), 지난 시간, 씨앗. B = 바닥 y
float4 BlastPS(VSOut i) : COLOR0
{
    float cover = Cover(i.World, i.B.x);
    clip(cover - 0.5);
    float2 p = i.A.xy;
    float age = i.A.z, seed = i.A.w, life = age / 0.66;
    float front = 1.0 - exp(-age * 12.0);
    // 불덩이가 떠오르며 부푼다. 아래는 바닥에 눌려 넓게 퍼진다.
    float2 q = p + float2(0.0, 0.20 + 0.62 * life);
    q.y *= q.y < 0.0 ? 0.74 : lerp(2.5, 1.0, saturate(life * 1.6));
    q.x *= 1.0 + 0.22 * saturate(q.y * 1.4) * life;
    // 잡음을 폭발과 함께 부풀려, 덩이가 제자리에서 끓지 않고 밖으로 말려 나가게 한다.
    float2 u = q / (0.46 + 0.56 * front + 0.20 * life);
    float3 n1 = Noise(float3(u * 0.17 + seed * float2(5.1, 3.7), seed * 7.0 + age * 0.22));
    float3 n2 = Noise(float3(u * 0.40 + n1.rg * 0.55 + seed * 2.3, seed * 4.0 - age * 0.42));
    float3 n3 = Noise(float3(u * 0.95 + n2.rg * 0.60, seed * 9.0 + age * 0.75));
    float r = length(q) / max(0.10 + 0.86 * front, 0.05);
    float lump = r - (0.80 + 1.05 * n1.r + 0.70 * n2.r + 0.34 * n3.r);
    float body = 1.0 - smoothstep(-0.16, 0.03, lump);
    float holdout = saturate(0.50 + 1.35 * n2.g + 1.15 * n3.g + 0.32 * (0.6 - r));
    float alive = smoothstep(life * 1.24 - 0.24, life * 1.24 + 0.02, holdout);
    // 골은 희게 이글거리고 불거진 덩이는 먼저 식어 그을음이 된다.
    float heat = saturate(1.00 - 1.25 * life - 0.40 * r * r + 1.45 * n2.b + 1.10 * n3.b);
    float a = body * alive * (1.0 - smoothstep(0.80, 1.0, life));
    float3 soot = float3(0.030, 0.020, 0.015) * saturate(0.6 + 2.0 * n3.r - 0.3 * q.y);
    float3 c = lerp(soot, Ember(heat), smoothstep(0.10, 0.34, heat));
    float dense = a * lerp(0.62, 1.0, smoothstep(0.10, 0.40, heat));
    float flash = exp(-dot(p, p) * 7.0) * exp(-age * 26.0);
    return float4(c * dense + float3(3.4, 2.3, 1.15) * 1.05 * flash, saturate(dense + 0.3 * flash));
}

// ── 달아오른 무기 ─────────────────────────────────────────
// A = 처음(0)에서 끝(1), 선에서 잰 거리(px), 길이, 씨앗. B = 바닥 y, 세기, 종류(0 활대, 1 시위, 2 칼날). C.x = 몸에 가린 만큼 옅게
float4 LimbPS(VSOut i) : COLOR0
{
    float cover = Cover(i.World, i.B.x) * i.C.x;
    clip(cover - 0.004);
    float s = i.A.x, d = i.A.y, along = s * i.A.z, seed = i.A.w, level = i.B.y, kind = i.B.z;
    float3 flow = Noise(float3(along * 0.0085 - Time * 0.42, d * 0.011, seed * 5.0 + Time * 0.10));
    float3 lick = Noise(float3(along * 0.0210 - Time * 0.85, d * 0.026 + flow.r * 0.6, seed * 9.0 + Time * 0.22));
    float off = abs(d + (kind < 0.5 ? 2.2 * lick.r * level : 0.0));
    float ends = kind < 0.5 ? smoothstep(-0.05, 0.10, s) * smoothstep(1.05, 0.90, s) : kind < 1.5 ? 1.0 : smoothstep(1.02, 0.86, s);
    // 심: 쇳물이 흐르듯 밝고 어두운 데가 활대를 타고 옮겨 다닌다.
    float wide = kind < 0.5 ? 0.9 + 1.3 * level : kind < 1.5 ? 0.55 + 0.5 * level : 1.2 + 1.0 * level;
    float run = saturate(0.55 + 2.3 * flow.g + 1.2 * lick.g);
    float core = exp(-pow(off / wide, 2.0)) * (kind < 1.5 && kind > 0.5 ? 0.9 : run);
    float3 c = Ember(saturate(0.50 + 0.42 * level + 0.7 * lick.b)) * core * (0.45 + 0.85 * level);
    // 둘레로 번지는 빛과, 바람에 쓸리듯 떨어져 나가는 가는 불결
    float spread = kind < 0.5 ? 3.0 + 6.5 * level : kind < 1.5 ? 1.6 + 2.6 * level : 3.0 + 4.0 * level;
    c += float3(1.05, 0.20, 0.024) * exp(-off / spread) * (0.07 + 0.34 * level) * (0.7 + 1.2 * flow.b);
    float wisp = smoothstep(0.06, 0.30, lick.g + 0.7 * flow.r + 0.10 - off / (kind < 0.5 ? 34.0 : 60.0)) * exp(-off / 9.0) * level;
    c += Ember(saturate(0.58 + 0.5 * lick.b - off / 40.0)) * wisp * (kind < 0.5 ? 0.42 : 0.12);
    return float4(c, saturate(0.30 * core * level)) * ends * cover;
}

// ── 굴절(Distortion.fx 의 왜곡 지도: 네 채널 = +x, −x, +y, −y) ─────────
float4 Push(float2 push) { return float4(max(push.x, 0.0), max(-push.x, 0.0), max(push.y, 0.0), max(-push.y, 0.0)); }

float4 CutBendPS(VSOut i) : COLOR0
{
    float s = i.A.x, d = i.A.y, seed = i.A.w, age = i.B.y, burst = i.B.z, charge = i.B.w;
    clip(age);
    float cover = Cover(i.World, i.B.x) * i.C.z;
    clip(cover - 0.004);
    float taper = pow(saturate(sin(3.14159 * s)), 0.62);
    float3 n = Noise(float3(s * i.A.z * 0.013, d * 0.020, seed * 5.0));
    float side = d / (abs(d) + 3.5);    // 선 위에서 갑자기 뒤집히면 그림이 찢긴 종이처럼 뜯긴다
    // 금 양쪽의 공기가 서로 반대로 어긋난다. 터지면 바깥으로 크게 밀린다.
    float slit = side * exp(-abs(d) / 9.0) * (1.5 * exp(-age * 9.0) + 0.55 + 0.9 * charge) * smoothstep(0.0, 0.020, age) * step(burst, 0.0);
    float blow = burst < 0.0 ? 0.0 : side * exp(-pow((abs(d) - 12.0 - burst * 170.0) / 15.0, 2.0)) * exp(-burst * 6.5) * 3.6;
    return Push((i.C.xy * (slit + blow) + n.xy * 0.45 * exp(-abs(d) / 20.0)) * taper * cover);
}

// 터지며 퍼지는 바람. A.xy = 한가운데에서 잰 자리(바닥 반지름 1), A.z = 지난 시간, A.w = 세기
float4 BlastBendPS(VSOut i) : COLOR0
{
    float r = length(i.A.xy);
    clip(1.0 - r);
    float front = 1.0 - exp(-i.A.z * 7.5);
    float ring = exp(-pow((r - 0.92 * front) / (0.05 + 0.10 * front), 2.0)) - 0.6 * exp(-pow((r - 0.92 * front + 0.17) / 0.10, 2.0));
    float2 away = i.A.xy / max(r, 0.02) * float2(1.0, 0.5);
    return Push(away * ring * i.A.w * smoothstep(1.0, 0.86, r));
}

technique Cut { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL CutPS(); } };
technique Scar { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL ScarPS(); } };
technique Scorch { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL ScorchPS(); } };
technique Lane { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL LanePS(); } };
technique Blast { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL BlastPS(); } };
technique Limb { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL LimbPS(); } };
technique Spark { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL SparkPS(); } };
technique Smoke { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL SmokePS(); } };
technique Trail { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL TrailPS(); } };
technique CutBend { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL CutBendPS(); } };
technique BlastBend { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL BlastBendPS(); } };

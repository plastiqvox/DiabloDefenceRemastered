// 회오리(2026-12-04 사용자 "바람 마법 그래픽 제대로 구현하자" — WindVolumeArt). 회오리 하나 = 바닥에 선 판 하나(입체 불 VolumeFire.fx 와 같은 판·가림 방식).
// 2026-12-06 네 번째 판(사용자 참고 그림 — 회색 연기 회오리): 위로 넓어지는 원뿔을 따라 오르는 연기 고리 띠가 겹겹이 쌓이고, 반투명 연기 원뿔·꼭대기 구름·발밑 흙먼지 구름(FunnelPS 머리말).
//  지난 판들: ① 먼지 부피(회백 삼각형) ② 짙은 흙기둥 + 연기 덩이(연기 기둥) ③ 파란 빛 줄기 고리(형광처럼 떠 회색 연기로).
//  도는 빠르기는 높이·반지름마다 같게 — 다르게 주면 그 차이에 판 시간(수백 초)이 곱해져 꼬임이 쌓여 줄무늬·동심원이 됐다.
// Vortex 기법 = 볼텍스 장판: 바닥에 납작하게 깔린 나선 팔(로그 나선)이 돌며 가운데로 빨려 든다(같은 빛 바람 색).
// Debris 기법 = 휘말려 도는 잔해 조각(자리·회전은 WindVolumeArt 가 계산 — 셰이더는 색·빛·가림만, 잔해는 빛 지도를 곱한다).
// 가림: 방 메시 깊이(꼭짓점 — VolumeFire.fx 와 같은 식), 앞에 선 유닛·벽은 바닥 y 버퍼.
// 꼭짓점 색: r = 씨앗, a = 세기(나타남·사라짐). 모양 값은 회오리마다 매개변수로(즉시 그리기).
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

#define TAU 6.2831853

float4x4 MatrixTransform;
float Time;
float Depth3D, IsoN, IsoH16;
float2 Camera, ViewSize;
float Occlude, Lit;
float FootY;          // 이 회오리의 바닥 y(월드 px) — 이보다 앞(아래)에 선 것은 회오리 앞에 있다

// 회오리 하나(월드 px): 판 크기, 판 안 발 자리(Tex.y), 높이·아래·위 반지름, 꼭대기가 옆으로 쏠린 거리, 도는 빠르기(rad/s), 뒤쪽 옅게(0..1 — 몸을 두른 막), 솟음(0..1)
float2 QuadSize;
float FootT;
float Height, RBottom, RTop, Sway, Spin, BackFade, Rise, Skirt, Density, Lean;
// 먹구름(Storm 0/1 — 토네이도: 짙은 몸통·옅은 고리·꼭대기 덮개 없음·어두운 색), 번개 번쩍임(Flash 0..1 — 연기가 푸르게 밝아짐), 옅은 바람결(Pale 0..1 — 트위스터: 밝고 투명, 꼭대기 덮개 없음), 빈 원통(Hollow 0..1 — 허리케인·볼텍스 둘레 막: 몸통 연기 대신 가장자리 벽만 비쳐 보이는 투명 통),뜬 먹구름(Cloud 0/1 — 볼텍스: 깔때기 없이 높이 Height 에 떠서 천천히 도는 구름만)
float Storm, Flash, Pale, Hollow, Cloud;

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

texture LightTexture;
sampler2D LightSampler : register(s3) = sampler_state
{
    Texture = <LightTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

// 그리기 직전 화면 사본(볼텍스 장판이 있을 때만 — WindVolumeArt): 방 밖 빈 공간(새까맘)을 가려 장판이 거기 번지지 않게
float HasScene;
texture SceneTexture;
sampler2D SceneSampler : register(s4) = sampler_state
{
    Texture = <SceneTexture>;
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
    o.Color = color;
    o.Tex = uv;
    return o;
}

bool HiddenAt(float2 world, float footY)
{
    if (Occlude < 0.5) return false;
    float4 g = tex2Dlod(GroundSampler, float4((world - Camera) / ViewSize, 0, 0));
    if (g.a < 0.5) return false;
    float groundY = (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
    return groundY > footY + 2.0;
}

bool Hidden(float2 world) { return HiddenAt(world, FootY); }

float Noise3(float3 q)
{
    float3 warp = tex3Dlod(NoiseSampler, float4(q * 0.4, 0)).rgb - 0.5;
    q += warp * 0.7;
    return tex3Dlod(NoiseSampler, float4(q * 0.55, 0)).r * 0.55
         + tex3Dlod(NoiseSampler, float4(q * 1.3, 0)).g * 0.30
         + tex3Dlod(NoiseSampler, float4(q * 2.7, 0)).b * 0.15;
}

// 잔해 색 × 빛 지도. 표시 색 구간(HdrScene.ToDisplay 뒤)이라 빛을 대략 감마로 올려 곱한다
float3 Shade(float3 col, float2 world)
{
    if (Lit < 0.5) return col * 0.8;
    float3 light = tex2Dlod(LightSampler, float4((world - Camera) / ViewSize, 0, 0)).rgb;
    return col * pow(saturate(light * 0.95 + 0.07), 0.4545);
}


// ── 깔때기 — 2026-12-06 네 번째 판(사용자 참고 그림 "이런 느낌이면 좋겠는데": 회색 연기 회오리 — 연기 고리 띠가 위로 넓어지며 겹겹이 쌓이고, 꼭대기는 짙은 구름, 발밑은 흙먼지 구름, 둘레에 잔해 점) ──
//  지난 판들: ① 먼지 부피(위가 벌어진 회백 삼각형) ② 짙은 흙기둥 + 연기 덩이(연기 기둥) ③ 파란 빛 줄기 고리(참고 그림 1 — 다음에 "파란 형광이지 않아도 돼").
//  이제 ③의 고리 구조에 연기 재질: 원뿔(r ∝ t^1.15, 밑동 뾰족)을 따라 오르며 커지는 등각 타원 고리 RINGS 개가 굵고 부드러운 연기 띠 — 3D 잡음으로 가장자리가 해지고,
//  띠마다 위 가장자리가 밝고 아래가 어두워(층 음영) 겹겹이 쌓인 고리로 읽히며, 잡음 무늬가 고리를 따라 돌아 회전이 보인다. 사이는 반투명 회색 연기 원뿔(왼쪽 앞 밝음)이 채우고,
//  꼭대기엔 짙은 구름 덩이, 발밑엔 흙먼지 구름. 스스로 빛나지 않는 회색(방 빛을 받음, 어두운 데서도 묻히지 않게 바탕 빛을 조금). 섞기는 보통 알파(밀도 합 → 덮임).
//  Density = 세기 배율, BackFade = 뒤 반 옅게(사이클론 아머 — 주인공이 보이게).
static const float3 SmokeDark = float3(0.24, 0.24, 0.26);
static const float3 SmokeMid = float3(0.50, 0.50, 0.52);
static const float3 SmokeLight = float3(0.82, 0.82, 0.84);
// 볼텍스 장판도 같은 회색 바람
static const float3 WindDeep = float3(0.40, 0.40, 0.42);
static const float3 WindPale = float3(0.80, 0.80, 0.82);

// 방 빛을 받되 바탕 빛을 조금(어두운 데서도 회오리가 묻히지 않게) — 표시 색 구간이라 빛을 대략 감마로 올려 곱한다
float3 WindLit(float3 col, float2 world)
{
    if (Lit < 0.5) return col * 0.85;
    float3 light = tex2Dlod(LightSampler, float4((world - Camera) / ViewSize, 0, 0)).rgb;
    return col * (0.35 + 0.7 * pow(saturate(light * 0.95 + 0.07), 0.4545));
}

#define RINGS 12
#define RINGS_PALE 18   // 트위스터는 고리를 촘촘히(2026-12-06 사용자 "감긴 부분이 띠 형상으로 보인다 — 좀 더 촘촘하게")

float Hash1(float x) { return frac(sin(x * 12.9898) * 43758.5453); }

// 깔때기 축의 가로 자리(발 = 0) — 2026-12-06 사용자 "회오리 위와 아래가 어긋나는 모양이면 좋겠어" → "프레임마다 어긋남이 다르게": 발은 맞는 자리에 두고
//  기울기(Lean × 높이, 부호 = 기울어진 쪽 — 세기가 숨 쉬듯 변함) + 좌우 흔들림(반대쪽까지 넘나듦) + 밑에서 위로 타고 오르는 물결(밧줄처럼 꿈틀) — 빠르기가 다른 셋이 겹쳐 매 순간 어긋남이 다르다.
//  (처음엔 기울기·S 자 휨이 천천히만 변해 거의 같은 모양으로 굳어 보였다.) Sway = 기존 흔들림. WindVolumeArt.AxisX 와 같은 식(잔해가 몸을 따라감)
float AxisX(float t, float seed)
{
    float L = Lean * Height;
    float lean = L * (0.6 + 0.4 * sin(Time * 1.3 + seed));
    float swing = L * 0.6 * sin(Time * 1.9 + seed * 1.7);
    float wave = L * 0.35 * sin(t * 5.5 - Time * 4.0 + seed) * t;
    return Sway * t * t + (lean + swing) * pow(max(t, 0.0001), 1.6) + wave;
}

// 연기 고리 띠 하나(가로 반지름 r, 세로 ry — q 는 고리 가운데 기준 px). 밀도를 dens 에, 밀도 × 밝기(0 그늘 · 1 빛)를 lum 에 더한다.
// headA = 무늬가 도는 각(시간에 따라 줄어듦 — 잔해와 같은 쪽), k = 고리 번호(무늬 씨앗), backDim = 뒤 반 세기
void RingSmoke(float2 q, float r, float ry, float headA, float k, float backDim, inout float dens, inout float lum)
{
    r = max(r, 1.0);
    ry = max(ry, 0.5);
    float2 u = float2(q.x / r, q.y / ry);
    float len = max(length(u), 0.001);
    float2 gv = float2(u.x / r, u.y / ry);
    float grad = max(length(gv) / len, 0.0001);                         // 픽셀 하나에 len 이 변하는 양 — 두께를 픽셀로 고르게
    float wpx = (2.0 + 0.16 * r * (1.0 - 0.85 * Hollow)) * (1.0 - 0.4 * step(0.5, Pale));                // 굵은 연기 띠(빈 원통은 가는 바람결 — 굵으면 큰 반지름 고리들이 겹쳐 속이 뿌옇게 덮였다). 트위스터는 고리가 촘촘한 만큼 띠를 가늘게 — 굵으면 겹쳐 결 없는 덩어리가 됐다
    float dist = (len - 1.0) / grad / wpx;
    if (abs(dist) > 2.6) return;
    float th = atan2(u.y, u.x);
    float flow = th - headA;
    float n = Noise3(float3(cos(flow) * 0.45, sin(flow) * 0.45, k * 0.37 + dist * 0.12));
    float band = exp(-dist * dist) * smoothstep(0.25, 0.65, n + 0.25 * (1.0 - abs(dist)));   // 가장자리가 해진 띠
    float front = u.y < 0.0 ? 1.0 : backDim;                              // 앞 = 아래 반(보는 쪽)
    // 층 음영: 띠의 위 가장자리가 밝고 아래가 어둡다(바깥 = 앞 반에선 아래, 뒤 반에선 위)
    float ny = gv.y / max(length(gv), 0.0001);
    float upEdge = clamp(dist * ny, -1.0, 1.0);
    float shade = saturate(0.5 + 0.45 * upEdge + 0.25 * (n - 0.5) - 0.2 * u.x);   // 왼쪽 앞 빛
    float d = band * front;
    dens += d;
    lum += d * shade;
}

float4 FunnelPS(VSOut i) : COLOR0
{
    float seed = i.Color.r * 37.0;
    float strength = i.Color.a;
    float x = (i.Tex.x - 0.5) * QuadSize.x;
    float up = (FootT - i.Tex.y) * QuadSize.y;          // 발 위 높이(px)
    if (Hidden(i.World)) return float4(0, 0, 0, 0);
    float h = max(Height * Rise, 1.0);
    float backDim = 0.55 * (1.0 - BackFade);
    float dens = 0.0, lum = 0.0;

    // 뜬 먹구름(볼텍스 — 2026-12-06 사용자 "볼텍스는 원통 회오리는 제거하되 잔해만 돌고, 위에 구름이 있고 천둥을 치게"):
    // 높이 Height 에 등각으로 눌린 구름 덩이 — 잡음 무늬가 천천히 돌아 소용돌이치고, 위는 빛 받아 밝고 아래(땅 쪽)는 짙다. 벼락은 WindVolumeArt.BuildStorm 이 따로.
    if (Cloud > 0.5)
    {
        float2 c = float2(x, up - Height) / float2(RTop * 1.15 + 6.0, RTop * 0.35 + 6.0);
        float cd = length(c);
        if (cd < 1.4)
        {
            float ca = Time * Spin * 0.08 + seed;                                   // 천천히 도는 무늬
            float2 cr = float2(c.x * cos(ca) - c.y * sin(ca), c.x * sin(ca) + c.y * cos(ca));
            float n = Noise3(float3(cr * 0.9 + seed, Time * 0.15));
            float n2 = Noise3(float3(cr * 2.4 + seed * 3.0, Time * 0.25));
            float b = smoothstep(1.25, 0.45, cd + (n - 0.5) * 0.7 + (n2 - 0.5) * 0.25) * 1.4 * Rise;
            dens += b;
            lum += b * saturate(0.2 + 0.45 * n2 - 0.35 * c.y);
        }
    }

    // 몸통: 반투명 회색 연기 원뿔(위로 흐르는 결, 왼쪽 앞 밝음)
    float t0 = saturate(up / h);
    if (Cloud < 0.5 && up > -1.0 && up < h * 1.05)
    {
        float r0 = max(RBottom + (RTop - RBottom) * pow(max(t0, 0.0001), 1.15), 1.0);
        float dx = x - AxisX(t0, seed);
        float e = abs(dx) / r0;
        if (e < 1.1)
        {
            float ang = asin(clamp(dx / r0, -1.0, 1.0)) - Time * Spin * 0.4 + seed;
            float n = Noise3(float3(cos(ang) * 0.3, sin(ang) * 0.3, t0 * 1.4 - Time * 0.8 + seed * 0.1));
            float fade = smoothstep(0.0, 0.06, t0) * (1.0 - smoothstep(0.85, 1.05, t0));
            float b = smoothstep(1.1, 0.55, e) * (0.35 + 0.65 * n) * fade * 0.55 * (1.0 + Storm * (1.2 + 1.8 * (1.0 - t0)));   // 먹구름은 몸통이 짙고 가는 꼬리도 또렷
            // 빈 원통: 속은 거의 비치고 가장자리(통 벽을 비스듬히 보는 자리)만 짙다 — 유리 통처럼(2026-12-06 사용자 "캐릭터 위로 투명 원통이 있는 것처럼")
            float wall = (smoothstep(0.55, 0.97, e) * smoothstep(1.1, 0.98, e) * 0.9 + 0.015) * (0.45 + 0.55 * n) * fade;
            b = lerp(b, wall, Hollow);
            dens += b;
            lum += b * saturate(0.35 - 0.3 * dx / r0 + 0.2 * n + 0.3 * Hollow);
        }
    }

    // 고리: 오르며 커지는 연기 띠
    // 옅은 바람결(트위스터)은 고리 수를 늘리고 오르는 빠르기를 거의 같게 — 빠르기가 제각각이면 고리끼리 몰렸다 벌어져 띠 사이 틈이 보였다
    float rise = Time * 0.22;
    float pale = step(0.5, Pale);
    float rings = lerp(RINGS, RINGS_PALE, pale);
    float jit = 0.3 * (1.0 - 0.85 * pale);
    if (Cloud < 0.5) [loop] for (int k = 0; k < RINGS_PALE; k++)
    {
        if (k >= rings) break;
        float hk = Hash1(k * 1.37 + seed);
        float t = frac((k + hk * 0.5 * (1.0 - 0.8 * pale)) / rings + rise * (1.0 - 0.5 * jit + jit * hk));
        float r = (RBottom + (RTop - RBottom) * pow(max(t, 0.0001), 1.15)) * (0.94 + 0.12 * hk);
        float cx = AxisX(t, seed);
        float tilt = 0.12 * sin(Time * (0.9 + hk) + k * 1.9 + seed);            // 고리 면이 기울며 흔들림
        float2 q = float2(x - cx, up - t * h);
        q.y -= q.x * tilt;
        float headA = -Time * Spin * (0.6 + 0.3 * hk) + hk * TAU;
        float fade = smoothstep(0.0, 0.1, t) * (1.0 - smoothstep(0.86, 1.0, t));
        float d0 = dens;
        float l0 = lum;
        RingSmoke(q, r, r * (0.3 + 0.2 * Hollow) + 1.5, headA, k + seed, backDim, dens, lum);   // 빈 원통은 바닥처럼 납작한 등각 고리
        float ringK = fade * (1.0 - 0.55 * Storm * (1.0 - t)) * (1.0 - 0.55 * Hollow) * (1.0 - 0.2 * pale);                // 먹구름은 고리 띠가 옅다(매끈한 구름 몸) — 위로 갈수록 또렷해져 꼭대기까지 고리가 보인다. 트위스터는 고리가 많아 하나하나 조금 옅게
        dens = d0 + (dens - d0) * ringK;
        lum = l0 + (lum - l0) * ringK;
    }

    // 빈 원통 테: 바닥·꼭대기 고정 고리(가는 테 — 통의 위아래 끝이 읽히게, 덮개는 아님)
    if (Hollow > 0.01)
    {
        [unroll] for (int e2 = 0; e2 < 2; e2++)
        {
            float te = e2 == 0 ? 0.02 : 0.97;
            float re = RBottom + (RTop - RBottom) * pow(te, 1.15);
            float d0 = dens;
            float l0 = lum;
            RingSmoke(float2(x - AxisX(te, seed), up - te * h), re, re * 0.5 + 1.5, -Time * Spin * 0.5 + e2 * 2.0, 40 + e2 + seed, backDim, dens, lum);
            float rimK = Hollow * (e2 == 0 ? 0.5 : 0.35) * Rise;
            dens = d0 + (dens - d0) * rimK;
            lum = l0 + (lum - l0) * rimK;
        }
    }

    // 꼭대기 구름: 짙은 회색 덩이(넓게 퍼짐 — 잡음으로 해짐). 토네이도(먹구름)·트위스터(옅은 바람결)는 없다 — 고리가 꼭대기까지 그대로 보이게
    // (2026-12-06 사용자 "토네이도 위가 구름이 덮인 것처럼 — 소용돌이가 위에 그대로 보이는 게 낫겠다" → 나선 원판도 뚜껑처럼 보여 "토네이도·트위스터는 위에 덮는 거 빼자")
    if (Storm < 0.5 && Pale < 0.5)
    {
        float2 c = float2(x - AxisX(1.0, seed), up - h * 0.98) / float2(RTop * 1.35 + 4.0, RTop * 0.5 + 4.0);
        float cd = length(c);
        if (cd < 1.3)
        {
            float n = Noise3(float3(c * 0.5 + seed, Time * 0.25));
            float b = smoothstep(1.2, 0.3, cd + (n - 0.5) * 0.8) * 0.9 * Rise;
            dens += b;
            lum += b * saturate(0.25 + 0.35 * n - 0.15 * c.y);
        }
    }

    // 발밑 흙먼지 구름(등각 바닥 — 세로 반)
    if (Skirt > 0.5)
    {
        float2 g = float2(x / Skirt, up / (Skirt * 0.5));
        float gd = length(g);
        if (gd < 1.3)
        {
            float ga = atan2(g.y, g.x) - Time * Spin * 0.4 + seed;
            float n = Noise3(float3(cos(ga) * gd * 0.5, sin(ga) * gd * 0.5, Time * 0.3 + seed * 0.1));
            float b = smoothstep(1.2, 0.2, gd + (n - 0.5) * 0.9) * 0.6 * Rise;
            dens += b;
            lum += b * saturate(0.3 + 0.4 * n);
        }
    }

    float raw = dens;
    dens *= Density * (1.0 - 0.5 * Pale) * (1.0 + 0.6 * Storm);           // 옅은 바람결은 덜 덮고, 먹구름은 더 덮는다
    float a = 1.0 - exp(-dens * 1.6);                                    // 밀도 합 → 덮임
    float l = lum / max(raw, 0.0001);                                     // 밀도 가중 평균 밝기
    float3 col = l < 0.5 ? lerp(SmokeDark, SmokeMid, l * 2.0) : lerp(SmokeMid, SmokeLight, l * 2.0 - 1.0);
    col *= 1.0 - 0.5 * Storm * (1.0 - 0.7 * l);                          // 먹구름: 속은 짙은 잿빛, 빛 받는 가장자리는 밝은 잿빛(다 어둡게 하면 바닥 그림자처럼 보였다)
    col = lerp(col, SmokeLight * 1.05, max(Pale * 0.7, Hollow * 0.45));                        // 옅은 바람결: 밝게(2026-12-06 사용자 "트위스터 색을 좀 더 옅게 — 너무 연기 같음")
    col = WindLit(col, i.World);
    col += Flash * float3(0.08, 0.11, 0.18) * saturate(dens);                // 번개 번쩍임: 몸 안이 살짝 푸르게(더 세게 하면 구름 전체가 파랗게 물들었다)
    return float4(col * a, a) * strength;
}

// 바닥 무늬 가림: 그 픽셀의 바닥 y 가 무늬 자리(= 화면 y — 바닥에 누운 무늬라)와 다르면 벽 앞면·앞에 선 유닛·철창이다 — 그리지 않는다
// (깔때기처럼 발 y 하나로 가리면 벽 가장자리에 깔린 장판이 벽 앞면 위까지 칠해졌다)
bool FloorHidden(float2 world)
{
    if (Occlude < 0.5) return false;
    float4 g = tex2Dlod(GroundSampler, float4((world - Camera) / ViewSize, 0, 0));
    if (g.a < 0.5) return false;
    float groundY = (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
    return abs(groundY - world.y) > 4.0;
}

// ── 볼텍스(바닥 소용돌이) — 판 = 바닥 타원(가로 2R · 세로 R), Tex 가운데가 장판 가운데 ──
float4 VortexPS(VSOut i) : COLOR0
{
    float seed = i.Color.r * 37.0;
    float strength = i.Color.a;
    float2 g = float2(i.Tex.x * 2.0 - 1.0, i.Tex.y * 2.0 - 1.0);
    float d = length(g);
    if (d > 1.05) return float4(0, 0, 0, 0);
    if (FloorHidden(i.World)) return float4(0, 0, 0, 0);
    float th = atan2(g.y, g.x);
    // 로그 나선 팔 셋: 각 − 반지름의 로그 — 가운데로 감겨 든다
    float spin = Spin;   // 반지름마다 다르게 주면 판 시간이 곱해져 감김이 수백 바퀴 쌓여 동심원이 됐다 — 감김은 log 항만
    float a = th - Time * spin + 1.8 * log(d + 0.06) + seed;
    float arms = 0.5 + 0.5 * cos(a * 3.0);
    // 반지름 + 시간 = 빨려 드는 흐름. 표본 범위를 크게 주면 반지름 방향으로 잡음이 되풀이돼 동심원 물결로 보였다 — 텍스처 한 주기 안쪽으로
    float n = Noise3(float3(cos(a) * d * 0.45, sin(a) * d * 0.45, d * 0.45 + Time * 0.4 + seed * 0.1));
    float dens = smoothstep(0.42, 0.78, arms * 0.6 + n * 0.5);   // 팔이 잡음보다 크게 — 나선이 읽히게
    dens *= smoothstep(1.02, 0.7, d) * smoothstep(0.03, 0.18, d);
    float rd = (d - 0.9) / 0.1;
    float rim = exp(-rd * rd) * smoothstep(0.4, 0.7, n);   // 바깥 테두리 — 판정 경계가 읽히게
    float s = saturate(dens * 0.85 + rim * 0.4);
    // 2026-12-06 깔때기와 같은 회색 바람(방 빛을 받음)
    float3 c = WindLit(lerp(WindDeep, WindPale, saturate(arms * 0.5 + n * 0.5 - d * 0.3)), i.World);
    // 방 밖 빈 공간(벽 아래 등)은 바닥 y 버퍼가 비어 바닥으로 여겨진다 — 그리기 직전 화면이 새까만 자리는 지운다.
    // (흙먼지 판에선 빛 세기로 지웠는데, 빈 공간에도 횃불 빛 지도가 깔려 빛 바람 판에선 파란 빛이 번져 남았다)
    if (HasScene > 0.5)
    {
        float3 sc = tex2Dlod(SceneSampler, float4((i.World - Camera) / ViewSize, 0, 0)).rgb;
        s *= smoothstep(0.004, 0.02, dot(sc, float3(0.3, 0.59, 0.11)));
    }
    return float4(c * s, s) * strength;
}

// ── 잔해(2026-12-05 사용자 "드루이드 스킬 참고 — 잔해") — 회오리에 휘말려 도는 돌 조각·흙덩이·마른 잎. 조각 하나 = 작은 회전 사각(한 번에 모아 그림).
// 꼭짓점 색: r = 밝기, g = 발까지 높이(px / 255 — 앞에 선 유닛 가림), b = 종류(0 돌·흙 · 0.5 빗줄기 · 1 잎), a = 세기. 먼지와 같이 빛 지도를 곱한다(빗줄기는 바탕 빛을 더 받아 어두운 데서도 보임).
static const float3 Stone = float3(0.30, 0.27, 0.23);
static const float3 LeafDry = float3(0.44, 0.31, 0.16);
static const float3 LeafOld = float3(0.32, 0.34, 0.17);
static const float3 Rain = float3(0.62, 0.68, 0.78);

float4 DebrisPS(VSOut i) : COLOR0
{
    if (HiddenAt(i.World, i.World.y + i.Color.g * 255.0)) return float4(0, 0, 0, 0);
    if (i.Color.b > 0.25 && i.Color.b < 0.75)                                  // 빗줄기(2026-12-06 사용자 "원통 안에서 벼락과 비가 내리게") — 옅은 푸른 회색
    {
        float3 rc = Rain * (0.8 + 0.3 * i.Color.r);
        rc = WindLit(rc, i.World);                                              // 바탕 빛 0.35 — 어두운 데서도 보임
        return float4(rc * i.Color.a, i.Color.a);
    }
    float3 c = i.Color.b > 0.5 ? lerp(LeafDry, LeafOld, frac(i.Color.r * 7.0)) : Stone;
    c *= 0.7 + 0.45 * i.Color.r;
    c = Shade(c, i.World);
    float a = i.Color.a;
    return float4(c * a, a);
}

technique Debris
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL DebrisPS();
    }
}

technique Funnel
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL FunnelPS();
    }
}

technique Vortex
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL VortexPS();
    }
}

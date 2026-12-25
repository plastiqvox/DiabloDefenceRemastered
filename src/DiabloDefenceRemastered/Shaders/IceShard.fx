// 얼음 결정 3D(2026-12-01 블리자드 조각에서 시작, 2026-12-24 모든 얼음 주문이 같은 재질 — IceShardMesh). 정점 = 등각 공간 (Tx, Ty, Z)(하위 칸 단위, 방 메시와 같음).
// 화면·깊이는 RoomMesh.fx 와 같은 식이라 방 메시(벽·기둥)가 깊이로 조각을 가린다(깊이는 읽기만). 유닛은 바닥 y 버퍼로 가린다 — 결정 발밑보다 앞에 선 몸 뒤로 들어간다.
// 빛 곱한 뒤(7층)에 그리므로 빛은 여기서 직접: 면 법선으로 위쪽 주광 + 시선 반사 + 가장자리 프레넬.
// 두 번 그린다: 먼저 뒷면(BackFaces = 1 — 앞면 너머로 비치는 반대쪽 모서리), 다음 앞면. 볼록한 조각이라 이 순서면 반투명이 맞게 겹친다.
// 재질(2026-12-24 사용자 "진짜 얼음 같은 느낌, 더 반투명하게, 물기도"): 몸에 색을 칠하면 색유리 조각이 된다. 몸은 거의 비우고
//  화면 사본(SceneTexture)을 휘어 비춘 뒤 두꺼운 만큼 붉은 빛을 빼 청록을 얻는다. 형태는 속의 뿌연 심(기포·금)과 겉의 물막(반짝임·비친 주변)이 드러낸다.
//  면 법선(Nrm)과 녹아 둥글어진 법선(Round)을 섞어 깎인 면은 남기고 모서리는 무르게 한다. 날은 모서리 거리(Edge)로 긋는다.
//  금·기포는 결정 자체 좌표(Local — 월드 크기 그대로라 작은 조각에 잔무늬가 끓지 않는다)의 3D 잡음.
// 바닥 서리(Frost 기법): 착지·폭발 자리의 돌바닥에 성에가 끼었다가 갈라진 조각부터 녹고, 녹은 자리는 잠깐 젖어 있다. 빛 곱한 뒤라 사본 밝기를 빛 대신 써서(어두운 곳은 어둡게) 차갑게 밝힌다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 ToClip;      // 월드 px → 클립
float IsoN;           // 하위 칸 수 N
float IsoH16;         // H + 16
float BackFaces;      // 1 = 뒷면만, 0 = 앞면만
float SelfLight;      // 스스로 내는 냉기 빛(날아가는 탄 1, 떨어지는 블리자드 조각은 낮게)
float HasScene;       // 1 = SceneTexture(화면 사본) 있음
float2 RefractUv;     // 굴절 1px 의 화면 UV
float2 Camera, ViewSize;
float Occlude;        // 1 = 바닥 y 버퍼로 가림
float Time;           // 스테이지 초 — 겉의 물막이 흐른다
float HasFog;         // 1 = 밑동이 잠길 냉기 안개(ColdFog.fx 의 Field) 있음

texture SceneTexture;
sampler2D SceneSampler : register(s1) = sampler_state
{
    Texture = <SceneTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
texture GroundTexture;
sampler2D GroundSampler : register(s2) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
texture FogTexture;
sampler2D FogSampler : register(s3) = sampler_state
{
    Texture = <FogTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

// 등각 카메라 쪽(화면 공식에서 자리가 안 바뀌는 방향 — RoomMesh.fx 패럴랙스 시선과 같음)
static const float3 ViewDir = float3(0.6123724, 0.6123724, 0.5);
// 주광: 화면 왼쪽 위·위에서
static const float3 KeyDir = float3(-0.66, 0.16, 0.73);
// 반대편(화면 오른쪽)에서 드는 약한 빛과 시선의 가운데
static const float3 BackHalf = float3(0.795, -0.053, 0.604);
// 얼음 색: 두꺼운 속 → 몸 → 얇은 곳 → 깎인 날
static const float3 Deep = float3(0.010, 0.050, 0.085), Body = float3(0.050, 0.275, 0.350), Pale = float3(0.560, 0.870, 0.930), Rime = float3(0.880, 0.970, 1.000);

// 값 잡음(0..1) — 해시 격자 8점 보간
float Hash3(float3 p)
{
    p = frac(p * 0.3183099 + 0.1);
    p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}
float VNoise(float3 x)
{
    float3 i = floor(x);
    float3 f = frac(x);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(lerp(Hash3(i), Hash3(i + float3(1, 0, 0)), f.x), lerp(Hash3(i + float3(0, 1, 0)), Hash3(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(Hash3(i + float3(0, 0, 1)), Hash3(i + float3(1, 0, 1)), f.x), lerp(Hash3(i + float3(0, 1, 1)), Hash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
}

// 화면의 이 자리에 보이는 것이 서 있는 바닥 y(월드 px). 없으면 아주 위쪽(가리지 않음).
float FrontY(float2 world)
{
    float4 g = tex2Dlod(GroundSampler, float4((world - Camera) / ViewSize, 0, 0));
    return g.a > 0.5 ? (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y : -1e5;
}

struct VSIn
{
    float3 Pos : POSITION0;
    float3 Nrm : NORMAL0;
    float3 Data : TEXCOORD0;   // x = 알파, y = 면마다 밝기 흔들림(−1..1, 1.4 = 서리 낀 면, 2 = 속이 빛나는 핵), z = 꼬리 0 → 끝 1
    float3 Local : TEXCOORD1;  // 결정 자체 좌표(금·기포 잡음)
    float3 Edge : TEXCOORD2;   // 세 모서리까지의 거리(1 = 날 하나의 폭). 한 면을 나눈 안쪽 선은 큰 값이라 보이지 않는다
    float3 Round : TEXCOORD3;  // 축에서 바깥으로 — 녹아 둥글어진 겉면의 법선
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float3 Nrm : TEXCOORD0;
    float3 Data : TEXCOORD1;
    float3 Local : TEXCOORD2;
    float3 Edge : TEXCOORD3;
    float2 Screen : TEXCOORD4;
    float3 World : TEXCOORD5;  // xy = 그려지는 자리, z = 바로 아래 바닥 y(월드 px)
    float3 Round : TEXCOORD6;
};

VSOut MainVS(VSIn i)
{
    VSOut o;
    float tx = i.Pos.x;
    float ty = i.Pos.y;
    float z = i.Pos.z;
    float ground = IsoH16 + 16.0 * (tx + ty);
    float sx = 32.0 * IsoN + 32.0 * (tx - ty);
    float sy = ground - 39.1918 * z;
    float dmin = -0.6123724 * (2.0 * IsoN + 2.0) - 3.0;
    float dinv = 1.0 / (0.6123724 * 2.0 + 1.0 - dmin);
    float d = -0.6123724 * (tx + ty) - 0.5 * z;
    o.Position = mul(float4(sx, sy, saturate((d - dmin) * dinv), 1), ToClip);
    o.Nrm = i.Nrm;
    o.Data = i.Data;
    o.Local = i.Local;
    o.Edge = i.Edge;
    o.Screen = float2(o.Position.x / o.Position.w * 0.5 + 0.5, 0.5 - o.Position.y / o.Position.w * 0.5);
    o.World = float3(sx, sy, ground);
    o.Round = i.Round;
    return o;
}

// 등각 방향 → 화면 방향(바닥 한 칸 32px 을 1 로)
float2 ToScreen(float3 v) { return float2(v.x - v.y, (v.x + v.y) * 0.5 - v.z * 1.22); }

float4 MainPS(VSOut input) : COLOR0
{
    float3 n = normalize(input.Nrm);
    float facing = dot(n, ViewDir);
    clip(BackFaces > 0.5 ? -facing : facing);
    if (Occlude > 0.5) clip(input.World.z + 4.0 - FrontY(input.World.xy));
    float alpha = input.Data.x, jitter = input.Data.y, along = input.Data.z;
    if (HasFog > 0.5)
    {
        // 안개는 결정보다 먼저 그려져 있으니, 안개 두께 안의 밑동을 비워 잠기게 한다
        float4 fog = tex2Dlod(FogSampler, float4((float2(input.World.x, input.World.z) - Camera) / ViewSize, 0, 0));
        float depth = 1.0 - smoothstep(0.0, max(1.0, 1.1 * fog.z / max(fog.w, 0.001)), input.World.z - input.World.y);
        alpha *= 1.0 - 0.85 * depth * (1.0 - exp(-1.7 * fog.w));
    }

    // 깎인 날: 화면 한 칸보다 가늘어지지 않게 하고, 결정이 작아지면 옅어진다
    float3 step1 = max(fwidth(input.Edge), 1e-4);
    float3 lines = 1.0 - smoothstep(0.35, 1.0 + step1, input.Edge);
    float steepest = max(step1.x, max(step1.y, step1.z));
    float edge = max(lines.x, max(lines.y, lines.z)) / (1.0 + 0.35 * steepest) * (1.0 - 0.8 * smoothstep(1.3, 3.2, steepest));   // 화면에서 한 점보다 좁은 면은 점선으로 끓는다

    if (BackFaces > 0.5)
    {
        // 반대쪽 면: 앞면 너머로 그 모서리가 비친다
        float a = 0.16 * alpha;
        return float4(Deep * a + Pale * edge * 0.30 * alpha, a);
    }

    // 녹아 둥글어진 면. 깎인 면만 쓰면 색유리 조각이 되고, 둥근 법선만 쓰면 젤리가 된다
    float3 round = normalize(input.Round);
    float3 soft = normalize(lerp(n, round, 0.50));
    float thick = saturate(dot(round, ViewDir));   // 가운데는 두껍고 가장자리는 얇다
    float3 L = input.Local;
    float broad = VNoise(L * 0.9 + 7.0);
    float fine = VNoise(L * 3.1);
    // 겉을 덮은 물막: 축을 따라 꼬리 쪽으로 흘러내리며 표면을 울렁이게 한다
    float3 film = float3(L.xy * 1.5, L.z * 0.55 + Time * 0.85);
    float f1 = VNoise(film + 3.1) - 0.5, f2 = VNoise(film * 1.7 + 23.7) - 0.5;
    float3 wet = normalize(soft + 0.85 * float3(f1, f2, -0.6 * (f1 + f2)));

    float ndl = saturate(dot(soft, KeyDir));
    float3 h = normalize(KeyDir + ViewDir);
    float rim = 1.0 - saturate(dot(wet, ViewDir));
    float fresnel = 0.05 + 0.95 * rim * rim * rim * rim;
    // 젖은 반짝임: 또렷한 점 하나와 그 둘레의 옅은 윤기, 반대편에서 든 약한 빛
    float hot = saturate(dot(wet, h));
    float gloss = pow(hot, 60.0) * 1.7 + pow(hot, 12.0) * 0.09 + pow(saturate(dot(wet, BackHalf)), 40.0) * 0.80;
    gloss = min(gloss, 1.1) * (0.22 + 0.78 * smoothstep(0.36, 0.70, fine));   // 넓은 면이 통째로 하얘지지 않게 물결을 따라 끊는다
    // 금: 넓은 잡음의 얇은 등고선. 군데군데만 보여 무늬가 되지 않는다
    float crack = (1.0 - smoothstep(0.0, 0.035 + fwidth(broad), abs(broad - 0.5))) * smoothstep(0.35, 0.65, fine);
    // 물막에 비친 주변(횃불의 주황도 여기로 들어온다)
    float3 mirror = Body;
    if (HasScene > 0.5) mirror = tex2D(SceneSampler, input.Screen + ToScreen(2.0 * dot(wet, ViewDir) * wet - ViewDir) * 70.0 * RefractUv).rgb * 1.5 + Body * 0.45;

    if (jitter > 1.5)
    {
        // 프로즌 오브의 핵: 면마다 명암이 다른 짙은 얼음이고, 가운데에서 나온 빛은 갈라진 틈과 모서리로만 샌다
        float face = Hash3(n * 3.7 + 1.3);
        float heart = pow(saturate(facing), 4.0) * smoothstep(0.40, 0.80, VNoise(normalize(L) * 4.0));
        float3 orb = lerp(Deep, Body * 1.1, saturate(0.18 + 0.95 * ndl + 0.55 * (face - 0.4)));
        orb = lerp(orb, Pale, saturate(1.5 * ndl + 0.5 * face - 1.25));
        orb += Pale * (0.30 * heart + 0.36 * crack) + Rime * (0.20 * heart + 0.40 * edge * (0.25 + 0.75 * fine) + 0.5 * gloss) + mirror * fresnel * 0.7;
        return float4(orb * alpha, 0.88 * alpha);
    }

    float tone = saturate(0.16 + 0.70 * ndl + 0.10 * jitter);
    // 맑은 얼음: 뒤가 휘어 부옇게 비치고, 두꺼운 곳일수록 붉은 빛부터 먹혀 푸르스름해진다.
    // 바닥색을 그대로 두면 누런 돌 위에서 에메랄드가 되므로 밝기만 남기고 차갑게 식힌다
    float3 clear = Body * (0.4 + tone);
    if (HasScene > 0.5)
    {
        float2 bend = ToScreen(soft) * (9.0 + 4.0 * jitter) * RefractUv;
        float3 behind = (tex2D(SceneSampler, input.Screen + bend * 0.6).rgb + tex2D(SceneSampler, input.Screen + bend).rgb + tex2D(SceneSampler, input.Screen + bend * 1.4).rgb) / 3.0;
        float lum = dot(behind, float3(0.299, 0.587, 0.114));
        clear = lerp(behind, lum * float3(0.86, 1.00, 1.08), 0.55) * 1.38 * exp(-float3(0.78, 0.24, 0.12) * (0.1 + thick)) + float3(0.012, 0.034, 0.046) * (0.5 + tone);
        // 뒤가 냉기 안개처럼 밝으면 겹친 결정이 하늘색 한 덩어리로 뭉개진다. 그런 곳에서만 깎인 면의 명암을 살린다
        float face = saturate(0.30 + 0.80 * dot(n, KeyDir) + 0.22 * jitter);
        clear *= lerp(1.0, 0.38 + 0.74 * face, smoothstep(0.26, 0.58, lum));
    }
    // 속의 뿌연 심: 얼면서 가운데로 몰린 기포. 축을 따라 실처럼 늘어지고 밑동일수록 짙다
    float threads = smoothstep(0.52, 0.82, VNoise(float3(L.xy * 4.2, L.z * 0.75) + 5.0));
    float cloud = thick * thick * smoothstep(0.38, 0.78, broad + 0.22 * (0.5 - along));
    float milk = saturate(0.34 * cloud + 0.34 * threads * thick + 0.50 * crack + 0.04);
    // 깨져 나온 거친 면: 잘게 부서진 결이 빛을 흩어 하얗고 덜 비친다
    float rough = smoothstep(1.0, 1.35, jitter) * (0.35 + 0.65 * smoothstep(0.25, 0.70, 0.55 * fine + 0.45 * broad));
    milk = saturate(milk + 0.55 * rough);
    gloss *= 1.0 - 0.6 * rough;
    float3 ice = lerp(clear, float3(0.74, 0.90, 0.96) * (0.16 + 0.70 * tone), milk);
    // 스스로 내는 냉기: 얇아지는 끝으로 갈수록 빛이 비친다
    float thin = along * along;
    ice += SelfLight * (Body * (0.08 + 0.22 * tone) + Pale * 0.20 * thin * thin);
    // 날은 빛을 받는 쪽만 하얗고 군데군데 끊긴다. 모든 모서리가 고르게 빛나면 철사로 엮은 것처럼 보인다
    float glint = edge * saturate(0.06 + 0.95 * ndl + 0.20 * thin) * (0.15 + 0.85 * smoothstep(0.30, 0.72, fine));
    float a = saturate(0.54 + 0.45 * milk + 0.40 * fresnel) * alpha;
    return float4(ice * a + (mirror * fresnel + Rime * (gloss + 0.62 * glint)) * alpha, a);
}

technique IceShard
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};

// ── 바닥 서리 ── SpriteBatch 판(바닥 원을 감싼 2R × R). 꼭짓점 색: r = 씨앗, g = 나이(0..1), a = 세기.
float4x4 MatrixTransform;

struct FrostOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Tex : TEXCOORD0;
    float2 World : TEXCOORD1;
    float2 Screen : TEXCOORD2;
};

FrostOut FrostVS(float4 position : POSITION0, float4 color : COLOR0, float2 uv : TEXCOORD0)
{
    FrostOut o;
    o.World = position.xy;
    o.Position = mul(position, MatrixTransform);
    o.Color = color;
    o.Tex = uv;
    o.Screen = float2(o.Position.x * 0.5 + 0.5, 0.5 - o.Position.y * 0.5);
    return o;
}

// 성에 무늬: x = 결(0..1), y = 조각마다 다른 값(녹는 차례), z = 조각 사이 틈까지의 거리.
// 바닥에 붙은 좌표(월드 px, 세로 2배)라 서리끼리 겹쳐도 무늬가 이어진다. FrostNova.fx 와 같은 식.
float3 FrostGrain(float2 p)
{
    p += 7.0 * (float2(VNoise(float3(p * 0.055, 3.0)), VNoise(float3(p * 0.055, 11.0))) - 0.5);
    float2 cell = p / 21.0, base = floor(cell);
    float near = 9.0, next = 9.0;
    float2 id = base, to = 0;
    for (int y = -1; y <= 1; y++)
        for (int x = -1; x <= 1; x++)
        {
            float2 c = base + float2(x, y);
            float2 v = c + float2(Hash3(float3(c, 1.0)), Hash3(float3(c, 2.0))) - cell;
            float d = dot(v, v);
            if (d < near) { next = near; near = d; id = c; to = v; }
            else next = min(next, d);
        }
    // 조각마다 방향이 다른 깃털: 줄기 하나에서 양옆으로 비스듬히 돋은 잔결
    float a = Hash3(float3(id, 5.0)) * 6.2831853;
    float2 q = float2(dot(to, float2(cos(a), sin(a))), dot(to, float2(-sin(a), cos(a)))) * 21.0;
    float barb = abs(frac((q.y - abs(q.x) * 0.85) / 3.6 + 0.35 * VNoise(float3(p * 0.21, 8.0))) - 0.5) * 2.0;
    float fern = smoothstep(0.45, 0.95, barb) * (1.0 - smoothstep(2.0, 11.0, abs(q.x))) + (1.0 - smoothstep(0.4, 1.5, abs(q.x)));
    float grain = VNoise(float3(p * 0.62, 4.0));
    return float3(saturate(fern * (0.35 + 0.8 * grain)) * 0.75 + 0.35 * smoothstep(0.5, 0.95, grain), Hash3(float3(id, 9.0)), sqrt(next) - sqrt(near));
}

float4 FrostPS(FrostOut i) : COLOR0
{
    float seed = i.Color.r * 61.0;
    float age = i.Color.g;
    float strength = i.Color.a;
    float2 P = i.Tex * 2.0 - 1.0;   // 바닥 원(반지름 1)
    float r = length(P);
    if (r >= 1.0) return float4(0, 0, 0, 0);
    if (Occlude > 0.5 && FrontY(i.World) > i.World.y + 2.0) return float4(0, 0, 0, 0);
    float3 g = FrostGrain(i.World * float2(1, 2));
    // 퍼짐(처음 0.1) → 조각마다 다른 때에 가장자리부터 녹음
    float grow = 1.0 - pow(1.0 - saturate(age / 0.1), 2.0);
    float melt = smoothstep(0.35, 1.0, age);
    float lump = VNoise(float3(P * 2.4, seed)) * 0.6 + VNoise(float3(P * 5.3, seed + 3.0)) * 0.4;
    float field = lump + 0.60 - r * 1.15 - 0.45 * melt * g.y;
    float t0 = 0.95 - 0.55 * grow + 0.55 * melt;
    float mask = smoothstep(t0, t0 + 0.16, field);
    // 녹은 자리의 물기: 돌이 조금 짙어지고 물결을 따라 빛이 맺힌다
    float shine = VNoise(float3(i.World * float2(0.11, 0.22), 6.0 + Time * 0.35));
    float soaked = smoothstep(0.40, 0.56, lump + 0.60 - r * 1.15) * smoothstep(0.30, 0.65, age) * (1.0 - smoothstep(0.72, 1.0, age)) * (1.0 - mask) * strength;
    float seam = 1.0 - smoothstep(0.02, 0.10, g.z);
    float frost = saturate(0.24 + 0.72 * g.x + 0.30 * seam + 0.25 * saturate((field - t0) * 1.6));
    float a = mask * frost * strength * (1.0 - smoothstep(0.8, 1.0, age)) * 0.80;
    // 빛 대신 사본 밝기: 비친 곳만큼 차갑게 밝음(어둠에서 하얗게 뜨지 않게)
    float3 scene = tex2D(SceneSampler, i.Screen).rgb;
    float lum = dot(scene, float3(0.299, 0.587, 0.114));
    float3 col = float3(0.74, 0.93, 1.0) * (lum * 1.9 + 0.045);
    float dark = 0.30 * soaked * (1.0 - a);
    return float4(col * a + scene * float3(0.9, 1.1, 1.2) * smoothstep(0.56, 0.80, shine) * soaked * 0.9, a + dark);
}

technique Frost
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL FrostVS();
        PixelShader = compile PS_SHADERMODEL FrostPS();
    }
};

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
float HasHero;        // 1 = 주인공의 몸과 앞뒤를 화소마다 가른다(얼음 검과 그 궤적)
float4 HeroRect;      // 주인공 칸의 왼쪽 위(월드 px)와 크기의 역수
float2 HeroFoot;      // 주인공 발밑의 바닥 y 와 발이 떠 있는 높이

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

// 주인공의 부품 번호(x, 빈 곳은 0)와 카메라 쪽 거리(y) — Hero.fx 의 Data
texture HeroTexture;
sampler2D HeroSampler : register(s4) = sampler_state
{
    Texture = <HeroTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

// 둥글게 뭉친 얼음가루의 결 — IceBladeMesh.cs 의 Cloud
texture CloudTexture;
sampler2D CloudSampler : register(s5) = sampler_state
{
    Texture = <CloudTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Wrap; AddressV = Wrap;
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

// 앞에 선 것에 가려지면 음수, 아니면 여유(px). world: xy = 그려지는 자리, z = 바로 아래 바닥 y
float Seen(float3 world)
{
    float front = Occlude > 0.5 ? FrontY(world.xy) : -1e5, seen = 100.0;
    if (HasHero > 0.5)
    {
        // 바닥 y 한 줄로는 팔과 몸통 사이에 든 검의 앞뒤를 가를 수 없다
        float2 at = (world.xy - HeroRect.xy) * HeroRect.zw;
        float4 body = tex2Dlod(HeroSampler, float4(at, 0, 0));
        float inside = step(0.0, min(min(at.x, at.y), min(1.0 - at.x, 1.0 - at.y))) * step(0.5, abs(body.x));
        float depth = 1.7320508 * (world.z - HeroFoot.x) + 0.5773503 * (world.z - world.y - HeroFoot.y);
        if (inside > 0.5) seen = depth - body.y + 0.5;
        if (abs(front - HeroFoot.x) < 1.5) front = -1e5;
    }
    return min(seen, world.z + 4.0 - front);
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
    clip(Seen(input.World));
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

// ── 냉기 궤적 ── 얼음 검이 쓸고 간 자리에 남는 찬 김(2026-12-27 프리징 스트라이크). Data = 세기, 안쪽 0 → 바깥쪽 1, 나이 0..1. Local = 지나온 길이, 씨앗, 큰 휘두르기인가.
//  바깥쪽 끝(Keen)이 실제로 베이는 거리다. 거기에 언 테가 가늘게 맺히고, 안쪽은 칼이 간 쪽으로 길게 흐르는 결을 품은 김이 흩어진다.
static const float Keen = 0.80;
static const float3 Dusk = float3(0.030, 0.130, 0.190), Chill = float3(0.165, 0.430, 0.530), Frosty = float3(0.800, 0.960, 1.000);

float4 SweepPS(VSOut i) : COLOR0
{
    clip(Seen(i.World));
    float power = i.Data.x, v = i.Data.y, age = i.Data.z;
    float s = i.Local.x, seed = i.Local.y, heavy = i.Local.z;
    float slow = 1.0 - (1.0 - age) * (1.0 - age);
    // 식은 김은 풀리면서 소용돌이친다
    float curl = VNoise(float3(s * 1.3 + 9.0, v * 3.0, seed + 1.7 * age)) - 0.5;
    float w = v + (0.05 + 0.26 * slow) * curl, along = s - 0.55 * slow;
    float broad = VNoise(float3(along * 1.3, w * 5.0, seed + 0.8 * age));
    float middle = VNoise(float3(along * 3.6 + 1.3 * curl, w * 11.0, seed + 3.0 + 1.3 * age));
    float fine = VNoise(float3(along * 9.0, w * 27.0 + 2.0 * curl, seed + 5.0 + 1.9 * age));
    float mist = 0.38 * broad + 0.34 * middle + 0.28 * fine;
    float inner = smoothstep(0.02, 0.70, w), outer = 1.0 - smoothstep(Keen - 0.05, 0.99, w + 0.34 * (middle - 0.5) + 0.10 * (fine - 0.5));
    float dense = inner * inner * outer;
    // 옅은 결부터 꺼진다. 고르게 옅어지면 색종이 띠처럼 보인다
    float gone = smoothstep(1.05 * age - 0.36, 1.05 * age + 0.16, mist * (0.60 + 0.40 * inner));
    float fog = dense * gone * smoothstep(0.16, 0.78, mist + 0.22 * (1.0 - age));
    // 칼이 간 쪽으로 그어진 머리카락 같은 결. 얼음가루의 잔결을 길게 늘여 쓴다
    float hair = tex2D(CloudSampler, float2(s * 0.022 + seed * 0.37, w * 1.35 + 0.010 * sin(s * 0.9 + seed))).g, hair2 = tex2D(CloudSampler, float2(s * 0.035 - seed * 0.21, w * 2.30 + 0.4)).g;
    float dust = tex2D(CloudSampler, float2(s * 0.30, v * 1.9) + seed * 0.13).g;
    float strand = (smoothstep(0.62, 0.86, hair) + 0.7 * smoothstep(0.66, 0.90, hair2)) * (0.45 + 0.90 * smoothstep(0.35, 0.75, dust)) * smoothstep(0.18, 0.78, w) * outer * (1.0 - smoothstep(0.04, 0.60, age + 0.35 * (broad - 0.5)));
    // 베인 끝에 맺힌 언 테. 안쪽으로는 번지고 바깥은 또렷하다
    float d = w - Keen, wide = d < 0.0 ? 0.030 - 0.016 * heavy : 0.012 - 0.004 * heavy;
    float rim = exp(-d * d / (wide * wide)) * (0.20 + 1.00 * fine) * (1.0 - smoothstep(0.06, 0.58, age + 0.45 * (broad - 0.5)));
    // 김 속에 떠서 깜박이는 서릿가루
    float3 cell = float3(floor(s * 12.0), floor(v * 40.0), floor(seed));
    float2 spot = float2(frac(s * 12.0), frac(v * 40.0)) - 0.5 - 0.5 * float2(Hash3(cell + 0.31) - 0.5, Hash3(cell + 0.77) - 0.5);
    float glint = step(0.86, Hash3(cell + 0.13)) * saturate(1.0 - 7.0 * dot(spot, spot)) * inner * outer * (1.0 - age) * (0.5 + 0.5 * sin(Time * 17.0 + 40.0 * Hash3(cell)));
    float fresh = (1.0 - age) * (1.0 - age);
    float3 cloud = lerp(Dusk * 1.7, lerp(Chill, Frosty, 0.46), saturate(1.15 * mist * (0.55 + 0.50 * fresh) + 0.20 * inner * fresh - 0.08));
    float a = saturate(fog * (0.74 - 0.40 * heavy)) * power;
    float3 light = Chill * strand * (0.34 + 0.50 * fresh) + lerp(Chill, Frosty, saturate(0.15 + 0.90 * rim)) * rim * (0.26 + 0.62 * fresh) + Frosty * glint * 0.75;
    // 큰 휘두르기: 화면 한 점 굵기의 호 여덟 가닥이 엇갈리며 끊겼다 이어지고, 가루보다 오래 남다가 알갱이로 부서진다. 날 바로 뒤는 결마다 벼려진다
    float hold = v - Keen, sway = sin(s * 0.55 + seed), sway2 = sin(s * 0.38 + 2.0 * seed);
    float4 off = hold + float4(0.0, 0.034 + 0.012 * sway, 0.078 + 0.022 * sway2, 0.122 - 0.026 * sway);
    float4 off2 = hold + float4(0.178 + 0.030 * sway2, 0.245 - 0.034 * sway, 0.325 + 0.040 * sway2, -0.042 - 0.016 * sway);
    float keen = max(0.0050, 0.62 * fwidth(v));
    keen = 1.0 / (keen * keen);
    float cut = smoothstep(0.30, 0.58, broad), cut2 = smoothstep(0.34, 0.62, middle), cut3 = smoothstep(0.70, 0.42, broad);
    float lines = dot(exp(-off * off * keen), float4(1.0, 0.70 * cut2, 0.80 * cut, 0.55 * cut3)) + dot(exp(-off2 * off2 * keen), float4(0.60 * cut2, 0.45 * cut, 0.35 * cut3, 0.55 * cut2));
    lines *= (0.55 + 0.75 * dust) * lerp(1.0, smoothstep(0.48, 0.66, dust), smoothstep(0.22, 0.70, age)) * (1.0 - smoothstep(0.45, 1.0, age + 0.30 * (broad - 0.5)));
    float lead = saturate(1.0 - age * 9.0) * inner * inner * outer * (0.22 + 0.95 * smoothstep(0.45, 0.80, hair));
    light += heavy * (lerp(Chill, Frosty, 0.45 + 0.55 * fresh) * lines * (0.45 + 0.65 * fresh) + lerp(Chill, Frosty, 0.6) * lead * 0.60);
    return float4(cloud * a + light * power, a);
}

technique Sweep
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL SweepPS();
    }
};

// ── 얼음가루 ── 세 번째 휘두르기에서 날아가는 가루 한 줌. Data = 세기, 나이 0..1, 빛 받은 쪽의 밝기. Local = 줌 안의 자리(−1..1), 씨앗. Edge.xy = 결의 자리(이웃과 이어진다, 위가 +).
//  큰 알갱이에 작은 알갱이가 얹힌 결을 높이로 삼아 왼쪽 위에서 비춘다. 가장자리는 결을 따라 해지고, 흩어질 때는 골부터 뚫려 낱알로 부서진다.
static const float3 PowderDeep = float3(0.075, 0.215, 0.290), PowderBody = float3(0.340, 0.600, 0.690), PowderTop = float3(0.840, 0.965, 1.000);

float Lump(float2 at)
{
    return 0.60 * tex2D(CloudSampler, at).r + 0.40 * tex2D(CloudSampler, at * 2.71 + float2(0.31, 0.77)).r;
}

float4 PowderPS(VSOut i) : COLOR0
{
    float clear = Seen(i.World);
    clip(clear);
    // 바닥이나 앞에 선 것에 닿는 자리는 칼로 자른 듯하지 않게 스며든다
    float seed = i.Local.z, power = i.Data.x * saturate(clear / 11.0), age = i.Data.y, shine = i.Data.z;
    float2 at = i.Edge.xy + (seed - 0.5) * float2(0.050, 0.036);
    float soft = saturate(1.0 - dot(i.Local.xy, i.Local.xy));
    float h = Lump(at), hx = Lump(at + float2(0.020, 0.0)), hy = Lump(at + float2(0.0, 0.020));
    float grain = tex2D(CloudSampler, at * 1.15 + seed).g;
    float dense = soft + 1.55 * (h - 0.5);
    float cut = 0.26 + 0.85 * age * age + 0.12 * age;
    float a = smoothstep(cut, cut + 0.72, dense) * smoothstep(0.0, 0.30, soft);
    a *= lerp(0.55 + 0.45 * smoothstep(0.30, 0.62, grain), smoothstep(0.46, 0.72, grain), smoothstep(0.10, 0.70, age));
    float3 n = normalize(float3((h - hx) * 5.0, (h - hy) * 5.0, 0.60));
    float lit = saturate(dot(n, float3(-0.46, 0.72, 0.52)) * 0.80 + 0.12) * (0.35 + 0.65 * smoothstep(0.28, 0.70, h));
    float3 color = lerp(PowderDeep, PowderBody, saturate(lit * 2.3));
    color = lerp(color, PowderTop, smoothstep(0.26, 0.74, lit) * (0.45 + 0.55 * shine) * (1.0 - 0.50 * age));
    a *= power;
    return float4(color * a, a);
}

technique Powder
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL PowderPS();
    }
};

// ── 얼음 알갱이 ── 가루 사이를 날아가며 반짝이는 낱알. Data = 세기, 나이 0..1, 밝기. Local = 판 안의 자리(−1..1), 씨앗.
float4 GrainPS(VSOut i) : COLOR0
{
    clip(Seen(i.World));
    float2 p = abs(i.Local.xy);
    float seed = i.Local.z;
    float body = saturate(1.0 - p.x - p.y);
    // 구르는 면이 빛을 받을 때만 번쩍인다
    float turn = 0.5 + 0.5 * sin(Time * (14.0 + 22.0 * seed) + 51.0 * seed);
    float a = smoothstep(0.0, 0.45, body) * i.Data.x;
    float3 color = lerp(Chill, Frosty, saturate(0.20 + 0.45 * i.Data.z + 0.60 * turn * turn)) * (0.50 + 0.85 * turn * turn * i.Data.z);
    return float4(color * a, 0.45 * a);
}

technique Grain
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL GrainPS();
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

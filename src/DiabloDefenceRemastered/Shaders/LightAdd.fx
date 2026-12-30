// 빛 하나 더하기 (설계서 7.7 ② — 2026-11-13 셰이더 빛). 빛 둘레 사각형 하나를 그리며 픽셀마다:
//  ① 월드 자리 = RectMin + 텍스처 좌표 × RectSize
//  ② 바닥 자리 = 바닥 y 버퍼에 값이 있으면 (월드 x, 그 y) — 벽·유닛은 서 있는 바닥에서 빛을 받는다, 없으면 월드 자리(바닥)
//  ③ 감쇠 = smoothstep(1 − 거리/반경) — 예전 빛 텍스처(Primitives.Light)와 같은 곡선. 뜬 빛(LightHeight > 0, 투사체)은 픽셀 높이와의 차까지 넣은 3D 거리
//  ④ 벽 그림자 = 바닥 자리 → 빛 사이 칸 막힘 지도(선형 표본 — 부드러운 가장자리)를 16번 보고 가장 큰 막힘 × ShadowStrength 만큼 어둡게(은은하게)
//     3D 방(OccHeight > 0 — 2026-11-29 "벽 그림자도 실시간 그림자로")은 막힘 지도 대신 방 메시 높이 지도(RoomHeightMap, 하위 칸당 8×8)를 32번 보고
//     그 자리 물체 높이가 빛줄기 높이(픽셀 높이 → 빛 높이로 곧게)보다 높은 만큼 가린다 — 벽·무너진 벽·기둥·석관이 제 모양·높이대로
//  ⑤ 법선(2026-11-22 3D 배경 A — 법선 버퍼에 값이 있는 픽셀만): 픽셀 3D 자리 P = (월드 x, 바닥 y × 2, 높이 ÷ cos30), 빛 L = (빛 x, 빛 y × 2, 빛 높이 ÷ cos30)
//     — 법선 축(화면 오른쪽·화면 아래 바닥·위)과 같은 틀. 밝기 배율 = (N·l) ÷ max(위·l, 0.2) 를 0..NormalMax 로 — 평평한 바닥이었을 때 대비라 바닥 전체 밝기는 그대로, 면 방향·요철만 산다.
//  ⑥ 부드러운 그림자(2026-11-29 설정 "조명" — ShadowSoft > 0): 빛을 반지름 ShadowSoft 원반으로 보고 빛 쪽 끝을 옆으로(높이도 위아래로) 벌린 4줄기 × 16번의 평균.
//     물체에 붙은 그림자는 또렷하고 멀어질수록 번진다. 줄기 자리는 월드 자리 잡음으로 층마다 흔들어 4단 계단 대신 고운 점묘
// 출력 = 색 × 감쇠 × 그림자 × 법선 배율 — 더하기 혼합(One, One).
//  ⑦ 반사광(2026-11-29 사용자 "젖은 돌바닥·쇠창살·석관 모서리에 횃불이 반짝 맺힘"): 두 번째 출력(COLOR1 → FP16 SpecRT)을 빛 지도를 곱한 뒤 더한다.
//     광택 = 법선 버퍼 알파(1 − 0.4 × 광택 — 1 = 광택 없음)인 픽셀만 GGX 반사를 계산한다.
//     눈 = 등각 카메라 쪽(법선 틀 (0, 0.866, 0.5)), 반쪽 벡터 H = (빛 + 눈) 정규화, 세기 = GGX 분포 × Smith 가림 × Schlick 프레넬 × 광택 × SpecStrength × SpecLight × 감쇠 × 그림자,
//     거칠기 = 광택에 따라 0.85~0.16. 광택이 클수록 반사가 좁게 맺힌다.
//
// Ao 기법(2026-11-29 설정 "조명" — 주변광 가림, 3D 방 높이 지도만): 빛 지도 전체에 곱하기 혼합으로 한 번. 바닥 픽셀은 둘레 8방향 × 3거리의 물체 높이로
// 하늘이 가린 만큼(벽 밑·모서리·기둥·석관 밑동) 어둡게, 법선 있는 방 메시 픽셀은 바닥에 가까운 밑동만 어둡게(바닥과 만나는 모서리). 유닛·앞 벽(법선 없음)은 그대로
// 보강(2026-12-03 사용자 "AO 보강 진행"): ① 넓은 범위 — 바닥은 56·96px 거리도 봐서 높은 벽 가까이 바닥 전체가 은은하게 어두워진다(가까운 가림과 곱함)
// ② 벽 안쪽 모서리 — 방 메시 픽셀은 바닥 자리에서 법선 쪽(벽 앞) 좌우 ±40·±75° 를 보고, 그 자리 물체가 이 픽셀 높이보다 높은 만큼 어둡게.
//    곧은 벽 앞은 비어 있어 그대로, 두 벽·벽과 기둥이 만나는 안쪽 모서리는 옆 벽이 막아 세로 주름을 따라 꼭대기 가까이까지 어둡다
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float2 RectMin;          // 월드 px
float2 RectSize;
float2 Camera;           // 월드 px(흔들림 포함)
float2 ViewSize;         // 월드 px(960×540)
float2 LightPos;         // 월드 px(바닥 자리)
float LightHeight;       // 바닥에서 뜬 높이(월드 px) — 0 이면 예전처럼 바닥 거리만, 0 보다 크면 3D 거리(날아가는 투사체)
float LightRadius;
float FloorAspect;
float3 LightColor;       // 0..1 × 세기
float4 Iso;              // (32N, H + 16, N, 가림 지도 칸 수 — 막힘 지도 N, 높이 지도는 메시가 닿는 칸 수)
float ShadowStrength;    // 0 = 그림자 없음, 1 = 완전히 막음
float ShadowSkip;        // 시작·끝에서 건너뛸 거리(월드 px) — 벽 자기 칸·벽에 붙은 횃불이 스스로를 가리지 않게
float FloorSkip;         // 바닥 픽셀의 바닥 쪽 끝 건너뛰기(월드 px — 작게, 벽 바로 뒤 바닥도 그림자)
float OccHeight;         // 0 = 칸 막힘 지도(값 = 막힘), 0 보다 크면 높이 지도 값 1 의 높이(월드 px)
float OccFlatHeight;     // 높이 0 인 빛(주인공 빛 말고 바닥 점 빛)을 높이 견주기에서 볼 높이(월드 px)
float OccSoft;           // 높이 그림자 가장자리 부드러움(월드 px)
float ShadowSoft;        // 0 = 빛을 점 하나로(한 줄기 32번), 0 보다 크면 빛 원반 반지름(월드 px — 4줄기 평균, 부드러운 그림자)
float AoStrength;        // 바닥 주변광 가림 세기(사방이 다 막히면 이만큼 어둡게)
float AoWall;            // 방 메시 밑동 어둡게 세기
float AoWallHeight;      // 밑동 어둡게가 닿는 높이(월드 px)
float AoWide;            // 넓은 범위 바닥 가림 세기(사방 먼 데까지 높은 벽이면 이만큼 더 어둡게)
float3 ShrineFoot;        // 제사장 발 위치(바닥 좌표 xy), 계단 접촉 그림자 사용 여부
float AoTops;            // 1 = 낮은 윗면도 밑동처럼 어둡게(실내), 0 = 층이 진 바닥이라 그대로
float AoCorner;          // 벽 안쪽 모서리 어둡게 세기

texture AlbedoTexture;
sampler2D AlbedoSampler : register(s4) = sampler_state
{
    Texture = <AlbedoTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

// 0번 칸은 SpriteBatch 가 패스 적용 뒤 늘 그리는 텍스처(1px 흰색)로 덮는다 — 바닥·막힘 지도는 1·2번 칸에 고정하고, 0번 샘플러는 지워지지 않게 출력에 곱한다(값 1)
texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state { Texture = <SpriteTexture>; };

texture GroundTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

texture NormalTexture;
sampler2D NormalSampler : register(s3) = sampler_state
{
    Texture = <NormalTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
float NormalStrength;   // 0 = 법선 끔
float NormalHeight;     // 높이 0 인 빛(주인공 빛·점 빛)을 법선 계산에서 볼 높이(월드 px)
float NormalMax;        // 법선 배율 상한
#define UNIT_BACK 0.3     // 유닛 — 바로 뒤에서 오는 빛 배율
#define UNIT_FRONT 1.8    // 유닛 — 바로 앞에서 오는 빛 배율
#define WALL_BACK 0.68    // 앞 두 변 벽(법선 길이 3/4 표시) — 등진 면 빛 배율
#define ROOM_BACK 0.30    // 방 안 벽·기둥 — 등진 면 배율
#define ROOM_FRONT 1.45   // 방 안 벽·기둥 — 빛을 마주한 면
#define ROOM_SHADE 0.46   // 방 안 벽·기둥 — 제 몸에 가려도 남는 빛
#define WALL_FRONT 1.5    // 앞 두 변 벽 — 빛을 마주한 면(윗면 등) 배율
float SpecStrength;     // 반사광 세기(0 = 끔)
float SpecLight;        // 이 빛의 반사광 배율(주인공 등불은 작게 — 화면 가운데가 늘 번들거리지 않게. 주문 빛은 PointLight.Gloss)

texture OccTexture;
sampler2D OccSampler : register(s2) = sampler_state
{
    Texture = <OccTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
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

float2 CellUv(float2 world)
{
    float u = (world.x - Iso.x) / 32.0;
    float v = (world.y - Iso.y) / 16.0;
    float2 t = float2((v + u) * 0.5, (v - u) * 0.5);
    return (t + 0.5) / Iso.w;
}

// 월드 자리에 붙은 잡음 0..1(interleaved gradient noise) — 카메라가 움직여도 무늬가 바닥에 붙어 있다
float Ign(float2 p)
{
    return frac(52.9829189 * frac(dot(floor(p), float2(0.06711056, 0.00583715))));
}

float GroundY(float4 g)
{
    return (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
}

// 높이 지도 한 줄기: 바닥 자리 → target(빛 자리, 높이 hl). 줄기 높이는 픽셀 높이 hp → hl 로 곧게. n = 표본 수
float RayHeight(float2 ground, float2 target, float nearSkip, float hp, float hl, int n)
{
    float2 d = target - ground;
    float dist = length(d);
    float span = dist - nearSkip - ShadowSkip;
    if (span <= 0.0)
        return 0.0;
    float occ = 0.0;
    [loop] for (int i = 0; i < n; i++)
    {
        float s = nearSkip + span * (i + 0.5) / n;
        float2 p = ground + d * (s / dist);
        float oh = tex2Dlod(OccSampler, float4(CellUv(p), 0, 0)).r * OccHeight;
        float ray = hp + (hl - hp) * (s / dist);
        occ = max(occ, saturate((oh - ray) / OccSoft));
    }
    return occ;
}

// 칸 막힘 지도 한 줄기(2D 맵 — 막힌 칸은 늘 가림)
float RayCells(float2 ground, float2 target, float nearSkip, int n)
{
    float2 d = target - ground;
    float dist = length(d);
    float span = dist - nearSkip - ShadowSkip;
    if (span <= 0.0)
        return 0.0;
    float occ = 0.0;
    [loop] for (int i = 0; i < n; i++)
    {
        float s = nearSkip + span * (i + 0.5) / n;
        occ = max(occ, tex2Dlod(OccSampler, float4(CellUv(ground + d * (s / dist)), 0, 0)).r);
    }
    return occ;
}

struct LightOut
{
    float4 Light : COLOR0;
    float4 Spec : COLOR1;
};

LightOut MainPS(VSOut input)
{
    LightOut o;
    o.Light = float4(0, 0, 0, 0);
    o.Spec = float4(0, 0, 0, 0);
    float2 world = RectMin + input.Tex * RectSize;
    float2 screenUv = (world - Camera) / ViewSize;
    float4 g = tex2Dlod(GroundSampler, float4(screenUv, 0, 0));
    float2 ground = world;
    if (g.a > 0.5)
        ground.y = GroundY(g);

    float2 d = LightPos - ground;
    float dist = length(d);
    // 뜬 빛: 픽셀 높이(바닥선에서 위로 — 바닥은 0, 벽·유닛은 그림 위쪽일수록 높다)와 빛 높이의 차를 더한 3D 거리.
    // 바로 아래 바닥은 높이만큼 덜 세고, 벽은 빛 높이 부근이 가장 밝다
    float rise = LightHeight > 0.0 ? LightHeight - max(0.0, ground.y - world.y) : 0.0;
    // 빛이 퍼지는 거리만 보정한다. 가림 검사는 원래의 화면 좌표를 따른다.
    float v = saturate(1.0 - length(float3(d.x,d.y*FloorAspect,rise)) / LightRadius);
    float fall = v * v * (3.0 - 2.0 * v);
    if (fall <= 0.0)
        return o;

    // 바닥 쪽 끝 건너뛰기: 벽·유닛 픽셀(바닥 y 버퍼에 값 있음)은 자기 칸에 가리지 않게 ShadowSkip, 바닥 픽셀은 FloorSkip 만
    // (2026-11-15 "벽그림자도 몬스터 그림자정도 어둡기로" — 바닥도 36px 를 건너뛰어 벽 바로 뒤 바닥이 밝게 남았다)
    float nearSkip = g.a > 0.5 ? ShadowSkip : FloorSkip;
    float occ = 0.0;
    // 빛줄기 높이 = 픽셀 높이(바닥 0, 벽·유닛은 서 있는 바닥에서 위로) → 빛 높이로 곧게
    float hp = g.a > 0.5 ? max(0.0, ground.y - world.y) : 0.0;
    float hl = LightHeight > 0.0 ? LightHeight : OccFlatHeight;
    if (ShadowSoft > 0.0 && dist > 0.001)
    {
        float2 side = float2(-d.y, d.x) / dist;
        float j = Ign(world);
        [loop] for (int r = 0; r < 4; r++)
        {
            float t = (r + j) * 0.5 - 1.0;                          // −1..1, 층마다 잡음으로 흔듦
            float2 target = LightPos + side * (t * ShadowSoft);
            float up = (r == 1 || r == 2) ? -0.5 : 0.5;             // 원반 위아래도 — 높이 견주기가 계단지지 않게
            occ += 0.25 * (OccHeight > 0.0
                ? RayHeight(ground, target, nearSkip, hp, hl + up * ShadowSoft, 16)
                : RayCells(ground, target, nearSkip, 16));
        }
    }
    else
        occ = OccHeight > 0.0 ? RayHeight(ground, LightPos, nearSkip, hp, hl, 32) : RayCells(ground, LightPos, nearSkip, 16);
    float shade = 1.0 - ShadowStrength * occ;
    float lit = shade;   // 그림자만(반사광 — 법선 배율은 빼고)
    float spec = 0.0;
    if (NormalStrength > 0.0)
    {
        float4 nt = tex2Dlod(NormalSampler, float4(screenUv, 0, 0));
        if (nt.a > 0.5)
        {
            float3 raw = nt.rgb * 2.0 - 1.0;
            float len2 = dot(raw, raw);
            bool unit = len2 < 0.4;                    // 유닛 법선은 길이 절반(NormalWrite UnitPS)
            bool frontWall = !unit && len2 < 0.8;      // 앞 두 변 벽은 길이 3/4(RoomMesh FrontNormalLength)
            float3 n = normalize(raw);
            float h = max(0.0, ground.y - world.y) / 0.866;
            float lh = (LightHeight > 0.0 ? LightHeight : NormalHeight) / 0.866;
            float3 l = float3(LightPos.x - world.x, 2.0 * (LightPos.y - ground.y), lh - h);
            float len = length(l);
            l = len > 0.001 ? l / len : float3(0, 0, 1);
            float k = saturate(dot(n, l)) / max(l.z, 0.2);
            // 유닛(2026-12-02 사용자 "여기 있으니 캐릭터들이 검게 됨"): 법선이 카메라 쪽으로 서 있어 뒤(화면 위)에 있는 횃불에서는 N·l ≤ 0 → 새까맸다.
            // 감싸는 빛으로 뒤에서 와도 UNIT_BACK, 앞에서 오면 UNIT_FRONT(법선 쓰기 전 유닛은 방향과 무관하게 1)
            if (unit) k = lerp(UNIT_BACK, UNIT_FRONT, saturate(dot(n, l) * 0.5 + 0.5));
            // 앞 두 변 벽(2026-12-03): 카메라 쪽 면이 방 안 빛을 늘 등지므로 감싸는 빛 — 등진 면은 조금 어둡게, 윗면·빛 쪽 옆면은 밝게(돌 모양이 읽힌다)
            else if (frontWall) k = lerp(WALL_BACK, WALL_FRONT, saturate(dot(n, l) * 0.5 + 0.5));
            // 방 안 벽·기둥·석관: 카메라 쪽 면이 빛을 등지면 새까만 덩어리가 된다. 바닥에서 되비친 몫만큼 감싸고 제 그림자도 다 막지 않는다.
            else if (g.a > 0.5)
            {
                float wrap = saturate(dot(n, l) * 0.5 + 0.5);
                k = max(k, lerp(ROOM_BACK, ROOM_FRONT, wrap * wrap));
                shade = max(shade, ROOM_SHADE * (1.0 - 0.5 * wrap));
            }
            shade *= lerp(1.0, min(k, NormalMax), NormalStrength);
            float shine = saturate((1.0 - nt.a) / 0.4);
            if (shine > 0.01 && SpecStrength > 0.0 && dot(n, l) > 0.0)
            {
                float3 view=float3(0,0.8660254,0.5);
                float3 hv=normalize(l+view+0.000001);
                float nv=max(0.05,saturate(dot(n,view))),nl=saturate(dot(n,l));
                float nh=saturate(dot(n,hv)),vh=saturate(dot(view,hv));
                float roughness=lerp(0.85,0.16,shine);
                float a=roughness*roughness,a2=a*a;
                float d=nh*nh*(a2-1)+1;
                float distribution=a2/max(3.14159265*d*d,0.00001);
                float k=(roughness+1)*(roughness+1)/8;
                float geometry=(nv/(nv*(1-k)+k))*(nl/(nl*(1-k)+k));
                float fresnel=0.04+0.96*pow(1-vh,5);
                spec=distribution*geometry*fresnel/max(4*nv*nl,0.001)*nl*shine*SpecStrength*SpecLight;
                if (unit) spec=min(spec+0.13*shine*nl*pow(nh,12)*SpecStrength*SpecLight,0.22);
                // 젖은 석판의 세로 반사. 카메라 쪽으로 늘리고 요철마다 반사선이 끊기게 한다.
                if (len2 > 0.81 && len2 < 0.985 && n.z > 0.55 && SpecLight > 0.35)
                {
                    float wet = saturate((0.985-len2)*7.5);
                    float along = (world.y-LightPos.y)/LightRadius;
                    float across = (world.x-LightPos.x)/LightRadius + n.x*(0.21 + 0.48*saturate(along));
                    float width = 0.028 + 0.060*saturate(along) + 0.024*(1.0-shine);
                    float x = across / width;
                    float streak = (0.76*exp(-x*x)+0.24*exp(-0.18*x*x))*smoothstep(-0.04,0.10,along);
                    float ripple = smoothstep(-0.12,0.13,n.y+0.58*n.x);
                    spec += streak * wet * (0.12 + 0.88*ripple) * (0.10 + shine) * SpecStrength * SpecLight * 0.72;
                }
            }
        }
    }
    float keep = tex2Dlod(SpriteSampler, float4(input.Tex, 0, 0)).a;
    o.Light = float4(LightColor * (fall * shade * keep), 0);
    o.Spec = float4(LightColor * (fall * lit * keep * spec), 0);
    return o;
}

float AoHeight(float2 p)
{
    return tex2Dlod(OccSampler, float4(CellUv(p), 0, 0)).r * OccHeight;
}

// 한 번 튕긴 확산광. 선형 표면색 × 직접광을 모아 색 번짐을 만들고, 강한 주문의 한 점이 방 전체를 물들이지 않게 제한한다.
float3 Reflected(float2 uv)
{
    return min(0.65, tex2D(SpriteSampler, uv).rgb * tex2D(AlbedoSampler, uv).rgb);
}

float4 RadiancePS(VSOut input) : COLOR0
{
    float2 uv = input.Tex;
    float2 d = 1.0 / ViewSize;
    float3 energy = (Reflected(uv + d) + Reflected(uv - d) + Reflected(uv + float2(d.x, -d.y)) + Reflected(uv + float2(-d.x, d.y))) * 0.25;
    float4 g = tex2D(GroundSampler, uv);
    float h = g.a > 0.5 ? max(0.0, GroundY(g) - (Camera.y + uv.y * ViewSize.y)) : 0.0;
    return float4(energy, h);
}

float4 BouncePS(VSOut input) : COLOR0
{
    float2 uv = input.Tex;
    float2 world = Camera + uv * ViewSize;
    float h = tex2D(SpriteSampler, uv).a;
    float3 sum = 0.0;
    // 등각 바닥 위 타원 안을 고정된 나선으로 훑는다. 중간에 높은 벽이 있거나 실제 높이 차가 크면 덜 받는다.
    float2 dir = float2(1, 0);
    [loop] for (int i = 0; i < 32; i++)
    {
        float2 delta = dir * float2(1, 0.62) * (10.0 + 3.1 * i);
        dir = float2(-0.737369 * dir.x - 0.675490 * dir.y, 0.675490 * dir.x - 0.737369 * dir.y);
        float2 q = uv + delta / ViewSize;
        float4 src = tex2Dlod(SpriteSampler, float4(q, 0, 0));
        float mid = (h + src.a) * 0.5;
        float blocker = AoHeight(world + 0.5 * delta + float2(0, mid));
        float visible = 1.0 - smoothstep(5.0, 32.0, blocker - mid);
        float2 edge = saturate(min(q, 1.0 - q) * ViewSize / 12.0);
        float dh = (src.a - h) / 54.0;
        sum += src.rgb * (edge.x * edge.y * visible / (1.0 + dh * dh));
    }
    // 약한 간접광은 벽감에 남기고, 여러 광원이 겹쳐도 원래 색 비율을 유지하며 밝기를 제한한다.
    float3 indirect = sum / 32.0;
    float peak = max(indirect.r, max(indirect.g, indirect.b));
    // 서 있는 돌은 앞바닥에서 되비친 빛을 더 받는다.
    float stand = 1.0 + 1.5 * saturate(h / 6.0);
    return float4(indirect * (1.9 * stand / (1.0 + 11.0 * peak)), 0);
}

float4 AoPS(VSOut input) : COLOR0
{
    float2 world = RectMin + input.Tex * RectSize;
    float2 screenUv = (world - Camera) / ViewSize;
    float4 g = tex2Dlod(GroundSampler, float4(screenUv, 0, 0));
    float keep = tex2Dlod(SpriteSampler, float4(input.Tex, 0, 0)).a;
    float ao = 1.0;
    // 계단 위에서는 그 단을 기준 높이로 삼아 더 솟은 물체만 가린다. 유닛 자체에는 적용하지 않는다.
    if (ShrineFoot.z > 0.5)
    {
        float4 face = tex2Dlod(NormalSampler, float4(screenUv, 0, 0));
        float3 n = face.rgb * 2 - 1;
        if (face.a > 0.5 && dot(n,n) >= 0.4 && n.z > 0.42)
        {
            float lift = g.a > 0.5 ? GroundY(g) - world.y : 0;
            float2 floorPos = world + float2(0,lift);
            float rotation = Ign(floorPos) * 0.7853982;
            float shadow = 0;
            [loop] for (int k = 0; k < 8; k++)
            {
                float angle = rotation + k * 0.7853982;
                float2 dir = float2(cos(angle),0.5*sin(angle));
                shadow += 0.65*saturate((AoHeight(floorPos + dir*5) - lift - 1.5)/6)
                        + 0.45*saturate((AoHeight(floorPos + dir*13) - lift - 2)/16)
                        + 0.28*saturate((AoHeight(floorPos + dir*31) - lift - 3)/40);
            }
            float2 delta = (floorPos - ShrineFoot.xy) * float2(1,2);
            float foot = saturate(1 - dot(delta,delta) / (31*31));
            ao = (1 - min(0.77,shadow/8)) * (1 - 0.83*foot*foot);
            return float4(lerp(1.0,ao,keep).xxx,1);
        }
    }
    if (g.a > 0.5)
    {
        // 서 있는 픽셀: 법선 있는 방 메시만 — 바닥에 가까운 밑동(바닥과 만나는 모서리). 유닛(법선 길이 절반)은 그대로
        float4 nt = tex2Dlod(NormalSampler, float4(screenUv, 0, 0));
        float3 raw = nt.rgb * 2.0 - 1.0;
        if (nt.a > 0.5 && dot(raw, raw) >= 0.4)   // 유닛(길이 절반)만 뺀다 — 앞 두 변 벽(3/4)도 받음
        {
            float h = max(0.0, GroundY(g) - world.y);
            float k = 1.0 - saturate(h / AoWallHeight);
            k *= max(AoTops, 1.0 - smoothstep(0.5, 0.8, normalize(raw).z));
            ao = 1.0 - AoWall * k * k * (1.45 - 0.25 * k);
            // 안쪽 모서리: 법선의 바닥 성분(법선 틀은 바닥 y × 2 — 월드로는 세로 반)이 있는 면만. 바닥 자리에서 벽 앞으로 6px 나가 좌우를 본다
            float2 nf = normalize(raw).xy;
            float side = length(nf);
            if (AoCorner > 0.0 && side > 0.3)
            {
                nf /= side;
                float2 base = float2(world.x, GroundY(g)) + float2(nf.x, nf.y * 0.5) * 6.0;
                float occ = 0.0;
                [unroll] for (int i = 0; i < 4; i++)
                {
                    float a = (i < 2 ? 0.6981317 : 1.3089969) * (i % 2 == 0 ? 1.0 : -1.0);   // ±40°·±75°
                    float2 d = float2(nf.x * cos(a) - nf.y * sin(a), nf.x * sin(a) + nf.y * cos(a));
                    d.y *= 0.5;
                    occ += 0.6 * saturate((AoHeight(base + d * 10.0) - h) / 10.0)
                         + 0.4 * saturate((AoHeight(base + d * 24.0) - h) / 24.0);
                }
                ao *= 1.0 - AoCorner * saturate(side * 1.4 - 0.4) * occ / 4.0;
            }
            // 닳은 돌 모서리: 윗면과 옆면이 만나는 줄에 빛이 얇게 걸린다.
            float2 px = 1.0 / ViewSize;
            float3 above = tex2Dlod(NormalSampler, float4(screenUv - float2(0, 1.3 * px.y), 0, 0)).rgb * 2.0 - 1.0;
            float3 below = tex2Dlod(NormalSampler, float4(screenUv + float2(0, 1.3 * px.y), 0, 0)).rgb * 2.0 - 1.0;
            float edge = saturate((above.z - below.z - 0.42) * 2.2) * saturate(h / 5.0);
            ao *= 1.0 + 0.85 * edge;
        }
    }
    else
    {
        // 바닥: 둘레 8방향(픽셀마다 잡음으로 돌림) × 거리 8·18·32 에서 물체 높이 ÷ 거리(올려다보는 기울기) — 가까울수록 무겁게
        float j = Ign(world) * 0.7853982;
        float occ = 0.0, wide = 0.0, contact = 0.0;
        [loop] for (int i = 0; i < 8; i++)
        {
            float a = j + i * 0.7853982;
            float2 dir = float2(cos(a), sin(a) * 0.5);              // 바닥 원(등각이라 세로 반)
            // 실제 발과 기둥 밑동에 닿은 바닥만 좁게 가린다. 위로 들린 팔과 무기에는 그림자를 붙이지 않는다.
            float2 stepUV = dir / ViewSize;
            float4 nearG = tex2Dlod(GroundSampler, float4(screenUv + stepUV * 2.5, 0, 0));
            float4 farG = tex2Dlod(GroundSampler, float4(screenUv + stepUV * 7.0, 0, 0));
            contact += 0.60 * nearG.a * (1.0 - smoothstep(1.0, 5.0, abs(GroundY(nearG) - world.y)))
                     + 0.40 * farG.a * (1.0 - smoothstep(2.0, 9.0, abs(GroundY(farG) - world.y)));
            occ += 0.5 * saturate(AoHeight(world + dir * 8.0) / 12.0)
                 + 0.3 * saturate(AoHeight(world + dir * 18.0) / 27.0)
                 + 0.2 * saturate(AoHeight(world + dir * 32.0) / 48.0);
            wide += 0.6 * saturate(AoHeight(world + dir * 56.0) / 84.0)
                  + 0.4 * saturate(AoHeight(world + dir * 96.0) / 144.0);
        }
        ao = (1.0 - AoStrength * occ / 8.0) * (1.0 - AoWide * wide / 8.0);
        ao *= 1.0 - 0.84 * (contact / 8.0);
    }
    return float4(lerp(1.0, ao, keep).xxx, 1);
}

// 유닛 최소 밝기(LightRenderer ④). 한 값으로 칠하면 어두운 쪽 몸이 납작해져서, 위에서 옅게 내리는 빛처럼 몸의 굴곡을 따라 나눈다.
// 카메라를 보는 면이 1 이고 머리·어깨 윗면은 조금 밝게, 옆과 아래는 절반까지 어둡다. 유닛 법선(길이 절반)이 아닌 픽셀은 값 그대로.
float4 UnitFloorPS(VSOut input) : COLOR0
{
    float4 nt = tex2D(NormalSampler, input.Tex);
    float3 raw = nt.rgb * 2.0 - 1.0;
    float k = 1.0;
    if (nt.a > 0.5 && dot(raw, raw) < 0.4)
        k = 0.5 + 0.65 * saturate(dot(normalize(raw), float3(0, 0.35, 0.9367)));
    return float4(input.Color.rgb * tex2D(SpriteSampler, input.Tex).rgb * k, 1);
}

technique UnitFloor
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL UnitFloorPS();
    }
};

technique Radiance
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL RadiancePS();
    }
};

technique Bounce
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL BouncePS();
    }
};

technique Ao
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL AoPS();
    }
};

technique Light
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};

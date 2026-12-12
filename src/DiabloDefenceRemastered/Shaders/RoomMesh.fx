// 방 메시 그리기(2026-11-22 실시간 3D 배경 시험판). 정점 = Blender 좌표(X = Tx, Y = −Ty, Z = 위, 단위 = 하위 칸).
// 화면(월드 px)은 게임 등각 공식 그대로: x = 32N + 32(Tx − Ty), y = (H + 16) + 16(Tx + Ty) − Z × 39.19(= K × cos30, K = 64/√2).
// 깊이 = 시선 방향 거리 D = −0.6124(Tx + Ty) − 0.5 Z(크면 멂)를 DepthMin..+1/DepthInv 로 0..1 — 스프라이트(SpriteNoShadow.fx)도 같은 D.
//  Color : 색 질감 × 재질 색(빛은 빛 지도가 곱함)
//  Ground: 벽 픽셀(Z > 0.03)에 "서 있는 바닥 y"(ShaderLight 바닥 y 버퍼 부호화), 바닥 픽셀은 0(빛이 픽셀 자리를 바닥으로 씀)
//  Normal: 법선(질감 법선 포함)을 빛 틀(화면 오른쪽·화면 아래 바닥·위)로 RGB = n × 0.5 + 0.5, A = 1
// 가림 걷기(2026-11-24 "주인공을 가리는 벽 반투명"): 주인공보다 앞(Tx + Ty 가 큼)에 선 벽·기둥 픽셀 중 주인공 몸 둘레 타원 안을 4×4 격자 무늬로 걸러 낸다.
//  세 패스가 같은 대상 픽셀 무늬로 걸러 빛 버퍼(바닥 y·법선)도 뒤의 바닥·주인공 것이 된다. 걸러 낸 자리는 깊이도 안 써서 유닛이 비친다.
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
float CameraY;        // 바닥 y 부호화(ShaderLight.Encode 와 같음)
float4 MatColor;
float SealRed;
float HasDiffuse;
float HasNormal;
float NormalStrength;
float NormalLength;   // 법선 패스에 적는 법선 길이 — 1 = 보통, 0.75 = 앞 두 변 벽 front 표시(LightAdd 가 감싸는 빛으로 비춤, 2026-12-03 — 예전엔 알파 0 "법선 없음")
float4 Roughness;     // 홈·닳은 면 거칠기, 질감 밝기의 하한·상한
float Wet;            // 1 = 젖은 바닥 얼룩
float ParallaxScale;  // 바닥 입체감(패럴랙스) 깊이 — 질감 UV 단위(0 = 끔). 2026-11-29
float2 ParallaxRange; // 색 질감 밝기 → 높이: x 이하 = 가장 깊음(틈), y 이상 = 돌 윗면
float3 CutPos;        // 주인공 발(월드 px x, y), z = 켜짐(1)
float3 CutPx;         // 대상 픽셀 = (월드 px − (x, y)) × z — 카메라 왼쪽 위·렌더 배율
#define CUT_RX 74.0   // 몸 둘레 타원 반지름(월드 px)
#define CUT_RY 92.0
#define CUT_UP 40.0   // 타원 가운데 = 발에서 위로
#define CUT_MAX 0.78  // 가장 많이 걷는 몫(남은 몫이 벽 윤곽)

texture DiffuseTexture;
sampler2D DiffuseSampler = sampler_state
{
    Texture = <DiffuseTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Wrap; AddressV = Wrap;
};
texture NormalTexture;
sampler2D NormalSampler = sampler_state
{
    Texture = <NormalTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Wrap; AddressV = Wrap;
};

texture WearTexture;
sampler2D WearSampler = sampler_state
{
    Texture = <WearTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Wrap; AddressV = Wrap;
};

struct VSIn
{
    float3 Pos : POSITION0;
    float3 Nrm : NORMAL0;
    float4 Tan : TANGENT0;
    float2 UV : TEXCOORD0;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float2 UV : TEXCOORD0;
    float3 Nrm : TEXCOORD1;
    float4 Tan : TEXCOORD2;
    float3 Iso : TEXCOORD3;   // (Tx, Ty, Z)
};

VSOut MainVS(VSIn i)
{
    VSOut o;
    float tx = i.Pos.x;
    float ty = -i.Pos.y;
    float z = i.Pos.z;
    float sx = 32.0 * IsoN + 32.0 * (tx - ty);
    float sy = IsoH16 + 16.0 * (tx + ty) - 39.1918 * z;
    // 깊이 0..1 을 입력 z 로 넣고 z 를 그대로 통과시키는 직교 행렬로 곱한다(클립 z 를 곱한 뒤 덮어쓰지 않음). 범위는 N 으로 — RoomMeshRenderer.DepthRange 와 같은 식
    float dmin = -0.6123724 * (2.0 * IsoN + 2.0) - 3.0;
    float dinv = 1.0 / (0.6123724 * 2.0 + 1.0 - dmin);
    float d = -0.6123724 * (tx + ty) - 0.5 * z;
    o.Position = mul(float4(sx, sy, saturate((d - dmin) * dinv), 1), ToClip);
    o.UV = float2(i.UV.x, 1.0 - i.UV.y);
    o.Nrm = i.Nrm;
    o.Tan = i.Tan;
    o.Iso = float3(tx, ty, z);
    return o;
}

// 4×4 순서 무늬(0..15/16) — b2(x, y) = (2x + 3y) mod 4 를 아래·위 비트로 겹침
float Bayer4(float2 p)
{
    float2 lo = fmod(p, 2.0);
    float2 hi = fmod(floor(p * 0.5), 2.0);
    return (fmod(2.0 * lo.x + 3.0 * lo.y, 4.0) * 4.0 + fmod(2.0 * hi.x + 3.0 * hi.y, 4.0) + 0.5) / 16.0;
}

void Cutaway(float3 iso)
{
    if (CutPos.z < 0.5 || iso.z < 0.25) return;
    float sx = 32.0 * IsoN + 32.0 * (iso.x - iso.y);
    float sy = IsoH16 + 16.0 * (iso.x + iso.y) - 39.1918 * iso.z;
    float heroSum = (CutPos.y - IsoH16) / 16.0;
    float front = smoothstep(0.15, 0.9, iso.x + iso.y - heroSum);
    float r = length(float2((sx - CutPos.x) / CUT_RX, (sy - CutPos.y + CUT_UP) / CUT_RY));
    float fade = front * (1.0 - smoothstep(0.65, 1.0, r)) * CUT_MAX;
    if (fade <= 0.0) return;
    float2 px = floor((float2(sx, sy) - CutPx.xy) * CutPx.z);
    clip(Bayer4(px) - fade);
}

// 바닥 입체감(2026-11-29 사용자 "돌바닥 틈과 요철이 실제로 파인 것처럼"): 패럴랙스 오클루전 매핑.
// 높이 = 색 질감 밝기(돌 틈·줄눈은 어둡고 돌 윗면은 밝다 — 따로 높이 질감 없이). 흐린 밉(1.6)으로 읽어 결이 아니라 덩어리 높이만(1·12층은 틈 가장자리가 계단처럼 들쭉날쭉).
// 시선 = 등각 카메라 쪽(블렌더 좌표 (0.612, −0.612, 0.5) — 화면 공식에서 자리가 안 바뀌는 방향). 바닥(법선이 위)만, 깊이 0(윗면)에서 1(틈 바닥)까지
// PARALLAX_STEPS 층을 시선 반대로 내려가며 높이 지도와 만나는 자리를 찾고 앞뒤 층을 선형 보간한다. 색·법선 패스가 같은 UV 를 써 빛·그림자도 파인 자리에 맞는다.
#define PARALLAX_STEPS 20
float ParallaxDepth(float2 uv)
{
    float3 c = tex2Dlod(DiffuseSampler, float4(uv, 0, 1.6)).rgb;
    return 1.0 - smoothstep(ParallaxRange.x, ParallaxRange.y, dot(c, float3(0.299, 0.587, 0.114)));
}

float2 ParallaxUV(VSOut i)
{
    float2 uv = i.UV;
    if (ParallaxScale <= 0.0 || HasDiffuse < 0.5) return uv;
    float3 n = normalize(i.Nrm);
    if (n.z < 0.9) return uv;
    float3 t = normalize(i.Tan.xyz - n * dot(i.Tan.xyz, n));
    float3 b = cross(n, t) * i.Tan.w;
    float3 v = float3(0.6123724, -0.6123724, 0.5);
    float3 vt = float3(dot(v, t), dot(v, b), dot(v, n));
    float2 p = vt.xy / max(vt.z, 0.2) * ParallaxScale;
    p.y = -p.y;   // 셰이더 UV 는 v 를 뒤집어 쓴다(MainVS)
    float2 duv = p / PARALLAX_STEPS;
    float dl = 1.0 / PARALLAX_STEPS;
    float layer = 0.0;
    float depth = ParallaxDepth(uv);
    float prevDepth = depth;
    [loop] for (int k = 0; k < PARALLAX_STEPS; k++)
    {
        if (layer >= depth) break;
        prevDepth = depth;
        uv -= duv;
        layer += dl;
        depth = ParallaxDepth(uv);
    }
    float after = depth - layer;
    float before = prevDepth - (layer - dl);
    float w = after / min(after - before, -1e-4);
    return lerp(uv, uv + duv, saturate(w));
}

float3 AgedStone(float3 stone, float2 tile)
{
    // 바닥의 반복 UV와 다른 방향·주기로 두 번 읽는다. 방 좌표에 고정해 카메라를 따라 흐르지 않게 한다.
    float2 uv = float2(tile.x + 0.36 * tile.y, tile.y - 0.36 * tile.x) / 17.0;
    float3 wear = tex2D(WearSampler, uv).rgb;
    float3 fine = tex2D(WearSampler, uv.yx * float2(-2.37, 2.37) + 0.31).rgb;
    float patch = wear.b + (fine.b - 0.5) * 0.55;
    float groove = 1.0 - smoothstep(0.25, 0.37, dot(stone, float3(0.30, 0.59, 0.11)));
    float moss = smoothstep(0.59, 0.74, patch + 0.11 * groove);
    float dust = 1.0 - smoothstep(0.29, 0.45, patch);
    stone = lerp(stone, stone * float3(0.58, 0.78, 0.49), moss);
    stone = lerp(stone, float3(0.48, 0.43, 0.36), dust * 0.36);
    stone *= 1.0 - 0.50 * wear.r - 0.20 * fine.r;
    float stain = wear.g * smoothstep(0.21, 0.57, fine.b);
    return stone * lerp(float3(1, 1, 1), float3(0.76, 0.32, 0.24), stain);
}

float4 ColorPS(VSOut i) : COLOR0
{
    Cutaway(i.Iso);
    float4 c = MatColor;
    if (HasDiffuse > 0.5) c *= tex2D(DiffuseSampler, ParallaxUV(i));
    if (Wet > 0.5) c.rgb = AgedStone(c.rgb, i.Iso.xy);
    if (SealRed > 0.0)
    {
        // 문장의 금실만 물들인다. 바탕 천과 금속의 닳은 결은 그대로 남긴다.
        float gold = smoothstep(0.035, 0.21, c.r - c.b) * smoothstep(0.08, 0.34, c.r);
        float3 crimson = float3(c.r * 1.62, c.g * 0.075, c.b * 0.19);
        c.rgb = lerp(c.rgb, crimson, gold * SealRed);
    }
    return float4(c.rgb, 1);
}

float4 GroundPS(VSOut i) : COLOR0
{
    Cutaway(i.Iso);
    if (i.Iso.z < 0.03) return float4(0, 0, 0, 0);
    float groundY = IsoH16 + 16.0 * (i.Iso.x + i.Iso.y);
    float v = clamp((groundY - CameraY + 512.0) * 16.0, 0.0, 65535.0);
    float hi = floor(v / 256.0);
    float lo = v - hi * 256.0;
    return float4(hi / 255.0, lo / 255.0, 0, 1);
}

float WetHash(float2 cell)
{
    return frac(sin(floor(dot(cell, float2(1271, 3117))) * 0.1) * 43758.5453);
}

float4 NormalPS(VSOut i) : COLOR0
{
    Cutaway(i.Iso);
    float3 n = normalize(i.Nrm);
    float2 uv = ParallaxUV(i);
    // 거칠기 맵은 색·법선과 같은 UV와 밉을 써서 돌 틈이 움직여도 반사광이 어긋나지 않는다.
    float luma = HasDiffuse > 0.5 ? dot(tex2D(DiffuseSampler, uv).rgb, float3(0.299, 0.587, 0.114)) : 0.44;
    float wear = smoothstep(Roughness.z, Roughness.w, luma);
    float roughness = lerp(Roughness.x, Roughness.y, wear);
    if (HasNormal > 0.5)
    {
        float3 t = normalize(i.Tan.xyz - n * dot(i.Tan.xyz, n));
        float3 b = cross(n, t) * i.Tan.w;
        float3 ts = tex2D(NormalSampler, uv).rgb * 2.0 - 1.0;
        roughness += 0.10 * saturate(dot(ts.xy, ts.xy) * 3.0);
        ts.xy *= NormalStrength;
        n = normalize(t * ts.x + b * ts.y + n * ts.z);
    }
    float3 f = float3((n.x + n.y) * 0.7071068, (n.x - n.y) * 0.7071068, n.z);
    float wetness = 0.0;
    if (Wet > 0.5)
    {
        // 젖은 얼룩: 하위 칸 몇 개 크기의 부드러운 무늬 — 고인 자리는 번들, 마른 자리는 덜
        float2 q = i.Iso.xy * 0.45;
        float2 c = floor(q);
        float2 t = frac(q);
        t = t * t * (3.0 - 2.0 * t);
        float a = WetHash(c), b = WetHash(c + float2(1, 0));
        float cc = WetHash(c + float2(0, 1)), d = WetHash(c + float2(1, 1));
        float wet = lerp(lerp(a, b, t.x), lerp(cc, d, t.x), t.y);
        wetness = smoothstep(0.35, 0.78, wet);
        roughness -= (0.09 + 0.16 * wear) * wetness;
    }
    // 기존 법선 알파 규약 유지. LightAdd에서 같은 구간으로 GGX 거칠기를 복원한다.
    float shine = saturate((0.85 - roughness) / (0.85 - 0.16));
    // 젖은 바닥만 길이 0.92~1로 기록한다. 앞벽 0.75와 유닛 0.5 영역은 건드리지 않는다.
    return float4(f * (0.5 * (NormalLength - 0.08*wetness)) + 0.5, 1.0 - 0.4 * shine);
}

technique Color
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL ColorPS();
    }
};

technique Ground
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL GroundPS();
    }
};

technique Normal
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL NormalPS();
    }
};

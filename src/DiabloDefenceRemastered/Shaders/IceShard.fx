// 블리자드 얼음 조각 3D(2026-12-01 사용자 "얼음을 3D 로 만들어 떨어뜨리면" — IceShardMesh). 정점 = 등각 공간 (Tx, Ty, Z)(하위 칸 단위, 방 메시와 같음).
// 화면·깊이는 RoomMesh.fx 와 같은 식이라 방 메시(벽·기둥)가 깊이로 조각을 가린다(깊이는 읽기만).
// 빛 곱한 뒤(7층)에 그리므로 빛은 여기서 직접: 면 법선으로 위쪽 주광 + 시선 반사(번쩍임) + 가장자리 프레넬(푸른 야광 테두리).
// 두 번 그린다: 먼저 뒷면(BackFaces = 1 — 속이 비치는 어두운 안쪽), 다음 앞면. 볼록한 조각이라 이 순서면 반투명이 맞게 겹친다.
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
float3 BodyColor;     // 얼음 몸 색(냉기 색)
float3 RimColor;      // 가장자리 야광 색
float Glow;           // 덧더하는 야광 세기
float3 GlowColor;     // 속에서 나는 푸른 빛(덧더함 — 아이스볼트 탄처럼)

// 등각 카메라 쪽(화면 공식에서 자리가 안 바뀌는 방향 — RoomMesh.fx 패럴랙스 시선과 같음)
static const float3 ViewDir = float3(0.6123724, 0.6123724, 0.5);
// 주광: 화면 왼쪽 위·위에서
static const float3 KeyDir = float3(-0.66, 0.16, 0.73);

struct VSIn
{
    float3 Pos : POSITION0;
    float3 Nrm : NORMAL0;
    float2 Data : TEXCOORD0;   // x = 알파, y = 면마다 밝기 흔들림(−1..1)
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float3 Nrm : TEXCOORD0;
    float2 Data : TEXCOORD1;
};

VSOut MainVS(VSIn i)
{
    VSOut o;
    float tx = i.Pos.x;
    float ty = i.Pos.y;
    float z = i.Pos.z;
    float sx = 32.0 * IsoN + 32.0 * (tx - ty);
    float sy = IsoH16 + 16.0 * (tx + ty) - 39.1918 * z;
    float dmin = -0.6123724 * (2.0 * IsoN + 2.0) - 3.0;
    float dinv = 1.0 / (0.6123724 * 2.0 + 1.0 - dmin);
    float d = -0.6123724 * (tx + ty) - 0.5 * z;
    o.Position = mul(float4(sx, sy, saturate((d - dmin) * dinv), 1), ToClip);
    o.Nrm = i.Nrm;
    o.Data = i.Data;
    return o;
}

float4 MainPS(VSOut input) : COLOR0
{
    float3 n = normalize(input.Nrm);
    float facing = dot(n, ViewDir);
    clip(BackFaces > 0.5 ? -facing : facing);
    float alpha = input.Data.x;
    float jitter = input.Data.y;

    if (BackFaces > 0.5)
    {
        // 안쪽 면: 어둡고 짙은 냉기 색 — 앞면 너머로 비치는 두께
        float a = 0.22 * alpha;
        return float4(BodyColor * (0.22 + 0.08 * jitter) * a + GlowColor * 0.18 * alpha, a);
    }

    float ndl = saturate(dot(n, KeyDir));
    float fresnel = pow(1.0 - saturate(facing), 2.5);
    float3 h = normalize(KeyDir + ViewDir);
    float spec = pow(saturate(dot(n, h)), 60.0);
    float shade = 0.22 + 0.38 * ndl + 0.14 * jitter;
    float a = saturate(0.30 + 0.55 * fresnel) * alpha;
    float3 col = BodyColor * shade + RimColor * fresnel;
    // 미리 곱한 알파 + 덧더함(속 푸른 빛·가장자리 야광·번쩍임 — 블룸이 번짐)
    float3 add = (GlowColor * (0.30 + 0.15 * jitter) + RimColor * fresnel * Glow + spec * 2.2) * alpha;
    return float4(col * a + add, a);
}

technique IceShard
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};

// 자폭 파편의 등각 투영과 깊이는 RoomMesh.fx와 맞춘다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 ToClip;
float4x4 Model;
float2 Iso;
float2 HeatAlpha;
float2 Camera, ViewSize;
float Occlude;
texture Ground;
sampler2D GroundSampler = sampler_state
{
    Texture = <Ground>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
texture BoneSurface;
sampler2D BoneSampler = sampler_state
{
    Texture = <BoneSurface>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Clamp; AddressV = Clamp;
};

struct VOut
{
    float4 Position : SV_POSITION;
    float3 Nrm : TEXCOORD0;
    float3 Surface : TEXCOORD1;
    float3 Local : TEXCOORD2;
    float3 World : TEXCOORD3;
};

VOut MainVS(float3 pos : POSITION0, float3 normal : NORMAL0, float4 tangent : TANGENT0, float2 uv : TEXCOORD0)
{
    VOut o;
    float3 q = mul(float4(pos, 1), Model).xyz;
    float sx = 32.0 * (Iso.x + q.x - q.y);
    float sy = Iso.y + 16.0 * (q.x + q.y) - 39.1918 * q.z;
    float dmin = -0.6123724 * (2.0 * Iso.x + 2.0) - 3.0;
    float d = -0.6123724 * (q.x + q.y) - 0.5 * q.z;
    o.Position = mul(float4(sx, sy, saturate((d - dmin) / (2.2247448 - dmin)), 1), ToClip);
    o.Nrm = normalize(mul(float4(normal, 0), Model).xyz);
    o.Surface = float3(uv.x, 1.0 - uv.y, tangent.w);
    o.Local = pos;
    o.World = float3(sx, sy, sy + 39.1918 * q.z);
    return o;
}

float4 MainPS(VOut i) : COLOR0
{
    // 2D 유닛의 발 위치를 비교해 뒤로 날아가는 뼈가 몸 앞을 가로지르지 않게 한다.
    float4 g = tex2D(GroundSampler, (i.World.xy - Camera) / ViewSize);
    float foot = (g.r * 65280.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
    if (Occlude > .5 && g.a > .5 && foot > i.World.z + 2.0) discard;
    float3 n = normalize(i.Nrm);
    float heat = HeatAlpha.x;
    float key = saturate(dot(n, float3(-0.45, 0.53, 0.72)));
    float rim = pow(1.0 - saturate(dot(n, float3(.61237,.61237,.5))), 3.0);
    float grain = dot(tex2D(BoneSampler, i.Surface.xy).rgb, float3(.35,.49,.16));
    // 검게 탄 껍질과 안쪽의 잔열은 회전 중에도 같은 곳에 남는다.
    float3 q = i.Local;
    float fleck = dot(sin(q.zxy * 13.0 + 1.6 * sin(q * 17.0)), float3(.15,.1,.09));
    float ash = smoothstep(.39, .75, .28 - q.z * .28 + abs(q.x) * .24 + fleck);
    float3 ivory = float3(.95,.82,.68) * (.18 + .99 * grain);
    float3 color = lerp(ivory, float3(.13,.07,.045), ash) * (.33 + .87 * key + .22 * heat);
    color += float3(.15,.13,.11) * rim;
    // 뜨거운 단면은 안쪽부터 식고, 뼈 표면의 주황 반사는 그보다 빨리 사라진다.
    color += float3(1,.25,.03) * heat * heat * (.16 + .57 * rim + .41 * saturate(-n.z));
    color += float3(1,.18,.014) * (4.0 * ash * (1.0 - ash)) * heat;
    if (i.Surface.z > 1.5) color = float3(.15,.085,.045) + float3(1,.39,.065) * heat;
    if (i.Surface.z < .5) color = float3(.045,.018,.009);
    return float4(color, 1) * HeatAlpha.y;
}

technique Bones { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL MainPS(); } };

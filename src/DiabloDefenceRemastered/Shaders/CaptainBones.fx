// 해골 대장의 몸(CaptainFleshArt.cs, 2027-01-01). 뼈 둘을 섞어 자세를 잡고 지금 보이는 방향의 원화 색을 칠하는 것은 GraveBones.fx 와 같다.
//  빛은 둘뿐이다. 다음 타격을 알릴 때 입 안이 밝은 빨강으로 켜져 이 사이로 새고, 휘두르는 동안 날이 짧게 번뜩인다. 평소에는 둘 다 꺼져 있다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0
    #define PS_SHADERMODEL ps_4_0
#endif

float4 Frame;       // 칸 안의 몸 원점(xy)과 칸 크기(zw), 월드 px
float3 Lean;        // 맞아서 밀린 몸(Flesh.fx 와 같다)
float4 Body;        // 몸을 돌린 각의 코사인·사인, 보이는 방향, 몸의 한 단위가 월드 px 로 몇인지
float4 Call;        // 입 안의 빛, 시간, 날의 번뜩임, 발밑에서 바닥까지의 깊이(몸의 단위)
float4 Bones[164];  // 뼈 41개, 뼈마다 돌림과 옮김 세 줄과 (돌아간 각(45도가 1), 부품 번호, 0, 0)

struct VSIn
{
    float3 At : POSITION0;
    float4 Bone : BLENDINDICES0;      // 뼈 둘, 둘째 뼈의 몫, 종류. 0~200 은 입 안의 빛을 받는 몫, 250 은 미늘창의 날과 끝
    float4 P0 : COLOR0; float4 P1 : COLOR1; float4 P2 : COLOR2; float4 P3 : COLOR3; float4 P4 : COLOR4; float4 P5 : COLOR5; float4 P6 : COLOR6; float4 P7 : COLOR7;
};
struct VSOut { float4 Position : SV_POSITION; float3 Paint : TEXCOORD0; float3 Mark : TEXCOORD1; float3 Glow : TEXCOORD2; };

float3 Move(int k, float4 p) { return float3(dot(Bones[k], p), dot(Bones[k + 1], p), dot(Bones[k + 2], p)); }
// 이 방향의 색을 얼마나 쓰나. 두 방향 사이에서만 짧게 섞는다
float4 Share(float4 paint, float k, float side)
{
    float w = 1 - smoothstep(.26, .74, abs(frac((side - k) / 8 + .5) * 8 - 4));
    return float4(paint.rgb * w, w);
}

VSOut BodyVS(VSIn i)
{
    VSOut o;
    int a = int(i.Bone.x * 4 + .5), b = int(i.Bone.y * 4 + .5);
    float4 q = float4(i.At, 1);
    float3 m = lerp(Move(a, q), Move(b, q), i.Bone.z / 255);
    float3 p = float3(m.x * Body.x - m.y * Body.y, m.x * Body.y + m.y * Body.x, m.z);
    float3 at = float3(-p.x, p.z * .8660254 - p.y * .5, p.y * .8660254 + p.z * .5) * Body.w;
    float up = max(at.y, 0) / 100;
    at.xy = at.xy + Lean.xy * (up * (.45 + .55 * min(up, 1.2))) - float2(0, max(at.y, 0) * Lean.z);
    float2 c = float2(Frame.x + at.x, Frame.y - at.y) / Frame.zw;
    o.Position = float4(c.x * 2 - 1, 1 - c.y * 2, .5 - at.z / 400, 1);       // 천·머리카락(Flesh.fx)과 같은 깊이라야 뒤통수의 머리카락이 머리뼈에 가린다
    float side = Body.z + Bones[a + 3].x;
    float4 paint = Share(i.P0, 0, side) + Share(i.P1, 1, side) + Share(i.P2, 2, side) + Share(i.P3, 3, side) + Share(i.P4, 4, side) + Share(i.P5, 5, side) + Share(i.P6, 6, side) + Share(i.P7, 7, side);
    o.Paint = paint.rgb / max(paint.a, 1e-4);
    // 깃대(28)와 가로대(40), 미늘창(29), 종 망치(39)는 바닥 밑으로 들어간 만큼 가려져 돌바닥에 박혀 보인다.
    o.Mark = float3(Bones[a + 3].y, at.z, a == 112 || a == 116 || a == 156 || a == 160 ? m.z + Call.w + 1.5 : 1);
    float kind = i.Bone.w, got = kind / 200;
    // 이와 입 안은 달아오르고, 입가의 살에는 붉은 빛이 비친다.
    o.Glow = kind < 205 ? (float3(1.50, .17, .07) * got + float3(.30, .26, .12) * got * got * got) * Call.x : float3(.34, .36, .40) * Call.z;
    return o;
}

struct Both { float4 Color : COLOR0; float4 Data : COLOR1; };
Both BodyPS(VSOut i)
{
    clip(i.Mark.z);
    Both o;
    o.Color = float4(saturate(i.Paint * (1 - .55 * saturate(i.Glow.r - i.Glow.b)) + i.Glow), 1);
    o.Data = float4(i.Mark.x * 2, i.Mark.y, 0, 0);
    return o;
}

technique Body { pass P0 { VertexShader = compile VS_SHADERMODEL BodyVS(); PixelShader = compile PS_SHADERMODEL BodyPS(); } }

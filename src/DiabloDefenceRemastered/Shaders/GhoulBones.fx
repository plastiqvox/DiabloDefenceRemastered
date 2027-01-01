// 구울의 몸(GhoulFleshArt.cs, 2027-01-01). 뼈 둘을 섞어 자세를 잡고 지금 보이는 방향의 덧칠 색을 칠하는 것은 GraveBones.fx 와 같다.
//  여러 마리를 판 하나에 모아 그리므로 마리마다 Frame 만 바꾼다. 눈은 평소 탁한 호박색이고 예고와 돌진 때만 밝은 빨강이다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0
    #define PS_SHADERMODEL ps_4_0
#endif

float4 Frame;       // 판 안의 몸 원점(xy)과 판 크기(zw), 몸의 px
float3 Lean;        // 맞아서 밀린 몸(Flesh.fx 와 같다)
float4 Body;        // 몸을 돌린 각의 코사인·사인, 보이는 방향, 눈빛의 세기
float Lit;          // 덧칠 색에 곱하는 밝기. 시체는 몸에 얹던 빛(RimLight.fx)이 꺼진 만큼 올린다
float4 Bones[224];  // 뼈 56개, 뼈마다 돌림과 옮김 세 줄과 (돌아간 각(45도가 1), 부품 번호, 0, 0)

struct VSIn
{
    float3 At : POSITION0;
    float4 Bone : BLENDINDICES0;      // 뼈 둘, 둘째 뼈의 몫, 종류(1 은 눈)
    float4 P0 : COLOR0; float4 P1 : COLOR1; float4 P2 : COLOR2; float4 P3 : COLOR3; float4 P4 : COLOR4; float4 P5 : COLOR5; float4 P6 : COLOR6; float4 P7 : COLOR7;
};
struct VSOut { float4 Position : SV_POSITION; float3 Paint : TEXCOORD0; float2 Mark : TEXCOORD1; };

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
    float3 at = float3(-p.x, p.z * .8660254 - p.y * .5, p.y * .8660254 + p.z * .5);
    float up = max(at.y, 0) / 100;
    at.xy = at.xy + Lean.xy * (up * (.45 + .55 * min(up, 1.2))) - float2(0, max(at.y, 0) * Lean.z);
    float2 c = float2(Frame.x + at.x, Frame.y - at.y) / Frame.zw;
    o.Position = float4(c.x * 2 - 1, 1 - c.y * 2, .5 - at.z / 400, 1);
    float side = Body.z + Bones[a + 3].x;
    float4 paint = Share(i.P0, 0, side) + Share(i.P1, 1, side) + Share(i.P2, 2, side) + Share(i.P3, 3, side) + Share(i.P4, 4, side) + Share(i.P5, 5, side) + Share(i.P6, 6, side) + Share(i.P7, 7, side);
    o.Paint = paint.rgb / max(paint.a, 1e-4) * Lit;
    if (i.Bone.w > .5) o.Paint = lerp(o.Paint, float3(1, .24, .13), Body.w);
    o.Mark = float2(Bones[a + 3].y, at.z);
    return o;
}

struct Both { float4 Color : COLOR0; float4 Data : COLOR1; };
Both BodyPS(VSOut i)
{
    Both o;
    o.Color = float4(saturate(i.Paint), 1);
    o.Data = float4(i.Mark.x * 2, i.Mark.y, 0, 0);
    return o;
}

technique Body { pass P0 { VertexShader = compile VS_SHADERMODEL BodyVS(); PixelShader = compile PS_SHADERMODEL BodyPS(); } }

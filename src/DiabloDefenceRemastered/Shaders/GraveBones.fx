// 무덤지기의 몸(GraveFleshArt.cs, 2026-12-31). 뼈 둘을 섞어 자세를 잡고 지금 보이는 방향의 원화 색을 칠하는 것은 IsellaBones.fx 와 같다.
//  다른 점은 불이다. 가슴 등불이 비추는 몫을 점마다 구워 두었다가 등불의 세기만큼 얹고, 삽날에는 불이 옮겨붙는다.
//  평소의 불은 탁한 주황이고, 치기 직전(Fire.z)에만 밝은 빨강이다.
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
float4 Fire;        // 등불의 세기, 시간, 밝은 빨강의 몫
float4 Edge;        // 쉬는 자세에서 삽자루 쪽(xyz)과 그쪽으로 잰 날 끝의 자리
float4 Bones[160];  // 뼈 40개, 뼈마다 돌림과 옮김 세 줄과 (돌아간 각(45도가 1), 부품 번호, 붙은 불, 0)

struct VSIn
{
    float3 At : POSITION0;
    float4 Bone : BLENDINDICES0;      // 뼈 둘, 둘째 뼈의 몫, 종류. 0~200 은 등불 빛을 받는 몫, 206~219 꿰맨 틈에서 샌 빛을 받는 등살, 220 유리, 240 등의 꿰맨 틈, 250 삽날
    float4 P0 : COLOR0; float4 P1 : COLOR1; float4 P2 : COLOR2; float4 P3 : COLOR3; float4 P4 : COLOR4; float4 P5 : COLOR5; float4 P6 : COLOR6; float4 P7 : COLOR7;
};
struct VSOut { float4 Position : SV_POSITION; float3 Paint : TEXCOORD0; float2 Mark : TEXCOORD1; float3 Glow : TEXCOORD2; float4 Burn : TEXCOORD3; };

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
    o.Mark = float2(Bones[a + 3].y, at.z);
    float kind = i.Bone.w, power = Fire.x;
    float3 warm = lerp(float3(1.16, .33, .10), float3(1.42, .15, .06), Fire.z);      // 살에 비친 빛
    // 등에서는 꿰맨 틈으로 새는 빛이 신호다. 치기 직전에는 둘레의 살까지 붉게 번진다.
    float leak = .20 * pow(max(power, 0), 2.4) + .55 * Fire.z;
    o.Glow = kind < 205 ? warm * (kind / 200 * power)
        : kind < 219.5 ? warm * (leak * (kind - 206) / 13 * lerp(.45, .85, Fire.z))
        : kind < 230 ? lerp(float3(1.30, .50, .16), float3(1.50, .42, .16), Fire.z) * power
        : kind < 245 ? warm * leak : 0;
    o.Burn = float4(i.At, kind > 245 ? Bones[a + 3].z : 0);
    return o;
}

float Hash(float2 p) { p = frac(p * float2(.1031, .1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.y); }
float Noise(float2 x)
{
    float2 c = floor(x), f = frac(x); f = f * f * (3 - 2 * f);
    return lerp(lerp(Hash(c), Hash(c + float2(1, 0)), f.x), lerp(Hash(c + float2(0, 1)), Hash(c + float2(1, 1)), f.x), f.y);
}

struct Both { float4 Color : COLOR0; float4 Data : COLOR1; };
Both BodyPS(VSOut i)
{
    Both o;
    float3 c = i.Paint + i.Glow;
    if (i.Burn.w > .01)
    {
        // 달궈진 쇠: 날 끝에서 자루 쪽으로 식어 가고, 얼룩을 따라 숨 쉬듯 일렁인다.
        float along = saturate((dot(i.Burn.xyz, Edge.xyz) - Edge.w) / 30);
        float2 spot = float2(dot(i.Burn.xyz, float3(.31, .23, .11)), dot(i.Burn.xyz, float3(-.12, .19, .34)));
        float heat = i.Burn.w * lerp(1.15, .10, along) * (.55 + .9 * Noise(spot * 1.6 + float2(0, -Fire.y * 1.7)));
        float3 hot = lerp(float3(1.05, .40, .11), float3(1.45, .22, .08), Fire.z) + float3(.35, .55, .30) * saturate(heat - 1.1);
        c = lerp(c, c * .55 + hot * min(heat, 1.5), saturate(heat * 1.1));
    }
    o.Color = float4(saturate(c), 1);
    o.Data = float4(i.Mark.x * 2, i.Mark.y, 0, 0);
    return o;
}

technique Body { pass P0 { VertexShader = compile VS_SHADERMODEL BodyVS(); PixelShader = compile PS_SHADERMODEL BodyPS(); } }

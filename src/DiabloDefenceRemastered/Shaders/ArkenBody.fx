// 아르켄의 몸(ArkenKingArt.cs). 점마다 뼈 넷을 섞어 자세를 잡고, 그림에서 옮긴 색을 그대로 칠한다. 명암이 이미 그림에 있어 빛을 새로 얹지 않는다. 촉수와 종양의 젖은 빛, 머리칼의 그늘과 물기만 따로 얹는다.
//  부품이 몸에서 돌아간 만큼 옆 방향의 그림을 골라, 몸을 틀어도 그림의 빛이 화면에 붙어 있게 한다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0
    #define PS_SHADERMODEL ps_4_0
#endif

float4 Frame;                // 칸 안의 발 자리(xy)와 칸 크기(zw), 월드 px
float4 Unit;                 // 모형 단위의 크기(월드 px), 몸을 돌린 각의 코사인·사인, 점액이 흐른 시간(초)
float4 Look;                 // 보는 쪽(45도를 1로, 이어진 값), 지팡이 고리의 빛, 촉수의 젖은 빛의 세기, 문짝 아랫부분이 비치는 정도
float4 Bones[240];           // 뼈 60개, 뼈마다 돌림과 옮김 세 줄과 (돌아간 각, 보임)

static const float3 Up = float3(0, .5, .8660254), Eye = float3(0, -.8660254, .5);
static const float3 Half = float3(-.2714, -.6602, .7003);      // 화면 왼쪽 위에서 드는 빛(-.50, -.35, .79)과 보는 쪽의 가운데
static const float3 Other = float3(.3358, -.6245, .7051);      // 오른쪽에서 되비치는 약한 빛(.60, -.25, .76)과 보는 쪽의 가운데. 휘어 돌아간 반대쪽 살도 젖어 보이게 한다

struct VSIn
{
    float3 At : POSITION0; float4 Bone : BLENDINDICES0; float4 Much : BLENDWEIGHT0; float4 Skin : COLOR0;
    float4 P0 : COLOR1; float4 P1 : COLOR2; float4 P2 : COLOR3; float4 P3 : COLOR4; float4 P4 : COLOR5; float4 P5 : COLOR6; float4 P6 : COLOR7; float4 P7 : COLOR8;
    float4 Wet : NORMAL0;     // 결과 젖은 정도. 색이 아니어서 0~255 로 들어온다. 1~24 는 머리칼이고 뿌리에서 끝까지다(모형 도구 hair.py)
};
struct VSOut { float4 Position : SV_POSITION; float4 Paint : TEXCOORD0; float4 More : TEXCOORD1; float4 Wet : TEXCOORD2; float3 Rest : TEXCOORD3; float Hair : TEXCOORD4; };

// 이 방향의 그림을 얼마나 쓰나. 두 방향 사이에서만 짧게 섞고, 그 방향에서 안 보이던 점의 색은 짝이 없을 때만 쓴다
float4 Share(float4 paint, float k, float side)
{
    float far = abs(frac((side - k) / 8 + .5) * 8 - 4), w = (1 - smoothstep(.28, .72, far)) * lerp(.06, 1, step(.9, paint.a));
    return float4(paint.rgb * w, w);
}
float3 Move(int k, float4 p) { return float3(dot(Bones[k], p), dot(Bones[k + 1], p), dot(Bones[k + 2], p)); }
float3 Turn(int k, float3 n) { return float3(dot(Bones[k].xyz, n), dot(Bones[k + 1].xyz, n), dot(Bones[k + 2].xyz, n)); }
VSOut BodyVS(VSIn i)
{
    VSOut o;
    int4 k = int4(i.Bone * 4 + .5);
    float4 q = float4(i.At, 1), w = i.Much / dot(i.Much, 1);      // MonoGame 은 색으로 쓰지 않는 바이트를 0~255 그대로 넘긴다
    float3 m = Move(k.x, q) * w.x + Move(k.y, q) * w.y + Move(k.z, q) * w.z + Move(k.w, q) * w.w;
    float3 p = float3(m.x * Unit.y - m.y * Unit.z, m.x * Unit.z + m.y * Unit.y, m.z);
    float2 at = float2(p.x, -dot(p, Up)) * Unit.x + Frame.xy;
    o.Position = float4(at.x / Frame.z * 2 - 1, 1 - at.y / Frame.w * 2, .5 - dot(p, Eye) / 160, 1);
    float4 turn = Bones[k.x + 3];
    float side = Look.x + turn.x;
    float4 c = Share(i.P0, 0, side) + Share(i.P1, 1, side) + Share(i.P2, 2, side) + Share(i.P3, 3, side) + Share(i.P4, 4, side) + Share(i.P5, 5, side) + Share(i.P6, 6, side) + Share(i.P7, 7, side);
    o.Paint = float4(c.rgb / max(c.a, 1e-4), i.Skin.a * step(.5, turn.y));
    o.More = float4(p.z, i.Skin.r, i.Skin.g * Look.y, i.Skin.b);
    float3 n = i.Wet.xyz / 127.5 - 1;
    n = Turn(k.x, n) * w.x + Turn(k.y, n) * w.y + Turn(k.z, n) * w.z + Turn(k.w, n) * w.w;
    o.Wet = float4(n.x * Unit.y - n.y * Unit.z, n.x * Unit.z + n.y * Unit.y, n.z, i.Wet.w < 24.5 ? 0 : i.Wet.w / 255 * Look.z);
    o.Hair = i.Wet.w < 24.5 ? i.Wet.w : 0;
    o.Rest = i.At;
    return o;
}
float4 BodyPS(VSOut i) : COLOR0
{
    clip(min(i.Paint.a - .5, i.More.x + .04));
    float3 c = i.Paint.rgb + i.More.y * .6 * float3(1, .55, .2);
    c = c * (1 + .55 * i.More.w) + i.More.w * float3(.075, .062, .044);      // 뼈 다리의 닳은 끝
    c = c * lerp(1, float3(2.3, 1.9, 1.3), i.More.z) + i.More.z * float3(.20, .11, .02);
    // 젖은 빛: 자세를 따라 살 위를 미끄러지고, 흘러내리는 점액의 잔물결에 끊긴다. 검은 골에는 얹지 않는다
    float3 q = i.Rest * 6.5 + float3(0, 0, Unit.w * 3.6);
    float3 ripple = sin(q.yzx + 1.7 * sin(q.zxy * .53 + Unit.w * .7)) + .6 * sin(q.zxy * 2.3 - Unit.w * 1.1);
    float3 n = normalize(i.Wet.xyz + ripple * .13 + 1e-4);
    float shine = dot(n, Half), back = dot(n, Other), side = 1 - abs(dot(n, Eye));
    float3 wet = (.30 * smoothstep(.78, .96, shine) + .16 * smoothstep(.82, .97, back)) * float3(1, .56, .54);
    wet += (1.05 * smoothstep(.955, .993, shine) + .55 * smoothstep(.965, .994, back)) * float3(1, .86, .86);
    wet += .70 * side * side * side * smoothstep(.15, .75, dot(n, float3(-.62, 0, .78))) * step(0, ripple.x + ripple.y + .3) * float3(1, .62, .62);      // 빛이 드는 쪽 가장자리에만, 물결마다 끊어서
    c += i.Wet.w * lerp(.25, 1, smoothstep(.02, .14, max(c.r, max(c.g, c.b)))) * wet * (1 - .35 * saturate(c));
    // 머리칼: 관 밑의 뿌리는 어둡게 묻히고, 젖은 끝은 가닥의 등을 따라 가늘게 빛난다
    float hair = step(.5, i.Hair), down = saturate((i.Hair - 1) / 23);
    c *= lerp(1, lerp(.74, 1, smoothstep(0, .13, down)), hair);
    c += hair * Look.z * (.35 + .65 * down) * (.85 * smoothstep(.90, .99, shine) * float3(1, .84, .62) + .40 * smoothstep(.93, .99, back) * float3(1, .72, .48)) * smoothstep(.10, .42, max(c.r, max(c.g, c.b)));
    // 문짝 뒤에서 촉수가 솟을 때만 왕관 장식 아래가 비친다. 거의 검은 픽셀은 구운 그림자로 여겨져 버려지므로 조금 밝혀 둔다(SpriteNoShadow.fx)
    float thin = 1 - Look.w * .62 * (1 - smoothstep(3.6, 7.8, i.More.x));
    c = lerp(max(c, .085), c, step(.999, thin));
    return float4(saturate(c) * thin, thin);
}

technique Body { pass P0 { VertexShader = compile VS_SHADERMODEL BodyVS(); PixelShader = compile PS_SHADERMODEL BodyPS(); } }

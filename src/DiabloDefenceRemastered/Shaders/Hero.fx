// 주인공의 실시간 3D 몸(LiveHero.cs). 칸 하나에 그려 스프라이트처럼 쓴다.
//  Body: 원화를 입힌 면에 옅은 해와 하늘빛을 얹는다. 알파에는 해를 받은 정도, 둘째 타깃에는 부품 번호(깃은 음수), 카메라 쪽 거리, 면이 보는 쪽(화면 오른쪽, 위)을 적는다.
//  Ink: 가려진 자리의 그늘과, 부품이 바뀌는 자리의 먹선을 넣는다.
//  Fine·Half·Small: 칸 크기로 줄이고 무뎌진 결을 되살린다. 결과는 다른 유닛 그림처럼 미리 곱한 알파의 sRGB 색이다.
//  Relief: 면이 보는 쪽을 칸 크기로 모은다. 게임의 빛(NormalWrite.fx 의 Body)이 읽는다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0
    #define PS_SHADERMODEL ps_4_0
#endif

float4 Frame;     // 칸 안의 발 자리(xy)와 칸 크기(zw), 월드 px
float4 Texel;     // 읽는 그림의 화소 하나(xy), 월드 px 하나의 크기(zw)
float Spread;     // Relief: 나올 화소 하나를 4×4 로 나눈 간격(읽는 그림의 화소)

texture Skin;
sampler2D SkinSampler = sampler_state { Texture = <Skin>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture Color;
sampler2D ColorSampler : register(s0) = sampler_state { Texture = <Color>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture Data;
sampler2D DataSampler : register(s1) = sampler_state { Texture = <Data>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };

static const float Self = .62, Sky = .30, Sun = .2865;
static const float Lift = 1.6, FeatherLift = 2.1, Dim = .03;          // 원화는 이미 어둠 속의 그림이고 게임의 빛이 한 번 더 곱해진다. 그래서 어두운 데(Dim)를 밝혀 두되 밝은 데는 그대로 둔다. 깃은 더 밝힌다
static const float3 SunAt = float3(-.369, .184, .911);     // 화면 오른쪽, 위, 카메라 쪽

float3 ToLinear(float3 c) { return pow(max(c, 0), 2.2); }
float3 ToSrgb(float3 c) { return pow(max(c, 0), 1 / 2.2); }

struct VSIn
{
    float3 At : POSITION0;       // 화면 오른쪽, 위, 카메라 쪽(월드 px, 발에서 잼)
    float4 Normal : COLOR0;
    float4 Kind : COLOR1;        // 밝기, 부품 번호의 낮은 자리와 높은 자리, 깃인지
    float2 UV : TEXCOORD0;
};
struct VSOut
{
    float4 Position : SV_POSITION;
    float2 UV : TEXCOORD0;
    float3 Normal : TEXCOORD1;
    float3 Kind : TEXCOORD2;     // 밝기, 부품 번호, 카메라 쪽 거리
};

VSOut BodyVS(VSIn i)
{
    VSOut o;
    float2 c = float2(Frame.x + i.At.x, Frame.y - i.At.y) / Frame.zw;
    o.Position = float4(c.x * 2 - 1, 1 - c.y * 2, .5 - i.At.z / 400, 1);
    o.UV = i.UV;
    o.Normal = i.Normal.xyz * 2 - 1;
    o.Kind = float3(i.Kind.x * 255 / 160, (i.Kind.y * 255 + i.Kind.z * 65280) * (i.Kind.w > .5 ? -1 : 1), i.At.z);
    return o;
}

struct Both { float4 Color : COLOR0; float4 Data : COLOR1; };
Both BodyPS(VSOut i)
{
    Both o;
    float4 skin = tex2D(SkinSampler, i.UV);
    clip(skin.a - .45);
    float3 n = normalize(i.Normal);
    n = n.z < 0 ? -n : n;
    float sun = saturate(dot(n, SunAt));
    float3 c = ToLinear(skin.rgb) * i.Kind.x * (Self + Sky + Sun * sun);
    float bright = dot(c, float3(.2126, .7152, .0722));
    c = lerp(bright, c, .68) * (1 + (i.Kind.y < 0 ? FeatherLift : Lift) / (1 + bright / Dim));          // 밝히면 가죽은 주황으로, 깃은 보라로 뜨므로 빛깔을 조금 뺀다
    o.Color = float4(ToSrgb(saturate(c)), (1 + 254 * sun) / 255);
    o.Data = float4(i.Kind.yz, n.xy);
    return o;
}

static const float2 Ring[8] = { float2(1, 0), float2(-1, 0), float2(0, 1), float2(0, -1), float2(1, 1), float2(-1, 1), float2(1, -1), float2(-1, -1) };
float4 InkPS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
    float4 color = tex2Dlod(ColorSampler, float4(uv, 0, 0));
    float2 own = tex2Dlod(DataSampler, float4(uv, 0, 0)).xy;
    float ink = 0, closed = 0, shade = 0;
    // 먹선: 부품이 바뀌는 자리에서 뒤쪽 면에 긋는다. 깃끼리는 옅게, 다른 부품 사이는 또렷하게
    for (int k = 0; k < 8; k++)
    {
        float2 other = tex2Dlod(DataSampler, float4(uv + Ring[k] * Texel.xy, 0, 0)).xy;
        float up = other.y - own.y, step = saturate(up / 2.2);
        float line_ = own.x < 0 && other.x < 0 ? .10 + .42 * step : .35 + .65 * step;
        ink = max(ink, abs(other.x - own.x) > .5 && up > .02 ? line_ : 0);
        // 하늘빛을 가리는 둘레
        float2 far = Ring[k] * (k % 2 == 0 ? 1.6 : 4.2) * (k < 4 ? 1 : .707);
        up = tex2Dlod(DataSampler, float4(uv + far * Texel.zw, 0, 0)).y - own.y;
        closed += smoothstep(.2, 1.6, up) * (1 - smoothstep(6, 12, up));
    }
    // 해가 오는 쪽으로 훑어 앞을 막은 것이 있으면 그늘
    for (int s = 0; s < 10; s++)
    {
        float t = .7 + 1.25 * s;
        float up = tex2Dlod(DataSampler, float4(uv + float2(SunAt.x, -SunAt.y) * t * Texel.zw, 0, 0)).y - own.y - SunAt.z * t;
        shade = max(shade, smoothstep(.1, .8, up) * (1 - smoothstep(8, 14, up)) * (1 - .05 * s));
    }
    float sun = (color.a * 255 - 1) / 254, all = Self + Sky + Sun * sun;
    float3 c = ToSrgb(ToLinear(color.rgb) * (1 - (Sky * .85 * closed / 8 + Sun * sun * shade) / all));
    c = c * (1 - .35 * ink) + float3(.05, .035, .05) * .14 * ink;
    return color.a > 0 ? float4(ToLinear(c), 1) : 0;
}

// 두 배로 그린 그림의 2×2 를 한 화소로
float4 Pixel(float2 uv)
{
    float4 c = tex2Dlod(ColorSampler, float4(uv, 0, 0));
    return float4(ToSrgb(c.rgb / max(c.a, 1e-4)) * c.a, c.a);
}
float4 Sharp(float4 own, float3 around) { return float4(min(own.rgb + max(own.rgb - around / 9, -own.rgb) * .55 * own.a, own.a), own.a); }
float4 FinePS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
    float4 own = Pixel(uv);
    float3 around = own.rgb;
    for (int k = 0; k < 8; k++) around += Pixel(uv + Ring[k] * 2 * Texel.xy).rgb;
    return Sharp(own, around);
}
float4 HalfPS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
    float4 p[16];
    for (int k = 0; k < 16; k++) p[k] = Pixel(uv + (float2(k % 4, k / 4) - 1.5) * 2 * Texel.xy);
    float4 sum = 0;
    for (int y = 1; y < 3; y++)
        for (int x = 1; x < 3; x++)
        {
            float3 around = 0;
            for (int j = -1; j < 2; j++) for (int i = -1; i < 2; i++) around += p[(y + j) * 4 + x + i].rgb;
            sum += Sharp(p[y * 4 + x], around);
        }
    return sum / 4;
}
float4 SmallPS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
    float4 sum = 0;
    for (int k = 0; k < 16; k++) sum += Pixel(uv + (float2(k % 4, k / 4) - 1.5) * 2 * Texel.xy);
    return sum / 16;
}

// 화면 오른쪽·위(0.5 가 0), 깃의 몫, 몸이 있는지
float4 ReliefPS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
    float4 sum = 0;
    for (int k = 0; k < 16; k++)
    {
        float4 d = tex2Dlod(DataSampler, float4(uv + (float2(k % 4, k / 4) - 1.5) * Spread * Texel.xy, 0, 0));
        sum += abs(d.x) > .5 ? float4(d.zw, d.x < 0 ? 1 : 0, 1) : 0;
    }
    return sum.w > 0 ? float4(sum.xy / sum.w * .5 + .5, sum.z / sum.w, 1) : 0;
}

technique Body { pass P0 { VertexShader = compile VS_SHADERMODEL BodyVS(); PixelShader = compile PS_SHADERMODEL BodyPS(); } }
technique Ink { pass P0 { PixelShader = compile PS_SHADERMODEL InkPS(); } }
technique Fine { pass P0 { PixelShader = compile PS_SHADERMODEL FinePS(); } }
technique Half { pass P0 { PixelShader = compile PS_SHADERMODEL HalfPS(); } }
technique Small { pass P0 { PixelShader = compile PS_SHADERMODEL SmallPS(); } }
technique Relief { pass P0 { PixelShader = compile PS_SHADERMODEL ReliefPS(); } }

// 모르덴의 실시간 3D 몸(MordenFleshArt.cs, 2026-12-27). 판 하나에 그려 스프라이트처럼 쓴다.
//  Body·Trim: 원화에서 옮긴 살결에 자세마다의 밝기를 곱하고, 젖은 살의 반사를 얹는다. 둘째 타깃에는 부품 번호와 젖은 정도, 카메라 쪽 거리, 면이 보는 쪽(화면 오른쪽, 위)을 적는다.
//  Paint: 이셀라의 몸(IsellaFleshArt.cs, 2026-12-28). 원화의 명암을 그대로 쓰므로 빛을 새로 얹지 않는다. 먹선도 겹친 자리의 옅은 그늘만 남긴다(PaintInk).
//  Ink: 앞의 것이 뒤에 드리우는 그늘과 먹선. Down: 두 곱으로 그린 것을 판 크기로 줄인다. Relief: 면이 보는 쪽과 젖은 정도(NormalWrite.fx 의 Body 가 읽는다).
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0
    #define PS_SHADERMODEL ps_4_0
#endif

float4 Frame;     // 칸 안의 몸 원점(xy)과 칸 크기(zw), 월드 px
float4 Texel;     // 읽는 그림의 화소 하나(xy), 월드 px 하나의 크기(zw)
float Spread;     // Relief: 나올 화소 하나를 4×4 로 나눈 간격(읽는 그림의 화소)
float3 Lean;      // 맞아서 밀린 몸: 머리 높이에서 밀린 거리(xy, 위가 +, 월드 px)와 눌린 몫. 발은 제자리다
float Time;       // 물기가 흘러내리는 시계(초)

texture Skin;
sampler2D SkinSampler = sampler_state { Texture = <Skin>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; AddressU = Wrap; AddressV = Clamp; };
texture Noise;
sampler2D NoiseSampler = sampler_state { Texture = <Noise>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; AddressU = Wrap; AddressV = Wrap; };
texture Color;
sampler2D ColorSampler : register(s0) = sampler_state { Texture = <Color>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture Data;
sampler2D DataSampler : register(s1) = sampler_state { Texture = <Data>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };

static const float Bright = 1.75;                          // FleshMesh.Bright
static const float3 SunAt = float3(-.374, .366, .852);     // 화면 오른쪽, 위, 카메라 쪽. 원화의 해와 같다
static const float3 SkyAt = float3(.52, .74, .43);         // 뒤에서 넘어오는 옅은 빛
static const float3 Luma = float3(.2126, .7152, .0722);

float3 ToLinear(float3 c) { return pow(max(c, 0), 2.2); }
float3 ToSrgb(float3 c) { return pow(max(c, 0), 1 / 2.2); }

struct VSIn
{
    float3 At : POSITION0;       // 화면 오른쪽, 위, 카메라 쪽(월드 px, 몸 원점에서 잼)
    float4 Normal : COLOR0;      // 알파는 밝기
    float2 UV : TEXCOORD0;
    float4 Rest : TEXCOORD1;     // 대기 자세의 자리와 부품 번호
};
struct VSOut
{
    float4 Position : SV_POSITION;
    float2 UV : TEXCOORD0;
    float3 Normal : TEXCOORD1;
    float3 At : TEXCOORD2;
    float4 Rest : TEXCOORD3;
    float Shade : TEXCOORD4;
};

// 높이 오를수록 더 밀린다
float2 Leant(float2 at)
{
    float up = max(at.y, 0) / 100;
    return at + Lean.xy * (up * (.45 + .55 * min(up, 1.2))) - float2(0, max(at.y, 0) * Lean.z);
}

VSOut BodyVS(VSIn i)
{
    VSOut o;
    float2 at = Leant(i.At.xy);
    float2 c = float2(Frame.x + at.x, Frame.y - at.y) / Frame.zw;
    o.Position = float4(c.x * 2 - 1, 1 - c.y * 2, .5 - i.At.z / 400, 1);
    o.UV = i.UV;
    o.Normal = i.Normal.xyz * 2 - 1;
    o.At = i.At;
    o.Rest = float4(i.Rest.xyz * .01, i.Rest.w);
    o.Shade = i.Normal.w * Bright;
    return o;
}

struct Both { float4 Color : COLOR0; float4 Data : COLOR1; };

// 살 위로 천천히 흘러내리는 물기(0..1). 대기 자세의 자리에 붙어 몸이 움직여도 미끄러지지 않는다
float Film(float3 rest)
{
    float around = (rest.x + rest.y * .8) * .021;
    float a = tex2D(NoiseSampler, float2(around, rest.z * .010 + Time * .008)).r;
    float b = tex2D(NoiseSampler, float2(around * 2.3 + .37, rest.z * .031 + Time * .021)).g;
    return saturate(a * .62 + b * .55);
}

Both Shaded(VSOut i, float4 skin, float wet, float bump)
{
    Both o;
    float3 n = normalize(i.Normal);
    n = n.z < 0 ? -n : n;
    // 살결의 밝고 어두운 결을 얕은 요철로 읽는다. 화면에서 한 화소 옆의 결과 견주므로 그림의 방향과 상관없다
    float2 across = ddx(i.UV), down = ddy(i.UV);
    float own = dot(skin.rgb, Luma);
    float2 rise = float2(dot(tex2Dgrad(SkinSampler, i.UV + across * 1.4, across, down).rgb, Luma), dot(tex2Dgrad(SkinSampler, i.UV + down * 1.4, across, down).rgb, Luma)) - own;
    float2 span = float2(ddx(i.At.x), ddy(i.At.y));
    float2 lean = rise / (abs(span) > 1e-5 ? span * 1.4 : 1) * bump;
    lean *= min(1, 1.1 / max(length(lean), 1e-4));
    float3 m = normalize(n - float3(lean, 0));

    float film = wet > .01 ? Film(i.Rest.xyz) : 0;
    wet *= (.45 + .85 * film);
    float open = saturate(i.Shade * 1.25 - .38);            // 가려진 자리에는 빛이 맺히지 않는다
    float sun = saturate(dot(m, normalize(SunAt + float3(0, 0, 1)))), sky = saturate(dot(m, normalize(SkyAt + float3(0, 0, 1))));
    float edge = 1 - saturate(m.z);
    float glint = pow(sun, 90) * 2.1 + pow(sun, 18) * .24;
    float cool = pow(sky, 46) * .75 + edge * edge * edge * .44 * saturate(m.y * .7 + .5);
    float3 c = skin.rgb * i.Shade * (1 - .13 * wet);        // 젖으면 조금 짙어진다
    float3 shine = (float3(1, .95, .84) * glint + float3(.80, .88, 1) * cool) * lerp(1, skin.rgb * 2.1, .4) * wet * open;
    c += shine * saturate(1.05 - c);                       // 이미 밝은 살은 덜 번들거려 허옇게 뜨지 않는다
    o.Color = float4(saturate(c), 1);
    o.Data = float4(i.Rest.w * 2 + saturate(wet) * .9, i.At.z, n.xy);
    return o;
}

Both BodyPS(VSOut i)
{
    float4 skin = tex2D(SkinSampler, i.UV);
    i.Shade *= 1.05;
    return Shaded(i, skin, skin.a, 1.4);
}

// 수염과 허리천: 그림의 투명한 데는 뚫린다. 뒤집힌 천은 어둡다
Both TrimPS(VSOut i)
{
    float4 skin = tex2D(SkinSampler, i.UV);
    clip(skin.a - .42);
    if (i.Rest.w > 3.5 && i.Normal.z < 0) i.Shade *= .55;
    return Shaded(i, skin, i.Rest.w > 3.5 ? .16 : .34, .8);
}

struct PaintIn { float3 At : POSITION0; float2 UV : TEXCOORD0; float2 Mark : TEXCOORD1; };   // Mark: 밝기, 부품 번호
struct PaintOut { float4 Position : SV_POSITION; float2 UV : TEXCOORD0; float3 Mark : TEXCOORD1; };

PaintOut PaintVS(PaintIn i)
{
    PaintOut o;
    float2 at = Leant(i.At.xy);
    float2 c = float2(Frame.x + at.x, Frame.y - at.y) / Frame.zw;
    o.Position = float4(c.x * 2 - 1, 1 - c.y * 2, .5 - i.At.z / 400, 1);
    o.UV = i.UV;
    o.Mark = float3(i.Mark, i.At.z);
    return o;
}

Both PaintPS(PaintOut i)
{
    Both o;
    float4 skin = tex2D(SkinSampler, i.UV);
    clip(skin.a - .5);
    o.Color = float4(saturate(skin.rgb * i.Mark.x), 1);
    o.Data = float4(i.Mark.y * 2, i.Mark.z, 0, 0);
    return o;
}

static const float2 Ring[8] = { float2(1, 0), float2(-1, 0), float2(0, 1), float2(0, -1), float2(1, 1), float2(-1, 1), float2(1, -1), float2(-1, -1) };
float4 Inked(float2 uv, float press)   // press: 그늘과 먹선의 세기
{
    float4 color = tex2Dlod(ColorSampler, float4(uv, 0, 0));
    float2 own = tex2Dlod(DataSampler, float4(uv, 0, 0)).xy;
    float ink = 0, closed = 0, shade = 0;
    for (int k = 0; k < 8; k++)
    {
        float2 other = tex2Dlod(DataSampler, float4(uv + Ring[k] * Texel.zw * .19, 0, 0)).xy;
        float up = other.y - own.y;
        // 앞의 살이 뒤의 살을 덮는 자리에 얇은 먹선. 부품이 바뀌는 데는 조금 더 또렷하다
        ink = max(ink, other.x > .5 ? saturate((up - 1.6) / 5) * (abs(floor(other.x * .5) - floor(own.x * .5)) > .5 ? .8 : .55) : 0);
        float2 far = Ring[k] * (k % 2 == 0 ? 2.2 : 5.5) * (k < 4 ? 1 : .707);
        up = tex2Dlod(DataSampler, float4(uv + far * Texel.zw, 0, 0)).y - own.y;
        closed += smoothstep(1.2, 4, up) * (1 - smoothstep(12, 20, up));
    }
    for (int s = 0; s < 9; s++)
    {
        float t = 1.2 + 1.7 * s;
        float up = tex2Dlod(DataSampler, float4(uv + float2(SunAt.x, -SunAt.y) * t * Texel.zw, 0, 0)).y - own.y - SunAt.z * t * .35;
        shade = max(shade, smoothstep(1, 3.4, up) * (1 - smoothstep(12, 20, up)) * (1 - .07 * s));
    }
    float3 c = color.rgb * (1 - (.30 * closed / 8 + .20 * shade) * press) * (1 - .5 * ink * press);
    return color.a > 0 ? float4(ToLinear(c), 1) : 0;
}
float4 InkPS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0 { return Inked(uv, 1); }
float4 PaintInkPS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0 { return Inked(uv, .45); }

float4 Pixel(float2 uv)
{
    float4 c = tex2Dlod(ColorSampler, float4(uv, 0, 0));
    return float4(ToSrgb(c.rgb / max(c.a, 1e-4)) * c.a, c.a);
}
// 되살리는 손질은 하지 않는다. 살결의 얼룩이 화소마다 튀어 움직일 때 자글거린다.
float4 DownPS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
    float2 t = .5 * Texel.xy;   // 화소 하나에 넷
    return (Pixel(uv + t) + Pixel(uv - t) + Pixel(uv + float2(t.x, -t.y)) + Pixel(uv + float2(-t.x, t.y))) / 4;
}

float4 ReliefPS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
    float4 sum = 0;
    for (int k = 0; k < 16; k++)
    {
        float4 d = tex2Dlod(DataSampler, float4(uv + (float2(k % 4, k / 4) - 1.5) * Spread * Texel.xy, 0, 0));
        sum += d.x > .5 ? float4(d.zw, frac(d.x * .5) * 2, 1) : 0;
    }
    return sum.w > 0 ? float4(sum.xy / sum.w * .5 + .5, saturate(sum.z / sum.w), 1) : 0;
}

technique Body { pass P0 { VertexShader = compile VS_SHADERMODEL BodyVS(); PixelShader = compile PS_SHADERMODEL BodyPS(); } }
technique Trim { pass P0 { VertexShader = compile VS_SHADERMODEL BodyVS(); PixelShader = compile PS_SHADERMODEL TrimPS(); } }
technique Paint { pass P0 { VertexShader = compile VS_SHADERMODEL PaintVS(); PixelShader = compile PS_SHADERMODEL PaintPS(); } }
technique PaintInk { pass P0 { PixelShader = compile PS_SHADERMODEL PaintInkPS(); } }
technique Ink { pass P0 { PixelShader = compile PS_SHADERMODEL InkPS(); } }
technique Down { pass P0 { PixelShader = compile PS_SHADERMODEL DownPS(); } }
technique Relief { pass P0 { PixelShader = compile PS_SHADERMODEL ReliefPS(); } }

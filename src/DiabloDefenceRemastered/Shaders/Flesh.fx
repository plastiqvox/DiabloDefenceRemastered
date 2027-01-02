// 모르덴의 실시간 3D 몸(MordenFleshArt.cs, 2026-12-27). 판 하나에 그려 스프라이트처럼 쓴다.
//  Body·Trim: 원화에서 옮긴 살결에 자세마다의 밝기를 곱하고, 젖은 살의 반사를 얹는다. 둘째 타깃에는 부품 번호와 젖은 정도, 카메라 쪽 거리, 면이 보는 쪽(화면 오른쪽, 위)을 적는다.
//  Paint: 이셀라의 몸(IsellaFleshArt.cs, 2026-12-28). 무덤지기와 같이 쓴다. 천과 머리칼은 방향마다의 덧칠 그림을 쓴다. 먹선은 겹친 자리의 옅은 그늘만 남긴다(PaintInk).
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
float4 Lumps[20]; // 살 속에서 부푼 담즙(MordenBile): 대기 자세의 자리(xyz)와 살을 미는 높이
float2 Looks[20]; // 그 반경과 비치는 세기
float Mix;        // 도는 몸에 비치는 다음 방향의 살결(0..1). 서 있으면 0

texture Skin;
sampler2D SkinSampler = sampler_state { Texture = <Skin>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; AddressU = Wrap; AddressV = Clamp; };
texture Next;
sampler2D NextSampler = sampler_state { Texture = <Next>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; AddressU = Wrap; AddressV = Clamp; };
texture Noise;
sampler2D NoiseSampler = sampler_state { Texture = <Noise>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; AddressU = Wrap; AddressV = Wrap; };
texture Color;
sampler2D ColorSampler : register(s0) = sampler_state { Texture = <Color>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture Data;
sampler2D DataSampler : register(s1) = sampler_state { Texture = <Data>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };

static const float Knead = .8, Stain = 1.3, Blood = 1, Dusk = .78, Drip = .5, Gloss = 1.15;   // 결을 벌리는 몫, 얼룩의 색, 핏기, 살의 밝기, 물기의 굴곡, 번들거림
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

// 부푼 담즙이 살을 미는 높이(x)와 비치는 세기(y)
float2 Bile(float3 rest)
{
    float2 sum = 0;
    [unroll] for (int k = 0; k < 20; k++)
    {
        float3 d = rest - Lumps[k].xyz;
        float far = dot(d, d) / max(Looks[k].x * Looks[k].x, .01);
        sum += float2(Lumps[k].w * exp(-far * 1.6), Looks[k].y * exp(-far * .9));
    }
    return sum;
}

// 높이 오를수록 더 밀린다
float2 Leant(float2 at)
{
    float up = max(at.y, 0) / 100;
    return at + Lean.xy * (up * (.45 + .55 * min(up, 1.2))) - float2(0, max(at.y, 0) * Lean.z);
}

VSOut BodyVS(VSIn i)
{
    VSOut o;
    if (i.Rest.w < 1.5) i.At += (i.Normal.xyz * 2 - 1) * Bile(i.Rest.xyz * .01).x;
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

float4 Fleshed(float2 uv, float2 x, float2 y) { return lerp(tex2Dgrad(SkinSampler, uv, x, y), tex2Dgrad(NextSampler, uv, x, y), Mix); }
float4 Fleshed(float2 uv) { return lerp(tex2D(SkinSampler, uv), tex2D(NextSampler, uv), Mix); }

Both Shaded(VSOut i, float4 skin, float wet, float bump, float raw)   // raw: 살의 몫. 허리천과 수염에는 핏기를 넣지 않는다
{
    Both o;
    float3 n = normalize(i.Normal);
    n = n.z < 0 ? -n : n;
    // 살결의 밝고 어두운 결을 얕은 요철로 읽는다. 화면에서 한 화소 옆의 결과 견주므로 그림의 방향과 상관없다
    float2 across = ddx(i.UV), down = ddy(i.UV);
    // 두 방향의 살결을 섞으면 어긋난 결끼리 지워져 거죽이 무뎌진다. 이웃한 두 그림의 닮은 정도(약 .68)만큼 되살린다
    float3 around = lerp(tex2Dlod(SkinSampler, float4(i.UV, 0, 4)), tex2Dlod(NextSampler, float4(i.UV, 0, 4)), Mix).rgb;
    float crisp = lerp(1, rsqrt(1 - .64 * Mix * (1 - Mix)), raw);
    skin.rgb = max(around + (skin.rgb - around) * crisp, 0);
    float own = dot(skin.rgb, Luma);
    // 살의 잔점까지 요철로 읽으면 젖은 반사가 화소마다 튄다. 살은 넓게 뭉친 결만 읽는다
    float2 wideX = across * lerp(1, 2.6, raw), wideY = down * lerp(1, 2.6, raw);
    float2 rise = (float2(dot(Fleshed(i.UV + across * 1.4, wideX, wideY).rgb, Luma), dot(Fleshed(i.UV + down * 1.4, wideX, wideY).rgb, Luma))
        - lerp(own, dot(Fleshed(i.UV, wideX, wideY).rgb, Luma), raw)) * crisp;
    float2 span = float2(ddx(i.At.x), ddy(i.At.y));
    float2 lean = rise / (abs(span) > 1e-5 ? span * 1.4 : 1) * bump;
    lean *= min(1, lerp(1.1, .8, raw) / max(length(lean), 1e-4));

    // 둘레의 평균보다 어두운 자리가 주름과 헌데다. 방의 빛을 곱하면 결이 허옇게 날아가므로 여기서 미리 벌려 둔다
    float about = max(dot(around, Luma), .02);
    float deep = saturate(1 - own / about) * raw;
    // 바탕의 누런 기는 조금 빼고, 바탕과 다른 색(멍, 고름)은 더 벌린다
    float3 hue = skin.rgb / max(own, .02), base = around / about;
    hue = lerp(hue, max(lerp(base, 1, .08) + (hue - base) * (1 + Stain), 0), raw);
    float3 c = hue * own * pow(max(own / about, .05), Knead * raw);

    float shade = i.Shade;
    float dim = 1 - smoothstep(.30, 1.05, shade);           // 빛이 살 속으로 스미다 마는 자리
    float graze = 1 - saturate(n.z);
    float blood = saturate(dim * .46 + graze * graze * .35 + deep * 2.4) * raw;
    c *= lerp(1, float3(1.12, .56, .50), blood * Blood);
    float high = max(smoothstep(36, 56, i.Rest.z), smoothstep(19, 25, abs(i.Rest.x)));   // 얼굴과 어깨, 두 팔. 방의 어두운 구석에서도 몸짓이 읽히게 그늘을 덜 준다
    c *= shade * lerp(1, Dusk * lerp(1.12, .72, dim) * lerp(1, lerp(1.22, 2.1, dim), high), raw);
    c /= 1 + max(dot(c, Luma) - .32, 0) * .8 * raw;        // 해를 받는 팔과 이마도 방의 빛을 곱할 자리를 남긴다
    c = max(c, float3(.21, .050, .040) * saturate(deep * 2.6 - .25) * saturate(shade + .25));   // 접힌 살 속에 비치는 피

    // 담즙에 밀린 살은 해를 받는 쪽이 밝고, 얇아진 거죽으로 속이 비친다. 살결의 어두운 결은 그대로 남아 핏줄처럼 읽힌다
    float2 bile = raw * (i.Rest.w < 1.5 ? 1 : 0) * Bile(i.Rest.xyz);
    float2 hump = float2(ddx(bile.x), ddy(bile.x)) / (abs(span) > 1e-5 ? span : 1);
    hump *= rsqrt(1 + dot(hump, hump));
    c *= clamp(1 - dot(hump, SunAt.xy) * .8, .55, 1.6);
    float lit = saturate(bile.y);
    float vein = saturate(own / about);
    c = lerp(c, c * float3(.62, .74, .16), saturate(lit * 1.3)) + float3(.20, .235, .030) * lit * lit * vein * vein * (.45 + .55 * saturate(shade));
    wet = max(wet, lit * .42);

    float film = wet > .01 ? Film(i.Rest.xyz) : 0;
    wet = lerp(wet, smoothstep(.34, .92, wet), raw);        // 배와 뿔은 흠뻑, 팔과 머리는 땀이 비칠 만큼만
    wet = saturate(wet + saturate(deep * 1.6 - .45) * .38 * raw) * (.45 + .85 * film);
    // 물기가 고인 두께의 기울기로 반사가 흐른 자국을 따라 끊긴다
    float2 run = float2(ddx(film), ddy(film)) / (abs(span) > 1e-5 ? span : 1) * Drip * raw;
    float3 m = normalize(n - float3(lean * lerp(1, .5, raw) + clamp(run, -.6, .6) + hump * .45, 0));
    float open = saturate(shade * 1.25 - .38);              // 가려진 자리에는 빛이 맺히지 않는다
    float sun = saturate(dot(m, normalize(SunAt + float3(0, 0, 1)))), sky = saturate(dot(m, normalize(SkyAt + float3(0, 0, 1))));
    float edge = 1 - saturate(m.z);
    float glint = lerp(pow(sun, 90) * 2.1 + pow(sun, 18) * .24, pow(sun, 55) * 1.35 + pow(sun, 14) * .10, raw);   // 살의 반사는 넓게 번진다. 좁고 세면 쇠처럼 보인다
    float cool = pow(sky, 46) * .75 + edge * edge * edge * .44 * saturate(m.y * .7 + .5);
    c *= 1 - lerp(.13, .24, raw) * wet;                     // 젖으면 짙어진다
    float3 shine = (float3(1, .95, .84) * glint + lerp(float3(.80, .88, 1), float3(.96, .92, .80), raw) * cool) * lerp(1, skin.rgb * 2.1, lerp(.4, .5, raw)) * wet * open * lerp(1, Gloss, raw);
    shine /= 1 + max(dot(shine, Luma) - .16, 0) * 2.6 * raw;   // 부푼 배가 해를 정면으로 받아도 살결을 따라 흰 줄이 서지 않는다
    c += shine * saturate(1.05 - c);                        // 이미 밝은 살은 덜 번들거려 허옇게 뜨지 않는다
    o.Color = float4(saturate(c), 1);
    o.Data = float4(i.Rest.w * 2 + min(saturate(wet), lerp(1, .6, raw)) * .9, i.At.z, n.xy);   // 흠뻑 젖은 배도 방의 빛에는 살만큼만 번들거린다
    return o;
}

Both BodyPS(VSOut i)
{
    float4 skin = Fleshed(i.UV);
    i.Shade *= 1.05;
    return Shaded(i, skin, i.Rest.w > 1.5 ? .55 : skin.a, 1.4, 1);   // 뿔은 살보다 매끈하게 젖는다
}

// 허리천: 그림의 투명한 데는 뚫리고 뒤집힌 데는 어둡다
// 수염(FleshBeard): 엉긴 덩어리라 뚫지 않고, 그림에서 가닥 사이가 빈 데를 어두운 골로 남긴다. 끝으로 갈수록 젖어 가늘게 번들거린다
Both TrimPS(VSOut i)
{
    float4 skin = Fleshed(i.UV);
    if (i.Rest.w > 3.5)
    {
        clip(skin.a - .42);
        if (i.Normal.z < 0) i.Shade *= .55;
        return Shaded(i, skin, .16, .8, 0);
    }
    skin.rgb *= lerp(float3(.66, .56, .43), float3(1.10, 1.02, .85), smoothstep(.10, .60, skin.a));
    return Shaded(i, skin, lerp(.30, .85, saturate(i.UV.y * 2.2)), 1.5, 0);
}

// 천과 머리칼의 덧칠. 게임의 자세 그대로 여덟 방향에서 그려 GPT 에게 덧칠받은 색이라 명암까지 들어 있다. 물리로 모양이 달라진 만큼만 밝기를 바꾼다.
texture Painted;
sampler2D PaintedSampler = sampler_state { Texture = <Painted>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; AddressU = Clamp; AddressV = Clamp; };
static const float Relight = .6;     // 밝기가 달라진 것을 얼마나 따를지

struct PaintIn { float3 At : POSITION0; float2 UV : TEXCOORD0; float2 Mark : TEXCOORD1; float3 Own : TEXCOORD2; };   // Mark: 밝기, 부품 번호. Own: 덧칠의 자리, 덧칠받은 자세의 밝기
struct PaintOut { float4 Position : SV_POSITION; float2 UV : TEXCOORD0; float3 Mark : TEXCOORD1; float3 Own : TEXCOORD2; };

PaintOut PaintVS(PaintIn i)
{
    PaintOut o;
    float2 at = Leant(i.At.xy);
    float2 c = float2(Frame.x + at.x, Frame.y - at.y) / Frame.zw;
    o.Position = float4(c.x * 2 - 1, 1 - c.y * 2, .5 - i.At.z / 400, 1);
    o.UV = i.UV;
    o.Mark = float3(i.Mark, i.At.z);
    o.Own = i.Own;
    return o;
}

Both PaintPS(PaintOut i)
{
    Both o;
    float4 skin = tex2D(SkinSampler, i.UV);
    clip(skin.a - .5);
    float3 lit = skin.rgb * i.Mark.x;
    if (i.Mark.y < 18.5) lit = tex2D(PaintedSampler, i.Own.xy).rgb * lerp(1, clamp(i.Mark.x / max(i.Own.z, .05), .45, 1.5), Relight);   // 천 16·17 과 머리칼 18. 쇠붙이는 그림 그대로다
    o.Color = float4(saturate(lit), 1);
    o.Data = float4(i.Mark.y * 2, i.Mark.z, 0, 0);
    return o;
}

// 해골 대장의 명부 가죽(CaptainFleshArt.cs). 흉터로 새긴 줄이 벨 횟수만큼 위에서부터 켜진다. 그림의 알파가 흉터의 자리다(가죽 1, 흉터 .7).
float4 Tally;     // 켜진 줄의 끝, 그 세기, 첫 줄의 자리와 줄 사이(천 길이의 몫)
float Since;      // 켜진 첫 줄
Both RosterPS(PaintOut i)
{
    Both o = PaintPS(i);
    float scar = saturate((1 - tex2D(SkinSampler, i.UV).a) * 3.4);
    float row = (i.UV.y - Tally.z) / Tally.w, k = floor(row + .5), near = 1 - smoothstep(.30, .50, abs(row - k));
    float lit = k > Since - .5 && k < Tally.x - .5 ? near * Tally.y : 0;
    // 아랫단은 들쭉날쭉 찢어져 있다. 꺼진 줄의 그늘은 옅게 눌러 널빤지의 이음새로 보이지 않게 한다.
    clip(1.005 - .035 * (1 + sin(i.UV.x * 17 + 1.3)) - .025 * (1 + sin(i.UV.x * 41 + .4)) - .012 * (1 + sin(i.UV.x * 97)) - i.UV.y);
    o.Color.rgb *= 1 + .45 * scar * (1 - lit);
    o.Color.rgb = saturate(lerp(o.Color.rgb, float3(1, .15, .06) + float3(0, .22, .10) * scar * scar, lit * saturate(scar * 1.2)) + float3(.34, .030, .012) * lit);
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
technique Roster { pass P0 { VertexShader = compile VS_SHADERMODEL PaintVS(); PixelShader = compile PS_SHADERMODEL RosterPS(); } }
technique PaintInk { pass P0 { PixelShader = compile PS_SHADERMODEL PaintInkPS(); } }
technique Ink { pass P0 { PixelShader = compile PS_SHADERMODEL InkPS(); } }
technique Down { pass P0 { PixelShader = compile PS_SHADERMODEL DownPS(); } }
technique Relief { pass P0 { PixelShader = compile PS_SHADERMODEL ReliefPS(); } }

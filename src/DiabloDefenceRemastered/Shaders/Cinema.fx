// 컷신(Cinema.cs): 바깥 방 메시를 원근 카메라로 그린다. 좌표는 방 메시와 같다(X = Tx, Y = -Ty, Z = 위, 단위 = 하위 칸).
//  Cast: 달에서 본 깊이(가까운 물건의 또렷한 그림자). 먼 가지와 줄기의 그림자는 게임과 같은 달빛 그림(Mask)을 쓴다.
//  Wild·Ground: 재질 색에 달빛·하늘빛·등불을 곱한 선형 색. 알파에는 카메라에서 잰 거리를 적는다.
//  Sky: 메시가 없는 자리의 밤하늘과 먼 숲. Card: 주인공 그림. Flame: 촛불과 등불.
//  Shafts: 가지 사이로 떨어지는 빛줄기(반 해상도). Air: 공기 속 거리감과 빛줄기를 더한다. Lens: 초점 밖을 흐린다. Print: 띠·가장자리·필름 결.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0
    #define PS_SHADERMODEL ps_4_0
#endif

float4x4 ViewProj, MoonProj;
float3 Eye, Right, Up, Ahead;
float Time;

float4 MatColor;          // w = 채도
float Rough, HasDiffuse, HasNormal, Bend;
float3 Moon, MoonColor, Fill;
float2 Span;              // 달빛 그림이 덮는 가운데 칸 좌표, 반폭
#define LAMPS 6
float4 LampAt[LAMPS];     // xyz 자리, w 반경(칸)
float3 LampColor[LAMPS];

texture Diffuse;
sampler2D DiffuseSampler = sampler_state { Texture = <Diffuse>; MinFilter = Anisotropic; MagFilter = Linear; MipFilter = Linear; MaxAnisotropy = 8; AddressU = Wrap; AddressV = Wrap; };
texture Normal;
sampler2D NormalSampler = sampler_state { Texture = <Normal>; MinFilter = Anisotropic; MagFilter = Linear; MipFilter = Linear; MaxAnisotropy = 8; AddressU = Wrap; AddressV = Wrap; };
texture Diffuse2;
sampler2D Diffuse2Sampler = sampler_state { Texture = <Diffuse2>; MinFilter = Anisotropic; MagFilter = Linear; MipFilter = Linear; MaxAnisotropy = 8; AddressU = Wrap; AddressV = Wrap; };
texture Normal2;
sampler2D Normal2Sampler = sampler_state { Texture = <Normal2>; MinFilter = Anisotropic; MagFilter = Linear; MipFilter = Linear; MaxAnisotropy = 8; AddressU = Wrap; AddressV = Wrap; };
texture Mask;
sampler2D MaskSampler = sampler_state { Texture = <Mask>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture Shadow;
sampler2D ShadowSampler = sampler_state { Texture = <Shadow>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };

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
    float3 At : TEXCOORD3;
};

// 게임의 바람(RoomMesh.fx 의 Sway)과 같은 식이라 이어질 때 가지가 튀지 않는다
float3 Blown(float3 p)
{
    float reach = max(0, p.z - 1.2), at = p.x*.21 - p.y*.17;
    p.x += Bend*reach*(sin(Time*.7 + at) + .35*sin(Time*1.9 + at*3.1));
    p.y -= Bend*reach*(.7*sin(Time*.53 + at*1.3) + .3*sin(Time*2.3 + at*2.7));
    return p;
}

VSOut SolidVS(VSIn i)
{
    VSOut o;
    o.At = Blown(i.Pos);
    o.Position = mul(float4(o.At, 1), ViewProj);
    o.UV = float2(i.UV.x, 1.0 - i.UV.y);
    o.Nrm = i.Nrm;
    o.Tan = i.Tan;
    return o;
}

struct CastOut { float4 Position : SV_POSITION; float Depth : TEXCOORD0; };
CastOut CastVS(VSIn i)
{
    CastOut o;
    o.Position = mul(float4(Blown(i.Pos), 1), MoonProj);
    o.Depth = o.Position.z;
    return o;
}
float4 CastPS(CastOut i) : COLOR0 { return float4(i.Depth, 0, 0, 1); }

float Hash(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }
float Noise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f*f*(3 - 2*f);
    return lerp(lerp(Hash(i), Hash(i + float2(1,0)), f.x), lerp(Hash(i + float2(0,1)), Hash(i + float2(1,1)), f.x), f.y);
}
float Fbm(float2 p) { return Noise(p)*.5 + Noise(p*2.03 + 7.1)*.27 + Noise(p*4.1 + 3.7)*.15 + Noise(p*8.3)*.08; }
float Ign(float2 p) { return frac(52.9829189 * frac(dot(floor(p), float2(0.06711056, 0.00583715)))); }

float3 Decode(float3 c) { return lerp(c/12.92, pow(max(0, (c + .055)/1.055), 2.4), step(.04045, c)); }

float3 Mottle(float3 at)
{
    float2 cell = float2(at.x, -at.y) - float2(Moon.x, -Moon.y)/Moon.z * max(at.z, 0);
    float2 sway = float2(sin(Time*.7 + cell.x*.21 + cell.y*.17), sin(Time*.53 + cell.y*.26))*.05;
    float2 q = (cell - Span.x)/(2*Span.y) + .5;
    float3 still = tex2Dlod(MaskSampler, float4(q, 0, 0)).rgb;
    return float3(tex2Dlod(MaskSampler, float4(q + sway/(2*Span.y), 0, 0)).r, still.gb);
}

static const float2 Taps[8] =
{
    float2(-.326,-.406), float2(-.840,-.074), float2(-.696,.457), float2(-.203,.621),
    float2(.962,-.195), float2(.473,-.480), float2(.519,.767), float2(.185,-.893)
};

// 그림자 지도 밖은 가리지 않는다. 문턱을 부드럽게 나눠 반그늘을 만든다.
float Lit(float3 at, float2 seed, float wide)
{
    float4 p = mul(float4(at, 1), MoonProj);
    float2 uv = p.xy*float2(.5, -.5) + .5;
    float2 edge = saturate((.5 - abs(uv - .5))*20);
    float a = Ign(seed)*6.2832, lit = 0;
    float2x2 turn = float2x2(cos(a), -sin(a), sin(a), cos(a));
    [unroll] for (int k = 0; k < 8; k++)
        lit += step(p.z - .0009, tex2Dlod(ShadowSampler, float4(uv + mul(Taps[k], turn)*wide, 0, 0)).r);
    return lerp(1, lit/8, edge.x*edge.y);
}

// 바깥 방의 빛. n = 카메라 쪽으로 세운 법선
float3 Shade(float3 albedo, float3 n, float rough, float3 at, float ao, float2 seed)
{
    float3 v = normalize(Eye - at), h = normalize(v + Moon);
    float3 m = Mottle(at);
    float leaf = lerp(m.r, .72, smoothstep(1.6, 3.6, at.z));
    float stem = lerp(m.b, 1, smoothstep(.10, 2.2, at.z));
    float ndl = dot(n, Moon);
    float k = leaf*stem*Lit(at + n*.012, seed, .0011);
    float gloss = saturate((.85 - rough)/.69);
    float spec = pow(saturate(dot(n, h)), lerp(10, 90, gloss))*(.10 + .9*gloss*gloss);
    float rim = pow(1 - saturate(dot(n, v)), 4)*saturate(dot(-v, Moon)*.5 + .5);
    float3 light = MoonColor*k*(saturate(ndl*.92 + .08) + rim*.55) + Fill*m.g*(.25 + .75*(.5 + .5*n.z))*(.72 + .28*leaf);
    float3 shine = MoonColor*k*spec*step(0, ndl)*.55;
    [unroll] for (int i = 0; i < LAMPS; i++)
    {
        float3 d = LampAt[i].xyz - at;
        float r = length(d);
        float3 l = d/max(r, .001);
        float fade = saturate(1 - r/max(LampAt[i].w, .001));
        fade = fade*fade/(.18 + r*r*.55);
        float s = pow(saturate(dot(n, normalize(l + v))), lerp(8, 60, gloss))*(.08 + .6*gloss*gloss);
        light += LampColor[i]*fade*saturate(dot(n, l)*.8 + .2);
        shine += LampColor[i]*fade*s;
    }
    return (albedo*light + shine*.35)*lerp(.45, 1, ao);
}

float3 Tint(float3 c, float ao)
{
    c = lerp(dot(c, float3(.299,.587,.114)).xxx, c, MatColor.w)*MatColor.rgb;
    return Decode(saturate(c*(.30 + .70*ao)));
}

float4 WildPS(VSOut i, float2 pixel : VPOS) : COLOR0
{
    float3 c = HasDiffuse > .5 ? tex2D(DiffuseSampler, i.UV).rgb : 1;
    float3 n = normalize(i.Nrm);
    if (HasNormal > .5)
    {
        float3 t = normalize(i.Tan.xyz - n*dot(i.Tan.xyz, n) + 1e-5), b = cross(n, t)*sign(i.Tan.w);
        float3 s = tex2D(NormalSampler, i.UV).rgb*2 - 1;
        n = normalize(t*s.x*1.2 + b*s.y*1.2 + n*s.z);
    }
    float3 v = Eye - i.At;
    if (dot(n, v) < 0) n = -n;
    float ao = abs(i.Tan.w), luma = dot(c, float3(.299,.587,.114));
    return float4(Shade(Tint(c, ao), n, Rough + .22*(.45 - luma), i.At, ao, pixel), length(v));
}

float BasinNoise(float2 q)
{
    float2 i = floor(q), f = frac(q);
    f = f*f*(3 - 2*f);
    return lerp(lerp(Hash(i), Hash(i + float2(1,0)), f.x), lerp(Hash(i + float2(0,1)), Hash(i + float2(1,1)), f.x), f.y);
}

// 땅: RoomMesh.fx 의 WildGround 와 같은 두 겹
float4 GroundPS(VSOut i, float2 pixel : VPOS) : COLOR0
{
    float2 p = float2(i.At.x, -i.At.y);
    float2 a = p*.37, b = float2(.7986*p.x - .6018*p.y, .6018*p.x + .7986*p.y)*.29 + .37, c = float2(.9553*p.x + .2955*p.y, -.2955*p.x + .9553*p.y)*.46;
    float turn = smoothstep(.38, .62, BasinNoise(p*.31 + 7.3));
    float3 leaf = lerp(tex2D(DiffuseSampler, a).rgb, tex2D(DiffuseSampler, b).rgb, turn), soil = tex2D(Diffuse2Sampler, c).rgb;
    float mix = saturate((i.UV.x*1.25 - .12 + (dot(soil, float3(.299,.587,.114)) - dot(leaf, float3(.299,.587,.114)))*.9 - .5)*3.5 + .5);
    float3 na = tex2D(NormalSampler, a).rgb*2 - 1, nb = tex2D(NormalSampler, b).rgb*2 - 1, nc = tex2D(Normal2Sampler, c).rgb*2 - 1;
    nb.xy = float2(.7986*nb.x - .6018*nb.y, .6018*nb.x + .7986*nb.y);
    nc.xy = float2(.9553*nc.x + .2955*nc.y, -.2955*nc.x + .9553*nc.y);
    float3 s = lerp(lerp(na, nb, turn), nc, mix), n = normalize(i.Nrm);
    float3 t = normalize(float3(1,0,0) - n*n.x);
    n = normalize(t*s.x*1.25 + cross(n, t)*s.y*1.25 + n*s.z);
    float ao = abs(i.Tan.w);
    float3 albedo = Tint(lerp(leaf, soil*float3(.80,.76,.74), mix), ao);
    return float4(Shade(albedo, n, lerp(Rough, .80, mix) - .25*(1 - i.UV.y), i.At, ao, pixel), length(Eye - i.At));
}

// ── 밤하늘 ───────────────────────────────────────────────────────
float3 DiscAt;            // 화면에 보일 달의 방향
float DiscSize;           // 달의 반지름(라디안)
float3 SkyLow, SkyHigh;   // 지평선과 머리 위의 색(선형)
float2 Lens2;             // 화면 반폭·반높이의 탄젠트

struct QuadIn { float4 Pos : POSITION0; float4 Color : COLOR0; float2 UV : TEXCOORD0; };
struct QuadOut { float4 Position : SV_POSITION; float2 UV : TEXCOORD0; float4 Color : COLOR0; };
float4x4 MatrixTransform;
QuadOut QuadVS(QuadIn i) { QuadOut o; o.Position = mul(i.Pos, MatrixTransform); o.UV = i.UV; o.Color = i.Color; return o; }

float3 Ray(float2 uv) { return normalize(Ahead + Right*((uv.x*2 - 1)*Lens2.x) + Up*((1 - uv.y*2)*Lens2.y)); }

float3 SkyColor(float3 d)
{
    float to = dot(d, DiscAt);
    float3 c = lerp(SkyLow, SkyHigh, smoothstep(-.05, .75, d.z));
    float2 q = d.xy/max(d.z + .25, .12);
    float cloud = smoothstep(.38, .80, Fbm(q*1.5 + float2(Time*.012, 0))), wisp = Fbm(q*4.3 - float2(Time*.02, 3));
    float halo = pow(saturate(to), 26);
    c += MoonColor*(halo*.050 + pow(saturate(to), 420)*.22);
    c = lerp(c, SkyLow*1.5 + MoonColor*halo*.085, cloud*(.55 + .35*wisp));
    float star = Hash(floor(d.xy/max(d.z + .4, .2)*170));
    c += step(.9965, star)*(1 - cloud)*smoothstep(.15, .5, d.z)*.10;
    // 달: 둥근 원반에 옅은 얼룩, 가장자리가 구름에 살짝 묻힌다
    float r = acos(clamp(to, -1, 1))/DiscSize;
    float3 side = normalize(cross(DiscAt, float3(0,0,1))), rise = cross(side, DiscAt);
    float2 face = float2(dot(d, side), dot(d, rise))/DiscSize;
    float disc = 1 - smoothstep(.93, 1.0, r);
    c = lerp(c, MoonColor*float3(1.08,1.02,.92)*(.62 - .30*Fbm(face*2.1 + 4))*(1 - .30*r*r), disc*(1 - .6*cloud*wisp));
    return c;
}

// 메시가 끝난 뒤의 먼 숲: 세 겹의 줄기 그림자. 멀수록 하늘빛에 묻힌다.
float3 FarWood(float3 d, float3 sky)
{
    float turn = atan2(d.y, d.x), tall = d.z/max(length(d.xy), .001);
    float3 c = sky;
    [unroll] for (int k = 0; k < 3; k++)
    {
        float dens = 11 + 9*k, x = turn*dens*(1 + .3*k) + k*17.3 + tall*(Noise(float2(floor(turn*dens), k))*1.6 - .8);
        float id = floor(x), wide = .10 + .22*Hash(float2(id, k)), at = abs(frac(x) - .5);
        float stem = 1 - smoothstep(wide*.7, wide, at + tall*.05);
        float top = .55 + .55*Hash(float2(id, k + 9));
        float brush = smoothstep(.18, -.08, tall - .16*Fbm(float2(turn*dens*1.7, k*3.1)));
        float mass = max(stem*(1 - smoothstep(top*.6, top, tall)), brush);
        c = lerp(c, SkyLow*(.62 - .16*k)*.55, mass*(.35 + .22*k));
    }
    return c;
}

// 곧장 올려다볼 때 가장자리에서 가운데로 뻗어 드는 우듬지. 끝으로 갈수록 가늘고 잔가지가 비껴 난다
float Boughs(float2 p, float count, float seed, float thick)
{
    float r = length(p), a = atan2(p.y, p.x)/6.28319*count, dark = 0;
    [unroll] for (int k = -1; k <= 1; k++)
    {
        float id = floor(a) + k, key = fmod(id + count*2, count) + seed;
        float bend = (Noise(float2(key*7.13, r*3.1)) - .5)*1.5 + (Noise(float2(key*3.37, r*10)) - .5)*.38 + (Noise(float2(key*5.9, r*31)) - .5)*.10;
        float off = abs(a - id - .5 - bend)*6.28319/count*r, tip = .10 + .62*Hash(float2(key, seed));
        float wide = max(0, r - tip)*thick;
        dark = max(dark, smoothstep(wide + .0035, wide*.7, off)*step(.0008, wide));
    }
    return dark;
}
float4 SkyPS(QuadOut i) : COLOR0
{
    float3 d = Ray(i.UV);
    float3 c = SkyColor(d);
    if (d.z > .4)
    {
        float2 p = d.xy/d.z;
        float wood = max(Boughs(p, 11, 3, .055), max(Boughs(p + .06, 23, 11, .022), Boughs(p*1.1 - .05, 41, 29, .011)));
        c *= 1 - .93*wood*smoothstep(.4, .55, d.z);
    }
    return float4(FarWood(d, c), 120);
}

// ── 주인공 그림 ───────────────────────────────────────────────────
texture Figure;
sampler2D FigureSampler = sampler_state { Texture = <Figure>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; AddressU = Clamp; AddressV = Clamp; };
float3 CardBase, CardGlowA, CardGlowB, CardFront;   // 고른 빛, 왼쪽·오른쪽 테두리 빛, 얼굴 쪽 빛
float2 CardDirA, CardDirB, CardTexel;               // 테두리 빛이 오는 쪽(그림 좌표), 한 점의 크기
float4 CardKey;                                     // 얼굴 쪽 빛의 자리(그림 좌표)와 크기, 세기

struct CardIn { float3 Pos : POSITION0; float2 UV : TEXCOORD0; };
struct CardOut { float4 Position : SV_POSITION; float2 UV : TEXCOORD0; float3 At : TEXCOORD1; };
CardOut CardVS(CardIn i) { CardOut o; o.Position = mul(float4(i.Pos, 1), ViewProj); o.UV = i.UV; o.At = i.Pos; return o; }
CardOut CardCastVS(CardIn i) { CardOut o; o.Position = mul(float4(i.Pos, 1), MoonProj); o.UV = i.UV; o.At = o.Position.zzz; return o; }
float4 CardCastPS(CardOut i) : COLOR0 { clip(tex2D(FigureSampler, i.UV).a - .5); return float4(i.At.x, 0, 0, 1); }

// 바깥쪽 알파가 비어 있는 만큼 테두리에 빛이 걸린다. 안쪽 결을 따라 스며 띠처럼 보이지 않게 한다.
float Edge(float2 uv, float2 dir)
{
    float open = 0;
    [unroll] for (int k = 1; k <= 6; k++) open += (1 - tex2Dlod(FigureSampler, float4(uv + dir*CardTexel*k*k*.75, 0, 0)).a)/k;
    return saturate(open/2.45);
}

float4 CardPS(CardOut i) : COLOR0
{
    float4 c = tex2D(FigureSampler, i.UV);
    clip(c.a - .02);
    float3 paint = Decode(c.rgb/max(c.a, .001));
    float luma = dot(paint, float3(.299,.587,.114));
    float a = Edge(i.UV, CardDirA), b = Edge(i.UV, CardDirB);
    float key = exp(-dot((i.UV - CardKey.xy)*float2(.67, 1)/CardKey.z, (i.UV - CardKey.xy)*float2(.67, 1)/CardKey.z))*CardKey.w;
    float3 light = CardBase + CardFront*key;
    float3 o = paint*light + (paint*.9 + .020 + luma*.4)*(CardGlowA*a*a + CardGlowB*b*b);
    return float4(o*c.a, c.a);
}

float4 CardDepthPS(CardOut i) : COLOR0 { clip(tex2D(FigureSampler, i.UV).a - .5); return float4(0, 0, 0, length(Eye - i.At)); }

// ── 불꽃 ─────────────────────────────────────────────────────────
struct FlameIn { float3 Pos : POSITION0; float4 Color : COLOR0; float2 UV : TEXCOORD0; };
struct FlameOut { float4 Position : SV_POSITION; float4 Color : COLOR0; float2 UV : TEXCOORD0; };
FlameOut FlameVS(FlameIn i) { FlameOut o; o.Position = mul(float4(i.Pos, 1), ViewProj); o.Color = i.Color; o.UV = i.UV; return o; }
float4 FlamePS(FlameOut i) : COLOR0
{
    // UV: 심지가 (0, 0), 위가 +y. 색의 알파 = 불꽃마다의 때
    float t = Time*5.1 + i.Color.a*61;
    float y = i.UV.y, x = i.UV.x + .10*max(y, 0)*(sin(t) + .5*sin(t*2.3 + 1));
    float body = .23*sqrt(saturate(y*3.2 + .25))*saturate(1.12 - y);
    float core = smoothstep(body, body*.25, abs(x))*step(-.08, y)*step(y, 1.12);
    float halo = exp(-dot(i.UV - float2(0,.42), i.UV - float2(0,.42))*2.6);
    float3 hot = lerp(float3(1,.50,.14), float3(1,.86,.55), core*saturate(1.2 - y));
    return float4(i.Color.rgb*(hot*core*3.2 + float3(1,.52,.20)*halo*halo*.16)*saturate(1 - length(i.UV - float2(0,.42))*.42), 0);
}

// ── 화면 단계 ────────────────────────────────────────────────────
texture Source;
sampler2D SourceSampler : register(s0) = sampler_state { Texture = <Source>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture Beams;
sampler2D BeamSampler = sampler_state { Texture = <Beams>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
float2 Texel;             // 원본 한 점
float4 AirAt;             // 시작 거리, 짙기, 낮게 깔린 짙기, 깔린 높이
float3 AirColor;
float ShaftPower, ShaftReach, Focus, Blur, Aspect;

float4 ShaftPS(QuadOut i, float2 pixel : VPOS) : COLOR0
{
    float depth = tex2Dlod(SourceSampler, float4(i.UV, 0, 0)).a;
    float3 d = Ray(i.UV);
    float far = min(depth, AirAt.x + ShaftReach), near = max(AirAt.x, .15), j = Ign(pixel), sum = 0;
    [loop] for (int k = 0; k < 28; k++)
    {
        float s = (k + j)/28, r = lerp(near, far, s);
        float3 at = Eye + d*r;
        float3 m = Mottle(at);
        float4 p = mul(float4(at, 1), MoonProj);
        float2 uv = p.xy*float2(.5, -.5) + .5;
        float inside = step(abs(uv.x - .5), .49)*step(abs(uv.y - .5), .49);
        float open = lerp(1, step(p.z, tex2Dlod(ShadowSampler, float4(uv, 0, 0)).r), inside);
        float dust = .55 + .9*Noise(at.xy*1.3 + at.z*.9 + float2(Time*.10, Time*.04));
        sum += smoothstep(.30, .92, m.r)*m.b*open*dust*step(0, at.z)*(1 - smoothstep(6, 11, at.z));
    }
    float to = .35 + .65*pow(saturate(dot(d, DiscAt)*.5 + .5), 3);
    return float4(MoonColor*(sum/28*max(0, far - near)*ShaftPower*to), 1);
}

float4 SoftPS(QuadOut i) : COLOR0
{
    float3 c = 0;
    [unroll] for (int k = 0; k < 8; k++) c += tex2Dlod(SourceSampler, float4(i.UV + Taps[k]*Texel*2.2, 0, 0)).rgb;
    return float4(c/8, 1);
}

float4 AirPS(QuadOut i) : COLOR0
{
    float4 s = tex2Dlod(SourceSampler, float4(i.UV, 0, 0));
    float3 d = Ray(i.UV);
    float run = max(0, min(s.a, 60) - AirAt.x);
    // 낮게 깔린 공기는 시선이 지나는 높이의 평균으로 잰다
    float low = AirAt.w*(1 - exp(-abs(d.z)*run/AirAt.w))/max(abs(d.z), .02)*exp(-max(0, Eye.z)/AirAt.w);
    float veil = 1 - exp(-run*AirAt.y - max(0, low)*AirAt.z);
    float to = pow(saturate(dot(d, DiscAt)*.5 + .5), 6);
    float3 c = lerp(s.rgb, AirColor*(1 + 3.2*to), s.a > 100 ? veil*.55 : veil);
    return float4(c + tex2Dlod(BeamSampler, float4(i.UV, 0, 0)).rgb, s.a);
}

float Coc(float depth) { return clamp(abs(depth - Focus)/max(depth, .05)*Blur, 0, 1); }

float4 LensPS(QuadOut i, float2 pixel : VPOS) : COLOR0
{
    float4 mid = tex2Dlod(SourceSampler, float4(i.UV, 0, 0));
    float own = Coc(mid.a), a = Ign(pixel)*6.2832, w = 1;
    float3 sum = mid.rgb;
    [loop] for (int k = 1; k < 40; k++)
    {
        float r = sqrt(k/40.0), t = a + k*2.39996;
        float4 s = tex2Dlod(SourceSampler, float4(i.UV + float2(cos(t)/Aspect, sin(t))*r*.030, 0, 0));
        // 앞에 있는 흐린 것은 뒤를 덮고, 또렷한 것은 흐린 자리로 새지 않는다
        float c = s.a > mid.a + .15 ? min(Coc(s.a), own) : Coc(s.a);
        float k0 = saturate((c - r)*10 + .5)*step(.002, c);
        sum += s.rgb*k0;
        w += k0;
    }
    return float4(sum/w, mid.a);
}

// 흐린 자리에 남은 점무늬를 이웃과 섞어 재운다. 또렷한 자리는 그대로 둔다
float4 CalmPS(QuadOut i) : COLOR0
{
    float4 mid = tex2Dlod(SourceSampler, float4(i.UV, 0, 0));
    float own = Coc(mid.a), w = 1;
    float3 sum = mid.rgb;
    [unroll] for (int y = -1; y <= 1; y++)
    [unroll] for (int x = -1; x <= 1; x++)
    {
        float4 s = tex2Dlod(SourceSampler, float4(i.UV + float2(x, y)*Texel*1.5, 0, 0));
        float k = saturate(min(own, Coc(s.a))*14 - .2);
        sum += s.rgb*k;
        w += k;
    }
    return float4(sum/w, mid.a);
}
float4 PlainPS(QuadOut i) : COLOR0 { return tex2D(SourceSampler, i.UV); }

float2 Bars;              // 위아래 띠의 두께(0..1), 밝기
float4 PrintPS(QuadOut i, float2 pixel : VPOS) : COLOR0
{
    float3 c = tex2D(SourceSampler, i.UV).rgb;
    float2 q = (i.UV - .5)*float2(1.05, 1.0);
    c *= 1 - smoothstep(.20, .62, dot(q, q)*1.6)*.62;
    c *= Bars.y;
    c += (Ign(pixel + frac(Time*7.3)*61) - .5)*.016;
    float bar = step(Bars.x, i.UV.y)*step(i.UV.y, 1 - Bars.x);
    return float4(saturate(c)*bar, 1);
}

technique Cast { pass P0 { VertexShader = compile VS_SHADERMODEL CastVS(); PixelShader = compile PS_SHADERMODEL CastPS(); } };
technique CardCast { pass P0 { VertexShader = compile VS_SHADERMODEL CardCastVS(); PixelShader = compile PS_SHADERMODEL CardCastPS(); } };
technique Wild { pass P0 { VertexShader = compile VS_SHADERMODEL SolidVS(); PixelShader = compile PS_SHADERMODEL WildPS(); } };
technique Ground { pass P0 { VertexShader = compile VS_SHADERMODEL SolidVS(); PixelShader = compile PS_SHADERMODEL GroundPS(); } };
technique CardDepth { pass P0 { VertexShader = compile VS_SHADERMODEL CardVS(); PixelShader = compile PS_SHADERMODEL CardDepthPS(); } };
technique Card { pass P0 { VertexShader = compile VS_SHADERMODEL CardVS(); PixelShader = compile PS_SHADERMODEL CardPS(); } };
technique Flame { pass P0 { VertexShader = compile VS_SHADERMODEL FlameVS(); PixelShader = compile PS_SHADERMODEL FlamePS(); } };
technique Sky { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL SkyPS(); } };
technique Shafts { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL ShaftPS(); } };
technique Soft { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL SoftPS(); } };
technique Air { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL AirPS(); } };
technique Lens { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL LensPS(); } };
technique Calm { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL CalmPS(); } };
technique Plain { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL PlainPS(); } };
technique Print { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL PrintPS(); } };

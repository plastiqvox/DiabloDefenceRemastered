// 문지기 기사의 실시간 3D 몸(GateKnightArt.cs). 칸 하나에 그려 스프라이트처럼 쓴다. 다른 유닛처럼 붓 자국 있는 그림이 아니라 쇠와 돌을 있는 그대로 그린다.
//  Body: 뼈 하나에 매달린 갑옷 부품. Cloth: CPU 가 푼 천. Arm: 목에서 나온 팔과 떨어진 투구. Rock: 손이 밀어 올린 돌. 이름 끝의 Depth 는 빛에서 본 깊이만 적는다.
//  첫 타깃은 미리 곱한 알파의 sRGB 색이고 방의 빛은 나중에 곱해진다. 둘째 타깃은 면이 보는 쪽(화면 오른쪽, 위)과 쇠의 몫이다(NormalWrite.fx 의 Body 가 읽는다).
//  좌표는 모형 단위: x 오른쪽, y 화면 안쪽, z 위. 원점은 발밑이다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0
    #define PS_SHADERMODEL ps_4_0
#endif

#define BONES 36
#define UNDER .04             // 이보다 아래는 땅속이라 보이지 않는다
float4 Bones[BONES * 3];     // 뼈마다 세 줄(돌림과 옮김)
float4 Frame;                // 칸 안의 발 자리(xy)와 칸 크기(zw), 월드 px
float4 Unit;                 // 모형 단위의 크기(월드 px), 시각, 보는 면(1 바깥, -1 안쪽), 팔을 자르는 자리
float4 Stone;                // 돌인 정도(0 살아 있음, 1 석상), 이끼, 그림마다 다른 자리, 팔이 마른 정도
float4 Shade;                // 그림자 그림의 화소 하나, 치우침

texture Skin;
sampler2D SkinSampler = sampler_state { Texture = <Skin>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; MaxAnisotropy = 1; AddressU = Clamp; AddressV = Clamp; };
texture Shape;
sampler2D ShapeSampler = sampler_state { Texture = <Shape>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; AddressU = Clamp; AddressV = Clamp; };
texture Dark;
sampler2D DarkSampler = sampler_state { Texture = <Dark>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };

static const float3 Right = float3(1, 0, 0), Up = float3(0, .5, .8660254), Eye = float3(0, -.8660254, .5);
static const float3 Key = float3(-.545, -.485, .684), Rim = float3(.52, .66, .54), Fill = float3(.10, -.86, .50);
static const float3 KeyColor = float3(1.75, 1.43, 1.06), RimColor = float3(.60, .76, 1.06), FillColor = float3(.46, .42, .39);
// 빛에서 본 그림자 그림의 두 축. 셋째 축이 Key 다.
static const float3 ShadeX = float3(.6648, -.7470, 0), ShadeY = float3(.5110, .4547, .7294);
static const float ShadeSize = 27;

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 UV : TEXCOORD0;       // 그림 자리
    float3 X : TEXCOORD1;        // 돌림의 첫째·둘째 기둥
    float3 Y : TEXCOORD2;
    float3 Rest : TEXCOORD3;     // 얼룩을 뽑는 몸 위의 자리
    float3 At : TEXCOORD4;
};

float4 Place(float3 p)
{
    float2 at = float2(p.x, -dot(p, Up)) * Unit.x + Frame.xy;
    return float4(at.x / Frame.z * 2 - 1, 1 - at.y / Frame.w * 2, .5 - dot(p, Eye) / 160, 1);
}
float3 Cast(float3 p) { return float3(dot(p, ShadeX) / ShadeSize, (dot(p, ShadeY) - 5) / ShadeSize, .5 - dot(p, Key) / 160); }

// ── 꼭짓점 ──────────────────────────────────────────────

struct BodyIn { float3 At : POSITION0; float2 UV : TEXCOORD0; float4 Bone : BLENDINDICES0; };
VSOut BodyWorld(BodyIn i)
{
    VSOut o;
    int k = (int)(i.Bone.x + .5) * 3;
    float4 a = Bones[k], b = Bones[k + 1], c = Bones[k + 2], p = float4(i.At, 1);
    o.At = float3(dot(a, p), dot(b, p), dot(c, p));
    o.X = float3(a.x, b.x, c.x);
    o.Y = float3(a.y, b.y, c.y);
    o.UV = float4(i.UV, 0, 0);
    o.Rest = i.At;
    o.Position = 0;
    return o;
}
VSOut BodyVS(BodyIn i) { VSOut o = BodyWorld(i); o.Position = Place(o.At); return o; }

struct ClothIn { float3 At : POSITION0; float2 UV : TEXCOORD0; float3 X : TEXCOORD1; float3 Y : TEXCOORD2; float3 Rest : TEXCOORD3; };
VSOut ClothWorld(ClothIn i)
{
    VSOut o;
    o.At = i.At; o.UV = float4(i.UV, 0, 0); o.X = i.X; o.Y = i.Y; o.Rest = i.Rest; o.Position = 0;
    return o;
}
VSOut ClothVS(ClothIn i) { VSOut o = ClothWorld(i); o.Position = Place(o.At); return o; }

// 목에서 나온 팔. 꼭짓점마다 뼈 넷에 나눠 매달린다. Unit.w 보다 어깨 쪽은 갑옷 속이라 자른다.
struct ArmIn { float4 At : POSITION0; float4 Normal : COLOR0; float4 Color : COLOR1; float4 Bone : BLENDINDICES0; float4 Weight : BLENDWEIGHT0; };
struct ArmOut
{
    float4 Position : SV_POSITION;
    float4 Color : TEXCOORD0;    // 겉색과 틈의 그늘
    float4 N : TEXCOORD1;        // 면이 보는 쪽, 쇠의 몫
    float3 Rest : TEXCOORD2;
    float3 At : TEXCOORD3;
};
ArmOut ArmWorld(ArmIn i)
{
    ArmOut o;
    int4 k = (int4)(i.Bone + .5) * 3;
    float4 w = i.Weight / dot(i.Weight, 1), p = float4(i.At.xyz, 1);
    float4 a = Bones[k.x] * w.x + Bones[k.y] * w.y + Bones[k.z] * w.z + Bones[k.w] * w.w;
    float4 b = Bones[k.x + 1] * w.x + Bones[k.y + 1] * w.y + Bones[k.z + 1] * w.z + Bones[k.w + 1] * w.w;
    float4 c = Bones[k.x + 2] * w.x + Bones[k.y + 2] * w.y + Bones[k.z + 2] * w.z + Bones[k.w + 2] * w.w;
    float3 n = i.Normal.xyz * 2 - 1;
    o.At = float3(dot(a, p), dot(b, p), dot(c, p));
    o.N = float4(normalize(float3(dot(a.xyz, n), dot(b.xyz, n), dot(c.xyz, n))), i.Normal.w);
    o.Color = i.Color;
    o.Rest = i.At.xyz;
    o.Position = 0;
    return o;
}
ArmOut ArmVS(ArmIn i) { ArmOut o = ArmWorld(i); o.Position = Place(o.At); return o; }

struct Deep { float4 Position : SV_POSITION; float3 At : TEXCOORD0; float2 UV : TEXCOORD1; };
Deep Sink(VSOut v, float cut)
{
    Deep o;
    float3 c = Cast(v.At);
    o.Position = float4(c.xy, c.z, 1);
    o.At = c;
    o.UV = cut > 0 ? v.UV.xy : -1;
    return o;
}
Deep BodyDepthVS(BodyIn i) { return Sink(BodyWorld(i), 1); }
Deep ClothDepthVS(ClothIn i) { return Sink(ClothWorld(i), 1); }
Deep ArmDepthVS(ArmIn i)
{
    ArmOut v = ArmWorld(i);
    Deep o;
    float3 c = Cast(v.At);
    o.Position = float4(c, 1);
    o.At = c;
    o.UV = v.Rest.x - Unit.w;
    return o;
}
float4 ArmDepthPS(Deep i) : COLOR0 { clip(i.UV.x); return i.At.z; }
float4 DepthPS(Deep i) : COLOR0
{
    clip(i.UV.x < 0 ? 1 : tex2D(SkinSampler, i.UV).a - .25);
    return i.At.z;
}

// ── 빛 ──────────────────────────────────────────────────

float Hash(float3 p) { p = frac(p * .3183099 + .1); p *= 17; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
float Mottle(float3 x)
{
    float3 c = floor(x), f = frac(x); f = f * f * (3 - 2 * f);
    return lerp(lerp(lerp(Hash(c), Hash(c + float3(1, 0, 0)), f.x), lerp(Hash(c + float3(0, 1, 0)), Hash(c + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(Hash(c + float3(0, 0, 1)), Hash(c + float3(1, 0, 1)), f.x), lerp(Hash(c + float3(0, 1, 1)), Hash(c + float3(1, 1, 1)), f.x), f.y), f.z);
}

float3 ToLinear(float3 c) { return pow(max(c, 0), 2.2); }
// 방의 빛이 나중에 한 번 더 곱해지므로 다른 유닛 그림만큼만 밝게 적는다.
float3 Tone(float3 c) { return pow(saturate(1 - exp(-.40 * c)), 1 / 2.2); }

// 해가 닿는 정도. 네 화소를 견주어 가장자리를 푼다.
float Open(float3 at, float3 n)
{
    float3 c = Cast(at + n * .16);
    float2 uv = float2(c.x, -c.y) * .5 + .5, f = frac(uv / Shade.x - .5), base = (floor(uv / Shade.x - .5) + .5) * Shade.x;
    float z = c.z - Shade.y;
    float a = step(z, tex2Dlod(DarkSampler, float4(base, 0, 0)).r), b = step(z, tex2Dlod(DarkSampler, float4(base + float2(Shade.x, 0), 0, 0)).r);
    float d = step(z, tex2Dlod(DarkSampler, float4(base + float2(0, Shade.x), 0, 0)).r), e = step(z, tex2Dlod(DarkSampler, float4(base + Shade.xx, 0, 0)).r);
    return lerp(lerp(a, b, f.x), lerp(d, e, f.x), f.y);
}

float Glint(float3 n, float3 light, float rough)
{
    float a = rough * rough, h = saturate(dot(n, normalize(light + Eye))), d = h * h * (a * a - 1) + 1;
    return a * a / (3.1416 * d * d) * .25 / max(.12, lerp(saturate(dot(n, Eye)), 1, a * .5));
}

// 둘레의 어두운 숲과 하늘이 쇠에 비친다.
float3 Around(float3 r, float rough)
{
    float up = smoothstep(-.5 - rough * .4, .8, r.z), warm = pow(saturate(dot(r, Key) * .5 + .5), lerp(9, 3, rough));
    return lerp(float3(.030, .026, .022), float3(.20, .235, .29), up) + float3(.62, .46, .30) * warm;
}

// base 는 겉색, metal 과 rough 는 쇠인 정도와 거친 정도, ao 는 틈의 그늘
float3 Light(float3 n, float3 at, float3 base, float metal, float rough, float ao)
{
    float nl = dot(n, Key), open = nl > 0 ? Open(at, n) : 0, up = n.z * .5 + .5;
    float key = saturate(nl) * open, rim = saturate(dot(n, Rim)), fill = saturate(dot(n, Fill) * .6 + .4);
    float ground = lerp(.55, 1, saturate(at.z / 2.4));                                   // 발치는 땅에 가려 어둡다
    float3 soft = lerp(float3(.10, .085, .075), float3(.30, .315, .35), up) * ao * ground + FillColor * fill * ao;
    float3 lit = base * (1 - metal * .72) * (KeyColor * key * lerp(.45, 1, ao) + RimColor * rim * ao * .8 + soft);
    float3 shine = lerp(.035, base * 1.9 + .02, metal), eye = Eye;
    float graze = pow(1 - saturate(dot(n, eye)), 5);
    float3 mirror = Around(reflect(-eye, n), rough) * (shine + (1 - shine) * graze * (1 - rough) * .6) * ao * ground;
    float3 spark = shine * (KeyColor * key * Glint(n, Key, rough) + RimColor * rim * Glint(n, Rim, rough) * .7 * ao);
    return lit + mirror * lerp(.6, 1.35, metal) + spark * 1.7;
}

// Relief.a: 이 점이 떠 있는 땅이 발보다 화면 아래로 얼마나 나와 있는가(1 = 발 자리, 512px 에서 0). 앞으로 뻗은 팔과 칼을 웅덩이가 덮지 않게 한다(GroundWrite.fx 의 Reach).
struct Both { float4 Color : COLOR0; float4 Relief : COLOR1; };
Both Paint(float3 c, float3 n, float metal, float3 at)
{
    Both o;
    o.Color = float4(Tone(c), 1);
    n = dot(n, Eye) < 0 ? n - 2 * dot(n, Eye) * Eye : n;
    o.Relief = float4(dot(n, Right) * .5 + .5, dot(n, Up) * .5 + .5, metal, 1) * (1 - clamp(-at.y * .5 * Unit.x, 0, 220) / 512);
    return o;
}

// 석상일 때의 살갗. 돌이 벗겨지는 자리를 돌려준다(1 돌, 0 산 몸). 금은 돌이 떨어지기 전에 먼저 간다.
float Crust(float3 rest, out float crack)
{
    float n = Mottle(rest * .62 + Stone.z) * .62 + Mottle(rest * 1.9 + 7) * .38;
    float left = Stone.x * 1.5 - .25 - n - (rest.z - 7) * .020;                           // 위에서부터 벗겨진다
    float seam = abs(Mottle(rest * 1.35 + 21) - .5) + abs(Mottle(rest * 3.1 + 3) - .5) * .35;
    crack = (Stone.x < 1 && Stone.x > 0) ? (1 - smoothstep(.012, .05, seam)) * smoothstep(.62, .30, left) : 0;
    return Stone.x >= 1 ? 1 : Stone.x <= 0 ? 0 : smoothstep(-.012, .012, left);
}

float3 Masonry(float3 n, float3 at, float3 rest, float3 skin, float ao, inout float3 face)
{
    float broad = Mottle(rest * .55 + Stone.z), grain = Mottle(rest * 5.1 + 11), grit = Mottle(rest * 13 + 5);
    float3 bump = float3(Mottle(rest * 4.3 + 31), Mottle(rest * 4.3 + 47), Mottle(rest * 4.3 + 63)) - .5;
    n = normalize(n + bump * .34);
    face = n;
    float worn = dot(skin, float3(.3, .6, .1));
    float3 base = lerp(float3(.050, .049, .047), float3(.142, .137, .128), broad * .55 + grain * .3 + grit * .15) * (.66 + 1.5 * saturate(worn * 3));
    // 비가 흘러내린 검은 줄과, 하늘을 보는 면에 앉은 이끼
    float streak = smoothstep(.52, .80, Mottle(float3(rest.xy * 2.6, rest.z * .30) + 9));
    base *= 1 - .50 * streak * saturate(1 - n.z);
    float moss = Stone.y * smoothstep(.50, .92, saturate(n.z * .75 + .25) * (.35 + .95 * Mottle(rest * .9 + 71)) + .26 * grain - .12 + .16 * saturate(1 - at.z / 5)) * .85;
    base = lerp(base, lerp(float3(.022, .027, .013), float3(.080, .086, .042), grain * .6 + grit * .4), moss);
    return Light(n, at, base, 0, .93, lerp(.35, 1, ao));
}

float3 Turned(VSOut i, float3 local) { return normalize(i.X * local.x + i.Y * local.y + cross(i.X, i.Y) / max(length(i.X), 1e-3) * local.z); }

Both SolidPS(VSOut i)
{
    float4 skin = tex2D(SkinSampler, i.UV.xy), shape = tex2D(ShapeSampler, i.UV.xy);
    clip(min(skin.a - .25, i.At.z + UNDER));
    float3 n = Turned(i, shape.xyz * 2 - 1) * Unit.z, base = ToLinear(skin.rgb), face = n;
    float ao = shape.a, smooth_ = saturate(skin.a * 2 - 1), crack, crust = Crust(i.Rest, crack), metal = saturate(smooth_ * 1.6);
    if (Unit.z < 0) return Paint(Light(n, i.At, base * .5, 0, .95, .22) * lerp(1, .8, crust), n, 0, i.At);    // 안쪽은 늘 그늘이다
    float3 c = Light(n, i.At, base, metal, lerp(.86, .36, smooth_), ao);
    if (crust > 0)
    {
        c = lerp(c, Masonry(n, i.At, i.Rest, base, ao, face), crust);
        metal *= 1 - crust;
    }
    c *= 1 - .88 * crack;
    return Paint(c, lerp(n, face, crust), metal * .55, i.At);
}
Both BodyPS(VSOut i) { return SolidPS(i); }

Both ClothPS(VSOut i)
{
    float4 skin = tex2D(SkinSampler, i.UV.xy), shape = tex2D(ShapeSampler, i.UV.xy);
    clip(skin.a - .25);
    float3 n = Turned(i, shape.xyz * 2 - 1);
    float inside = Unit.z < 0 ? 1 : 0, crack, crust = Crust(i.Rest, crack);
    n *= Unit.z;
    // 방의 푸른 빛이 곱해져도 바랜 분홍이 아니라 검붉게 남도록 색을 짙게 적는다.
    float3 dye = ToLinear(skin.rgb), base = max(lerp(dot(dye, float3(.3, .6, .1)), dye, 1.3), 0) * float3(.70, .56, .52) * (1 - .45 * inside), face = n;
    // 빛이 얇은 천을 조금 지나온다
    float through = saturate(-dot(n, Key)) * .16;
    float3 c = Light(n, i.At, base, 0, .92, inside > 0 ? .55 : .9) + base * KeyColor * through * (1 - crust);
    if (crust > 0) c = lerp(c, Masonry(n, i.At, i.Rest, base, .85 - .4 * inside, face), crust);
    c *= 1 - .88 * crack;
    return Paint(c, lerp(n, face, crust), 0, i.At);
}

// 창백하고 마른 살갗과 녹슨 쇠. 겉색과 틈의 그늘은 꼭짓점에 구워져 있고, 잔주름과 땀구멍만 여기서 얹는다.
Both ArmPS(ArmOut i)
{
    clip(min(i.Rest.x - Unit.w, i.At.z + UNDER - Stone.y));     // Stone.y = 손목을 묻은 흙의 높이
    float3 n = normalize(i.N.xyz), rest = i.Rest, face;
    float iron = smoothstep(.2, .3, i.N.w), horn = saturate(i.N.w * 8) * (1 - iron), dry = Stone.w, ao = lerp(1, i.Color.a, .86);
    float3 long_ = rest * float3(1.8, 6, 6);
    float3 wrinkle = float3(Mottle(long_), Mottle(long_ + 13), Mottle(long_ + 29)) - .5, pore = float3(Mottle(rest * 23), Mottle(rest * 23 + 7), Mottle(rest * 23 + 17)) - .5;
    n = normalize(n + (wrinkle * .17 + pore * .08) * (1 - horn * .8));
    float3 base = ToLinear(i.Color.rgb) * lerp(1.05, 1.35, Mottle(rest * 4));
    // 잿빛 석상이나 촛불 앞에서도 손이 묻히거나 누렇게 보이지 않도록 살갗만 조금 밝고 차갑게 적는다
    base *= (Unit.w < -50 ? 1 : lerp(float3(1.06, 1.12, 1.20), 1, iron));
    base = lerp(base, dot(base, .33) * float3(.62, .60, .56), dry * .6);
    float rough = lerp(lerp(.62, .34, horn), .62, iron);
    float3 c = Light(n, i.At, base, iron * i.N.w, lerp(rough, .92, dry), ao);
    // 얇은 살을 빛이 얕게 지나온다
    c += base * float3(.52, .20, .13) * (1 - iron) * (1 - dry) * saturate(1 - abs(dot(n, Key) + .1) * 2.0) * .8 * ao;
    if (Stone.x > 0)
    {
        float crack, crust = Crust(rest * float3(.8, 1, 1), crack);
        c = lerp(c, Masonry(n, i.At, rest, base * .4, ao, face), crust) * (1 - .88 * crack);
    }
    return Paint(c, n, iron * .4, i.At);
}

Both RockPS(VSOut i)
{
    clip(i.At.z + UNDER);
    // 깨진 면마다 빛을 따로 받아야 모서리가 선다
    float3 round = normalize(i.Rest / float3(1, .5625, .1764)), local = cross(ddx(i.Rest), ddy(i.Rest)), rest = i.Rest * 1.7 + i.UV.x * 60;
    local = normalize(normalize(local) * (dot(local, round) < 0 ? -1 : 1) + round * .25);
    float3 n = Turned(i, normalize(local + (float3(Mottle(rest * 1.3), Mottle(rest * 1.3 + 9), Mottle(rest * 1.3 + 19)) - .5) * .9));
    float grain = Mottle(rest * 2.2 + 5);
    // 땅에서 갓 뜯겨 들린 돌(Stone.y): 볕을 받던 윗면은 바닥보다 밝고, 흙에 묻혀 있던 옆과 밑은 젖어 검다
    float top = smoothstep(.20, .62, n.z), bare = lerp(1, lerp(.20, 1.55 * lerp(.42, 1.15, Mottle(rest * 3.7 + 2) * .55 + Mottle(rest * 9 + 4) * .45), top), Stone.y);
    float3 c = Light(n, i.At + float3(0, 0, 1.0 * Stone.y * top), lerp(float3(.040, .036, .032), float3(.115, .104, .090), grain) * (1 + .7 * Stone.x) * bare, 0, .95, lerp(.8, lerp(.35, 1, top), Stone.y));
    return Paint(c, n, 0, i.At);
}

technique Body { pass P0 { VertexShader = compile VS_SHADERMODEL BodyVS(); PixelShader = compile PS_SHADERMODEL BodyPS(); } }
technique Cloth { pass P0 { VertexShader = compile VS_SHADERMODEL ClothVS(); PixelShader = compile PS_SHADERMODEL ClothPS(); } }
technique Rock { pass P0 { VertexShader = compile VS_SHADERMODEL BodyVS(); PixelShader = compile PS_SHADERMODEL RockPS(); } }
technique Arm { pass P0 { VertexShader = compile VS_SHADERMODEL ArmVS(); PixelShader = compile PS_SHADERMODEL ArmPS(); } }
technique ArmDepth { pass P0 { VertexShader = compile VS_SHADERMODEL ArmDepthVS(); PixelShader = compile PS_SHADERMODEL ArmDepthPS(); } }
technique BodyDepth { pass P0 { VertexShader = compile VS_SHADERMODEL BodyDepthVS(); PixelShader = compile PS_SHADERMODEL DepthPS(); } }
technique ClothDepth { pass P0 { VertexShader = compile VS_SHADERMODEL ClothDepthVS(); PixelShader = compile PS_SHADERMODEL DepthPS(); } }

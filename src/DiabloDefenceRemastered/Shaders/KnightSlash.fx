// 문지기 기사의 칼이 지나간 자리(KnightTrail.cs 가 자리를 적고 KnightSlash.cs 가 그린다).
//  Glass: 칼이 가른 두꺼운 바람. 유리처럼 두께가 있어 뒤 풍경이 결을 따라 꺾이고 색이 갈라지며, 날 끝은 굵게 달아 있다. 미리 곱한 알파로 풍경을 바꿔 그린다.
//  Earth: 무덤지기의 삽에 밀린 흙(GraveDirtArt.cs). 유리보다 두껍고 탁하며, 테두리가 울퉁불퉁하고 뒤쪽은 부서져 흙가루로 흩어진다.
//  Fleck: 튀는 쇳가루와 티끌. 더하기 빛이다.
//  꼭짓점 색: r 세기, g 폭에서 날 끝의 자리, b 풍경을 덜 꺾는 정도, a 칼이 도는 면이 이쪽을 보는 정도(띠만).
//  꼭짓점 자리: x 오래된 정도(1 = 지금 날이 있는 곳), y 안쪽에서 바깥쪽, z 지나온 길이, w 씨앗. Turn = 바깥쪽 방향과 칼이 간 방향(화면).
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0
    #define PS_SHADERMODEL ps_4_0
#endif

float4x4 ToClip;
float2 ToUv;   // 월드 px 하나의 화면 uv
texture SceneTexture;
sampler2D SceneSampler : register(s0) = sampler_state
{
    Texture = <SceneTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

struct GlassIn { float3 At : POSITION0; float4 Color : COLOR0; float4 Way : TEXCOORD0; float4 Turn : TEXCOORD1; };
struct GlassOut { float4 Position : SV_POSITION; float4 Color : COLOR0; float4 Way : TEXCOORD0; float4 Turn : TEXCOORD1; float2 Uv : TEXCOORD2; };
// 방 메시가 적은 깊이와 같은 단위로 바꾼다(SpriteNoShadow.fx 와 같은 식). 그대로 견주면 띠의 아래쪽이 바닥에 묻힌다. At.z = 바닥 자리의 y ÷ 4096. Iso = 방의 H + 16, N, 방이 있는가
float3 Iso;
float3 Sunk(float3 at)
{
    float foot = at.z * 4096, dmin = -.6123724 * (2 * Iso.y + 2) - 3;
    float d = min(-.6123724 * (foot - Iso.x) / 16 - .5 * (foot - at.y) / 39.1918, -.6123724 * (at.y - Iso.x) / 16 - .02);
    return float3(at.xy, lerp(at.z, saturate((d - dmin) / (.6123724 * 2 + 1 - dmin)), Iso.z));
}
GlassOut GlassVS(GlassIn i)
{
    GlassOut o;
    float4 clip = mul(float4(Sunk(i.At), 1), ToClip);
    o.Position = clip;
    o.Color = i.Color;
    o.Way = i.Way;
    o.Turn = i.Turn;
    o.Uv = float2(clip.x, -clip.y) * .5 + .5;
    return o;
}

float Hash(float2 p) { p = frac(p * float2(.1031, .1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.y); }
float Noise(float2 x)
{
    float2 c = floor(x), f = frac(x); f = f * f * (3 - 2 * f);
    return lerp(lerp(Hash(c), Hash(c + float2(1, 0)), f.x), lerp(Hash(c + float2(0, 1)), Hash(c + float2(1, 1)), f.x), f.y);
}
float Bell(float x, float w) { x /= w; return exp(-x * x); }

// 뜨거운 정도 → 색. 하얀 심에서 달빛 쇳빛을 거쳐 짙은 남빛으로 식는다.
float3 Glow(float heat)
{
    return lerp(lerp(float3(.17, .20, .28), float3(.62, .69, .82), smoothstep(.02, .55, heat)), float3(1, .985, .96), smoothstep(.55, 1.30, heat));
}

// 바람의 두께. 날 끝에서 가장 두껍고 자루 쪽으로 고르게 얇아진다. 굵은 결은 칼이 간 쪽으로 길게 흐르고, 식으면 얇은 결부터 꺼진다.
// x 는 풍경을 꺾는 굵은 두께, y 는 잔결까지 얹은 빛의 두께다. 잔결로 풍경을 꺾으면 등고선 같은 줄이 생긴다.
float2 Thick(float s, float v, float core, float late, float seed)
{
    float d = v - core, shape = d < 0 ? smoothstep(0, 1, pow(saturate(1 + d / core), .8)) : 1 - smoothstep(0, max(1 - core, .001), d);
    float bow = v + .025 * sin(s * .6 + seed) + .07 * late, ridge = Noise(float2(s * .15 + seed, bow * 4.6)), fine = Noise(float2(s * .11 - seed, bow * 15));
    shape *= smoothstep(late * 1.15 - .62, late * 1.15 + .06, ridge * .75 + .25 * shape);
    return shape * float2(.52 + .60 * ridge, .46 + .42 * ridge + .34 * fine);
}

float4 GlassPS(GlassOut i) : COLOR0
{
    float power = i.Color.r * 2, core = i.Color.g, face = i.Color.a;
    float u = i.Way.x, v = i.Way.y, s = i.Way.z, seed = i.Way.w, late = 1 - u, d = v - core;
    float2 ray = normalize(i.Turn.xy), way = normalize(i.Turn.zw);

    float2 h = Thick(s, v, core, late, seed), across = (Thick(s, v + .03, core, late, seed) - h) / .03, along = (Thick(s + .12, v, core, late, seed) - h) / .12;
    float life = smoothstep(0, .34, u) * saturate(late * 26) * saturate(power), cover = smoothstep(.03, .30, h.x) * life;

    // 두께의 기울기만큼 풍경이 꺾이고, 칼이 간 쪽으로 끌린다. 가장자리에서는 꺾임도 없어져야 이음매가 보이지 않는다.
    float2 bend = -ray * across.x * 4.6 - way * (along.x * 8 + 16 * h.x * u);
    // 옆에서 본 띠는 접혀 겹치므로 덜 꺾고 덜 밝힌다.
    bend *= cover * (.45 + .55 * face) * (1 - i.Color.b) * min(1, 26 / max(length(bend), 1e-3));
    float3 seen = 0;
    for (int k = -1; k <= 1; k++)
    {
        float2 at = bend + way * (k * 4.0 * h.x * cover * (1 - i.Color.b));
        seen.r += tex2D(SceneSampler, i.Uv + at * .86 * ToUv).r;
        seen.g += tex2D(SceneSampler, i.Uv + at * ToUv).g;
        seen.b += tex2D(SceneSampler, i.Uv + at * 1.14 * ToUv).b;
    }
    seen /= 3;

    // 결의 비탈에 맺히는 빛
    float2 lean = -ray * across.y * .17 - way * along.y * .25;
    float shine = pow(saturate(dot(normalize(float3(lean, 1)), float3(-.36, -.62, .70))), 12);
    // 날 끝: 바깥은 또렷하고 안쪽으로 굵게 번진다. 이 줄이 몸보다 먼저 꺼져야 끝에 실 한 가닥만 남지 않는다.
    float broad = Noise(float2(s * .5 + seed, 2.5)), full = (.40 + .60 * u) * (.70 + .45 * broad);
    float keen = Bell(d, d < 0 ? .050 * full + .008 : .012) * smoothstep(.34, .86, u + .16 * broad);
    float flare = d < 0 ? exp(d / (.07 + .13 * u)) * h.y * u : exp(-d / .035) * h.x * u;
    // 지금 날이 있는 쪽이 가장 밝고 꼬리로 고르게 옅어진다.
    float fresh = u * u, sheet = h.y * h.y * (.05 + .34 * fresh);

    float3 tint = float3(.96, 1.02, 1.12);
    float3 light = Glow(.40 + .6 * h.y * u) * (sheet + shine * h.y * (.16 + .62 * fresh)) * (.34 + .66 * face) + Glow(.5 + .6 * u) * flare * (.22 + .24 * face) + Glow(1.5) * keen * (.50 + .52 * u);
    return float4(seen * tint * (1 + .26 * h.x) * cover + light * life * max(1, power), cover);
}

// 흙은 스스로 빛나지 않는다. 뒤에 비치는 풍경의 밝기로 그 자리의 불빛을 어림한다.
float4 EarthPS(GlassOut i) : COLOR0
{
    float power = i.Color.r * 2, u = i.Way.x, v = i.Way.y, s = i.Way.z, seed = i.Way.w, late = 1 - u;
    float2 ray = normalize(i.Turn.xy), way = normalize(i.Turn.zw);
    // 테두리는 덩이져 들쭉날쭉하다.
    float rough = Noise(float2(s * 4.2 + seed, 3.1)) * .15 + Noise(float2(s * 11 - seed, 7.7)) * .07;
    float lump = Noise(float2(s * 4.8 - seed, 1.3)) * .13 + Noise(float2(s * 12 + seed, 9.2)) * .06;
    float body = smoothstep(rough, rough + .20, v) * (1 - smoothstep(1 - lump - .13, 1 - lump, v));
    // 날이 간 쪽으로 길게 쓸린 흙결. 뒤 40%는 덩이마다 다른 때에 끊겨 나간다.
    float drag = Noise(float2(s * 1.1 + seed, v * 9)), grain = Noise(float2(s * 15 + seed, v * 24)), torn = Noise(float2(s * 3.4 - seed, v * 5.5));
    float hold = smoothstep(late * 1.75 - .74, late * 1.75 - .50, torn * .72 + .28 * drag);
    float cover = body * hold * smoothstep(0, .12, u) * saturate(power);
    float thick = cover * (.55 + .45 * drag);
    // 두께의 비탈만큼만 살짝 꺾인다(2~5px).
    float2 bend = (ray * (v - .5) * 3.2 - way * (1.4 + 3.4 * drag * u)) * thick;
    float3 seen = tex2D(SceneSampler, i.Uv + bend * ToUv).rgb, around = (tex2D(SceneSampler, i.Uv + 16 * ray * ToUv).rgb + tex2D(SceneSampler, i.Uv - 16 * ray * ToUv).rgb + tex2D(SceneSampler, i.Uv + 16 * way * ToUv).rgb) / 3;
    float lit = clamp(dot(around, float3(.34, .5, .16)) * 2.2 + .62, .62, 1.35);
    float3 soil = lerp(float3(.271, .216, .176), float3(.50, .365, .25), saturate(.15 + .85 * drag) * smoothstep(0, .45, body));
    // 날 끝 쪽 테두리에는 막 부서진 마른 흙이 밝게 몰린다. 어두운 바닥에서도 지나간 길이 읽히게 하는 줄이다.
    float crest = Bell(v - .80 + lump * .8, .13) * (.35 + .65 * drag) * u;
    float dense = saturate(thick * (.42 + .34 * u) + crest * cover * .45);
    soil = lerp(soil, float3(.72, .60, .44), crest * .75);
    float dust = smoothstep(.66, .90, grain) * cover * (.30 + .60 * u);
    float3 c = lerp(seen * (1 - .10 * thick), soil * lit, dense);
    c = lerp(c, float3(.678, .565, .412) * lit, dust * .75);
    return float4(c * cover, cover);
}

struct FleckIn { float3 At : POSITION0; float4 Color : COLOR0; float2 Way : TEXCOORD0; };
struct FleckOut { float4 Position : SV_POSITION; float4 Color : COLOR0; float2 Way : TEXCOORD0; };
FleckOut FleckVS(FleckIn i)
{
    FleckOut o;
    o.Position = mul(float4(Sunk(i.At), 1), ToClip);
    o.Color = i.Color;
    o.Way = i.Way;
    return o;
}

// 앞이 밝고 뒤가 가늘게 끌린다.
float4 FleckPS(FleckOut i) : COLOR0
{
    float u = i.Way.x, a = Bell(i.Way.y - .5, lerp(.05, .24, u)) * smoothstep(0, .7, u) * (1 - smoothstep(.86, 1, u));
    return float4(lerp(float3(.80, .84, .94), float3(1, .985, .95), a) * a * i.Color.r * 2, 1);
}

technique Glass { pass P0 { VertexShader = compile VS_SHADERMODEL GlassVS(); PixelShader = compile PS_SHADERMODEL GlassPS(); } }
technique Earth { pass P0 { VertexShader = compile VS_SHADERMODEL GlassVS(); PixelShader = compile PS_SHADERMODEL EarthPS(); } }
technique Fleck { pass P0 { VertexShader = compile VS_SHADERMODEL FleckVS(); PixelShader = compile PS_SHADERMODEL FleckPS(); } }

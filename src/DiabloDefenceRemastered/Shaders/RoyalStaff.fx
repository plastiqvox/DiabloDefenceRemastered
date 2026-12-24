// 아르켄의 놋쇠 지팡이(StaffArt). 색·바닥 y·법선·가림 패스와 바닥 그림자, 지나간 자리.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float2 Camera, ViewSize;
float Alpha, Heat, Blood;
texture GroundTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

struct VSIn { float3 Position : POSITION0; float3 Normal : NORMAL0; float4 Data : TEXCOORD0; };
struct VSOut { float4 Position : SV_POSITION; float3 World : TEXCOORD0; float3 Normal : TEXCOORD1; float4 Data : TEXCOORD2; };

VSOut MainVS(VSIn i)
{
    VSOut o;
    o.Position = mul(float4(i.Position, 1), MatrixTransform);
    o.World = float3(i.Position.xy, i.Data.x);
    o.Normal = i.Normal;
    o.Data = i.Data;
    return o;
}

float Standing(float2 world)
{
    float4 g = tex2D(GroundSampler, (world - Camera) / ViewSize);
    return g.a > .5 ? (g.r * 65280 + g.g * 255) / 16 - 512 + Camera.y : -100000;
}
void Occlude(float3 world) { clip(world.z + 1.5 - Standing(world.xy)); }

float Hash(float2 p) { float3 h = frac(float3(p.xyx) * float3(.1031, .11369, .13787)); h += dot(h, h.yzx + 19.19); return frac((h.x + h.y) * h.z); }
float Noise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
}

// 왼쪽 위에서 드는 빛. 묵은 놋쇠라 골은 검붉고 도드라진 곳만 닳아 밝다.
float4 BrassPS(VSOut i) : COLOR0
{
    Occlude(i.World);
    float3 n = normalize(i.Normal);
    float s = i.Data.y, around = i.Data.z * 6.283185;
    // 새긴 홈: 자루를 비스듬히 감는 줄과 자잘한 흠집
    float carve = s < 150 ? .5 + .5 * sin(s * 1.9 + around * 2) : .6;
    float wear = Noise(float2(s * .55, around * 1.4)) * .6 + Noise(float2(s * 2.1, around * 3.1)) * .4;
    float light = saturate(dot(n, float3(-.42, -.66, .62)));
    float bounce = .34 * saturate(dot(n, float3(.45, .62, .64)));
    float round = saturate(n.z);
    float tone = .04 + .74 * max(light, bounce) + .10 * round + .20 * (wear - .5) + .10 * (carve - .5) - .30 * pow(1 - round, 3);
    float3 c = lerp(float3(.052, .028, .021), float3(.17, .092, .046), saturate(tone / .24));
    c = lerp(c, float3(.36, .225, .105), saturate((tone - .24) / .26));
    c = lerp(c, float3(.62, .455, .245), saturate((tone - .50) / .28));
    float shine = pow(light, 26) * (.45 + .55 * wear);
    c += float3(1, .86, .62) * shine * .62;
    // 달아오른 구슬: 속의 공이 가장 뜨겁고 고리는 안쪽부터 붉어진다. 자루로는 조금만 번진다.
    float ball = step(199, s) * step(s, 201), ring = step(209, s);
    float glow = Heat * (ball + ring * (.62 + .30 * wear) + (1 - ball - ring) * saturate(1 - s / 34) * .55);
    float3 red = lerp(float3(.50, .030, .024), float3(1.12, .20, .10), saturate(glow * (.35 + .75 * light + .45 * wear)));
    red = lerp(red, float3(1.45, .74, .46), ball * Heat * (.45 + .4 * round));
    c = lerp(c, c * .35 + red, saturate(glow));
    return float4(c, 1) * Alpha;
}

float4 GroundPS(VSOut i) : COLOR0
{
    Occlude(i.World);
    float v = clamp((i.World.z - Camera.y + 512) * 16, 0, 65535);
    float hi = floor(v / 256);
    return float4(hi / 255, (v - hi * 256) / 255, 0, 1);
}

float4 NormalPS(VSOut i) : COLOR0
{
    Occlude(i.World);
    float3 n = normalize(i.Normal);
    n.y = min(n.y, .3 * n.y);
    n = normalize(n + float3(0, 0, .7));
    float3 world = float3(n.x, .5 * n.y + .8660254 * n.z, .5 * n.z - .8660254 * n.y);
    return float4(.5 + world * .25, .48);
}

float4 MaskPS(VSOut i) : COLOR0 { Occlude(i.World); return Alpha; }

// 바닥에만 진다. 서 있는 것은 그 픽셀의 바닥 y가 화면 y보다 앞이다.
float4 ShadePS(VSOut i) : COLOR0
{
    clip(5 - abs(Standing(i.World.xy) - i.World.y));
    float edge = 1 - i.Data.z * i.Data.z;
    return float4(0, 0, 0, i.Data.y * edge * edge * Alpha);
}

float4 TrailPS(VSOut i) : COLOR0
{
    Occlude(i.World);
    float v = i.Data.z, back = i.Data.w;
    // 구슬이 지난 바깥쪽이 가장 진하고 자루 쪽으로 옅어진다.
    float body = smoothstep(0, .13, v) * pow(saturate(1 - v), 1.35);
    float streak = .55 + .45 * Noise(float2(v * 23, back * 2.2));
    float3 c = lerp(float3(.95, .66, .36), float3(.62, .16, .08), saturate(back * 1.5));
    // 붉은 날이 뻗은 휘두름은 지팡이의 자취까지 한 빛깔로 이어진다.
    c = lerp(c, lerp(float3(1.05, .25, .15), float3(.55, .035, .03), saturate(back * 1.6)), Blood);
    return float4(c * body * streak * i.Data.y * .95 * Alpha, 1);
}

technique Brass { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL BrassPS(); } };
technique Ground { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL GroundPS(); } };
technique Normal { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL NormalPS(); } };
technique Mask { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL MaskPS(); } };
technique Shade { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL ShadePS(); } };
technique Trail { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL TrailPS(); } };

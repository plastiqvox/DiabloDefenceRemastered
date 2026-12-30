// 아르켄의 문빛(2026-12-29). 갈비뼈 사이로 새어 나와 가슴에서 바닥까지 드리운 빛의 막이 방을 훑는다.
// 등각이라 화면 한 점은 바닥 y 가 높이만큼 앞인 점들이다. 보이는 면(바닥 y 버퍼)부터 Top 까지 열두 번 올라가며 막에 든 만큼 더한다.
// 막은 왕의 발밑을 지나는 곧은 벽이라 막까지의 거리는 높이에 비례해 바뀐다. 표본 사이의 거리만큼 막을 넓혀 읽어 표본이 층으로 보이지 않게 한다.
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
float2 King;             // 발밑(월드 px)
float2 Aim;              // 막이 향한 쪽(땅 기준, 길이 1)
float4 Reach;            // 막의 폭을 넷으로 나눈 자리마다 벽에 막히기까지의 거리(땅 기준 px)
float4 Beam;             // 밝기, 다칠 수 있는가(0~1), 폭(라디안), 바닥에 닿기 시작하는 거리
float2 Sweep;            // 훑는 쪽(+1·-1), 지나간 바닥이 달아 있는 각(라디안)
float Chest, Top, Time, Turn;
float Warm;              // 지나간 바닥에 남은 빛의 세기

texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state { Texture = <SpriteTexture>; };
texture GroundTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Tex : TEXCOORD0;
    float2 World : TEXCOORD1;
};

VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 tex : TEXCOORD0)
{
    VSOut o;
    o.Position = mul(position, MatrixTransform);
    o.Color = color;
    o.Tex = tex;
    o.World = position.xy;
    return o;
}

float Hash(float2 p) { return frac(sin(floor(dot(p, float2(1271.0, 3117.0))) * 0.1) * 43758.5453); }

float Noise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
}

float3 AirToLinear(float3 color)
{
    color = max(0.0, color);
    return lerp(color / 12.92, pow((color + 0.055) / 1.055, 2.4), step(0.04045, color));
}

// 벽에 막히기 전인가. 막의 왼쪽과 오른쪽이 따로 막힌다
float Clear(float r, float side)
{
    float x = saturate(side * 0.5 + 0.5) * 3.0;
    float far = lerp(lerp(Reach.x, Reach.y, saturate(x)), lerp(Reach.z, Reach.w, saturate(x - 2.0)), saturate(x - 1.0));
    return 1.0 - smoothstep(far - 8.0, far + 14.0, r);
}

// 그 점을 지나는 빛살이 바닥에 닿는 거리
float Land(float h, float r) { return r * Chest / max(Chest - h, 6.0); }

// 가슴에서 퍼지는 빛의 부채가 그 점에 있는가. 가장 가파른 살은 Near 에서 바닥에 닿고, 멀리 뻗는 살일수록 옅다
float Fan(float h, float r)
{
    float land = Land(h, r);
    return smoothstep(Beam.w - 26.0, Beam.w + 14.0, land) * (1.0 - smoothstep(330.0, 980.0, land)) * (1.0 - smoothstep(-6.0, 8.0, h - Chest));
}

// 갈비뼈가 가른 살. 가슴에서 뻗는 줄기마다 밝기가 다르고, 훑는 동안 살이 바뀐다. 공중의 막과 바닥의 띠가 같은 살을 쓴다
float Rib(float h, float r)
{
    float ray = log(max(Land(h, r), 20.0));
    float n = Noise(float2(ray * 9.0 + 40.0, Turn * 4.0)) * 0.62 + Noise(float2(ray * 25.0 - 7.0, Turn * 8.0 + Time * 0.4)) * 0.38;
    return 0.20 + 1.15 * smoothstep(0.30, 0.74, n);
}

float4 ShinePS(VSOut input) : COLOR0
{
    float2 world = input.World;
    float4 g = tex2Dlod(GroundSampler, float4((world - Camera) / ViewSize, 0, 0));
    float h0 = g.a > 0.5 ? max(0.0, (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y - world.y) : 0.0;
    float span = max(0.0, Top - h0), dh = span / 12.0, blur = abs(Aim.x) * dh, tilt = 2.0 * (Aim.x < 0.0 ? min(Aim.x, -0.02) : max(Aim.x, 0.02));
    float air = 0.0, edge = 0.0;
    [loop] for (int i = 0; i < 12; i++)
    {
        float h = h0 + dh * (i + 0.5);
        float2 d = float2(world.x, world.y + h) - King;
        d.y *= 2.0;
        float r = length(d), along = dot(d, Aim), side = Aim.x * d.y - Aim.y * d.x;
        float w = Beam.z * r + 4.0, wide = sqrt(w * w + blur * blur);
        float k = exp(-side * side / (wide * wide)) * (w / wide) * smoothstep(-4.0, 12.0, along) * Clear(r, side / wide);
        // 살의 무늬는 막 위의 점에서 읽는다. 표본의 자리에서 그대로 읽으면 표본마다 무늬가 끊긴다
        float on = h - clamp(side / tilt, -dh, dh);
        float2 plane = float2(d.x, d.y + 2.0 * (on - h));
        float pr = length(plane);
        k *= Fan(on, pr);
        // 가슴 쪽 뿌리는 옅다. 몸짓이 빛에 묻히면 어느 쪽으로 훑을지 읽지 못한다
        k *= lerp(0.7, Rib(on, pr), smoothstep(24.0, 80.0, pr)) * lerp(0.26, 1.0, smoothstep(18.0, 128.0, pr));
        k *= 0.72 + 0.5 * Noise(d / 74.0 + float2(Time * 0.31, -Time * 0.17));
        k /= 1.0 + r / 520.0;
        air += k;
        edge += k * smoothstep(0.35, 1.3, abs(side) / wide);
    }
    // 막을 마주 보면 지나는 길이 짧아 옅고, 옆에서 보면 길어 짙다. 어느 쪽에서 보아도 막이 있는 자리를 알게 차이를 줄인다
    float seen = saturate(30.0 / max(30.0, abs(Aim.x) * 2.0 * Top));
    air *= pow(seen, -0.52) / 12.0;
    edge *= pow(seen, -0.52) / 12.0;

    // 빛이 닿은 면. 다치는 동안에는 가운데가 희게 타고 가장자리가 붉다
    float2 s = float2(world.x, world.y + h0) - King;
    s.y *= 2.0;
    float sr = length(s), salong = dot(s, Aim), sside = (Aim.x * s.y - Aim.y * s.x), sw = Beam.z * sr + 4.0, q = abs(sside) / sw;
    float lit = Fan(h0, sr) * smoothstep(-4.0, 12.0, salong) * Clear(sr, sside / sw);
    float grain = (0.78 + 0.4 * Noise(s / 9.0)) * (0.50 + 0.62 * Rib(h0, sr));
    float core = exp(-q * q * 1.5) * lit * grain, rim = exp(-pow((q - 1.35) / 0.5, 2.0)) * lit * grain;

    // 막 지나간 바닥에 남아 식어 가는 빛
    float gap = -atan2(sside, max(salong, 0.001)) * Sweep.x / Sweep.y;
    float after = gap > 0.0 && salong > 0.0 ? pow(saturate(1.0 - gap), 2.2) : 0.0;
    after *= smoothstep(Beam.w - 14.0, Beam.w + 30.0, sr) * (1.0 - smoothstep(Reach.y - 40.0, Reach.y + 10.0, sr)) * (h0 < 3.0 ? 1.0 : 0.0);
    float ash = Noise(s / 13.0 + 5.0) * 0.6 + Noise(s / 5.0) * 0.4;
    after *= smoothstep(0.36, 0.86, ash + 0.18 * saturate(1.0 - gap * 3.0));

    float2 c = world - King + float2(0, Chest);
    float flare = exp(-dot(c, c) / 300.0) * 0.30 + exp(-dot(c, c) / 5200.0) * 0.08;

    float3 gold = float3(1.0, 0.80, 0.47), red = float3(1.0, 0.16, 0.07);
    float3 color = gold * (air * 2.3 + core * (0.24 + 0.44 * Beam.y) + flare)
                 + red * Beam.y * (edge * 0.75 + rim * 0.34);
    color = color * Beam.x + float3(1.0, 0.30, 0.10) * (after * 0.42 * Warm);
    return float4(AirToLinear(min(color, 1.25)) * tex2D(SpriteSampler, input.Tex).a, 0);
}

technique Shine
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL ShinePS();
    }
}

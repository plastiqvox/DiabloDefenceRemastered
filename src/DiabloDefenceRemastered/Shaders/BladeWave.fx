// 아르켄의 검기와 달리는 균열(BladeWaveArt). 길이는 모두 등각 바닥에서 잰 월드 px 이다(화면 세로는 절반).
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
float Seed, Time, Fade;
float2 Front;   // 나아가는 쪽(바닥 단위 벡터)
texture3D NoiseVolume;
sampler3D NoiseSampler : register(s0) = sampler_state
{
    Texture = <NoiseVolume>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Wrap; AddressV = Wrap; AddressW = Wrap;
};
texture GroundTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
texture SceneTexture;
sampler2D SceneSampler : register(s2) = sampler_state
{
    Texture = <SceneTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

struct VSIn { float2 Position : POSITION0; float4 Data : TEXCOORD0; float4 More : TEXCOORD1; };
struct VSOut { float4 Position : SV_POSITION; float2 World : TEXCOORD0; float4 Data : TEXCOORD1; float4 More : TEXCOORD2; };
VSOut MainVS(VSIn i)
{
    VSOut o;
    o.Position = mul(float4(i.Position, 0, 1), MatrixTransform);
    o.World = i.Position;
    o.Data = i.Data;
    o.More = i.More;
    return o;
}

float3 Noise(float3 p) { return tex3Dlod(NoiseSampler, float4(p, 0)).rgb - 0.5; }
float4 Ground(float2 world) { return tex2Dlod(GroundSampler, float4((world - Camera) / ViewSize, 0, 0)); }

// 앞에 선 몸과 벽이 가린다.
float Cover(float2 world, float floorY)
{
    float4 g = Ground(world);
    float y = (g.r * 65280.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
    return g.a < 0.5 || y <= floorY + 2.0 ? 1.0 : 0.0;
}

// 이셀라의 검기는 같은 결을 불빛으로 물들인다.
float Tinder;
float3 Hue(float3 c) { return lerp(c, float3(c.r * 1.22, c.r * 0.40 + c.g * 0.62, c.r * 0.035 + c.b * 0.42), Tinder); }

// 왕의 붉은 기운(Meteor.fx 와 같은 색)
float3 Royal(float t)
{
    float3 c = lerp(float3(0.075, 0.005, 0.008), float3(0.46, 0.026, 0.026), smoothstep(0.02, 0.34, t));
    c = lerp(c, float3(1.02, 0.145, 0.080), smoothstep(0.30, 0.64, t));
    return lerp(c, float3(1.42, 0.66, 0.42), smoothstep(0.68, 1.0, t));
}

// 날. Data = 폭의 자리(-1~1), 앞날에서 뒤로 잰 거리, 옆으로 잰 거리, 진하기. More = 바닥 y, 떠난 자리에서 잰 거리.
// 앞날만 날카롭고 뒤는 결마다 길이가 다르게 찢어진다. 결은 바닥에 머무르고 날이 그 위를 지나가므로 막이 끌려가는 듯 보이지 않는다.
float4 SlashPS(VSOut i) : COLOR0
{
    float cover = Cover(i.World, i.More.x) * i.Data.w;
    clip(cover - 0.004);
    float v = i.Data.x, back = i.Data.y, side = i.Data.z, along = i.More.y;
    float taper = sqrt(saturate(1.0 - v * v));
    float3 broad = Noise(float3(side * 0.0062, along * 0.0026, Seed * 7.0 + Time * 0.10));
    float3 grain = Noise(float3(side * 0.0310 + broad.r * 0.35, along * 0.0050, Seed * 3.0));
    float3 fine = Noise(float3(side * 0.0560 + grain.g * 0.55 + broad.b * 0.8, along * 0.0125, Seed * 5.0 + 0.4));

    // 앞날: 가운데가 두껍고 뜨겁고 끝은 실처럼 가늘다. 굵기와 밝기가 결을 따라 달라 그어 놓은 선처럼 보이지 않는다.
    float edge = back - 1.0 - 3.4 * taper * saturate(0.5 + 1.6 * grain.b);
    float keen = smoothstep(0.02, 0.50, taper) * smoothstep(0.0, 1.0, back);
    float lip = exp(-edge * edge / (0.9 + 15.0 * taper * saturate(0.5 + 1.8 * broad.b))) * keen;
    float core = exp(-edge * edge / (0.8 + 6.0 * taper)) * keen * saturate(0.62 + 2.0 * fine.b + 1.6 * grain.g) * smoothstep(0.25, 0.85, taper);

    // 뒤로 찢긴 결. 가운데일수록 길고, 앞날에서는 늘 이어져 있다.
    float reach = 112.0 * taper * saturate(0.66 + 1.1 * broad.g + 1.5 * grain.r);
    float x = back / max(reach, 1.0);
    float torn = (1.0 - smoothstep(0.12, 1.0, x)) * smoothstep(0.0, 4.0, back);
    float strand = saturate(0.98 + 1.7 * grain.r + 0.7 * fine.r - 0.60 * smoothstep(0.05, 0.85, x));
    float body = torn * strand;
    float second = exp(-pow((back - 16.0 - 24.0 * (0.5 + broad.b) * taper) / (1.4 + 2.2 * taper), 2.0)) * saturate(0.10 + 3.0 * fine.g + 1.3 * grain.g) * taper;

    // 날 바로 뒤만 달아 있고 곧 검붉게 식는다. 결 사이는 거의 검다.
    float heat = saturate((0.46 * exp(-back * 0.075) + 0.15 + 0.55 * fine.g + 0.75 * grain.b) * saturate(0.25 + body) + 0.30 * second);
    float a = saturate(0.86 * lip + 0.88 * body + 0.4 * second);
    float3 c = Royal(heat) * saturate(0.88 * body + 0.4 * second) + lip * float3(0.80, 0.105, 0.070) + core * float3(1.05, 0.86, 0.66);
    return float4(Hue(c), a) * cover;
}

// 날이 지나는 바닥에 비친 붉은 빛. 몸과 벽에는 묻지 않는다.
float4 CastPS(VSOut i) : COLOR0
{
    clip(0.5 - Ground(i.World).a);
    float v = i.Data.x, back = i.Data.y;
    float taper = sqrt(saturate(1.0 - v * v));
    float3 n = Noise(float3(i.Data.z * 0.012, i.More.y * 0.010, Seed * 4.0));
    float near = exp(-pow((back - 26.0) / 24.0, 2.0)) * taper * saturate(0.75 + 1.4 * n.r);
    return float4(Hue(float3(0.60, 0.050, 0.034)) * near * 0.34 * i.Data.w, 0.0);
}

// 날 뒤로 비치는 것을 민다(Distortion.fx 의 왜곡 지도: 네 채널 = +x, −x, +y, −y).
float4 SlashBendPS(VSOut i) : COLOR0
{
    float cover = Cover(i.World, i.More.x) * i.Data.w;
    clip(cover - 0.004);
    float v = i.Data.x, back = i.Data.y;
    float taper = sqrt(saturate(1.0 - v * v));
    float3 n = Noise(float3(i.Data.z * 0.011, i.More.y * 0.009, Seed * 5.0));
    // 날에서 가장 세게 앞으로 당기고 뒤로 가며 되밀린다.
    float push = exp(-pow((back - 7.0) / 9.0, 2.0)) - 0.55 * exp(-pow((back - 34.0) / 18.0, 2.0));
    float2 away = float2(Front.x, Front.y * 0.5) * push * 0.85 + n.xy * float2(1.4, 0.9) * smoothstep(9.0, 26.0, back) * exp(-back / 60.0);
    away *= taper * cover;
    return float4(max(away.x, 0.0), max(-away.x, 0.0), max(away.y, 0.0), max(-away.y, 0.0));
}

// ── 균열 ──────────────────────────────────────────────────────
// Head = 머리까지, Extent = 끝까지 거리, Pace = 바닥에서 잰 속도(px/초).
float2 From;
float Head, Extent, Pace;
float2 Holes[6];   // 벌레가 비집고 나오는 자리(달린 거리)와 벌어진 정도

// Hash1·Zig·Path 와 틈의 폭은 BladeWave.Fissure·Widest 와 같은 식이다. 한쪽을 바꾸면 다른 쪽도 바꾼다.
float Hash1(float x)
{
    float p = frac((x + floor(Seed * 251.0)) * 0.1031);
    p *= p + 33.33;
    p *= p + p;
    return frac(p);
}
float3 Hash3(float2 p)
{
    float3 k = frac((p + floor(Seed * float2(61.0, 47.0))).xyx * float3(0.1031, 0.1030, 0.0973));
    k += dot(k, k.yzx + 33.33);
    return frac((k.xxy + k.yzz) * k.zyx);
}
float Zig(float a, float size, float salt)
{
    float k = floor(a / size), f = a / size - k;
    return lerp(Hash1(k + salt), Hash1(k + 1.0 + salt), f) - 0.5;
}
// 금은 곧게 가지 않고 마디마다 꺾인다.
float Path(float a) { return smoothstep(0.0, 46.0, a) * (Zig(a, 47.0, 3.0) * 30.0 + Zig(a, 17.0, 71.0) * 11.0); }

float2 Along(float2 world)
{
    float2 g = (world - From) * float2(1.0, 2.0);
    return float2(dot(g, Front), dot(g, float2(-Front.y, Front.x)));
}

// 갈라진 틈까지의 거리(안쪽이 음수). 본줄기에서 앞으로 비스듬히 뻗는 잔가지가 있다.
float Crack(float2 q, float open, out float away)
{
    float slope = (Path(q.x + 2.0) - Path(q.x - 2.0)) * 0.25;
    float d = (q.y - Path(q.x)) / sqrt(1.0 + slope * slope);
    away = d;
    float width = 5.5 + 6.5 * (0.5 + Zig(q.x, 29.0, 11.0));
    [unroll] for (int h = 0; h < 6; ++h) { float2 hole = Holes[h]; width += hole.y * 4.0 * exp(-(q.x - hole.x) * (q.x - hole.x) / 260.0); }
    width *= open;
    float best = abs(d) - width;
    float cell = floor(q.x / 62.0);
    [unroll] for (int k = 0; k < 2; ++k)
    {
        float c = cell - k;
        float at = (c + 0.15 + 0.7 * Hash1(c + 23.0)) * 62.0;
        float turn = (0.45 + 0.55 * Hash1(c + 37.0)) * (Hash1(c + 5.0) < 0.5 ? -1.0 : 1.0);
        float2 p = q - float2(at, Path(at));
        float2 e = float2(cos(turn), sin(turn));
        float t = dot(p, e), len = 34.0 + 46.0 * Hash1(c + 51.0);
        float off = p.y * e.x - p.x * e.y + Zig(t, 13.0, c * 7.0) * 9.0;
        float w = 4.6 * open * saturate(1.0 - t / len);
        best = min(best, max(abs(off) - w, max(-t, t - len)));
    }
    return best;
}

float4 RiftPS(VSOut i) : COLOR0
{
    clip(0.5 - Ground(i.World).a);
    float2 q = Along(i.World);
    float age = (Head - q.x) / Pace;
    clip(age);
    float ending = smoothstep(Extent + 4.0, Extent - 46.0, q.x) * smoothstep(-6.0, 22.0, q.x);
    float close = 1.0 - smoothstep(1.85, 2.60, age + 0.45 * Hash1(floor(q.x / 31.0) + 91.0));
    float open = smoothstep(0.0, 0.030, age) * close * ending;
    clip(open - 0.004);
    float3 n = Noise(float3(q * 0.0105, Seed * 9.0));
    float3 grit = Noise(float3(q * 0.041, Seed * 5.0 + 0.3));

    float away;
    float gap = Crack(q + n.xy * 5.0, open, away);
    float2 side = float2(-Front.y, Front.x) * (away < 0.0 ? -1.0 : 1.0);

    // 틈 둘레의 판은 조각나 제각각 기울고, 틈 쪽 끝이 들린다.
    float2 cell = q / 30.0, key = floor(cell);
    float da = 64.0, db = 64.0;
    float3 rnd = 0.0;
    float2 a = 0.0, b = 0.0;
    [loop] for (int y = -1; y <= 1; ++y)
    {
        [unroll] for (int x = -1; x <= 1; ++x)
        {
            float2 o = float2(x, y);
            float3 h = Hash3(key + o);
            float2 d = o + 0.08 + h.xy * 0.84 - (cell - key);
            float m = dot(d, d), first = step(m, da), second = (1.0 - first) * step(m, db);
            b = lerp(lerp(b, d, second), a, first);
            db = lerp(lerp(db, m, second), da, first);
            a = lerp(a, d, first);
            da = lerp(da, m, first);
            rnd = lerp(rnd, h, first);
        }
    }
    float seam = (db - da) * 0.5 / max(length(b - a), 0.05) * 30.0;
    float near = open * (1.0 - smoothstep(5.0, 40.0 + 26.0 * rnd.z, gap + n.r * 30.0));
    float jolt = 1.0 + 0.9 * exp(-age * 10.0) * cos(age * 26.0);
    float2 tilt = ((rnd.xy - 0.5) * 0.34 - side * 0.20 * exp(-max(gap, 0.0) / 15.0)) * near * jolt;
    float relief = 1.0 + clamp(dot(tilt, float2(3.4, 2.8)), -0.46, 0.50);
    float thin = near * (1.0 - smoothstep(0.7, 2.6, seam - 1.3 * near * rnd.x));

    float2 from = i.World - side * float2(1.0, 0.5) * near * (1.5 + 3.5 * rnd.x);
    from = lerp(from, i.World, step(0.5, Ground(from).a));
    float3 here = tex2Dlod(SceneSampler, float4((i.World - Camera) / ViewSize, 0, 0)).rgb;
    float3 slab = tex2Dlod(SceneSampler, float4((from - Camera) / ViewSize, 0, 0)).rgb;
    float value = dot(slab, float3(0.30, 0.55, 0.15));
    float crushed = near * saturate(1.0 - gap / 15.0) * saturate(0.45 + 2.2 * grit.g);
    slab = lerp(slab, (value * 1.10 + 0.020) * float3(1.03, 1.0, 0.95), 0.6 * crushed) * relief * lerp(1.0, 0.36, thin);

    // 막 갈라진 자리만 밝고 머리가 지나가면 틈 속부터 식는다.
    float mottle = saturate(0.52 + 1.5 * grit.b + 1.1 * n.b);
    float heat = smoothstep(0.0, 0.02, age) * (0.80 * exp(-age * 1.7) + 0.45 * exp(-age * 11.0)) * close * ending;
    slab += float3(0.66, 0.062, 0.040) * heat * mottle * (0.42 * exp(-max(gap, 0.0) / 4.5) + 0.05 * exp(-max(gap, 0.0) / 20.0));

    // 틈의 먼 쪽 벽만 보인다. 화면 위쪽 가장자리에서 내려온 만큼이 깊이다.
    float facing = max(abs(Front.x), 0.16);
    float drop = max(-gap, 0.0), under = away * (Front.x < 0.0 ? -1.0 : 1.0) < 0.0 ? drop / facing : 40.0;
    float wall = 1.0 - smoothstep(3.0, 11.0, under);
    float3 rock = lerp(here * 0.42, float3(0.060, 0.050, 0.045), 0.4) * (0.7 + 0.8 * saturate(0.5 + 1.6 * grit.r));
    // 바닥에 깔린 불씨는 덩어리째 식어 검은 자리가 먼저 드러난다.
    float ember = saturate(heat * 1.25 + 1.5 * n.b + 1.1 * grit.b - 0.38);
    float3 deep = lerp(here * 0.20 + 0.003, Royal(saturate(0.16 + 0.72 * ember)), smoothstep(0.04, 0.42, ember));
    rock = lerp(rock, Royal(saturate(0.12 + 0.52 * heat)), 0.8 * saturate(heat * 1.6) * smoothstep(1.0, 9.0, under));
    float3 pit = lerp(deep, rock, wall);

    float inside = 1.0 - smoothstep(-1.2, 0.6, gap);
    float alpha = max(saturate(near * 1.6), inside);
    return float4(lerp(slab, pit, inside) * alpha, alpha);
}

// 머리가 지나간 자리에서 솟는 돌먼지와 틈에서 새는 빛. 낮은 층을 위에서 아래로 쌓는다.
float4 PlumePS(VSOut i) : COLOR0
{
    float4 sum = 0.0;
    float cover = Cover(i.World, i.World.y + 16.0);
    clip(cover - 0.5);
    [unroll] for (int k = 0; k < 6; ++k)
    {
        float h = 1.0 - (k + 0.5) / 6.0;
        float2 q = Along(i.World + float2(0.0, h * 46.0));
        float age = (Head - q.x) / Pace;
        float live = step(0.0, age) * smoothstep(Extent + 30.0, Extent - 10.0, q.x) * smoothstep(-24.0, 10.0, q.x);
        float t = saturate(age / 0.95), grow = 1.0 - exp(-5.5 * t);
        float top = 0.16 + 0.84 * grow;
        float3 n = Noise(float3(q.x * 0.0085, q.y * 0.0085 + i.World.y * 0.004, h * 0.55 - age * 0.42 + Seed * 7.0));
        float3 fine = Noise(float3(q.x * 0.0230 + n.r * 0.3, q.y * 0.0200 + i.World.y * 0.010, h * 1.1 - age * 0.80 + Seed * 3.0));
        float d = abs(q.y - Path(q.x) * 0.7) - 74.0 * n.g - 34.0 * fine.g;
        float spread = 9.0 + 48.0 * grow;
        float band = 1.0 - smoothstep(0.30, 1.0, d / spread + 0.55 * h / top);
        float body = band * (1.0 - smoothstep(0.50, 1.0, h / top + 0.8 * n.b)) * live;
        float dust = saturate(body * (0.66 + 2.6 * n.r + 2.3 * fine.r)) * 0.74 * smoothstep(0.0, 0.05, age) * pow(1.0 - t, 1.25);
        float3 c = lerp(float3(0.175, 0.150, 0.134), float3(0.72, 0.640, 0.560), saturate(0.32 + 1.4 * n.b + 1.5 * fine.b + 0.45 * h / top));
        c += float3(0.62, 0.080, 0.048) * exp(-age * 9.0) * (1.0 - 0.8 * h);
        // 머리에서 터져 나오는 불빛
        float jet = exp(-pow(max(abs(q.y - Path(q.x) - 26.0 * fine.b * h) - 1.0, 0.0) / (8.0 - 5.0 * h), 2.0)) * live * exp(-age * 16.0) * smoothstep(0.0, 0.012, age)
                  * saturate(0.80 - h * 1.35 + 3.4 * fine.r + 1.6 * n.r);
        sum += (1.0 - sum.a) * float4(c * dust + Royal(saturate(0.30 + 0.62 * jet)) * jet * 0.62, saturate(dust + 0.35 * jet));
    }
    return sum * Fade;
}

technique Slash { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL SlashPS(); } };
technique SlashBend { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL SlashBendPS(); } };
technique Cast { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL CastPS(); } };
technique Rift { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL RiftPS(); } };
technique Plume { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL PlumePS(); } };

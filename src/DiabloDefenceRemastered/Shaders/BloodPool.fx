// 바닥 핏웅덩이 (2026-11-15 사용자 결정 "기존의 피타일은 제거하고 핏웅덩이 몇군데" — 설계서 7.3 0층 바닥 바로 뒤).
// 웅덩이마다 바닥 위 사각형 하나(가로 2r × 세로 r — 아이소 바닥 타원). 텍스처 없이 픽셀마다:
//  ① 모양 = 타원 거리 + fbm 노이즈 흔들림 → 부드러운 가장자리, 둘레에 작은 핏방울(노이즈 문턱)
//  ② 색 = 가운데로 갈수록 짙은 검붉음, 가장자리는 조금 밝게(얇게 고인 피), 위 왼쪽에 젖은 번들거림
// 이 그림은 빛·안개 곱하기(6층) 앞이라 어둠 속에서는 거의 안 보이고 주인공 빛이 닿을 때 드러난다.
// 정점 색: R = 모양 씨앗(0..1), A = 진하기. 출력은 SpriteBatch AlphaBlend 에 맞게 미리 곱한 알파.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
// 밟기 물결(2026-11-15 "물웅덩이 밟는 효과") — 웅덩이마다 최근 4개: (자리 x, 자리 y(-1..1), 생긴 때(초), 안 씀). 아직 없는 칸은 생긴 때가 아주 과거
float Time;
float4 Ripples[4];
#define RIPPLE_LIFE 1.2
#define RIPPLE_SPEED 0.85

texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state { Texture = <SpriteTexture>; };

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Tex : TEXCOORD0;
};

// 실시간 3D 방(2026-11-24 "피웅덩이가 벽에 있음"): 방 메시가 깊이를 썼으면 바닥 위 점의 깊이(발 y = 그 점의 y — SpriteNoShadow.fx 와 같은 D·같은 범위)를 넣어
// 앞에 선 벽·기둥·부스러기에 가리게 한다. 바닥과 겹쳐 깜빡이지 않게 아주 조금 앞으로(DecalBias).
float Depth3D;
float IsoH16;
float IsoN;
#define DECAL_BIAS 0.05

VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 tex : TEXCOORD0)
{
    VSOut o;
    float4 p = position;
    if (Depth3D > 0.5)
    {
        float dmin = -0.6123724 * (2.0 * IsoN + 2.0) - 3.0;
        float dinv = 1.0 / (0.6123724 * 2.0 + 1.0 - dmin);
        float d = -0.6123724 * (position.y - IsoH16) / 16.0 - DECAL_BIAS;
        p.z = saturate((d - dmin) * dinv);
    }
    o.Position = mul(p, MatrixTransform);
    o.Color = color;
    o.Tex = tex;
    return o;
}

float Hash(float2 p)
{
    return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
}

float Noise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = Hash(i);
    float b = Hash(i + float2(1.0, 0.0));
    float c = Hash(i + float2(0.0, 1.0));
    float d = Hash(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

float Fbm(float2 p)
{
    float v = 0.0;
    float a = 0.5;
    for (int k = 0; k < 4; k++)
    {
        v += a * Noise(p);
        p = p * 2.03 + float2(17.0, 9.0);
        a *= 0.5;
    }
    return v;
}

float4 MainPS(VSOut input) : COLOR0
{
    float seed = input.Color.r * 97.0;
    float2 p = input.Tex * 2.0 - 1.0;                      // 사각형 안 -1..1 = 바닥 타원

    // ③ 밟기 물결: 밟은 자리에서 퍼지는 고리 둘(앞 고리 + 뒤따르는 약한 고리) — 고리에서 표면을 밀고(굴절) 번들거림을 더한다
    float ring = 0.0;
    float2 push = float2(0.0, 0.0);
    float splash = 0.0;
    for (int k = 0; k < 4; k++)
    {
        float age = Time - Ripples[k].z;
        if (age >= 0.0 && age < RIPPLE_LIFE)
        {
            float2 v = p - Ripples[k].xy;
            float dist = length(v);
            float life = 1.0 - age / RIPPLE_LIFE;
            float r1 = age * RIPPLE_SPEED;
            float w = 0.035 + age * 0.05;
            float g1 = exp(-((dist - r1) * (dist - r1)) / (w * w));
            float r2 = max(0.0, r1 - 0.16);
            float g2 = exp(-((dist - r2) * (dist - r2)) / (w * w)) * 0.5;
            float g = (g1 + g2) * life * life;
            ring += g;
            push += (dist > 0.0001 ? v / dist : float2(0.0, 0.0)) * g * 0.06;
            splash += (1.0 - smoothstep(0.0, 0.12, dist)) * saturate(1.0 - age / 0.18);   // 밟은 순간 발밑이 짙게 눌림
        }
    }
    p -= push;

    float n = Fbm(p * 2.3 + float2(seed * 1.7, seed * 3.9));
    float d = length(p) + (n - 0.5) * 0.75;                 // 흔들린 거리

    float body = 1.0 - smoothstep(0.50, 0.62, d);
    float dn = Noise(p * 9.0 + float2(seed * 5.3, seed * 2.1));
    float drops = step(0.82, dn) * (1.0 - smoothstep(0.80, 0.95, length(p))) * (1.0 - body);
    float a = max(body, drops * 0.8);
    clip(a - 0.002);

    float depth = saturate(1.0 - d / 0.62);
    float3 col = lerp(float3(0.36, 0.035, 0.03), float3(0.17, 0.008, 0.008), depth);
    float rim = smoothstep(0.36, 0.56, d) * (1.0 - smoothstep(0.56, 0.62, d));
    col += float3(0.10, 0.015, 0.012) * rim;                // 얇게 고인 가장자리
    float hl = 1.0 - smoothstep(0.0, 0.32, length(p - float2(-0.22, -0.30)) + (n - 0.5) * 0.25);
    col += float3(0.20, 0.07, 0.06) * hl * body;            // 젖은 번들거림
    col += float3(0.30, 0.10, 0.09) * saturate(ring) * body; // 물결 고리 번들거림
    col *= 1.0 - 0.45 * saturate(splash) * body;

    a *= input.Color.a;
    return float4(col * a, a);
}

// 핏자국 발자국(2026-11-15 "밟으면 발자국") — 바닥 위 사각형(가로 2a × 세로 a)이 바닥 공간에서는 정사각형 -1..1.
// 정점 색: R = 모양 씨앗, G = 걷는 방향(바닥 공간 각도 / 2π), A = 진하기. 발바닥 타원 + 뒤꿈치, 노이즈로 번지고 군데군데 빈 자국.
float4 FootPS(VSOut input) : COLOR0
{
    float seed = input.Color.r * 97.0;
    float ang = input.Color.g * 6.2831853;
    float2 p = input.Tex * 2.0 - 1.0;
    float c = cos(ang);
    float s = sin(ang);
    float2 q = float2(p.x * c + p.y * s, -p.x * s + p.y * c);     // x = 걷는 쪽
    float sole = length((q - float2(0.2, 0.0)) / float2(0.48, 0.4));
    float heel = length((q - float2(-0.5, 0.0)) / float2(0.28, 0.3));
    float n = Noise(p * 6.0 + float2(seed, seed * 1.3));
    float shape = min(sole, heel) + (n - 0.5) * 0.4;
    float a = (1.0 - smoothstep(0.78, 1.0, shape)) * (0.72 + 0.28 * Noise(p * 11.0 + float2(seed * 3.1, seed)));
    a *= input.Color.a;
    clip(a - 0.002);
    float3 col = float3(0.40, 0.04, 0.03);
    return float4(col * a, a);
}

// 그을음(2026-11-29 사용자 "파이어볼 맞은 바닥에 탄 자국"): 바닥 위 사각형(가로 2r × 세로 r)이 바닥 공간 원 -1..1.
// 가운데는 짙은 검댕, 바깥으로 갈수록 흩어지는 방사 줄무늬(폭발이 뿜은 자국)와 군데군데 덜 탄 자리, 가장자리는 갈색으로 옅게 번짐.
// 정점 색: R = 모양 씨앗, A = 진하기(수명 끝에 옅어짐). 빛 곱하기 앞이라 바닥을 어둡게만 한다.
float4 ScorchPS(VSOut input) : COLOR0
{
    float seed = input.Color.r * 97.0;
    float2 p = input.Tex * 2.0 - 1.0;
    float r = length(p);
    float ang = atan2(p.y, p.x);
    float n = Fbm(p * 2.6 + float2(seed * 1.3, seed * 2.7));
    float rays = Noise(float2(ang * 5.0 + seed, seed * 0.7)) * 0.65 + Noise(float2(ang * 13.0 - seed, seed)) * 0.35;
    float reach = 0.55 + 0.45 * rays;                              // 줄무늬마다 뻗은 거리
    float d = r / reach + (n - 0.5) * 0.45;
    float a = 1.0 - smoothstep(0.35, 1.0, d);
    a *= 0.55 + 0.45 * smoothstep(0.25, 0.65, Fbm(p * 5.0 + float2(seed * 3.1, seed)));   // 덜 탄 자리
    a *= 0.9;
    clip(a - 0.002);
    float core = 1.0 - smoothstep(0.0, 0.6, d);
    float3 col = lerp(float3(0.10, 0.07, 0.045), float3(0.02, 0.016, 0.014), core);   // 가장자리 갈색 → 가운데 검댕
    a *= input.Color.a;
    return float4(col * a, a);
}

// 피 튄 자국(2026-11-29 사용자 "큰 타격 자리에 피가 남음"): 작은 웅덩이 덩이 + 둘레로 튄 방울(바깥으로 갈수록 작고 드묾).
// 웅덩이(MainPS)와 같은 검붉은 색, 물결·번들거림 없이 마른 자국.
float4 SplatPS(VSOut input) : COLOR0
{
    float seed = input.Color.r * 97.0;
    float2 p = input.Tex * 2.0 - 1.0;
    float r = length(p);
    float n = Fbm(p * 3.1 + float2(seed * 2.3, seed * 1.1));
    float blob = 1.0 - smoothstep(0.30, 0.42, r + (n - 0.5) * 0.5);
    float dn = Noise(p * 11.0 + float2(seed * 4.1, seed * 1.7));
    float drops = step(0.74 + 0.18 * r, dn) * (1.0 - smoothstep(0.75, 1.0, r));
    float a = max(blob, drops) * 0.9;
    clip(a - 0.002);
    float3 col = lerp(float3(0.30, 0.03, 0.025), float3(0.16, 0.008, 0.008), blob * (1.0 - smoothstep(0.0, 0.4, r)));
    a *= input.Color.a;
    return float4(col * a, a);
}

// 실제 이동 선분 양 끝에서는 변위를 0으로 두어 틱 사이의 그을음이 이어지게 한다.
float4 LightningScarPS(VSOut input) : COLOR0
{
    float2 v = input.Color.rg * 2.0 - 1.0;
    float len = max(length(v), 0.01);
    float2 axis = v / len;
    float2 p = input.Tex * 2.0 - 1.0;
    float x = dot(p, axis), y = dot(p, float2(-axis.y,axis.x));
    float seed = input.Color.b * 57.0;
    float t = saturate(0.5 + 0.5 * x / len);
    float bend = (Noise(float2(t * 4, seed)) - 0.5) * 0.44 * sin(t * 3.14159);
    float d = length(float2(max(0, abs(x)-len), y-bend));
    float fork = (y-bend) * (input.Color.b > 0.5 ? 1.0 : -1.0);
    float branch = abs(x + len*0.1 - fork*0.48) + max(-fork,0) + max(0,fork-0.55);
    d = min(d, branch*1.7);
    float soot = 1.0 - smoothstep(0.0, 0.37, d);
    float a = (soot*0.33 + 0.62*(1.0-smoothstep(0.024,0.10,d))) * input.Color.a;
    return float4(float3(0.046,0.033,0.028)*a, a);
}

float4 FrostPS(VSOut input) : COLOR0
{
    float2 p = input.Tex * 2.0 - 1.0;
    float seed = input.Color.r * 91;
    float cloud = Fbm(p*3.1 + seed);
    float r = length(p);
    float edge = r + (cloud - 0.5)*0.78;
    float cover = (1.0 - smoothstep(0.18,0.78,edge)) * smoothstep(edge-0.12, edge+0.12, input.Color.g);
    // 각 격자 안에 비스듬한 얼음 조각을 놓고 양쪽 면을 다르게 비춘다.
    float2 grid = p * 5.6 + seed;
    float id = Hash(floor(grid));
    float2 q = frac(grid) - 0.5;
    float2 axis = float2(cos(id*6.28),sin(id*6.28));
    float side = dot(q,axis);
    float facet = abs(side)*7.0 + abs(dot(q,float2(-axis.y,axis.x)))*2.4;
    float shard = (1.0-smoothstep(0.64,1.04,facet)) * step(0.52,id) * (1.0-smoothstep(0.40,0.93,r));
    float a = saturate(cover * (0.18 + cloud*0.54) + shard*input.Color.g) * input.Color.a;
    float3 col = lerp(float3(0.37,0.59,0.74), lerp(float3(0.3,0.55,0.76), float3(0.86,0.97,1),step(0,side)),shard);
    return float4(col*a,a);
}

technique LightningScar
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL LightningScarPS();
    }
};

technique Frost
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL FrostPS();
    }
};

technique Scorch
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL ScorchPS();
    }
};

technique Splat
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL SplatPS();
    }
};

technique Footprint
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL FootPS();
    }
};

technique BloodPool
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};

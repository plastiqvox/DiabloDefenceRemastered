// 마지막 출력(월드 그림을 PresentRT 로 옮길 때 — UI 는 이 뒤에 그려 그대로). 차례대로:
// ① 대비 적응형 선명화 뒤 밝기(그래픽 설정): 출력 = 색^Gamma(1 보다 작으면 어두운 쪽이 밝아짐). 검정·흰색은 그대로.
// ② 색 보정(2026-11-30 사용자 "그래픽 좋게 — 추천대로"): 그늘은 차갑게·밝은 곳은 따뜻하게 나눠 곱하고(검정은 검정 그대로), 채도·대비를 조금.
//    횃불 빛이 주황으로 겹쳐도 그늘이 푸르스름해 색이 갈려 보인다.
// ③ 디더링: 8비트 타깃의 어두운 그라데이션 줄무늬(밴딩)를 ±1 단계 삼각 잡음으로 흩뜨린다 — 늘 켬(눈에 띄지 않음).
// ④ 필름 그레인(설정): 프레임마다 바뀌는 고운 밝기 잡음, 중간 밝기에서 가장 세다.
// ⓪ 색수차(2026-11-30 사용자 "타격 화면 효과"): 큰 타격·큰 흔들림 순간 빨강·파랑을 화면 가운데에서 바깥으로 조금 어긋나게 읽는다(가장자리일수록 큼).
// ⑤ 체력 낮음 붉은 비네트(2026-11-30 — 예전 붉은 테두리 대신): 가장자리가 붉고 어둡게 물들며 심장 박동처럼 두 번씩 뛴다(세기는 CPU 가 박동까지 계산해 넘김).
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float Gamma;
// 색 보정: 그늘 곱(밝기 0 쪽), 밝은 곳 곱(밝기 1 쪽), 채도 배율, 대비(0 = 그대로)
float3 ShadowTint;
float3 HighTint;
float Saturation;
float Contrast;
// 잡음: 출력 px 크기(픽셀 자리), 프레임 씨앗, 그레인 세기(0 = 끔)
float2 PixelSize;
float Seed;
float Grain;
// 또렷하게 줄일 때의 월드 그림 크기(px). 0 이면 선형으로 읽는다
float2 Source;
// 색수차(uv — 화면 모서리에서 어긋남 폭)·붉은 비네트 세기(0 = 없음)
float Aberration;
float Vignette;

texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state { Texture = <SpriteTexture>; };

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Tex : TEXCOORD0;
};

VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 tex : TEXCOORD0)
{
    VSOut o;
    o.Position = mul(position, MatrixTransform);
    o.Color = color;
    o.Tex = tex;
    return o;
}

// 0..1 해시(px 정수 자리 + 씨앗)
float Hash(float2 p)
{
    p = frac(p * float2(0.1031, 0.1030));
    p += dot(p, p.yx + 33.33);
    return frac((p.x + p.y) * p.x);
}

static const float3 W = float3(0.2126, 0.7152, 0.0722);

// CAS의 십자 표본을 휘도에 적용한다. 출력 1px 간격으로 읽고 어두운 노이즈와 큰 명암 단차는 건드리지 않는다.
float3 Sharpen(float2 uv, float3 center)
{
    float2 px = 1.0 / PixelSize;
    float l = dot(tex2D(SpriteSampler, uv - float2(px.x, 0)).rgb, W);
    float r = dot(tex2D(SpriteSampler, uv + float2(px.x, 0)).rgb, W);
    float u = dot(tex2D(SpriteSampler, uv - float2(0, px.y)).rgb, W);
    float d = dot(tex2D(SpriteSampler, uv + float2(0, px.y)).rgb, W);
    float y = dot(center, W);
    float lo = min(y, min(min(l, r), min(u, d)));
    float hi = max(y, max(max(l, r), max(u, d)));
    float amp = sqrt(saturate(min(lo, 1.0 - hi) / max(hi, 0.001)));
    float weight = -0.115 * amp * smoothstep(0.035, 0.18, y) * (1.0 - smoothstep(0.18, 0.46, hi - lo));
    float detail = (l + r + u + d - 4.0 * y) * weight / (1.0 + 4.0 * weight);
    return center * (1.0 + clamp(detail, -0.035, 0.035) / max(y, 0.08));
}

// Catmull-Rom 을 선형 표본 다섯 번으로 읽는다(네 모서리는 무게가 작아 뺀다).
// 3배 화면(2880×1620)을 2560×1440 으로 줄이면 선형은 8px 마다 한 번씩 결이 무뎌진다.
float3 Cubic(float2 uv)
{
    float2 at = uv * Source;
    float2 mid = floor(at - 0.5) + 0.5;
    float2 f = at - mid;
    float2 w0 = f * (-0.5 + f * (1.0 - 0.5 * f));
    float2 w1 = 1.0 + f * f * (-2.5 + 1.5 * f);
    float2 w2 = f * (0.5 + f * (2.0 - 1.5 * f));
    float2 w3 = f * f * (-0.5 + 0.5 * f);
    float2 w12 = w1 + w2;
    float2 a = (mid - 1.0) / Source, b = (mid + w2 / w12) / Source, c = (mid + 2.0) / Source;
    float4 sum = float4(tex2D(SpriteSampler, b).rgb, 1.0) * (w12.x * w12.y);
    sum += float4(tex2D(SpriteSampler, float2(b.x, a.y)).rgb, 1.0) * (w12.x * w0.y);
    sum += float4(tex2D(SpriteSampler, float2(a.x, b.y)).rgb, 1.0) * (w0.x * w12.y);
    sum += float4(tex2D(SpriteSampler, float2(c.x, b.y)).rgb, 1.0) * (w3.x * w12.y);
    sum += float4(tex2D(SpriteSampler, float2(b.x, c.y)).rgb, 1.0) * (w12.x * w3.y);
    return max(sum.rgb / sum.a, 0.0);
}

float4 MainPS(VSOut input) : COLOR0
{
    float4 c = tex2D(SpriteSampler, input.Tex) * input.Color;
    if (Source.x > 0.0) c.rgb = Cubic(input.Tex) * input.Color.rgb;
    c.rgb = Sharpen(input.Tex, c.rgb);
    float2 radial = input.Tex - 0.5;
    if (Aberration > 0.0)
    {
        float2 shift = radial * Aberration * 2.0;
        c.r = tex2D(SpriteSampler, input.Tex + shift).r * input.Color.r;
        c.b = tex2D(SpriteSampler, input.Tex - shift).b * input.Color.b;
    }
    float3 rgb = pow(max(c.rgb, 0.0), Gamma);

    float lum = dot(rgb, W);
    // 따뜻한 불빛은 암부의 청색 보정에서, 차가운 빛과 흰색은 황금색 보정에서 뺀다.
    float warm = smoothstep(0.015, 0.18, rgb.r - rgb.b);
    float shadow = (1.0 - smoothstep(0.09, 0.52, lum)) * (1.0 - warm);
    float high = smoothstep(0.12, 0.65, lum) * (1.0 - smoothstep(0.78, 1.0, lum)) * warm;
    rgb *= lerp(float3(1.0, 1.0, 1.0), ShadowTint, shadow);
    rgb *= lerp(float3(1.0, 1.0, 1.0), HighTint, high);
    lum = dot(rgb, W);
    rgb = max(lerp(float3(lum, lum, lum), rgb, Saturation), 0.0);
    // 대비는 중간 밝기부터 서서히 올려 그늘 속 계조를 남긴다.
    float3 s = rgb * rgb * (3.0 - 2.0 * rgb);
    rgb = lerp(rgb, s, Contrast * smoothstep(0.055, 0.40, lum));
    // 어두운 돌과 인물의 중간 명암만 살린다. 미탐색 영역의 검정과 밝은 불꽃은 유지한다.
    float peak = max(rgb.r, max(rgb.g, rgb.b));
    rgb *= 1.0 + 0.13 * (1.0 - smoothstep(0.10, 0.56, peak));

    if (Vignette > 0.0)
    {
        // 화면 비율을 맞춘 가운데 거리(모서리 = 1)
        float2 aspect = float2(PixelSize.x / max(PixelSize.y, 1.0), 1.0);
        float d = length(radial * aspect) / length(0.5 * aspect);
        float edge = smoothstep(0.38, 1.05, d) * Vignette;
        rgb = lerp(rgb, rgb * float3(0.55, 0.1, 0.08) + float3(0.16, 0.0, 0.0), saturate(edge));
    }

    float2 px = floor(input.Tex * PixelSize);
    float n1 = Hash(px + Seed * 17.0);
    float n2 = Hash(px.yx + Seed * 31.0 + 7.0);
    rgb += (n1 + n2 - 1.0) / 255.0;
    float g = Hash(px * 1.37 + Seed * 53.0) - 0.5;
    lum = saturate(dot(rgb, W));
    rgb += g * Grain * (0.35 + 2.6 * lum * (1.0 - lum));
    return float4(saturate(rgb), c.a);
}

technique Brightness
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};

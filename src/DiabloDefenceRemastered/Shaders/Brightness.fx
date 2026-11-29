// 마지막 출력(월드 그림을 PresentRT 로 옮길 때 — UI 는 이 뒤에 그려 그대로). 차례대로:
// ① 밝기(2026-11-29 그래픽 설정): 출력 = 색^Gamma(1 보다 작으면 어두운 쪽이 밝아짐). 검정·흰색은 그대로.
// ② 색 보정(2026-11-30 사용자 "그래픽 좋게 — 추천대로"): 그늘은 차갑게·밝은 곳은 따뜻하게 나눠 곱하고(검정은 검정 그대로), 채도·대비를 조금.
//    횃불 빛이 주황으로 겹쳐도 그늘이 푸르스름해 색이 갈려 보인다.
// ③ 디더링: 8비트 타깃의 어두운 그라데이션 줄무늬(밴딩)를 ±1 단계 삼각 잡음으로 흩뜨린다 — 늘 켬(눈에 띄지 않음).
// ④ 필름 그레인(설정): 프레임마다 바뀌는 고운 밝기 잡음, 중간 밝기에서 가장 세다.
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

float4 MainPS(VSOut input) : COLOR0
{
    float4 c = tex2D(SpriteSampler, input.Tex) * input.Color;
    float3 rgb = pow(max(c.rgb, 0.0), Gamma);

    const float3 W = float3(0.2126, 0.7152, 0.0722);
    float lum = dot(rgb, W);
    float shadow = 1.0 - smoothstep(0.0, 0.5, lum);
    float high = smoothstep(0.3, 1.0, lum);
    rgb *= lerp(float3(1.0, 1.0, 1.0), ShadowTint, shadow);
    rgb *= lerp(float3(1.0, 1.0, 1.0), HighTint, high);
    lum = dot(rgb, W);
    rgb = max(lerp(float3(lum, lum, lum), rgb, Saturation), 0.0);
    // 대비: 가운데(0.5)를 두고 S 곡선 — 아주 어두운 쪽은 거의 그대로(검정이 뭉개지지 않게 x² 무게)
    float3 s = rgb * rgb * (3.0 - 2.0 * rgb);
    rgb = lerp(rgb, s, Contrast * saturate(rgb * 4.0));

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

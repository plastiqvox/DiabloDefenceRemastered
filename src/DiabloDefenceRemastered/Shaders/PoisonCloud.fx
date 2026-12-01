// 독가스의 3D 밀도를 시선 방향으로 적분한다. 입자 높이·벽 가림은 방 메시 깊이를 읽는다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif
float4x4 MatrixTransform;
float Emission, Depth3D, IsoN, IsoH16, FlowAge, Spore;
float3 NoiseOffset;
texture3D NoiseVolume;
sampler3D NoiseSampler : register(s1) = sampler_state
{
    Texture = <NoiseVolume>;
    MinFilter = Linear; MagFilter = Linear;
    AddressU = Wrap; AddressV = Wrap; AddressW = Wrap;
};
struct VSOut { float4 Position : SV_POSITION; float4 Color : COLOR0; float2 Tex : TEXCOORD0; };
VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 uv : TEXCOORD0)
{
    VSOut o;
    if (Depth3D > 0.5)
    {
        float ground = position.z * 4096.0;
        float height = (ground - position.y) / 39.1918;
        float dmin = -0.6123724 * (2.0 * IsoN + 2.0) - 3.0;
        float dinv = 1.0 / (0.6123724 * 2.0 + 1.0 - dmin);
        float d = -0.6123724 * (ground - IsoH16) / 16.0 - 0.5 * height;
        d = min(d, -0.6123724 * (position.y - IsoH16) / 16.0 - 0.02);
        position.z = saturate((d - dmin) * dinv);
    }
    o.Position = mul(position, MatrixTransform); o.Color = color; o.Tex = uv; return o;
}
float4 MainPS(VSOut i) : COLOR0
{
    float2 uv = i.Tex * 2 - 1;
    clip(1 - dot(uv,uv));
    if (Spore > 0.5)
    {
        float r2 = dot(uv,uv);
        float halo = saturate(1 - r2);
        return float4(i.Color.rgb * (exp(-r2 * 18) * 0.75 + halo * halo * 0.16),0);
    }
    float opacity = 0;
    float3 body = 0, glow = 0;
    float3 flow = float3(0.045, -0.13, 0.065) * FlowAge;
    [unroll] for (int step = 0; step < 12; step++)
    {
        float3 p = float3(uv, -1 + (step + 0.5) / 6.0);
        float shell = saturate((1 - dot(p,p)) * 1.5);
        float3 noise = tex3D(NoiseSampler,p * 0.44 + NoiseOffset + flow).rgb;
        float density = shell * smoothstep(0.40,0.77,dot(noise,float3(0.65,0.25,0.10)));
        float a = 1 - exp(-density * 0.17);
        float weight = (1-opacity) * a;
        float light = saturate(0.6 - p.y * 0.3 + noise.g * 0.2);
        body += weight * lerp(float3(0.04,0.10,0.016),float3(0.24,0.48,0.10),light);
        glow += weight * lerp(float3(0.05,0.28,0.016),float3(0.19,0.65,0.07),noise.r);
        opacity += weight;
    }
    // 빛나는 내부와 어두운 가장자리를 분리하고, 녹색을 유지해 흰 불덩이로 뭉치지 않게 한다.
    if (Emission > 0.5)
        return float4(glow * i.Color.a * 0.30,0);
    return float4(body * i.Color.a,opacity * i.Color.a);
}
technique PoisonCloud { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL MainPS(); } };

// 파이어 볼트 전용 입체 불길. 주인공과 벽의 가림 판정은 EnemyMagic과 같다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float Occlude;
float2 Camera, ViewSize;
float4 Flame; // 경과 시간, 위상, 이동 거리, 진행 각도
float FlameScale;
texture3D NoiseVolume;
sampler3D NoiseSampler : register(s1) = sampler_state
{
    Texture = <NoiseVolume>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Wrap; AddressV = Wrap; AddressW = Wrap;
};
texture GroundTexture;
sampler2D GroundSampler : register(s2) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 UV : TEXCOORD0;
    float3 World : TEXCOORD1;
};
VSOut MainVS(float4 p : POSITION0, float4 color : COLOR0, float2 uv : TEXCOORD0)
{
    VSOut o;
    o.World = float3(p.xy, p.z * 4096.0);
    o.Position = mul(float4(p.xy, 0, 1), MatrixTransform);
    o.Color = color;
    o.UV = uv;
    return o;
}
float Ground(float2 world)
{
    if (Occlude < 0.5) return -100000;
    float4 g = tex2Dlod(GroundSampler, float4((world - Camera) / ViewSize, 0, 0));
    return g.a < 0.5 ? -100000 : (g.r * 65280 + g.g * 255) / 16 - 512 + Camera.y;
}
float3 Noise(float3 p) { return tex3Dlod(NoiseSampler, float4(p,0)).rgb; }

// 검붉은 바깥 불과 황금색 심지를 함께 합성한다. 밝은 중심부만 블룸에 닿는다.
float4 Burn(float energy, float coverage)
{
    float heat = saturate(energy);
    float3 color = lerp(float3(0.58,0.19,0.062), float3(1.12,0.49,0.115), smoothstep(0.02,0.48,heat));
    color = lerp(color, float3(1.58,1.24,0.83), smoothstep(0.39,0.99,heat));
    float alpha = smoothstep(0.025,0.55,energy) * coverage;
    return float4(color * alpha, alpha);
}

float4 BoltPS(VSOut i) : COLOR0
{
    float2 p = (i.UV - float2(0.84,0.5)) * float2(112,40);
    float t = Flame.x, seed = Flame.y;
    float back = max(0,-p.x);
    float u = saturate(back / 92.0);
    // 꼬리도 그 지점의 바닥 깊이로 가린다. 뒤쪽으로 발사해도 손을 지나 뻗지 않는다.
    clip(i.World.z + p.x * FlameScale * sin(Flame.w) + 2 - Ground(i.World.xy));
    float extent = 1.0 - smoothstep(max(0,Flame.z-23.0), Flame.z + 1.0, back);
    float tip = 1.0 - smoothstep(-2.0, 10.0, p.x);
    float fade = (1.0 - smoothstep(0.44, 1.0, u)) * extent * tip;
    clip(fade - 0.001);
    float3 q = float3(p.x * 0.016 + 3.2*t, p.y * 0.046, seed*5.0 + t*0.8);
    float3 curl = Noise(q*0.59) - 0.5;
    float3 fine = Noise(q*1.47 + curl*0.23) - 0.5;
    float y = p.y + (curl.g*0.9+fine.g*0.45) * (1.5 + 14.0*u) + 4.0*u*u*cos(Flame.w);
    float width = (4.2 + 0.55*sin(u*6.0) - 2.4*u) * (0.35 + 0.65*tip);
    float energy = 0;
    // 시선을 따라 불길의 단면을 누적한다. 안쪽은 이어지고, 바깥쪽은 기류를 따라 가는 갈래로 찢어진다.
    [unroll] for (int j=0; j<5; j++)
    {
        float z = (j - 2) * 0.43;
        float3 v = q + float3(0,0,z*0.084) + curl * 0.29;
        float3 n = Noise(v);
        float detail = Noise(v * 1.74 + float3(t*0.74,0,0)).b;
        float warp = (n.r-0.5) * (2.4 + u*8.0) + (n.b-0.5) * (1.4 + 4.5*u);
        float d = length(float2((y+warp)/width,z));
        float fuel = 0.95 - d + (n.b-0.5)*1.2 + (detail-0.5)*0.82;
        energy += saturate(fuel * 1.6 - 0.42*u) * 0.265;
    }
    // 길쭉한 발광 심지와 두 갈래로 뜯기는 얇은 불혀.
    float center = exp2(-abs(y)*0.54 - back*0.057);
    float split = abs(abs(y + fine.r*u*9) - width*(1.0+curl.b));
    float tongue = saturate(1.0-split*0.71) * smoothstep(-0.17,0.22,fine.b);
    energy = (energy*(0.94-0.49*u) + center*0.96 + tongue*0.54 + fine.b*(0.38+0.38*u)*saturate(1.0-abs(y)*0.09)) * fade;
    // 속도에 실려 떨어져 나가는 짧고 가느다란 불티.
    [unroll] for (int k=0; k<7; k++)
    {
        float life = frac(seed + k*0.618 + t*(3.8+0.21*k));
        float2 offset = float2(-life*(44+8*k), sin(seed*12+k*7.6)*sqrt(life)*13);
        float2 d = (p-offset) / float2(2.6,0.66);
        energy += saturate(1.0-dot(d,d)) * (1.0-life*life)*fade;
    }
    return Burn(energy, 1.0);
}

float4 HitPS(VSOut i) : COLOR0
{
    clip(i.World.z + 2 - Ground(i.World.xy));
    float2 p = (i.UV - float2(0.40,0.50)) * float2(74,64);
    float u = saturate(Flame.x / 0.23);
    float front = 1.0 - exp2(-u*6);
    p += float2(sin(Flame.w),cos(Flame.w)) * (u*u*11.0);
    float3 q = float3(p.x*0.026-u*0.4, p.y*0.042, Flame.y*5.0+u*0.15);
    float3 curl = Noise(q)-0.5;
    float2 a = p + (5.0+u*9.0)*curl.rg;
    // 충돌 방향으로 벌어진 불길. 고리 없이 맞은 지점에서 끝으로 타들어간다.
    float along = a.x - front*5.0;
    float reach = 1.0 - saturate(abs(along) / (7.0 + front*(along>0 ? 22.0 : 14.0)));
    float side = abs(a.y) - max(0.0,along)*0.42;
    float branches = 1.0-saturate(abs(side)/(3.6+front*5.5));
    float fuel = reach * branches + (Noise(q*1.8 + curl*0.16).b-0.5)*0.95;
    float core = exp2(-0.11*abs(p.x)-0.40*abs(p.y))*(1.0-u);
    float heat = (saturate(fuel-0.25*u)*reach + core*0.95) * (1.0-u) * 1.44;
    return Burn(heat, 1.0-smoothstep(0.65,1.0,u));
}

float4 SparkPS(VSOut i) : COLOR0
{
    clip(i.World.z + 2 - Ground(i.World.xy));
    float heat = i.Color.a;
    float edge = abs(2*i.UV.y-1);
    float streak = saturate(1.0-edge*edge) * i.UV.x * (1-smoothstep(0.8,1.0,i.UV.x));
    return Burn(0.26 + heat*0.74, heat*streak);
}

technique Bolt
{
    pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL BoltPS(); }
}
technique Hit
{
    pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL HitPS(); }
}
technique Spark
{
    pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL SparkPS(); }
}

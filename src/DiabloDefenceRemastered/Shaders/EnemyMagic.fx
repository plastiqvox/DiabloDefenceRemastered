// 적의 탄과 오라. 정점 깊이에 발 위치를 싣고 방의 가림 버퍼와 비교한다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float Time, Occlude;
float2 Camera, ViewSize;
float3 VeilShape;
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
float DotMask(float2 p) { return saturate(1.0 - dot(p,p)); }

// 화살촉이 원점. 연기는 궤적을 따라가다 위로 흩어진다.
float4 ArrowPS(VSOut i) : COLOR0
{
    clip(i.World.z + 2 - Ground(i.World.xy));
    float2 p = (i.UV - float2(0.8,0.5)) * float2(88,36);
    float2 dir = i.Color.rg * 2 - 1;
    float seed = i.Color.b * 19;
    float tail = saturate(-p.x / 68);
    float fade = 1 - smoothstep(i.Color.a * 0.85, i.Color.a * 0.85 + 0.15, tail);
    float2 q = p + float2(dir.y,dir.x) * (12 * tail * tail);
    float3 n = Noise(float3(q.x * 0.013 + Time * 1.56, q.y * 0.023 + seed, Time * 0.54));
    float y = q.y + (n.g - 0.5) * (5 + 18 * tail);
    float smoke = saturate(0.18 + n.r + 0.85 * n.b - abs(y) / (3 + tail * 9));
    smoke *= smoothstep(0.14,0.38,tail) * (1-tail) * fade * 0.86 * (1-smoothstep(12,17,abs(p.y)));
    float3 rgb = float3(0.13,0.108,0.093) * smoke;
    float a = smoke;
    float shaft = (1-smoothstep(0.65,1.35,abs(p.y))) * smoothstep(-38,-35,p.x) * (1-step(0,p.x));
    float fin = saturate(1.5-abs(abs(p.y)+0.34*(p.x+28))) * smoothstep(-39,-36,p.x) * (1-step(-28,p.x));
    rgb = lerp(rgb, lerp(float3(0.14,0.055,0.022),float3(0.78,0.39,0.095),saturate(0.6-p.y)),max(shaft,fin));
    a = max(a,max(shaft,fin));
    float jet = saturate(1-length(float2((p.x+7)*0.055,y*0.24)) + (n.b-0.5)*1.12);
    float head = saturate(1.3-abs(p.y)*0.38-abs(p.x)*0.12);
    float hot = saturate(jet + head*0.95);
    float glow = DotMask(p / 13);
    float3 burn = lerp(float3(0.98,0.29,0.027),float3(1.08,0.96,0.61),hot*hot);
    rgb = lerp(rgb,burn,hot) + float3(0.46,0.18,0.015) * glow*glow*(1-hot);
    a = max(a,hot);
    // 불티가 탄마다 다른 순간에 떨어져 나간다.
    [unroll] for (int k = 0; k < 5; k++)
    {
        float t = frac(seed + k*0.374 + Time*(3.2+0.18*k));
        float2 offset = float2(-t*(33+7*k), sin(seed*7+k*17)*t*12);
        float spark = DotMask((q-offset)/float2(1.75,0.86))*(1-t*t)*fade;
        rgb += float3(1.35,0.65,0.12)*spark;
        a = max(a,spark);
    }
    return float4(rgb,a);
}

// 구면의 법선과 회전하는 3차원 잡음으로 어두운 중심을 감싸는 얇은 붉은 막을 만든다.
float4 SoulPS(VSOut i) : COLOR0
{
    clip(i.World.z + 2 - Ground(i.World.xy));
    float2 p = (i.UV - float2(0.75,0.5)) * float2(8,4);
    float r = length(p);
    float z = sqrt(saturate(1-dot(p,p)));
    float seed = i.Color.b * 13;
    float angle = Time * 3.7 + seed + 1.4*z;
    float2 axis = float2(cos(angle),sin(angle));
    float2 turn = float2(dot(p,axis),dot(p,float2(-axis.y,axis.x)));
    float3 n = Noise(float3(turn*0.24, z*0.29-Time*0.53) + seed);
    float d = r + (n.g-0.5)*0.13;
    float shell = 1-smoothstep(0.90,1.08,d);
    float rim = (1-smoothstep(0.018,0.23,abs(d-0.80)))*(0.45+0.85*n.g);
    float vein = (1-smoothstep(0.015,0.09,abs(n.r+0.32*n.b-0.72))) * (0.18+0.7*r);
    float shine = DotMask((turn-float2(-0.48,0.31))/float2(0.22,0.14));
    float3 orb = float3(0.09,0.016,0.039) + float3(0.54,0.049,0.046)*(vein+rim);
    orb += float3(0.95,0.69,0.51)*(shine+rim*rim*(0.15+0.54*n.b));
    float behind = saturate(-p.x/5.8);
    float3 flow = Noise(float3(p.x*0.13+Time*1.2, p.y*0.27, seed+Time*0.36));
    float curl = p.y + (flow.g-0.5)*1.16;
    float w = 0.56*sin(p.x*1.95+Time*6+seed+flow.r*2)*(1-behind);
    float thread = 1-smoothstep(0.02,0.22,min(abs(curl-w),abs(curl+w*0.66+flow.b*0.34)));
    float mist = saturate(1.18-abs(curl)*1.05+flow.b-0.54);
    float trail = smoothstep(0.0,0.15,behind) * (1-smoothstep(0,0.15+i.Color.a*0.85,behind));
    float halo = 1-smoothstep(0.88,1.94,r);
    float3 tail = float3(0.28,0.019,0.046)*(mist*trail+halo) + float3(0.63,0.104,0.074)*thread*trail;
    return float4(lerp(tail,orb,shell),lerp(0.55*mist*trail,1,shell));
}

float4 ImpactPS(VSOut i) : COLOR0
{
    clip(i.World.z + 2 - Ground(i.World.xy));
    float2 p = i.UV*2-1;
    float t = i.Color.a;
    float fade = 1-t;
    float flash = DotMask(p / (0.18+t*0.6)) * fade;
    float3 rgb = i.Color.rgb * flash * 0.84;
    [unroll] for (int k=0; k<9; k++)
    {
        float a = k*2.4 + 0.52;
        float2 axis = float2(cos(a),sin(a));
        float2 q = float2(dot(p,axis),dot(p,float2(-axis.y,axis.x)));
        float distance = (0.17 + 0.68*frac(k*0.67)) * (1-fade*fade);
        float spark = DotMask((q-float2(distance,0))/float2(0.035+0.13*fade,0.034));
        rgb += (i.Color.rgb+0.24) * spark * fade;
    }
    return float4(rgb,flash*0.45);
}

// 등각 시선이 원통의 앞·뒤 면을 지나는 높이가 다르다. 뒤쪽은 몸에 가리고 앞쪽은 옷이 비치도록 얇게 둔다.
float4 VeilPS(VSOut i) : COLOR0
{
    float ground = Ground(i.World.xy);
    clip(i.World.z + 2 - ground);
    float x = (i.UV.x-0.5)*2.8;
    float h = (0.8-i.UV.y)*1.55;
    float z = sqrt(saturate(1-x*x));
    float phase = VeilShape.z;
    float3 col = 0;
    float alpha = 0;
    [unroll] for (int side=0; side<2; side++)
    {
        float front = side==0 ? -1 : 1;
        float vertical = h + front*z*0.5*VeilShape.x/VeilShape.y;
        float visible = side==0 ? step(ground,i.World.z-1) : 1;
        float3 n = Noise(float3(x*0.35+phase,vertical*0.57-Time*0.29,front*z*0.23+Time*0.14));
        float a = Time*2.5 + phase + vertical*7.1 + (n.g-0.5)*2;
        float band = abs(x*cos(a) + front*z*sin(a));
        float radius = abs(x)+(n.b-0.5)*0.30+0.38*vertical*vertical;
        float density = smoothstep(-0.04,0.12,vertical)*(1-smoothstep(0.37,1.12,vertical+0.29*(n.r-0.5)));
        density *= (1-smoothstep(0.76,1.18,radius)) * visible;
        float strand = 1-smoothstep(0,0.29,abs(band-0.24+0.17*n.b));
        float veil = (0.032 + 0.075*abs(x) + 0.45*strand*strand) * density * (0.12+n.r);
        float motes = 0;
        [unroll] for (int k=0;k<7;k++)
        {
            float u = frac(Time*(0.54+0.05*k)+k*0.618+phase);
            float az = k*2.4+phase+Time*(0.73+0.09*k);
            float2 dist = float2((x-sin(az)*0.93)*VeilShape.x, (vertical-u)*VeilShape.y);
            motes += DotMask(dist/float2(1.02,1.52)) * step(0,front*cos(az)) * (1-u*u)*visible;
        }
        col += i.Color.rgb * veil + (i.Color.rgb+0.23)*motes;
        alpha += veil*0.42 + motes*0.55;
    }
    return float4(col,saturate(alpha))*i.Color.a;
}
technique Arrow { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL ArrowPS(); } };
technique Soul { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL SoulPS(); } };
technique Impact { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL ImpactPS(); } };
technique Veil { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL VeilPS(); } };

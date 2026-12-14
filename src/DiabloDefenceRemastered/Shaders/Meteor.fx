// 메테오의 위치와 크기는 월드 좌표, 시간은 실제 투사체·효과·장판의 진행률이다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif
float4x4 MatrixTransform;
float Progress, Seed, Time, FootY, Occlude;
float2 Camera, ViewSize, HeroFoot;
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
    float2 Tex : TEXCOORD0;
    float2 World : TEXCOORD1;
};
VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 uv : TEXCOORD0)
{
    VSOut o;
    o.World = position.xy;
    o.Position = mul(position, MatrixTransform);
    o.Color = color;
    o.Tex = uv;
    return o;
}
float3 Noise(float3 p) { return tex3Dlod(NoiseSampler, float4(p, 0)).rgb - 0.5; }

float Cover(float2 world)
{
    if (Occlude < 0.5) return 1.0;
    float4 g = tex2Dlod(GroundSampler, float4((world-Camera)/ViewSize,0,0));
    if (g.a < 0.5) return 1.0;
    float y = (g.r*65280.0 + g.g*255.0)/16.0 - 512.0 + Camera.y;
    if (y > FootY + 2.0) return 0.0;
    return (abs(y-HeroFoot.y) < 0.1 && abs(world.x-HeroFoot.x) < 38.0) ? 0.16 : 1.0;
}

// 짙은 재와 불꽃 사이에 달아오른 주황색 띠가 드러난다.
float3 Heat(float h)
{
    float3 c = lerp(float3(0.052,0.038,0.032),float3(0.36,0.061,0.012),smoothstep(0.10,0.39,h));
    c = lerp(c, float3(1.21,0.42,0.036), smoothstep(0.36,0.60,h));
    return lerp(c, float3(1.95,1.48,0.68),smoothstep(0.59,0.96,h));
}

// 실제 폭발 외곽은 고정한다. 안쪽으로 모이는 불씨와 짙어지는 그림자로 남은 시간을 알린다.
float4 TargetPS(VSOut i) : COLOR0
{
    float2 p = (i.Tex - 0.5) * 2.2;
    float r = length(p);
    float3 n = Noise(float3(p*0.62,Seed));
    float3 fine = Noise(float3(p*1.65,Seed));
    float rim = 1.0 - smoothstep(0.004,0.022,abs(r-0.988));
    float charred = 1.0 - smoothstep(0.78,1.04,r + n.b*0.12);
    float flares = saturate(0.52 + n.g + fine.r);
    float grit = 1.0 - smoothstep(0.0,0.11,abs(r - (1.0-Progress) + n.r*0.13));
    float hot = rim * (0.57 + 0.46*flares) + charred * (0.68*grit*flares + 0.32*Progress*flares);
    float shade = charred * (0.2 + 0.44*Progress) + 0.38*exp(-r*r*6.0);
    return float4(float3(1.29,0.28+Progress*0.27,0.044)*hot,saturate(shade+hot)) * i.Color;
}

// 돌마다 높이와 기울기를 따로 두고, 가장 가까운 세 돌의 거리로 틈과 접점을 찾는다.
float4 Slab(float2 p, out float2 toCenter)
{
    float2 cell = floor(p);
    float2 f = frac(p);
    float3 d = 8.0;
    float height = 0.0;
    float grain = 0.0;
    toCenter = 0.0;
    [loop] for (int y = -1; y <= 1; ++y)
    {
        [unroll] for (int x = -1; x <= 1; ++x)
        {
            float2 offset = float2(x, y);
            float3 k = frac((cell + offset).xyx * float3(0.1031,0.1030,0.0973));
            k += dot(k, k.yzx + 33.33);
            float3 rnd = frac((k.xxy + k.yzz) * k.zyx);
            float2 delta = offset + 0.045 + rnd.xy * 0.91 - f;
            float v = dot(delta, delta);
            if (v < d.x)
            {
                toCenter = delta;
                height = 0.14 + rnd.z * 0.69 + dot(delta, rnd.xy - 0.5) * 0.68;
                grain = rnd.x;
            }
            d.z = min(d.z, max(d.y, v));
            d.y = min(d.y, max(d.x, v));
            d.x = min(d.x, v);
        }
    }
    d = sqrt(d);
    return float4(d.y - d.x, 1.0 - smoothstep(0.04, 0.31, d.z - d.x), saturate(height), grain);
}

texture StoneTexture;
float HasStone;
sampler2D StoneSampler : register(s3) = sampler_state
{
    Texture = <StoneTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Wrap; AddressV = Wrap;
};

float TickAge;

// 용암 위에서 피어오른 가는 연무. 분출 직후에는 아래쪽에만 주황빛이 남는다.
float4 VaporPS(VSOut i) : COLOR0
{
    float fade = smoothstep(0.18, 0.36, Progress) * (1.0 - smoothstep(0.84, 1.0, Progress));
    float cover = Cover(i.World);
    if (fade * cover <= 0.0) return 0;
    float2 p = (i.Tex - 0.5) * float2(2.95, 3.35) - float2(0.0, 0.55);
    float t = Progress * 3.0;
    float3 q = float3(p.x * 0.51, p.y * 0.39 + t * 0.47, Seed * 13.0 + t * 0.17);
    float3 wind = Noise(q);
    float3 curl = Noise(q * 2.08 + wind * 0.43);
    float3 fine = Noise(q * 3.81 + curl * 0.35);
    float4 smoke = 0;
    [unroll] for (int j = 0; j < 4; j++)
    {
        float angle = Seed * 6.28 + j * 1.57;
        float2 root = float2(cos(angle), sin(angle)) * 0.61;
        float h = root.y - p.y;
        float width = 0.13 + saturate(h) * 0.29;
        float dx = p.x - root.x + (wind.r * 0.57 + curl.g * 0.21 + 0.13 * sin(t * 2.4 + j)) * (0.38 + h);
        float density = smoothstep(0.0, 0.25, h) * (1.0 - smoothstep(0.54, 1.53, h));
        density *= 1.0 - smoothstep(0.0, width, abs(dx));
        density *= saturate(0.54 + 1.22 * curl.r + 0.67 * fine.g + 0.39 * wind.b);
        float3 soot = lerp(float3(0.05,0.042,0.038), float3(0.61,0.56,0.51), saturate(0.52 + wind.g + fine.b));
        soot += float3(0.52,0.124,0.012) * exp(-h * 3.5) * (0.48 + 0.52 * sin(Progress * 3.14159));
        smoke += (1.0 - smoke.a) * float4(soot, 1.0) * density * 0.82;
    }
    return smoke * (fade * cover) * i.Color;
}

float4 CraterPS(VSOut i) : COLOR0
{
    if (Occlude > 0.5)
        clip(0.5 - tex2Dlod(GroundSampler, float4((i.World - Camera) / ViewSize, 0, 0)).a);
    float2 p = (i.Tex - 0.5) * 4.6;
    float radius = length(p);
    clip(2.20 - radius);
    float3 n = Noise(float3(p * 0.53, Seed * 13.0));
    float3 grit = Noise(float3(p * 1.81, Seed * 6.0));
    float r = radius + n.b * 0.19 + grit.g * 0.065;
    float2 scale = float2(1.78, 2.76) / (1.0 + 0.11 * p.y);
    float2 warp = n.xy * 0.54 + grit.xy * 0.081;
    float2 q = p * scale + warp + Seed * 17.0;

    // 깨진 영역은 돌판 단위로 끊는다. 길게 갈라지는 방향과 빠진 조각은 착탄마다 다르다.
    float2 delta;
    float4 base = Slab(q, delta);
    float2 center = p + (delta + warp) / scale;
    float2 axis = float2(cos(Seed * 6.2832), sin(Seed * 6.2832));
    float along = dot(center, axis);
    float reach = length(center - axis * along * 0.29) + (base.w - 0.5) * 0.54;
    float extent = lerp(reach, r, 0.24) + grit.g * 0.055;
    float outline = 1.0 - smoothstep(1.08, 1.39, extent);
    // 일부 금만 돌판 바깥으로 더 뻗는다.
    float split = (1.0 - smoothstep(0.0, 0.082, base.x)) * (1.0 - smoothstep(1.30, 1.75, extent));
    float reachMask = max(outline, split * 0.84) * (1.0 - smoothstep(1.85, 2.19, radius));
    float front = 1.95 * smoothstep(0.0, 0.27, Progress);
    float open = smoothstep(r - 0.17, r + 0.17, front + n.g * 0.18);
    float cool = smoothstep(0.845, 1.0, Progress + 0.033 * max(0.0, extent) + 0.021 * n.r);
    float hotZone = 1.0 - smoothstep(0.98, 1.15 + 0.19 * n.b + 0.09 * (base.w - 0.5), radius);
    float mask = open * (1.0 - cool) * max(reachMask, hotZone);
    clip(mask - 0.002);

    // 등각 시선을 따라 솟은 돌, 가라앉은 돌, 맨 아래 용암 순으로 만난다.
    // 균열이 닫힐 때는 엇갈린 단차도 바닥으로 돌아온다.
    float depth = mask * (0.43 + n.b * 0.21);
    // 장판 수명 동안 한 번만 차오른다. 높은 곳까지 물이 닿는 시점은 거리와 지형에 따라 달라진다.
    float2 flow = axis * Progress + n.xy * 0.36;
    float3 stream = Noise(float3(p * 0.96 - flow * 0.68, Seed * 13.0 + Progress * 0.66));
    float3 ripple = Noise(float3(p * 2.21 + stream.xy * 0.46 - flow * 1.33, Seed + Progress * 0.91));
    float delay = 0.074 * radius + 0.045 * n.g;
    float surge = smoothstep(0.045, 0.46, Progress - delay) * (1.0 - smoothstep(0.58, 0.98, Progress + delay * 0.55));
    float level = mask * hotZone * (0.09 + 0.025 * stream.r + surge * (0.32 + n.g * 0.14 + stream.g * 0.055));
    float surfaceZ = 0.0;
    float4 slab = 0.0;
    float side = 0.0;
    float gap = 0.0;
    float hit = 0.0;
    [loop] for (int k = 0; k < 8; ++k)
    {
        float z = 1.0 - k / 7.0;
        slab = Slab(q + float2(0.0, (z - 0.44) * depth), delta);
        float width = (0.10 + slab.y * 0.086 + n.b * 0.076 + grit.r * 0.038) * mask * (0.25 + 0.75 * hotZone);
        gap = slab.x - width;
        float h = slab.z - 0.15 * (1.0 - smoothstep(0.0, 0.16, gap)) + grit.b * 0.054;
        if (gap > 0.0 && z <= h)
        {
            side = smoothstep(0.115, 0.24, h - z);
            surfaceZ = lerp(h, z + 0.065, side);
            hit = 1.0;
            break;
        }
    }

    // 흐르는 용암의 결을 살리고, 갈라진 틈이 만나는 곳과 넘치는 가장자리를 밝힌다.
    float pulse = 0.5 + 0.5 * sin(Progress * 8.6 + n.r * 3.3 - r * 3.4);
    float wave = Noise(float3(p * 0.51, Seed + Progress * 1.31)).r;
    float beat = smoothstep(0.0, 0.06, TickAge) * (1.0 - smoothstep(0.06, 0.38, TickAge));
    float fold = abs(stream.r + ripple.g * 0.44 + grit.r * 0.08);
    float ridge = 1.0 - smoothstep(0.012, 0.088, fold);
    float heat = saturate(0.25 + 0.40 * pulse + wave * 0.26 + slab.y * 0.21 - r * 0.07 - cool * 0.64
                          + beat * 0.075 + surge * 0.14 + 0.53 * stream.b + 0.41 * ripple.r + ridge * 0.23);
    float3 lava = lerp(float3(0.38,0.018,0.004), float3(1.43,0.23,0.008), smoothstep(0.08,0.68,heat));
    lava = lerp(lava, float3(1.92,1.14,0.14), smoothstep(0.64,1.0,heat));
    float margin = surfaceZ - level;
    float spill = smoothstep(-0.035, 0.024, -margin) * hotZone * mask;
    float rim = max(exp(-max(gap, 0.0) * 10.0), exp(-abs(margin) * 13.0) * hotZone);
    lava += float3(0.51,0.24,0.034) * exp(-abs(margin) * 36.0) * hit * surge;
    hit *= 1.0 - spill;
    float bevel = smoothstep(0.0, 0.11, gap);
    float top = (0.38 + 0.90 * slab.z + 0.55 * slab.w + 0.54 * grit.b) * (0.56 + 0.44 * bevel);
    float grain = tex2D(StoneSampler, p * 0.13 + slab.w * 0.47 + Seed).g;
    float rock = lerp(1.0, clamp((grain - 0.45) * 3.6 + 1.0, 0.42, 1.79), HasStone);
    float3 stone = float3(0.146,0.137,0.136) * rock * lerp(top, 0.21 + 0.14 * grit.r, side);
    stone += hotZone * float3(0.88,0.169,0.013) * rim * (0.30 + 0.81 * heat) * (0.63 + side * 0.51);
    stone += hotZone * float3(0.49, 0.105, 0.011) * (0.12 + 0.26 * beat) * (0.29 + 0.71 * exp(-max(gap, 0.0) * 4.0));
    lava = lerp(float3(0.026,0.020,0.017), lava, hotZone);
    float a = mask * lerp(1.0, saturate(0.74 + 0.24 * side + 0.21 * rim + 0.09 * grit.r), hit);
    return float4(lerp(lava, stone, hit) * a, a) * i.Color;
}

// 본체에서 떨어져 나가는 불꽃과 연기. 위로 갈수록 흐름이 느려지며 넓게 흩어진다.
float4 PlumePS(VSOut i) : COLOR0
{
    float2 p = (i.Tex-0.5)*float2(5.4,7.7) + float2(-0.9,-2.45);
    float up = -p.y;
    float h = saturate(up/6.15);
    p.x += up * (0.29 / (0.39 + 1.22 * Progress));
    float4 fire = 0;
    float flow = Progress * 2.85;
    [unroll] for (int j=0; j<10; ++j)
    {
        float z = 1.55 - (j+0.5)*0.31;
        float3 q = float3(p.x*0.38,up*0.215-flow,z*0.4+Seed*19.0);
        float3 n = Noise(q);
        float3 fine = Noise(q*1.83 + n*0.29);
        float r = length(float2(p.x,z)+n.rg*(0.36+1.05*h));
        float tip = max(0.0,0.26-up);
        float body = 1.05-r-0.95*h - 0.56*tip*tip;
        float shape = body + n.g*0.57 + fine.r*0.37;
        float a = smoothstep(-0.12,0.22,shape)*(0.78-0.48*h);
        float fold = abs(n.r+fine.g*0.38);
        float t = 0.39+0.57*shape+0.55*n.b+0.38*fine.r-0.58*h+0.37*exp(-fold*12.0);
        fire += (1.0-fire.a)*float4(Heat(t),1.0)*a;
    }
    float edge = 1.0-smoothstep(0.80,1.0,max(abs(i.Tex.x-0.5),abs(i.Tex.y-0.5))*2.0);
    return fire * edge * (1.0-smoothstep(0.59,1.0,h)) * i.Color;
}

// 폭발과 같이 퍼지고 상승하는 와류. 깊이마다 같은 결을 따라가야 얇은 불꽃이 합성 중에 뭉개지지 않는다.
float3 Eddies(float2 p, float t, float radius)
{
    float2 uv = (p + float2(0.0, t*0.84)) / (0.72 + 0.28*radius);
    float3 q = float3(uv*float2(1.16,0.87), Seed*19.0+t*0.36);
    float3 bend = Noise(q);
    q.xy = float2(dot(q.xy,float2(0.8,0.6)),dot(q.xy,float2(-0.6,0.8)));
    float3 curl = Noise(q*1.93 + bend*0.46);
    float3 fine = Noise(q*3.74 + curl*0.38 + bend*0.60);
    return bend*0.54 + curl*0.54 + fine*0.32;
}

// 등각 시선에서 바닥 위쪽만 적분한다. 충돌이 중앙 기둥에서 바깥으로 퍼지며 가장자리부터 재로 식는다.
#define IMPACT_STEPS 24
float4 ImpactPS(VSOut i) : COLOR0
{
    float cover = Cover(i.World);
    if (cover <= 0.0) return 0;
    float2 p = (i.Tex-0.5)*float2(3.2,2.7) - float2(0.0,0.60);
    float t = Progress;
    float open = 1.0-pow(1.0-saturate(t*2.65),3.0);
    float radius = 0.28+0.72*open;
    float3 eddy = Eddies(p,t,radius);
    float2 plume = p + eddy.xy * (0.16 + 0.06*open);
    float floorY = plume.y*2.0;
    float front = min(1.40,floorY+3.4);
    float span = max(0.0,front-max(-1.40,floorY));
    float4 cloud = 0;
    // 밀도가 높은 곳은 뒤쪽을 생략한다. 층 수가 늘어도 총 불투명도가 커지지 않도록 간격을 반영한다.
    float stepSize = span / IMPACT_STEPS;
    [loop] for (int k=0;k<IMPACT_STEPS;++k)
    {
        if (cloud.a > 0.985) break;
        float y = front-(k+0.5)*stepSize;
        float3 v = float3(plume.x,y,(y-floorY)*0.57735);
        float r = length(v.xy)/radius;
        if (r > 1.67) continue;
        float3 q = float3(v.xy/(0.65+radius),v.z*0.39 - t*1.16) + Seed*15.0;
        float3 n = Noise(q);
        float3 detail = Noise(q*1.86 + n*0.32);
        float h = v.z;
        float column = 0.47-r*1.03 - abs(h-(0.24+0.91*t))*0.52 + 0.16*open - t*0.51;
        float skirt = 0.22-abs(r-0.56-h*0.47)-h*0.42-t*0.22;
        float d = max(column,skirt) + n.r*0.69 + detail.g*0.39 + eddy.g*0.32;
        float a = smoothstep(-0.029,0.13,d)*stepSize*4.35;
        float t0 = 0.55+0.65*d-0.77*t - 0.18*h + 0.92*n.g + 0.49*detail.r + 0.64*eddy.b;
        float fold = abs(n.b+detail.g*0.32+eddy.r*0.49);
        float3 col = Heat(t0 + 0.45*exp(-17.0*fold));
        cloud += (1.0-cloud.a)*float4(col,1.0)*a;
    }
    float2 floorPos = float2(p.x,p.y*2.0);
    float d = length(floorPos);
    float3 fragments = Noise(float3(floorPos*1.25,Seed));
    float ridge = abs(d-open*1.03 + fragments.g*0.28 + eddy.g*0.15);
    float shock = (1.0-smoothstep(0.0,0.055,ridge))*(1.0-smoothstep(0.06,0.40,t));
    cloud.rgb += float3(1.24,0.58,0.16)*shock*saturate(0.34+fragments.r*1.83);
    float2 core = p + float2(0.0,0.27);
    cloud.rgb += float3(2.4,1.74,0.82)*exp(-dot(core,core)*4.2-t*17.0);
    float fade = 1.0-smoothstep(0.43,1.0,t);
    float edge = 1.0-smoothstep(0.82,1.0,max(abs(i.Tex.x-0.5),abs(i.Tex.y-0.5))*2.0);
    return cloud*cover*fade*edge*i.Color;
}

// 독액이 용암에 닿으면 황색 섬광이 터지고 탁한 올리브색 가장자리만 남는다.
float4 IgnitionPS(VSOut i) : COLOR0
{
    float4 burst = ImpactPS(i);
    float hot = smoothstep(0.19, 0.89, burst.g);
    burst.rgb = lerp(burst.rgb * float3(0.60, 0.90, 0.38) + burst.rrr * float3(0.0, 0.32, 0.04),
                     burst.rgb * float3(1.0, 1.22, 0.67), hot);
    return burst;
}

// 바닥의 먼지는 양옆으로 흩어지고, 그을음은 불빛을 받다가 위로 피어오르며 식는다.
float4 SmokePS(VSOut i) : COLOR0
{
    float t = Progress;
    float cover = Cover(i.World);
    if (cover <= 0.0) return 0;
    float2 p = (i.Tex - 0.5) * float2(3.5,2.85);
    float2 floorPos = p - float2((Seed-0.5)*t, 0.48+1.18*t);
    float spread = 1.0 - exp(-11.0*t);
    float3 q = float3(p*0.75 + float2(0.0,t*0.53),Seed*23.0+t*0.38);
    float3 wind = Noise(q);
    float3 detail = Noise(q*2.48 + wind*0.34);
    float2 plume = p + wind.xy*0.49 + detail.xy*0.17;
    float4 smoke = 0;
    [unroll] for (int k=0;k<6;++k)
    {
        float z = 0.90 - (k+0.5)*0.30;
        float3 n = Noise(q*1.24 + float3(wind.xy*0.25,z*0.77));
        float r = length(float3(plume.x,plume.y*0.88,z));
        float body = 0.38 + 0.44*spread + 0.11*t - r + n.r*0.62 + detail.g*0.24;
        float density = smoothstep(-0.08,0.38,body);
        float rim = saturate(0.35 + 0.9*n.g - plume.y*0.32 - body*0.45);
        float3 soot = lerp(float3(0.042,0.036,0.033),float3(0.30,0.285,0.26),rim);
        float warmth = saturate(1.0+floorPos.y*0.71)*(1.0-smoothstep(0.22,0.65,t));
        soot += float3(0.54,0.151,0.026)*warmth*(0.48+rim);
        smoke += (1.0-smoke.a)*float4(soot,1.0)*density*0.41;
    }
    smoke *= smoothstep(0.06,0.30,t)*(1.0-smoothstep(0.32,1.0,t))*0.81;
    float dustR = length(floorPos*float2(1.0,2.0)+wind.xy*0.27);
    float dust = smoothstep(0.02,0.12,t)*(1.0-smoothstep(0.12,0.40,t))
        * saturate(0.45+detail.b) * (1.0-smoothstep(0.0,0.38,abs(dustR-1.27*spread)));
    smoke += (1.0-smoke.a)*float4(0.34,0.21,0.12,1.0)*dust;
    float edge = 1.0-smoothstep(0.80,1.0,max(abs(i.Tex.x-0.5),abs(i.Tex.y-0.5))*2.0);
    return smoke * edge * cover * i.Color;
}

// 깊이 메시를 쓸 수 없는 2D 화면용 운석.
float4 CorePS(VSOut i) : COLOR0
{
    float2 xy = (i.Tex-0.5)*2.2;
    float z = sqrt(saturate(1.0-dot(xy,xy)));
    float3 n = Noise(float3(xy,z)*0.53 + Seed + Time*0.16);
    float a = 1.0-smoothstep(0.91,1.04,length(xy)+n.b*0.18);
    float t = (1.0-smoothstep(0.02,0.17,abs(n.r+n.g*0.18))) * Progress;
    return float4(Heat(t)*a,a)*i.Color;
}
technique Target { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL TargetPS(); } };
technique Vapor { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL VaporPS(); } };
technique Crater { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL CraterPS(); } };
technique Plume { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL PlumePS(); } };
technique Ignition { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL IgnitionPS(); } };
technique Impact { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL ImpactPS(); } };
technique Smoke { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL SmokePS(); } };
technique Core { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL CorePS(); } };

// 메테오가 부서지며 튀는 돌(MeteorDebris). 정점 = 월드 px 자리와 방 메시에 맞춘 깊이.
// 껍질은 그을린 현무암, 안쪽이 드러난 면만 달아올라 있다가 식는다. 불빛은 충돌 지점 쪽 면에만 묻는다.
// Data: x = 세기, y = 열(음수 = 바닥에서 깨져 나온 석판이라 밝다), z = 면 가장자리(0 가운데..1 모서리), w = 충돌 지점에서 받는 빛. Local: xyz = 돌 자체 좌표, w = 안쪽 면. Axis: xy = 돌 자체 법선, z = 발 y.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 ToClip;
float HasSurface, Occlude, HasLight;
float2 Camera, ViewSize;
texture RockSurface;
sampler2D RockSampler = sampler_state
{
    Texture = <RockSurface>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Wrap; AddressV = Wrap;
};
texture GroundTexture;
sampler2D GroundSampler = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

texture LightTexture;
sampler2D LightSampler = sampler_state
{
    Texture = <LightTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

static const float3 ViewDir = float3(0.6123724, 0.6123724, 0.5);
static const float3 KeyDir = float3(-0.66, 0.16, 0.73);

struct VSIn
{
    float3 Pos : POSITION0;
    float3 Nrm : NORMAL0;
    float4 Data : TEXCOORD0;
    float4 Local : TEXCOORD1;
    float3 Axis : TEXCOORD2;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float3 Nrm : TEXCOORD0;
    float4 Data : TEXCOORD1;
    float4 Local : TEXCOORD2;
    float3 Axis : TEXCOORD3;
    float2 World : TEXCOORD4;
};

VSOut MainVS(VSIn i)
{
    VSOut o;
    o.Position = mul(float4(i.Pos, 1), ToClip);
    o.Nrm = i.Nrm;
    o.Data = i.Data;
    o.Local = i.Local;
    o.Axis = i.Axis;
    o.World = i.Pos.xy;
    return o;
}

float Hash3(float3 p)
{
    p = frac(p * 0.3183099 + 0.1);
    p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}
float VNoise(float3 x)
{
    float3 i = floor(x);
    float3 f = frac(x);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(lerp(Hash3(i), Hash3(i + float3(1, 0, 0)), f.x), lerp(Hash3(i + float3(0, 1, 0)), Hash3(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(Hash3(i + float3(0, 0, 1)), Hash3(i + float3(1, 0, 1)), f.x), lerp(Hash3(i + float3(0, 1, 1)), Hash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
}

// VolumeFire.fx 와 같은 불색
float3 Blaze(float t)
{
    float3 c = lerp(float3(0.17, 0.028, 0.010), float3(0.44, 0.070, 0.018), smoothstep(0.02, 0.26, t));
    c = lerp(c, float3(0.86, 0.27, 0.052), smoothstep(0.22, 0.46, t));
    c = lerp(c, float3(1.16, 0.60, 0.17), smoothstep(0.42, 0.68, t));
    return lerp(c, float3(1.52, 1.18, 0.60), smoothstep(0.66, 0.98, t));
}

// 앞에 선 유닛은 돌을 가린다.
float Cover(float2 world, float footY)
{
    float4 g = tex2Dlod(GroundSampler, float4((world - Camera) / ViewSize, 0, 0));
    float y = (g.r * 65280.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
    float hidden = (g.a > 0.5 && y > footY + 2.0) ? 1.0 : 0.0;
    return 1.0 - hidden * Occlude;
}

float4 MainPS(VSOut input) : COLOR0
{
    float3 n = normalize(input.Nrm);
    clip(dot(n, ViewDir));
    float alpha = input.Data.x * Cover(input.World, input.Axis.z);
    clip(alpha - 0.004);
    float heat = max(input.Data.y, 0.0);
    float slab = step(input.Data.y, -0.5);
    float edge = input.Data.z;
    float3 L = input.Local.xyz;

    float3 w = float3(input.Axis.xy, 0);
    w.z = sqrt(saturate(1.0 - dot(w.xy, w.xy)));
    w = w * w;
    w = w * w;
    w /= max(w.x + w.y + w.z, 0.0001);
    float3 uv = L * 0.045;
    float tex = tex2D(RockSampler, uv.yz).g * w.x + tex2D(RockSampler, uv.zx).g * w.y + tex2D(RockSampler, uv.xy).g * w.z;
    float3 bump = float3(VNoise(L * 3.3), VNoise(L * 3.3 + 7.7), VNoise(L * 3.3 + 15.3)) - 0.5;
    float grit = VNoise(L * 8.7 + 3.1);
    float rough = bump.x + 0.5;
    float pores = lerp(rough, saturate((tex - 0.45) * 3.4 + 0.5), HasSurface * 0.75);

    float3 nn = normalize(n + bump * 0.72);
    float light = 0.20 + 1.05 * saturate(dot(nn, KeyDir));
    // 모서리는 조금씩 이가 빠져 밝은 속살이 드러난다.
    float wear = smoothstep(0.80, 1.0, edge + (rough - 0.5) * 0.34);
    float3 stone = lerp(float3(0.150, 0.132, 0.121), float3(0.335, 0.330, 0.325), slab) * (0.42 + 1.05 * pores) * (0.72 + 0.5 * grit) * light * (1.0 + 0.55 * wear);
    // 돌이 놓인 바닥의 방 조명을 받는다. 어두운 구석에 떨어진 돌이 떠 보이지 않게 한다.
    float3 room = tex2Dlod(LightSampler, float4((float2(input.World.x, input.Axis.z) - Camera) / ViewSize, 0, 0)).rgb;
    stone *= lerp(1.0, min(0.34 + 1.4 * room, 1.45), HasLight);
    // 충돌 지점의 불빛. 돌의 거친 면이 받아 어두운 자리와 밝은 자리가 갈린다.
    float lit = input.Data.w * saturate(0.62 + bump.y * 1.1);
    stone += float3(0.92, 0.30, 0.066) * lit * (0.16 + 0.52 * pores) * (0.75 + 0.45 * wear);

    // 용암 틈. 껍질에는 실금만 남고 안쪽이 드러난 면에서는 넓게 벌어진다. 식으면서 틈이 좁아진다.
    float core = smoothstep(0.10, 0.80, input.Local.w + (rough - 0.5) * 0.5);
    float field = VNoise(L * 1.9 + 17.0) * 0.56 + VNoise(L * 4.6 + 5.3) * 0.44;
    float seam = abs(field - 0.5) + (grit - 0.5) * 0.055;
    // 틈은 군데군데 딱지에 덮여 끊긴다. 굵기가 고르면 돌에 그린 무늬처럼 보인다.
    float scab = smoothstep(0.30, 0.66, VNoise(L * 1.35 + 33.0));
    float width = heat * lerp(0.010 + 0.016 * heat, 0.030 + 0.110 * heat, core) * (0.12 + 1.12 * scab) - 0.012 * wear;
    float gap = seam - width;
    float molten = (1.0 - smoothstep(-0.018, 0.014, gap)) * smoothstep(0.05, 0.22, heat);
    float melt = 0.16 + 0.56 * heat - 2.6 * gap * (0.4 + 0.6 * core) - 0.26 * (1.0 - pores) - 0.16 * edge * edge - 0.17 * (1.0 - scab);
    stone += float3(0.62, 0.115, 0.020) * heat * exp(-max(gap, 0.0) * 26.0) * lerp(0.28, 0.85, core) * (0.35 + 0.65 * scab);
    float3 col = lerp(stone, Blaze(saturate(melt)) * (0.62 + 0.62 * heat), molten);
    return float4(col * alpha, alpha);
}

technique MeteorDebris
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};

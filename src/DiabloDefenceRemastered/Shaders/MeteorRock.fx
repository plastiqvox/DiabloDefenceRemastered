// 메테오 본체와 낙석의 3D 돌(MeteorRockMesh). 정점 = 등각 공간 (Tx, Ty, Z)(하위 칸 단위, 방 메시와 같음).
// 화면·깊이는 IceShard.fx·RoomMesh.fx 와 같은 식(방 메시가 깊이로 가림, 깊이는 읽기만). 뒷면은 버린다. 빛 곱한 뒤에 그려 스스로 빛나는 틈이 블룸을 받는다.
// Data: x = 세기(나타남·사라짐), y = 열(0..1), z = 1 이면 차가운 낙석, 0 이하면 본체(무늬 자리).
// Local: 돌 자체 좌표라 굴러도 무늬가 붙어 다닌다.
// Axis: 낙석은 질감을 입힐 방향, 본체는 x = 모서리(0..1), y = 0 겉면·1 덩어리 사이 면·2 핵, z = 화면에서 떨어지는 쪽(앞 끝 1, 뒤 끝 -1).
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 ToClip;
float IsoN;
float IsoH16;
float HasSurface;
texture RockSurface;
sampler2D RockSampler = sampler_state
{
    Texture = <RockSurface>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Wrap; AddressV = Wrap;
};

static const float3 ViewDir = float3(0.6123724, 0.6123724, 0.5);
static const float3 KeyDir = float3(-0.66, 0.16, 0.73);

struct VSIn
{
    float3 Pos : POSITION0;
    float3 Nrm : NORMAL0;
    float3 Data : TEXCOORD0;
    float3 Local : TEXCOORD1;
    float3 Axis : TEXCOORD2;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float3 Nrm : TEXCOORD0;
    float3 Data : TEXCOORD1;
    float3 Local : TEXCOORD2;
    float3 Axis : TEXCOORD3;
};

VSOut MainVS(VSIn i)
{
    VSOut o;
    float sx = 32.0 * IsoN + 32.0 * (i.Pos.x - i.Pos.y);
    float sy = IsoH16 + 16.0 * (i.Pos.x + i.Pos.y) - 39.1918 * i.Pos.z;
    float dmin = -0.6123724 * (2.0 * IsoN + 2.0) - 3.0;
    float dinv = 1.0 / (0.6123724 * 2.0 + 1.0 - dmin);
    float d = -0.6123724 * (i.Pos.x + i.Pos.y) - 0.5 * i.Pos.z;
    o.Position = mul(float4(sx, sy, saturate((d - dmin) * dinv), 1), ToClip);
    o.Nrm = i.Nrm;
    o.Data = i.Data;
    o.Local = i.Local;
    o.Axis = i.Axis;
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

float4 MainPS(VSOut input) : COLOR0
{
    float3 n = normalize(input.Nrm);
    float facing = dot(n, ViewDir);
    clip(facing);
    float alpha = input.Data.x;
    float heat = input.Data.y;
    float3 L = input.Local;

    // 작은 돌에 본체의 잔결을 그대로 쓰면 회전할 때 점처럼 번쩍인다. 암석 질감과 굵은 얼룩만 남긴다.
    if (input.Data.z > 0.5)
    {
        // 회전 전 좌표로 세 방향에서 암석 질감을 입힌다. 돌마다 채취 위치가 다르다.
        float3 w = input.Axis * input.Axis;
        w *= w;
        w /= max(w.x + w.y + w.z, 0.0001);
        float3 uv = L * 0.014;
        float3 rock = tex2D(RockSampler, uv.yz).rgb * w.x
                    + tex2D(RockSampler, uv.zx).rgb * w.y
                    + tex2D(RockSampler, uv.xy).rgb * w.z;
        float rough = VNoise(L * 1.85);
        float pores = lerp(rough, saturate((rock.g - 0.45) * 4.3 + 0.48), HasSurface);
        float light = 0.32 + 0.92 * saturate(dot(n, KeyDir));
        float3 stone = float3(0.26, 0.22, 0.19) * (0.21 + 1.38 * pores) * (0.48 + rough) * light;
        return float4(stone * alpha, alpha);
    }

    float edge = input.Axis.x;
    float inside = saturate(input.Axis.y);
    float front = input.Axis.z;
    float3 at = L * 2.0 + input.Data.z;
    float3 bump = float3(VNoise(at * 1.9), VNoise(at * 1.9 + 7.7), VNoise(at * 1.9 + 15.3)) - 0.5;
    float grit = VNoise(at * 5.3 + 3.1);
    // 깎인 면마다 방향이 하나라 이웃 픽셀의 차이로 돌 자체의 면 방향을 얻는다.
    float3 w = cross(ddx(L), ddy(L));
    w = w * w / max(dot(w, w), 1e-12);
    w *= w;
    w /= max(w.x + w.y + w.z, 0.0001);
    float3 uv = L * 0.092 + input.Data.z;
    float tex = tex2D(RockSampler, uv.yz).g * w.x + tex2D(RockSampler, uv.zx).g * w.y + tex2D(RockSampler, uv.xy).g * w.z;
    float pores = lerp(bump.x + 0.5, saturate((tex - 0.45) * 3.4 + 0.5), HasSurface * 0.8);

    // 그을린 겉면. 위와 뒤에서는 꼬리의 불빛을 받고 앞은 제 열로 달아오른다.
    float3 nn = normalize(n + bump * 0.75);
    float wear = smoothstep(0.82, 1.0, edge + bump.y * 0.30);
    float3 stone = float3(0.205, 0.172, 0.155) * (0.30 + 1.15 * pores) * (0.62 + 0.7 * grit) * (0.26 + 1.10 * saturate(dot(nn, KeyDir))) * (1.0 + 0.65 * wear);
    float rim = 1.0 - saturate(dot(nn, ViewDir));
    stone += float3(0.86, 0.30, 0.060) * (0.10 + 0.55 * pores) * (0.42 * rim * rim + 0.30 * saturate(nn.z) * saturate(0.25 - front));
    stone += float3(0.70, 0.215, 0.040) * (0.08 + 0.62 * pores) * smoothstep(-0.75, 0.55, front) * (0.35 + 0.65 * saturate(0.6 - nn.z)) * heat * 0.62;
    float burn = heat * smoothstep(-0.12, 1.10, front + bump.x * 0.80 + (pores - 0.5) * 0.50 + 0.18 * wear);
    // 달아오른 앞면에도 식은 딱지가 조각조각 붙어 있다.
    float scab = smoothstep(0.44, 0.60, VNoise(at * 2.7 + 41.0) + (grit - 0.5) * 0.30);
    float glow = burn * 0.94 - 0.13 + 0.26 * (grit - 0.5) + 0.14 * wear - 0.30 * scab;
    stone = lerp(stone, Blaze(saturate(glow)) * (0.42 + 0.72 * saturate(glow)), smoothstep(0.08, 0.42, glow));

    // 덩어리 사이로는 녹은 속이 보인다. 깊을수록 밝고, 겉에 가까운 단면은 검게 굳어 있다.
    float deep = saturate((1.02 - length(L)) * 2.7);
    float melt = 0.20 + 0.52 * deep + 0.30 * heat * saturate(0.55 + 0.6 * front) + 0.34 * bump.z + 0.16 * (grit - 0.5);
    float3 wall = Blaze(saturate(melt)) * (0.55 + 0.75 * saturate(melt)) * smoothstep(-0.02, 0.42, deep + burn * 0.5 + bump.y * 0.4);
    // 틈에 맞닿은 겉면 모서리가 가늘게 달아오른다.
    stone += float3(0.80, 0.24, 0.040) * smoothstep(0.90, 1.0, edge) * saturate(heat * 0.55 + burn * 0.4 - 0.18 + bump.z * 0.8);
    float3 col = lerp(stone, wall, inside);
    return float4(col * alpha, alpha);
}

technique MeteorRock
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};

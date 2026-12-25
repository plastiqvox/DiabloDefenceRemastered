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
float2 Camera, ViewSize;
texture GroundTexture, NormalTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture = <GroundTexture>; MinFilter = Point; MagFilter = Point; AddressU = Clamp; AddressV = Clamp;
};
sampler2D NormalSampler : register(s2) = sampler_state
{
    Texture = <NormalTexture>; MinFilter = Point; MagFilter = Point; AddressU = Clamp; AddressV = Clamp;
};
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
    float2 World : TEXCOORD1;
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
    o.World = position.xy;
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
// 얇은 가장자리와 작은 방울부터 갈색으로 굳고, 두꺼운 중심의 젖은 광택이 마지막에 사라진다.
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
    float thick = blob * (1-smoothstep(0.03,0.42,r));
    float dry = smoothstep(0.02,0.55,input.Color.g*1.14 - 0.41*thick - 0.13*dn);
    float3 fresh = lerp(float3(0.49,0.047,0.027),float3(0.24,0.009,0.015),thick);
    float glint = smoothstep(0.6,0.87,dn)*smoothstep(0.0,0.17,-p.y)*blob;
    float3 crust = float3(0.146,0.053,0.034)*(0.72+0.53*dn);
    float3 col = lerp(fresh+float3(0.38,0.28,0.21)*glint,crust,dry);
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

texture RoomLight, WaterField;
float HasPuddles;
sampler2D RoomLightSampler : register(s3) = sampler_state
{
    Texture = <RoomLight>; MinFilter = Linear; MagFilter = Linear; AddressU = Clamp; AddressV = Clamp;
};
sampler2D FieldSampler : register(s4) = sampler_state
{
    Texture = <WaterField>; MinFilter = Linear; MagFilter = Linear; AddressU = Clamp; AddressV = Clamp;
};

// RoomMesh가 법선 길이에 저장한 물의 양. 조명 반사와 물결의 경계가 같은 자리에 온다.
float WaterAt(float2 uv)
{
    float3 n = tex2Dlod(NormalSampler,float4(uv,0,0)).rgb*2-1;
    float len2 = dot(n,n);
    float film = step(0.81,len2)*step(0.55,n.z)*saturate((0.985-len2)*7.5);
    float pool = tex2Dlod(FieldSampler,float4(uv,0,0)).r*HasPuddles;
    return max(film,smoothstep(0.30,0.41,pool));
}

float4 SurfacePS(VSOut i) : COLOR0
{
    float2 uv = (i.World-Camera)/ViewSize;
    // 지면 높이 0인 곳만 허용한다. 벽과 유닛에 바닥 무늬가 붙지 않는다.
    clip(0.5-tex2D(GroundSampler,uv).a);
    float kind = i.Color.g;
    float3 light = tex2D(RoomLightSampler,uv).rgb;
    float visible = saturate(max(light.r,max(light.g,light.b))*1.8);
    float seed = i.Color.r*53;
    float radius = i.Color.b*128;
    float t = i.Color.a;
    float2 p = 2*i.Tex-1;
    float r = length(p);
    if (kind < 0.125)
    {
        // 파문은 발마다 크기와 감쇠가 다르다. 밑창의 크기는 그대로 두고 돌결을 따라 물빛만 끊는다.
        float wet = WaterAt(uv);
        clip(wet-0.04);
        float ang = (i.Color.r-0.5)*6.2831853;
        float2 axis = float2(cos(ang),sin(ang));
        float2 q = float2(dot(p,axis),dot(p,float2(-axis.y,axis.x)))*(radius/30);
        float k = saturate(t*(6.1-2.2*saturate((radius-23)/12)));
        float grain = Noise(i.World*float2(0.104,0.208));
        float front = length(p-axis*(0.09*k)) + (grain-0.5)*0.115;
        float wave = front-(0.11+0.78*k*(1.30-0.30*k));
        float ring = (1-smoothstep(0.006,0.067,abs(wave))) +
                     0.32*(1-smoothstep(0.005,0.05,abs(wave+0.13+grain*0.14)));
        float sole = min(length((q-float2(0.072,0))*float2(7,9)),length((q+float2(0.155,0))*float2(13,12)));
        float ink = (1-smoothstep(0.66,1.15,sole))*(1-t)*(0.31+0.30*grain);
        float glint = ring*(1-k*k)*0.61*smoothstep(0.12,0.67,grain);
        return float4(ink*float3(0.065,0.084,0.105)+glint*float3(0.63,0.78,0.92),saturate(ink+glint))*wet*visible;
    }
    if (kind < 0.375)
    {
        float wet = WaterAt(uv);
        clip(wet-0.045);
        float2 v = float2(cos(seed),sin(seed));
        float2 q = float2(dot(p,v),dot(p,float2(-v.y,v.x)));
        float tick = floor(t*6);
        float y = q.y + (Noise(float2(q.x*9,seed+tick))-0.5)*0.38;
        float branch = abs(y+0.58*q.x+0.16*(Noise(q*14+seed)-0.5)) + max(0,-q.x);
        float d = min(abs(y),branch);
        float a = (1-smoothstep(0.009,0.068,d))*(1-t*t)*wet*(1-smoothstep(0.32,0.94,r));
        return float4(float3(0.58,0.81,1)*a,a)*visible;
    }
    {
        // 증기의 발원점에서 수분을 읽는다. 화염과 서리가 겹치면 마른 돌 위에서도 피어오른다.
        float2 base = uv-float2(p.x,p.y-0.5)*radius/ViewSize;
        float2 dx = float2(radius*0.38/ViewSize.x,0);
        float water = max(WaterAt(base),0.75*max(WaterAt(base+dx),WaterAt(base-dx)));
        float strength = kind > 0.625 ? 1.0 : water*0.82;
        clip(strength-0.06);
        float2 q = p-float2(0.35*sin(seed+t*4)*t,0.51-1.18*t);
        q /= float2(0.48+0.49*t,0.31+0.50*t);
        float n = Fbm(q*2.8+float2(seed,t*1.7));
        float plume = 1-smoothstep(0.22,1.0,length(q)+0.65*(0.48-n));
        float a = plume*smoothstep(0.19,0.68,n)*smoothstep(0,0.11,t)*(1-t*t)*0.74*strength;
        return float4((float3(0.48,0.56,0.63)+0.23*saturate(light))*a,a)*visible;
    }
}
technique Surface { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL SurfacePS(); } };

float4 FracturePS(VSOut i) : COLOR0
{
    float2 uv = (i.World-Camera)/ViewSize;
    clip(0.5-tex2D(GroundSampler,uv).a);
    float seed = i.Color.r*53;
    float t = i.Color.a;
    float2 p = 2*i.Tex-1;
    float r = length(p);
    // 충격점에서 갈라진 석판과 가장자리에 남은 돌 조각. 같은 자리에 누적해도 색은 더 짙어지지 않는다.
    clip(1-r);
    float noise = Noise(p*7+seed);
    float2 q = p + (noise-0.5)*0.105;
    float angle = atan2(q.y,q.x+0.00001);
    float ray = abs(sin(angle*(2+floor(frac(seed)*3))+seed+noise*0.81))*max(r,0.12);
    float crack = (1-smoothstep(0.015,0.069,ray))*(1-smoothstep(0.40,0.96,r+(noise-0.5)*0.42));
    float soot = (1-smoothstep(0.08,0.66,r+0.35*(noise-0.5)))*0.48;
    float2 grid = p*5.5+seed;
    float pick = Hash(floor(grid));
    float2 shard = frac(grid)-0.5+(frac(pick*float2(43,13))-0.5)*0.40;
    shard.x += (pick-0.5)*1.4*shard.y;
    float face = max(abs(shard.x)*0.89,abs(shard.y)+0.46*shard.x+0.13*abs(shard.x));
    float chip = (1-smoothstep(0.12,0.20,face))*step(0.74,pick)*smoothstep(0.17,0.48,r)*(1-smoothstep(0.75,1,r));
    float3 light = tex2Dlod(RoomLightSampler,float4(uv,0,0)).rgb;
    float a = max(soot*0.78,0.69*crack);
    float3 col = float3(0.041,0.036,0.037)*a;
    float3 stone = float3(0.44,0.43,0.41)*(0.26+0.87*smoothstep(-0.03,0.06,-shard.y-shard.x*0.48));
    col = lerp(col,stone,chip)*saturate(light);
    return float4(col,lerp(a,1,chip))*smoothstep(0,0.62,t)*saturate(max(light.r,max(light.g,light.b))*2.2);
}
technique Fracture { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL FracturePS(); } };

// 발 y 버퍼로 지면 위치와 높이를 복원한다. 화면에서 겹치는 유닛과 먼 벽은 제외한다.
float4 WallPS(VSOut i) : COLOR0
{
    float2 uv = (i.World-Camera)/ViewSize;
    float4 g = tex2D(GroundSampler,uv);
    float4 nt = tex2D(NormalSampler,uv);
    float3 n = nt.rgb*2-1;
    clip(min(g.a,nt.a)-0.5);
    clip(dot(n,n)-0.40);
    clip(0.87-abs(normalize(n).z));
    float foot = (g.r*65280+g.g*255)/16 - 512 + Camera.y;
    float height = foot-i.World.y;
    float side = i.Color.b*64;
    float2 delta = (i.Tex*2-1)*side;
    float dy = height+delta.y-26;
    float3 d = float3(delta.x,dy*2,(height-26)*1.155)/side;
    float r = length(d);
    clip(1-r);
    float seed = i.Color.r*73.0;
    float2 p = float2(d.x*1.32,-d.z);
    float t = i.Color.a;
    float grain = Fbm(p*3.7+seed);
    float edge = r+(grain-0.5)*0.63;
    float fade = (1-smoothstep(0.68,1,t)) * (1-smoothstep(0.82,1,r));
    if (i.Color.g < 0.25)
    {
        float soot = (1-smoothstep(0.12,0.89,edge))*fade;
        float heat = 1-smoothstep(0,0.057,t);
        float ember = smoothstep(0.62,0.87,Noise(p*23+seed)+0.12*(grain-0.5));
        float hot = heat*(0.09*grain+ember*(0.77+0.23*sin(Time*13+grain*26)));
        return float4((float3(0.057,0.031,0.022)+float3(0.81,0.32,0.055)*hot)*soot,soot*0.91);
    }
    if (i.Color.g < 0.75)
    {
        float growth = smoothstep(0,0.055,t);
        float frost = (1-smoothstep(0.14,0.52+0.38*growth,edge+0.28*t))*fade;
        float2 crystal = p*11+grain*2.6;
        float vein = pow(abs(cos(crystal.x+crystal.y)*sin(1.6*crystal.y)),4);
        float a = frost*(0.34+0.42*grain+0.21*vein);
        return float4(lerp(float3(0.32,0.51,0.61),float3(0.85,0.97,1),saturate(vein+grain*0.6))*a,a);
    }
    float pulse = floor(Time*19)+seed;
    float x = p.x + (Noise(float2(p.y*6,pulse))-0.5)*0.5 + (grain-0.5)*0.29;
    float fork = abs(p.y+x*0.63+grain*0.45-0.18)+max(-x,0);
    float dist = min(abs(x),fork);
    float a = (1-smoothstep(0.017,0.076,dist))*(1-smoothstep(0.28,0.92,r))*(1-t)*fade;
    return float4(float3(0.68,0.86,1)*a,a);
}
technique Wall { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL WallPS(); } };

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

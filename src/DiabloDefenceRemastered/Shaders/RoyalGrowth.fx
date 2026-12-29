// 왕묘를 침식한 촉수의 젖은 살결. TentacleMesh가 만든 3D 관에 구운 살결을 입히고 점막은 그 위를 느리게 흐른다.
// Skin·Ground·Normal: 배경 촉수의 색·바닥 y·법선 패스. Body*: 유닛보다 나중에 그리는 왕의 촉수. 바닥 y 버퍼와 견줘 앞에 선 유닛 뒤로 들어간다.
// 왕의 촉수는 2D 몸 그림 옆에 붙으므로 그 그림에서 뽑은 네 살색으로 칠한다(Paint). Glow: 몸에 얹은 가산 덧칠을 똑같이 얹는다. Frost·Burn·Flame: 몸의 서리와 화상(RimLight.fx)을 이어 붙인다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform; // 카메라 공간(화면 x, y, 앞쪽 깊이) → 클립. 깊이는 3D 방과 같은 값이 나온다
float2 Camera, ViewSize;
float Time;
float3 Flesh[4];          // 몸 그림의 살색. 어두운 골 → 밝은 살
float3 Tint;              // Body: 몸에 곱한 색. Glow: 몸에 더한 색
float2 Life;              // 적의 최소 밝기를 받는 정도, 유닛 법선(쓰러지면 시체처럼 바닥의 빛을 받는다)
float4 Seam;              // 혹의 자리(월드 px)와 뿌리가 녹아드는 안팎 반지름. 눈이 열리면 그 둘레에서 돋아난다
float Frost;              // 몸에 쌓인 서리. 1이면 뿌리부터 끝까지 덮는다
float4 Fire;              // 몸 화상의 기준점(월드 px), 씨앗, 세기
float FlameReach;         // 불꽃이 살 위로 솟는 높이(월드 px)
float Soot;               // 검댕의 짙기
float Low;                // 1 이면 사람 키 아래를 어둡게 한다. 벽을 덮은 촉수가 그 앞에서 솟는 공격의 촉수와 섞이지 않게 한다
texture SkinTexture;
sampler2D SkinSampler : register(s0) = sampler_state
{
    Texture = <SkinTexture>;
    MinFilter = Anisotropic; MagFilter = Linear; MipFilter = Linear; MaxAnisotropy = 4;
    AddressU = Wrap; AddressV = Wrap;
};
texture GroundTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

// 몸의 화상과 같은 화염 주문의 입체 잡음.
texture3D NoiseVolume;
sampler3D NoiseSampler : register(s2) = sampler_state
{
    Texture = <NoiseVolume>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Wrap; AddressV = Wrap; AddressW = Wrap;
};

struct VSIn
{
    float3 Position : POSITION0;
    float3 Normal : NORMAL0;
    float2 Skin : TEXCOORD0;
    float3 Tangent : TEXCOORD1;
    float4 Data : TEXCOORD2;
};
struct VSOut
{
    float4 Position : SV_POSITION;
    float3 World : TEXCOORD0;   // 화면 x, y, 바닥 y
    float3 Normal : TEXCOORD1;
    float3 Tangent : TEXCOORD2;
    float2 Skin : TEXCOORD3;
    float4 Data : TEXCOORD4;    // 뿌리→끝(2 = 점액, 4 = 그림자), 불투명도, 속불(점액이면 액적 자리), 독
};

VSOut MainVS(VSIn i)
{
    VSOut o;
    o.Position = mul(float4(i.Position, 1), MatrixTransform);
    o.World = float3(i.Position.xy, .4330127 * i.Position.z + .25 * i.Position.y);
    o.Normal = i.Normal;
    o.Tangent = i.Tangent;
    o.Skin = i.Skin;
    o.Data = i.Data;
    return o;
}

// 살결의 굴곡까지 넣은 법선. skin = (살빛, 빨판 구멍)
float3 Membrane(VSOut i, out float2 skin, out float wet)
{
    float3 n = normalize(i.Normal);
    float3 t = normalize(i.Tangent - n * dot(n, i.Tangent));
    float3 b = cross(t, n);
    float q = i.Skin.x, v = i.Skin.y;
    float4 detail = tex2D(SkinSampler, float2(q * .1591549, v));
    skin = detail.ba;
    // 타일 한 장보다 길게 흔들리는 얼룩. 살결이 되풀이되는 것을 감춘다.
    float blotch = sin(q * .71 + 1.9 * sin(q * .23 + 3 * v)) * sin(q * .37 - 6.283185 * v + 1.3);
    skin.x = saturate(skin.x + .13 * blotch - .05);
    float2 slope = detail.rg * 2 - 1;
    n = normalize(n + 1.15 * (t * slope.x + b * slope.y));
    float flow = .9 * q - 1.55 * Time + 2 * sin(6.283185 * v + .4 * q);
    wet = saturate(.46 + .27 * sin(flow) + .16 * sin(2.3 * q + 9 * v) + .30 * skin.x) * (1 - skin.y);
    return n;
}

float4 Shade(VSOut i)
{
    float opacity = i.Data.y;
    if (i.Data.x > 3)
    {
        float edge = 1 - i.Skin.y * i.Skin.y;
        return float4(0, 0, 0, opacity * edge * edge);
    }
    if (i.Data.x > 1.5)
    {
        float v = i.Skin.y;
        float glint = 1 - smoothstep(.0, .09, abs(i.Skin.x - i.Data.z));
        float filament = 1 - smoothstep(.0, .72, abs(v + .23));
        float alpha = opacity * (.36 + .4 * filament + .19 * glint) * (1 - smoothstep(.64, 1, abs(v)));
        return float4(float3(.43,.17,.15) + float3(.52,.55,.5) * filament * (.72 + glint), 1) * alpha;
    }
    float2 skin;
    float wet;
    float3 n = Membrane(i, skin, wet);
    float3 meat = lerp(float3(.078,.011,.053), float3(.46,.135,.18), saturate(1.53 * skin.x));
    meat = lerp(meat, float3(.73,.45,.42), smoothstep(.58, 1, skin.x));
    // 힘이 들어가면 피가 몰린다. 독주머니는 얇은 막 너머로 비친다.
    meat = lerp(meat, meat * float3(1.5, .92, .8) + float3(.05, 0, 0), i.Data.z);
    meat = lerp(meat, float3(.52,.60,.16), .85 * i.Data.w);
    float light = saturate(dot(n, float3(-.32, -.62, .716)));
    float glaze = saturate(dot(n, float3(-.29, -.51, .809)));
    float rim = pow(1 - saturate(n.z), 3) * saturate(.4 - n.y);
    float shine = (.15 * pow(glaze, 9) + .96 * pow(glaze, 68) + .42 * rim) * (.12 + wet);
    // 얇은 점막의 반대쪽 가장자리에도 끊어지는 반사광을 남긴다.
    float film = saturate(dot(n, float3(.66, -.22, .718)));
    shine += .5 * pow(film, 46) * wet;
    float down = Low * (1 - smoothstep(30, 112, i.World.z - i.World.y));
    meat = lerp(meat, dot(meat, float3(.30, .59, .11)) * float3(1.02, .52, .92), .74 * down) * (1 - .52 * down);
    shine *= 1 - .72 * down;
    float3 color = meat * (.24 + .27 * saturate(n.z) + .55 * light);
    color += float3(.53, .86, 1) * shine;
    color *= 1 - .84 * skin.y;
    // 살에서 돋아난 뿌리 둘레는 그늘진다.
    color *= .5 + .5 * smoothstep(-.02, .11, i.Data.x);
    return float4(color, 1) * opacity;
}

float4 SkinPS(VSOut i) : COLOR0 { return Shade(i); }

// 바닥 y 버퍼에는 방과 유닛, 촉수 자신이 찍혀 있다. 더 앞에 선 것이 있는 픽셀은 버린다.
void Occlude(float3 world)
{
    float4 g = tex2D(GroundSampler, (world.xy - Camera) / ViewSize);
    float front = (g.r * 65280 + g.g * 255) / 16 - 512 + Camera.y;
    clip(g.a > .5 ? world.z + 1.5 - front : 1);
}
void Behind(VSOut i) { Occlude(i.World); }

// 그림의 살. 빛은 왼쪽 위에서 오고, 붓으로 두른 듯 가장자리가 어둡고, 번들거리지 않는다.
float4 Paint(VSOut i)
{
    float2 skin;
    float wet;
    float3 n = Membrane(i, skin, wet);
    float round = saturate(normalize(i.Normal).z);
    float light = saturate(dot(n, float3(-.40, -.68, .615)));
    // 등을 보일 때는 카메라 쪽으로 휘어 아랫면이 보인다. 바닥에서 되비친 빛이 없으면 그림에 없는 검정이 된다.
    light = max(light, .60 * saturate(dot(n, float3(0, .72, .69))));
    // 몸을 두르는 얕은 마디. 고르지 않게 흔들린다.
    float ring = sin(2.6 * i.Skin.x + 1.1 * sin(6.283185 * i.Skin.y + .7 * i.Skin.x));
    float tone = -.06 + .86 * light + .16 * round + .44 * (skin.x - .42) + .07 * ring - (.24 + .3 * i.Data.z) * skin.y;
    tone -= .46 * pow(1 - round, 2.4);
    // 혹에서 갈라져 나온 자리는 그늘진다.
    tone -= .20 * (1 - smoothstep(.05, .13, i.Data.x));
    float3 meat = lerp(.42 * Flesh[0], Flesh[0], saturate(tone / .10));
    meat = lerp(meat, Flesh[1], saturate((tone - .10) / .17));
    meat = lerp(meat, Flesh[2], saturate((tone - .27) / .22));
    meat = lerp(meat, Flesh[3], saturate((tone - .49) / .28));
    meat += float3(.20, .17, .14) * pow(light, 9) * (.35 + .65 * wet);
    // 힘이 들어가면 피가 몰린다. 독주머니는 얇은 막 너머로 비친다.
    meat = lerp(meat, meat * float3(1.04, .89, .86), i.Data.z);
    meat = lerp(meat, float3(.52, .60, .16) * (.35 + .75 * tone), .85 * i.Data.w);
    // 등을 보일 때는 뿌리가 그림 위에 놓인다. 살결을 따라 고르지 않게 혹에 녹아든다.
    float seam = max(smoothstep(Seam.z, Seam.w, length((i.World.xy - Seam.xy) * float2(1, 1.08)) + 5 * (skin.x - .5)), smoothstep(.22, .30, i.Data.x));
    return float4(meat, i.Data.y * seam);
}

float4 BodyPS(VSOut i) : COLOR0
{
    Behind(i);
    float4 c = Paint(i);
    return float4(c.rgb * Tint * c.a, c.a);
}

float4 GlowPS(VSOut i) : COLOR0
{
    Behind(i);
    float4 c = Paint(i);
    return float4(c.rgb * Tint, c.a);
}

float HashCell(float2 p)
{
    float3 h = frac(float3(p.xyx) * float3(.1031, .11369, .13787));
    h += dot(h, h.yzx + 19.19);
    return frac((h.x + h.y) * h.z);
}

// 몸과 같은 결정면. 몸은 발에서 어깨로 차오르므로 촉수는 어깨가 덮인 뒤에 뿌리에서 끝으로 번진다.
float4 FrostPS(VSOut i) : COLOR0
{
    Behind(i);
    float4 c = Paint(i);
    float3 n = normalize(i.Normal);
    float2 p = float2(i.Skin.x, 6.283185 * i.Skin.y) * .62 + 3.7;
    float2 plane = float2(p.x + p.y * .61, p.y - p.x * .45);
    plane += .20 * sin(p.yx * 3.1 + p * 1.7) + .075 * sin(p * 7.7 - p.yx * 4.1);
    float2 f = frac(plane);
    float face = HashCell(floor(plane));
    float diagonal = abs(f.x + (face < .5 ? f.y : 1 - f.y) - 1);
    float reach = saturate((Frost - .60) / .36) * 1.2;
    float ice = saturate((reach - i.Data.x + (face - .5) * .16) * 9) * step(.001, reach);
    float edge = saturate(dot(n, float3(-.66, -.75, 0))) * smoothstep(.45, .95, 1 - n.z);
    float glint = saturate(1 - diagonal * 12);
    float3 light = float3(.07, .28, .43) * (.3 + face * .52) + float3(.44, .76, .98) * (edge * .58 + glint * face * .52);
    return float4(light * ice * c.a, 1);
}

// 몸과 같은 자리에서 같은 불길이 흐른다(RimLight.fx의 Smoulder).
float3 Blaze(float2 world)
{
    float3 flow = float3((world - Fire.xy) * float2(.030, .012), Time * .31) + Fire.z * 7.9;
    flow.y += Time * .46;
    float3 curl = tex3Dlod(NoiseSampler, float4(flow, 0)).rgb - .5;
    return tex3Dlod(NoiseSampler, float4(flow + curl * .23, 0)).rgb;
}

// 살은 검게 그을고 주름과 빨판 속이 달아오른다. 숯불은 살결에 붙어 촉수와 함께 휜다.
float4 BurnPS(VSOut i) : COLOR0
{
    Behind(i);
    float4 c = Paint(i);
    float2 detail = tex2D(SkinSampler, float2(i.Skin.x * .1591549, i.Skin.y)).ba;
    float3 coal = tex3Dlod(NoiseSampler, float4(i.Skin.x * .095, i.Skin.y, Time * .062 + Fire.z * 3.7, 0)).rgb;
    float heat = (coal.r * .69 + coal.g * .31) * .46 + dot(Blaze(i.World.xy), float3(.21, .21, .12));
    float glow = smoothstep(.50, .74, heat);
    float hot = smoothstep(.59, .75, heat + (coal.b - .5) * .17);
    float skin = dot(c.rgb * Tint, float3(.33, .54, .13));
    float crease = saturate(smoothstep(.42, .16, detail.x) + .8 * detail.y);
    float seam = crease * (.22 + 1.15 * smoothstep(.42, .62, heat));
    float3 light = float3(.53, .060, .004) * glow * (.35 + 1.40 * skin)
                 + .28 * (float3(.88, .17, .010) * seam + float3(.42, .40, .07) * seam * seam * seam)
                 + (float3(.90, .34, .018) * hot + float3(.25, .46, .13) * hot * hot * hot) * (.53 + .63 * skin);
    float scorch = lerp(.1, 1, smoothstep(.42, .58, coal.b * .6 + coal.g * .4));
    return float4(light, Soot * scorch * (1 - .45 * hot)) * (c.a * Fire.w);
}

struct FlameOut
{
    float4 Position : SV_POSITION;
    float4 World : TEXCOORD0;   // 화면 x, y, 바닥 y, 살에서 솟은 높이(0..1)
    float2 Data : TEXCOORD1;    // 뿌리→끝, 불투명도
};

// 관의 윗면을 위로 끌어 올린 얇은 장막에 불꽃을 그린다.
FlameOut FlameVS(VSIn i)
{
    FlameOut o;
    float up = smoothstep(0, .92, -normalize(i.Normal).y);
    float2 at = i.Position.xy - float2(0, FlameReach * up);
    o.Position = mul(float4(at, i.Position.z, 1), MatrixTransform);
    o.World = float4(at, .4330127 * i.Position.z + .25 * i.Position.y, up);
    o.Data = i.Data.xy;
    return o;
}

float4 FlamePS(FlameOut i) : COLOR0
{
    clip(1.5 - i.Data.x);
    Occlude(i.World.xyz);
    float height = i.World.w;
    float3 fire = Blaze(i.World.xy);
    float lick = dot(fire, float3(.46, .36, .18)) - lerp(.40, .69, height);
    float3 light = float3(.58, .070, .004) * smoothstep(0, .10, lick) + float3(.44, .34, .025) * smoothstep(.05, .19, lick)
                 + float3(.08, .36, .17) * smoothstep(.15, .31, lick);
    // 센 불만 군데군데 남기고, 가는 끝에서는 불도 잦아든다.
    light *= .8 * smoothstep(.50, .62, dot(fire, float3(.39, .39, .22))) * saturate((.96 - height) * 7) * smoothstep(.01, .16, height) * smoothstep(1, .8, i.Data.x);
    return float4(light * i.Data.y * Fire.w, 1);
}

float4 Ground(VSOut i)
{
    clip(min(1.5 - i.Data.x, i.Data.y - .5));
    float v = clamp((i.World.z - Camera.y + 512) * 16, 0, 65535);
    float hi = floor(v / 256);
    return float4(hi / 255, (v - hi * 256) / 255, 0, 1);
}

float4 GroundPS(VSOut i) : COLOR0 { return Ground(i); }
float4 BodyGroundPS(VSOut i) : COLOR0
{
    Behind(i);
    return Ground(i);
}

float4 Lit(float3 n, float rough)
{
    float3 world = float3(n.x, .5 * n.y + .8660254 * n.z, .5 * n.z - .8660254 * n.y);
    return float4(.5 + world * .25, rough);
}

float4 Facing(VSOut i)
{
    clip(min(1.5 - i.Data.x, i.Data.y - .5));
    float2 skin;
    float wet;
    float3 n = Membrane(i, skin, wet);
    // LightAdd의 감싸는 조명 규약. 점액이 모인 부분만 거칠기가 낮아진다.
    return Lit(n, .86 - .16 * wet);
}

float4 NormalPS(VSOut i) : COLOR0 { return Facing(i); }
float4 BodyNormalPS(VSOut i) : COLOR0
{
    Behind(i);
    clip(min(1.5 - i.Data.x, i.Data.y - .5));
    float2 skin;
    float wet;
    float3 n = Membrane(i, skin, wet);
    // 몸 그림은 대부분 카메라를 향한 면으로 빛을 받는다. 둥근 관도 절반쯤 맞춰야 같은 조명에서 같은 밝기가 된다.
    // 아랫면도 바닥의 빛을 받는다. 그대로 두면 등을 보일 때 뿌리만 검게 꺼진다.
    n.y = min(n.y, .3 * n.y);
    return Lit(normalize(n + float3(0, 0, .9)), .9) * Life.y;
}

// 적의 최소 밝기를 받을 자리(LightRenderer ④).
float4 MaskPS(VSOut i) : COLOR0
{
    Behind(i);
    return i.Data.y * Life.x;
}

technique Skin
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL SkinPS();
    }
};
technique Ground
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL GroundPS();
    }
};
technique Normal
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL NormalPS();
    }
};
technique Body
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL BodyPS();
    }
};
technique Glow
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL GlowPS();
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
technique Burn
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL BurnPS();
    }
};
technique Flame
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL FlameVS();
        PixelShader = compile PS_SHADERMODEL FlamePS();
    }
};
technique BodyGround
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL BodyGroundPS();
    }
};
technique BodyNormal
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL BodyNormalPS();
    }
};
technique Mask
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MaskPS();
    }
};

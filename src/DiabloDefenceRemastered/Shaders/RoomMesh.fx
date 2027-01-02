// 방 메시 그리기(2026-11-22 실시간 3D 배경 시험판). 정점 = Blender 좌표(X = Tx, Y = −Ty, Z = 위, 단위 = 하위 칸).
// 화면(월드 px)은 게임 등각 공식 그대로: x = 32N + 32(Tx − Ty), y = (H + 16) + 16(Tx + Ty) − Z × 39.19(= K × cos30, K = 64/√2).
// 깊이 = 시선 방향 거리 D = −0.6124(Tx + Ty) − 0.5 Z(크면 멂)를 DepthMin..+1/DepthInv 로 0..1 — 스프라이트(SpriteNoShadow.fx)도 같은 D.
//  Color : 색 질감 × 재질 색(빛은 빛 지도가 곱함)
//  Ground: 벽 픽셀(Z > 0.03)에 "서 있는 바닥 y"(ShaderLight 바닥 y 버퍼 부호화), 바닥 픽셀은 0(빛이 픽셀 자리를 바닥으로 씀)
//  Normal: 법선(질감 법선 포함)을 빛 틀(화면 오른쪽·화면 아래 바닥·위)로 RGB = n × 0.5 + 0.5, A = 1
// 가림 걷기(2026-11-24 "주인공을 가리는 벽 반투명"): 주인공보다 앞(Tx + Ty 가 큼)에 선 벽·기둥 픽셀 중 주인공 몸 둘레 타원 안을 4×4 격자 무늬로 걸러 낸다.
//  모든 패스가 같은 대상 픽셀 무늬로 걸러 빛 버퍼(바닥 y·법선)도 뒤의 바닥·주인공 것이 된다. 걸러 낸 자리는 깊이도 안 써서 유닛이 비친다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 ToClip;      // 월드 px → 클립
float IsoN;           // 하위 칸 수 N
float IsoH16;         // H + 16
float CameraY;        // 바닥 y 부호화(ShaderLight.Encode 와 같음)
float4 MatColor;
float SealRed;
float3 Rupture; // 첫 전환 뒤 지난 시간, 침식 강도, 마지막 페이즈의 침식
texture Veins;
sampler2D VeinSampler = sampler_state
{
    Texture = <Veins>;
    MinFilter = Linear; MagFilter = Linear; AddressU = Clamp; AddressV = Clamp;
};
float HasDiffuse;
float HasNormal;
float NormalStrength;
float NormalLength;   // 법선 패스에 적는 법선 길이 — 1 = 보통, 0.75 = 앞 두 변 벽 front 표시(LightAdd 가 감싸는 빛으로 비춤, 2026-12-03 — 예전엔 알파 0 "법선 없음")
float4 Roughness;     // 홈·닳은 면 거칠기, 질감 밝기의 하한·상한
float Wet;            // 1 = 젖은 바닥 얼룩
float Rubble;         // 무너진 벽돌 더미와 낱돌
float SealRim;        // 왕묘 중앙 문장을 둘러싼 받침돌
float Weather;        // 1 석재, 2 주철, 3 숯, 4 궁륭, 5 천사상, 6 석관, 7 금장, 8 직물, 9 문장
float3 Braziers[6];   // 화로 중심 xy, 점화 세기
float SurfaceTime;
float FloorIndex;
float Swing;
float Writhe;         // 벽과 바닥을 파고든 뿌리(briar)가 꿈틀거리는 폭(하위 칸), 0 = 끔
float ParallaxScale;  // 바닥 입체감(패럴랙스) 깊이 — 질감 UV 단위(0 = 끔). 2026-11-29
float2 ParallaxRange; // 색 질감 밝기 → 높이: x 이하 = 가장 깊음(틈), y 이상 = 돌 윗면
float3 CutPos;        // 주인공 발(월드 px x, y), z = 켜짐(1)
float CutLift;        // 주인공이 올라선 높이(하위 칸)
float3 CutPx;         // 대상 픽셀 = (월드 px − (x, y)) × z — 카메라 왼쪽 위·렌더 배율
#define CUT_RX 74.0   // 몸 둘레 타원 반지름(월드 px)
#define CUT_RY 92.0
#define CUT_UP 40.0   // 타원 가운데 = 발에서 위로
#define CUT_MAX 0.78  // 가장 많이 걷는 몫(남은 몫이 벽 윤곽)

texture DiffuseTexture;
sampler2D DiffuseSampler = sampler_state
{
    Texture = <DiffuseTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Wrap; AddressV = Wrap;
};
texture NormalTexture;
sampler2D NormalSampler = sampler_state
{
    Texture = <NormalTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Wrap; AddressV = Wrap;
};

texture WearTexture;
sampler2D WearSampler = sampler_state
{
    Texture = <WearTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Wrap; AddressV = Wrap;
};

texture FlakeTexture;
sampler2D FlakeSampler = sampler_state
{
    Texture = <FlakeTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Wrap; AddressV = Wrap;
};

// ── 바깥 방(숲·섬, tools/Room3D/wild.py). 재질 색의 w = 채도, Roughness.x = 재질 거칠기, 접선 w 의 절댓값 = 미리 구운 주변광 가림.
float Sway;           // 바람에 흔들리는 폭(가지·줄기), 0 = 끔
float Flutter;        // 담쟁이와 사이프러스 잎이 바람에 떠는 폭(하위 칸), 0 = 끔
float Rain;           // 비 온 뒤 포석에 고인 물의 양(sky.json 의 wet), 0 = 마른 바닥
float3 Warmth;        // 불가에서 돌이 마르는 자리: Tx, Ty, 반경
float2 Bend;          // 풀과 덤불: x = 바람에 눕는 폭(0 = 끔), y = 1 이면 접선 x 가 뿌리에서 잰 높이, 0 이면 z 를 그대로 쓴다
float4 Walkers[6];    // 풀을 헤치고 지나가는 이들: Tx, Ty, 세기

// 돌풍(0~1). ForestWind.Gust 와 같은 식이다.
static const float2 WindWay = float2(0.8762159, -0.4819187);
float Gust(float2 p)
{
    float a = dot(p, WindWay)*.30 - SurfaceTime*1.15, b = (p.y*WindWay.x - p.x*WindWay.y)*.23;
    float v = .5 + .5*sin(a + 1.4*sin(a*.37 + b));
    return v*v*v*(.55 + .45*sin(SurfaceTime*.21 + b*.3));
}
texture Diffuse2;     // 땅의 둘째 질감(흙) — 첫째는 낙엽
sampler2D Diffuse2Sampler = sampler_state
{
    Texture = <Diffuse2>; MinFilter = Anisotropic; MagFilter = Linear; MipFilter = Linear; MaxAnisotropy = 8; AddressU = Wrap; AddressV = Wrap;
};
texture Normal2;
sampler2D Normal2Sampler = sampler_state
{
    Texture = <Normal2>; MinFilter = Anisotropic; MagFilter = Linear; MipFilter = Linear; MaxAnisotropy = 8; AddressU = Wrap; AddressV = Wrap;
};

struct VSIn
{
    float3 Pos : POSITION0;
    float3 Nrm : NORMAL0;
    float4 Tan : TANGENT0;
    float2 UV : TEXCOORD0;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float2 UV : TEXCOORD0;
    float3 Nrm : TEXCOORD1;
    float4 Tan : TEXCOORD2;
    float3 Iso : TEXCOORD3;   // (Tx, Ty, Z)
    float3 Rest : TEXCOORD4;  // 석관은 흔들기 전 위치, 포석은 팬 깊이·모따기·바닥 마스크
};

VSOut MainVS(VSIn i)
{
    VSOut o;
    float tx = i.Pos.x;
    float ty = -i.Pos.y;
    float z = i.Pos.z;
    o.Rest = float3(tx,ty,z);
    // 고정쇠를 축으로 아래쪽만 흔든다. 세 패스에서 같은 변위를 쓴다.
    if (Swing > .5)
    {
        float sway = .041*sin(SurfaceTime*1.08)*max(0,3.01-z);
        if (tx < ty) ty += sway;
        else tx -= sway;
    }
    // 뿌리는 줄기를 따라 물결이 흐르고, 부푼 마디가 끝 쪽으로 밀려 내려간다.
    if (Writhe > 0)
    {
        float2 wave = float2(sin(ty*1.9 + z*2.3 - SurfaceTime*1.27), sin(tx*1.7 - z*2.6 + SurfaceTime*1.06 + 1.9))
                    + .43*float2(sin(ty*4.3 - z*3.7 + SurfaceTime*1.93), sin(tx*3.9 + z*4.4 - SurfaceTime*1.71));
        float gulp = pow(saturate(sin(z*2.7 + (tx+ty)*1.3 + SurfaceTime*2.1)), 3);
        tx += Writhe*(wave.x + .46*gulp*i.Nrm.x);
        ty += Writhe*(wave.y - .46*gulp*i.Nrm.y);
    }
    if (Sway > 0)
    {
        float reach = max(0, z - 1.2), at = tx*.21 + ty*.17;
        tx += Sway*reach*(sin(SurfaceTime*.7 + at) + .35*sin(SurfaceTime*1.9 + at*3.1));
        ty += Sway*reach*(.7*sin(SurfaceTime*.53 + at*1.3) + .3*sin(SurfaceTime*2.3 + at*2.7));
    }
    if (Flutter > 0)
    {
        // 잎은 붙은 면에서 살짝 떴다가 가라앉는다. 돌풍이 지나는 자리부터 차례로 크게 떤다
        float beat = sin(SurfaceTime*5.1 + tx*7.3 + ty*5.7 + z*8.9) + .5*sin(SurfaceTime*8.7 - tx*11.0 + ty*9.4 + z*5.1);
        float2 stir = (i.Nrm.xy*float2(1,-1)*.7 + WindWay*.5)*Flutter*(.22 + 1.5*Gust(float2(tx, ty)))*beat;
        tx += stir.x;
        ty += stir.y;
    }
    if (Bend.x > 0)
    {
        // 돌풍이 지나는 쪽으로 눕고, 끝은 저마다 다른 박자로 떤다
        float h = clamp(Bend.y > .5 ? i.Tan.x : z, 0, 1.5), g = Gust(float2(tx, ty));
        float2 lean = WindWay*(h*(.05 + .50*g + .035*sin(SurfaceTime*1.7 + tx*.8 + ty*.6)));
        lean += float2(sin(SurfaceTime*7.3 + tx*9.1 + ty*4.3), cos(SurfaceTime*6.1 + ty*8.7 - tx*3.9))*(h*(.018 + .075*g));
        lean *= Bend.x;
        float press = 0;
        if (Bend.y > .5)
        {
            // 발밑의 풀은 눌리고 둘레는 살짝 벌어진다. 미는 힘이 한가운데에서 0 이라 한 포기가 양쪽으로 찢어지지 않는다
            for (int k = 0; k < 6; k++)
            {
                float2 off = float2(tx, ty) - Walkers[k].xy;
                float near = saturate(1 - dot(off, off)/.36);
                near *= near*Walkers[k].z;
                lean += off*(h*.55*near);
                press = max(press, near);
            }
        }
        tx += lean.x;
        ty += lean.y;
        z -= dot(lean, lean)*.55/max(h, .1) + h*.55*press;
    }
    float sx = 32.0 * IsoN + 32.0 * (tx - ty);
    float sy = IsoH16 + 16.0 * (tx + ty) - 39.1918 * z;
    // 깊이 0..1 을 입력 z 로 넣고 z 를 그대로 통과시키는 직교 행렬로 곱한다(클립 z 를 곱한 뒤 덮어쓰지 않음). 범위는 N 으로 — RoomMeshRenderer.DepthRange 와 같은 식
    float dmin = -0.6123724 * (2.0 * IsoN + 2.0) - 3.0;
    float dinv = 1.0 / (0.6123724 * 2.0 + 1.0 - dmin);
    float d = -0.6123724 * (tx + ty) - 0.5 * z;
    o.Position = mul(float4(sx, sy, saturate((d - dmin) * dinv), 1), ToClip);
    o.UV = float2(i.UV.x, 1.0 - i.UV.y);
    o.Nrm = i.Nrm;
    o.Tan = i.Tan;
    o.Iso = float3(tx, ty, z);
    return o;
}

// 4×4 순서 무늬(0..15/16) — b2(x, y) = (2x + 3y) mod 4 를 아래·위 비트로 겹침
float Bayer4(float2 p)
{
    float2 lo = fmod(p, 2.0);
    float2 hi = fmod(floor(p * 0.5), 2.0);
    return (fmod(2.0 * lo.x + 3.0 * lo.y, 4.0) * 4.0 + fmod(2.0 * hi.x + 3.0 * hi.y, 4.0) + 0.5) / 16.0;
}

void Cutaway(float3 iso)
{
    // 왕좌 등받이와 좌판에 같은 균열을 내고 세 패스에서 함께 걷어 낸다.
    if (Rupture.y > 0 && abs(iso.x-(IsoN-1)*.5)<.85 && abs(iso.y)<.55 && iso.z > .25 && iso.z < 2.64)
    {
        float crack = iso.x-(IsoN-1)*.5 + .083*sin(iso.z*11)+.047*sin(iso.z*26);
        clip(abs(crack)-Rupture.y*(.044+iso.z*.064));
    }
    if (CutPos.z < 0.5 || iso.z < CutLift + 0.25) return;
    float sx = 32.0 * IsoN + 32.0 * (iso.x - iso.y);
    float sy = IsoH16 + 16.0 * (iso.x + iso.y) - 39.1918 * iso.z;
    float heroSum = (CutPos.y - IsoH16) / 16.0;
    float front = smoothstep(0.15, 0.9, iso.x + iso.y - heroSum);
    float r = length(float2((sx - CutPos.x) / CUT_RX, (sy - CutPos.y + CUT_UP + 39.1918 * CutLift) / CUT_RY));
    float fade = front * (1.0 - smoothstep(0.65, 1.0, r)) * CUT_MAX;
    if (fade <= 0.0) return;
    float2 px = floor((float2(sx, sy) - CutPx.xy) * CutPx.z);
    clip(Bayer4(px) - fade);
}

// 바닥 입체감(2026-11-29 사용자 "돌바닥 틈과 요철이 실제로 파인 것처럼"): 패럴랙스 오클루전 매핑.
// 높이 = 색 질감 밝기(돌 틈·줄눈은 어둡고 돌 윗면은 밝다 — 따로 높이 질감 없이). 흐린 밉(1.6)으로 읽어 결이 아니라 덩어리 높이만(1·12층은 틈 가장자리가 계단처럼 들쭉날쭉).
// 시선 = 등각 카메라 쪽(블렌더 좌표 (0.612, −0.612, 0.5) — 화면 공식에서 자리가 안 바뀌는 방향). 바닥(법선이 위)만, 깊이 0(윗면)에서 1(틈 바닥)까지
// PARALLAX_STEPS 층을 시선 반대로 내려가며 높이 지도와 만나는 자리를 찾고 앞뒤 층을 선형 보간한다. 색·법선 패스가 같은 UV 를 써 빛·그림자도 파인 자리에 맞는다.
#define PARALLAX_STEPS 20
float ParallaxDepth(float2 uv)
{
    float3 c = tex2Dlod(DiffuseSampler, float4(uv, 0, 1.6)).rgb;
    return 1.0 - smoothstep(ParallaxRange.x, ParallaxRange.y, dot(c, float3(0.299, 0.587, 0.114)));
}

float2 ParallaxUV(VSOut i)
{
    float2 uv = i.UV;
    if (ParallaxScale <= 0.0 || HasDiffuse < 0.5) return uv;
    float3 n = normalize(i.Nrm);
    if (n.z < 0.9) return uv;
    float3 t = normalize(i.Tan.xyz - n * dot(i.Tan.xyz, n));
    float3 b = cross(n, t) * i.Tan.w;
    float3 v = float3(0.6123724, -0.6123724, 0.5);
    float3 vt = float3(dot(v, t), dot(v, b), dot(v, n));
    float2 p = vt.xy / max(vt.z, 0.2) * ParallaxScale;
    p.y = -p.y;   // 셰이더 UV 는 v 를 뒤집어 쓴다(MainVS)
    float2 duv = p / PARALLAX_STEPS;
    float dl = 1.0 / PARALLAX_STEPS;
    float layer = 0.0;
    float depth = ParallaxDepth(uv);
    float prevDepth = depth;
    [loop] for (int k = 0; k < PARALLAX_STEPS; k++)
    {
        if (layer >= depth) break;
        prevDepth = depth;
        uv -= duv;
        layer += dl;
        depth = ParallaxDepth(uv);
    }
    float after = depth - layer;
    float before = prevDepth - (layer - dl);
    float w = after / min(after - before, -1e-4);
    return lerp(uv, uv + duv, saturate(w));
}

// 낱돌마다 방향과 시작점이 다른 UV에 앞벽의 박리 무늬를 작은 크기로 겹친다.
float FlakeHeight(float2 uv)
{
    return dot(tex2D(FlakeSampler, uv).rgb, float3(.30,.59,.11));
}

float3 WeatheredRock(float3 color, float2 uv, float3 p, float up)
{
    float2 st = uv * 1.67;
    float flake = FlakeHeight(st);
    float3 grit = tex2D(WearSampler, uv * 1.16 + .17).rgb;
    // 돌마다 광물색과 깨진 면을 달리하고, 바닥에서 배어 올라온 흙물 자국은 옆 돌까지 잇는다.
    float vein = tex2D(WearSampler, uv * .32 + float2(.27,.61)).b;
    float soil = tex2D(WearSampler, p.xy * .38 + p.z * float2(.29,-.42)).b;
    float low = 1 - smoothstep(.01,.20,p.z + .32*(soil-.5) + .16*(grit.b-.5));
    float pits = 1 - smoothstep(.32,.45,flake + .25*(grit.b-.5));
    float chalk = smoothstep(.44,.57,flake + .24*(grit.b-.5));
    color *= lerp(float3(.83,.86,.91),float3(1.10,1.04,.96),smoothstep(.33,.62,vein));
    color *= clamp(1 + (flake-.435)*2.9,.54,1.36);
    color = lerp(color, float3(.55,.53,.49), chalk*(.30 + .20*saturate(up)));
    float moss = smoothstep(.54,.70,soil + .42*(grit.b-.5) + .12*low);
    color *= lerp(float3(1,1,1),float3(.79,.86,.68),moss);
    color *= lerp(float3(1,1,1),float3(.79,.73,.66),low);
    return color * (1 - .32*pits) * (1 - .74*grit.r);
}

float3 AgedStone(float3 stone, float2 tile)
{
    // 바닥의 반복 UV와 다른 방향·주기로 두 번 읽는다. 방 좌표에 고정해 카메라를 따라 흐르지 않게 한다.
    float2 uv = float2(tile.x + 0.36 * tile.y, tile.y - 0.36 * tile.x) / 17.0;
    float3 wear = tex2D(WearSampler, uv).rgb;
    float3 fine = tex2D(WearSampler, uv.yx * float2(-2.37, 2.37) + 0.31).rgb;
    float patch = wear.b + (fine.b - 0.5) * 0.55;
    float groove = 1.0 - smoothstep(0.25, 0.37, dot(stone, float3(0.30, 0.59, 0.11)));
    // 이끼는 줄눈과 파인 곳에서 번져 나온다. 돌등에는 옅게만 묻는다.
    float moss = smoothstep(0.62, 0.83, patch + 0.24 * groove + 0.22 * (fine.r - 0.3) - 0.03);
    float dust = 1.0 - smoothstep(0.29, 0.45, patch);
    stone = lerp(stone, stone * lerp(float3(0.80, 0.84, 0.66), float3(0.50, 0.58, 0.36), groove), moss);
    stone = lerp(stone, float3(0.48, 0.43, 0.36), dust * 0.36);
    stone *= 1.0 - 0.50 * wear.r - 0.20 * fine.r;
    float stain = wear.g * smoothstep(0.21, 0.57, fine.b);
    return stone * lerp(float3(1, 1, 1), float3(0.76, 0.32, 0.24), stain);
}

float WetHash(float2 cell)
{
    return frac(sin(floor(dot(cell, float2(1271, 3117))) * 0.1) * 43758.5453);
}

// 삼각 격자 꼭짓점에서 뻗는 작은 물결의 기울기. 꼭짓점마다 방향을 바꾸고 경계에서 매끄럽게 잦아든다.
float2 WaveSlope(float2 cell, float2 d)
{
    float3 h = frac(cell.xyx * float3(0.1031,0.1030,0.0973));
    h += dot(h,h.yzx+33.33);
    float2 dir = frac((h.xx+h.yz)*h.zy)*2-1;
    float w = max(0,0.5-dot(d,d));
    return w*w*w*(w*dir-8*dot(d,dir)*d);
}

float2 WaterSlope(float2 p)
{
    float2 cell = floor(p+(p.x+p.y)*0.3660254);
    float2 d = p-cell+(cell.x+cell.y)*0.2113249;
    float2 next = d.x>d.y ? float2(1,0) : float2(0,1);
    return 22*(WaveSlope(cell,d) + WaveSlope(cell+next,d-next+0.2113249)
               + WaveSlope(cell+1,d-0.5773503));
}

float BasinNoise(float2 q)
{
    float2 c = floor(q);
    float2 t = smoothstep(0,1,frac(q));
    return lerp(lerp(WetHash(c),WetHash(c+float2(1,0)),t.x),
                lerp(WetHash(c+float2(0,1)),WetHash(c+1),t.x),t.y);
}

// 같은 높이와 방 좌표를 색·법선 패스에서 공유한다. 낮은 줄눈에 먼저 고이고 마른 돌등은 남는다.
float WaterFilm(float2 tile, float luma)
{
    float wet = BasinNoise(tile*0.45);
    float detail = BasinNoise(float2(tile.x*1.79+tile.y, tile.y*1.79-tile.x));
    float low = 1-smoothstep(0.315,0.448,luma);
    float level = wet*0.88 + low*0.36 + (detail-0.5)*0.23;
    if (FloorIndex == 2) level += .195;
    else level -= .055;
    return 0.24*smoothstep(0.38,0.69,level) + 0.76*smoothstep(0.58,0.75,level);
}

// 물막이 덮은 만큼 돌결을 눕히고 파문을 얹는다. 서로 다른 방향으로 흐르는 두 크기의 파문이며, 큰 굴곡을 따라 잔물결이 휘고 얕은 곳은 잠잠하다.
float3 Rippled(float3 f, float2 tile, float wetness)
{
    float2 q = float2(tile.x-tile.y,tile.x+tile.y);
    float2 swell = WaterSlope(q*float2(0.93,1.24) + SurfaceTime*float2(0.13,-0.18));
    float2 crossFlow = float2(0.8*q.x+0.6*q.y,0.8*q.y-0.6*q.x);
    float2 fine = WaterSlope(crossFlow*2.62 + 0.24*swell + SurfaceTime*float2(-0.31,0.12));
    float2 slope = (0.083*swell + 0.048*fine)*(0.36+0.64*wetness);
    return normalize(lerp(f,float3(slope,1),wetness*0.89));
}

// 줄눈을 가로질러 이어지는 습기. UV가 돌마다 다르므로 방 좌표에 고정한다.
float3 Patina(float3 p)
{
    float2 wall = float2(p.x-p.y, p.z);
    float3 grain = tex2D(WearSampler, wall*0.24 + (p.x+p.y)*0.035).rgb;
    float streak = tex2D(WearSampler, wall*float2(0.62,0.043)+grain.b*0.022).b;
    float bed = 1-smoothstep(0.08,1.25,p.z+0.55*(grain.b-0.5));
    float wet = smoothstep(0.42,0.71,grain.b*0.60+streak*0.40+bed*0.18);
    float salt = smoothstep(0.55,0.69,streak+0.28*(grain.b-0.5))*(1-wet*0.75);
    return float3(wet,salt,grain.r);
}

// 같은 궁륭을 여러 번 놓아도 물자국과 박리된 면은 벽을 따라 이어진다.
// floor_sculpt.vault의 곡면에서 물러난 깊이로 속돌과 줄눈의 빛을 줄인다.
float4 VaultWear(float3 p)
{
    float h = max(0, p.z - 3.08);
    float relief = min(p.x,p.y) - (.083 + h*(.13 + .098*h));
    float2 st = float2(p.x-p.y, p.z + .46*relief);
    float flake = FlakeHeight(st*.48);
    float face = smoothstep(.31,.57,flake);
    float cavity = 1-smoothstep(-.16,-.002,relief + .10*(flake-.43));
    float drip = tex2D(WearSampler,st*float2(.37,.065)+flake*.031).b;
    float rib = smoothstep(.035,.16,relief);
    float damp = smoothstep(.45,.67,drip + cavity*.11 + .045*(1-face))*(1-.68*rib);
    return float4(face,cavity,damp,rib);
}

// 석회가 벗겨진 면과 흘러내린 물때. 깃마다 끊기는 UV 대신 방 안의 위치를 쓴다.
float3 MournerWear(float3 p, float exposure)
{
    float2 st = float2(p.x-p.y,p.z) + (p.x+p.y)*float2(.18,-.27);
    float flake = FlakeHeight(st*.39);
    float2 grain = tex2D(WearSampler,st*.23).rb;
    float run = tex2D(WearSampler,st*float2(.58,.071)+.03*flake).b;
    float low = 1-smoothstep(.08,.86,p.z+.44*(grain.y-.5));
    float damp = smoothstep(.48,.71,.64*run+.36*grain.y+.14*low+.12*(1-exposure));
    return float3(smoothstep(.27,.62,flake),damp,grain.x);
}

// 문장의 해골에서 번진 핏줄. 지도와 상수는 RoyalRoots 와 같다.
#define VEIN_SPAN 26.0
#define VEIN_REACH 900.0
#define VEIN_FLOW 290.0
#define VEIN_CREEP 330.0
float4 VeinMap(float2 tile)
{
    float2 p = tile-(IsoN-1)*.5;
    // 돌에 박힌 채 조금씩 뒤척인다.
    p += .026*Rupture.y*sin(p.yx*float2(4.3,5.1)+Rupture.x*float2(1.7,-1.3));
    return tex2Dlod(VeinSampler,float4(p/VEIN_SPAN+.5,0,0));
}

// 핏줄의 솟은 높이(0~1). 박동이 지나가는 자리만 굵어진다.
float VeinHeight(float4 seam, out float beat)
{
    float s = seam.g*VEIN_REACH;
    float x = frac((Rupture.x-s/VEIN_FLOW)*.7161972);
    float late = max(0,x-.22);
    beat = smoothstep(0,.07,x)*exp(-6.5*x)+.55*smoothstep(0,.07,late)*exp(-8*late);
    float grown = saturate((Rupture.x*VEIN_CREEP-s)*.02)*saturate(Rupture.y*2);
    float swell = (.92+.72*beat+.30*Rupture.z)*grown;
    float edge = 1-swell*.3846;
    float h = saturate((seam.r-edge)/max(.02,1-edge));
    return sqrt(h*(2-h))*step(.01,grown);
}

float4 PhaseColor(VSOut i, float4 c)
{
    if (SealRed > 0.0)
    {
        // 문장의 금실만 물들인다. 바탕 천과 금속의 닳은 결은 그대로 남긴다.
        float gold = smoothstep(0.035, 0.21, c.r - c.b) * smoothstep(0.08, 0.34, c.r);
        float3 crimson = float3(c.r * 1.62, c.g * 0.075, c.b * 0.19);
        c.rgb = lerp(c.rgb, crimson, gold * SealRed);
    }
    if (Rupture.y > 0 && i.Iso.z < .21 && i.Nrm.z > .5)
    {
        float4 seam = VeinMap(i.Iso.xy);
        float beat;
        float vein = VeinHeight(seam,beat);
        // 밝은 뼈와 금 밑으로는 숨고, 돌 틈과 어두운 바탕에서만 드러난다.
        float bright = dot(c.rgb,float3(.299,.587,.114));
        vein *= lerp(1,.16,smoothstep(.17,.40,bright));
        c.rgb *= 1-Rupture.y*.66*max(seam.b,seam.a*Rupture.z);
        c.rgb *= 1-.5*saturate(vein*3);
        float3 flesh = lerp(float3(.092,.016,.050),float3(.36,.115,.135),vein)*(1+.30*beat);
        c.rgb = lerp(c.rgb,flesh,smoothstep(.06,.42,vein));
    }
    return float4(c.rgb, 1);
}

// weather_coffin의 투영 폭과 봉인 띠 위치. 세로 면에서만 철녹이 빗물을 따라 흐른다.
float3 EffigyColor(float3 c, VSOut i)
{
    float2 st = i.UV*1.8;
    float3 age = MournerWear(i.Rest,abs(i.Tan.w));
    float ripple = tex2D(WearSampler,st*float2(.72,.11)).b;
    float x = abs(st.x+.055*(ripple-.47));
    float band = min(abs(x-.92)*.61,min(abs(x-.29),abs(x-.60)));
    float runoff = 1-smoothstep(.018,.090,band+.061*(age.x-.5));
    float rust = runoff*smoothstep(.29,.62,ripple+.12*age.y)*(1-saturate(abs(i.Nrm.z)));
    c *= lerp(float3(.69,.69,.66),float3(1.07,1.03,.98),age.x);
    c = lerp(c,float3(.51,.475,.415),smoothstep(.65,1,age.x)*.43);
    c *= lerp(float3(1,1,1),float3(.72,.79,.72),age.y);
    c = lerp(c,float3(.282,.179,.111)*(.58+age.x),rust*.57);
    return c * lerp(.18,1,abs(i.Tan.w)) * (1-.73*age.z);
}

// 손이 닿는 중앙과 금실 사이로 드러난 삼베. 벽에 건 천에는 위에서 흘러내린 얼룩을 남긴다.
float3 VelvetColor(float3 c, float2 uv, float2 st, float patch, float flake, float floorCloth)
{
    float trail = 1-smoothstep(.055,.36,abs(uv.x-.49+.27*(patch-.48)));
    float mold = smoothstep(.54,.71,patch+.20*(flake-.44));
    float fray = smoothstep(.52,.72,patch+.155*trail*floorCloth+.24*(flake-.43));
    float threads = tex2D(WearSampler,st*float2(.43,1.81)).b;
    float3 backing = float3(.372,.238,.166)*(.48+threads*.98);
    // 금실 테두리는 헤져도 남는다. 붉은 바탕만 밟힌 자리부터 물이 빠져 핏자국이 아니라 천으로 읽힌다.
    float gold = smoothstep(.0,.035,c.g-.3*c.r);
    float weave = .90 + .20*step(.5,frac(uv.y*61)) * step(.5,frac(uv.x*83));
    float lum = dot(c.rgb,float3(.30,.59,.11));
    c = lerp(c, lum*float3(2.05,1.02,.84), (.30+.26*trail*floorCloth)*(1-gold));
    c = lerp(c, lum*float3(1.16,1.05,.80), .80*gold);
    c *= lerp(float3(1.04,.98,.92)*weave, float3(.80,.80,.80), gold);
    c = lerp(c,float3(.29,.175,.128)*(.48+flake),(.16+.22*trail*floorCloth)*(1-.8*gold));
    c = lerp(c,backing,fray*lerp(.58,.42,gold));
    c *= lerp(float3(1,1,1),float3(.79,.81,.74),mold);
    return c * clamp(.94+1.23*(flake-.42),.57,1.23);
}

// 문장과 청동 테두리에 같은 위치의 금을 내고 그 아래 석판까지 잇는다.
float RoyalFracture(float2 tile)
{
    float2 p = tile-(IsoN-1)*.5;
    float2 uv = float2(tile.x+.36*tile.y,tile.y-.36*tile.x)/17;
    float hair = tex2D(WearSampler,uv).r;
    float chip = tex2D(WearSampler,p*.31).b-.48;
    float2 s = float2(p.x+.48*p.y-1.73,p.y-.27*p.x-2.04);
    s += .084*sin(p.yx*8)+.038*cos(p.yx*21)+.27*chip;
    float fissure = 1-smoothstep(.005,.04,min(abs(s.x),abs(s.y)));
    return max(hair,fissure*smoothstep(1.32,2.48,length(p)));
}

float4 RelicPS(VSOut i) : COLOR0
{
    Cutaway(i.Iso);
    float4 c = MatColor;
    if (HasDiffuse > .5) c *= tex2D(DiffuseSampler,i.UV);
    if (Weather == 6)
    {
        c.rgb = EffigyColor(c.rgb,i);
        return float4(c.rgb,1);
    }

    float3 p = i.Rest;
    float ground = p.z < .11 ? 1 : 0;
    float2 wall = float2(p.x-p.y,p.z)+(p.x+p.y)*float2(.16,-.1);
    float2 st = lerp(wall,p.xy,ground);
    float flake = FlakeHeight(st*lerp(.49,.29,ground));
    float coarse = tex2D(WearSampler,st*lerp(float2(.22,.074),float2(.094,.094),ground)).b;
    float fine = tex2D(WearSampler,st*.47).b;
    float patch = coarse + .62*(fine-.48);
    float loss = smoothstep(.48,.636,patch+.39*(flake-.42));
    if (Weather == 8)
        c.rgb = VelvetColor(c.rgb,i.UV,st,patch,flake,ground);
    else if (Weather == 7)
    {
        float3 bronze = lerp(float3(.27,.134,.062),float3(.13,.164,.128),smoothstep(.42,.7,patch));
        c.rgb = lerp(c.rgb*float3(.79,.75,.67),bronze*(.56+flake),loss);
        c.rgb *= .66+.58*flake;
    }
    else
    {
        float3 undercoat = lerp(float3(.184,.073,.048),float3(.20,.181,.15),ground);
        float gold = smoothstep(.04,.26,c.r-c.b);
        c.rgb = lerp(c.rgb*lerp(.90,.95,ground),undercoat*(.52+flake),loss*gold*lerp(.73,.64,ground));
        c.rgb *= .68+.66*flake;
    }
    if (ground > .5 && Weather != 8)
        c.rgb *= 1-.87*RoyalFracture(p.xy);
    return PhaseColor(i,c);
}

float4 ColorPS(VSOut i) : COLOR0
{
    Cutaway(i.Iso);
    float4 c = MatColor;
    float2 uv = ParallaxUV(i);
    float4 diffuse = HasDiffuse > 0.5 ? tex2D(DiffuseSampler, uv) : float4(1,1,1,1);
    c *= diffuse;
    if (Weather == 5)
    {
        float exposure = abs(i.Tan.w);
        float3 age = MournerWear(i.Iso,exposure);
        float chalk = smoothstep(.69,.98,age.x)*saturate(.18+.21*i.Nrm.z);
        c.rgb *= lerp(.85,1.12,age.x);
        c.rgb = lerp(c.rgb,float3(.52,.49,.43),chalk);
        c.rgb *= lerp(float3(1,1,1),float3(.72,.76,.69),age.y);
        c.rgb *= exposure*(1-.69*age.z);
    }
    else if (Weather == 4)
    {
        float4 age = VaultWear(i.Iso);
        float3 stain = Patina(i.Iso);
        float damp = saturate(.79*age.z + .35*stain.x);
        // 벗겨진 석회와 줄눈에서 흘러내린 이끼. 횃불을 받아도 깊은 틈에는 그을음이 남는다.
        c.rgb *= lerp(float3(.78,.75,.72),float3(1.11,1.07,1.02),age.x);
        c.rgb = lerp(c.rgb,float3(.50,.47,.39),stain.y*.37*age.x);
        c.rgb *= lerp(float3(1,1,1),float3(.66,.73,.64),damp);
        c.rgb *= (1-.44*age.y) * (1-.72*stain.z) * (1-smoothstep(3.45,6.4,i.Iso.z));
    }
    else if (Weather > 2.5)
    {
        float heat = 0;
        [unroll] for (int j=0;j<6;j++)
        {
            float2 d = i.Iso.xy-Braziers[j].xy;
            heat += saturate(1.22-dot(d,d)*3.7)*Braziers[j].z;
        }
        float ember = tex2D(WearSampler,i.UV*0.54).b + 0.10*sin(SurfaceTime*3.2+i.Iso.x*18+i.Iso.y*12);
        float bright = smoothstep(0.46,0.73,ember+0.14*(1-abs(i.Nrm.z)));
        c.rgb = float3(0.075,0.061,0.055)+heat*bright*float3(1.20,0.24+0.24*bright,0.041);
    }
    else if (Weather > 0.5)
    {
        float3 wear = Patina(i.Iso);
        if (Weather < 1.5)
        {
            // 습기는 색과 반사광으로 드러내고, 그늘진 벽의 돌결까지 검게 눌리지 않게 한다.
            c.rgb *= lerp(float3(1,1,1),float3(0.84,0.91,0.89),wear.x)*(1-0.24*wear.z);
            c.rgb = lerp(c.rgb,float3(0.52,0.49,0.40),wear.y*0.38);
        }
        else
        {
            float rust = saturate(wear.x*0.78+wear.y*0.58+wear.z*0.48);
            c.rgb = lerp(c.rgb, float3(0.32,0.125,0.044)*(0.46+diffuse.r),rust*0.86);
        }
    }
    if (Rubble > .5)
        c.rgb = WeatheredRock(c.rgb, uv, i.Iso, i.Nrm.z);
    if (Wet > 0.5)
    {
        // 넓은 얼룩은 그대로 두고 주변 돌보다 낮은 틈에만 그늘을 남긴다.
        float3 weights = float3(0.299,0.587,0.114);
        float luma = dot(diffuse.rgb, weights);
        float bed = dot(tex2Dbias(DiffuseSampler, float4(uv,0,2.0)).rgb, weights);
        float cavity = smoothstep(0.026,0.13,bed-luma);
        float film = WaterFilm(i.Iso.xy, luma);
        c.rgb = AgedStone(c.rgb, i.Iso.xy) * lerp(float3(1,1,1), float3(0.48,0.61,0.69), film);
        if (FloorIndex == 1)
        {
            float dust = tex2D(WearSampler, i.Iso.xy*.082).b * (1-film);
            c.rgb = lerp(c.rgb, float3(.55,.49,.41), dust*.31);
        }
        if (FloorIndex == 2) c.rgb *= lerp(float3(1,1,1),float3(.84,1.16,1.19),film);
        c.rgb *= 1 - cavity*(0.28 - 0.14*film);
        // 물이 맞닿은 돌의 한쪽에만 빛이 얇게 맺힌다. 완만한 습기와 깊은 곳은 제외한다.
        float edge = smoothstep(0.27,0.55,film)*(1-smoothstep(0.55,0.90,film));
        // 한 픽셀 사이에 깊이가 급변하는 돌의 잔무늬에는 반짝이는 점을 찍지 않는다.
        float lip = edge*saturate((ddy(film)+0.42*ddx(film))*6)*(1-smoothstep(0.13,0.45,fwidth(film)));
        c.rgb += float3(0.34,0.39,0.43)*lip;
    }
    if (SealRim > .5 && i.Iso.z < .025 && abs(length(i.Iso.xy-(IsoN-1)*.5)-3.56) < .4)
        c.rgb *= 1-.87*RoyalFracture(i.Iso.xy);
    return PhaseColor(i,c);
}

float4 GroundPS(VSOut i) : COLOR0
{
    Cutaway(i.Iso);
    if (i.Iso.z < 0.03) return float4(0, 0, 0, 0);
    float groundY = IsoH16 + 16.0 * (i.Iso.x + i.Iso.y);
    float v = clamp((groundY - CameraY + 512.0) * 16.0, 0.0, 65535.0);
    float hi = floor(v / 256.0);
    float lo = v - hi * 256.0;
    // RG는 기존 발 위치다. 비어 있는 B에만 천장 돌결을 따라 스민 간접광을 담는다.
    float bounce = 0;
    if (Weather == 4)
    {
        float4 age = VaultWear(i.Iso);
        float stone = (.61 + .48*age.x) * (1-.66*age.y) * (1-.30*age.z);
        float3 ray = i.Iso.x < i.Iso.y ? float3(.36,.68,-.64) : float3(-.68,-.36,-.64);
        float shade = saturate(dot(normalize(i.Nrm),ray)*.74+.4);
        bounce = (.21 + .79*shade) * stone * (.54 + .75*age.w)
               * smoothstep(2.71,4.18,i.Iso.z) * (1-smoothstep(5.25,7.1,i.Iso.z));
    }
    return float4(hi / 255.0, lo / 255.0, bounce, 1);
}

float4 NormalPS(VSOut i) : COLOR0
{
    Cutaway(i.Iso);
    float3 n = normalize(i.Nrm);
    float2 uv = ParallaxUV(i);
    // 거칠기 맵은 색·법선과 같은 UV와 밉을 써서 돌 틈이 움직여도 반사광이 어긋나지 않는다.
    float luma = HasDiffuse > 0.5 ? dot(tex2D(DiffuseSampler, uv).rgb, float3(0.299, 0.587, 0.114)) : 0.44;
    float wear = smoothstep(Roughness.z, Roughness.w, luma);
    float roughness = lerp(Roughness.x, Roughness.y, wear);
    if (Weather >= 7)
    {
        float2 st = i.Rest.z < .11 ? i.Rest.xy : float2(i.Rest.x-i.Rest.y,i.Rest.z);
        float wearMask = tex2D(WearSampler,st*.22).b;
        roughness = Weather == 8 ? lerp(.72,.87,wearMask)
                                  : lerp(roughness,.81,smoothstep(.34,.63,wearMask));
    }
    else if (Weather == 5 || Weather == 6)
    {
        float3 age = MournerWear(i.Rest,abs(i.Tan.w));
        roughness = lerp(.86,.61,age.y*age.x);
    }
    else if (Weather == 4)
    {
        float4 age = VaultWear(i.Iso);
        roughness = lerp(.83,.55,age.z*(1-age.y));
    }
    else if (Weather > 0.5 && Weather < 2.5 && Rubble < .5)
    {
        float3 stain = Patina(i.Iso);
        roughness = Weather < 1.5 ? lerp(roughness,0.46,stain.x)+0.08*stain.y
                                  : lerp(roughness,0.81,saturate(stain.x+stain.y*0.6));
    }
    if (HasNormal > 0.5)
    {
        float3 t = normalize(i.Tan.xyz - n * dot(i.Tan.xyz, n));
        float3 b = cross(n, t) * sign(i.Tan.w);
        float3 ts = tex2D(NormalSampler, uv).rgb * 2.0 - 1.0;
        roughness += 0.10 * saturate(dot(ts.xy, ts.xy) * 3.0);
        // 닳은 모서리에서만 횃불의 방향이 또렷이 읽히게 한다. 평평한 면의 잔결은 유지한다.
        float bevel = smoothstep(0.04,0.24,length(ts.xy));
        ts.xy *= NormalStrength * (1 + Wet*0.46*bevel);
        if (Rubble > .5)
        {
            float2 st = uv * 1.67;
            float h = FlakeHeight(st);
            float2 slope = h - float2(FlakeHeight(st + float2(.006,0)), FlakeHeight(st + float2(0,.006)));
            ts.xy += float2(slope.x, -slope.y) * .92;
            // 부스러진 거친 면은 젖은 벽처럼 번들거리지 않게 한다.
            roughness = lerp(Roughness.x,roughness,smoothstep(.36,.56,h));
        }
        n = normalize(t * ts.x + b * ts.y + n * ts.z);
    }
    float3 f = float3((n.x + n.y) * 0.7071068, (n.x - n.y) * 0.7071068, n.z);
    float wetness = 0.0;
    if (Wet > 0.5)
    {
        wetness = WaterFilm(i.Iso.xy,luma);
        roughness = lerp(roughness,0.32,wetness);
        f = Rippled(f,i.Iso.xy,wetness);
    }
    if (Rupture.y > 0 && i.Iso.z < .21 && i.Nrm.z > .5)
    {
        float4 seam = VeinMap(i.Iso.xy);
        if (seam.r > .2)
        {
            float beat;
            float vein = VeinHeight(seam,beat)*lerp(1,.16,smoothstep(.17,.40,luma));
            float dx = VeinMap(i.Iso.xy+float2(.0127,0)).r-seam.r, dy = VeinMap(i.Iso.xy+float2(0,.0127)).r-seam.r;
            float cover = smoothstep(.06,.42,vein);
            f = normalize(lerp(f,float3(float2(dx-dy,dx+dy)*-3.4,1),cover));
            roughness = lerp(roughness,.34,cover);
        }
    }
    // 기존 법선 알파 규약 유지. LightAdd에서 같은 구간으로 GGX 거칠기를 복원한다.
    float shine = saturate((0.85 - roughness) / (0.85 - 0.16));
    // 젖은 바닥만 길이 0.92~1로 기록한다. 앞벽 0.75와 유닛 0.5 영역은 건드리지 않는다.
    return float4(f * (0.5 * (NormalLength - 0.08*wetness)) + 0.5, 1.0 - 0.4 * shine);
}

// ── 바깥 방 ──────────────────────────────────────────────────────

static const float3 Luma = float3(0.299, 0.587, 0.114);

float3 WildTint(float3 c, float ao)
{
    c = lerp(dot(c, Luma).xxx, c, MatColor.w) * MatColor.rgb;
    return c * (0.30 + 0.70 * ao);
}

// 비 온 뒤의 포석. 돌 사이의 틈은 메시에 있으므로 패럴랙스는 돌 표면의 팬 자국에만 쓴다(접선 w 는 가림값이라 부호만 넘긴다).
float2 PavedUV(VSOut i)
{
    i.Tan.w = i.Tan.w < 0 ? -1 : 1;
    return ParallaxUV(i);
}

VSOut PavedVS(VSIn i, float4 paint : COLOR0)
{
    VSOut o = MainVS(i);
    o.Rest = paint.rgb;
    return o;
}

// 땅과 포석 사이에서 흙의 결이 끊기지 않게 방 좌표와 같은 회전을 쓴다.
float2 SoilUV(float2 p)
{
    return float2(0.9553 * p.x + 0.2955 * p.y, -0.2955 * p.x + 0.9553 * p.y) * 0.46;
}

float3 SoilNormal(float2 uv)
{
    float3 c = tex2D(Normal2Sampler, uv).rgb * 2.0 - 1.0;
    c.xy = float2(0.9553 * c.x + 0.2955 * c.y, -0.2955 * c.x + 0.9553 * c.y);
    return c;
}

// 고인 물의 깊이(0~1). 담과 받침돌은 바닥 마스크로 거른다.
float RainFilm(VSOut i, float2 uv)
{
    if (i.Rest.z < 0.86 || i.Nrm.z < 0.86) return 0;
    float2 p = i.Iso.xy;
    // 질감의 잔무늬를 그대로 쓰면 물가가 톱니처럼 끊긴다. 흐린 밉으로 덩어리만 읽는다
    float luma = dot(tex2Dbias(DiffuseSampler, float4(uv, 0, 3.0)).rgb, Luma);
    float basin = BasinNoise(p*0.38 + 3.7), detail = BasinNoise(float2(p.x*1.63 + p.y, p.y*1.63 - p.x));
    float level = basin*0.90 + 0.30*(1 - smoothstep(ParallaxRange.x, ParallaxRange.y, luma)) + 0.22*(1 - abs(i.Tan.w)) + 0.24*(detail - 0.5);
    level -= 0.45*(1 - smoothstep(Warmth.z*0.55, Warmth.z, distance(p, Warmth.xy)));
    return Rain*(0.30*smoothstep(0.40, 0.70, level) + 0.70*smoothstep(0.62, 0.92, level));
}

// 색과 법선에서 같은 경계를 쓴다. 틈에 흙이 차면 물에 비치는 면적도 줄어든다.
// 바깥 방은 FlakeSampler에 돌과 흙의 미세 요철을 올린다. 기울기의 y는 방 좌표와 반대다.
float4 Grain(float2 p)
{
    float4 g = tex2D(FlakeSampler,p*0.233);
    g.rg = (g.rg-0.5)*float2(2,-2);
    return g;
}

struct Paving
{
    float3 soil;
    float4 grain;
    float cover, moss, ash, polish, film, relief, face, chip, pit;
};
Paving PavingLayers(VSOut i, float2 uv, float3 stone)
{
    Paving s;
    float2 p = i.Iso.xy;
    float floorMask = smoothstep(0.50,0.95,i.Rest.z) * smoothstep(0.20,0.78,i.Nrm.z);
    float shade = 1 - abs(i.Tan.w);
    float damp = smoothstep(Warmth.z*0.65,Warmth.z*1.85,distance(p,Warmth.xy));
    float4 wear = tex2D(WearSampler,p*0.083);
    float patch = wear.b;
    float grain = tex2D(WearSampler,p.yx*float2(-0.43,0.43)).b;
    s.soil = tex2D(Diffuse2Sampler,SoilUV(p)).rgb;
    float hollow = 1 - smoothstep(ParallaxRange.x,ParallaxRange.y,dot(stone,Luma));
    float moisture = RainFilm(i,uv);
    float grit = dot(s.soil,Luma) - 0.30;
    float fill = 0.50*i.Rest.x + 0.50*shade + 0.30*hollow + 0.16*i.Rest.y
               + 1.10*(patch-0.5) + 0.57*(grain-0.5) + 1.05*grit;
    // 바깥쪽의 낮은 돌틈부터 재와 흙이 쌓인다. 경계가 원으로 보이지 않게 큰 얼룩을 따라 흔든다.
    float outer = smoothstep(3.8,10.5,distance(p,Warmth.xy) + 4*(patch-0.5));
    s.cover = floorMask * smoothstep(0.46,0.84,fill + outer*(0.09 + 0.14*hollow)) * lerp(0.16,0.92,damp);
    s.ash = step(0.01,Warmth.z) * smoothstep(0.47,0.68,grain + 0.6*(0.5-patch) + 0.08*hollow) * (1-0.75*moisture);
    //  모서리를 따라 한 줄로 번지지 않게 축축하고 그늘진 곳에서만 덩어리를 이룬다.
    s.moss = damp * smoothstep(0.54,0.76,patch + 0.92*(grain-0.5) + 0.12*shade + 0.11*moisture + 0.5*grit);
    s.face = smoothstep(0.22,0.85,i.Rest.z);
    // 수직 단면에 윗면의 입자가 길게 늘어지지 않게 한다.
    float top = smoothstep(0.36,0.89,i.Nrm.z);
    s.grain = lerp(float4(0,0,0.5,0),Grain(p),top);
    s.pit = s.face * saturate(0.66*s.grain.a + top*1.12*wear.r);
    s.chip = s.face * saturate(i.Rest.y*1.3 + 0.31*top*(1-smoothstep(0.58,0.98,i.Nrm.z)))
           * smoothstep(0.25,0.59,grain + 0.44*(s.grain.b-0.5));
    s.polish = floorMask * (1-s.cover) * (1-hollow) * (1-s.pit)
             * saturate(1.06 - i.Rest.x*0.68 - outer*0.37 + (patch-0.5)*1.2);
    s.relief = lerp(1.0 + 0.25*outer + 0.37*(grain-0.5),0.89,s.polish);
    s.film = moisture*(1-s.cover)*(1-s.chip);
    return s;
}

// 젖은 돌은 색이 짙어지고, 물이 맞닿은 가장자리에 빛이 얇게 맺힌다.
float3 Soaked(float3 c, float film)
{
    c *= lerp(float3(1, 1, 1), float3(0.50, 0.58, 0.64), film);
    float edge = smoothstep(0.27, 0.55, film)*(1 - smoothstep(0.55, 0.90, film));
    return c + float3(0.10, 0.12, 0.14)*edge*saturate((ddy(film) + 0.42*ddx(film))*6)*(1 - smoothstep(0.13, 0.45, fwidth(film)));
}

// 숲의 줄기·돌·문판과 아치·쇠장식. 흔들리기 전 좌표로 읽어 이끼가 나무에서 미끄러지지 않게 한다.
float4 ForestSurface;
float2 BarkUV(float3 p)
{
    return float2(p.x*0.71 - p.y*0.71, p.z + 0.27*(p.x+p.y));
}

float4 WildPS(VSOut i) : COLOR0
{
    Cutaway(i.Iso);
    float3 c = HasDiffuse > 0.5 ? tex2D(DiffuseSampler, i.UV).rgb : float3(1, 1, 1);
    float ao = abs(i.Tan.w);
    float3 tint = WildTint(c,ao);
    if (ForestSurface.x + ForestSurface.y > 0)
    {
        float2 st = BarkUV(i.Rest);
        float patch = tex2D(WearSampler,st*float2(0.21,0.13)).b;
        float grain = tex2D(WearSampler,st*float2(1.25,0.53)).b;
        float shade = 1 - ao;
        float low = 1 - smoothstep(0.15,1.7,i.Rest.z);
        float moss = smoothstep(0.62,0.84,patch + 0.64*(grain-0.5) + 0.24*shade + 0.13*low - 0.22*dot(c,Luma));
        float3 lichen = float3(0.13,0.185,0.087)*(0.46+grain)*(0.45+0.55*ao);
        tint = lerp(tint,lichen,moss*(0.32+0.50*low));
        tint *= 1 - low*shade*0.30;
        if (ForestSurface.x > 0)
        {
            tint *= 1 + (grain-0.5)*0.68;
            float veil = smoothstep(1.8,6.2,i.Rest.z + 1.3*(patch-0.5));
            tint = lerp(tint,float3(0.033,0.051,0.078),veil*0.88);
        }
    }
    if (ForestSurface.z > 0)
        tint *= 0.63 + 0.42*ao;
    if (ForestSurface.w > 0)
    {
        // 망치로 편 쇠의 얇은 윗날과 놋쇠 테두리에만 불빛이 남는다.
        float lip = smoothstep(0.03,0.72,abs(i.Nrm.z));
        tint = tint*(1.16+0.44*lip) + float3(0.059,0.044,0.023)*ao*lip;
    }
    return float4(tint,1);
}

float4 WildPavedPS(VSOut i) : COLOR0
{
    Cutaway(i.Iso);
    float2 uv = PavedUV(i);
    float3 stone = tex2D(DiffuseSampler, uv).rgb;
    Paving s = PavingLayers(i,uv,stone);
    float3 dirt = lerp(dot(s.soil,Luma).xxx,s.soil,0.55) * float3(0.88,0.79,0.73);
    float3 moss = float3(0.77,0.82,0.48) * (0.11 + dot(s.soil,Luma)*0.98);
    float3 c = WildTint(stone,abs(i.Tan.w)) * (1 + 0.15*s.polish);
    c = lerp(c, float3(0.43,0.386,0.332) * (0.55 + 0.45*abs(i.Tan.w)), s.chip*0.37);
    c *= (1 + s.face*(s.grain.b-0.5)*0.49) * (1-0.53*s.pit);
    float3 ash = float3(0.99,0.96,0.92) * (0.09 + 0.78*dot(s.soil,Luma));
    float3 coat = lerp(lerp(dirt,ash,s.ash),moss,s.moss) * MatColor.rgb * (0.36 + 0.64*abs(i.Tan.w));
    return float4(Soaked(lerp(c,coat,s.cover), s.film), 1);
}

// 땅: 낙엽과 흙. 같은 무늬가 되풀이돼 보이지 않게 낙엽은 방향과 크기가 다른 두 장을 큰 얼룩으로 섞는다.
struct Soil { float2 A, B, C; float Turn, Mix; float4 grain; float dry; };

Soil GroundLayers(VSOut i)
{
    Soil s;
    float2 p = float2(i.Iso.x, i.Iso.y);
    s.A = p * 0.37;
    s.B = float2(0.7986 * p.x - 0.6018 * p.y, 0.6018 * p.x + 0.7986 * p.y) * 0.29 + 0.37;
    s.C = SoilUV(p);
    s.Turn = smoothstep(0.38, 0.62, BasinNoise(p * 0.31 + 7.3));
    float leaf = dot(lerp(tex2D(DiffuseSampler, s.A).rgb, tex2D(DiffuseSampler, s.B).rgb, s.Turn), Luma);
    float soil = dot(tex2D(Diffuse2Sampler, s.C).rgb, Luma);
    s.Mix = saturate((i.UV.x * 1.25 - 0.12 + (soil - leaf) * 0.9 - 0.5) * 3.5 + 0.5);
    s.grain = Grain(p);
    s.dry = s.Mix * saturate(i.UV.y);
    return s;
}

float4 WildGroundPS(VSOut i) : COLOR0
{
    Soil s = GroundLayers(i);
    float3 leaf = lerp(tex2D(DiffuseSampler, s.A).rgb, tex2D(DiffuseSampler, s.B).rgb, s.Turn);
    float3 c = lerp(leaf, tex2D(Diffuse2Sampler, s.C).rgb * float3(0.80, 0.76, 0.74), s.Mix);
    c *= 1 + s.dry * (0.36*(s.grain.b-0.5) - 0.24*s.grain.a);
    return float4(WildTint(c, abs(i.Tan.w)), 1);
}

float ValleyStone;
float4 WildDepthPS(VSOut i) : COLOR0
{
    Cutaway(i.Iso);
    // 구덩이와 절벽처럼 바닥보다 낮은 면도 서 있는 자리를 적는다
    if (abs(i.Iso.z) < 0.03) return float4(0, 0, 0, 0);
    float v = clamp((IsoH16 + 16.0 * (i.Iso.x + i.Iso.y) - CameraY + 512.0) * 16.0, 0.0, 65535.0);
    float hi = floor(v / 256.0);
    // 제사장 석재의 노출도를 B에 담는다. 줄눈과 돌 밑으로 달빛이 새지 않게 한다.
    return float4(hi / 255.0, (v - hi * 256.0) / 255.0, ValleyStone * abs(i.Tan.w), 1);
}

float4 WildNormal(float3 n, float roughness, float2 tile = 0, float film = 0)
{
    // 얇은 잎은 어느 쪽에서 봐도 보이는 면이 앞이다
    if (dot(n, float3(0.6123724, -0.6123724, 0.5)) < 0) n = -n;
    float3 f = float3((n.x + n.y) * 0.7071068, (n.x - n.y) * 0.7071068, n.z);
    if (film > 0)
    {
        roughness = lerp(roughness, 0.37, film);
        f = Rippled(f, tile, film);
    }
    // 물의 깊이는 실내 바닥처럼 법선 길이로 넘긴다(HdrScene.fx 가 거울상을 찾는다)
    return float4(f * (0.5 * (NormalLength - 0.08 * film)) + 0.5, 1.0 - 0.4 * saturate((0.85 - roughness) / (0.85 - 0.16)));
}

float4 WildNormalPS(VSOut i) : COLOR0
{
    Cutaway(i.Iso);
    float3 n = normalize(i.Nrm);
    float luma = HasDiffuse > 0.5 ? dot(tex2D(DiffuseSampler, i.UV).rgb, Luma) : 0.4;
    if (HasNormal > 0.5)
    {
        float3 t = normalize(i.Tan.xyz - n * dot(i.Tan.xyz, n));
        float3 b = cross(n, t) * sign(i.Tan.w);
        float3 ts = tex2D(NormalSampler, i.UV).rgb * 2.0 - 1.0;
        n = normalize(t * (ts.x * NormalStrength) + b * (ts.y * NormalStrength) + n * ts.z);
    }
    float rough = Roughness.x + 0.22 * (0.45 - luma);
    if (ForestSurface.x > 0)
    {
        float2 st = BarkUV(i.Rest);
        float2 detail = Grain(st*float2(1.35,0.52)).rg;
        float3 bump = float3(0.71*detail.x,0.71*detail.x,-detail.y);
        n = normalize(n + (bump - n*dot(n,bump))*0.48);
        rough = lerp(rough,0.85,1-abs(i.Tan.w));
    }
    if (ForestSurface.w > 0)
        rough = lerp(0.41,0.24,saturate(0.34+0.72*abs(i.Nrm.z)+0.48*(luma-0.36)));
    return WildNormal(n,rough);
}

float4 WildPavedNormalPS(VSOut i) : COLOR0
{
    Cutaway(i.Iso);
    float3 n = normalize(i.Nrm);
    float2 uv = PavedUV(i);
    float3 stone = tex2D(DiffuseSampler, uv).rgb;
    Paving s = PavingLayers(i,uv,stone);
    float3 t = normalize(i.Tan.xyz - n * dot(i.Tan.xyz, n));
    float3 b = cross(n, t) * (i.Tan.w < 0 ? -1 : 1);
    float3 ts = tex2D(NormalSampler, uv).rgb * 2.0 - 1.0;
    float3 rock = normalize((t*ts.x + b*ts.y) * (NormalStrength*s.relief) + n*ts.z);
    // 돌은 각 석판의 접선, 흙은 땅과 같은 방 좌표 기준으로 변환한 뒤 섞는다.
    float3 soil = SoilNormal(SoilUV(i.Iso.xy));
    float3 east = normalize(float3(1,0,0) - n*n.x + float3(0,0.0001,0));
    float3 north = cross(n,east);
    float3 earth = normalize(east*soil.x + north*soil.y + n*soil.z);
    // 마모된 면에도 알갱이는 남고 물이 고인 곳만 잠긴다.
    float strength = s.face * (0.48 + 0.19*s.chip - 0.18*s.polish) * (1-0.83*s.film);
    rock = normalize(rock + (east*s.grain.x + north*s.grain.y)*strength);
    float rough = Roughness.x + 0.22 * (0.45 - dot(stone,Luma));
    float worn = lerp(0.55,0.65,s.grain.b);
    rough = lerp(rough,lerp(0.81,worn,s.polish),s.face);
    rough = lerp(rough,0.85,saturate(s.pit+s.chip));
    rough = lerp(rough,0.82 + 0.03*s.moss,s.cover);
    return WildNormal(normalize(lerp(rock,earth,s.cover)), rough, i.Iso.xy, s.film);
}

float4 WildGroundNormalPS(VSOut i) : COLOR0
{
    Soil s = GroundLayers(i);
    float3 a = tex2D(NormalSampler, s.A).rgb * 2.0 - 1.0;
    float3 b = tex2D(NormalSampler, s.B).rgb * 2.0 - 1.0;
    // 돌려 붙인 질감은 법선도 되돌려 놓는다. 질감의 세로는 화면 아래로 가는 Ty, 법선의 y 는 그 반대
    b.xy = float2(0.7986 * b.x - 0.6018 * b.y, 0.6018 * b.x + 0.7986 * b.y);
    float3 c = SoilNormal(s.C);
    float3 ts = lerp(lerp(a, b, s.Turn), c, s.Mix);
    float3 n = normalize(i.Nrm);
    float3 t = normalize(float3(1, 0, 0) - n * n.x);
    float3 u = cross(n, t);
    // 젖은 흙은 알갱이 사이를 물이 메워 매끈하다. 요철을 그대로 두고 윤기만 주면 서리처럼 희끗희끗하다
    float wet = 1.0 - i.UV.y;
    ts.xy *= 1.25 - 0.90 * wet;
    ts.xy += s.grain.rg * (0.42*s.dry);
    n = normalize(t * ts.x + u * ts.y + n * ts.z);
    return WildNormal(n, lerp(Roughness.x, 0.80, s.Mix) + 0.05*s.dry - 0.16 * wet);
}

// 깊이만 채운다(색은 쓰지 않는다). 걷어 내는 것이 없으면 픽셀을 버릴 일이 없는 Solid 로 그려 더 빠르다.
struct BareOut { float4 Position : SV_POSITION; float3 Iso : TEXCOORD3; };
BareOut BareVS(VSIn i)
{
    VSOut o = MainVS(i);
    BareOut b;
    b.Position = o.Position;
    b.Iso = o.Iso;
    return b;
}
float4 DepthPS(BareOut i) : COLOR0
{
    Cutaway(i.Iso);
    return 0;
}
float4 SolidPS(BareOut i) : COLOR0 { return 0; }

// 스스로 빛나는 면(비석 틈, 켜진 글자). 빛을 곱한 뒤 더해 그린다.
float GlowPower;
float4 GlowPS(VSOut i) : COLOR0
{
    return float4(MatColor.rgb * (GlowPower * i.UV.x), 0);
}

technique Wild { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL WildPS(); } };
technique WildPaved { pass P0 { VertexShader = compile VS_SHADERMODEL PavedVS(); PixelShader = compile PS_SHADERMODEL WildPavedPS(); } };
technique WildPavedNormals { pass P0 { VertexShader = compile VS_SHADERMODEL PavedVS(); PixelShader = compile PS_SHADERMODEL WildPavedNormalPS(); } };
technique WildGround { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL WildGroundPS(); } };
technique WildDepth { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL WildDepthPS(); } };
technique WildNormals { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL WildNormalPS(); } };
technique WildGroundNormals { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL WildGroundNormalPS(); } };
technique Depth { pass P0 { VertexShader = compile VS_SHADERMODEL BareVS(); PixelShader = compile PS_SHADERMODEL DepthPS(); } };
technique Solid { pass P0 { VertexShader = compile VS_SHADERMODEL BareVS(); PixelShader = compile PS_SHADERMODEL SolidPS(); } };
technique Glow { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL GlowPS(); } };

technique Color
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL ColorPS();
    }
};

technique Relic
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL RelicPS();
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

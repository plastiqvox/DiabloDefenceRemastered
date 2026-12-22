// 바닥 예고 불빛 (2026-11-15 사용자 요청 "붉은 궤적이 여전히 그림판으로 그린 느낌", "바닥에서 붉은 불빛이 나는 느낌으로").
// 예고 하나 = 둘레까지 넉넉한 사각형 하나. 텍스처 없이 픽셀마다 모양을 계산한다:
//  반경과 반폭은 판정에 고정한다. 테두리 선은 긋지 않고, 돌 틈의 열기와 경계의 잉걸·낮은 불꽃으로 범위를 읽게 한다(2026-12-23).
// Mode 0 = 가산(빛 지도·발광 — Tint × 값), 1 = 필터(빛 지도 곱하기 — (1 − Tint) × 값, 블렌드가 빛 × (1 − 이 값))
// 정점 색: R = 진행, G = 일반 원 0 / 보스 폭발·돌진·탄·벽 0.2·0.4·0.6·0.8 / 관통 0.9 / 일반 막대 1, B = 막대 길이 비율 또는 원의 왕실 문장 여부, A = 세기
// 바닥 면에 맞춤(2026-11-29 사용자 "스킬 붉은 궤적을 바닥 매쉬 면에 맞게", Conform = 1 — 셰이더 빛이면): 판정은 화면 거리라 모양은 그대로 두고, 칠하는 면을 바닥에 맞춘다.
//  바닥 픽셀(바닥 y 버퍼 비어 있음)은 그 자리, 다른 픽셀은 바닥 y 버퍼의 "서 있는 바닥 자리"까지 내려서 모양을 본다(화면 y 로 내린 만큼 ddy(uv) 로 UV 를 옮김 — 수직 투영).
//  Occlude = 1(7층 발광): 위를 향한 면(법선 버퍼 z > 0.6 — 부스러기·석관 윗면)만 칠하고 유닛·세로 벽·앞 벽은 칠하지 않는다(예전엔 그 위에 붉은 띠가 덧칠됐다).
//  Occlude = 0(빛 지도): 유닛·벽도 서 있는 자리의 빛을 받는다 — 예고 안에 선 유닛이 붉게 물듦
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float3 Tint;
float Time;
float Mode;
float Conform;      // 1 = 바닥 면에 맞춤
float Occlude;      // 1 = 바닥·윗면이 아니면 칠하지 않음
float2 Camera;      // 월드 px
float4 RoomEdge;    // 원경 석축과 낙인 폭발에 쓰는 앞벽 경계
float2 ViewSize;    // 월드 px
float PxPerWorld;   // 타깃 px / 월드 px
#define CIRCLE_SPILL 1.45
#define BAR_SPILL 3.0
#define HOT 7.0      // 7층 발광은 빛 지도 세기의 0.1 배로 그린다
#define FLAME 3.4

texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state { Texture = <SpriteTexture>; };

texture GroundTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

texture NormalTexture;
sampler2D NormalSampler : register(s2) = sampler_state
{
    Texture = <NormalTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

texture3D NoiseVolume;
sampler3D NoiseSampler : register(s3) = sampler_state
{
    Texture = <NoiseVolume>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Wrap; AddressV = Wrap; AddressW = Wrap;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Tex : TEXCOORD0;
    float2 World : TEXCOORD1;
};

VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 tex : TEXCOORD0)
{
    VSOut o;
    o.Position = mul(position, MatrixTransform);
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
    return lerp(lerp(Hash(i), Hash(i + float2(1.0, 0.0)), u.x), lerp(Hash(i + float2(0.0, 1.0)), Hash(i + float2(1.0, 1.0)), u.x), u.y);
}

// 2026-12-23 사용자 "마법이펙트처럼", "인위적인것보다 자연스럽게". 모양을 선으로 긋지 않는다.
// 석판 이음새에서 열기가 새어 나오고, 판정 경계에서는 잉걸과 낮은 불꽃이 들쭉날쭉 탄다.
// 판정까지의 거리는 흔들지 않는다. 경계 안쪽 몇 px 의 밝기만 잡음으로 깎는다.

// 잡음을 등각 바닥 좌표(세로 2배)에서 읽어 무늬가 바닥에 눕게 한다. x 큰 얼룩, y 잉걸 알갱이, z 중간 결
float3 FloorNoise(float2 world)
{
    float2 q = float2(world.x, world.y * 2) * .0062;
    float3 slow = tex3Dlod(NoiseSampler, float4(q, Time * .07, 0)).rgb;
    float3 fine = tex3Dlod(NoiseSampler, float4(q * 3.3 + slow.gb * .16, Time * .19 + .41, 0)).rgb;
    return float3(slow.r * .50 + slow.g * .32 + fine.r * .18, fine.g * .55 + fine.b * .45, slow.b * .45 + fine.r * .55);
}

// 이음새: 마주 보는 두 비탈이 서로를 향하는 골. 유닛·벽에 닿은 자리는 윤곽이 골로 잡히므로 뺀다.
float Groove(float2 suv, float px)
{
    float2 d = px / ViewSize;
    float4 l = tex2Dlod(NormalSampler, float4(suv - float2(d.x, 0), 0, 0));
    float4 r = tex2Dlod(NormalSampler, float4(suv + float2(d.x, 0), 0, 0));
    float4 u = tex2Dlod(NormalSampler, float4(suv - float2(0, d.y), 0, 0));
    float4 b = tex2Dlod(NormalSampler, float4(suv + float2(0, d.y), 0, 0));
    return ((l.r - r.r) + (u.g - b.g)) * step(.70, min(min(l.b, r.b), min(u.b, b.b)));
}

// 가는 골의 속불과 그 둘레로 배어 나온 빛
float Seam(float2 suv)
{
    return saturate(smoothstep(.08, .26, Groove(suv, .6)) + .45 * smoothstep(.06, .22, Groove(suv, 1.5)));
}

// 판정 경계에서 안쪽으로 들어온 거리(월드 px, 밖은 음수)와 열기가 닿는 차례(0 먼저, 1 마지막)
float2 Reach(float2 uv, bool circle, float lenFrac, float unitPx)
{
    if (circle)
    {
        float r = length((uv * 2 - 1) * CIRCLE_SPILL);
        return float2((1 - r) / unitPx, r);
    }
    float s = (uv.x - .5) / max(lenFrac, .001) + .5;
    float aspect = 4 * lenFrac / max(1 - lenFrac, .001);
    float y = (uv.y - .5) * BAR_SPILL * 2;
    float d = length(float2(max(abs(s - .5) - .5, 0) * aspect, y));
    return float2((1 - d) / unitPx, saturate(s));
}

// x = 돌에 비친 열기, y = 이음새와 잉걸의 불빛
float2 Smolder(float2 world, float e, float reach, float progress, float seam)
{
    float3 n = FloorNoise(world);
    float finish = smoothstep(.70, 1, progress);
    float body = smoothstep(-.5, 6, e - 10 * saturate(n.z * 1.7 - .55));
    float lit = smoothstep(-.18, .24, progress * 1.32 - reach - .95 * (n.x - .5));
    float heat = lerp(.52, 1, lit) + .35 * finish;
    float stain = smoothstep(.34, .68, n.x);
    float coal = smoothstep(.52, .71, n.y);
    // 가장자리는 이어진 선이 아니라 드문드문 살아 있는 잉걸이다
    float brim = exp(-abs(e - 5) * .17) * smoothstep(-3, 2, e);
    float head = exp(-abs(progress * 1.32 - reach - .95 * (n.x - .5)) * 7);
    float aura = body * heat * (.30 + .34 * stain) + brim * (.16 + .40 * coal)
               + .13 * exp(min(e, 0) * .11) * step(e, 0);
    float hot = body * seam * (heat * (.52 + .85 * stain) + head * .9)
              + body * coal * stain * lit * .34
              + brim * (coal * coal * .42 + seam * .5);
    return float2(aura, hot);
}

// 경계에 선 낮은 불꽃. 화면 픽셀에서 바닥까지 내려가며 경계를 찾고, 앞에 선 유닛 뒤로는 숨는다.
float2 Licks(float2 uv, float2 uvPerWorld, float2 world, float standY, bool circle, float lenFrac, float unitPx, float progress)
{
    float cluster = tex3Dlod(NoiseSampler, float4(world.x * .0051, world.y * .0076, Time * .11 + .7, 0)).g;
    float tall = lerp(2, 21, smoothstep(.42, .82, cluster)) * (.6 + .5 * progress);
    float inset = 14 * tex3Dlod(NoiseSampler, float4(world.x * .012, world.y * .021, Time * .05, 0)).r;
    float3 lick = tex3Dlod(NoiseSampler, float4(world.x * .025, world.y * .0078 + Time * .58, Time * .33, 0)).rgb;
    float tongue = lick.g * .55 + lick.b * .45;
    float best = 0, low = 0;
    [unroll] for (int i = 0; i < 7; i++)
    {
        float h = i * 2.9 + 1;
        float e = Reach(uv + uvPerWorld * h, circle, lenFrac, unitPx).x;
        float k = exp(-abs(e - inset) * .30) * step(standY, world.y + h + 1);
        float f = k * smoothstep(.0, .42, tongue - .36 - .46 * h / tall);
        best = max(best, f);
        low = max(low, f * (1 - h / tall));
    }
    return float2(best, low);
}

// 가는 탄도와 촉수 외곽: 돌이 갈라지며 드러난 실금. 바닥 잡음을 따라 휘고 군데군데 끊긴다.
float2 Fissure(float2 uv, float2 world, float lenFrac, bool wall, float progress, float seam)
{
    float s = (uv.x - .5) / max(lenFrac, .001) + .5;
    float aspect = 4 * lenFrac / max(1 - lenFrac, .001);
    float y = (uv.y - .5) * BAR_SPILL * 2;
    float3 n = FloorNoise(world * 1.7);
    float live = lerp(wall ? .1 : .55, 1, smoothstep(.36, .62, n.y));
    // 휩쓸기는 마디 양 끝의 밝기를 서로 보완해 이음새가 겹쳐 밝아지지 않게 한다. 탄도는 끝으로 갈수록 스러진다.
    float taper = smoothstep(-.6, .6, (.5 - abs(s - .5)) * aspect);
    if (!wall) taper *= 1.7 * smoothstep(0, .35, .35 + progress - s) * (1 - .6 * saturate(s));
    // 탄도는 방향을 읽어야 하므로 거의 곧게 두고 굵기만 흔든다
    float bend = wall ? (n.z - .5) * 7 : (n.x - .5) * 2.4;
    float core = exp(-abs(y - bend) * (wall ? 1.9 : lerp(2.6, 1.1, n.y)));
    float glow = exp(-abs(y) * .85);
    float aura = taper * (glow * (.20 + .30 * n.x) + core * .35 * live) * (.6 + .6 * progress);
    float hot = taper * (core * live * (.55 + .9 * progress) + glow * seam * .7);
    return float2(aura, hot);
}

float Stroke(float2 p, float2 a, float2 b)
{
    float2 v = b-a;
    return length(p-a-v*saturate(dot(p-a,v)/dot(v,v)));
}

// 심판의 낙인. 바닥의 실선이 피해 경계다. 안쪽의 불빛은 저울을 따라 양옆으로, 왕관까지 아래로 흐른다.
float3 RoyalSeal(float2 p, float2 world, float progress)
{
    float r = length(p);
    if (r > 1.14) return 0;
    float2 q = float2(abs(p.x),p.y);
    float grit = Noise(world*.21);
    float heat = smoothstep(.68,.98,progress);
    float arc = atan2(q.x+.00001,-q.y) / 3.141593;
    float lit = 1-smoothstep(progress-.025,progress+.025,arc);
    float spark = exp(-abs(arc-progress)*51);

    // 안쪽 테에 여덟 개의 고딕 첨두와 작은 마름모를 새긴다. 테 자체는 움직이지 않는다.
    float sector = abs(frac(arc*4+.5)-.5);
    float arch = abs(r-(.935-.14*pow(saturate(1-2*sector),3)));
    float gem = abs(r-.91) + sector*.74;
    float detail = exp(-arch*68) + 1.15*exp(-abs(gem-.055)*88);
    float barb = saturate(1-abs(r-.855)*6-sector*11);
    float lace = abs(r-.82-.036*cos(sector*25)) + max(.2-sector,0);
    float notch = abs(frac(arc*32+.5)-.5) + abs(r-.895)*6;
    detail += .88*exp(-lace*84) + 1.55*saturate(1-3*notch);
    float ruby = detail*(1.05+.8*lit) + barb*1.5 + .19*(1-smoothstep(.76,1,r));
    float gold = (spark*3.4+.54*heat)*exp(-abs(r-.92)*13) + (lit+.35)*barb;

    // 휘어진 가로대와 양쪽 저울 접시. 중앙에 서 있어도 두 접시가 보인다.
    float beam = abs(q.y+.17+.18*q.x*q.x) + max(q.x-.68,0);
    float wing = abs(q.y+.17+.62*q.x*q.x) + max(q.x-.47,0);
    float2 pan = float2(abs(q.x-.537),q.y+.224);
    float chains = Stroke(pan,float2(0,0),float2(.171,.38));
    float dish = abs(pan.y-.458+2.58*pan.x*pan.x)+max(pan.x-.171,0);
    float base = Stroke(pan,float2(0,.38),float2(.187,.38));
    float stand = Stroke(q,float2(0,-.52),float2(0,.13));
    float pivot = abs(length(q-float2(0,-.17))-.087);
    float spear = abs(q.x+.51*abs(q.y+.512)-.093);
    float crossbar = Stroke(q,float2(.06,-.45),float2(.21,-.50));
    float balance = min(min(beam,chains),min(min(dish,base),min(stand,pivot)));
    float pin = abs(q.x-.537)+abs(q.y+.224)*.64;
    float scale = exp(-balance*54) + .92*exp(-abs(pin-.048)*78);
    scale += .85*exp(-min(min(spear,crossbar),wing)*76);
    float finial = saturate(1-abs(q.x-.537)*25-abs(q.y-.263)*11);
    float fill = (1-smoothstep(.14,.18,pan.x))*smoothstep(.37,.39,pan.y)*(1-smoothstep(.44,.47,pan.y+2.58*pan.x*pan.x));
    float swept = smoothstep(-.06,.06,progress-.12-q.x*.69);
    ruby += scale*(1.48+.66*swept) + fill*(.46+.61*swept) + finial*1.4;
    gold += swept*(.7*scale + .68*fill) + 2.2*exp(-pin*45) + finial;

    // 왕관은 발아래에 남긴다. 다섯 첨탑과 띠 중앙의 보석이 마지막에 달아오른다.
    float2 c = q-float2(0,.56);
    float prong = abs(c.x+.44*abs(c.y+.212)-.076);
    float archway = abs(length((c-float2(.101,-.307))*float2(1,.59))-.086);
    float crest = min(prong,archway + max(-c.y-.286,0));
    crest = min(crest,Stroke(c,float2(.184,-.28),float2(.163,-.07)));
    crest = min(crest,Stroke(c,float2(.18,-.096),float2(.348,-.26)));
    crest = min(crest,Stroke(c,float2(.348,-.26),float2(.245,.035)));
    float belt = abs(abs(c.y+.54*c.x*c.x)-.054)+max(c.x-.26,0);
    float jewel = abs(c.x+.56*abs(c.y)-.061);
    float crown = exp(-min(crest,min(belt,jewel))*62);
    float studs = saturate(1-length((c-float2(.173,-.017))*31))
                + saturate(1-length((c-float2(.185,-.289))*29));
    crown += .87*exp(-abs(length(c*float2(.65,1))-.125)*62)*smoothstep(.01,.05,c.y);
    float heart = saturate(1-length(c*float2(24,12)));
    ruby += crown*(1.85+1.12*heat) + heart;
    gold += crown*(.46+1.3*heat) + heart*(1.4+heat) + studs*2.1;
    return (float3(1,.143,.053)*ruby + float3(1,.65,.28)*gold) * (.83+.34*grit);
}

// 식은 잉걸은 검붉고 뜨거울수록 창백한 금빛으로 간다. 독은 같은 결의 황록색.
float3 Glow(float2 g, float progress)
{
    float finish = smoothstep(.73, 1, progress);
    float warm = saturate(g.y * .85 + .45 * finish);
    float3 core = Tint.g > Tint.r ? lerp(float3(.44,.58,.07), float3(.90,.95,.46), warm)
                                  : lerp(float3(1,.30,.055), float3(1,.72,.32), warm);
    return Tint * g.x * lerp(1, 3.0, Occlude) + core * g.y * lerp(.42, HOT, Occlude) * (1 + .35 * finish);
}

float4 MainPS(VSOut input) : COLOR0
{
    float progress = input.Color.r;
    float bar = input.Color.g;
    float lenFrac = input.Color.b;
    bool circle = bar < .3;
    bool thin = bar > .5 && bar < .85;
    bool bossMark = bar > .1 && bar < .95;
    float strength = input.Color.a * 4.0;   // 정점 알파 = 세기 / 4
    float2 uv = input.Tex;
    // 분기 밖에서: 화면 아래로 월드 1px 당 UV, 판정 단위(반경·반폭 = 1) / 월드 px
    float2 across = ddx(input.Tex) * PxPerWorld;
    float2 down = ddy(input.Tex) * PxPerWorld;
    float unitPx = max(length(float2(across.y, down.y)) * 2 * (circle ? CIRCLE_SPILL : BAR_SPILL), .0005);
    float2 screenUv = (input.World - Camera) / ViewSize;
    float4 g = Conform > .5 ? tex2Dlod(GroundSampler, float4(screenUv, 0, 0)) : float4(0,0,0,0);
    float standY = -100000;
    bool skin = true;    // 바닥이거나 위를 향한 면
    if (g.a > .5)
    {
        float4 nt = tex2Dlod(NormalSampler, float4(screenUv, 0, 0));
        skin = nt.a > .5 && nt.b * 2.0 - 1.0 > .6;
        standY = (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
        uv += down * (standY - input.World.y);
    }

    // 지형 끝을 넘어간 광휘가 허공에 뜨지 않도록 한다.
    float2 room = RoomEdge.xy + input.World - Camera;
    if (Conform > .5 && RoomEdge.z > 0 && room.y + abs(room.x)*.5 > RoomEdge.z) return float4(0,0,0,1);

    float3 light = 0;
    // 보스 문양은 빛 지도에서도 수직면을 제외한다. 같은 바닥 좌표가 벽 높이만큼 반복되는 현상을 막는다.
    [branch] if (skin || (Occlude < .5 && !bossMark))
    {
        // 앞 두 변 벽은 법선 길이가 0.75 라 바닥(.92~1)과 갈린다. 벽에는 비친 빛만 남기고 줄눈은 달구지 않는다.
        float seam = 0;
        [branch] if (Conform > .5 && g.a < .5)
        {
            float3 n = tex2Dlod(NormalSampler, float4(screenUv, 0, 0)).rgb * 2 - 1;
            [branch] if (length(n) > .85) seam = Seam(screenUv);
        }
        float2 heat;
        [branch] if (thin) heat = Fissure(uv, input.World, lenFrac, bar > .7, progress, seam);
        else
        {
            float2 at = Reach(uv, circle, lenFrac, unitPx);
            // 이셀라의 사격선은 처음부터 끝까지 한꺼번에 달궈지고, 방향이 고정되는 순간(발사 0.2초 전) 확 타오른다.
            if (bar > .85 && bar < .95)
            {
                at.y = .55 * (1 - saturate(at.x * unitPx));
                progress = lerp(progress * .72, 1, smoothstep(.81, .86, progress));
            }
            heat = Smolder(input.World, at.x, at.y, progress, seam);
        }
        light = Glow(heat, progress);
        [branch] if (circle && lenFrac > .5)
            light = light * .55 + RoyalSeal((uv*2-1)*CIRCLE_SPILL, input.World, progress) * lerp(.52,1.15,Occlude);
    }
    [branch] if (Occlude > .5 && !thin)
    {
        float2 lick = Licks(input.Tex, down, input.World, standY, circle, lenFrac, unitPx, progress);
        float3 tip = Tint.g > Tint.r ? float3(.36,.46,.04) : float3(1,.24,.035);
        float3 root = Tint.g > Tint.r ? float3(.80,.86,.30) : float3(1,.63,.22);
        light += (tip * lick.x + root * lick.y * lick.y * 1.3) * FLAME;
    }
    light *= strength;
    return float4(Mode < .5 ? light : (1-Tint)*saturate(max(light.r,light.g)),1);
}

// 바닥 무늬 빛(Decal — 2026-12-04 촛불 주술진): 그림 × 정점 색(premultiplied)을 가산으로. Occlude 와 같은 판정으로 유닛·세로 벽·앞 벽 픽셀은 칠하지 않는다
// (7층 가산으로 그렸더니 진 안에 선 주인공 다리와 앞 철창 위로 무늬가 덧칠됐다). 바닥 면에 맞추지 않은 화면(Conform 0)은 그대로.
float4 DecalPS(VSOut input) : COLOR0
{
    float4 c = tex2D(SpriteSampler, input.Tex) * input.Color;
    if (Conform > 0.5)
    {
        float2 screenUv = (input.World - Camera) / ViewSize;
        float4 g = tex2Dlod(GroundSampler, float4(screenUv, 0, 0));
        if (g.a > 0.5)
        {
            float4 nt = tex2Dlod(NormalSampler, float4(screenUv, 0, 0));
            if (!(nt.a > 0.5 && nt.b * 2.0 - 1.0 > 0.6))
                return float4(0, 0, 0, 0);
        }
    }
    return c;
}

technique GroundGlow
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};

// 기본 기법(Techniques[0])은 GroundGlow 로 둔다 — Decal 은 이름으로 고른다
technique Decal
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL DecalPS();
    }
};

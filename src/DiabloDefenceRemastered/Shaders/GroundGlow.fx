// 바닥 예고 불빛 (2026-11-15 사용자 요청 "붉은 궤적이 여전히 그림판으로 그린 느낌", "바닥에서 붉은 불빛이 나는 느낌으로").
// 예고 하나 = 둘레까지 넉넉한 사각형 하나. 텍스처 없이 픽셀마다 모양을 계산한다:
//  ① 원(G < 0.5): 사각형 -1..1 의 반지름 × CircleSpill — 1 이 판정 경계. 막대(G ≥ 0.5): u = 길이 방향, v = 폭 방향(사각형 폭 = 막대 폭 × BarSpill)
//  ② d = 경계 밖 거리(경계 단위, 안쪽은 0 이하) → 안쪽 은은한 빛 + 진행(R)만큼 더 밝게, 경계에 밝은 테, 바깥으로 지수 번짐
//  ③ 불빛 일렁임: 시간에 따라 흐르는 fbm 노이즈로 밝기를 흔든다
// Mode 0 = 가산(빛 지도·발광 — Tint × 값), 1 = 필터(빛 지도 곱하기 — (1 − Tint) × 값, 블렌드가 빛 × (1 − 이 값))
// 정점 색: R = 진행, G = 일반 원 0 / 보스 폭발·돌진·탄·벽 0.2·0.4·0.6·0.8 / 일반 막대 1, B = 막대 길이 비율 또는 원의 왕실 문장 여부, A = 세기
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

float Fbm(float2 p)
{
    float v = 0.0;
    float a = 0.5;
    for (int k = 0; k < 3; k++)
    {
        v += a * Noise(p);
        p = p * 2.07 + float2(13.0, 7.0);
        a *= 0.5;
    }
    return v;
}

// 바깥 경계는 고정하고 안쪽의 끊긴 룬과 균열만 점화한다.
float BlastMark(float2 p, float2 world, float progress)
{
    float r = length(p);
    float angle = atan2(p.y, p.x + 0.00001) * 1.909859; // 12등분
    float sector = abs(frac(angle + 0.5) - 0.5);
    float rune = abs(r - 0.84) + sector * 0.38;
    float cuts = 1.0 - smoothstep(0.009, 0.031, abs(rune - 0.078));
    float arc = (1.0 - smoothstep(0.006, 0.025, abs(r - 0.84))) * smoothstep(0.21, 0.28, sector);
    float stone = Noise(world * 0.075) * 0.64 + Noise(world * 0.25) * 0.19;
    float seam = abs(frac(angle * 0.5 + stone + 0.5) - 0.5) * r;
    float crack = (1.0 - smoothstep(0.005, 0.026, seam)) * (1.0 - smoothstep(0.55, 0.79, r));
    float lit = 1.0 - smoothstep(progress - 0.06, progress + 0.06, r);
    float edge = abs(r - 1.0);
    float rim = 1.55 * exp(-edge * 62.0) + 0.31 * exp(-edge * 13.0);
    float field = (0.10 + 0.21 * lit) * (1.0 - smoothstep(0.94, 1.0, r));
    return rim + field + (cuts + arc) * (0.38 + 0.94 * progress * progress) + crack * (0.07 + 1.22 * lit);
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
    float rim = exp(-abs(r-1)*92)*1.85 + exp(-abs(r-1)*20)*.39;
    float lace = abs(r-.82-.036*cos(sector*25)) + max(.2-sector,0);
    float notch = abs(frac(arc*32+.5)-.5) + abs(r-.895)*6;
    detail += .88*exp(-lace*84) + 1.55*saturate(1-3*notch);
    float ruby = rim + detail*(1.05+.8*lit) + barb*1.5 + .19*(1-smoothstep(.76,1,r));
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

float DirectionMark(float2 uv, float lenFrac, float shape, float progress)
{
    float s = (uv.x - 0.5) / max(lenFrac, 0.001) + 0.5;
    float y = abs(uv.y - 0.5) * BAR_SPILL * 2.0;
    if (shape < 0.5)
    {
        // 돌진의 양 끝은 선분 거리 판정과 같은 반원. 양옆 테두리 사이에서 화살촉만 진행한다.
        float aspect = 4.0 * lenFrac / max(1.0 - lenFrac, 0.001);
        float d = length(float2(max(abs(s - 0.5) - 0.5, 0.0) * aspect, y));
        float rim = exp(-abs(d - 1.0) * 28.0);
        float head = (s - progress) * aspect + 0.54 * y;
        float chevron = exp(-abs(head) * 18.0) + 0.52 * exp(-abs(head + 0.26) * 21.0);
        float fill = 0.08 + 0.15 * (1.0 - smoothstep(-0.15, 0.12, head));
        return rim * 1.46 + (fill + chevron * 1.6) * (1.0 - smoothstep(0.85, 1.0, d));
    }
    float ends = smoothstep(0.0, 0.11, s) * (1.0 - smoothstep(0.87, 1.0, s));
    if (shape > 0.7)
    {
        float drift = Noise(float2(s * 29.0, progress * 3.0));
        return ends * exp(-y * 2.8) * (0.45 + progress) * (0.4 + drift);
    }
    // 한 발마다 가는 불씨 하나. 진행 방향으로 끝이 가늘어지고 밝은 마디가 이동한다.
    float spark = exp(-abs(s - (0.19 + 0.62 * progress)) * 14.0);
    float core = exp(-y * (2.8 + 3.0 * saturate(s)));
    float ember = 0.52 + 0.58 * Noise(float2(s * 12.0 - progress * 2.0, y));
    return ends * (core * ((0.92 + 0.48 * progress) * ember + 2.45 * spark) + 0.13 * exp(-y * 1.5));
}

float4 MainPS(VSOut input) : COLOR0
{
    float progress = input.Color.r;
    float bar = input.Color.g;
    bool bossMark = bar > 0.1 && bar < 0.9;
    float strength = input.Color.a * 4.0;   // 정점 알파 = 세기 / 4
    float2 uv = input.Tex;
    float2 uvPerPx = ddy(input.Tex);   // 화면 아래로 타깃 1px 당 UV(분기 밖에서)
    if (Conform > 0.5)
    {
        float2 screenUv = (input.World - Camera) / ViewSize;
        float4 g = tex2Dlod(GroundSampler, float4(screenUv, 0, 0));
        if (g.a > 0.5)
        {
            float4 nt = tex2Dlod(NormalSampler, float4(screenUv, 0, 0));
            float up = (nt.a > 0.5 && nt.b * 2.0 - 1.0 > 0.6) ? 1.0 : 0.0;
            // 보스 문양은 빛 지도에서도 수직면을 제외한다. 같은 바닥 좌표가 벽 높이만큼 반복되는 현상을 막는다.
            if ((Occlude > 0.5 || bossMark) && up < 0.5)
                return float4(0, 0, 0, 1);
            float groundY = (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
            uv += uvPerPx * ((groundY - input.World.y) * PxPerWorld);
        }
    }

    if (bossMark)
    {
        // 왕의 내려찍기와 낙인 모두 발동 이펙트와 같은 앞벽 경계에서 끊는다.
        float2 room = RoomEdge.xy + input.World - Camera;
        if (bar < .3 && Conform > .5 && RoomEdge.z > 0 && room.y + abs(room.x)*.5 > RoomEdge.z) return float4(0,0,0,1);
        [branch] if (bar < .3 && input.Color.b > .5)
        {
            float3 seal = RoyalSeal((uv*2-1)*CIRCLE_SPILL,input.World,progress)*strength;
            if (Occlude > .5) seal *= 1.85;
            return float4(Mode < .5 ? seal : (1-Tint)*saturate(seal.r),1);
        }
        float mark = bar < 0.3 ? BlastMark((uv * 2.0 - 1.0) * CIRCLE_SPILL, input.World, progress)
                               : DirectionMark(uv, input.Color.b, bar, progress);
        float power = mark * strength;
        return float4(Mode < 0.5 ? Tint * power : (1.0 - Tint) * saturate(power), 1.0);
    }

    float d;          // 경계 밖 거리(경계 단위)
    float filled;     // 진행 안이면 1
    float2 np;        // 노이즈 자리
    if (bar < 0.5)
    {
        float r = length(uv * 2.0 - 1.0) * CIRCLE_SPILL;
        d = r - 1.0;
        filled = r <= progress ? 1.0 : 0.0;
        np = uv * 6.0;
    }
    else
    {
        float lenFrac = max(input.Color.b, 0.01);
        float pad = (1.0 - lenFrac) * 0.5;
        float s = (uv.x - pad) / lenFrac;                   // 0..1 = 막대 안 길이 방향
        float across = abs(uv.y - 0.5) * BAR_SPILL * 2.0;    // 1 = 막대 폭 경계
        float along = max(max(-s, s - 1.0), 0.0) / max(lenFrac, 0.01) * 0.5 * BAR_SPILL;   // 끝 밖 거리(대략 폭 단위)
        d = max(across - 1.0, along);
        filled = (s >= 0.0 && s <= progress) ? 1.0 : 0.0;
        np = float2(uv.x * 10.0 / max(lenFrac, 0.2), uv.y * 3.0);
    }

    float flick = 0.75 + 0.5 * Fbm(np + float2(Time * 0.9, -Time * 1.3));   // 불빛 일렁임
    float inside = d <= 0.0 ? (0.35 + 0.45 * filled) * flick : 0.0;
    float rim = exp(-(d * d) / 0.006) * (0.6 + 0.2 * flick);
    float spill = exp(-max(d, 0.0) * 5.0) * 0.45 * flick * (d > 0.0 ? 1.0 : 0.0);
    float v = (inside + rim + spill) * strength;

    float3 c = Mode < 0.5 ? Tint * v : (1.0 - Tint) * saturate(v);
    return float4(c, 1.0);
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

// 바닥 예고 불빛 (2026-11-15 사용자 요청 "붉은 궤적이 여전히 그림판으로 그린 느낌", "바닥에서 붉은 불빛이 나는 느낌으로").
// 예고 하나 = 둘레까지 넉넉한 사각형 하나. 텍스처 없이 픽셀마다 모양을 계산한다:
//  반경과 반폭은 판정에 고정한다. 내부와 가장자리는 입체 잡음과 진행률을 따라 발광한다.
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

// 화염 주문과 같은 입체 잡음. 큰 소용돌이가 작은 불실의 경로를 휜다.
// 판정까지의 거리는 왜곡하지 않고 테 안쪽에서만 불꽃을 움직인다.
float3 Current(float2 q, float t)
{
    float3 curl = tex3Dlod(NoiseSampler, float4(q, t, 0)).rgb;
    float3 fine = tex3Dlod(NoiseSampler, float4(q * 2.17 + curl.rg * .31, -t * 1.35, 0)).rgb;
    float cloud = dot(curl, float3(.46,.29,.12)) + .13 * fine.r;
    float thread = 1 - smoothstep(.008,.095,abs(cloud + .19 * fine.g - .595));
    return float3(cloud, thread, fine.b);
}

// 얇은 잔광은 석재 위에 남기고, 가장 뜨거운 마디와 불티만 블룸에 보낸다.
float3 Kindle(float aura, float hot, float progress)
{
    float finish = smoothstep(.73,1,progress);
    float3 core = lerp(float3(1,.52,.14), float3(1,.84,.46), finish);
    if (Tint.g > Tint.r) core = float3(.87,1,.23);
    return Tint * aura + core * hot * lerp(.38, 2.85 + finish, Occlude);
}

float3 CircleSpell(float2 p, float2 world, float progress, bool seal)
{
    float r = length(p);
    float edge = abs(r - 1);
    float t = Time * .42 + progress * .36;
    float2 spin = float2(-p.y,p.x);
    float2 q = p * (.93 + .18*r) + spin * (.62*r - .31);
    float sn, cs;
    sincos(t,sn,cs);
    q = q * cs + float2(-q.y,q.x) * sn;
    float3 flow = Current(q + .13 * p * sin(5*r - t*4), .36*t);
    float grain = Noise(world * .24);
    float charge = progress * progress;
    float heat = smoothstep(.28,.74,flow.x);
    float sparkle = smoothstep(.73,.96,flow.z) * smoothstep(.55,.78,grain);
    // 안쪽으로 말려 드는 불꽃과 바닥을 가로지르는 마력의 맥. 바깥 테는 고정.
    float body = 1 - smoothstep(.965,1.005,r);
    float flame = exp(-edge * lerp(26,3.6,heat));
    float rim = exp(-edge * 73);
    float wave = abs(r - (.08 + .86*progress) + .12*(flow.x-.5));
    float pulse = exp(-wave * 18);
    float mist = (.22 + heat) * (.31 + flow.y + .4*grain);
    float aura = rim * (.8 + heat) + .32 * exp(-edge * 12)
                + flame * (.16 + .65 * mist) * (1 - smoothstep(1,1.12,r));
    float hot = rim * (.12 + heat * heat) + flame * body * (flow.y * heat + sparkle * 2);
    if (!seal)
    {
        aura += body * (.065 + mist * (.15 + .28*charge + pulse*.61));
        hot += body * ((pulse + .28*charge) * (heat*.52 + flow.y*.76) + sparkle*heat*2.7);
    }
    return Kindle(aura, hot * (.57 + .69*progress), progress);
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

// 선분의 실제 반폭으로 정규화한다. 돌진·관통 사격은 양 끝까지 둥근 판정이며
// 가는 탄도와 촉수 외곽은 선분마다 잘리지 않도록 빛의 꼬리를 짧게 남긴다.
float3 PathSpell(float2 uv, float2 world, float lenFrac, float shape, float progress)
{
    float s = (uv.x - .5) / max(lenFrac,.001) + .5;
    float aspect = 4 * lenFrac / max(1 - lenFrac,.001);
    float x = s * aspect;
    float y = (uv.y - .5) * BAR_SPILL * 2;
    float d = length(float2(max(abs(s-.5)-.5,0)*aspect, y));
    float t = Time * .61 + progress*.73;
    if (shape > .5 && shape < .85)
    {
        bool wall = shape > .7;
        // 휩쓸기 조각은 바닥의 같은 위치에서 같은 불길을 읽는다.
        // 마디 양 끝의 밝기를 서로 보완해 이음새에 점선이나 겹빛이 생기지 않게 한다.
        float2 q = wall ? world*.018 + float2(-Time*.42,Time*.28) : float2(x*.038-t,y*.29);
        float3 strand = Current(q, wall ? Time*.31 : t*.45);
        float taper = smoothstep(-.6,.6,(.5-abs(s))*aspect);
        float flick = smoothstep(.19,.73,strand.x);
        float filament = exp(-abs(y + (strand.x-.5)*1.52)*3.9);
        float spark = wall ? progress*progress : exp(-abs(s-(.12+.78*progress))*19);
        float trail = exp(-abs(y)*1.56) * (.52 + flick + strand.y*.65);
        float wisp = exp(-abs(y)*.86) * strand.y * flick;
        return Kindle(taper * (trail + filament + wisp) * (.42 + .47*progress),
                      taper * (filament*(.19 + flick*1.8*spark) + wisp*1.46),progress);
    }

    float3 w = Current(float2(x*.083 - t, y*.41 + sin(x*.78 - t*3)*.09), .33*t);
    float edge = abs(d-1);
    float rim = exp(-edge*23);
    float body = 1 - smoothstep(.93,1.015,d);
    float heat = smoothstep(.24,.76,w.x);
    float plume = exp(-edge * (9 - heat*6));
    float ember = smoothstep(.76,.98,w.z) * smoothstep(.34,.71,w.x);
    float v = w.x + .56*w.y;
    float aura = rim*(.74 + heat*.81) + plume * (.2 + .35*v);
    float hot = rim*(.06 + .44*heat) + plume*body*(.55*w.y*heat+1.7*ember);
    if (shape > .85 && shape < .95)
    {
        // 이셀라. 발사 0.2초 전 방향 고정과 함께 바깥 선이 금빛으로 변한다.
        float charge = smoothstep(0,.82,progress);
        float lock = smoothstep(.82,.86,progress);
        float width = lerp(.055,1,charge) + (w.x-.5)*.25*sin(charge*3.14159);
        float fill = 1 - smoothstep(width-.1,width+.035,d);
        aura += fill*(.16 + .68*v) + exp(-abs(d-width)*14)*.47;
        hot += exp(-d*11)*(1.04 + heat) + fill*(.56*w.y + heat*lock*.47) + rim*lock*1.6;
    }
    else
    {
        // 돌진 경로의 불길은 진행 방향으로 뻗고, 밝은 파두가 끝점에 도달할 때 발동한다.
        float front = (s-progress)*aspect + .65*abs(y) + .34*(w.x-.5);
        float wake = exp(-abs(front)*1.4);
        float swept = 1 - smoothstep(-.45,.16,front);
        aura += body * (.1 + v * (.12 + swept*.34 + wake*.65));
        hot += body * (wake*(.39 + w.y + heat) + ember*1.9 + w.y*heat*.43*swept);
    }
    return Kindle(aura,hot,progress);
}

float4 MainPS(VSOut input) : COLOR0
{
    float progress = input.Color.r;
    float bar = input.Color.g;
    bool bossMark = bar > 0.1 && bar < 0.95;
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

    // 지형 끝을 넘어간 광휘가 허공에 뜨지 않도록 한다.
    float2 room = RoomEdge.xy + input.World - Camera;
    if (Conform > .5 && RoomEdge.z > 0 && room.y + abs(room.x)*.5 > RoomEdge.z) return float4(0,0,0,1);
    float3 light;
    [branch] if (bar < .3)
    {
        float2 p = (uv*2-1)*CIRCLE_SPILL;
        bool royal = input.Color.b > .5;
        light = CircleSpell(p,input.World,progress,royal);
        [branch] if (royal)
            light += RoyalSeal(p,input.World,progress) * lerp(.52,1.15,Occlude);
    }
    else light = PathSpell(uv,input.World,input.Color.b,bar,progress);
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

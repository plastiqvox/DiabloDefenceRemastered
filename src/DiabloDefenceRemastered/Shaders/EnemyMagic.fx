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
float4 RoomEdge;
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

// 관통 화살. 쇠촉과 살대가 보이는 굵은 화살을 불길이 감싼다. 불길은 촉에서 눌리고 뒤로 갈수록 갈래갈래 찢긴다
// (2026-12-23 사용자 "너무 화살표인데"). 윤곽선을 밝히면 기호로 읽히므로 촉에는 테두리를 두지 않고 달궈진 쇠의 면으로만 드러낸다.
#define LANCE float2(200,64)
#define LANCE_TAIL 165
float4 LancePS(VSOut i) : COLOR0
{
    clip(i.World.z + 2 - Ground(i.World.xy));
    float2 p = (i.UV - float2(.88,.5)) * LANCE;
    float seed = i.Color.b * 7;
    float tail = saturate((4 - p.x) / LANCE_TAIL);
    // 발사 직후에는 지나온 거리까지만 불꼬리를 편다.
    float shown = smoothstep(-26, 6, p.x + LANCE_TAIL * i.Color.a);
    float3 n = Noise(float3(p.x*.0105 + Time*3.3, p.y*.030 + seed, Time*.55));
    float3 m = Noise(float3(p.x*.027 + Time*5.6, p.y*.075 - seed, Time*1.1));
    float y = p.y + (n.g-.5)*46*tail*tail + (m.g-.5)*13*tail;

    // 불길: 촉 앞에서 둥글게 눌렸다가 뒤로 좁아지며 찢어진다
    float nose = saturate((p.x + 8) / 28);
    float wide = lerp(11.5, 6, tail) * sqrt(saturate(1 - nose*nose));
    float d = abs(y) / max(wide, .01);
    float torn = m.r*.55 + n.r*.45;
    float fire = saturate(1.12 - d + (torn-.5)*2.5 - tail*.95) * shown * (1 - smoothstep(.74, 1, tail));
    float heat = saturate(fire*1.2 - tail*.62 - d*.30 + (m.b-.5)*.75);
    float3 burn = lerp(float3(.46,.026,.004), float3(1.15,.27,.026), smoothstep(.04,.46,heat));
    burn = lerp(burn, float3(1.34,.86,.40), smoothstep(.55,.98,heat));
    float a = smoothstep(.03,.36,fire);

    // 그을음은 불길 뒤에서 넓게 풀린다
    float soot = saturate(n.b*1.6 - .42 - abs(y)/(7+15*tail)) * smoothstep(.18,.5,tail) * (1-tail) * shown * .72;
    float3 rgb = lerp(float3(.040,.028,.025)*soot, burn, a);
    a = max(a, soot);

    // 화살: 살대, 깃, 버들잎 모양 쇠촉
    float shaft = (1-smoothstep(1.2,2.0,abs(p.y))) * step(-60,p.x) * step(p.x,5);
    float quill = saturate((p.x + 60) / 18);
    float fin = (1-smoothstep(-.5,.6,abs(p.y) - 4.6*(1-quill))) * step(-60,p.x) * step(p.x,-42) * step(.32,frac(p.x*.29 + abs(p.y)*.22));
    float leaf = p.x > 2 ? 5.6*pow(saturate((20-p.x)/18),.8) : 5.6*saturate((p.x+7)/9);
    float blade = 1-smoothstep(-.5,.7,abs(p.y)-leaf);
    float3 wood = lerp(float3(.19,.060,.024), float3(1.0,.24,.03), smoothstep(.50,.68,m.g)*.85);
    // 불 속에서 달궈진 쇠. 검게 두면 불길에 뚫린 구멍으로 보인다. 능선과 끝이 밝고 아랫면은 어둡다
    float3 iron = lerp(float3(.40,.085,.022), float3(1.30,.62,.22), smoothstep(-2,17,p.x))*(1-.55*saturate(p.y*.28)) + float3(.62,.36,.17)*exp(-abs(p.y+.5)*1.3);
    float body = max(blade, max(shaft, fin*.9)) * smoothstep(-26,6,p.x + LANCE_TAIL * i.Color.a + 26);
    float cover = lerp(.40,.12,blade) * smoothstep(.45,.95,heat);    // 센 불길은 살대를 덮고 쇠촉은 남긴다
    rgb = lerp(rgb, lerp(wood, iron, blade), body*(1-cover));
    a = max(a, body);

    // 떨어져 나가는 불티
    [unroll] for (int k = 0; k < 6; k++)
    {
        float t = frac(seed + k*.374 + Time*(2.3+.21*k));
        float2 at = float2(-14 - t*(70+15*k), sin(seed*9+k*17)*(5+19*t));
        float spark = DotMask((float2(p.x,y)-at)/float2(3.0,1.1))*(1-t*t)*shown;
        rgb += float3(1.4,.52,.08)*spark;
        a = max(a,spark);
    }
    float halo = DotMask((p-float2(2,0))/float2(22,22));
    rgb += float3(.40,.075,.010)*halo*halo*(1-a);
    return float4(rgb, a);
}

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

// 심판의 낙인. p의 원점은 예고 중심, 1은 예고 원의 반경. 충격파와 솟는 혼령을 한 번에 그린다.
float4 SentencePS(VSOut i) : COLOR0
{
    // 외벽 아래 합성한 석축에는 바닥 깊이가 없다. 원경과 동일한 경계에서 자른다.
    float2 room = RoomEdge.xy + i.World.xy - Camera;
    if (RoomEdge.z > 0) clip(RoomEdge.z - abs(room.x)*.5 - room.y);
    float ground = Ground(i.World.xy);
    clip(max(i.World.z, i.World.y) + 2 - ground);
    float2 p = (i.UV - float2(.5,.7)) * float2(2.4,4);
    float t = i.Color.a, seed = i.Color.r * 17;
    float r = length(p);
    float rise = 1 - exp(-12*t);
    float3 uvw = float3(p * float2(.41,.19) + float2(seed,t*.62), seed + t*.4);
    float3 n = Noise(frac(uvw));
    float3 fine = Noise(frac(uvw*3.3 + .17*n));

    // 판정 직후부터 밝은 금이 퍼지고 바깥쪽부터 재로 흩어진다.
    float wave = saturate(.28 + t*3.1);
    float edge = abs(r - wave + (n.g-.5)*.30 + (fine.g-.5)*.12);
    float shock = (.62*exp(-edge*26)*smoothstep(.34,.66,fine.b*.6+n.r*.4) + .30*exp(-edge*10)) * (1-smoothstep(.12,.44,t));
    float seal = (1-smoothstep(.86,1.02,r)) * (1-smoothstep(.04,.54,t));
    float angle = atan2(p.y,p.x+.00001);
    float cracks = abs(sin(angle*6 + 2.4*n.g + .95*fine.g)) * r;
    float flare = seal * (exp(-cracks*15)*smoothstep(.40,.72,fine.b+.18*n.r) + .8*exp(-r*4));
    float3 color = float3(.92,.20,.23)*shock + float3(1,.24,.27)*flare + float3(.14,.008,.020)*seal;

    // 핏빛 막이 찢어지며 위로 휘감긴다. 뿌리부터 옅어지고 끝이 한 박자 늦게 사라진다.
    float h = -p.y;
    float head = .39 + rise*1.49 + (n.b-.5)*1.17 + (fine.g-.5)*.41;
    float body = smoothstep(-.23,.05,h) * (1-smoothstep(head-.46,head,h))
               * (1-smoothstep(.24,.96,t)) * smoothstep(t*1.4-.96,t*1.4-.46,h);
    float curl = .15*sin(h*5 - t*9 + seed) * saturate(h*.74) + (n.r-.5)*.38;
    float x = abs(p.x + curl + (fine.r-.5)*.17);
    float w = .43 - .18*saturate(h*.6) + (n.g-.5)*.48;
    float smoke = (1-smoothstep(w-.12,w+.19,x)) * body;
    float stream = abs(n.b+.29*fine.r-.68);
    float flame = smoke * (.30*exp(-x*6) + .55*exp(-stream*13)*smoothstep(.30,.70,fine.g) + .20*exp(-abs(x-w)*12) + .24*smoothstep(.42,.74,fine.b));
    float core = exp(-x*23)*body*(1-smoothstep(.05,.46,t));
    color += float3(.13,.008,.022)*smoke + float3(.90,.048,.085)*flame + float3(1,.62,.62)*core;
    float alpha = saturate(.47*seal + .33*shock + .76*smoke);
    // 같은 자리에 선 캐릭터의 윤곽을 남긴다.
    float cover = abs(ground-i.World.z)<2 && h>.08 ? .28 : 1;
    return float4(color,alpha)*cover;
}

// 왕홀 내려찍기. 판정 틱에 바깥 테두리와 금이 함께 번쩍이고, 충격파만 뒤따라 퍼진다.
float4 JudgmentPS(VSOut i) : COLOR0
{
    float2 room = RoomEdge.xy + i.World.xy - Camera;
    if (RoomEdge.z > 0) clip(RoomEdge.z - abs(room.x)*.5 - room.y);
    float ground = Ground(i.World.xy);
    clip(max(i.World.z, i.World.y) + 2 - ground);
    float2 p = (i.UV-.5)*2.4;
    float r = length(p);
    clip(1.19-r);
    float t = i.Color.a, seed = i.Color.r*19;
    float3 uvw = float3(p*.53,seed);
    float3 stone = Noise(uvw);
    float3 grit = Noise(uvw*4.7 + stone*.21);
    float3 ash = Noise(uvw*1.85 + float3(0,t*.46,t*.51) + grit*.09);
    float rough = (stone.g-.5)*.13 + (grit.r-.5)*.048;
    float edge = abs(r - 1 + rough*.46);
    float outside = 1-smoothstep(1,1.18,r);
    float inside = 1-smoothstep(.93,1.01,r + rough);
    float flash = exp(-t*8);
    float fade = 1-smoothstep(.25, .98, t);

    // 두 갈래로 찢어진 금은 바닥에 고정하고 남은 열기만 흔들린다.
    float angle = atan2(p.y,p.x+.00001) + seed;
    float ray = angle*7 + stone.r*3.7 + grit.g*1.25;
    float split = abs(sin(ray))*r;
    float branch = abs(sin(ray*2.0 + r*8 + stone.b*4))*r;
    float fissure = exp(-split*33) + .53*exp(-branch*45)*smoothstep(.32,.7,grit.b);
    float heat = saturate(1.3 - t*1.32 + (ash.r-.5)*1.3);
    float torn = smoothstep(.36,.68,grit.b*.6+stone.b*.4);
    float cracks = inside * (fissure*(.16+.84*torn) + .22*exp(-split*7)) * heat * smoothstep(.02,.14,r);
    float front = 1 - .88*pow(saturate(1-t*4.1),2);
    float d = abs(r - front + rough);
    float wave = (exp(-d*64) + .37*exp(-d*14)) * (1-smoothstep(.15,.43,t));
    float rim = (exp(-edge*70)+.36*exp(-edge*15)) * (.22+.78*smoothstep(.34,.66,ash.g*.55+grit.r*.45)) * (1-smoothstep(.16,.56,t));
    float plume = exp(-abs(r-front+rough*2)*8) * smoothstep(.29,.77,ash.g+.24*grit.g);
    float fire = plume * smoothstep(.44,.82,ash.b+.26*grit.r) * heat;
    // 충격으로 튀는 파편은 각도마다 다른 속도로 날아가다가 꺼진다.
    float sector = angle * (96.0/6.2831853);
    float rand = frac(sin(floor(sector)*13.41)*3821.7);
    float travel = saturate(t*(1.5+rand));
    float2 spark = float2((frac(sector)-.5)*r, r-(.44+.76*rand)*travel*(2-travel));
    float sparks = DotMask(spark/float2(.064,.012+.043*(1-travel))) * (1-travel) * smoothstep(.02,.12,t);
    float3 col = float3(1,.42,.44)*(wave+flash*exp(-r*5)*1.7)
               + float3(1.7,.78,.78)*sparks
               + float3(1,.075,.12)*(rim+cracks)
               + float3(.66,.018,.045)*(1.25*fire+.38*inside*flash+.34*plume)
               + float3(.24,.010,.026)*inside*heat*smoothstep(.36,.72,ash.b*.6+ash.r*.4)
               + float3(.10,.026,.036)*plume;
    float opacity = saturate(.37*inside*heat + .36*plume + .36*wave);
    float cover = abs(ground-i.World.z)<2 && p.y<-.04 ? .23 : 1;
    return float4(col,opacity) * (cover * fade * outside);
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

// 바닥 가까이 흐르는 검은 베일. 옷자락에서 떨어져 나온 가느다란 실만 푸른빛을 띤다.
float4 HemPS(VSOut i) : COLOR0
{
    clip(i.World.z + 2 - Ground(i.World.xy));
    float2 p = float2(2*i.UV.x-1,i.UV.y);
    float phase = i.Color.r*6.2831853;
    float3 n = Noise(float3(p.x*0.45+phase,p.y*0.48-Time*0.19,Time*0.09));
    float3 fine = Noise(float3(p.x*1.5+n.g*0.36,p.y*0.85-Time*0.38,phase+Time*0.17));
    float x = p.x + (n.g-0.5)*0.48 + 0.11*sin(p.y*6+phase+Time*1.8);
    float width = 0.26+p.y*0.41;
    float cloud = (1-smoothstep(0.0,width,abs(x))) * (1-smoothstep(0.78,0.99,abs(p.x)));
    cloud *= smoothstep(0.04,0.47,p.y)*(1-smoothstep(0.57,1.0,p.y));
    float threads = smoothstep(0.38,0.83,fine.g*0.66+n.b*0.47);
    float curl = 1-smoothstep(0.01,0.18,abs(x+0.22*sin(9*p.y+phase+Time*1.6)+(fine.r-0.5)*0.42));
    float wisp = (0.17+threads)*(0.33+curl)*cloud;
    float3 smoke = float3(0.043,0.058,0.069)*cloud + float3(0.19,0.36,0.39)*wisp;
    return float4(smoke,cloud*0.65+wisp*0.25)*i.Color.a;
}

// 골편의 중심은 판정과 같은 궤도에 고정한다. 깨진 단면과 휘감는 두 가닥만 탄별로 다르다.
float4 ShardPS(VSOut i) : COLOR0
{
    clip(i.World.z + 2 - Ground(i.World.xy));
    float2 p = (i.UV-float2(0.75,0.5))*float2(64,32);
    float seed = i.Color.r;
    float t = Time*7.3 + seed*21.0;
    float3 n = Noise(float3(p.x*0.042+Time*0.81,p.y*0.075+seed,Time*0.29));
    float tail = saturate(-p.x/46);
    float reach = 1-smoothstep(i.Color.g*0.79,i.Color.g*0.79+0.20,tail);
    float taper = reach*(1-smoothstep(-2,11,p.x))*(1-smoothstep(11,15,abs(p.y)));
    float angle = p.x*(0.13+0.05*seed) + t*0.72 + (n.g-0.5)*0.52;
    float y = p.y + (n.r-0.5)*(2+4*tail);
    float coil = sin(angle)*(4.1+2.3*tail);
    float front = exp(-abs(y-coil)*0.78)*(0.64+0.36*cos(angle));
    float back = exp(-abs(y+coil)*0.55)*(0.64-0.36*cos(angle));
    float mist = exp(-abs(y)*0.25)*(0.48+n.g);
    float spirit = (front+back+mist*0.62)*taper*(1-tail*0.83);
    float3 rgb = float3(0.14,0.37,0.32)*spirit + float3(0.055,0.14,0.14)*DotMask(p/15);
    float u = (p.x+8)/18;
    float ridge = p.y + (seed-0.5)*p.x*0.42 + 0.56*sin(u*5+seed*6);
    float fracture = abs(frac(u*3.8+seed)-0.48);
    float width = (3.8+seed*1.6)*(1-saturate(u))*(0.78+fracture*0.64);
    float base = -8.0 + abs(p.y)*0.86 + 1.4*sin(p.y*2.3+seed*22);
    float bone = smoothstep(base-0.6,base+0.5,p.x)*(1-smoothstep(9.3,10.5,p.x));
    bone *= 1-smoothstep(width-0.42,width+0.42,abs(ridge));
    float bevel = smoothstep(-0.2,0.6,-ridge+0.34*sin(u*9));
    float3 ivory = lerp(float3(0.32,0.27,0.18),float3(0.94,0.85,0.63),bevel);
    ivory += float3(0.42,0.54,0.49)*exp(-abs(ridge)*1.95);
    rgb = lerp(rgb,ivory,bone) + float3(0.11,0.24,0.20)*front*taper*(1-tail);
    return float4(rgb,saturate(bone+0.38*spirit))*i.Color.a;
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
technique Lance { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL LancePS(); } };
technique Arrow { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL ArrowPS(); } };
technique Shard { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL ShardPS(); } };
technique Hem { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL HemPS(); } };
technique Soul { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL SoulPS(); } };
technique Impact { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL ImpactPS(); } };
technique Sentence { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL SentencePS(); } };
technique Judgment { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL JudgmentPS(); } };
technique Veil { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL VeilPS(); } };

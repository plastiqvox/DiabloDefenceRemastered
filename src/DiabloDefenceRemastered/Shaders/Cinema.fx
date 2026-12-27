// 숲길 도입부. 일러스트의 물감 색을 유지하고 마지막 단계에서만 암전과 필름 결을 더한다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0
    #define PS_SHADERMODEL ps_4_0
#endif

float4x4 MatrixTransform;
float Time, Light, Blend;
float2 CutTime; // 관을 넘는 진행률, 성문 장면 경과 시간
float3 Camera;
float4 StageTime; // 뚜껑 밀기, 손 짚기, 지팡이 소환, 얼굴 장면 기준 경과 시간
float3 Frame; // 주인공 원화의 가로 중심, 윗변, 높이
texture Source, Body, Poses, Wand, Previous, CloudLayer, TreeLayer, DepthLayer;
#define PAINT(n,t) sampler2D n = sampler_state { Texture = <t>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
PAINT(Paper, Source)
PAINT(Coat, Body)
PAINT(Heads, Poses)
PAINT(Staff, Wand)
PAINT(LastShot, Previous)
PAINT(Clouds, CloudLayer)
PAINT(Branches, TreeLayer)
PAINT(DepthMap, DepthLayer)

struct QuadIn { float4 Pos : POSITION0; float4 Color : COLOR0; float2 UV : TEXCOORD0; };
struct QuadOut { float4 Position : SV_POSITION; float2 UV : TEXCOORD0; float4 Color : COLOR0; };
QuadOut QuadVS(QuadIn i) { QuadOut o; o.Position = mul(i.Pos, MatrixTransform); o.UV = i.UV; o.Color = i.Color; return o; }

float Hash(float2 p)
{
    float3 s = frac(p.xyx * float3(.1031, .1030, .0973));
    s += dot(s, s.yzx + 33.33);
    return frac((s.x+s.y)*s.z);
}
float Noise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f*f*(3 - 2*f);
    return lerp(lerp(Hash(i), Hash(i+float2(1,0)), f.x), lerp(Hash(i+float2(0,1)), Hash(i+1), f.x), f.y);
}
float Fog(float2 uv)
{
    float2 p = uv*float2(4,9) - float2(Time*.24, .07*Time);
    return .56*Noise(p) + .28*Noise(p*2.1 + Time*.19) + .16*Noise(p*5.9);
}
float Pool(float2 uv, float2 at, float size)
{
    float2 q = (uv-at)*float2(1.778,1)/size;
    return exp(-dot(q,q));
}
float Flame(float t) { return .68 + .18*sin(t*11.3) + .13*sin(t*16.8 + sin(t*5.4)); }

// moon.png의 달과 낙엽은 원화 좌표를 쓴다. 구름은 달과 나뭇가지 사이에서 흐른다.
static const float2 SkySize = float2(1672,941);
float4 CanopyPS(QuadOut i) : COLOR0
{
    // 시점은 관 안에 고정한다. 구름이 움직일 여백을 사방에 5%씩 남긴다.
    float2 uv = .05 + .90*i.UV;
    float2 p = uv*SkySize;
    float2 d = p - float2(990,458);
    float r = length(d);
    float t = StageTime.x - 2.0;
    float3 silver = float3(.62,.78,.96);

    // 먼 구름이 지나가도 달과 달무리의 중심은 움직이지 않는다.
    float3 c = tex2D(Clouds,(p-float2(23,3)*t)/SkySize).rgb;
    float halo = exp(-r*.0056);
    float glow = exp(-max(0,r-41)*.030);
    c += silver*(.38*halo+.26*glow)*(1-c);
    float disc = 1-smoothstep(40,42,r);
    c = lerp(c,tex2D(Paper,uv).rgb,disc);

    // 같은 구름 그림에서 은빛으로 물든 가장자리를 얇은 앞구름으로 쓴다.
    float2 wisp = float2(1020,350) + d*.82 - float2(59,8)*t;
    float veil = smoothstep(.28,.68,tex2D(Clouds,wisp/SkySize).g);
    c = lerp(c,silver*(.32+.33*halo),veil*halo*.52);

    // 잔가지 끝까지 투명도에 맞춰 합성한다. TextureStore가 이미 알파를 곱했다.
    float4 trees = tex2D(Branches,uv);
    return float4(trees.rgb*.91 + c*(1-trees.a),1);
}

float4 InsidePS(QuadOut i) : COLOR0
{
    float2 uv = i.UV;
    float age = Time - 1.35;
    float beat = frac(age/.75)*.75;
    float strike = step(0,age)*step(age,2.20)*exp(-beat*6);
    float ageOpen = max(StageTime.x, 0);
    float open = .12*smoothstep(0,.36,ageOpen) + .88*smoothstep(.5,2.06,ageOpen);
    // 시점은 관 안. 왼쪽 가장자리를 축으로 들리는 널과 시선이 만나는 점을 찾는다.
    float angle = 2.13*open + .027*strike*abs(sin(beat*19)) + .04*sin(ageOpen*13)*open*(1-open);
    float2 ray = (uv-.5)*.987+.5 + .005*strike*float2(sin(Time*74),cos(Time*51));
    // 먼저 들리는 위쪽 모서리와 뒤늦게 따라오는 아래쪽. 널 옆면의 두께와 거친 단면을 남긴다.
    ray.x += (ray.y-.5)*(.22*sin(angle)+.06*open) + .035*open;
    float x = ray.x / max(.001, cos(angle) - (ray.x-.5)*sin(angle));
    float2 oak = float2(x, .5 + (ray.y-.5)*.65*(1+x*sin(angle)));
    float3 wood = tex2D(Paper,oak).rgb;
    float seams = smoothstep(.08,.33,wood.b-wood.r);
    float leak = smoothstep(.70,1,x)*(.15+strike*.69+.41*open);
    float3 c = wood*(.43+.34*strike+.28*open) + wood.b*float3(.40,.60,.92)*(leak+seams*(.72+strike));
    c += float3(.18,.30,.48)*strike*seams;
    float side = ray.x - (cos(angle)+.5*sin(angle))/(1+sin(angle));
    float cut = Noise(float2(uv.y*146,uv.y*12));
    side += (cut-.5)*.004*open;
    float width = .026*sin(angle);
    float3 endGrain = tex2D(Paper,float2(.92+side,uv.y)).rgb*(.28+.62*cut);
    endGrain += float3(.09,.13,.17)*cut;
    c = lerp(c,endGrain,smoothstep(-.001,.001,side));
    float cover = 1-smoothstep(-.001,.001,side-width);
    float3 leakLight = float3(.26,.40,.60)*exp(-abs(side-width)*52)*smoothstep(.01,.4,open);
    return float4(c*cover+leakLight,cover);
}

float2 HighCloud(float2 d)
{
    return float2(.67,.31)+(d*.82-float2(57,7)*(Time-13))/SkySize;
}

// *_depth.png의 R은 능선 위 하늘, G는 안개가 지나는 골, B는 앞에서 가리는 물체다.
// 가지 사이의 작은 틈은 원화에서 한 번 더 가른다. 달 원반만 원화에서 읽고 구름은 두 거리에서 흘린다.
float3 Night(float3 paint, float sky, float2 uv, float2 moon, float radius)
{
    float aperture = sky*smoothstep(.17,.32,paint.b);
    float2 d = uv*SkySize-moon;
    float r = length(d)/radius;
    float2 farUV = float2(.651,.255)+(d*1.02-float2(24,3)*(Time-13))/SkySize;
    float cloud = tex2D(Clouds,farUV).g;
    float veil = smoothstep(.32,.59,tex2D(Clouds,HighCloud(d)).g);
    float halo = exp(-max(0,r-1)*.64);
    float3 silver = float3(.65,.80,.99);
    float3 skyColor = float3(.075,.11,.18)+silver*max(0,cloud-.19)*1.55;
    skyColor += silver*(.45*halo+.20*exp(-abs(1-r)*3))*(1-skyColor);
    float3 disc = tex2D(Paper,uv).rgb*1.23;
    skyColor = lerp(skyColor,disc,1-smoothstep(.96,1.03,r));
    skyColor = lerp(skyColor,silver*(.34+.29*halo),veil*.75);
    return lerp(paint,skyColor,aperture);
}

// 안개 윗결은 천천히, 지면에 붙은 가는 결은 더 빨리 골을 따라 흐른다.
float Haze(float2 p)
{
    float2 uv = float2(.61,.10)+p*float2(.51,1.03)-float2(.0215,.005)*Time;
    float wisps = tex2D(Clouds,uv).g;
    return smoothstep(.23,.79,.58*Fog(p)+.70*wisps);
}

// 심지 아래는 고정하고 불꽃 끝만 바람이 부는 쪽으로 기울인다.
float3 Candle(float2 p, float2 wick, float height)
{
    float2 q = (p*SkySize-wick)/height;
    float t = Time+wick.x;
    float fire = Flame(t);
    float tip = saturate(-q.y);
    q.x -= tip*tip*(.28+.18*sin(t*8)+.13*sin(t*13));
    q.y += .4*fire;
    float core = exp(-q.x*q.x*32-q.y*q.y*4);
    return float3(1,.55,.16)*fire*(.92*core+.18*exp(-dot(q,q)*.37));
}

float4 BracePS(QuadOut i) : COLOR0
{
    float t = StageTime.y;
    float move = smoothstep(0,2.16,t);
    float2 p = (i.UV-.5)*(.855+.10*move) + float2(.46+.04*move,.51);
    p += exp(-t*5)*.014*float2(sin(38*t),sin(34*t));
    float front = tex2D(DepthMap,p).b;
    float2 far = p-float2(.012,.035)*(1-move);
    float3 depth = tex2D(DepthMap,far).rgb;
    float3 c = Night(tex2D(Paper,far).rgb,depth.r,far-float2(0,.067),float2(1083,81),70);
    c = lerp(c,float3(.48,.57,.70),depth.g*(1-depth.r)*.34*Haze(far));
    c = lerp(c,tex2D(Paper,p).rgb,front);
    float lamp = Flame(Time);
    c *= float3(.79,.83,.92) + lamp*Pool(far,float2(.921,.39),.28)*float3(.50,.24,.08);
    c += Candle(far,float2(1541,374),24)*(1-front);
    // 손가락 끝에 고인 물방울이 잇달아 떨어진다.
    float2 drop = (p-float2(.283,.842+.46*pow(max(0,t-.48),2)))*float2(2.3,1);
    float2 second = (p-float2(.348,.89+.42*pow(max(0,t-1.24),2)))*float2(2.3,1);
    c += .50*(1-smoothstep(.002,.008,min(length(drop),length(second))));
    return float4(c,1);
}

float4 ClamberPS(QuadOut i) : COLOR0
{
    // 낙엽에 발을 디디면 관을 짚은 손에서 가면까지 시선을 올린다.
    float s = CutTime.x;
    float2 p = (i.UV-.5)*lerp(.92,.95,s)+lerp(float2(.482,.54),float2(.515,.475),s);
    float front = tex2D(DepthMap,p).b;
    // 발을 기준으로 먼 배경의 시야를 더 넓게 잡는다. 어깨 너머로 같은 팔이 두 번 나타나지 않게 한다.
    float2 far = p+(p-float2(.47,.72))*.065*(1-s);
    float3 depth = tex2D(DepthMap,far).rgb;
    float3 c = Night(tex2D(Paper,far).rgb,depth.r,far-float2(0,.082-.026*s),float2(1436,89),63);
    c = lerp(c,float3(.53,.64,.76),depth.g*(1-depth.r)*.40*Haze(far));
    c = lerp(c,tex2D(Paper,p).rgb,front);
    float lamp = Pool(p,float2(.92,.804),.34)*Flame(Time);
    c *= float3(.61,.67,.78)+float3(.61,.31,.086)*lamp;
    c += Candle(p,float2(1538,786),36);
    float mask = Pool(p,float2(.586,.23),.18);
    c += float3(.43,.46,.51)*mask*s*c;
    return float4(c,1);
}

float4 ClearingPS(QuadOut i) : COLOR0
{
    float2 p = (i.UV-.5)*Camera.z + Camera.xy;
    // 발과 땅은 같은 카메라를 쓴다. 능선보다 멀리 있는 달은 화면 가장자리로 더 천천히 밀려난다.
    float2 sky = p+(.98-Camera.z)*(i.UV-.5)*.49-float2(0,.014);
    float far = 1-smoothstep(.21,.73,p.y);
    p += far*(.98-Camera.z)*(i.UV-.5)*.20;
    // 1672×941 원화에서 한 화소 이내의 이웃을 쓴다. 멀리 떨어진 표본은 나뭇가지를 여러 겹으로 만든다.
    float2 texel = far*smoothstep(0,.31,.98-Camera.z)/float2(1672,941);
    float3 c = tex2D(Paper,p).rgb;
    float3 row = tex2D(Paper,p+float2(texel.x,0)).rgb + tex2D(Paper,p-float2(texel.x,0)).rgb;
    float3 col = tex2D(Paper,p+float2(0,texel.y)).rgb + tex2D(Paper,p-float2(0,texel.y)).rgb;
    float3 diagonals = tex2D(Paper,p+texel).rgb + tex2D(Paper,p-texel).rgb;
    diagonals += tex2D(Paper,p+texel*float2(1,-1)).rgb + tex2D(Paper,p-texel*float2(1,-1)).rgb;
    c = (4*c+2*(row+col)+diagonals)/16;
    float3 depth = tex2D(DepthMap,p).rgb;
    float mist = Haze(p);
    float rim = Pool(sky,float2(.78,.143),.31);
    float wick = Pool(p,float2(.904,.80),.24) + Pool(p,float2(.08,.86),.17);
    float veil = depth.g*(1-depth.b)*smoothstep(.21,.60,p.y)*(.06+.48*mist);
    float light = tex2D(Clouds,HighCloud(float2(0,0))).g;
    c = Night(c,depth.r,sky,float2(1307,135),72);
    c *= .88 - .23*light + .18*depth.r + float3(.52,.32,.16)*wick*Flame(Time);
    c = lerp(c,float3(.53,.64,.76),veil);
    c += float3(.17,.24,.34)*rim*(.79-light);
    c += Candle(p,float2(107,804),21)+Candle(p,float2(171,831),20)+Candle(p,float2(1510,782),34);
    c += .095*Pool(p,float2(.50,.48),.42);
    float2 foot = (i.UV*float2(960,540)-Frame.xy)/Frame.z;
    float2 low = (foot-float2(-.055,.934))*float2(4,24);
    float2 boot = (foot-float2(-.165,.944))*float2(13,81);
    float2 other = (foot-float2(.119,.944))*float2(13,81);
    float contact = max(exp(-dot(boot,boot)),exp(-dot(other,other)));
    float2 shadow = (foot-float2(-.164,.969))*float2(3.7,18);
    shadow.y += .39*shadow.x;
    c *= 1 - .34*exp(-dot(shadow,shadow)) - .31*exp(-dot(low,low)) - .49*contact;
    float s = StageTime.z;
    float magic = smoothstep(.15,1,s)*(1-smoothstep(1.05,2.5,s));
    float flash = smoothstep(1.86,2.31,s)*exp(-max(0,s-2.31)*2.6);
    float glow = Pool(foot,float2(-.216,.242),.45)*magic + Pool(foot,float2(-.21,.08),.54)*flash;
    c += float3(.26,.14,.46)*glow*(.10+c.b);
    return float4(c,1);
}

float4 RoadPS(QuadOut i) : COLOR0
{
    float s = smoothstep(0,4.65,CutTime.y);
    float2 p = (i.UV-.5)*Camera.z + Camera.xy;
    float3 c = tex2D(Paper,p).rgb;
    float3 depth = tex2D(DepthMap,p).rgb;
    float fog = Haze(p);
    float gap = depth.r*(1-depth.b)*smoothstep(.19,.42,c.b);
    float3 bank = tex2D(Clouds,p*.71+float2(.21,.17)-float2(.031,.004)*CutTime.y).rgb;
    c = lerp(c,float3(.16,.21,.28)+bank.g*float3(.67,.78,.94),gap*.65);
    c *= .84+.10*fog;
    // 비석이 선 골짜기에 안개가 흐른다. 능선 위 성문의 윤곽과 가까운 관 더미는 남긴다.
    float veil = depth.g*(1-depth.b)*fog;
    c = lerp(c,float3(.49,.58,.68),veil*.51);
    c += Candle(p,float2(691,754),24)+Candle(p,float2(727,785),19);
    float candle = smoothstep(.12,.40,c.r-c.b);
    c *= 1 + candle*(Flame(Time + p.x*2)-.55)*.8;
    // distant_gate.png의 먼 문턱. 문틈 서너 화소만 밝히고 길 위로 빛이 번지지 않게 한다.
    float2 q = p*float2(1672,941)-float2(1230,383);
    float beam = exp(-abs(q.x)*.82 - abs(q.y+2)*.34)*step(q.y,1);
    c += float3(1,.60,.22)*(.45*beam + .28*exp(-.14*length(q)))*(.44+.56*s);
    float amber = smoothstep(2.7,5.65,CutTime.y);
    return float4(c*lerp(float3(1,1,1),float3(1.17,1.02,.86),amber),1);
}

float Rear;
float4 Anchors;
struct CardIn { float3 Pos : POSITION0; float2 UV : TEXCOORD0; };
struct CardOut { float4 Position : SV_POSITION; float2 UV : TEXCOORD0; float Wind : TEXCOORD1; };
CardOut LeafVS(CardIn i)
{
    CardOut o;
    o.Position = mul(float4(i.Pos.xy,0,1),MatrixTransform);
    o.UV = i.UV;
    o.Wind = i.Pos.z;
    return o;
}
float4 LeafPS(CardOut i) : COLOR0
{
    float3 c = tex2D(Paper,i.UV).rgb;
    float alpha = smoothstep(.003,.044,c.r-c.b);
    // 큰 잎의 꼭지 옆에 걸친 갈색 나무껍질은 제외한다.
    float2 d = i.UV*SkySize-float2(165,746);
    float stem = step(.6,i.UV.y)*(1-smoothstep(-98,-56,d.x+d.y));
    alpha *= 1-stem*smoothstep(7,12,abs(d.y-d.x-9));
    return float4(c*i.Wind*alpha,alpha);
}

CardOut ClothVS(CardIn i)
{
    CardOut o;
    float2 uv = i.UV;
    float2 p = float2((uv.x-.5)*.666667,uv.y);
    // 36열 중 정면은 오른쪽 7열, 뒷면은 왼쪽 12열만 깃 끝이다.
    // 관에서 몸을 일으킬 때 무릎을 짚은 손도 고정 영역 안에 둔다.
    float side = 1-2*Rear;
    float width = lerp(7,12,Rear)/36;
    float reach = max(0, width-lerp(1-uv.x,uv.x,Rear));
    float weight = smoothstep(.16,.30,uv.y)*(1-smoothstep(.59,.74,uv.y));
    weight *= smoothstep(0,.65,reach/width);
    // 깃이 붙은 곳을 축으로 바람에 들렸다 돌아온다. 원근 배율은 카메라만 정한다.
    float phase = Time*2.1 - uv.y*8 - reach*4;
    float wind = weight*(.76*sin(phase)+.24*sin(Time*3.37-uv.y*14));
    float angle = wind*lerp(.078,.049,Rear);
    p += reach*.666667*float2(side*(cos(angle)-1),sin(angle));
    p = Frame.xy + p*Frame.z;
    o.Position = mul(float4(p,0,1),MatrixTransform);
    o.UV = uv;
    o.Wind = wind;
    return o;
}

float4 Over(float4 a, float4 b) { return a + b*(1-a.a); }

// 마지막 자세를 소환 장면 끝까지 그대로 사용한다. 네 자세 모두 같은 배율과 발바닥 높이다.
float4 StandingBody(float2 pixel, float2 pivot, float2 limits)
{
    float2 p = (pixel-float2(492,1448))*.526 + pivot;
    float4 figure = tex2D(Coat,p/float2(1881,836));
    return figure*step(limits.x,p.x)*(1-smoothstep(limits.y-4,limits.y,p.x));
}

float4 RisingPS(CardOut i) : COLOR0
{
    float4 figure = StandingBody(i.UV*float2(1024,1536), Anchors.xw, Anchors.yz);
    figure.rgb *= float3(.52,.61,.75)+.16*i.Wind;
    return figure;
}

float4 FrontPS(CardOut i) : COLOR0
{
    float2 p = i.UV*float2(1024,1536);
    float s = StageTime.z;
    // 손을 펴고 들어 올렸다가 자루가 잡히면 팔꿈치에 무게가 실린다.
    float load = smoothstep(1.48,1.78,s)*(1-smoothstep(1.78,2.36,s));
    float angle = .014*load;
    float2 shift = float2(angle*(1416-p.y), (1-smoothstep(-1.48,-.13,s))*19+15*load);
    float2 sleeve = p-shift*(1-smoothstep(224,335,p.x))*(1-smoothstep(393,539,p.y));
    float4 base = StandingBody(sleeve,float2(1606,785),float2(1410,1881));
    float closed = step(0,Anchors.w);
    // 빈손과 두건을 빼고, 목과 손목의 고정점에 그 시각의 원화 한 장만 얹는다.
    float2 h = (p - float2(454,285))/.925;
    float2 g = (p - shift - float2(184,345))/.49;
    float4 hood = tex2D(Heads,(h+Anchors.xy)/1254);
    hood *= step(abs(h.x),147)*step(-285,h.y)*step(h.y,16);
    float4 palm = tex2D(Heads,(g+Anchors.zw)/1254);
    palm *= closed*step(abs(g.x),144)*smoothstep(-116,-102,g.y)*(1-smoothstep(95,129,g.y));
    // 원래 두건의 밑단과 장갑 소매를 따라 경계를 비스듬히 둬서 어깨 깃을 자르지 않는다.
    float seam = 227 - .14*(p.x-350) + 22*(1-smoothstep(311,368,p.x));
    base *= 1-step(300,p.x)*step(p.x,598)*(1-smoothstep(seam-4,seam+3,p.y));
    float cuff = 381 + .46*(sleeve.x-185);
    base *= 1-closed*step(sleeve.x, 239)*(1-smoothstep(cuff-9,cuff+8,sleeve.y));
    base = Over(hood,base);

    // 지팡이가 손바닥에서 양 끝으로 자라면서 불규칙한 보랏빛 가장자리가 앞서 간다.
    float2 wandPos = p - shift - float2(184,345);
    float4 wood = tex2D(Staff,(p-shift+float2(322,0))/float2(1024,1448));
    float reach = abs(wandPos.y) / (wandPos.y<0 ? 352 : 1090);
    float fill = smoothstep(.68,2.45,s)*1.18 - reach + (Noise(p*.056)-.5)*.13;
    float fringe = exp(-abs(fill)*22)*smoothstep(.57,.89,s);
    wood *= smoothstep(.02,.10,fill);
    float4 figure = Over(palm, Over(wood,base));
    float2 focus = (p-float2(450,144))/143;
    float reveal = smoothstep(-.10,.70,StageTime.w);
    float glint = exp(-abs(focus.x+.55*focus.y+1.1-1.55*StageTime.w)*5);
    float key = exp(-dot(focus,focus));
    float3 light = float3(.52,.61,.75) + float3(.34,.33,.26)*key*(.49+reveal);
    light += float3(.33,.39,.46)*glint*key + float3(.19,.22,.29)*i.Wind;
    float3 c = light*figure.rgb;

    float gathering = smoothstep(0,.81,s)*(1-smoothstep(.91,1.31,s));
    float2 q = wandPos/90;
    float core = exp(-dot(q,q)*4.8)*gathering;
    float2 orbit = float2(sin(8*s+q.y*3),cos(7*s+q.x*2));
    float arcs = exp(-abs(length(q+.10*orbit)-.58)*36)*gathering;
    float2 tip = (p-shift-float2(194,84))/89;
    float pulse = smoothstep(1.93,2.36,s)*(.51+.13*sin(s*3.5)+.76*exp(-abs(s-2.37)*6));
    float gem = exp(-dot(tip,tip)*1.6)*pulse;
    float vein = saturate((wood.b-wood.g)*5);
    float bounce = exp(-length(q)*.34)*gathering + exp(-length(tip)*.4)*pulse;
    c += float3(.38,.17,.58)*bounce*figure.a*(.18+figure.r);
    // 달빛은 두건과 망토 오른쪽, 푸른 지표 안개는 발목 앞까지 이어진다.
    float rim = max(0,base.a-StandingBody(sleeve+float2(5,-5),float2(1606,785),float2(1410,1881)).a);
    float mist = smoothstep(.71,.96,i.UV.y)*(.5+.5*sin(p.x*.024+Time*1.4));
    c += float3(.20,.31,.44)*rim*smoothstep(.42,.78,i.UV.x);
    c += float3(.035,.055,.08)*mist*figure.a;
    c += float3(.54,.31,.96)*(core+arcs*.56+fringe*(.4+wood.a)*exp(-abs(q.x)*2) + gem*(.56+vein));
    c += float3(.48,.59,.83)*core*core;
    return float4(c,figure.a);
}

float4 AwayPS(CardOut i) : COLOR0
{
    float4 c = tex2D(Coat,i.UV);
    float2 tip = (i.UV-float2(.868,.062))*float2(13,19);
    c.rgb *= float3(.49,.54,.68)+.16*i.Wind;
    c.rgb += float3(.36,.17,.66)*exp(-dot(tip,tip))*(.67+.30*sin(Time*4.4));
    return c;
}

float4 SpeckPS(QuadOut i) : COLOR0
{
    float2 p = 2*i.UV-1;
    float edge = abs(p.y+.19*sin(p.x*4))+.84*abs(p.x);
    float ridge = 1-smoothstep(.015,.14,abs(p.y+.12*sin(4*p.x)));
    float4 c = i.Color*(1-smoothstep(.63,1,edge));
    c.rgb *= .82+.44*ridge;
    return c;
}

float4 PrintPS(QuadOut i) : COLOR0
{
    float3 c = tex2D(Paper,i.UV).rgb;
    if (Blend < 1) c = lerp(tex2D(LastShot,i.UV).rgb,c,Blend);
    float2 p = (i.UV-.5)*float2(1.14,1);
    float shade = 1 - .48*smoothstep(.04,.50,dot(p,p));
    float grain = Hash(floor(i.UV*float2(1920,1080))+floor(Time*16))-.5;
    float crop = step(.085, min(i.UV.y,1-i.UV.y));
    return float4((c*shade + .015*grain)*Light*crop,1);
}

#define TECH(n,v,p) technique n { pass P0 { VertexShader = compile VS_SHADERMODEL v(); PixelShader = compile PS_SHADERMODEL p(); } };
TECH(Inside,QuadVS,InsidePS)
TECH(Canopy,QuadVS,CanopyPS)
TECH(Falling,LeafVS,LeafPS)
TECH(Brace,QuadVS,BracePS)
TECH(Clamber,QuadVS,ClamberPS)
TECH(Rising,ClothVS,RisingPS)
TECH(Clearing,QuadVS,ClearingPS)
TECH(Road,QuadVS,RoadPS)
TECH(Front,ClothVS,FrontPS)
TECH(Away,ClothVS,AwayPS)
TECH(Speck,QuadVS,SpeckPS)
TECH(Print,QuadVS,PrintPS)

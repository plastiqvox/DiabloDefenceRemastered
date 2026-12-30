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

// 성문. 가슴의 쇠붙이와 성문 자물쇠를 같은 원화 좌표계에서 맞춘다.
texture KeyLayer, IslandLayer, CageLayer, PalmLayer;
PAINT(KeyHand, KeyLayer)
PAINT(Beyond, IslandLayer)
PAINT(Cage, CageLayer)
PAINT(Palm, PalmLayer)
// 흉갑 장면의 자세는 원점, 배율, 기울기다. 성문에서는 삽입 길이와 손을 거두는 진행률을 쓴다.
float4 KeyPose, PalmPose, LockTime;

float2 Rotate(float2 d, float a)
{
    return float2(d.x*cos(a)-d.y*sin(a), d.x*sin(a)+d.y*cos(a));
}

// 전신과 흉갑 원화에서 황동 열쇠구멍의 중심과 테두리 반지름을 잰 값이다.
static const float2 ChestLock = float2(729,480);
float ReleaseBar;

// 왼쪽 창살을 놓는 손. 손에 가려진 쇠막대는 같은 창살의 바로 아래 구간을 이어 그린다.
float3 Grating(float2 p, float opening)
{
    float right = Pool(p/SkySize,float2(.582,.50),.052);
    float3 cage = tex2D(Cage,(p-float2(0,3*right*sin(StageTime.w*3)*opening))/SkySize).rgb;
    float patch = smoothstep(504,507,p.x)*(1-smoothstep(563,570,p.x))
        *smoothstep(451,459,p.y)*(1-smoothstep(535,544,p.y));
    float3 empty = tex2D(Cage,(p+float2(1.6,98))/SkySize).rgb;
    float2 q = p+float2(39,-17)*ReleaseBar;
    float3 grip = tex2D(Cage,q/SkySize).rgb;
    float fingers = smoothstep(459,467,q.y+.55*(q.x-546))*(1-smoothstep(553,563,q.x));
    fingers *= 1-smoothstep(508,523,q.y+.64*(q.x-538));
    float3 hand = lerp(empty,grip,fingers*(1-smoothstep(.26,.90,ReleaseBar)));
    return lerp(cage,hand,patch*smoothstep(0,.12,ReleaseBar));
}
float3 FallenKnight(float2 p)
{
    float2 uv = (float2(780,394)+(p-ChestLock)*.532)/SkySize;
    float3 c = tex2D(Coat,uv).rgb;
    float valley = smoothstep(.64,.83,uv.x)*(1-smoothstep(.41,.53,uv.y));
    float mist = Haze(uv)*valley;
    c = lerp(c,float3(.49,.63,.79),.29*mist);
    float cloud = tex2D(Clouds,uv*.77-float2(.019*Time,0)).g;
    c += float3(.23,.37,.58)*Pool(uv,float2(.725,.166),.18)*(.57-cloud);
    float water = smoothstep(.66,.74,uv.y)*smoothstep(.34,.66,c.b);
    c *= 1+.18*water*sin(uv.y*582+Time*3+4*Fog(uv));
    c += Candle(uv,float2(555,787),22)+Candle(uv,float2(512,821),16);
    c += Candle(uv,float2(973,590),14)+Candle(uv,float2(1246,516),16);
    return c;
}

// 창살 원화의 두 겹 아치 아래쪽 윤곽. 뾰족한 장식과 가운데 받침은 흉갑에 남는다.
float ChestLintel(float x)
{
    if (x < 568) return 304+.022*(x-568)*(x-568);
    if (x < 595) return 273+.043*(x-595)*(x-595);
    if (x < 641) return 273+.029*(x-595)*(x-595);
    if (x < 721) return 276+.020*(x-695)*(x-695);
    if (x < 770) return 308+.017*(x-721)*(x-721);
    if (x < 840) return 335+.012*(x-805)*(x-805);
    if (x < 866) return 321+.042*(x-866)*(x-866);
    if (x < 926) return 300+.031*(x-887)*(x-887);
    if (x < 983) return 311+.028*(x-962)*(x-962);
    return 329+.078*(x-983)*(x-983);
}

// 왼쪽 문짝에 붙은 황동판 안에서 열쇠 구멍이 돌아간다. 양쪽 경첩은 약간의 시차를 두고 움직인다.
float3 Chest(float2 p, float opening)
{
    float2 uv = p/SkySize;
    float x = p.x - 832;
    float hinge = x < 0 ? 328 : 187;
    float phase = x < 0 ? saturate(opening/.87) : saturate((opening-.13)/.87);
    float turn = lerp(phase,smoothstep(0,1,phase),.48);
    // 바깥으로 돌아오는 문짝의 끝과 표면을 같은 시점에서 투영한다.
    float angle = atan(1500/hinge)*turn;
    float tilt = sin(angle)/1500;
    float gap = hinge*(1-cos(angle))/(1-hinge*tilt);
    float span = clamp((hinge-abs(x))/max(.001,cos(angle)-abs(x)*tilt),0,hinge);
    float depth = span*tilt;
    float2 wood = float2(832+sign(x)*(hinge-span),505+(p.y-505)*(1-depth));
    float2 dial = wood-ChestLock;
    float spin = StageTime.y*(1.57+.11*sin(3.14159*StageTime.y));
    float2 keyhole = lerp(wood,ChestLock+Rotate(dial,-spin),1-smoothstep(54,58,length(dial)));
    float3 panel = tex2D(Paper,keyhole/SkySize).rgb;
    // 아치가 그려진 자리에는 경첩 사이의 판자를 잇는다. 이음새는 원화의 세로 홈에 맞춘다.
    float joint = wood.x < 635 ? 580 : wood.x < 782 ? 690 : wood.x < 921 ? 880 : 963;
    float2 grain = float2(963+.46*(wood.x-joint),450+(wood.y-273));
    float3 cap = tex2D(Paper,grain/SkySize).rgb;
    panel = lerp(cap,panel,smoothstep(337,365,wood.y));
    float flash = exp(-abs(dial.x+.33*dial.y+135-270*StageTime.y)*.069);
    panel += panel*float3(.95,.78,.50)*flash*(1-smoothstep(88,110,length(dial)));
    float side = 1-smoothstep(hinge,hinge+2,abs(x));
    float top = ChestLintel(p.x);
    float mask = side*smoothstep(top-2,top+3,p.y)*(1-smoothstep(749,769,p.y));
    float visible = smoothstep(gap-1,gap+1,abs(x))*(1-smoothstep(hinge-4,hinge,gap));
    float rim = exp(-abs(abs(x)-gap)*.38)*sin(angle)*(1-phase*phase);
    panel *= (.48+.52*smoothstep(top,top+38,p.y))*(1-.60*turn);
    panel += float3(.63,.41,.21)*rim;
    // 문틈이 넓어지고 빛이 들어간 뒤에야 창살을 잡은 손가락이 보인다.
    float3 prison = Grating(p,opening);
    float breath = Fog(uv)*Pool(uv,float2(.46,.56),.21);
    float shade = smoothstep(0,50,gap-abs(x)+50*turn*turn);
    float3 inside = prison*(.10+.90*shade*turn);
    inside += float3(.26,.16,.09)*rim;
    return lerp(prison,lerp(inside,panel,visible),mask)+float3(.05,.079,.12)*breath*opening;
}

float2 Local(float2 p, float4 pose)
{
    return Rotate(p-pose.xy,-pose.w)/pose.z;
}

float4 Iron(float2 q)
{
    float2 uv = (q+float2(0,435))/SkySize;
    return tex2D(KeyHand,uv)*step(0,uv.x)*step(uv.x,1)*step(0,uv.y)*step(uv.y,1);
}

// 주인공이 잡기 전에는 손가락에 가려진 고리 오른쪽을 왼쪽 금속 테에서 읽는다.
float4 OfferedKey(float2 q)
{
    float2 metal = q;
    metal.x = min(q.x,1730-q.x);
    float4 key = Iron(metal);
    key *= 1-smoothstep(1090,1104,q.x);
    return key;
}

float4 RelicPS(QuadOut i) : COLOR0
{
    float2 p = (i.UV-.5)*SkySize*Camera.z+Camera.xy;
    float2 uv = p/SkySize;
    float open = LockTime.x, reach = LockTime.y, take = LockTime.z, retreat = LockTime.w;
    float3 c = lerp(FallenKnight(p),Chest(p,open),StageTime.x);
    float light = exp(-length(p-float2(773,513))*.003*lerp(.52,1,StageTime.x));
    c *= float3(.59,.68,.84) + light*float3(.46,.26,.10)*(.81+.26*Flame(Time));
    float mist = smoothstep(1315,1430,p.x)*(1-smoothstep(601,763,p.y))*Fog(uv);
    c += StageTime.x*(float3(.27,.38,.54)*mist+Candle(uv,float2(192,866),30)+Candle(uv,float2(1555,763),18));
    // 손목의 사슬은 손이 멎은 뒤에도 흔들린다. 소매는 부러진 창살 안쪽 어둠에 잠긴다.
    float2 arm = Local(p,PalmPose)+float2(895,237);
    // 팔을 뻗어도 소매 끝은 왼쪽의 부러진 창살 뒤에 남긴다.
    arm.x += .69*max(0,428-arm.x);
    arm.x -= max(0,arm.y-554)*.17*sin(Time*5.6)*exp(-max(0,StageTime.z));
    float4 palm = tex2D(Palm,arm/SkySize);
    palm *= smoothstep(0,150,arm.x)*smoothstep(607,655,p.x)*(1-smoothstep(926,941,arm.y));
    float emerge = smoothstep(.015,.29,reach);
    float moonlight = (.65*smoothstep(277,1070,arm.x)+.56*smoothstep(80,436,arm.x))*(.26+.74*reach)*(1-retreat);
    float2 q = Local(p,KeyPose);
    q.x -= .44*max(0,q.x-1270);
    float shade = OfferedKey(q-float2(-12,24)).a;
    palm.rgb *= float3(.69,.76,.93)*moonlight*(1-.54*shade*(1-retreat));
    palm *= emerge*(1-retreat);
    c = palm.rgb+c*(1-palm.a);
    float4 key = OfferedKey(q);
    key *= emerge*(.25+.75*reach);
    float glint = exp(-abs(q.x+.52*q.y-1270*(StageTime.z+.51))*.014);
    key.rgb *= float3(.80,.87,1.03) + glint*float3(.68,.63,.47);
    // 오른손이 다가와 엄지와 손가락 사이에 고리를 끼운다. 접촉한 순간부터 한 묶음으로 움직인다.
    float2 grip = q-float2(950,145)*(1-take);
    float4 hand = Iron(grip);
    float finger = 907 + .13*(grip.y+130) + 44*smoothstep(90,210,grip.y);
    hand *= smoothstep(finger-5,finger+1,grip.x)*smoothstep(0,.24,take);
    hand.rgb *= float3(.73,.81,.96);
    float4 held = Iron(q);
    held.rgb *= float3(.73,.81,.96);
    float4 pair = lerp(hand+key*(1-hand.a),held,smoothstep(.972,1,take));
    return float4(pair.rgb+c*(1-pair.a),1);
}

float4 ApproachPS(QuadOut i) : COLOR0
{
    // 계단 아래 돌길은 수평면이다. 지평선에서 멀수록 발밑을 빨리 지나간다.
    float2 screen = i.UV*SkySize;
    float2 ray = screen-SkySize*.5;
    float2 p = Camera.xy+ray*Camera.z;
    float ground = max(1,(p.y-438)/258);
    float perspective = 1+(1-Camera.z)*(ground-1)/Camera.z;
    p = float2(833,438)+(p-float2(833,438))/perspective;
    float2 uv = p/SkySize;
    float3 c = tex2D(Paper,uv).rgb*float3(.80,.85,.96);
    float mist = smoothstep(258,421,abs(p.x-833))*(1-smoothstep(552,711,p.y));
    c += float3(.18,.27,.38)*mist*Fog(uv);
    c += Candle(uv,float2(582,588),16)+Candle(uv,float2(1080,584),16);
    float wet = smoothstep(650,768,p.y)*smoothstep(.08,.42,c.r-c.b);
    c *= 1+wet*(.18*Flame(Time)+.08*sin(p.y*.57+Time*2));
    float4 hand = Iron(Local(screen,KeyPose));
    hand.rgb *= float3(.68,.79,.96)+float3(.36,.18,.04)*Flame(Time)*smoothstep(.30,.79,Camera.z);
    return float4(hand.rgb+c*(1-hand.a),1);
}

// 자물쇠의 원형 구멍을 원점으로 잡는다. 문의 가로축과 열쇠의 길이축은 서로 직각이다.
static const float2 Socket = float2(834,493);
static const float WallCos = .66;
static const float AxisSin = .751266;

// 잠금통과 주먹은 같은 축에 고정한다. 가죽 소매만 손목부터 팔꿈치 쪽으로 덜 돌아간다.
float4 TwistPS(QuadOut i) : COLOR0
{
    float2 delta = (i.UV-.5)*SkySize*Camera.z+Camera.xy-Socket;
    float angle = LockTime.x;
    float2 grip = Rotate(delta,-angle)/.137;
    float sleeve = smoothstep(330,920,grip.x);
    grip = Rotate(grip,.34*angle*sleeve);
    grip.x -= .56*max(0,grip.x-693);
    float2 uv = (grip+float2(429,458))/SkySize;
    float4 hand = tex2D(Paper,uv)*step(0,uv.y)*step(uv.y,1);
    float shade = tex2D(Paper,uv+float2(.018,-.051)).a*step(.051,uv.y)*step(uv.y,1.05);
    float shine = exp(-abs(grip.x-.24*grip.y-265+420*angle)*.011);
    hand.rgb *= float3(.74,.83,1.03)+float3(.53,.41,.23)*shine;
    hand.a += .62*(1-hand.a)*shade;
    return hand;
}

struct KeyOut { float4 Position : SV_POSITION; float2 UV : TEXCOORD0; float2 Surface : TEXCOORD1; };
KeyOut ProjectKey(CardIn i, float shadow)
{
    KeyOut o;
    float2 local = i.UV*SkySize-float2(0,435);
    float axial = local.x-KeyPose.x;
    float2 xy = float2(AxisSin*axial,local.y);
    float away = KeyPose.y;
    // 손목 장식 너머의 소매가 프레임 밖까지 이어지게 하고 손부터 아래로 내린다.
    xy.x += .36*max(0,local.x-1480);
    xy = Rotate(xy,.24*KeyPose.z);
    float2 pos = Socket+.275*xy+float2(41,-9)*away+float2(12,282)*KeyPose.z;
    pos += shadow*float2(-.017,.032)*max(0,axial+155*away);
    float2 clipXY = (pos-Camera.xy)/Camera.z/SkySize;
    float depth = .75-.00034*WallCos*axial;
    o.Position = mul(float4((clipXY+.5)*float2(960,540),depth,1),MatrixTransform);
    o.UV = i.UV;
    o.Surface = float2(axial,smoothstep(858,1270,local.x));
    return o;
}
KeyOut KeyVS(CardIn i) { return ProjectKey(i,0); }
KeyOut ShadowVS(CardIn i) { return ProjectKey(i,1); }
float4 ShadowPS(KeyOut i) : COLOR0
{
    float a = tex2D(KeyHand,i.UV).a*smoothstep(0,4,i.Surface.x);
    return float4(0,0,0,a*.48*exp(-max(0,i.Surface.x)*.0024));
}
float4 KeyPS(KeyOut i) : COLOR0
{
    float4 art = tex2D(KeyHand,i.UV);
    clip(min(art.a-.015,i.Surface.x+8*saturate(1-abs(i.UV.y*941-435)/28)));
    float2 q = i.UV*SkySize-float2(0,435);
    float shine = exp(-abs(q.y+19-34*LockTime.x)*.14)*(1-smoothstep(528,648,q.x));
    float edge = exp(-abs(q.x+.39*q.y-1120+494*LockTime.x)*.018);
    art.rgb *= float3(.75,.84,1)+float3(.62,.50,.33)*(shine+edge*(1-.65*i.Surface.y));
    art.rgb *= .25+.75*smoothstep(-6,41,i.Surface.x);
    return art;
}

texture ShrineLayer;
PAINT(Brazier, ShrineLayer)

// 메인 화면 손불의 불씨와 같은 궤적. 불씨가 식으며 밝은 심과 바깥 잔광이 함께 사라진다.
float3 ShrineEmbers(float2 p)
{
    float3 sparks = 0;
    [unroll] for (int j = 0; j < 10; j++)
    {
        float age = frac(Time/(1.25+.09*j)+.137*j);
        float2 d = p-float2(sin(age*5+2.4*j)*(5+age*20),6+age*76);
        float2 core = d/float2(1.9-.8*age,2.5);
        float2 glow = d/float2(3.5,4.5);
        sparks += (float3(1,.88,.65)*exp(-2*dot(core,core))+float3(.18,.07,.02)*exp(-dot(glow,glow)))*(.75*sin(3.14159*age));
    }
    return sparks;
}

float3 ShrineFire(float3 c, float2 p)
{
    // VolumeFire.Brazier의 숯 높이(0.9)를 잔 안쪽에 맞추고 앞쪽 금속 테는 남긴다.
    float pulse = .76+.18*sin(Time*4.2)+.06*sin(Time*9.7);
    float2 st = float2(.5,.9)-float2(-p.x,p.y-5)/float2(86,108);
    float4 fire = tex2D(Brazier,st)*smoothstep(-1,2,p.y-.007*p.x*p.x);
    float2 halo = (p-float2(0,24))/float2(41,54);
    c += float3(.38,.17,.045)*pulse*exp(-dot(halo,halo));
    c = fire.rgb+c*(1-fire.a);
    float2 bed = (p-float2(0,8))/float2(20,12);
    c += float3(.48,.30,.12)*pulse*exp(-dot(bed,bed));
    // 따뜻한 빛은 화로 양옆과 발치 돌의 밝은 면을 따라 번진다.
    float2 floorPos = (p+float2(0,36))/float2(78,25);
    float floorLight = exp(-dot(floorPos,floorPos))*smoothstep(9,25,-p.y);
    c *= 1+float3(.66,.35,.10)*floorLight*pulse;
    return c+ShrineEmbers(p);
}

float3 Sanctuary(float2 screen)
{
    // 달 위 여백을 남긴 채 다리를 따라 전진한다. 물결과 안개는 절벽 바깥으로 한정한다.
    float push = smoothstep(3.3,9.65,LockTime.z);
    float2 uv = (screen-.5) * (.996-.092*push) + float2(.5,.418-.038*push);
    float2 p = (uv*SkySize-float2(852,500))*float2(1,-1);
    // 불끝 주변만 살짝 일렁이고 뒤쪽 제단의 윗선에 닿기 전에 사라진다.
    float lift = smoothstep(6,32,p.y)*(1-smoothstep(45,68,p.y));
    float drift = sin(Time*2.9-p.y*.083)+.35*sin(Time*5.2-p.y*.13);
    uv.x += drift*lift*exp(-p.x*p.x*.0025)*.00030;
    float3 c = tex2D(Beyond,uv).rgb;
    float forest = max(smoothstep(.803,.823,uv.x),1-smoothstep(.01,.37,uv.x+.69*(.85-uv.y)));
    forest *= smoothstep(.18,.32,uv.y);
    float moon = Pool(uv,float2(.795,.089),.20);
    float veil = tex2D(Clouds,uv*.74+float2(.23-.024*LockTime.z,.13)).g;
    float reflection = smoothstep(.812,.841,uv.x)*smoothstep(.26,.59,c.g)*smoothstep(.26,.35,uv.y);
    float ripple = sin(uv.y*588+Time*3+8*Fog(uv));
    c *= .80+.13*LockTime.w+.15*reflection*ripple;
    c = lerp(c,float3(.49,.68,.83),.31*forest*Haze(uv));
    c += float3(.32,.48,.61)*moon*(.39-veil*.61);
    // 각 촛대에 이미 그려진 불빛과 돌에 비친 주황색을 함께 흔든다.
    float warm = smoothstep(.055,.32,c.r-c.b);
    float phase = uv.x*68+uv.y*23;
    c *= 1+warm*(.15*sin(9*Time+phase)+.10*sin(15*Time-1.6*phase));
    if (LockTime.z>=0 && abs(p.x)<180 && abs(p.y)<125) c = ShrineFire(c,p);
    c += Candle(uv,float2(720,616),11)+Candle(uv,float2(941,616),11);
    c += Candle(uv,float2(255,356),13)+Candle(uv,float2(388,356),13);
    return c;
}

float Arch(float x)
{
    return 40+.29*x+.00060*x*x+96*pow(saturate(x/384),9);
}

float4 PassagePS(QuadOut i) : COLOR0
{
    float2 p = (i.UV-.5)*SkySize*Camera.z+Camera.xy;
    p.x = Socket.x+(p.x-Socket.x)/lerp(WallCos,1,KeyPose.w);
    float2 uv = p/SkySize;
    float x = p.x-834, u = abs(x);
    float aperture = (1-smoothstep(382,385,u)) * smoothstep(-1,2,p.y-Arch(u)) * (1-smoothstep(816,819,p.y));
    float3 frame = tex2D(Paper,uv).rgb;
    // 양쪽 경첩에서 문 끝까지 384px. 경첩에서 멀수록 문 안쪽으로 더 깊이 들어간다.
    // 화면의 광선과 돌아간 문짝이 만나는 점을 구해 원래 나뭇결과 철물을 읽는다.
    float open = LockTime.w;
    float angle = open*1.78;
    // 손을 놓은 뒤 시점이 오른쪽 어깨 위로 이동한다. 문틈과 문턱에도 같은 투영을 쓴다.
    float eye = sign(x)*(Camera.x-834)*smoothstep(3.55,5.1,LockTime.z);
    float tilt = sin(angle)/1080;
    float gap = (384*(1-cos(angle))+eye*384*tilt)/(1+384*tilt);
    float dist = (384-u)/max(.001,cos(angle)+(u-eye)*tilt);
    float2 door = float2(834+sign(x)*(384-dist),455+(p.y-455)*(1+dist*tilt));
    float leaf = (1-smoothstep(383,385,dist)) * smoothstep(-1,2,door.y-Arch(abs(door.x-834))) * (1-smoothstep(816,819,door.y));
    leaf = lerp(1,leaf,smoothstep(0,.014,open));
    // 장식판과 나사는 고정한다. 열쇠 구멍의 중심을 축으로 안쪽 실린더만 돌아간다.
    float2 delta = door-Socket;
    float ring = 1-smoothstep(40,41,length(delta));
    float2 latch = Rotate(delta,-LockTime.x);
    float3 wood = tex2D(Paper,door/SkySize).rgb;
    float3 cylinder = tex2D(Paper,(Socket+latch)/SkySize).rgb;
    wood = lerp(wood,cylinder,ring);
    float glint = exp(-abs(latch.y+.42*latch.x-23)*.17)*ring;
    wood *= float3(.87,.92,1.03) + float3(.53,.33,.11)*glint + .27*abs(LockTime.y)*ring;
    wood *= 1-.45*open;
    float edge = exp(-abs(384-dist)*.12)*smoothstep(0,.03,open);
    wood += float3(.46,.72,1)*edge;
    // 열리는 문짝 아래에는 문턱의 돌이 이어진다.
    float3 sill = tex2D(Paper,float2(uv.x,(828+abs(817-p.y)*.42)/941)).rgb;
    float floorMask = smoothstep(721,813,p.y)*smoothstep(gap,gap+65,u);
    float3 through = lerp(lerp(Sanctuary(i.UV),sill,floorMask),wood,leaf);
    float3 c = lerp(frame,through,aperture);
    float candle = Pool(uv,float2(.217,.812),.24)+Pool(uv,float2(.779,.812),.24);
    c *= .88+float3(.42,.23,.07)*Flame(Time)*candle;
    c += Candle(uv,float2(354,769),21)+Candle(uv,float2(1312,768),21);
    c += float3(.26,.35,.49)*Fog(uv)*smoothstep(533,693,u)*(1-smoothstep(.54,.85,uv.y));
    // 문틈으로 새어 나온 빛이 문턱을 따라 넓어지고 계단에 번진다.
    float spill = exp(-max(0,u-gap)*.013)*smoothstep(0,.19,open);
    float ray = exp(-u*.014)*exp(-abs(LockTime.z-1.03)*2.4);
    float haze = smoothstep(720,884,p.y)*spill*(.28+Fog(uv)*.52);
    c += float3(.39,.62,.98)*(.49*ray+haze+.12*spill*(1-smoothstep(2,5,LockTime.z)));
    float feet = Pool(uv,float2(.447,.910),.056)+Pool(uv,float2(.568,.943),.043);
    c *= 1-.82*saturate(feet)*smoothstep(720,823,p.y);
    return float4(c,1);
}

texture PushLayer;
PAINT(Gloves, PushLayer)
float2 PushPose;

// 닫힌 문을 짚는 정면 컷. 손바닥이 멎은 뒤 등 뒤로 카메라가 넘어간다.
CardOut PressDoor(CardIn i, float shadow)
{
    CardOut o;
    float2 q = i.UV*SkySize;
    float right = step(.5,i.UV.x);
    float side = 2*right-1;
    float reach = lerp(PushPose.x,PushPose.y,right);
    float wrist = smoothstep(414+right*59,930,q.y);
    float2 palm = lerp(float2(438,294),float2(1242,354),right);
    float2 contact = (q-palm)*.30+float2(side*136,495+right*16);
    float free = 1-reach;
    contact += float2(side*54,331)*free+shadow*float2(-4,6)*(1+free*6);
    // 소매 양쪽을 같은 양만큼 당겨 손목과 팔뚝의 폭을 보존한다.
    float2 p = float2(834,0)+contact+float2(side*43,78)*wrist;
    float2 screen = .5+(p-Camera.xy)/Camera.z/SkySize;
    o.Position = mul(float4(screen*float2(960,540),0,1),MatrixTransform);
    o.UV = i.UV;
    o.Wind = (1-free)*(1-.70*wrist);
    return o;
}
CardOut PushVS(CardIn i) { return PressDoor(i,0); }
CardOut PushShadowVS(CardIn i) { return PressDoor(i,1); }
float4 PushShadowPS(CardOut i) : COLOR0
{
    return float4(0,0,0,.69*i.Wind*tex2D(Gloves,i.UV).a);
}
float4 PushPS(CardOut i) : COLOR0
{
    float4 c = tex2D(Gloves,i.UV);
    float rim = max(0,c.a-tex2D(Gloves,i.UV+float2(.004*sign(.5-i.UV.x),-.003)).a);
    float light = smoothstep(0,.28,LockTime.w);
    c.rgb *= float3(.65,.72,.91)*(1-.32*light);
    c.rgb += light*float3(.49,.74,1.0)*rim;
    return c;
}

float3 Thrust; // 힘, 손을 뗀 정도, 카메라 전진
float3 Shoulders, LeftWrist, RightWrist, LeftElbow, RightElbow;

float2 HeavePoint(float3 p)
{
    return p.xy/(1+p.z/1080);
}
float4 HeaveClip(float2 pos)
{
    float2 screen = .5+(float2(834,455)+pos-Camera.xy)/(Camera.z*SkySize*(1-.89*Thrust.z));
    return mul(float4(screen*float2(960,540),0,1),MatrixTransform);
}

// 팔꿈치를 기준으로 윗팔과 아래팔을 각각 투영한다. 손바닥은 문에서 떨어진 다음에만 손목을 따라 돌아간다.
CardOut ArmPart(CardIn i, float upper)
{
    CardOut o;
    float2 q = i.UV*float2(1024,1536);
    float right = step(512,q.x), side = 2*right-1;
    float2 shoulder = HeavePoint(Shoulders+float3(side*50,0,0));
    float2 elbow = HeavePoint(lerp(LeftElbow,RightElbow,right));
    float2 wrist = HeavePoint(lerp(LeftWrist,RightWrist,right));
    float2 sleeve = side*(elbow-shoulder);
    float2 fore = elbow-wrist;
    float2 normal = normalize(float2(fore.y,-fore.x));
    float2 down = normalize(float2(-sleeve.y,sleeve.x));
    float reach = abs(q.x-512);
    float2 bicep = shoulder+(elbow-shoulder)*((reach-185)/195)+down*((q.y-398)*.269);
    float2 palm = float2(q.x-512-389*side,q.y-280)*.269;
    float yaw = min(.434,1.78*LockTime.w);
    float2 fingers = float2(palm.x*cos(yaw),palm.y);
    fingers = lerp(fingers,palm.x*normal+palm.y*normalize(fore),smoothstep(.04,.58,Thrust.y));
    float2 cuff = wrist+normal*palm.x+fore*((q.y-280)/118);
    float2 lower = lerp(wrist+fingers,cuff,smoothstep(268,350,q.y));
    o.Position = HeaveClip(lerp(lower,bicep,upper));
    o.UV = i.UV;
    o.Wind = 0;
    return o;
}
CardOut ForearmVS(CardIn i) { return ArmPart(i,0); }
CardOut SleeveVS(CardIn i) { return ArmPart(i,1); }

CardOut HeaveVS(CardIn i)
{
    CardOut o;
    float2 q = i.UV*float2(1024,1536);
    float side = sign(q.x-512);
    float right = step(512,q.x);
    float effort = Thrust.x, rest = Thrust.y;
    float2 bind = (q-float2(512,280))*.269+float2(0,55);
    // 발끝에서 어깨까지 체중을 싣는다. 무릎은 따로 굽히고 허리띠보다 위는 상체를 따라간다.
    float trunk = 1-smoothstep(490,1360,q.y);
    float knee = smoothstep(720,1060,q.y)*(1-smoothstep(1060,1350,q.y));
    float3 p = float3(bind,-95-34*right);
    p += trunk*(Shoulders-float3(0,78,p.z));
    p.x += side*effort*knee*8;
    p.z += (16+17*effort)*knee;
    float hood = (1-smoothstep(264,365,q.y))*(1-smoothstep(90,170,abs(q.x-512)));
    p.y += hood*(12*effort-6*rest);
    p.z += 13*hood*effort;

    // 왼쪽 어깨에 매인 망토의 늘어진 깃에만 문틈의 바람이 닿는다.
    float tail = smoothstep(393,860,q.y)*(1-smoothstep(935,1140,q.y));
    tail *= 1-smoothstep(360,610,q.x+.21*(q.y-600));
    float gust = smoothstep(.07,.37,LockTime.w);
    float wave = sin(7*Time-q.y*.008)+.33*sin(12*Time+q.x*.019-q.y*.014);
    float flutter = tail*gust*(.64+.26*wave);
    p += float3(-19,-10,-24)*flutter;

    // 가까운 주인공을 먼저 통과한다. 장갑을 짚은 동안 문짝과 같은 초점거리로 투영한다.
    o.Position = HeaveClip(HeavePoint(p));
    o.UV = i.UV;
    o.Wind = flutter;
    return o;
}

float4 CoatColor(CardOut i)
{
    float4 c = tex2D(Coat,i.UV);
    float rim = max(0,c.a-tex2D(Coat,i.UV+float2(.003*sign(.5-i.UV.x),-.002)).a);
    float light = smoothstep(.04,.41,LockTime.w);
    c.rgb *= float3(.58,.66,.81)*(.85-.34*light+.17*i.Wind);
    c.rgb += float3(.46,.71,1)*rim*(.24+.65*light);
    return c;
}

float4 ForearmPS(CardOut i) : COLOR0
{
    float2 q = i.UV*float2(1024,1536);
    float elbow = length(float2(abs(q.x-512)-389,max(0,q.y-372)));
    float keep = lerp(smoothstep(258,276,abs(q.x-512)),1-smoothstep(61,75,elbow),smoothstep(285,352,q.y));
    return CoatColor(i)*keep;
}
float4 SleevePS(CardOut i) : COLOR0
{
    float2 q = i.UV*float2(1024,1536);
    float keep = smoothstep(152,181,abs(q.x-512))*smoothstep(322,346,q.y)*(1-smoothstep(461,479,q.y));
    return CoatColor(i)*keep;
}
float4 HeavePS(CardOut i) : COLOR0
{
    float2 q = i.UV*float2(1024,1536);
    float edge = 251-.36*clamp(q.y-320,0,160);
    float arms = smoothstep(edge-10,edge+8,abs(q.x-512))*(1-smoothstep(466,480,q.y));
    return CoatColor(i)*(1-arms);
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
TECH(Relic,QuadVS,RelicPS)
TECH(Approach,QuadVS,ApproachPS)
TECH(Passage,QuadVS,PassagePS)
TECH(PushShadow,PushShadowVS,PushShadowPS)
TECH(Push,PushVS,PushPS)
TECH(KeyShadow,ShadowVS,ShadowPS)
TECH(KeyTurn,KeyVS,KeyPS)
TECH(Twist,QuadVS,TwistPS)
TECH(Heave,HeaveVS,HeavePS)
TECH(Forearms,ForearmVS,ForearmPS)
TECH(Sleeves,SleeveVS,SleevePS)
TECH(Speck,QuadVS,SpeckPS)
TECH(Print,QuadVS,PrintPS)

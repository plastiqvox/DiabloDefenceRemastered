#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif
float4x4 MatrixTransform;
float Exposure;
texture SpriteTexture;
sampler2D Source : register(s0) = sampler_state { Texture=<SpriteTexture>; MinFilter=Linear; MagFilter=Linear; AddressU=Clamp; AddressV=Clamp; };
struct VSOut { float4 Position:SV_POSITION; float2 UV:TEXCOORD0; };
VSOut MainVS(float4 p:POSITION0,float4 c:COLOR0,float2 uv:TEXCOORD0) { VSOut o; o.Position=mul(p,MatrixTransform); o.UV=uv; return o; }
float4 DecodePS(VSOut i):COLOR0
{
    float4 c=tex2D(Source,i.UV);
    float3 decoded=lerp(c.rgb/12.92,pow(max(0,(c.rgb+0.055)/1.055),2.4),step(0.04045,c.rgb));
    return float4(decoded,c.a);
}
// 중첩된 빛은 가장 밝은 채널 기준으로 함께 줄인다. 문턱 아래의 명암과 RGB 비율은 보존한다.
float3 SoftLimit(float3 rgb,float knee,float range)
{
    float peak=max(rgb.r,max(rgb.g,rgb.b));
    float excess=max(0,peak-knee);
    return rgb*(1-excess/max(peak,0.0001)*(excess/(range+excess)));
}
float4 LightPS(VSOut i):COLOR0
{
    float4 light=tex2D(Source,i.UV);
    return float4(SoftLimit(light.rgb,1.35,1.75),light.a);
}
float4 ExtractPS(VSOut i):COLOR0
{
    float3 c=max(0,tex2D(Source,i.UV).rgb);
    float peak=max(c.r,max(c.g,c.b));
    return float4(c*(max(0,peak-1)/max(peak,0.0001)),1);
}
float4 TonePS(VSOut i):COLOR0
{
    float3 x=max(0,tex2D(Source,i.UV).rgb*Exposure);
    float3 c=saturate((x*(2.51*x+0.03))/(x*(2.43*x+0.59)+0.14));
    float3 srgb=lerp(c*12.92,1.055*pow(max(0,c),1.0/2.4)-0.055,step(0.0031308,c));
    return float4(srgb,1);
}
// 표시 색 구간(2026-12-02 — 빛 받은 뒤 그리는 효과는 HDR 전 표시 색 기준으로 만들어져, 선형 월드에 그대로 그리면 옅고 뿌옇게 보이고 블룸도 잃었다):
//  ToDisplay = 마지막 톤매핑과 똑같이(노출 × ACES → sRGB) 표시 색으로 바꾼다 — 그 위에 효과를 예전처럼 그린다.
//  FromDisplay = 겹친 효과의 밝은 부분만 압축하고 sRGB → 선형, ACES 역함수 ÷ 노출로 되돌린다.
float3 Aces(float3 x) { return saturate((x*(2.51*x+0.03))/(x*(2.43*x+0.59)+0.14)); }
float3 InvAces(float3 c)
{
    c=clamp(c,0,0.999);
    float3 a=2.43*c-2.51, b=0.59*c-0.03, k=0.14*c;
    return (-b-sqrt(max(0,b*b-4*a*k)))/(2*a);
}
float4 DisplayColor(float4 s)
{
    float3 c=Aces(max(0,s.rgb*Exposure));
    return float4(lerp(c*12.92,1.055*pow(max(0,c),1.0/2.4)-0.055,step(0.0031308,c)),s.a);
}
float4 ToDisplayPS(VSOut i):COLOR0 { return DisplayColor(tex2D(Source,i.UV)); }

texture FloorNormals, GroundTexture;
float2 ViewSize;
sampler2D FloorSampler : register(s1) = sampler_state
{
    Texture=<FloorNormals>; MinFilter=Point; MagFilter=Point; AddressU=Clamp; AddressV=Clamp;
};
sampler2D GroundSampler : register(s2) = sampler_state
{
    Texture=<GroundTexture>; MinFilter=Point; MagFilter=Point; AddressU=Clamp; AddressV=Clamp;
};

texture Vista;
float4 RoomEdge, VistaUV;
float VistaTime;
float2 ValleyOrigin;
sampler2D VistaSampler : register(s3) = sampler_state
{
    Texture=<Vista>; MinFilter=Linear; MagFilter=Linear; AddressU=Clamp; AddressV=Clamp;
};

texture Foundation;
sampler2D StoneSampler : register(s4) = sampler_state
{
    Texture=<Foundation>; MinFilter=Linear; MagFilter=Linear; MipFilter=Linear; AddressU=Wrap; AddressV=Wrap;
};

// 벽면의 명암을 돌 한 장 간격으로 읽는다. 해골의 세부 무늬가 밑으로 길게 번지지 않게 한다.
float3 WallLight(float run, float direction)
{
    float2 top = float2(direction*run,RoomEdge.z-run*0.5-21)-RoomEdge.xy;
    float3 spill = tex2Dlod(Source,float4(top/ViewSize,0,0)).rgb
                 + tex2Dlod(Source,float4((top-float2(0,15))/ViewSize,0,0)).rgb;
    return min(0.18,sqrt(max(0,spill*Exposure))*0.55);
}

float3 FoundationWall(float2 p, float depth)
{
    float run = abs(p.x);
    float2 st = float2(p.x,depth);
    float3 rock = tex2Dlod(StoneSampler,float4(st/float2(126,166),0,2)).rgb;
    float wear = tex2Dlod(StoneSampler,float4(p/float2(334,271),0,2)).g;
    rock *= 0.62+wear*0.88;
    float chip = (rock.g-0.42)*4;
    // 모서리를 돌아 같은 높이로 이어지는 돌층. 세로 줄눈만 층마다 어긋나게 놓는다.
    float row = (depth+chip+2.2*sin(depth*0.14))/15;
    float course = floor(row);
    float width = 26+13*frac(course*0.73);
    float block = (p.x+chip+5*sin(p.x*0.051+course*2.7))/width+course*0.47;
    float2 joint = frac(float2(block,row));
    float2 edge = min(joint,1-joint)*float2(width,15);
    float mortar = min(min(edge.x,edge.y),(edge.x+edge.y)*0.61-0.48);
    float shade = 0.38+0.62*smoothstep(0,1.4,mortar);
    shade *= 0.86+0.28*frac(floor(block)*0.37+course*0.71);
    shade *= 1+0.37*(1-smoothstep(0.07,0.19,joint.y));
    shade *= 0.65+0.35*smoothstep(5,15,depth);
    shade *= (p.x < 0 ? 1 : 0.82) * (1-0.72*smoothstep(55,260,depth));
    float3 light = lerp(float3(0.156,0.119,0.089),float3(0.142,0.161,0.184),smoothstep(9,81,depth));
    if (depth < 63)
    {
        float start = floor(run/32)*32;
        float3 spill = lerp(WallLight(start,sign(p.x)),WallLight(start+32,sign(p.x)),smoothstep(0,32,run-start));
        light += spill*(1-smoothstep(5,63,depth));
    }
    return rock * light * shade;
}

// 방 외곽에서만 절벽 아래를 내다본다.
float3 ChasmColor(float2 uv)
{
    float2 p = RoomEdge.xy + uv * ViewSize;
    float side = abs(p.x) * 0.5;
    float front = side + p.y - RoomEdge.z;
    if (front >= 0 && abs(p.x) <= RoomEdge.z) return FoundationWall(p,front);
    // 위쪽 두 벽은 궁륭으로 닫힌다. 방 양옆 모서리를 지나 아래쪽으로 내려갈 때만 원경을 드러낸다.
    float outside = smoothstep(-24, 90, p.y - RoomEdge.z*.5);
    if (outside <= 0) return 0;
    float drop = max(side - p.y, front);
    float rim = outside * smoothstep(0, 128, drop);
    float2 q = VistaUV.xy + uv * VistaUV.zw;
    float3 stone = tex2Dlod(VistaSampler,float4(q,0,0)).rgb;
    float ember = smoothstep(0.12,0.43,stone.r-stone.b);
    float flicker = sin(VistaTime*3.2 + q.x*47 + q.y*83);
    float2 haze = uv*ViewSize + RoomEdge.xy*0.49;
    float veil = sin(haze.y*0.023 + VistaTime*0.39 + sin(haze.x*0.018 - VistaTime*0.15)*1.4);
    float mist = smoothstep(0.0,1.0,veil) * smoothstep(24,180,drop);
    return rim * (stone * (0.34 + ember*(0.16+0.04*flicker)) + float3(0.014,0.020,0.027)*mist);
}

// 젖은 바닥에 비치는 짧은 거울상과 물비늘(선형). raw = 법선 버퍼의 값이고 그 길이가 물의 깊이다.
// foot = 그 자리 바닥의 y. 평평한 방에서는 화면 y 와 같고, 층이 진 바깥 바닥에서는 올라선 만큼 크다.
float3 WetMirror(float3 scene, float2 at, float3 raw, float foot, bool raised)
{
    float len2 = dot(raw,raw);
    if (len2 < 0.81 || len2 > 0.957 || raw.z < 0.62) return scene;
    float depth = smoothstep(0.045,0.146,1-len2);
    float lum = dot(scene,float3(0.299,0.587,0.114));
    float visibility = smoothstep(0.0006,0.018,lum);
    if (visibility<0.02) return scene;
    float2 tilt = raw.xy;
    float crest = smoothstep(0.016,0.096,tilt.y+0.47*tilt.x);
    // 물비늘은 그 자리에 닿은 빛의 색을 띤다. 횃불 옆 웅덩이가 파랗게 뜨지 않는다.
    float3 hue = scene/max(max(scene.r,max(scene.g,scene.b)),0.0001);
    float3 sheen = lerp(float3(0.59,0.78,0.95),hue,0.6)*(0.006+0.026*crest+0.077*crest*crest*crest);
    float3 water = scene + sheen;
    // 등각 화면에서 발을 기준으로 위아래가 대칭이다. 넓게 찾은 뒤 발 위치로 표본을 보정한다.
    float y = at.y*ViewSize.y;
    float x = saturate(at.x+tilt.x*39/ViewSize.x);
    for (int s=1; s<=12; s++)
    {
        float dy = s*10.0;
        if (dy>y) break;
        float4 g = tex2Dlod(GroundSampler,float4(x,(y-dy)/ViewSize.y,0,0));
        float stand = (g.r*65280+g.g*255)/16-512;
        float dist = 2*(foot-stand);
        if (g.a<0.5 || dist<0 || dist>dy+5) continue;
        // 층이 진 바닥은 돌바닥도 발 위치를 적는다. 물낯과 높이가 비슷한 돌은 비칠 것이 없다.
        if (raised && stand-(y-dy) < foot-y+9) continue;
        float2 uv = float2(x,(y-dist+tilt.y*36)/ViewSize.y);
        if (uv.y<=0) break;
        float4 hit = tex2Dlod(GroundSampler,float4(uv,0,0));
        if (hit.a>0.5)
        {
            float3 refl = tex2Dlod(Source,float4(uv,0,0)).rgb;
            float fade = 1-smoothstep(34,115,dist);
            water = lerp(scene, min(refl,0.55)*float3(0.70,0.83,0.94),0.52*fade) + sheen;
        }
        break;
    }
    return lerp(scene,water,depth*visibility);
}

// 표시 색 변환 때 이미 읽는 조명 합성본을 그대로 쓴다. 깊은 물에서만 짧은 거울상을 찾는다.
float4 WetDisplayPS(VSOut i):COLOR0
{
    float4 scene = tex2D(Source,i.UV);
    float4 surface = tex2D(FloorSampler,i.UV);
    // 법선이 없는 곳도 유닛과 벽의 발 위치가 기록돼 있으면 보호한다.
    float4 ground = tex2D(GroundSampler,i.UV);
    if (RoomEdge.z > 0 && surface.a == 0 && ground.a == 0)
        return float4(DisplayColor(scene).rgb + ChasmColor(i.UV),1);
    if (ground.b > 0 && RoomEdge.z > 0)
        return float4(DisplayColor(scene).rgb + ground.b*float3(.164,.168,.176),1);
    scene.rgb = WetMirror(scene.rgb,i.UV,surface.rgb*2-1,i.UV.y*ViewSize.y,false);
    return DisplayColor(scene);
}

// 절벽 아래 멀리 있는 숲은 고정하고 밝은 수면의 반사광과 능선을 따라 흐르는 안개만 움직인다.
// 절벽의 바위는 바닥에서 깊이 내려갈수록 같은 안개에 잠긴다.
float4 ValleyDisplayPS(VSOut i):COLOR0
{
    float4 scene = tex2D(Source,i.UV);
    float4 foot = tex2D(GroundSampler,i.UV);
    float4 surface = tex2D(FloorSampler,i.UV);
    // 비에 젖은 포석(RoomMesh.fx 의 RainFilm)
    if (surface.a != 0)
        scene.rgb = WetMirror(scene.rgb,i.UV,surface.rgb*2-1,foot.a > 0.5 ? (foot.r*65280+foot.g*255)/16-512 : i.UV.y*ViewSize.y,true);
    float4 c = DisplayColor(scene);
    // 절벽 아래에서 올라온 안개가 앞쪽 계단을 스친다. 카메라가 움직여도 돌에 붙어 흐르게 한다.
    float2 p = ValleyOrigin + i.UV*ViewSize;
    float3 raw = surface.rgb*2-1;
    if (surface.a > 0 && dot(raw,raw) > 0.4 && p.y > 88)
    {
        float h = foot.a > 0.5 ? (foot.r*65280+foot.g*255)/16-512-i.UV.y*ViewSize.y : 0;
        float2 v = p*float2(.013,.044) + VistaTime*float2(.18,-.055);
        float drift = .5 + .28*sin(v.x+v.y+sin(1.7*v.x)) + .22*sin(2.3*v.y-.7*v.x+sin(v.x-VistaTime*.32));
        float low = smoothstep(88,290,p.y) * (1-smoothstep(18,80,h));
        c.rgb = lerp(c.rgb,float3(.34,.43,.55),low*(.038+.15*drift*drift));
    }
    float2 uv = VistaUV.xy+i.UV*VistaUV.zw;
    if (foot.a != 0)
    {
        float deep = i.UV.y*ViewSize.y-((foot.r*65280+foot.g*255)/16-512);
        // 제단에서 12~17칸 떨어진 외벽. 같은 거리의 덩굴과 돌 틈에는 같은 안개가 걸린다.
        float radius = length(float2(p.x,2*(p.y-deep))) / 45.2548;  // 등각 한 칸 = 32√2 px
        float shore = smoothstep(12,16.7,radius) * smoothstep(.42,.78,dot(raw,raw));
        // 회랑 안쪽은 난간이 끊긴 자리의 돌 윗날만 받는다. 안개는 바깥 절벽에 남긴다.
        float rail = (1-smoothstep(.13,.61,abs(radius-10.92))) * smoothstep(44,84,-deep);
        if (deep < 0 && shore + rail == 0) return c;
        // 바깥 돌의 윗날과 호수 쪽으로 돌아선 면만 밝힌다.
        float edge = foot.b * max(shore,rail);
        if (edge > 0)
        {
            float east = smoothstep(-.12,.76,raw.x);
            float lip = smoothstep(.08,.68,raw.z) * (1 - smoothstep(.82,1,raw.z));
            float crest = edge * smoothstep(4,54,-deep) * (lip*(.32+.68*east) + .22*east);
            crest += foot.b * rail * (.43*lip + .16*smoothstep(.62,.96,raw.z));
            c.rgb += float3(.11,.175,.24) * crest;
        }
        if (deep < -184) return c;
        // 벽을 타고 올라오는 안개는 원경의 시차와 무관하게 제사장 좌표에서 흐른다.
        float2 q = p*float2(.014,.042)+float2(VistaTime*.13,0);
        float wisp = .5+.25*sin(q.x+1.7*sin(q.y*.9+VistaTime*.05))+.25*sin(q.x*2.3-q.y*1.6+1.3*sin(q.y*2.1-VistaTime*.04));
        float fringe = shore * smoothstep(-184,25,deep) * (.10+.32*wisp);
        c.rgb = lerp(c.rgb,float3(.105,.195,.30),fringe);
        float veil = smoothstep(0,395,deep) * (.68+.32*wisp);
        c.rgb = lerp(c.rgb,float3(.050,.092,.132)*(.62+.76*wisp),veil);
        return c;
    }
    if (surface.a != 0) return c;
    float3 lake = tex2Dlod(VistaSampler,float4(uv,0,0)).rgb;
    float reflection = smoothstep(.56,.83,lake.g)*smoothstep(.50,.73,uv.x);
    float haze = lake.b;
    lake = lerp(dot(lake,float3(.30,.59,.11)),lake,.56);      // 잿빛 폐허 뒤에서 호수의 파랑만 튀지 않게 한다
    // 잔물결 둘이 어긋나 겹친 자리만 반짝인다. 한 겹이면 화면을 가로지르는 줄무늬가 된다
    float ripple = sin(uv.y*1130+VistaTime*2.1+2.7*sin(uv.x*173+uv.y*61-VistaTime*.8))*sin(uv.x*438-uv.y*367+1.9*sin(uv.y*241+VistaTime*.9)-VistaTime*1.3);
    // 능선의 긴 안개와 낮은 물안개가 서로 다른 속도로 흐른다. 숲 실루엣과 달빛 반사 길은 남긴다.
    float2 farUV = uv*float2(14,28) - VistaTime*float2(.084,.036);
    float ridge = sin(farUV.y + sin(farUV.x)*1.3 + .48*sin(farUV.x*2.7+farUV.y*.6));
    float2 nearUV = uv*float2(26,63) - VistaTime*float2(.31,-.074);
    float curl = sin(nearUV.x + .85*sin(nearUV.y*.53)) + .46*sin(nearUV.x*2.5-nearUV.y*.4);
    float drift = smoothstep(.12,1,sin(nearUV.y + curl + .53*ridge)) * (.56+.30*curl);
    float mist = (.68*smoothstep(-.44,.96,ridge) + .78*drift) * smoothstep(.13,.43,haze) * (1-.69*reflection);
    c.rgb += lake*float3(.47,.54,.60)*(.93+.21*ripple*reflection)+float3(.050,.070,.089)*mist;
    return c;
}

// 은하수(StarSea). 메시가 없는 자리에만 그린다. 은하는 섬과 같은 등각으로 누운 판이라 세로를 두 배로 펴서 읽는다.
texture StarGalaxy, StarSigns;
float4 StarAt;      // 화면 왼쪽 위의 자리(월드 px, 시차를 곱함): 은하 xy, 별자리 zw
float2 StarIsle;    // 화면 왼쪽 위에서 본 섬 한가운데
float StarTime, StarLit, StarPixel;   // 초, 켜진 별자리 수, 화면 한 점의 크기(월드 px)
#define STAR_SPAN 900.0
sampler2D GalaxySampler : register(s5) = sampler_state
{
    Texture=<StarGalaxy>; MinFilter=Linear; MagFilter=Linear; MipFilter=Linear; AddressU=Clamp; AddressV=Clamp;
};
sampler2D SignSampler : register(s6) = sampler_state
{
    Texture=<StarSigns>; MinFilter=Linear; MagFilter=Linear; MipFilter=Linear; AddressU=Clamp; AddressV=Clamp;
};

float3 StarHash(float2 c)
{
    float3 h = frac(c.xyx*float3(0.1031,0.1030,0.0973));
    h += dot(h,h.yzx+33.33);
    return frac((h.xxy+h.yzz)*h.zyx);
}

// 칸마다 별 하나. 은하와 함께 돌되 화면에서는 늘 둥글다. 한 점보다 작아지지 않게 해 움직여도 깜박이지 않는다.
float StarLayer(float2 q, float2 spin, float cell, float size, float rare)
{
    float2 id = floor(q/cell);
    float3 h = StarHash(id+cell*7.0);
    float2 d = q-(id+0.2+0.6*h.xy)*cell;
    d = float2(d.x*spin.x+d.y*spin.y, (d.y*spin.x-d.x*spin.y)*0.5);
    float r = max(size,StarPixel*0.62);
    float twinkle = 0.78+0.22*sin(StarTime*(0.8+2.1*h.x)+h.y*44.0);
    return pow(h.z,rare)*twinkle*exp(-dot(d,d)/(r*r))*min(1.0,(size*size)/(r*r)*1.6);
}

float3 StarColor(float2 uv)
{
    float2 p = StarAt.xy+uv*ViewSize;
    p.y *= 2.0;
    float2 spin;
    sincos(StarTime*0.0032,spin.y,spin.x);
    float2 q = float2(p.x*spin.x-p.y*spin.y,p.x*spin.y+p.y*spin.x);
    float3 dust = tex2Dlod(GalaxySampler,float4(q/(2.0*STAR_SPAN)+0.5,0,0)).rgb;
    float lum = dot(dust,float3(0.299,0.587,0.114));
    // 섬 둘레는 별이 비어 있다
    float2 isle = StarIsle+uv*ViewSize;
    float away = smoothstep(330.0,690.0,length(float2(isle.x,isle.y*2.0)));
    // 은하가 밝은 자리일수록 빽빽하다. 구름이 아니라 별무리로 읽히는 것은 이 알갱이 덕이다
    float crowd = 0.10+5.2*lum*lum+1.3*lum;
    float stars = (StarLayer(q,spin,4.6,0.36,2.0) + StarLayer(q+19.0,spin,7.0,0.42,3.2)*1.5)*crowd
                + StarLayer(q+41.0,spin,19.0,0.55,3.0)*1.5*(0.55+1.6*lum);
    float big = StarLayer(q+97.0,spin,71.0,0.90,3.2)*1.6;
    float halo = StarLayer(q+97.0,spin,71.0,4.2,3.2)*1.6;
    float3 h = StarHash(floor(q/7.0));
    float3 tint = lerp(float3(0.78,0.88,1.0),float3(1.0,0.86,0.70),h.x);
    float3 c = dust*lerp(0.30,0.62,away) + (stars*tint + big*float3(0.95,0.97,1.0) + halo*0.10*float3(0.6,0.75,1.0))*lerp(0.35,1.0,away);
    // 잠든 이들의 별자리
    float2 s = StarAt.zw+uv*ViewSize;
    s.y *= 2.0;
    float2 mark = tex2Dlod(SignSampler,float4(s/(2.0*STAR_SPAN)+0.5,0,0)).rg;
    float on = step(mark.g*255.0/20.0,StarLit);
    float breath = 0.88+0.12*sin(StarTime*0.9+floor(mark.g*12.75)*2.3);
    c += on*mark.r*breath*float3(1.0,0.90,0.72);
    // 8비트 화면에 층이 지지 않게 흩는다
    float2 cellPx = floor(uv*ViewSize/StarPixel);
    return max(0,c+(frac(52.9829189*frac(dot(cellPx,float2(0.06711056,0.00583715))))-0.5)/255.0);
}

float4 StarDisplayPS(VSOut i):COLOR0
{
    float4 c = DisplayColor(tex2D(Source,i.UV));
    if (tex2D(FloorSampler,i.UV).a == 0 && tex2D(GroundSampler,i.UV).a == 0) c.rgb += StarColor(i.UV);
    return c;
}
float4 FromDisplayPS(VSOut i):COLOR0
{
    float4 s=tex2D(Source,i.UV);
    float3 d=saturate(SoftLimit(max(0,s.rgb),0.82,0.18));
    float3 c=lerp(d/12.92,pow((d+0.055)/1.055,2.4),step(0.04045,d));
    return float4(InvAces(c)/Exposure,s.a);
}
technique ToDisplay { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL ToDisplayPS(); } };
technique WetDisplay { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL WetDisplayPS(); } };
technique StarDisplay { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL StarDisplayPS(); } };
technique ValleyDisplay { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL ValleyDisplayPS(); } };
technique FromDisplay { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL FromDisplayPS(); } };
technique Light { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL LightPS(); } };
technique Decode { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL DecodePS(); } };
technique Extract { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL ExtractPS(); } };
technique Tone { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL TonePS(); } };

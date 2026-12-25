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
    float3 raw = surface.rgb*2-1;
    float len2 = dot(raw,raw);
    if (len2 < 0.81 || len2 > 0.957 || raw.z < 0.62) return DisplayColor(scene);
    float depth = smoothstep(0.045,0.146,1-len2);
    float lum = dot(scene.rgb,float3(0.299,0.587,0.114));
    float visibility = smoothstep(0.0006,0.018,lum);
    if (visibility<0.02) return DisplayColor(scene);
    float2 tilt = raw.xy;
    float crest = smoothstep(0.016,0.096,tilt.y+0.47*tilt.x);
    // 물비늘은 그 자리에 닿은 빛의 색을 띤다. 횃불 옆 웅덩이가 파랗게 뜨지 않는다.
    float3 hue = scene.rgb/max(max(scene.r,max(scene.g,scene.b)),0.0001);
    float3 sheen = lerp(float3(0.59,0.78,0.95),hue,0.6)*(0.006+0.026*crest+0.077*crest*crest*crest);
    float3 water = scene.rgb + sheen;
    // 등각 화면에서 발을 기준으로 위아래가 대칭이다. 넓게 찾은 뒤 발 위치로 표본을 보정한다.
    float y = i.UV.y*ViewSize.y;
    float x = saturate(i.UV.x+tilt.x*39/ViewSize.x);
    for (int s=1; s<=12; s++)
    {
        float dy = s*10.0;
        if (dy>y) break;
        float4 g = tex2Dlod(GroundSampler,float4(x,(y-dy)/ViewSize.y,0,0));
        float dist = 2*(y-((g.r*65280+g.g*255)/16-512));
        if (g.a<0.5 || dist<0 || dist>dy+5) continue;
        float2 uv = float2(x,(y-dist+tilt.y*36)/ViewSize.y);
        if (uv.y<=0) break;
        float4 hit = tex2Dlod(GroundSampler,float4(uv,0,0));
        if (hit.a>0.5)
        {
            float3 refl = tex2Dlod(Source,float4(uv,0,0)).rgb;
            float fade = 1-smoothstep(34,115,dist);
            water = lerp(scene.rgb, min(refl,0.55)*float3(0.70,0.83,0.94),0.52*fade) + sheen;
        }
        break;
    }
    scene.rgb = lerp(scene.rgb,water,depth*visibility);
    return DisplayColor(scene);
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
technique FromDisplay { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL FromDisplayPS(); } };
technique Light { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL LightPS(); } };
technique Decode { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL DecodePS(); } };
technique Extract { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL ExtractPS(); } };
technique Tone { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL TonePS(); } };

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

// 표시 색 변환 때 이미 읽는 조명 합성본을 그대로 쓴다. 깊은 물에서만 짧은 거울상을 찾는다.
float4 WetDisplayPS(VSOut i):COLOR0
{
    float4 scene = tex2D(Source,i.UV);
    float3 raw = tex2D(FloorSampler,i.UV).rgb*2-1;
    float len2 = dot(raw,raw);
    if (len2 < 0.81 || len2 > 0.957 || raw.z < 0.62) return DisplayColor(scene);
    float depth = smoothstep(0.045,0.146,1-len2);
    float lum = dot(scene.rgb,float3(0.299,0.587,0.114));
    float visibility = smoothstep(0.0006,0.018,lum);
    if (visibility<0.02) return DisplayColor(scene);
    float2 tilt = raw.xy;
    float crest = smoothstep(0.016,0.096,tilt.y+0.47*tilt.x);
    float3 sheen = float3(0.59,0.78,0.95)*(0.006+0.026*crest+0.077*crest*crest*crest);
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

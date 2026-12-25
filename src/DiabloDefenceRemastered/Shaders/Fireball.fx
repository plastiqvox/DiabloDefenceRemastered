// 불핵·외곽 불길·열기 메시를 별도로 그린다. 픽셀 레이마칭·원화·카메라 방향 판은 사용하지 않는다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif
float4x4 MatrixTransform;
float OitPass, Shell, Depth3D, IsoN, IsoH16, UseGround, FlowAge, Seed, Kind, Opacity;
float2 Camera, ViewSize;
float3 Center, Radii, Flow;
static const float3 CameraDirection=float3(0,0.8660254,0.5);
texture GroundTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture=<GroundTexture>; MinFilter=Point; MagFilter=Point; AddressU=Clamp; AddressV=Clamp;
};
texture3D NoiseVolume;
sampler3D NoiseSampler : register(s2) = sampler_state
{
    Texture=<NoiseVolume>; MinFilter=Linear; MagFilter=Linear;
    AddressU=Wrap; AddressV=Wrap; AddressW=Wrap;
};
texture SceneTexture;
sampler2D SceneSampler : register(s3) = sampler_state
{
    Texture=<SceneTexture>; MinFilter=Linear; MagFilter=Linear; AddressU=Clamp; AddressV=Clamp;
};
texture BlackbodyTexture;
sampler2D BlackbodySampler : register(s4) = sampler_state
{
    Texture=<BlackbodyTexture>; MinFilter=Linear; MagFilter=Linear; AddressU=Clamp; AddressV=Clamp;
};
struct VSOut { float4 Position:SV_POSITION; float3 Local:TEXCOORD0; float2 Screen:TEXCOORD1; float3 Normal:TEXCOORD2; };
float3 SideAxis()
{
    float3 reference=abs(Flow.z)>0.95 ? float3(1,0,0) : float3(0,0,1);
    return normalize(cross(reference,Flow));
}
float3 Physical(float3 p)
{
    float3 side=SideAxis(),up=cross(Flow,side),scaled=p*Radii;
    return Center+Flow*scaled.x+side*scaled.y+up*scaled.z;
}
float Depth(float3 physical)
{
    return -0.6123724*(physical.y*0.5-IsoH16)/16-0.5*physical.z*0.8660254/39.1918;
}
float3 VertexHash(float2 p)
{
    float3 q=frac(float3(p.x,p.y,p.x)*float3(0.1031,0.1030,0.0973));
    q+=dot(q,q.yzx+33.33);
    return frac((q.xxy+q.yzz)*q.zyx);
}
float3 VertexNoise(float2 p)
{
    float2 i=floor(p),f=frac(p); f=f*f*(3-2*f);
    return lerp(lerp(VertexHash(i),VertexHash(i+float2(1,0)),f.x),lerp(VertexHash(i+float2(0,1)),VertexHash(i+1),f.x),f.y);
}
VSOut MainVS(float3 position:POSITION0,float3 normal:NORMAL0,float2 uv:TEXCOORD0)
{
    VSOut o;
    float3 p=position;
    float3 seedOffset=float3(Seed*0.37,Seed*0.81,Seed*0.24)+Shell*3.1;
    float3 flowUV=(position*2.4+seedOffset+float3(FlowAge*3.5,0,-FlowAge*1.8))/64;
    float3 turbulence=VertexNoise((flowUV.xy+flowUV.z*float2(0.37,0.71))*64)*2-1;
    float spark=step(3.5,Kind)*(1-step(4.5,Kind));
    float strength=lerp(Shell<0.5 ? 0.16 : 0.30,0,spark);
    p+=turbulence*strength;
    // 큰 불덩이의 말림과 작은 표면 불꽃은 서로 다른 속도로 흐른다.
    float roll=sin(position.x*2.7-FlowAge*5+Seed*0.3)*(Shell<0.5 ? 0.12 : 0.65);
    float sr=sin(roll),cr=cos(roll);
    p.yz=float2(p.y*cr-p.z*sr,p.y*sr+p.z*cr);
    p.yz+=float2(turbulence.z,turbulence.y)*strength*(1-saturate(abs(position.x)));
    if(Shell<0.5) p*=abs(Flow.z)>0.95 ? float3(0.80,0.59,0.59) : float3(0.91,0.80,0.80);
    if(Kind<0.5 && abs(Flow.z)<0.95) p.yz*=lerp(0.72,1.14,smoothstep(-0.8,0.6,p.x));
    if(Shell>1.5) p*=1.25;
    float3 physical=Physical(p);
    float2 screen=float2(physical.x,physical.y*0.5-physical.z*0.8660254);
    float d=Depth(physical),encoded=0;
    if(Depth3D>0.5)
    {
        float dmin=-0.6123724*(2*IsoN+2)-3;
        encoded=saturate((d-dmin)/(0.6123724*2+1-dmin));
    }
    o.Position=mul(float4(screen,encoded,1),MatrixTransform);
    o.Local=p;
    o.Normal=normal;
    o.Screen=o.Position.xy/o.Position.w*float2(0.5,-0.5)+0.5;
    return o;
}
float Visibility(VSOut i)
{
    if(UseGround<0.5) return 1;
    float4 g=tex2D(GroundSampler,i.Screen);
    float pixelY=Camera.y+i.Screen.y*ViewSize.y;
    float groundY=g.a>0.5 ? (floor(g.r*255+0.5)*256+floor(g.g*255+0.5))/16-512+Camera.y : pixelY;
    float scene=-0.6123724*(groundY-IsoH16)/16-0.5*max(0,groundY-pixelY)/39.1918;
    return 1-smoothstep(-0.01,0.04,Depth(Physical(i.Local))-scene);
}
float Facing(VSOut i)
{
    float3 side=SideAxis(),up=cross(Flow,side);
    float3 view=float3(dot(CameraDirection,Flow),dot(CameraDirection,side),dot(CameraDirection,up));
    return dot(normalize(i.Normal/Radii),view);
}
float4 MainPS(VSOut i):COLOR0
{
    float facing=Facing(i);
    clip(facing);
    float fresnel=0.02+0.98*pow(1-saturate(facing),5);
    float edge=smoothstep(0,0.35,facing);
    float3 offset=float3(Seed*0.37,Seed*0.81,Seed*0.24)+Shell*7.1;
    float3 warp=tex3D(NoiseSampler,(i.Local*2+offset+float3(FlowAge*2.4,0,-FlowAge*1.6))/64).rgb*2-1;
    float3 q=i.Local+warp*0.28;
    float curl=sin(q.x*2.4-FlowAge*4.5+Seed*0.3)*0.7;
    float sc=sin(curl),cc=cos(curl);
    q.yz=float2(q.y*cc-q.z*sc,q.y*sc+q.z*cc);
    float3 adv=float3(q.x*1.7+FlowAge*5.5,q.y*2.5,q.z*2.5-FlowAge*2)+offset;
    float coarse=tex3D(NoiseSampler,adv/64).r;
    float fine=tex3D(NoiseSampler,(q*7+offset*1.7+float3(FlowAge*14,0,-FlowAge*5))/64).g;
    float micro=tex3D(NoiseSampler,(q*10+offset+FlowAge*6)/64).b;
    float field=coarse*0.72+fine*0.24+micro*0.04;
    float column=Kind<0.5 && abs(Flow.z)>0.95 ? 1 : 0;
    float threshold=lerp(0.34,0.46,column)+saturate(q.x*0.5+0.5)*0.06;
    float aa=max(0.012,fwidth(field)*0.5);
    float sheet=smoothstep(threshold-aa,threshold+lerp(0.24,0.15,column)+aa,field);
    float torn=smoothstep(0.28,0.72,fine);
    float density=sheet*(0.64+torn*0.36)*edge;
    float temperature=saturate(sheet*0.86+fine*0.12);
    if(Shell<0.5)
    {
        density=(0.30+sheet*0.70)*edge*smoothstep(0.16,0.38,field);
        if(column>0.5) density=max(0.10+sheet*0.90,pow(saturate(facing),16)*0.70)*edge;
        temperature=saturate(0.60+coarse*0.22+pow(saturate(facing),6)*0.16);
    }
    if(Kind>2.5 && Kind<3.5) { density=smoothstep(0.2,0.7,field)*edge; temperature=0; }
    if(Kind>3.5 && Kind<4.5) { density=edge; temperature=1; }
    // 지면 폭발은 바닥을 통째로 가리는 원판이 되지 않게 틈을 더 크게 낸다.
    if(Kind>4.5) density=sheet*(0.22+torn*0.78)*edge*0.70;
    float alpha=saturate(density*Opacity*(Shell<0.5 ? 0.80 : 0.72))*Visibility(i);
    clip(alpha-0.003);
    float heat=saturate(temperature-fresnel*0.20);
    float hotCore=saturate(coarse*0.78+fine*0.22);
    float kelvin=Shell<0.5 ? lerp(1600,7000,hotCore*hotCore) : lerp(1000,2450,heat);
    float3 blackbody=tex2D(BlackbodySampler,float2((kelvin-1000)/6500,0.5)).rgb;
    float emission=Shell<0.5 ? lerp(1.2,28,hotCore*hotCore*hotCore) : lerp(0.12,3.5,heat*heat);
    float3 color=blackbody*emission;
    if(Kind>3.5 && Kind<4.5) color=tex2D(BlackbodySampler,float2(0.82,0.5)).rgb*36;
    if(Kind>2.5 && Kind<3.5) color=float3(0.009,0.007,0.006)*(0.65+coarse);
    if(OitPass>2.5) return float4(0,0,0,alpha);
    if(OitPass>1.5)
    {
        float weight=clamp(pow(alpha*6+0.01,3),0.01,16);
        return float4(color*alpha*weight,alpha*weight);
    }
    if(OitPass>0.5) return float4(max(0,color-1.5)*alpha*0.04,0);
    return float4(color*alpha,alpha);
}
float4 HeatPS(VSOut i):COLOR0
{
    float facing=Facing(i); clip(facing);
    float3 noise=tex3D(NoiseSampler,(i.Local*5+float3(FlowAge*12,Seed,-FlowAge*9))/64).rgb;
    float mask=smoothstep(0,0.5,facing)*Opacity*Visibility(i);
    float2 shift=(noise.rg-0.5)*3.5/ViewSize;
    float alpha=mask*0.28;
    return float4(tex2D(SceneSampler,i.Screen+shift).rgb*alpha,alpha);
}
technique Fireball { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL MainPS(); } };
technique Heat { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL HeatPS(); } };

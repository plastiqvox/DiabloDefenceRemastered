// 법선 버퍼 쓰기 (2026-11-22 3D 배경 A — 법선 빛). 바닥 y 버퍼와 같은 차례로 그린다.
//  Write: 구운 법선 그림(premultiplied)의 불투명 픽셀에 법선(RGB = n × 0.5 + 0.5, 화면 오른쪽·화면 아래(바닥)·위)과 A = 1 을 쓴다.
//  Erase: 법선 없는 그림(유닛·원작 그림)의 불투명 픽셀을 0 으로 — 빛은 그 픽셀에서 법선을 쓰지 않는다(예전 그대로).
//  Unit: 유닛 그림의 명암과 윤곽에서 요철을 짐작한다.
//  Body: 3D 로 그린 주인공(LiveHero.cs)과 문지기 기사(GateKnightArt.cs). 면 방향을 모형에서 그대로 받고 그림의 명암은 붓 자국만큼만 더한다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float4 FrameUV;
float2 Texel;
float4 UnitSurface;

texture SpriteTexture;
sampler2D SpriteSampler = sampler_state
{
    Texture = <SpriteTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

texture BodyTexture;
sampler2D BodySampler = sampler_state
{
    Texture = <BodyTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Tex : TEXCOORD0;
};

VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 tex : TEXCOORD0)
{
    VSOut o;
    o.Position = mul(position, MatrixTransform);
    o.Color = color;
    o.Tex = tex;
    return o;
}

float4 WritePS(VSOut input) : COLOR0
{
    float4 t = tex2D(SpriteSampler, input.Tex);
    clip(t.a - 0.5);
    return float4(t.rgb / t.a, 1);
}

float4 ErasePS(VSOut input) : COLOR0
{
    float a = tex2D(SpriteSampler, input.Tex).a;
    clip(a - 0.5);
    return float4(0, 0, 0, 0);
}

// 그림의 밝기를 잔요철로 읽는다. 몸 밖은 가운데 밝기로 채워 윤곽선이 요철로 잡히지 않게 한다(윤곽의 굴곡은 BodySlope 가 맡는다).
float SpriteHeight(float2 uv, float body)
{
    float4 c=tex2D(SpriteSampler,clamp(uv,FrameUV.xy+Texel*0.5,FrameUV.zw-Texel*0.5));
    return dot(c.rgb,float3(0.2126,0.7152,0.0722))+(1-c.a)*body;
}

#define BODY_TAPS 32
#define BODY_RADIUS 18.0   // 몸을 둥글게 보는 거리(월드 px)
#define BODY_SLOPE 3.0      // 윤곽에서의 기울기
#define BRUSH 0.35          // 3D 몸에 더하는 붓 자국의 요철
#define FEATHER_SHINE 0.34  // 깃의 윤기
#define WET_SHINE 0.42      // 흠뻑 젖은 살의 윤기

// 실루엣을 부풀린 몸의 기울기(화면 오른쪽·아래로 두꺼워지는 정도). 둘레를 나선으로 훑어 몸이 있는 쪽을 찾는다.
// 윤곽에서 가장 가파르고 몸 가운데로 갈수록 0 이 된다. px = 월드 1px 의 UV.
float2 BodySlope(float2 uv, float2 px)
{
    float2 g=0;
    [unroll] for (int i=0;i<BODY_TAPS;i++)
    {
        float angle=i*2.3999632;
        float2 dir=float2(cos(angle),sin(angle));
        float2 at=uv+dir*(1+BODY_RADIUS*(i+0.5)/BODY_TAPS)*px;
        float2 inside=step(FrameUV.xy,at)*step(at,FrameUV.zw);
        g+=dir*(tex2Dlod(SpriteSampler,float4(at,0,0)).a*inside.x*inside.y);
    }
    return g*(3.14159265/BODY_TAPS);
}
// 주인공의 모든 동작에서 같은 색 기준을 쓴다. 보라색 수정과 밝은 금속은 좁은 반사광,
// 따뜻한 가죽은 완만한 광택, 어두운 로브는 큰 주름만 남긴다. 돌려주는 값 = (광택, 잔요철의 몫)
float2 Attire(float4 c, float luminance, float relief, float pale)
{
    float3 dye = c.rgb / max(c.a,0.01);
    float gem = smoothstep(0.045,0.22,dye.b-max(dye.r*0.82,dye.g));
    float leather = smoothstep(0.04,0.20,dye.r-dye.b)*smoothstep(0.12,0.38,luminance);
    float clasp = smoothstep(0.34,0.68,luminance)*saturate(0.25+pale*0.52+relief*0.56);
    float cloth = 0.025+0.05*smoothstep(0.18,0.66,luminance)*(0.4+0.6*pale);
    return float2(lerp(lerp(lerp(cloth,0.29,leather),0.77,clasp),0.96,gem), lerp(0.32,0.68,leather)+0.42*max(clasp,gem));
}
float4 UnitPS(VSOut input):COLOR0
{
    float4 c=tex2D(SpriteSampler,input.Tex); clip(c.a-0.5);
    float luminance=dot(c.rgb,float3(0.2126,0.7152,0.0722))/max(c.a,0.001);
    float dx=SpriteHeight(input.Tex+float2(Texel.x,0),luminance)-SpriteHeight(input.Tex-float2(Texel.x,0),luminance);
    float dy=SpriteHeight(input.Tex+float2(0,Texel.y),luminance)-SpriteHeight(input.Tex-float2(0,Texel.y),luminance);
    float shine=0.10+0.18*smoothstep(0.35,0.80,luminance);
    float2 slope=float2(dx,dy)*1.6;
    if (UnitSurface.z>0)
    {
        // 큰 굴곡을 먼저 잡고 작은 픽셀의 요철은 약하게 남긴다. 이웃 프레임은 SpriteHeight에서 차단.
        float2 r=max(Texel,UnitSurface.xy);
        float bx=SpriteHeight(input.Tex+float2(r.x,0),luminance)-SpriteHeight(input.Tex-float2(r.x,0),luminance);
        float by=SpriteHeight(input.Tex+float2(0,r.y),luminance)-SpriteHeight(input.Tex-float2(0,r.y),luminance);
        // 피부의 젖은 결, 마른 뼈, 노출된 금속, 빛을 먹는 상복. 같은 적의 마모도는 프레임이 바뀌어도 고정한다.
        float wear=UnitSurface.w;
        float chroma=(max(c.r,max(c.g,c.b))-min(c.r,min(c.g,c.b)))/max(c.a,0.01);
        float pale=1-smoothstep(0.07,0.34,chroma);
        float relief=saturate(length(float2(dx,dy))*2.8);
        float edge=smoothstep(0.18,0.66,luminance)*(0.4+0.6*pale);
        float skin=0.065+0.20*edge+0.08*wear*relief;
        float bone=0.12+0.31*edge;
        float metal=smoothstep(0.08,0.55,edge+relief*0.35*pale);
        float cloth=0.025+0.05*edge;
        float detail=0.85;
        if (UnitSurface.z<1.5) { shine=skin; detail=0.56+wear*0.32; }
        else if (UnitSurface.z<2.5) shine=bone*(1.1-0.33*wear);
        else if (UnitSurface.z<3.5)
        {
            // 마모된 면은 광택을 줄이고 작은 흠집의 요철만 남긴다.
            shine=lerp(0.09,0.76-0.29*wear,metal);
            detail=0.62+wear*0.72;
        }
        else if (UnitSurface.z<4.5) { shine=lerp(cloth,bone,edge); detail=0.38; }
        else
        {
            float2 attire=Attire(c,luminance,relief,pale);
            shine=attire.x; detail=attire.y;
        }
        slope=float2(bx,by)*1.85+float2(dx,dy)*detail+BodySlope(input.Tex,UnitSurface.xy/3)*BODY_SLOPE;
    }
    // 오른쪽으로 두꺼워지는 면은 왼쪽을, 아래로 두꺼워지는 면(머리·어깨 윗면)은 위를 본다.
    float3 n=normalize(float3(0,0.8660254,0.5)+float3(-slope.x,-slope.y*0.5,slope.y*0.8660254));
    // 길이 절반으로 적는다 = 유닛 표시(2026-12-02) — LightAdd 가 유닛만 감싸는 빛으로(뒤에서 오는 횃불에 새까매지지 않게), Ao 는 유닛을 건너뜀
    return float4(n*0.25+0.5,1-0.4*shine);
}

float4 BodyPS(VSOut input):COLOR0
{
    float4 c=tex2D(SpriteSampler,input.Tex); clip(c.a-0.5);
    float luminance=dot(c.rgb,float3(0.2126,0.7152,0.0722))/max(c.a,0.001);
    float dx=SpriteHeight(input.Tex+float2(Texel.x,0),luminance)-SpriteHeight(input.Tex-float2(Texel.x,0),luminance);
    float dy=SpriteHeight(input.Tex+float2(0,Texel.y),luminance)-SpriteHeight(input.Tex-float2(0,Texel.y),luminance);
    // 가장자리의 화소는 몸이 덮은 만큼만 적혀 있다.
    float4 face=tex2D(BodySampler,input.Tex);
    face.rgb/=max(face.a,0.001);
    float pale=1-smoothstep(0.07,0.34,(max(c.r,max(c.g,c.b))-min(c.r,min(c.g,c.b)))/max(c.a,0.01));
    float shine=lerp(Attire(c,luminance,saturate(length(float2(dx,dy))*2.8),pale).x,FEATHER_SHINE,face.b);
    // 살은 옷이나 쇠가 아니다. 젖은 만큼만 번들거린다(Flesh.fx).
    if (abs(UnitSurface.z-1)<0.5) shine=lerp(0.06,WET_SHINE,face.b);
    float2 side=face.a>0?face.rg*2-1:0;
    float3 n=normalize(float3(side.x-dx*BRUSH,side.y+dy*BRUSH,sqrt(saturate(1-dot(side,side)))+0.001));
    // 화면 오른쪽, 화면 위, 카메라 쪽 → 화면 오른쪽, 바닥 아래쪽, 위
    n=float3(n.x,0.8660254*n.z-0.5*n.y,0.5*n.z+0.8660254*n.y);
    return float4(n*0.25+0.5,1-0.4*shine);
}

technique Write
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL WritePS();
    }
};

technique Erase
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL ErasePS();
    }
};
technique Unit { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL UnitPS(); } };
technique Body { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL BodyPS(); } };

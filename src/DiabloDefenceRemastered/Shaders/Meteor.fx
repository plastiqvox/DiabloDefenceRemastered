// 메테오 전용: 폭발(두 장 32프레임)·꼬리(16프레임 반복)·잔불은 실제 연속 원화를 재생한다. 예전 한 장 꼬리(Kind 1 — 휘어 일렁임)와 돌 그림은 예비.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif
float4x4 MatrixTransform;
float Kind, Age, Progress, Seed, Emission;
float4 GroundFrame, GroundNextFrame;
float GroundFrameBlend;
float4 ImpactFrame, ImpactNextFrame;
float ImpactFrameBlend;
texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state
{
    Texture = <SpriteTexture>;
    MinFilter = Linear; MagFilter = Linear;
    AddressU = Clamp; AddressV = Clamp;
};
// 다음 칸이 든 장(2026-12-03 폭발 두 장 32프레임 — 16 → 17 은 장이 바뀐다). 한 장짜리(꼬리)는 같은 그림을 넘긴다.
texture NextTexture;
sampler2D NextSampler : register(s1) = sampler_state
{
    Texture = <NextTexture>;
    MinFilter = Linear; MagFilter = Linear;
    AddressU = Clamp; AddressV = Clamp;
};
struct VSOut { float4 Position : SV_POSITION; float4 Color : COLOR0; float2 Tex : TEXCOORD0; };
VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 uv : TEXCOORD0)
{
    VSOut o; o.Position = mul(position, MatrixTransform); o.Color = color; o.Tex = uv; return o;
}
float Hash(float2 p) { return frac(sin(dot(p, float2(127.1,311.7))) * 43758.5453); }
float Noise(float2 p)
{
    float2 a = floor(p), f = frac(p); f = f*f*(3-2*f);
    return lerp(lerp(Hash(a),Hash(a+float2(1,0)),f.x),lerp(Hash(a+float2(0,1)),Hash(a+1),f.x),f.y);
}
// 불 색 맞추기(2026-12-02 사용자 "다른 불길과 비슷한 불색으로"): 파이어 월·파이어볼·바닥 불(VolumeFire.fx Ramp)과 같은 흑체 색 띠로 불 픽셀만 다시 칠한다.
// 그림은 미리 곱한 알파라 색을 나눠 꺼내고, 따뜻한 정도(빨강 − 파랑)로 불만 고른다 — 연기·먼지·돌의 회색은 그대로.
#define FIRE_GRADE 0.85
float3 Ramp(float t)
{
    float3 c = lerp(float3(0.35, 0.03, 0.00), float3(1.00, 0.24, 0.02), saturate(t / 0.35));
    c = lerp(c, float3(1.00, 0.55, 0.10), saturate((t - 0.35) / 0.35));
    return lerp(c, float3(1.00, 0.88, 0.55), saturate((t - 0.75) / 0.25));
}
float4 FireGrade(float4 c)
{
    if (c.a < 0.004) return c;
    float3 s = c.rgb / c.a;
    float warm = smoothstep(0.08, 0.35, s.r - s.b);
    // 색 = 휘도로 고른 띠 색(주황 중간 → 밝은 심만 흰 노랑), 밝기 = 원래 가장 밝은 채널. 가장 밝은 채널로 색을 고르면 꼬리 전체가 흰 노랑으로 바랬다
    float bright = max(s.r, max(s.g, s.b));
    float heat = saturate(dot(s, float3(0.3, 0.59, 0.11)) * 1.25);   // 휘도 그대로면 파이어 월보다 붉었다 → 한 단계 밝은 쪽
    float3 r = Ramp(heat);
    s = lerp(s, r * (bright / max(r.r, 0.001)), warm * FIRE_GRADE);

    return float4(s * c.a, c.a);
}
float4 GroundPS(VSOut i)
{
    float4 c = tex2D(SpriteSampler,i.Tex);
    c *= smoothstep(0.02,0.16,c.a);
    if (Emission > 0.5)
    {
        float glow = smoothstep(0.18,0.70,c.r-c.b*0.6);
        c.rgb *= glow*0.08; c.a=0;
    }
    return c*i.Color;
}
float4 GroundFirePS(VSOut i)
{
    // 바닥 위치와 UV는 고정한다. 불꽃의 솟음·분열·소멸은 그림 자체에 들어 있다.
    float4 a = tex2D(SpriteSampler,GroundFrame.xy+i.Tex*GroundFrame.zw);
    float4 b = tex2D(SpriteSampler,GroundNextFrame.xy+i.Tex*GroundNextFrame.zw);
    float4 c = lerp(a,b,GroundFrameBlend);
    c *= smoothstep(0.02,0.16,c.a);
    if (Emission > 0.5)
    {
        float glow = smoothstep(0.18,0.70,c.r-c.b*0.6);
        c.rgb *= glow*0.12; c.a=0;
    }
    return c*i.Color;
}
float4 ImpactPS(VSOut i)
{
    // 고정된 착탄점에서 점화·폭발·파편 비산·분진 소멸의 실제 원화를 한 번 재생한다.
    float4 a = tex2D(SpriteSampler,ImpactFrame.xy+i.Tex*ImpactFrame.zw);
    float4 b = tex2D(NextSampler,ImpactNextFrame.xy+i.Tex*ImpactNextFrame.zw);
    float4 c = FireGrade(lerp(a,b,ImpactFrameBlend));
    c *= smoothstep(0.02,0.16,c.a);
    if (Emission > 0.5)
    {
        float hot = smoothstep(0.22,0.78,max(c.r,max(c.g,c.b)));
        c.rgb *= hot*0.20; c.a=0;
    }
    return c*i.Color;
}
float4 TailLoopPS(VSOut i)
{
    // 꼬리 16프레임 반복 원화(2026-12-03): 불길의 솟음·갈라짐은 그림에 들어 있어 예전 한 장 꼬리의 휘기·위상 교차는 빼고,
    // 위쪽만 아주 약하게 흔든다(칸 밖을 읽지 않게 가둠). 프레임 자리는 폭발과 같은 Impact* 값을 쓴다.
    float2 uv = i.Tex;
    float height = saturate((0.85-uv.y)/0.85);
    uv.x = saturate(uv.x + sin(uv.y*9-Age*8+Seed)*0.01*height);
    float4 a = tex2D(SpriteSampler,ImpactFrame.xy+uv*ImpactFrame.zw);
    float4 b = tex2D(NextSampler,ImpactNextFrame.xy+uv*ImpactNextFrame.zw);
    float4 c = FireGrade(lerp(a,b,ImpactFrameBlend));
    float hot = smoothstep(0.22,0.78,max(c.r,max(c.g,c.b)));
    c *= smoothstep(0.02,0.16,c.a);
    if (Emission > 0.5) { c.rgb *= hot*0.24; c.a=0; }
    return c*i.Color;
}
float4 MainPS(VSOut i) : COLOR0
{
    float2 uv = i.Tex;
    if (Kind > 5.5) return TailLoopPS(i);
    if (Kind > 4.5) return GroundFirePS(i);
    if (Kind > 3.5)
    {
        // 화면의 2:1 타원. 실제 폭발 반경을 읽고, 도착할수록 둘레의 맥동이 빨라진다.
        float2 p = (uv-0.5)*2;
        float r = length(p), angle = atan2(p.y,p.x);
        float ring = (1-smoothstep(0.025,0.065,abs(r-0.90))) * (0.62+0.38*sin(angle*10-Age*9)*sin(angle*10-Age*9));
        float glow = saturate(1-r)*0.10*(0.4+Progress);
        float a = saturate(ring+glow) * (0.65+0.35*sin(Age*(8+Progress*9))*sin(Age*(8+Progress*9)));
        float4 c = float4(float3(1.0,0.28+Progress*0.16,0.055)*a,a);
        if (Emission > 0.5) { c.rgb *= 0.20; c.a=0; }
        return c*i.Color;
    }
    if (Kind > 2.5) return GroundPS(i);
    if (Kind > 1.5) return ImpactPS(i);
    float noise = Noise(float2(uv.x*9+Seed, uv.y*11+Age*8));
    if (Kind > 0.5)
    {
        float height = saturate((0.85-uv.y)/0.85);
        float amp = 0.065;
        // 꼬리의 큰 불길은 느리게 말리고, 가는 결은 더 빠르게 위로 흐른다.
        uv.x += sin(uv.y*7-Age*7+Seed)*0.045*height;
        uv.x += sin(uv.y*15+Age*12+Seed)*amp*height + (noise-0.5)*amp*height;
        uv.y += sin(uv.x*11+Age*9+Seed)*0.018*height;
        // 두 위상을 교차 합성해 위로 흐르고, 반복할 때 튀지 않게 한다.
        float phase = frac(Age*1.7+Seed);
        float shift = 0.32*height;
        float2 a = uv+float2(0,phase*shift), b=uv+float2(0,frac(phase+0.5)*shift);
        float4 c = FireGrade(lerp(tex2D(SpriteSampler,a),tex2D(SpriteSampler,b),abs(phase*2-1)));
        float hot = smoothstep(0.22,0.78,max(c.r,max(c.g,c.b)));
        float breakup = lerp(0.40,1.0,smoothstep(0.18,0.70,noise));
        c *= smoothstep(0.02,0.16,c.a)*lerp(1.0,breakup,height*(1-hot*0.5));
        if (Emission > 0.5) { c.rgb *= hot*0.24; c.a=0; }
        return c*i.Color;
    }
    float4 rock = tex2D(SpriteSampler,uv);
    float heat = smoothstep(0.25,0.80,rock.r-rock.b*0.6);
    // 밝기가 한꺼번에 껐다 켜지지 않도록 균열을 따라 다른 위상의 열이 지나간다.
    float pulse = sin(Age*8+uv.x*17+uv.y*11+Seed);
    rock.rgb *= 1+heat*(0.10+0.10*pulse);
    if (Emission > 0.5)
    {
        // 암석의 어두운 면은 발광시키지 않고 용암 균열만 일렁인다.
        rock.rgb *= heat*(0.24+0.12*pulse); rock.a=0;
    }
    return rock*i.Color;
}
technique Meteor { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL MainPS(); } };

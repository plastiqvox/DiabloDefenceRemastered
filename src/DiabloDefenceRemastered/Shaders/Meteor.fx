// 메테오 전용: 암석 체격은 고정하고 용암 균열·꼬리·충돌 불꽃·잔불에 서로 다른 흐름을 준다.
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
texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state
{
    Texture = <SpriteTexture>;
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
float4 GroundPS(VSOut i)
{
    float2 uv = i.Tex;
    float rise = saturate((0.74-uv.y)/0.50);
    float4 crust = tex2D(SpriteSampler,uv);
    float crustHeat = smoothstep(0.18,0.60,crust.r-crust.b*0.6);
    // 불꽃이 원래 윤곽 밖으로도 움직이게 한다. 차가운 돌 조각의 좌표·알파는 고정한다.
    uv.x += sin(uv.y*14-Age*9+Seed)*0.035*rise;
    uv.y += sin(uv.x*16+Age*11+Seed)*0.018*rise;
    float phase = frac(Age*1.4+Seed);
    float4 fire = lerp(tex2D(SpriteSampler,uv+float2(0,phase*0.23*rise)),
                       tex2D(SpriteSampler,uv+float2(0,frac(phase+0.5)*0.23*rise)),abs(phase*2-1));
    float heat = smoothstep(0.16,0.60,fire.r-fire.b*0.6);
    float flow = Noise(float2(i.Tex.x*12+Seed,i.Tex.y*14+Age*7));
    fire *= heat*rise*lerp(0.55,1.0,smoothstep(0.20,0.65,flow));
    crust *= 1-crustHeat*rise;
    float4 c = fire+crust*(1-fire.a);
    c *= smoothstep(0.02,0.16,c.a);
    if (Emission > 0.5)
    {
        float glow = smoothstep(0.18,0.70,c.r-c.b*0.6);
        c.rgb *= glow*(0.22+0.06*sin(Age*7+i.Tex.x*15+Seed)); c.a=0;
    }
    return c*i.Color;
}
float4 MainPS(VSOut i) : COLOR0
{
    float2 uv = i.Tex;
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
    float noise = Noise(float2(uv.x*9+Seed, uv.y*11+Age*8));
    if (Kind > 0.5)
    {
        float height = saturate((0.85-uv.y)/0.85);
        float amp = Kind < 1.5 ? 0.065 : 0.035;
        if (Kind < 1.5)
        {
            // 꼬리의 큰 불길은 느리게 말리고, 가는 결은 더 빠르게 위로 흐른다.
            uv.x += sin(uv.y*7-Age*7+Seed)*0.045*height;
        }
        else
        {
            // 착탄점은 고정하고 안쪽 불꽃·분진이 바깥과 위로 밀려 나오게 한다.
            float2 outward = uv-float2(0.5,0.88);
            uv -= outward*Age*0.10;
            uv.x += outward.x*sin(length(outward)*14-Age*13+Seed)*0.035;
        }
        uv.x += sin(uv.y*15+Age*12+Seed)*amp*height + (noise-0.5)*amp*height;
        uv.y += sin(uv.x*11+Age*9+Seed)*0.018*height;
        // 두 위상을 교차 합성해 위로 흐르고, 반복할 때 튀지 않게 한다.
        float phase = frac(Age*1.7+Seed);
        float shift = (Kind < 1.5 ? 0.32 : 0.15)*height;
        float2 a = uv+float2(0,phase*shift), b=uv+float2(0,frac(phase+0.5)*shift);
        float4 c = lerp(tex2D(SpriteSampler,a),tex2D(SpriteSampler,b),abs(phase*2-1));
        float hot = smoothstep(0.22,0.78,max(c.r,max(c.g,c.b)));
        float breakup = lerp(0.40,1.0,smoothstep(0.18,0.70,noise));
        c *= smoothstep(0.02,0.16,c.a)*lerp(1.0,breakup,height*(1-hot*0.5));
        if (Kind > 1.5 && Kind < 2.5) c.rgb *= 1-Progress*0.35;
        if (Emission > 0.5) { c.rgb *= hot*(Kind < 1.5 ? 0.24 : 0.20); c.a=0; }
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

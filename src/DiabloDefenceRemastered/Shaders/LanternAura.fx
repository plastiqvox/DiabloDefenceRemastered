// 등불의 두 가닥 화염. 바닥 타원 앞뒤의 높이를 따로 읽어 다리와 등 뒤를 감는다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float2 Camera, ViewSize, Foot;
float Time, Surge, Fuel, Curse, Occlude, Heal;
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
    float2 World : TEXCOORD0;
};
VSOut MainVS(float4 p : POSITION0, float4 color : COLOR0)
{
    VSOut o;
    o.Position = mul(p, MatrixTransform);
    o.Color = color;
    o.World = p.xy;
    return o;
}

float4 MainPS(VSOut i) : COLOR0
{
    float2 p = i.World - Foot;
    float ground = -10000;
    if (Occlude > .5)
    {
        float4 g = tex2Dlod(GroundSampler, float4((i.World - Camera) / ViewSize, 0, 0));
        if (g.a > .5) ground = (g.r * 65280 + g.g * 255) / 16 - 512 + Camera.y - Foot.y;
    }
    float dir = 1 - 2 * Curse;
    float t = Time + min(Time, .9) * .65;
    float radius = (21 + 12 * Surge + 1.2 * sin(t * 2.7)) * (.68 + .32 * Fuel);
    float height = (27 + 51 * Surge) * (.57 + .43 * Fuel);
    float3 tint = i.Color.rgb / max(.48, max(i.Color.r, max(i.Color.g, i.Color.b)));
    // 청색·자색의 밝은 부분이 블룸에서 모두 흰색으로 뜨지 않게 색의 차이를 남긴다.
    tint *= lerp(float3(1,1,1), tint, .49);
    float3 hot = lerp(tint, lerp(float3(1,.85,.53),float3(1,.56,.76),Curse),.36);
    float3 col = 0;
    float shade = 0;

    // 뒤쪽 가닥은 주인공과 앞쪽 벽에 가린다. 가장자리는 난류에 따라 끊어지며 불티로 변한다.
    [unroll] for (int k = 0; k < 2; ++k)
    {
        float side = k == 0 ? -1 : 1;
        float3 n = tex3Dlod(NoiseSampler, float4(p.x * .029, (p.y + dir * t * 27) * .021, side*.23 + t*.27, 0)).rgb;
        float x = p.x / radius + (n.g - .5) * .19;
        float z = side * sqrt(saturate(1 - x*x));
        float at = radius * z * .5;
        float h = (at - p.y) / height;
        float visible = step(ground, at + .75) * (1 - smoothstep(.87,1.06,abs(x)));
        // 축복은 발끝에서 솟고 저주는 위에서 감긴다. 몸 앞의 빛은 얇게 끊어 실루엣을 남긴다.
        visible *= smoothstep(-.08,.20,Time * 2.6 - lerp(h,1-h,Curse));
        if (k == 1) visible *= 1 - .47 * Surge * (1 - smoothstep(.18,.71,abs(x)));
        float taper = smoothstep(-.03,.14,h) * (1 - smoothstep(.45,1.1,h + .27*(n.b-.5)));
        float angle = h * (4.8 + 1.9 * Surge) - dir * t * 3.5 + .92*(n.r-.5);
        float d = abs(x*cos(angle) + z*sin(angle));
        float strand = exp(-d*d*116);
        float veil = exp(-d*d*7.0);
        float breakup = smoothstep(.18,.74,n.b + .21*n.g);
        float edge = 1 - smoothstep(0,.04 + .04*n.g,abs(d - .2));
        float flow = visible * taper * (.22 + .78*breakup);
        float core = flow * (.85*strand + .42*edge);
        float mist = flow * (.32*veil + .16*n.r);
        col += (hot * core + tint * mist) * (.80 + .50*Surge);
        shade += (core*.22 + mist*(.27 + Curse*.88));

        // 다섯 촛대에서 피어나는 불기둥. 발동이 끝나면 가닥 사이의 낮은 빛만 남는다.
        float petal = .5 + .5 * (x * (16*x*x*x*x - 20*x*x + 5));
        float beam = pow(saturate(petal), 6) * (.24 + n.g) * (.18 + .82*Surge);
        float shaft = visible * beam * smoothstep(-.06,.07,h) * (1 - smoothstep(.05,.95,h + .39*(n.r-.5)));
        col += tint * shaft * .66;
    }
    // 점화로 체력을 되찾는 순간에는 진의 양끝에서 가슴으로 빛이 모인다.
    // 축복·저주의 고유색은 잠시 뒤로 물리고, 두 가닥이 맞닿을 때 금빛이 한 번 맺힌다.
    float3 jade = float3(.08,.88,.64);
    float3 gold = float3(1,.68,.24);
    if (Heal > 0)
    {
        float u = (6 - p.y) / 48;
        float head = Time / .46;
        float width = (1 - smoothstep(.22,1,u)) * (21 + 6 * sin(5*u));
        float d = abs(p.x) - width;
        float tail = head - u;
        float thread = smoothstep(-.08,.09,u) * (1 - smoothstep(.88,1.05,u))
                     * smoothstep(-.04,.05,tail) * (1 - smoothstep(.04,.68,tail));
        float glow = exp(-d*d*.085);
        float filament = d - 4*sin(6*u + 2*head);
        float3 arc = jade * (.47*glow + .12*exp(-d*d*.012) + .68*exp(-filament*filament*1.35))
                   + lerp(jade,gold,smoothstep(.32,.94,u)) * 1.36*exp(-d*d*1.62);
        float2 heart = p + float2(0,42);
        float glint = 1 - smoothstep(0,.24,abs(Time - .48));
        float star = exp(-abs(heart.x)*.15 - abs(heart.y)*1.3) + exp(-abs(heart.x)*1.35 - abs(heart.y)*.105);
        float3 pulse = gold * (star * 3.1 + .46*exp(-dot(heart,heart)*.018));
        float front = step(ground, 8);
        col *= 1 - Heal * .62 * (1 - smoothstep(.37,.78,Time));
        col += (arc * thread + pulse * glint) * Heal * front;
    }
    // 재는 축복일 때 위로, 저주일 때 아래로 흩어진다. 치유 중에는 금빛 불티가 위로 풀린다.
    [unroll] for (int j = 0; j < 12; ++j)
    {
        float life = frac(t * (.43 + .11 * (j % 4)) + j*.618);
        float u = lerp(life, 1-life, Curse);
        float theta = j * 2.4 + t * (1.1 + .12 * (j % 3)) + u*.88;
        float2 orbit = float2(cos(theta), sin(theta)*.5) * radius * (.77+.51*u);
        float2 delta = p - orbit + float2(0,u * (height+22));
        float fade = life*(1-life)*4 * step(ground, orbit.y+1);
        float2 q = delta / float2(.83,1.38+2.45*Surge);
        float mote = saturate(1 - dot(q,q));
        col += (hot * mote * 1.8 + tint * .38 * exp(-dot(delta,delta)*.15)) * fade;
        if (Heal > 0)
        {
            float v = saturate((Time - .025 * j) * 1.38);
            float2 drift = float2((j % 2 == 1 ? 1 : -1) * (7 + 5 * (j % 5) + 4*sin(j*3 + v*5)), 5 - v*(58 + 8*(j % 4)));
            float2 s = p - drift;
            float spark = exp(-abs(s.x)*1.9 - abs(s.y)*.38);
            col += (gold * spark * 2.8 + jade * .28 * exp(-dot(s,s)*.1)) * v*(1-v)*4 * Heal * step(ground, 5);
        }
    }
    float mask = smoothstep(.0,.15,Time) * Fuel * (1 - smoothstep(97,107,-p.y));
    return float4(col, saturate(shade)) * mask;
}

technique Aura { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL MainPS(); } };

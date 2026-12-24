// 부패 기생체와 알의 실시간 3D 몸. 자세를 섞고, 물집을 제 박자로 부풀리고, 게임 카메라(30도)로 눌러 스프라이트 칸에 그린다.
// 결과는 다른 유닛 그림처럼 미리 곱한 알파의 sRGB 색이다. 방의 빛은 유닛 그림과 똑같이 나중에 곱해진다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4 Heading;   // 바닥에서 본 앞쪽(xy), 몸이 휜 정도, 모델 단위의 크기(월드 px)
float4 Blend;     // 세 자세의 몫(xyz), 저장한 자리 1 의 길이
float4 Tilt;      // 앞뒤로 구른 각의 사인·코사인, 구르는 축의 높이, 아래로 민 거리(월드 px)
float4 Frame;     // 칸 안의 발 자리(xy)와 칸 크기(zw), 월드 px
float4 Life;      // 맥동 시각, 맥동의 어긋남, 맥동의 세기
float4 Crawl;     // 틈의 입술을 넘어온 거리, 칸 가운데의 자리, 틈에 낀 몸이 눌리는 정도, 아직 걸친 정도(0 이면 다 나옴)
float4 Membrane;  // 그리는 면(앞 1, 뒤 -1), 막의 불투명도, 속에서 비치는 빛

struct VSIn
{
    float4 Color : COLOR0;       // 색의 제곱근, 가려진 정도
    float4 Swell : TEXCOORD0;    // 부푸는 방향×크기, 물집 번호
    float2 Kind : TEXCOORD1;     // 살 0, 뼈 1, 막 2, 핏줄 3, 눈 4, 알 막 5, 알 뿌리 6 / 젖음
    float4 PositionA : POSITION0;
    float4 NormalA : NORMAL0;
    float4 PositionB : POSITION1;
    float4 NormalB : NORMAL1;
    float4 PositionC : POSITION2;
    float4 NormalC : NORMAL2;
};
// 틈에서 기어 나오는 몸. 등뼈가 땅속에서 곧게 올라와 입술에서 둥글게 휘고 바닥에 눕는다.
static const float Lip = .9, Spine = .8;   // 배가 도는 반지름, 등뼈의 높이
void Climb(inout float3 p, inout float3 n)
{
    float s = p.x + Crawl.x, bend = clamp(-s / (Lip + Spine), 0, 1.5708), sn, cs;
    float below = max(-s - (Lip + Spine) * 1.5708, 0), pinch = smoothstep(0, 1, bend / 1.5708);
    sincos(bend, sn, cs);
    float reach = Lip + p.z * lerp(1, Crawl.z, pinch);
    p = float3(max(s, 0) - reach * sn - Crawl.y, p.y * lerp(1, .82, pinch), reach * cs - Lip - below);
    n.xz = float2(n.x * cs - n.z * sn, n.x * sn + n.z * cs);
}

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Color : TEXCOORD0;
    float4 Normal : TEXCOORD1;   // 법선, 바닥에서의 높이
    float4 Surface : TEXCOORD2;  // 재질, 젖음, 부푼 정도, 물집 번호
    float3 Rest : TEXCOORD3;     // 얼룩을 뽑는 몸 위의 자리
};

static const float3 Key = float3(-.50, -.72, .48), Rim = float3(.72, -.62, -.31), Eye = float3(0, 0, 1);

float Hash(float3 p) { p = frac(p * .3183099 + .1); p *= 17; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
float Mottle(float3 x)
{
    float3 c = floor(x), f = frac(x); f = f * f * (3 - 2 * f);
    return lerp(lerp(lerp(Hash(c), Hash(c + float3(1, 0, 0)), f.x), lerp(Hash(c + float3(0, 1, 0)), Hash(c + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(Hash(c + float3(0, 0, 1)), Hash(c + float3(1, 0, 1)), f.x), lerp(Hash(c + float3(0, 1, 1)), Hash(c + float3(1, 1, 1)), f.x), f.y), f.z);
}

VSOut MainVS(VSIn i)
{
    VSOut o;
    float3 p = (i.PositionA.xyz * Blend.x + i.PositionB.xyz * Blend.y + i.PositionC.xyz * Blend.z) * Blend.w;
    float3 n = i.NormalA.xyz * Blend.x + i.NormalB.xyz * Blend.y + i.NormalC.xyz * Blend.z;

    // 물집의 얼룩은 막에, 나머지는 몸에 붙어 다닌다
    o.Rest = i.Kind.x > 1.5 && i.Kind.x < 2.5 ? n * 2.6 + i.Swell.w * 3.7 + 20 : p * float3(5, 6, 6) + 40;

    float beat = Life.x * (3.3 + 2.6 * frac(i.Swell.w * .618)) + i.Swell.w * 2.4 + Life.y;
    float pulse = Life.z * (.8 * sin(beat) + .3 * sin(2 * beat + .7));
    p += i.Swell.xyz * pulse;
    p.y += Heading.z * (p.x * p.x - .7);

    p.z -= Tilt.z;
    p.xz = float2(p.x * Tilt.y - p.z * Tilt.x, p.x * Tilt.x + p.z * Tilt.y);
    n.xz = float2(n.x * Tilt.y - n.z * Tilt.x, n.x * Tilt.x + n.z * Tilt.y);
    p.z += Tilt.z;
    if (Crawl.w > 0) Climb(p, n);

    float2 f = Heading.xy, l = float2(f.y, -f.x);
    float3 g = float3(p.x * f + p.y * l, p.z);
    float3 m = float3(n.x * f + n.y * l, n.z);
    float3 at = float3(g.x, .5 * g.y - .8660254 * g.z, .8660254 * g.y + .5 * g.z) * Heading.w;
    o.Normal = float4(m.x, .5 * m.y - .8660254 * m.z, .8660254 * m.y + .5 * m.z, g.z);
    float2 c = (at.xy + float2(0, Tilt.w) + Frame.xy) / Frame.zw;
    o.Position = float4(c.x * 2 - 1, 1 - c.y * 2, .5 - at.z / 160, 1);
    o.Color = i.Color;
    o.Surface = float4(i.Kind, pulse, i.Swell.w);
    return o;
}

float3 Lamp(float3 n, out float wrap)
{
    float nl = dot(n, Key), up = -.8660254 * n.y + .5 * n.z, back = saturate(dot(n, Rim) + .15);
    wrap = saturate((nl + .30) / 1.30);
    return float3(1.80, 1.42, 1.02) * wrap * wrap + float3(.30, .40, .56) * back * back + lerp(float3(.045, .030, .025), float3(.17, .17, .18), .5 + .5 * up);
}
float3 Tone(float3 c) { return pow(saturate(1 - exp(-1.22 * c)), 1 / 2.2); }

float4 BodyPS(VSOut i) : COLOR0
{
    clip(Crawl.w > 0 ? i.Normal.w : 1);   // 바닥 아래는 돌에 가려 보이지 않는다
    float3 n = normalize(i.Normal.xyz);
    if (n.z < 0) n.z = -n.z * .3;
    float3 base = i.Color.rgb * i.Color.rgb;
    float spot = .62 * Mottle(i.Rest) + .38 * Mottle(i.Rest * 2.7);
    float shade = lerp(.10, 1, saturate(i.Color.a * 1.5));
    float kind = i.Surface.x, wet = i.Surface.y, wrap;
    float3 light = Lamp(n, wrap);
    float nh = saturate(dot(n, normalize(Key + Eye))), nb = saturate(dot(n, normalize(Rim + Eye)));
    float3 col;
    if (kind < .5)        // 살: 빛이 얕게 스며 그늘 가장자리가 붉다
    {
        float bleed = saturate(1 - abs(dot(n, Key)) * 2.6);
        base *= lerp(float3(.30, .22, .13), float3(1.05, .86, .60), smoothstep(.22, .72, spot));
        col = base * (light * shade + float3(.45, .09, .05) * bleed * shade);
        col += (pow(nh, 46) * .50 + pow(nb, 24) * .10) * wet * shade * float3(1, .93, .80);
    }
    else if (kind < 1.5)  // 뼈
        col = base * lerp(float3(.30, .20, .12), 1, smoothstep(.25, .70, spot)) * light * shade * .74 + pow(nh, 30) * .08 * shade;
    else if (kind < 2.5)  // 막: 부풀면 얇아져 밝게 비치고, 가운데에 웅크린 새끼가 어둡게 비친다
    {
        float edge = pow(1 - saturate(n.z), 2.2), thin = .5 + .5 * i.Surface.z;
        float2 q = n.xy - .22 * float2(sin(i.Surface.w * 2.1 + .8 * i.Surface.z), cos(i.Surface.w * 1.3));
        float brood = smoothstep(.62, .20, length(q * float2(1, 1.5)));
        float cloud = smoothstep(.20, .80, spot);
        base = lerp(float3(.135, .030, .008), float3(.50, .195, .024), cloud);
        col = base * light * lerp(.35, 1, shade) * .80 + float3(.52, .165, .012) * lerp(.35, 1, cloud) * (.10 + .55 * thin) * (1 - edge) * (.18 + wrap * wrap) * lerp(.40, 1, shade);
        col *= 1 - .60 * brood;
        col += float3(.16, .022, .010) * edge * .3 + (pow(nh, 110) * 1.1 * (.5 + spot) + pow(nb, 40) * .16) * float3(1, .95, .82);
    }
    else if (kind < 3.5)
        col = float3(.115, .008, .010) * light + pow(nh, 40) * .2;
    else
        col = pow(nh, 26) * .9;
    // 틈에 가까운 데는 그늘지고, 밑에서 식어 가는 붉은 빛이 배에 비친다
    float mouth = Crawl.w * exp(-1.5 * max(i.Normal.w, 0));
    col = col * (1 - .72 * mouth) + base * float3(.95, .10, .06) * mouth * saturate(.45 + .8 * n.y);
    return float4(Tone(col), 1);
}

// 알의 막. 뒤쪽 안벽을 먼저, 앞쪽 바깥벽을 나중에 겹쳐 속에 웅크린 새끼가 비친다.
float4 ShellPS(VSOut i) : COLOR0
{
    float3 n = normalize(i.Normal.xyz);
    bool root = i.Surface.x > 5.5;
    clip(root ? Membrane.x : n.z * Membrane.x);
    bool inner = n.z < 0;
    n *= inner ? -1 : 1;
    float3 base = i.Color.rgb * i.Color.rgb;
    float spot = .62 * Mottle(i.Rest * .8) + .38 * Mottle(i.Rest * 2.3), wrap;
    float shade = lerp(.18, 1, saturate(i.Color.a * 1.4));
    float3 light = Lamp(n, wrap);
    float edge = pow(1 - saturate(n.z), 1.7);
    float nh = saturate(dot(n, normalize(Key + Eye))), nb = saturate(dot(n, normalize(Rim + Eye)));
    float gloss = pow(nh, 90) * 1.0 * (.4 + spot) + pow(nh, 14) * .07 + pow(nb, 36) * .16;
    float3 col = base * lerp(.55, 1.15, smoothstep(.2, .8, spot)) * light * shade;
    if (root) return float4(Tone(col + gloss * .6), 1);
    // 속에서 번지는 빛은 핏줄과 두꺼운 가장자리에 막힌다
    float thick = saturate(edge + 1.5 * (1 - saturate(dot(base, float3(2.2, 2.2, 2.2)))) * .5);
    col += base * float3(2.1, 1.25, .42) * Membrane.z * (1 - .75 * edge) * (.35 + .65 * spot);
    col = inner ? col * .55 : col + gloss * float3(1, .95, .82);
    float a = saturate(Membrane.y * lerp(.62, 1.35, thick) * lerp(.85, 1.1, spot) + (inner ? .15 : gloss));
    return float4(Tone(col) * a, a);
}

technique Body { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL BodyPS(); } }
technique Shell { pass P0 { VertexShader = compile VS_SHADERMODEL MainVS(); PixelShader = compile PS_SHADERMODEL ShellPS(); } }

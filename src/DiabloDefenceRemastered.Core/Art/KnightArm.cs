namespace DiabloDefenceRemastered.Core.Art;

/// <summary>빚은 손의 손가락 자리(<c>tools/GateKnight/arm.py</c>). 손목이 원점이고 손끝이 +x, 엄지가 +y, 손등이 +z 다.</summary>
/// <param name="Joints">손가락마다 뿌리, 두 마디, 끝.</param>
/// <param name="Axes">손가락마다 마디 셋의 틀(길이 쪽, 옆, 손등 쪽).</param>
public sealed record KnightHand(Vector3[] Joints, Vector3[] Axes);

/// <summary>손가락의 모양. 뿌리·가운데·끝마디를 손바닥 쪽으로 굽힌 각과 벌린 각(도), 엄지를 오므린 각.</summary>
public readonly record struct KnightClaw(float Root, float Mid, float Tip, float Spread, float Thumb)
{
    public static KnightClaw Mix(in KnightClaw a, in KnightClaw b, float t) => new(float.Lerp(a.Root, b.Root, t), float.Lerp(a.Mid, b.Mid, t), float.Lerp(a.Tip, b.Tip, t), float.Lerp(a.Spread, b.Spread, t), float.Lerp(a.Thumb, b.Thumb, t));
}

/// <summary>
/// 투구가 떨어진 기사의 목에서 나오는 긴 팔(2026-12-29). 마디 여섯이 이어져 있고 평소에는 끝의 두세 마디만 나와 있다. 멀리 칠 때는 갑옷 속에 남은 팔이 더 풀려 나온다.
/// 손이 머리 노릇을 한다: 기사가 등을 돌려도 손바닥은 상대를 보고, 칼을 휘두르기 직전에 손가락을 벌린다. 손이 갈 곳을 정하면 팔꿈치가 번갈아 꺾이며 따라온다.
/// 땅에 박은 손이 상대의 발밑에서 솟는 것도 같은 모형이다(<see cref="Sprout"/>).
/// </summary>
public sealed class KnightArm(KnightHand rest)
{
    public const int Segments = 6, Elbow = Segments, Palm = Elbow + Segments, Finger = Palm + 1, Link = Finger + 15, Links = 6, Bones = Link + Links;
    /// <summary>팔 마디의 길이와, 어깨 끝에서 손목까지. 모형과 같다.</summary>
    public const float Segment = 3.2f, Wrist = Segment * Segments;
    private const float LinkGap = .40f, LinkFar = 100f;
    private static readonly Vector3 NeckRoot = GateKnightRig.Mark(512, 484, 205), Hook = new(-1f, -.02f, -1.10f);

    private struct Pose
    {
        public Vector3 Root, Up, Side;
        public float Out;                     // 목 밖으로 나온 팔의 길이(손목까지)
        public Quaternion Hand;
        public KnightClaw Claw, Fold;         // 다섯이 함께 쥔 모양과, 따로 굽힌 손가락의 모양
        public Digits Each;                   // 손가락마다 따로 굽힌 정도
        public float Clock, Calm;
        public float Arch;                    // 목의 테두리 위로 솟았다가 꺾여 넘어가는 정도
        public Joint J, L;
    }

    [System.Runtime.CompilerServices.InlineArray(Links + 1)]
    private struct Joint { private Vector3 _e0; }

    [System.Runtime.CompilerServices.InlineArray(5)]
    private struct Digits { private float _e0; }

    private Pose _was, _now;
    private Vector3 _go, _flow;
    private float _gaze, _body;                // 몸 앞에서 잰 손바닥의 방향과 그때 몸의 방향
    private bool _set;

    public bool Shown => _set;
    public void Hide() => _set = false;
    /// <summary>이보다 어깨 쪽은 갑옷 속이라 그리지 않는다(모형의 길이 좌표).</summary>
    public float Cut(float mix) => Wrist - float.Lerp(_was.Out, _now.Out, mix) - .9f;

    /// <summary>한 틱을 푼다.</summary>
    /// <param name="foot">발밑(모형 단위, 월드).</param>
    /// <param name="yaw">몸 전체의 돌림. 공격은 이쪽을 기준으로 닿을 자리를 잡는다.</param>
    /// <param name="watch">상대가 있는 쪽(모형 바닥의 방향). 손바닥이 그쪽을 본다.</param>
    /// <param name="age">투구가 떨어진 뒤 지난 시간(초).</param>
    /// <param name="encore">콤보 끝의 덧치기. 몸은 하던 동작을 마저 하고 손만 따로 친다.</param>
    public void Step(ReadOnlySpan<KnightBone> bones, Vector2 foot, float yaw, Vector2 watch, KnightMove move, float t, float stretch, float age, float clock, float dt, in KnightEncoreCue encore = default)
    {
        ref readonly var chest = ref bones[KnightBones.Chest];
        var up = Vector3.UnitZ;
        var root = bones[KnightBones.Neck].At(NeckRoot);
        var collar = Vector3.Normalize(bones[KnightBones.Neck].Z);
        Vector3 left = Vector3.Normalize(chest.X with { Z = 0f } + new Vector3(1e-5f, 0f, 0f)), ahead = -Vector3.Cross(up, left);
        Vector3 ground = new(foot, 0f), front = new(MathF.Sin(yaw), -MathF.Cos(yaw), 0f), beside = new(MathF.Cos(yaw), MathF.Sin(yaw), 0f);
        bool fresh = !_set;

        // 몸이 돌아도 손바닥은 상대를 놓지 않는다. 등 뒤로 넘어가면 반대쪽으로 돌아 다시 찾는다.
        float body = MathF.Atan2(ahead.X, -ahead.Y), seek = watch == default ? 0f : Math.Clamp(KnightGait.Wrap(MathF.Atan2(watch.X, -watch.Y) - body), -2.5f, 2.5f);
        _gaze = fresh ? seek : Math.Clamp(_gaze - KnightGait.Wrap(body - _body), -2.6f, 2.6f);
        _gaze += (seek - _gaze) * (1f - MathF.Exp(-7f * dt));
        _body = body;
        var look = ahead * MathF.Cos(_gaze) + left * MathF.Sin(_gaze);
        var across = Vector3.Cross(up, look);
        var flow = fresh ? Vector3.Zero : (root - _was.Root) with { Z = 0f } / dt;
        _flow = fresh ? Vector3.Zero : Vector3.Lerp(_flow, flow, 1f - MathF.Exp(-8f * dt));
        float rush = Ease(4f, 19f, _flow.Length());

        // 평소: 목 위로 솟았다가 고개처럼 굽어 상대를 내려다본다. 숨 쉬듯 떠 있고 이따금 갸웃한다. 달리면 몸을 낮춰 앞으로 내민다.
        float sway = MathF.Sin(clock * 1.15f), nod = MathF.Sin(clock * 1.7f + 1f), tilt = .5f * MathF.Sin(clock * .53f) + .5f * MathF.Sin(clock * .91f + 2f);
        float pace = 9f + 7f * rush, length = RestOut, calm = 1f;
        var wrist = root + look * (2.2f + .25f * nod + 2.4f * rush) + up * (4.7f + .30f * sway - 1.5f * rush) + across * (.55f * MathF.Sin(clock * .8f)) + collar * .8f;
        Vector3 reach = Vector3.Normalize(up * .92f + look * (.20f + .12f * nod + .45f * rush) + across * (.38f * tilt)), palm = Vector3.Normalize(look - up * .34f);
        float twitch = MathF.Pow(MathF.Max(0f, MathF.Sin(clock * 2.3f) * MathF.Sin(clock * .7f + 1f)), 3f);
        var claw = new KnightClaw(7f + 5f * sway, 25f + 6f * nod + 20f * twitch, 25f + 14f * twitch, 12f, 6f + 8f * nod);
        // 칼을 휘두르기 직전에 손가락이 확 벌어진다.
        float tense = 0f;
        foreach (ref readonly var blow in GateKnightBody.Blows(move)) tense = MathF.Max(tense, Ease(blow.On - .34f, blow.On - .12f, t) * (1f - Ease(blow.Off, blow.Off + .25f, t)));
        claw = KnightClaw.Mix(claw, new(-6f, 12f, 8f, 18f, -8f), tense);
        var fold = claw;
        Span<float> each = stackalloc float[5];
        each.Clear();
        var bow = left * .82f + up * .30f - ahead * .45f;       // 팔꿈치가 꺾여 나가는 쪽
        float arch = 0f, slack = 0f;
        var splay = Vector3.Zero;                               // 처진 팔의 팔꿈치가 벌어지는 쪽(slack 만큼)

        switch (move)
        {
            case KnightMove.Unhelm:
            {
                // 빈 목 안에서 손끝이 올라와 테두리를 하나씩 움켜쥐고, 버틴 뒤 팔을 끌어낸다. 다 나온 손은 두리번거리다 상대를 찾는다.
                float rise = Ease(.26f, .46f, age), heave = Ease(1.18f, 1.86f, age), found = Ease(1.95f, 2.5f, age), strain = Ease(.92f, 1.12f, age) * (1f - heave);
                length = float.Lerp(float.Lerp(-6f, GripOut, rise) - .3f * strain, RestOut, heave);
                var over = Vector3.Normalize(ahead - collar * Vector3.Dot(ahead, collar));
                var inside = root + collar * length + over * (GripAhead * rise) + left * (.07f * strain * MathF.Sin(age * 61f));
                var high = root + up * 7.6f + left * (1.2f * MathF.Sin(age * 2.2f)) + ahead * .6f;
                var lost = ahead * MathF.Cos(1.5f) + left * MathF.Sin(1.5f);
                wrist = Vector3.Lerp(Vector3.Lerp(inside, high, heave), wrist, found);
                reach = Vector3.Lerp(Vector3.Lerp(collar, Vector3.Normalize(up + left * .25f), heave), reach, found);
                palm = Vector3.Lerp(Vector3.Lerp(over, lost, Ease(.55f, 1f, heave)), palm, found);
                // 맺힌 손이 풀렸다가 상대를 찾은 순간 활짝 벌어진다
                float snap = Ease(2.28f, 2.36f, age) * (1f - Ease(2.6f, 3f, age));
                claw = KnightClaw.Mix(KnightClaw.Mix(new(-2f, 10f, 8f, 9f, 0f), new(24f, 44f, 34f, 4f, 22f), heave), claw, found);
                claw = KnightClaw.Mix(claw, new(-10f, 6f, 4f, 20f, -12f), snap);
                fold = new(GripRoot + 6f * strain, 46f + 8f * strain, 26f, 7f, 58f);
                for (var n = 0; n < 5; n++) each[n] = Ease(0f, .07f, age - GripAt[n]) * (1f - Ease(1.20f, 1.42f, age));
                (pace, calm) = (float.Lerp(34f, 12f, found), found);
                break;
            }
            case KnightMove.Thrust:
            {
                // 몸은 물러서는데 손은 그 자리에 남아 노려본다. 손가락이 오므라지는 순간 찌른다. 손은 때리지 않는다.
                float stare = Ease(.04f, .34f, t) * (1f - Ease(.80f, .92f, t)), fist = Ease(.76f, .86f, t) * (1f - Ease(1.45f, 1.95f, t)), back = MathF.Max(0f, -GateKnightBody.Way(move, t, stretch));
                wrist = Vector3.Lerp(wrist, root + look * (3.2f + back) + up * 1.7f, stare);
                wrist = Vector3.Lerp(wrist, root + ahead * 1.2f + left * 1.4f + up * 3.2f, fist);
                reach = Vector3.Lerp(reach, Vector3.Normalize(up * .75f + look * .55f), stare);
                palm = Vector3.Lerp(palm, Vector3.Normalize(look - up * .10f), stare);
                claw = KnightClaw.Mix(claw, new(-6f, 16f, 12f, 16f, -6f), stare);
                claw = KnightClaw.Mix(claw, new(74f, 82f, 52f, 0f, 46f), fist);
                length = MathF.Max(RestOut, Vector3.Distance(root, wrist) * 1.18f);
                (pace, calm) = (float.Lerp(pace, 26f, MathF.Max(stare, fist)), 1f - MathF.Max(.7f * stare, fist));
                break;
            }
            case KnightMove.Stomp:
            {
                // 구르는 발과 같은 순간에 반대쪽 땅을 손바닥으로 찍어 몸을 받친다.
                const float at = .46f;
                float raise = Ease(.03f, .24f, t), fall = Ease(at - .19f, at - .04f, t), hold = raise * (1f - Ease(.66f, .98f, t));
                var over = root + up * 6.0f + left * 2.4f - ahead * .4f;
                var slap = ground + front * 4.4f + beside * 3.6f + up * .62f;
                wrist = Vector3.Lerp(wrist, Vector3.Lerp(over, slap, fall) + up * (2.4f * MathF.Sin(fall * MathF.PI)), hold);
                reach = Vector3.Lerp(reach, Vector3.Lerp(Vector3.Normalize(up + left * .3f), Vector3.Normalize(front * .8f + beside * .6f), fall), hold);
                palm = Vector3.Lerp(palm, Vector3.Lerp(ahead, -up, fall), hold);
                claw = KnightClaw.Mix(claw, new(-6f, 8f, 6f, 20f, -12f), hold);
                (length, arch) = (float.Lerp(RestOut, Over(root, slap), hold), hold * fall);
                (pace, calm) = (float.Lerp(pace, 44f, hold), 1f - hold);
                break;
            }
            case KnightMove.Flail:
            {
                // 손을 치켜들었다가 치기 직전에 손목을 젖히며 손가락을 활짝 편다. 손이 먼저 닿아 버티는 동안 몸이 그 위로 한 번 더 꺼지고, 그제야 손톱을 세워 바닥을 두 번에 나눠 긁으며 끌려온다.
                const float at = GateKnightBody.FlailAt;
                float raise = Ease(.10f, .62f, t), fall = MathF.Pow(Math.Clamp((t - at + .24f) / .20f, 0f, 1f), 1.5f), cock = Ease(at - .42f, at - .27f, t) * (1f - fall), grab = Ease(at + .13f, at + .25f, t), pull = 1.9f * Ease(at + .17f, at + .36f, t) + 3.4f * Ease(at + .38f, at + .68f, t), back = Ease(1.64f, 2.30f, t), hold = raise * (1f - back);
                var spot = GateKnightBody.PalmAt(stretch);
                var over = root + up * (7.4f + .9f * cock) - ahead * (1.2f + 1.7f * cock) + left * .6f;
                var land = ground + front * (-spot.Y - 2.0f) + beside * spot.X + up * .62f;
                var slap = land - front * pull + up * (.75f * grab);
                wrist = Vector3.Lerp(wrist, Vector3.Lerp(over, slap, fall) + up * (4.4f * MathF.Sin(fall * MathF.PI)), hold);
                reach = Vector3.Lerp(reach, Vector3.Lerp(Vector3.Normalize(up - ahead * (.10f + .85f * cock)), Vector3.Normalize(front - up * (.22f * grab)), fall), hold);
                palm = Vector3.Lerp(palm, Vector3.Lerp(Vector3.Normalize(ahead + up * (.1f + .7f * cock)), -up, fall), hold);
                claw = KnightClaw.Mix(claw, KnightClaw.Mix(KnightClaw.Mix(new(10f, 26f, 20f, 9f, 4f), Splayed, MathF.Max(cock, fall)), new(8f, 52f, 44f, 14f, 18f), grab), hold);
                (length, arch) = (float.Lerp(RestOut, float.Lerp(RestOut + 2.2f, Over(root, land), fall * fall), hold), hold * fall);
                (pace, calm) = (float.Lerp(pace, 50f, Ease(at - .30f, at - .22f, t) * (1f - Ease(1.6f, 1.9f, t))), 1f - hold);
                break;
            }
            case KnightMove.Sweep:
            {
                // 벤 뒤 손을 어깨 바깥으로 높이 빼 활짝 펴 보였다가, 떨어뜨리며 손끝으로 바닥을 긁어 쓴다. 닿는 자리는 GateKnightBody.Lash 다.
                // 낮게 빼 두면 기사가 이쪽을 볼 때 등 뒤에 숨어, 닿기 직전에야 손이 보인다.
                // 높이 든 채로 두면 내려치기로 읽히므로, 떨어뜨리기 전에 손목을 눕혀 팔을 쓸어 갈 높이의 옆으로 뻗는다.
                const float at = GateKnightBody.LashAt, lead = .024f;
                float w = Ease(at - .60f, at - .40f, t) * (1f - Ease(at + .24f, at + .80f, t)), cock = Ease(at - .40f, at - .22f, t), flat = Ease(at - .43f, at - .27f, t), drop = Ease(at - .22f, at - .08f, t), lift = Ease(at + .16f, at + .45f, t);
                var (az, far) = GateKnightBody.Lash(t + lead);
                float q = yaw + az * MathF.PI / 180f, r = MathF.Max(2.4f, far - 3.7f), s = yaw + (88f + 20f * cock) * MathF.PI / 180f;
                Vector3 aside = new(MathF.Sin(s), -MathF.Cos(s), 0f);
                // 옆이나 등을 보일 때는 벤 칼도 같은 쪽으로 뻗어 있다. 손을 칼보다 높고 멀리 들어 사이를 띄우고, 떨어질 때도 칼날을 따라 눕지 않게 위로 돌아 넘는다
                float turned = Ease(-.45f, .35f, front.Y), away = turned * flat, over = 4f * turned * 4f * drop * (1f - drop);
                var held = root + aside * (6.4f + 2.2f * flat + .5f * cock + 1.6f * away) + up * (4.4f - 3.4f * flat + 3.0f * away);
                Vector3 toward = new(MathF.Sin(q), -MathF.Cos(q), 0f), along = Vector3.Cross(toward, up);
                wrist = Vector3.Lerp(wrist, Vector3.Lerp(held, ground + toward * r + up * (2.35f + 2.4f * lift), drop) + up * over, w);
                reach = Vector3.Lerp(reach, Vector3.Lerp(Vector3.Normalize(aside * (.62f + .36f * flat) + up * float.Lerp(.74f, -.10f, flat) - front * (.30f * flat)), Vector3.Normalize(toward - up * .34f - along * .25f), drop), w);
                palm = Vector3.Lerp(palm, Vector3.Lerp(Plain(front, 1.1f), Vector3.Normalize(along - up * 1.2f), drop), w);
                claw = KnightClaw.Mix(claw, KnightClaw.Mix(KnightClaw.Mix(Splayed, new(-2f, 26f, 22f, 17f, -8f), flat), new(10f, 40f, 32f, 13f, 0f), drop), w);
                (length, arch) = (float.Lerp(RestOut, float.Lerp(RestOut + 1.4f + 1.8f * away, Over(root, ground + toward * (GateKnightBody.LashReach - 3.7f) + up * 2.35f), drop), w), w * drop);
                (pace, calm) = (float.Lerp(pace, float.Lerp(30f, 60f, drop), w), 1f - w);
                break;
            }
            case KnightMove.Burrow:
            {
                // 손끝을 창처럼 모아 아래로 겨눴다가 칼 옆의 땅에 손목까지 박아 넣는다. 땅속에서 손이 솟을 때마다 어깨가 내려앉고 팔꿈치가 밖으로 벌어진다.
                // 박힌 손목은 뽑을 때까지 꿈쩍하지 않는다. 손목으로 누르면 손이 땅을 들락날락한다.
                float lift = Ease(.10f, .46f, t), dive = Ease(.70f, .90f, t), hold = lift * (1f - Ease(3.25f, 3.85f, t)), press = 0f;
                for (var k = 0; k < GateKnightBody.Spikes; k++)
                {
                    float s = t - GateKnightBody.Spike(k) + .22f;
                    press = MathF.Max(press, Ease(0f, .16f, s) * (1f - Ease(.22f, .48f, s)));
                }
                var over = root + up * 5.6f + beside * 2.6f + front * .8f;
                var into = ground + front * Planted.Y + beside * Planted.X - up * .30f;
                wrist = Vector3.Lerp(wrist, Vector3.Lerp(over, into, dive), hold);
                reach = Vector3.Lerp(reach, Vector3.Lerp(Vector3.Normalize(front * .45f - up + beside * .15f), Vector3.Normalize(-up + beside * .12f), dive), hold);
                palm = Vector3.Lerp(palm, -beside, hold);
                claw = KnightClaw.Mix(claw, new(4f, 5f, 5f, -7f, 16f), hold);
                // 누르는 동안 나온 길이를 그대로 둬야 팔꿈치가 안팎으로 뒤집히지 않는다. 팔은 칼을 짚은 팔에 가리지 않게 목 위로 넘어간다
                (length, arch) = (float.Lerp(RestOut, float.Lerp(RestOut + 1f, Over(root, into - up * .5f), dive), hold), hold * dive);
                (splay, slack) = (Vector3.Normalize(beside + up * .35f + front * .25f), .62f * press * hold);
                bow = Vector3.Lerp(bow, up * .9f + ahead * .55f + left * .35f, hold);
                (pace, calm) = (float.Lerp(pace, float.Lerp(16f, 46f, dive), hold), 1f - hold);
                break;
            }
            case KnightMove.Die:
            {
                // 맞은 순간 움켜쥐며 움츠러들고, 몸이 무릎 꿇은 뒤에도 손만 상대를 본다. 그러다 손목이 꺾여 떨어지고 새끼손가락부터 힘이 빠진다.
                float clutch = Ease(.02f, .14f, t) * (1f - Ease(.55f, 1.1f, t)), last = Ease(1.0f, 1.6f, t), fall = MathF.Pow(Math.Clamp((t - 2.35f) / .50f, 0f, 1f), 2f), shake = last * (1f - fall);
                wrist += -look * (1.6f * clutch) - up * (1.4f * clutch);
                wrist = Vector3.Lerp(wrist, root + look * (3.0f + .12f * MathF.Sin(t * 23f)) + up * (2.9f + .10f * MathF.Sin(t * 31f)), shake);
                claw = KnightClaw.Mix(claw, new(66f, 74f, 48f, 0f, 40f), clutch);
                claw = KnightClaw.Mix(claw, new(-4f, 20f + 5f * MathF.Sin(t * 19f), 14f, 16f, -6f), shake);
                // 목에서 왼쪽 어깨 바깥으로 넘어가 늘어진다(성문 컷신의 그림과 같다). 곧장 떨어뜨리면 갑옷을 뚫고 겨드랑이에서 난 팔처럼 보이므로 어깨 갑옷보다 넓게 돌아 내려간다
                var down = ground + front * 4.2f + beside * 8.4f + up * .66f;
                wrist = Vector3.Lerp(wrist, down, fall);
                reach = Vector3.Lerp(reach, Vector3.Normalize(front * .75f + beside * .8f), fall);
                palm = Vector3.Lerp(palm, up, fall);
                // 힘이 빠진 손은 새끼손가락 쪽이 더 말리고 검지는 거의 펴져 있다. 다섯이 똑같이 굽으면 끝이 한데 뭉쳐 아직 쥐고 있는 것처럼 보인다
                claw = KnightClaw.Mix(claw, new(-6f, 5f, 6f, 14f, -8f), fall);
                fold = new(20f, 40f, 30f, 12f, 16f);
                for (var n = 0; n < 5; n++) each[n] = (n == 0 ? .6f : .32f * n - .27f) * Ease(0f, .30f, t - 2.30f - .13f * (n == 0 ? 4 : 4 - n));
                (length, arch) = (float.Lerp(float.Lerp(RestOut, Vector3.Distance(root, wrist) * 1.25f, last), Over(root, down), fall), fall);
                (splay, slack) = (Vector3.Normalize(beside * .8f + front * .2f + up * .8f), .75f * fall);
                (pace, calm) = (float.Lerp(pace, 40f, MathF.Max(clutch, fall)), (1f - last) * (1f - clutch));
                break;
            }
        }

        if (encore.Kind == KnightEncore.Slap)
        {
            // 칼이 지나가자마자 손을 목 위로 높이 뽑아 활짝 펴고, 손바닥으로 상대를 겨눈 채 잠깐 멈췄다가 내려친다. 어느 쪽에 있든 그쪽으로 뻗는다.
            // 상대가 옆에 있으면 손이 모로 서서 가늘어지므로, 멈춘 동안에는 넓은 면을 이쪽으로 튼다.
            float s = encore.Since, fall = MathF.Pow(Math.Clamp((s + .20f) / .16f, 0f, 1f), 1.5f), cock = Ease(-.32f, -.20f, s) * (1f - fall), grab = Ease(.05f, .32f, s), hold = Ease(-.52f, -.36f, s) * (1f - Ease(.22f, .60f, s));
            Vector3 spot = new(encore.At, 0f), toward = Vector3.Normalize((spot - ground) with { Z = 0f } + front * 1e-3f);
            var over = root + up * (8.6f + .4f * cock) - toward * (.6f + 1.6f * cock);
            // 닿자마자 손끝을 오므려 바닥을 긁으며 끌려온다. 뻗은 채 멈춰 있지 않는다
            var slap = spot - toward * (1.8f + 3.2f * grab) + up * (.62f + .5f * grab);
            wrist = Vector3.Lerp(wrist, Vector3.Lerp(over, slap, fall) + up * (3.6f * MathF.Sin(fall * MathF.PI)), hold);
            reach = Vector3.Lerp(reach, Vector3.Lerp(Vector3.Normalize(up - toward * (.05f + .6f * cock)), toward, fall), hold);
            palm = Vector3.Lerp(palm, Vector3.Lerp(Plain(Vector3.Normalize(toward + up * (.4f * cock - .15f)), 1.3f), -up, fall), hold);
            claw = KnightClaw.Mix(claw, KnightClaw.Mix(Splayed, new(8f, 48f, 40f, 13f, 16f), grab), hold);
            (length, arch) = (float.Lerp(length, float.Lerp(RestOut + 2f, Over(root, spot - toward * 1.8f), fall * fall), hold), hold * fall);
            (pace, calm) = (float.Lerp(pace, s < -.24f ? 34f : 52f, hold), calm * (1f - hold));
        }
        else if (encore.Kind == KnightEncore.Rake)
        {
            // 낮게 떨어진 칼을 따라 몸을 숙인 사이, 손을 상대의 오른쪽으로 낮게 뺐다가 손톱으로 바닥을 긁으며 상대를 지나 왼쪽 위로 채 올린다. 닿는 자리는 GateKnightBody.Rake 다.
            const float lead = .024f;
            float s = encore.Since, w = Ease(-.52f, -.28f, s) * (1f - Ease(.32f, GateKnightBody.EncoreRest, s)), go = Ease(-.17f, -.05f, s), open = Ease(.11f, .24f, s), limp = Ease(.22f, .44f, s);
            var aimed = encore.At - foot;
            float turn = Math.Clamp(KnightGait.Wrap(MathF.Atan2(aimed.X, -aimed.Y) - yaw) * 180f / MathF.PI, -GateKnightBody.RakeWide, GateKnightBody.RakeWide);
            // 빼 둔 손은 멈추지 않는다. 뒤로 더 당기며 내려앉는 사이 손가락이 갈고리로 오므라들고, 힘이 차면 잘게 떤다
            float load = Ease(-.46f, -.15f, s), quake = Ease(-.34f, -.20f, s) * (1f - go);
            var drawn = GateKnightRig.Toward(turn - 92f - 30f * load, 0f) * (13.2f + .8f * load);
            var tip = Vector3.Lerp(new(drawn.X, drawn.Y, 9.2f - 4.6f * load + .14f * quake * MathF.Sin(s * 97f)), GateKnightBody.Rake(s + lead, turn), go);
            tip = ground + front * -tip.Y + beside * tip.X + up * tip.Z;
            var toward = Vector3.Normalize((tip - ground) with { Z = 0f });
            var along = Vector3.Cross(up, toward);
            // 긁는 동안에는 손목이 앞서고, 손톱은 바닥에 걸려 뒤에 처진다
            float hook = go * (1f - open);
            var aim = Vector3.Normalize(toward - up * float.Lerp(.20f, .62f, go) * (1f - open) + up * (.95f * open) - along * (.20f + .30f * hook));
            var hollow = Vector3.Normalize(along + up * float.Lerp(-.7f, .9f, open) - toward * (.6f * open));
            wrist = Vector3.Lerp(wrist, tip - aim * 3.3f - hollow * (1.1f * hook) - up * (2.6f * limp), w);
            // 채 올린 뒤에는 손목이 처지고 손가락이 풀린다. 높이 편 채 두면 다시 내려칠 것처럼 보인다
            aim = Vector3.Normalize(Vector3.Lerp(aim, toward * .55f - up * .85f, limp));
            reach = Vector3.Lerp(reach, aim, w);
            palm = Vector3.Lerp(palm, Vector3.Lerp(hollow, Vector3.Normalize(-toward - up * .5f), limp), w);
            claw = KnightClaw.Mix(claw, KnightClaw.Mix(KnightClaw.Mix(KnightClaw.Mix(new(-10f, 8f, 6f, 24f, -16f), new(16f, 66f, 54f, 19f, 10f), load), new(20f, 58f, 46f, 16f, 6f), go), new(-8f, 14f, 10f, 20f, -10f), open), w);
            claw = KnightClaw.Mix(claw, new(20f, 34f, 26f, 5f, 16f), limp * w);
            // 처지는 동안 남는 팔은 목 안으로 끌려 들어간다. 다 나온 채로 두면 고리처럼 접힌다
            (length, arch) = (float.Lerp(length, float.Lerp(Over(root, ground + toward * 15.2f + up * 2.4f), MathF.Max(RestOut, Vector3.Distance(root, wrist) * 1.12f), Ease(.18f, .40f, s)), w), w * (1f - .7f * limp));
            // 거두는 팔은 팔꿈치를 화면에서 옆으로 보이는 쪽으로 벌린다. 위로 세운 채 접으면 두 토막이 겹쳐 기둥처럼 보인다
            splay = Vector3.Cross(Eye, wrist - root);
            splay = Vector3.Normalize(splay * (Vector3.Dot(splay, along * .5f + up) < 0f ? -1f : 1f) + up * .1f);
            slack = Ease(.20f, .38f, s) * w;
            (pace, calm) = (float.Lerp(pace, float.Lerp(22f, 54f, go), w), calm * (1f - w));
        }

        // 넘어가 뻗는 팔은 팔꿈치를 위로 세운다. 목에서 곧게 솟아 갑옷과 겹치지 않는다
        bow = Vector3.Lerp(Vector3.Lerp(bow, up, arch), splay, slack);

        _was = _now;
        _now.Root = root;
        _now.Up = collar;
        _now.Clock = clock;
        _now.Calm = calm;
        // 몸이 갑자기 다른 동작으로 넘어가도 나와 있던 팔은 한순간에 사라지지 않는다
        _now.Arch = fresh ? arch : MathF.Max(arch, _was.Arch - 6f * dt);
        _now.Claw = claw;
        _now.Fold = fold;
        for (var n = 0; n < 5; n++) _now.Each[n] = each[n];
        _now.Out = Math.Clamp(fresh ? length : MathF.Max(length, _was.Out - Withdraw * dt), -6f, Wrist);
        var side = Vector3.Normalize(bow);
        reach = Vector3.Normalize(reach + new Vector3(0f, 0f, 1e-4f));
        var spin = KnightBone.Frame(reach, Vector3.Cross(palm, reach) * -1f).Spin;
        if (fresh)
        {
            (_now.Side, _now.Hand, _now.J[Segments], _go) = (side, spin, wrist, Vector3.Zero);
            for (var k = 0; k < Segments; k++) _now.J[k] = root + collar * (_now.Out - (Segments - k) * Segment);
        }
        else
        {
            _now.Side = Vector3.Normalize(Vector3.Lerp(_was.Side, side, 1f - MathF.Exp(-(8f + 8f * slack) * dt)));
            _now.Hand = Quaternion.Slerp(_was.Hand, spin, 1f - MathF.Exp(-pace * 1.25f * dt));
            // 넘치지 않는 용수철
            float e = MathF.Exp(-pace * dt);
            Vector3 d = _was.J[Segments] - wrist, q = (_go + d * pace) * dt;
            _go = (_go - q * pace) * e;
            _now.J[Segments] = wrist + (d + q) * e;
        }
        Bend(dt, fresh);
        Dangle(dt, fresh, .12f);
        if (fresh) _was = _now;
        _set = true;
    }

    /// <summary>땅속에 박은 손이 상대의 발밑에서 솟아 움켜쥔다. 솟는 자리가 원점이다.</summary>
    /// <param name="t">솟은 뒤 지난 시간(초, 솟기 전이면 음수).</param>
    /// <param name="turn">손바닥이 보는 쪽(라디안).</param>
    public void Sprout(float t, float turn, float dt)
    {
        // 솟기 전에 손가락 끝이 돌 틈을 비집고 나와 더듬는다. 어디에서 솟는지 이때 보인다. 활짝 벌려야 상대의 두 다리 바깥으로 손가락이 보인다
        float pry = Ease(-.46f, -.22f, t), up = MathF.Max(pry * (.47f + .03f * MathF.Sin(t * 47f)) * (1f - Ease(.40f, .60f, t)), Ease(-.05f, .06f, t) * (1f - Ease(.40f, .70f, t))), grip = Ease(.07f, .17f, t);
        if (up <= 0f)
        {
            Hide();
            return;
        }
        bool fresh = !_set;
        Vector3 side = new(MathF.Sin(turn), -MathF.Cos(turn), 0f), lean = Vector3.Normalize(Vector3.UnitZ + side * (.16f * MathF.Sin(t * 9f)));
        _was = _now;
        _now.Root = new(0f, 0f, -Wrist);
        (_now.Up, _now.Out, _now.Clock, _now.Calm, _now.Arch) = (Vector3.UnitZ, Wrist, t, 0f, 0f);
        _now.Side = Vector3.Cross(Vector3.UnitZ, side);
        _now.Hand = KnightBone.Frame(lean, Vector3.Cross(side, lean) * -1f).Spin;
        _now.Claw = KnightClaw.Mix(KnightClaw.Mix(new(2f, 20f + 14f * MathF.Sin(t * 31f), 34f, 34f, -26f), new(-6f, 16f, 14f, 20f, -10f), Ease(-.06f, .02f, t)), new(54f, 62f, 44f, 4f, 40f), grip);
        // 약지와 새끼는 솟을 때부터 굽어 있다. 다섯을 모두 펴면 손을 흔들어 인사하는 것처럼 보인다
        _now.Fold = new(50f, 66f, 44f, 6f, 34f);
        float curl = Ease(-.08f, .01f, t);
        for (var n = 0; n < 5; n++) _now.Each[n] = curl * n switch { 0 => .35f, 2 => .16f, 3 => .62f, 4 => .86f, _ => 0f };
        // 팔뚝과 쇠고랑까지 솟아야 목의 손과 같은 것으로 보인다
        var wrist = lean * (10.6f * up - 5.9f - .7f * grip);
        for (var k = 0; k <= Segments; k++) _now.J[k] = wrist - lean * ((Segments - k) * Segment);
        Dangle(dt, fresh, -99f);
        if (fresh) _was = _now;
        _set = true;
    }

    /// <summary>카메라가 있는 쪽. 앞(−y)으로 기울어 내려다본다.</summary>
    private static readonly Vector3 Eye = Vector3.Normalize(new(0f, -.866f, .5f));

    // 모로 선 손바닥을 가까운 쪽의 넓은 면이 화면을 보게 튼다. 등을 보이던 손은 손등 쪽으로 튼다.
    private static Vector3 Plain(Vector3 palm, float much) =>
        Vector3.Normalize(palm + Eye * (much * Math.Clamp((Vector3.Dot(palm, Eye) + .2f) / .12f, -1f, 1f)));

    /// <summary>치기 직전에 활짝 편 손.</summary>
    private static readonly KnightClaw Splayed = new(-14f, 3f, 2f, 25f, -20f);
    /// <summary>손목을 땅에 박아 넣는 자리(몸의 왼쪽, 앞).</summary>
    public static readonly Vector2 Planted = new(6.4f, 5.4f);
    /// <summary>평소 목 밖으로 나온 길이.</summary>
    private const float RestOut = 8.8f;
    /// <summary>나온 팔이 목 안으로 들어가는 가장 빠른 빠르기(1초에).</summary>
    private const float Withdraw = 46f;
    /// <summary>테두리를 움켜쥔 손목이 목 밖으로 나온 길이(안쪽이면 음수)와 앞으로 붙은 만큼, 손가락 뿌리를 굽힌 각.</summary>
    private const float GripOut = -1.0f, GripAhead = .35f, GripRoot = 74f;
    /// <summary>엄지부터 새끼까지, 테두리를 움켜쥐는 때(투구가 떨어진 뒤 초).</summary>
    private static readonly float[] GripAt = [.88f, .48f, .57f, .65f, .75f];

    /// <summary>테두리를 넘겨 뻗을 때 나오는 길이. 첫 팔꿈치가 늘 테두리 바로 위에 오도록 마디 수에 맞춘다.</summary>
    private static float Over(Vector3 root, Vector3 wrist) =>
        Math.Clamp(MathF.Ceiling((Vector3.Distance(root + Vector3.UnitZ * Segment, wrist) * Loose + Segment) / Segment), 3f, Segments) * Segment;

    /// <summary>뻗은 팔이 곧은 거리보다 긴 만큼. 다 뻗어도 관절이 굽어 있다.</summary>
    private const float Loose = 1.10f;

    // 손목과 목 사이의 팔꿈치들을 놓는다. 남는 길이만큼 번갈아 꺾인다.
    private void Bend(float dt, bool fresh)
    {
        ref var p = ref _now;
        Vector3 root = p.Root, wrist = p.J[Segments];
        float deep = Wrist - p.Out;
        int first = Math.Clamp((int)MathF.Floor(deep / Segment) + 1, 1, Segments);
        var hand = KnightBone.From(p.Hand);
        float span = Vector3.Distance(root, wrist), pull = span * .38f, lead = first * Segment - deep;
        // 멀리 뻗을 때는 목의 테두리 위로 먼저 솟았다가 넘어간다. 곧장 가면 테두리와 어깨 갑옷을 뚫고 어깨에서 난 팔처럼 보인다.
        var rise = Vector3.Normalize(p.Up + Vector3.UnitZ * (.9f * p.Arch));
        var lip = root + rise * lead;
        // 마디의 길이를 맞춘다. 끝까지 뻗어도 모자라면 조금 늘어난다.
        float give = MathF.Max(1f, float.Lerp(span / p.Out, (Vector3.Distance(lip, wrist) * Loose + lead) / p.Out, p.Arch));
        Vector3 c1 = root + rise * (pull * (1f + .35f * p.Arch)), c2 = wrist - (hand.X * .5f * (1f - p.Arch) + Vector3.UnitZ * float.Lerp(.15f, -.75f, p.Arch)) * pull;
        float length = p.Out * give, slack = MathF.Sqrt(MathF.Max(0f, length * length - span * span)) / MathF.Max(1f, Segments - first + .6f);
        // 길게 나온 팔은 팔꿈치 하나로 꺾는다. 남는 길이를 마디마다 번갈아 꺾으면 접이식 장난감처럼 보인다.
        float one = MathF.Max(p.Arch, Ease(RestOut + .4f, RestOut + 2.4f, p.Out));
        Joint free = default, over = default;
        if (one > 0f)
        {
            Elbowed(ref free, first, root, lead * give, wrist, p.Side, Segment * give);
            Elbowed(ref over, first + 1, lip, Segment * give, wrist, p.Side, Segment * give);
            over[first] = lip;
        }
        for (var k = 0; k < Segments; k++)
        {
            if (k < first)
            {
                // 아직 갑옷 속이다
                p.J[k] = root - rise * (deep - k * Segment);
                continue;
            }
            float u = (k * Segment - deep) / p.Out;
            var want = KnightLimbs.Bezier(root, c1, c2, wrist, u) + p.Side * ((k % 2 == 1 ? 1f : -1f) * slack * .50f * MathF.Min(1f, lead / 1.2f + (k > first ? 1f : 0f)));
            want = Vector3.Lerp(want, Vector3.Lerp(free[k], over[k], p.Arch), one);
            bool inside = fresh || k < (int)MathF.Floor((Wrist - _was.Out) / Segment) + 1;
            p.J[k] = inside ? want : _was.J[k] + (want - _was.J[k]) * (1f - MathF.Exp(-float.Lerp(26f, 70f, one) * dt));
        }
        for (var round = 0; round < 12; round++)
        {
            for (var k = Segments - 1; k >= first; k--) p.J[k] = Pull(p.J[k + 1], p.J[k], Segment * give);
            for (var k = first; k < Segments; k++) p.J[k] = Pull(k == first ? root : p.J[k - 1], p.J[k], (k == first ? lead : Segment) * give);
            if (first < Segments) p.J[first] = Vector3.Lerp(p.J[first], lip, p.Arch);
        }
        for (var k = first; k < Segments; k++) p.J[k].Z = MathF.Max(p.J[k].Z, .55f);

        static Vector3 Pull(Vector3 from, Vector3 at, float length)
        {
            var d = at - from;
            float l = d.Length();
            return l < 1e-5f ? from + Vector3.UnitZ * length : from + d * (length / l);
        }
    }

    // from 에서 손목까지를 한 평면에서 꺾는다. 가운데의 관절이 거의 다 꺾이고 나머지는 조금씩 휜다. 꺾이는 정도는 두 끝의 거리에 맞춘다.
    private static void Elbowed(ref Joint at, int first, Vector3 from, float lead, Vector3 to, Vector3 bow, float segment)
    {
        int n = Segments - first;           // from 과 손목 사이의 관절
        if (n <= 0) return;
        var chord = to - from;
        float far = MathF.Max(chord.Length(), 1e-3f), whole = lead + n * segment, sum = 0f;
        Span<float> turn = stackalloc float[Segments];
        for (var i = 0; i < n; i++)
        {
            float off = (lead + i * segment - whole * ElbowAt) / (segment * .6f);
            sum += turn[i] = .14f + MathF.Exp(-off * off);
        }
        float low = 0f, high = 2.75f;
        Vector2 end = default;
        for (var round = 0; round < 18; round++)
        {
            float bend = (low + high) * .5f, a = 0f;
            end = new(lead, 0f);
            for (var i = 0; i < n; i++)
            {
                a -= bend * turn[i] / sum;
                end += new Vector2(MathF.Cos(a), MathF.Sin(a)) * segment;
            }
            if (end.Length() > far) low = bend;
            else high = bend;
        }
        var x = chord / far;
        var y = bow - x * Vector3.Dot(bow, x);
        y = y.LengthSquared() < 1e-4f ? Vector3.Normalize(Vector3.Cross(x, Vector3.UnitX)) : Vector3.Normalize(y);
        float tilt = -MathF.Atan2(end.Y, end.X);
        var p = from + (x * MathF.Cos(tilt) + y * MathF.Sin(tilt)) * lead;
        for (var i = 0; i < n; i++)
        {
            at[first + i] = p;
            tilt -= high * turn[i] / sum;
            p += (x * MathF.Cos(tilt) + y * MathF.Sin(tilt)) * segment;
        }
    }

    /// <summary>팔꿈치가 놓이는 곳. 목에서 손목까지의 비율.</summary>
    private const float ElbowAt = .46f;

    // 끊어진 사슬이 쇠고랑에 매달려 흔들린다.
    private void Dangle(float dt, bool fresh, float floor)
    {
        var (_, last) = Arm(_now, Segments - 1);
        ref var p = ref _now;
        p.L[0] = last.At(new Vector3(Wrist, 0f, 0f) + Hook);
        for (var k = 1; k <= Links; k++)
            p.L[k] = fresh ? p.L[k - 1] - Vector3.UnitZ * LinkGap : _was.L[k] + _swing[k] * .965f - Vector3.UnitZ * (55f * dt * dt);
        for (var round = 0; round < 6; round++)
            for (var k = 1; k <= Links; k++)
            {
                var d = p.L[k] - p.L[k - 1];
                float l = MathF.Max(d.Length(), 1e-4f);
                p.L[k] = p.L[k - 1] + d * (LinkGap / l);
                p.L[k].Z = MathF.Max(p.L[k].Z, floor);
            }
        for (var k = 1; k <= Links; k++) _swing[k] = fresh ? Vector3.Zero : p.L[k] - _was.L[k];
    }

    private readonly Vector3[] _swing = new Vector3[Links + 1];

    private static Vector3 Out(int k) => new(k * Segment, 0f, 0f);

    // 마디 하나의 뼈. 관절의 뾰족한 쪽(±y)이 꺾인 바깥을 본다.
    private static (Vector3 X, KnightBone Bone) Arm(in Pose p, int k)
    {
        var d = p.J[k + 1] - p.J[k];
        float l = MathF.Max(d.Length(), 1e-4f);
        var x = d / l;
        var hint = p.Side;
        // 손목 쪽 마디는 손을 따라 비틀린다
        if (k >= Segments - 2)
        {
            var y = KnightBone.From(p.Hand).Y;
            hint = Vector3.Normalize(Vector3.Lerp(hint, y, k == Segments - 1 ? .62f : .22f) + new Vector3(1e-4f, 0f, 0f));
        }
        if (MathF.Abs(Vector3.Dot(hint, x)) > .985f) hint = KnightBone.From(p.Hand).Z;
        var f = KnightBone.Frame(x, hint);
        f = new KnightBone(f.X * (l / Segment), f.Y, f.Z, Vector3.Zero);
        return (x, new(f.X, f.Y, f.Z, p.J[k] - f.Turn(Out(k))));
    }

    /// <summary>두 틱 사이의 뼈를 적는다.</summary>
    public void Show(float mix, Vector3 origin, Span<KnightBone> bones)
    {
        var p = _now;
        p.Side = Vector3.Normalize(Vector3.Lerp(_was.Side, _now.Side, mix));
        p.Hand = Quaternion.Slerp(_was.Hand, _now.Hand, mix);
        p.Claw = KnightClaw.Mix(_was.Claw, _now.Claw, mix);
        p.Fold = KnightClaw.Mix(_was.Fold, _now.Fold, mix);
        for (var n = 0; n < 5; n++) p.Each[n] = float.Lerp(_was.Each[n], _now.Each[n], mix);
        p.Clock = float.Lerp(_was.Clock, _now.Clock, mix);
        p.Calm = float.Lerp(_was.Calm, _now.Calm, mix);
        for (var k = 0; k <= Segments; k++) p.J[k] = Vector3.Lerp(_was.J[k], _now.J[k], mix) - origin;
        for (var k = 0; k <= Links; k++) p.L[k] = Vector3.Lerp(_was.L[k], _now.L[k], mix) - origin;

        for (var k = 0; k < Segments; k++) bones[k] = Arm(p, k).Bone;
        var hand = KnightBone.From(p.Hand);
        bones[Palm] = new(hand.X, hand.Y, hand.Z, p.J[Segments] - hand.Turn(Out(Segments)));
        // 관절은 두 마디의 가운데로 돌아 살이 접히지 않는다.
        for (var k = 1; k <= Segments; k++)
        {
            var a = bones[k - 1];
            var b = k == Segments ? bones[Palm] : bones[k];
            var m = KnightBone.Mix(new(Vector3.Normalize(a.X), a.Y, a.Z, Vector3.Zero), new(Vector3.Normalize(b.X), b.Y, b.Z, Vector3.Zero), .5f);
            bones[Elbow + k - 1] = new(m.X, m.Y, m.Z, p.J[k] - m.Turn(Out(k)));
        }
        for (var n = 0; n < 5; n++)
        {
            // 손가락마다 조금씩 다르게, 새끼부터 차례로 까딱인다.
            float ph = n * .75f, wave = p.Calm * (7f * MathF.Sin(p.Clock * 1.9f - ph) + 4f * MathF.Sin(p.Clock * 3.7f - ph * 1.6f)), uneven = n switch { 1 => -5f, 2 => 0f, 3 => 4f, 4 => 9f, _ => 0f };
            uneven *= 1f + 1.4f * p.Calm;
            var c = KnightClaw.Mix(p.Claw, p.Fold, p.Each[n]);
            Span<float> flex = n == 0 ? [c.Thumb + wave * .5f, c.Mid * .45f + wave * .5f, c.Tip * .8f] : [c.Root + uneven * .5f + wave, c.Mid + uneven + wave * .8f, c.Tip + wave * .5f];
            float spread = n switch { 0 => c.Spread * .8f, 1 => c.Spread, 2 => c.Spread * .25f, 3 => -c.Spread * .55f, _ => -c.Spread * 1.3f };
            var at = bones[Palm];
            for (var j = 0; j < 3; j++)
            {
                Vector3 y = rest.Axes[(n * 3 + j) * 3 + 1], z = rest.Axes[(n * 3 + j) * 3 + 2];
                var turn = Quaternion.CreateFromAxisAngle(y, flex[j] * MathF.PI / 180f);
                if (j == 0) turn = Quaternion.CreateFromAxisAngle(n == 0 ? Vector3.UnitZ : z, spread * MathF.PI / 180f) * turn;
                at = at * KnightBone.About(rest.Joints[n * 4 + j] + Out(Segments), KnightBone.From(turn));
                bones[Finger + n * 3 + j] = at;
            }
        }
        for (var k = 0; k < Links; k++)
        {
            // 고리는 번갈아 직각으로 물린다.
            var d = p.L[k + 1] - p.L[k];
            var f = KnightBone.Frame(d + new Vector3(0f, 0f, 1e-4f), k % 2 == 0 ? p.Side : Vector3.Cross(d, p.Side) + new Vector3(1e-4f, 0f, 0f));
            bones[Link + k] = new(f.X, f.Y, f.Z, (p.L[k] + p.L[k + 1]) * .5f - f.Turn(new(LinkFar + k, 0f, 0f)));
        }
    }

    private static float Ease(float a, float b, float t) => GateKnightBody.Ease(a, b, t);
}

using DiabloAssetImporter.Imaging;
using V = System.Numerics.Vector3;
using static System.MathF;
using static AshSculpt;

// 게임 단위의 한 몸체를 8방향으로 투영한다. +Y는 정면, +Z는 위, 원점은 두 발 사이.
internal sealed class BlackashRig(int direction)
{
    const int Bone = 0xd2b48b, Ivory = 0xe5ceac, Hide = 0x573126, Scab = 0x602321;
    const int Flesh = 0xa96856, Silk = 0x912833, Wine = 0x54131f, Black = 0x221413;
    static readonly V X = V.UnitX, Y = V.UnitY, Z = V.UnitZ;
    readonly AshSculpt mesh = new(direction);
    float phase, stride, lift, draw, summon, fall, settle;
    V hip, chest, head, side, front, up;

    static float Ease(float x)
    {
        float t = Math.Clamp(x, 0, 1);
        return t * t * (3 - 2 * t);
    }

    public RgbaImage Pose(string action, int f, int frames)
    {
        phase = Tau * f / frames;
        bool walking = action == "walk";
        stride = walking ? Sin(phase) : 0;
        lift = walking ? Cos(phase) : 0;
        float aim = action == "attack" ? Ease(f / 5f) * Ease((16 - f) / 5f) : 0;
        draw = aim * Ease((f - 2) / 6f) * Ease(11 - f);
        summon = action == "special" ? Ease(f / 7f) * Ease((16 - f) / 6f) : 0;
        fall = action == "die" ? Ease((f - 1) / 11f) : 0;
        settle = action == "die" ? Ease(f / 15f) : 0;
        float yaw = 1.05f * aim + .19f * stride;
        float lean = fall * 1.52f - .09f * (1 - fall);
        up = new(0, -Sin(lean), Cos(lean));
        V facing = V.Cross(up, X);
        side = Cos(yaw) * X - Sin(yaw) * facing;
        front = V.Cross(up, side);
        hip = new V(1.1f * lift, -3 * fall, 36 - 1.4f * Abs(lift) - 30 * fall);
        chest = hip + up * (19 + .62f * Sin(phase) + 1.7f * summon);
        head = chest + up * (15 + .6f * Cos(phase)) + facing * (3 - 3 * summon);
        Legs();
        Mantle();
        Torso();
        Skull(facing);
        Arms(aim, action == "attack" && f is >= 4 and < 11);
        return mesh.Finish();
    }

    void L(V a, V b, float r, float end, int color) => mesh.Line(a, b, r, end, color);
    void O(V p, float x, float y, float z, int color) => mesh.Oval(p, x, y, z, color);

    void Legs()
    {
        foreach (int sign in new[] { -1, 1 })
        {
            V foot = new(sign * (7 + 3 * fall), -sign * (4 + 10 * stride) + 21 * fall, 2 + 5 * Max(0, sign * lift));
            V knee = (hip + foot) * .5f + new V(sign * 3, 3.4f + 3 * Abs(stride), 6 * Sin(PI * settle));
            L(hip + X * sign * 4, knee, 3.7f, 2.1f, Scab);
            L(hip + X * sign * 4 + Y * 2, knee, 2.3f, 1.7f, Flesh);
            O(knee + Y, 1.9f, 1.6f, 2, Bone);
            L(knee, foot, 1.6f, 1.05f, sign < 0 ? Bone : Flesh);
            L(knee - Y + sign * X, foot + X * sign, .83f, .52f, Bone);
            for (int j = 0; j < 4; j++)
            {
                V mid = V.Lerp(foot, knee, .19f + .092f * j);
                L(mid, mid + Z, 1.67f, 1.8f, j == 3 ? Iron : Hide);
            }
            L(foot, foot + 3 * Y - Z, 1.58f, 1.24f, Hide);
            for (int j = -2; j <= 2; j++)
                L(foot + 2 * Y - Z + .53f * j * X, foot + (5.5f - .3f * Abs(j)) * Y - 1.4f * Z + .8f * j * X, .49f, .34f, Bone);
        }
    }

    void Mantle()
    {
        // 불규칙한 길이의 겹자락. 보폭에 따라 갈라지고 쓰러질 때는 바닥에 흩어진다.
        for (int i = 0; i < 27; i++)
        {
            float a = Tau * i / 27, x = Cos(a), y = Sin(a);
            float len = 14 + 7 * (1 - y) + 5 * Sin(8 * a) + 4 * Cos(5 * a);
            V p = hip + new V(6 * x, 4 * y, 3);
            for (int j = 1; j <= 5; j++)
            {
                float t = j / 5f, flap = Sin(phase + 3 * t + a);
                V q = hip + new V(x * (6 + 7 * t) + 2 * flap * t, y * (4 + 5 * t) - (6 + stride * x * 7) * t, 3 - len * t);
                q = V.Lerp(q, hip + new V(x * (6 + .35f * t * len) + t * flap * 3, y * 5 + t * (len * .76f - 6), 3 - 7 * t + 2 * y), fall);
                q.Z = Max(.7f, q.Z);
                L(p, q, 2.35f - .38f * (j - 1), 2.35f - .4f * j, (i % 4) switch { 0 => Silk, 1 => Wine, 2 => 0x70202b, _ => 0x40161d });
                if (j > 2 && i % 3 != 0)
                    L(p, q + X * flap * 2.7f - Z * (1 - fall), .79f, .16f, i % 2 == 0 ? 0x973d38 : 0x492122);
                p = q;
            }
        }
        for (int i = 0; i < 4; i++)
        {
            V start = chest + side * 8 + up * 4, p = start;
            for (int j = 1; j <= 9; j++)
            {
                float t = j / 9f;
                V q = start + X * (t * (9 + 3 * i) + 2 * Sin(t * 9 + phase)) - Y * (t * (23 - i * 3)) -
                    Z * (t * (20 + i * 4 - 9 * summon) + t * 4 * Sin(t * 7 + phase + i));
                q.Z = Max(1, q.Z);
                L(p, q, 1.65f - t, 1.46f - t * 1.32f, i % 2 == 0 ? Wine : Silk);
                p = q;
            }
        }
    }

    void Torso()
    {
        V C(float x, float y, float z) => chest + side * x + front * y + up * z;
        L(hip, chest, 4.8f, 4.3f, Scab);
        L(C(-2, 0, -9), C(-4, 0, 3), 4.3f, 5.5f, Flesh);
        L(C(-9, 0, 2), C(9, 0, 2), 4, 3.2f, Hide);
        L(C(0, 0, 1), C(0, 0, 14), 3.5f, 2.7f, Flesh);
        L(C(0, 5, 4), C(0, 5, -6), 1.45f, .85f, Bone);
        for (int j = 0; j < 6; j++)
        {
            float z = 3 - j * 2.45f, w = 8.7f - .13f * (j - 2) * (j - 2);
            V a = C(j > 3 ? 2.2f : .6f, 5, z), b = C(3.8f, 5.6f, z - 1.65f), edge = C(w, 1, z);
            V bend = C(6.1f, 4.65f, z - 1.38f + .16f * Sin(4 * j));
            L(a, b, j > 3 ? .24f : .73f, .64f, Bone);
            L(b, bend, .64f, .67f, Bone);
            L(bend, edge, .67f, .74f, Bone);
            L(edge, C(1, -4, z + 1), .86f, .72f, Bone);
            L(C(-6, 4, z), C(-4, 4.6f, z - 1.6f), .6f, .25f, Scab);
        }
        for (int j = 0; j < 9; j++)
        {
            float x = -6 + j * .75f;
            V p = C(x, 5, 1 + Sin(j));
            L(p, C(x - 2, 4, -6 + Cos(j) * 4), .71f, .18f, j % 2 == 0 ? 0x863f35 : 0xbe8270);
        }
        L(C(-8, 3, 5), C(-3, 6, 1), 1.7f, 1.4f, Hide);
        L(C(-3, 6, 1), C(5, 4, -13), 1.35f, 1.1f, Hide);
        L(C(8, 3, 5), C(-2, 6, 1), 2.3f, 1.4f, Silk);
        L(C(-2, 6, 1), C(-7, 4, -9), 1.25f, 1, Silk);
        O(C(-2, 7, 1), 1.85f, 1.6f, 1.85f, Brass);
        O(C(-2, 8, 1), 1, 1, 1, Scab);
        V back = C(-5, -6, 9);
        L(C(3, -5, -15), back, 2.4f, 3.2f, Hide);
        L(back, back + up, 3.5f, 3.45f, Iron);
        for (int j = -2; j <= 2; j++)
        {
            V tip = back + up * (9 + Cos(4 * j)) - side * (3 + j * 1.5f) + front * (j % 2);
            L(back + side * j, tip, .32f, .29f, Bone);
            L(tip - up * 3, tip, .72f, .6f, j % 2 == 0 ? Silk : Iron);
        }
        for (int i = 0; i < 26; i++)
        {
            float a = Tau * i / 26;
            V p = hip + new V(6.6f * Cos(a), 4.9f * Sin(a), 2 + Cos(a));
            L(p, p + Z * 2, 1.1f, 1.2f, Hide);
            if (i % 2 == 0) O(p + Z, .6f, .6f, .6f, Brass);
        }
        O(hip + Y * 6 + Z * 3, 2, 1, 2, Brass);
        O(hip + Y * 7 + Z * 3, 1, .6f, 1, Black);
        for (int i = -1; i <= 1; i++)
        {
            V p = hip + Y * 6 + X * i * 3, q = p + Y * 3 - up * (8 + 3 * i) + X * Sin(phase + i);
            L(p, q, .36f, .35f, Brass);
            O(q, 1.25f, 1, 1.6f, i == 0 ? Bone : Brass);
            L(q, q - up * 3, 1, .24f, Iron);
        }
    }

    void Skull(V face)
    {
        V H(float x, float y, float z) => head + X * x + face * y + up * z;
        for (int j = 0; j < 23; j++)
        {
            float a = -.24f + j * .165f;
            V p = H(5.15f * Cos(a), -5.1f * Sin(a), 2);
            V q = p + X * Cos(a) * (1.2f + .45f * Sin(j * 7)) - up * (7 + Sin(a * 5)) - face * (1 + Sin(j * 4));
            int color = j % 3 == 0 ? 0xb7a08a : j % 2 == 0 ? 0x837269 : 0x584444;
            L(p, q, .95f, .76f, color);
            L(q, q - up * (8 + 5 * Sin(j * 8)) - face * (3 + stride * 2) + X * Sin(j + phase) * 2, .79f, .17f, color);
        }
        O(head, 5.2f, 5, 5.9f, Bone);
        O(H(-2, 2, 0), 3.43f, 3.3f, 5.4f, Flesh);
        O(H(0, 2.6f, -3.4f), 3.8f, 2.7f, 3.3f, Bone);
        for (int k = -1; k <= 1; k += 2)
        {
            O(H(k * 2.4f, 4, -1.6f), 1.95f, 1.32f, 1.45f, k == 1 ? Ivory : Scab);
            O(H(k * 2.23f, 4.68f, .06f), 1.78f, 1.37f, 1.75f, Black);
            L(H(k * .55f, 5.4f, .65f), H(k * 3.8f, 4.4f, 1.96f), .75f, .58f, k == 1 ? Bone : Flesh);
            O(H(k * 2.21f, 5.96f, -.04f), .85f, .49f, .56f, Ember);
            L(H(k * 2.5f, 3.2f, -2), H(k * 2, 4, -5.6f), .9f, .49f, k == 1 ? Bone : Scab);
        }
        L(H(0, 5.24f, -.6f), H(0, 5.2f, -2.3f), .37f, .98f, Black);
        O(H(0, 5.1f, -4), 2.97f, .89f, 1.21f, Black);
        L(H(-4, 3.8f, -1.5f), H(-2.9f, 5, -6), 1.08f, .68f, Flesh);
        L(H(-4, 4, -2), H(-3.8f, 4, -8.4f), .69f, .21f, Scab);
        for (int j = -3; j <= 3; j++)
        {
            L(H(j * .75f, 5.86f, -3.06f), H(j * .75f, 6, -3.85f - .27f * Cos(j * 6)), .4f, .26f, Ivory);
            O(H(j * .66f, 5.75f, -4.96f), .33f, .39f, .57f, Bone);
        }
        for (int j = 0; j < 36; j++)
        {
            float a = Tau * j / 36;
            V p = H(5.2f * Sin(a), 5 * Cos(a), 3.1f - .44f * Cos(5 * a));
            O(p, .89f, .85f, .83f, Iron);
            if (j % 6 != 0) continue;
            V tip = p + up * (j == 0 ? 9 : 6) + new V(Sin(a) * 2, Cos(a) * 2, 0);
            L(p, tip, 1.09f, .17f, Brass);
            O(V.Lerp(p, tip, .63f), .72f, .72f, .78f, Brass);
        }
        O(H(0, 5.6f, 3), 1.1f, .9f, 1.2f, Brass);
        O(H(0, 6.22f, 3), .66f, .55f, .78f, 0xaa1709);
    }

    void Arms(float aim, bool arrow)
    {
        V shoulder = chest - side * 9 + up * 3;
        V grip = V.Lerp(shoulder - X * 12 + Y * (11 + 4 * stride) - Z * (17 - 2 * summon), chest + Y * 26 - X * 2 + Z * 4, aim);
        grip = V.Lerp(grip, new V(-19, -7, 2), fall);
        V elbow = V.Lerp(shoulder, grip, .49f) - X * (2 - aim) - Y * (5 * (1 - aim)) - Z * (3 - aim);
        elbow.Z = Max(2, elbow.Z);
        L(shoulder, elbow, 3, 1.87f, Flesh);
        L(shoulder + front, elbow + front, 2, 1.15f, Scab);
        L(elbow, grip, 2.33f, 1.3f, Hide);
        for (int i = 0; i < 3; i++)
        {
            V p = V.Lerp(shoulder, elbow, .17f * i) + Z * 1.95f;
            O(p, 5.4f - .4f * i, 5 - .45f * i, 2.65f, Iron);
            for (int j = 0; j < 20; j++)
            {
                float a = Tau * j / 20;
                O(p + new V((5 - .4f * i) * Sin(a), (4.6f - .45f * i) * Cos(a), -.78f), .84f, .74f, .59f, Brass);
            }
        }
        for (int i = 0; i < 5; i++)
        {
            V p = V.Lerp(elbow, grip, .22f + .15f * i);
            O(p, 2.46f - .16f * i, 2.46f - .16f * i, 2.46f - .16f * i, i % 2 == 0 ? Iron : Hide);
        }

        V joint = chest + side * 9 + up * 3;
        V hand = joint + X * 10 + Y * (4 - 4 * stride) - Z * 21;
        hand = V.Lerp(hand, joint + X * 12 + Z * 17 + Y * 8, summon);
        hand = V.Lerp(hand, grip - Y * (9 + 13 * draw) + X * (1 + 4 * draw), aim);
        hand = V.Lerp(hand, new V(19, -9, 2), fall);
        V mid = (joint + hand) * .5f + X * (2 + 6 * aim) - Y * (5 + 8 * draw) - Z * (3 + 4 * summon);
        mid.Z = Max(2, mid.Z);
        L(joint, mid, 1.5f, 1.1f, Bone);
        L(joint + front, mid + front, 1.7f, .4f, Scab);
        O(mid, 1.7f, 1.7f, 1.65f, Bone);
        L(mid, hand, .88f, .63f, Ivory);
        L(mid + X * 1.3f, hand + X, .77f, .58f, Bone);
        O(hand, 1.4f, 1.3f, 1.8f, Bone);
        for (int i = -2; i <= 2; i++)
        {
            V p = hand + X * (i * .49f), q = p + X * (i * .42f) + Y * (1 + 2 * aim) + Z * (-2 + 4 * summon);
            L(p, q, .5f, .43f, Bone);
            L(q, q - X * .85f + Z * (3 * summon - 1.45f), .38f, .2f, Ivory);
        }

        V axis = V.Normalize(V.Lerp(Z - X * (.26f + .07f * Sin(phase)), Y, Min(1, fall * 1.8f)));
        grip.Z = Max(grip.Z, 32 * axis.Z + 1);
        V bend = V.Normalize(V.Lerp(-X + Y * .64f, Y, aim));
        V stringMid = arrow ? hand : grip - bend * 9;
        for (int sign = -1; sign <= 1; sign += 2)
        {
            V Point(float z, float x) => grip + axis * (z * sign) + bend * x;
            V p = grip;
            for (int i = 1; i <= 24; i++)
            {
                float t = i / 24f;
                V q = Point(t * 26, 3 * Sin(Tau * t) - t * t * (10 + draw * 3));
                L(p, q, 1.17f - .28f * t, 1.16f - .28f * t, i % 8 < 2 ? Iron : Hide);
                L(p + bend, q + bend, .46f, .43f, i % 8 < 2 ? Brass : Iron);
                p = q;
            }
            V tip = Point(32, -6 - 3 * draw);
            V hook = Point(29, -9 - 3 * draw);
            L(p, hook, 1.12f, .92f, Bone);
            L(hook, tip, .93f, .18f, Ivory);
            L(p, stringMid, .18f, .18f, 0xb08f6c);
        }
        if (arrow)
        {
            V p = hand + Y * 31;
            L(hand, p, .38f, .33f, Bone);
            L(p, p + Y * 4, 1.28f, .18f, Ember);
        }
        O(grip, 1.7f, 1.77f, 2.26f, Flesh);
        for (int i = -1; i <= 1; i++) L(grip + axis * i + Y, grip + axis * i + Y * 1.6f + X, .62f, .52f, Bone);
    }
}

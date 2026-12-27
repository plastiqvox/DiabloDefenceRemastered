using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;
using static DiabloDefenceRemastered.Rendering.AwakeningFilm;

namespace DiabloDefenceRemastered.Rendering;

internal sealed partial class Cinema
{
    private void DrawGate(SpriteBatch batch, RenderTarget2D world, float t)
    {
        var device = batch.GraphicsDevice;
        device.SetRenderTarget(_scene);
        _fx.Parameters["KeyLayer"].SetValue(Layer("ironhand"));
        if (t < Carry) Offering(batch, t);
        else if (t < Match) CarryKey(batch, t);
        else Passage(batch, t);

        device.SetRenderTarget(world);
        _fx.Parameters["Light"].SetValue(Ease(0, .92f, t) * (1 - Ease(GateEnd - 1.72f, GateEnd, t)));
        _fx.Parameters["Blend"].SetValue(1f);
        _fx.Parameters["Previous"].SetValue(_scene);
        Plate(batch, "Print", _scene!);
    }

    private void Offering(SpriteBatch batch, float t)
    {
        float latch = Ease(Unlock, Unlock + .68f, t);
        float open = Math.Clamp((t - Unseal) / (Withdraw - Unseal), 0, 1);
        float releaseBar = Ease(Withdraw, Withdraw + .68f, t);
        float reach = Ease(Reach, Offer, t), take = Ease(Offer + .36f, Take, t);
        float lift = Ease(Take + .25f, Carry - .12f, t), retreat = Ease(Take + .39f, Carry, t);
        // 넘어진 기사와 흉갑 원화에서 같은 자물쇠를 따라간다. 창살이 드러나면 확대를 멈춘다.
        float approach = Ease(1.52f, Unlock + .15f, t), close = Ease(Unseal, Reach, t);
        var camera = new XnaVector3(834 - 74 * approach + 8 * close + 126 * lift,
            627 - 151 * approach + 16 * close - 66 * lift, 1.87f - 1.24f * approach - .298f * close - .063f * lift);
        _fx.Parameters["Body"].SetValue(Layer("fallen"));
        _fx.Parameters["StageTime"].SetValue(new XnaVector4(Ease(4.05f, 4.35f, t), latch, t - Offer, t - Unseal));
        _fx.Parameters["ReleaseBar"].SetValue(releaseBar);
        // 창살을 감싼 손가락은 원화에서 약 9px. 편 손도 같은 굵기를 유지한다.
        var palm = new XnaVector4(627 + 112 * reach, 527 - 35 * reach + 1.4f * MathF.Sin(t * 3),
            .103f, -.22f + .10f * reach);
        var key = new XnaVector4(palm.X + 134 * lift, palm.Y - 80 * lift, .162f, palm.W + .12f * lift);
        palm.X -= 112 * retreat;
        palm.Y += 67 * retreat;
        _fx.Parameters["Camera"].SetValue(camera);
        _fx.Parameters["CageLayer"].SetValue(Layer("cage"));
        _fx.Parameters["PalmLayer"].SetValue(Layer("offering"));
        _fx.Parameters["PalmPose"].SetValue(palm);
        _fx.Parameters["KeyPose"].SetValue(key);
        _fx.Parameters["LockTime"].SetValue(new XnaVector4(open, reach, take, retreat));
        Plate(batch, "Relic", Layer("sentinel"));
    }

    // 보폭마다 시선이 내려갈 때 발이 닿고, 열쇠를 든 손은 반 박자 늦게 따라온다.
    private void CarryKey(SpriteBatch batch, float t)
    {
        float phase = MathF.PI * (t - FirstStep) / Stride;
        float weight = Ease(Carry, FirstStep, t) * (1 - Ease(Match - .58f, Match, t));
        float walk = (t - Carry) / (Match - Carry);
        float distance = .96f - .724f * (.65f * walk + .35f * Ease(0, 1, walk));
        float sway = MathF.Cos(phase) * weight, bounce = MathF.Cos(phase * 2) * weight;
        var camera = new XnaVector3(833 + 13 * sway - 26 * walk, 482 - 47 * walk + 7 * bounce, distance);
        float rest = Ease(Carry, Carry + .86f, t), raise = Ease(Match - .92f, Match, t);
        var key = new XnaVector4(764 + 155 * rest - 260 * raise + 36 * weight * MathF.Sin(phase),
            416 + 211 * rest - 197 * raise + 20 * weight * MathF.Sin(phase * 2),
            .60f, .14f * (rest - raise) + .049f * sway);
        _fx.Parameters["Camera"].SetValue(camera);
        _fx.Parameters["KeyPose"].SetValue(key);
        Plate(batch, "Approach", Layer("gate_path"));
    }

    // 첫 힘에 살짝 열린 문이 되밀린다. 두 번째로 힘을 실으면 관성으로 끝까지 열린다.
    private static float DoorOpening(float t) =>
        .134f * Ease(Swing, Catch, t) - .048f * Ease(Catch, Heave - .4f, t)
        + .914f * Ease(Heave, Heave + 4.32f, t);

    private static XnaVector3 FollowThrough(float t, float travel)
    {
        // 등 뒤에서 오른쪽 어깨 위로 지나간 뒤 다리 한가운데로 돌아온다.
        float track = Ease(Behind, Release, t), center = Ease(Pass - .6f, Pass + 1.05f, t);
        return new XnaVector3(834 + 19 * track + 105 * travel - 124 * center,
            617 - 20 * track - 191 * travel + 30 * center,
            .739f - .072f * track - .382f * travel);
    }

    private void Passage(SpriteBatch batch, float t)
    {
        // 열쇠 끝이 먼저 구멍에 닿는다. 세 번 걸린 뒤에는 이빨을 다시 세워야 열쇠를 빼낼 수 있다.
        float aim = Ease(Match, Match + .49f, t), slide = Ease(Match + .49f, Insert, t);
        float reset = Ease(Pocket - 1.45f, Pocket - .94f, t), pull = Ease(Pocket - .83f, Pocket - .36f, t);
        float clear = Ease(Pocket - .36f, Pocket - .19f, t), lower = Ease(Pocket - .27f, Pocket, t);
        float turn = 0, kick = 0;
        for (int i = 0; i < 3; i++)
        {
            float age = t - (Click + i * Beat);
            turn += Ease(-.5f, 0, age);
            if (age >= 0) kick += MathF.Exp(-age * 13) * MathF.Sin(40 * age);
        }
        // 자루를 밀어 넣은 뒤 정면으로 자른다. 손잡이를 옆에서 본 원화는 돌리지 않는다.
        bool turning = t >= Insert + .12f && t < Pocket - .88f;
        float roll = (turn * .328f + .024f * kick) * (1 - reset);
        // 열쇠와 소매가 아래로 빠진 뒤 정면으로 컷을 바꾼다. 문을 가로로 펴지 않는다.
        bool front = turning || t >= Pocket;
        float wide = Ease(Pocket, Pocket + .48f, t);
        float travel = Ease(Release - .25f, Pass, t), opening = DoorOpening(t);
        var camera = turning ? new XnaVector3(849, 497 + kick, .232f - .006f * turn) : t >= Behind
            ? FollowThrough(t, travel)
            : front ? new XnaVector3(834, 490, .409f + .04f * wide)
            : new XnaVector3(933 - 58 * slide + 44 * pull, 497 + 16 * lower,
                .323f - .086f * slide + .068f * pull);
        _fx.Parameters["Camera"].SetValue(camera);
        _fx.Parameters["KeyPose"].SetValue(new XnaVector4(453 * (slide - pull), 1 - aim + clear, lower, front ? 1f : 0f));
        _fx.Parameters["LockTime"].SetValue(new XnaVector4(roll, kick, t - Swing, opening));
        _fx.Parameters["IslandLayer"].SetValue(Layer("cliff_shrine"));
        Plate(batch, "Passage", Layer("portal"));
        if (turning)
        {
            Plate(batch, "Twist", Layer("twist"), BlendState.AlphaBlend);
            return;
        }
        var device = batch.GraphicsDevice;
        if (t >= Pocket)
        {
            if (t < Behind) PushDoor(device, t);
            else if (t < Pass) DrawHeave(device, t, opening, travel);
            return;
        }
        device.Clear(ClearOptions.DepthBuffer, Color.Black, 1f, 0);
        DrawGrid(device, "KeyShadow");
        DrawGrid(device, "KeyTurn", depth: true);
    }

    private void PushDoor(GraphicsDevice device, float t)
    {
        _fx.Parameters["PushLayer"].SetValue(Layer("push_hands"));
        _fx.Parameters["PushPose"].SetValue(new XnaVector2(Ease(Pocket, BraceLeft, t), Ease(Pocket + .34f, BraceRight, t)));
        DrawGrid(device, "PushShadow");
        DrawGrid(device, "Push");
    }

    private void DrawHeave(GraphicsDevice device, float t, float opening, float travel)
    {
        float first = Ease(Behind, Swing + .54f, t) * (1 - Ease(Catch, Heave - .45f, t));
        float second = Ease(Heave - .34f, Release, t) * (1 - Ease(Release + .16f, Release + 1.43f, t));
        float strain = .76f * first + second;
        float settle = Ease(Release, Release + 1.35f, t);
        float tremor = strain * (MathF.Sin(34 * t) + .6f * MathF.Sin(49 * t));
        // 문 중심에서 오른쪽, 아래, 문 안쪽이 양의 방향이다. 두 발은 바닥에 남는다.
        var shoulder = new XnaVector3(6 * first - 10 * second - 18 * settle + tremor,
            66 + 17 * strain - 9 * settle + tremor, -79 + 74 * strain + 25 * second);
        _fx.Parameters["Body"].SetValue(Layer("heave"));
        _fx.Parameters["Thrust"].SetValue(new XnaVector3(strain, settle, travel));
        _fx.Parameters["Shoulders"].SetValue(shoulder);
        Arm(-1, "LeftWrist", "LeftElbow");
        Arm(1, "RightWrist", "RightElbow");
        // 팔을 내릴 때 손은 팔꿈치와 망토 뒤를 지난다.
        DrawGrid(device, "Forearms");
        DrawGrid(device, "Sleeves");
        DrawGrid(device, "Heave");

        void Arm(int side, string wristName, string elbowName)
        {
            // 손목은 경첩을 따라 돌다가 문에서 떨어진다. 두 관절 사이 거리로 팔꿈치가 굽힐 각도를 구한다.
            float letGo = Ease(Release, Release + (side < 0 ? 1.26f : 1.13f), t);
            float angle = 1.78f * Math.Min(opening, DoorOpening(Release));
            var wrist = new XnaVector3(side * (384 - 279 * MathF.Cos(angle)), 55, 279 * MathF.Sin(angle));
            wrist = XnaVector3.Lerp(wrist, shoulder + new XnaVector3(side * 24, 113, 51), letGo);
            wrist.Y += 19 * MathF.Sin(MathF.PI * letGo);
            var pivot = shoulder + new XnaVector3(side * 55, 0, 0);
            var axis = wrist - pivot;
            float length = axis.Length();
            axis /= length;
            var pole = new XnaVector3(side * (.8f - .68f * letGo), .65f + .35f * letGo, -.55f);
            var bend = XnaVector3.Normalize(pole - axis * XnaVector3.Dot(axis, pole));
            const float upper = 72, lower = 74;
            float along = (length * length + upper * upper - lower * lower) / (2 * length);
            var elbow = pivot + axis * along + bend * MathF.Sqrt(Math.Max(0, upper * upper - along * along));
            _fx.Parameters[wristName].SetValue(wrist);
            _fx.Parameters[elbowName].SetValue(elbow);
        }
    }
}

using System.Numerics;

namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>주인공이 실제로 걸은 거리만 센다. 시뮬레이션이 진행된 틱마다 한 번 호출한다. 3D 몸이 보이면 그 발을 따르고(<see cref="Art.HeroSteps.Falls"/>) 이것은 쓰지 않는다.</summary>
public sealed class Footsteps
{
    // 재생 기준 95 px/s, 걷기는 16장 × 0.058초에, 달리기는 16장 × 0.065초에 두 걸음. 첫 착지는 두 장 뒤.
    private const float Walk = 95f * 8f * .058f, Run = 95f * 8f * .065f;
    private float _remaining = Walk / 4f;
    private int _idleTicks;

    public void Reset()
    {
        _remaining = Walk / 4f;
        _idleTicks = 0;
    }

    public bool Advance(Vector2 movement, bool walking, bool running = false)
    {
        var distance = movement.Length();
        if (distance > Walk / 2f)
        {
            Reset();
            return false;
        }
        if (!walking || distance < 0.001f)
        {
            // 짧은 방향 전환이나 벽에 걸린 틱마다 첫걸음을 다시 내지 않는다.
            if (++_idleTicks == 10) Reset();
            return false;
        }

        _idleTicks = 0;
        _remaining -= distance;
        if (_remaining > 0.01f) return false;   // 월드 좌표를 뺄 때 쌓인 오차로 착지가 한 틱 밀리지 않게
        _remaining += running ? Run : Walk;
        return true;
    }

    // RoomMesh.fx의 WaterFilm과 같은 물 분포. 발바닥보다 좁은 줄눈의 밝기 변화는 제외한다.
    public static bool OnWetStone(float tx, float ty, bool flooded = false)
    {
        var wet = BasinNoise(tx * 0.45f, ty * 0.45f);
        var detail = BasinNoise(tx * 1.79f + ty, ty * 1.79f - tx);
        return wet * 0.88f + (detail - 0.5f) * 0.23f + (flooded ? .195f : 0f) >= 0.58f;
    }

    private static float BasinNoise(float x, float y)
    {
        static float Hash(float a, float b)
        {
            var h = MathF.Sin((a * 1271f + b * 3117f) * 0.1f) * 43758.5453f;
            return h - MathF.Floor(h);
        }
        static float Smooth(float t) => t * t * (3f - 2f * t);

        var a = MathF.Floor(x);
        var b = MathF.Floor(y);
        var u = Smooth(x - a);
        return float.Lerp(float.Lerp(Hash(a, b), Hash(a + 1, b), u),
                          float.Lerp(Hash(a, b + 1), Hash(a + 1, b + 1), u), Smooth(y - b));
    }
}

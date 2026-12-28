"""해골의 도끼 휘두름 3종과 주인공이 맞는 몸통 충격음 3종. 잡음을 깎아 만들고 자체 뼈 소리를 조금 섞는다. Python 표준 라이브러리 사용."""
import math
import random
import struct
import wave
from pathlib import Path

OUT = Path(__file__).resolve().parents[1] / "src/DiabloDefenceRemastered/OwnAssets/sound/effects"
RATE = 44100


def read(name):
    with wave.open(str(OUT / name)) as wav:
        raw = struct.unpack(f"<{wav.getnframes() * wav.getnchannels()}h", wav.readframes(wav.getnframes()))
        return [s / 32768 for s in raw[::wav.getnchannels()]]


def band(x, center, q):
    """가운데 주파수가 움직이는 띠 거르개. q 가 낮아야 휘파람처럼 음이 잡히지 않는다."""
    out, low, mid = [], 0., 0.
    for i, s in enumerate(x):
        g = math.tan(math.pi * center(i / RATE) / RATE)
        a = 1 / (1 + g * (g + 1 / q))
        v3 = s - low
        v1 = a * mid + g * a * v3
        v2 = low + g * v1
        mid, low = 2 * v1 - mid, 2 * v2 - low
        out.append(v1 / q)
    return out


def noise(rng, count):
    return [rng.uniform(-1, 1) for _ in range(count)]


def level(x, peak):
    now = max(max(map(abs, x)), 1e-9)
    return [s * peak / now for s in x]


def write(name, x, peak):
    count = len(x)
    x = [math.tanh(s) * min(1., i / 60) * min(1., (count - 1 - i) / 400) for i, s in enumerate(level(x, 1.1))]
    x = level(x, peak)
    with wave.open(str(OUT / name), "wb") as wav:
        wav.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        wav.writeframes(struct.pack(f"<{count}h", *(round(s * 32767) for s in x)))
    print(name, count)


def swing(seed, top, at, wide, creak):
    """무거운 날이 느리게 밀고 나가는 바람. 가장 빠른 순간에만 밝아지고 그 뒤로 낮게 가라앉는다."""
    rng = random.Random(seed)
    count = int(RATE * .36)
    gust = lambda t: math.exp(-((t - at) / (wide if t < at else wide * 1.5)) ** 2)
    n = noise(rng, count)
    sweep = lambda t: 200 + top * gust(t) ** 1.4
    air = band(band(n, sweep, .8), sweep, .7)   # 두 번 걸러 높은 쪽 쉬익 소리를 걷는다
    body = band(noise(rng, count), lambda t: 120 + 130 * gust(t), .9)
    # 손잡이를 고쳐 쥔 뼈가 휘두르기 직전에 한 번 어긋난다. 처음부터 뼈 소리가 앞서면 방울처럼 들린다.
    bone = band(read(creak)[:int(RATE * .09)], lambda t: 900, .7)
    x = [0.] * count
    air, body, bone = level(air, 1), level(body, 1), level(bone, 1)
    for i in range(count):
        t = i / RATE
        g = gust(t)
        x[i] = air[i] * g ** 1.25 * .85 + body[i] * g * .75
        if 0 <= i - 300 < len(bone): x[i] += bone[i - 300] * .17 * math.exp(-(i - 300) / RATE / .028)
    return x


def body_hit(seed, pitch, slap):
    """가슴을 얻어맞은 낮은 충격과 천이 눌리는 짧은 마찰. 0.09초 안에 끝나 이어 맞아도 뭉치지 않는다."""
    rng = random.Random(seed)
    count = int(RATE * .17)
    cloth = level(band(noise(rng, count), lambda t: slap * math.exp(-t / .05) + 260, .7), 1)
    flesh = level(band(band(noise(rng, count), lambda t: 340, .8), lambda t: 340, .8), 1)
    x, phase = [], 0.
    for i in range(count):
        t = i / RATE
        phase += math.tau * (pitch * (1 + 1.1 * math.exp(-t / .012))) / RATE
        x.append(math.sin(phase) * math.exp(-t / .030) * .55
                 + flesh[i] * math.exp(-t / .034) * 1.25
                 + cloth[i] * math.exp(-t / .018) * .85)
    return x


def main():
    write("bone_axe1.wav", swing(41, 640, .125, .058, "bone_fall.wav"), .62)
    write("bone_axe2.wav", swing(42, 520, .140, .066, "skeleton_gethit2.wav"), .62)
    write("bone_axe3.wav", swing(43, 760, .112, .052, "skeleton_gethit3.wav"), .62)
    write("body_hit1.wav", body_hit(51, 82, 1300), .80)
    write("body_hit2.wav", body_hit(52, 74, 1050), .80)
    write("body_hit3.wav", body_hit(53, 91, 1550), .80)


if __name__ == "__main__":
    main()

"""불타는 해골의 점화음. 자체 화염 충격음을 거꾸로 돌려 숨처럼 빨아들이고, 합성한 불길로 폭발 직전까지 키운다. Python 표준 라이브러리 사용."""
import math
import random
import struct
import wave
from pathlib import Path

OUT = Path(__file__).resolve().parents[1] / "src/DiabloDefenceRemastered/OwnAssets/sound/effects"
RATE = 44100
COUNT = 26460  # 자폭 도화선과 같은 0.6초. 길이가 같아야 effects.json 색인이 맞는다.


def lowpass(x, freq):
    out, y = [], 0.
    for i, s in enumerate(x):
        a = 1 - math.exp(-math.tau * (freq(i / COUNT) if callable(freq) else freq) / RATE)
        y += a * (s - y)
        out.append(y)
    return out


def level(x, rms):
    now = math.sqrt(sum(s * s for s in x) / len(x))
    return [s * rms / now for s in x]


def main():
    rng = random.Random(877)
    with wave.open(str(OUT / "largefireimpact2.wav")) as wav:
        fire = [s / 32768 for s in struct.unpack(f"<{wav.getnframes()}h", wav.readframes(wav.getnframes()))]

    # 폭발이 거꾸로 모여드는 소리. 뒤로 갈수록 커지므로 언제 터질지 귀로 잴 수 있다.
    inhale = level(fire[:COUNT][::-1], .13)
    # 좁았던 바람 구멍이 벌어지듯 밝아지는 불길. 해골이 부딪치는 딱딱한 파열음과 겹치지 않게 날카로운 끝은 두지 않는다.
    noise = [rng.uniform(-1, 1) for _ in range(COUNT)]
    wide = lowpass(noise, lambda t: 420 + 1900 * t * t)
    low = lowpass(wide, lambda t: 130 + 330 * t)
    roar = level([(a - b) * (.16 + .84 * (i / COUNT) ** 1.7) * (1 + .3 * math.sin(math.tau * (13 + 17 * i / COUNT) * i / RATE))
                  for i, (a, b) in enumerate(zip(wide, low))], .115)
    # 첫 순간의 낮은 "훅". 시작을 놓치지 않게 한다.
    catch = lowpass(fire, 520)
    onset = level([catch[i] * math.exp(-i / RATE / .055) if i < RATE * .25 else 0. for i in range(COUNT)], .05)

    mix = [a + b + c for a, b, c in zip(inhale, roar, onset)]
    # 마지막 12밀리초는 비워 바로 이어지는 폭발을 살린다.
    tail = int(RATE * .012)
    mix = [math.tanh(1.15 * s) * min(1., i / 90) * min(1., (COUNT - 1 - i) / tail) for i, s in enumerate(mix)]
    scale = min(.86 / max(map(abs, mix)), .165 / math.sqrt(sum(s * s for s in mix) / COUNT))
    with wave.open(str(OUT / "burning_fuse.wav"), "wb") as wav:
        wav.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        wav.writeframes(struct.pack(f"<{COUNT}h", *(round(s * scale * 32767) for s in mix)))


if __name__ == "__main__":
    main()

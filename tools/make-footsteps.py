"""디아2 발소리에 겹칠 물 튀는 소리만 합성한다. Python 표준 라이브러리 사용."""
import math
import random
import struct
import wave
from pathlib import Path

OUT = Path(__file__).resolve().parents[1] / "src/DiabloDefenceRemastered/OwnAssets/sound"
RATE = 44100


def make_splash(index):
    rng = random.Random(5100 + index)
    pick = rng.uniform
    samples = [0.] * int(RATE * .48)

    def noise(start, low, high, attack, decay, gain):
        # 두 저역 통과 필터의 차이로 대역을 나눠 같은 충격에도 재질별로 다른 잔향을 낸다.
        a, b = (1 - math.exp(-math.tau * f / RATE) for f in (low, high))
        lo = hi = 0.
        first = int(start * RATE)
        for i in range(first, min(len(samples), first + int(7 * decay * RATE))):
            t = (i - first) / RATE
            x = pick(-1, 1)
            lo += a * (x - lo)
            hi += b * (x - hi)
            samples[i] += (hi - lo) * gain * min(1., t / attack) * math.exp(-t / decay)

    def ring(start, freq, sweep, decay, gain):
        first = int(start * RATE)
        for i in range(first, min(len(samples), first + int(7 * decay * RATE))):
            t = (i - first) / RATE
            phase = math.tau * freq * t * (1 + sweep * t / decay)
            samples[i] += math.sin(phase) * gain * min(1., t / .0015) * math.exp(-t / decay)

    # 물이 양옆으로 밀리는 소리, 흩어지는 비말, 늦게 떨어지는 물방울.
    noise(.003, 170, 880, .03, .045, 1.25)
    noise(.012, 730, 3100, .032, .052, .31)
    noise(pick(.067, .095), 2400, 7400, .012, .055, .14)
    for _ in range(55):
        t = .017 + .19 * rng.random() ** 1.7
        noise(t, pick(800, 2300), pick(3200, 8100), .001, pick(.002, .009), pick(.06, .24) * (1 - 3*t))
    for _ in range(52):
        t = .016 + .22 * rng.random() ** 1.6
        ring(t, pick(360, 1700), pick(.07, .2), pick(.003, .008), pick(.07, .22) * (1 - 2.8*t))

    # 짧은 석실 반사음. 마지막은 무음으로 감쇠한다.
    direct = samples.copy()
    for delay, gain in ((.034, .14), (.059, .11), (.092, .08), (.127, .055), (.179, .03)):
        offset = int((delay + pick(-.004, .004)) * RATE)
        for i in range(offset, len(samples)):
            samples[i] += direct[i - offset] * gain
    # 같은 재질 안에서 한 걸음만 튀지 않게 평균 음량을 맞추고 피크를 제한한다.
    rms = math.sqrt(sum(x*x for x in samples) / len(samples))
    scale = min(29500 / max(map(abs, samples)), 2900 / rms)
    pcm = [round(x * scale * min(1., (len(samples) - 1 - i) / 880)) for i, x in enumerate(samples)]
    with wave.open(str(OUT / f"step_water{index}.wav"), "wb") as wav:
        wav.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        wav.writeframes(struct.pack(f"<{len(pcm)}h", *pcm))


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    for variant in range(1, 5):
        make_splash(variant)

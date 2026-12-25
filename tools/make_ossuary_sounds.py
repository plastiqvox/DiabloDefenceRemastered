"""납골당 전투 신호. 자체 제작 음성과 절차적 음원을 44.1 kHz PCM으로 합성한다."""
from array import array
from math import exp, pi, sin, tanh
from pathlib import Path
from random import Random
import wave

RATE = 44100
OUT = Path(__file__).resolve().parents[1] / "src/DiabloDefenceRemastered/OwnAssets/sound"


def make(name, duration):
    rng = Random(name)
    signal = [0.] * int(RATE * duration)

    def layer(start, length, gain, hz, end, noise=0., decay=4., attack=.003):
        offset = int(start * RATE)
        phase = low = 0.
        for i in range(min(int(length * RATE), len(signal) - offset)):
            t = i / RATE
            u = t / length
            freq = end + (hz - end) * (1 - u) ** 3
            phase += 2 * pi * freq / RATE
            low += min(.95, freq * 5 / RATE) * (rng.uniform(-1, 1) - low)
            env = min(1, t / attack, (length - t) * 100) * exp(-decay * u)
            signal[i + offset] += gain * env * ((1 - noise) * sin(phase) + noise * low * 3)

    if name == "knife_draw":
        layer(0, .15, .66, 1800, 5600, 1, 1.6, .076)
        for freq in (1360, 2180, 3395, 5040):
            layer(.092, .39, .19, freq, freq * .96)
    elif name == "wall_crash":
        layer(0, .45, 1, 159, 39)
        layer(.008, .35, 1.3, 2650, 140, 1)
        for _ in range(19):
            f = rng.uniform(440, 3200)
            layer(rng.uniform(.036, .42), .11, .22, f, f * .66, .68)
    elif name == "rally_cry":
        # 자체 원음의 짧은 발성만 두 음역으로 겹치고 금속성 배음을 더한다.
        with wave.open(str(OUT / "bride_hit.wav"), "rb") as sample:
            voice = array("h", sample.readframes(sample.getnframes()))
        peak = max(map(abs, voice))
        for speed, offset, gain in ((.47, 0, 1.35), (.36, 1323, 1.05), (.62, 2180, .27)):
            for i in range(len(signal) - offset):
                t = i / RATE
                x = speed * i * (1.09 - .16 * t) + 9 * sin(243 * t)
                k = int(x)
                value = voice[k] + (voice[k+1] - voice[k]) * (x - k)
                signal[i+offset] += gain * tanh(value * 2.3 / peak) * (.82 + .18 * sin(227 * t))
        layer(.04, .62, .5, 140, 39)
        for freq in (570, 825, 1450):
            layer(.1, .55, .085, freq, freq * .94)
    else:
        belly = name.startswith("belly")
        sharp = not belly
        long = not name.endswith("hit")
        if long:
            layer(0, .23, .5, 630, 3900 if sharp else 1380, 1, 1.3, .085)
        onset = .088 if long else 0
        layer(onset, .41 if long else .21, 1, 210 if sharp else 138, 42)
        layer(onset, .26, .8, 4150 if sharp else 1250, 200, 1)
        for _ in range(45 if long else 10):
            t = rng.random() ** 2
            f = rng.uniform(250, 1300)
            layer(onset + t * (.46 if long else .12), rng.uniform(.026, .098),
                  (.38 - .28 * t), f, f * (.42 if sharp else 2.35), .72 if sharp else .24)

    for i in range(len(signal)):
        for lag, gain in ((2327, .16), (3541, .11), (5159, .08)):
            if i >= lag:
                signal[i] += signal[i - lag] * gain
    peak = max(map(abs, signal))
    samples = array('h', (round(27800 * tanh(1.45 * x / peak) * min(1, (len(signal)-i) / 1700))
                          for i, x in enumerate(signal)))
    with wave.open(str(OUT / (name + ".wav")), "wb") as wav:
        wav.setparams((1, 2, RATE, 0, "NONE", ""))
        wav.writeframes(samples.tobytes())


if __name__ == "__main__":
    for cue, seconds in [("knife_draw", .62), ("wall_crash", .81), ("rally_cry", 1.24),
                         ("belly_rupture", .96), ("tendril_sever", .91),
                         ("belly_hit", .36), ("tendril_hit", .36)]:
        make(cue, seconds)

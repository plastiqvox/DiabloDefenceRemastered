# /// script
# requires-python = ">=3.12"
# dependencies = ["supertonic==1.3.1", "numpy==2.5.5", "scipy==1.18.1", "soundfile==0.14.0"]
# ///
"""모르그의 상점 인사만 합성한다. uv run tools/make-peddler-voice.py
첫 실행 시 Supertonic 3 모델을 받는다. 게임 빌드와 실행에는 저장소의 WAV만 필요하다.
https://huggingface.co/Supertone/supertonic-3
"""

import argparse
from pathlib import Path

import numpy as np
import soundfile as sf
from scipy import signal
from supertonic import TTS

OUT = Path(__file__).resolve().parents[1] / "src/DiabloDefenceRemastered/OwnAssets/sound"
RATE = 22050
LINES = (
    (1346, "Spare a coin? <laugh> Or three?"),
    (1344, "Oh, have a heart... buy two!"),
    (1341, "<laugh> Dead men don't haggle."),
)


def master(samples, source_rate):
    voice = signal.resample_poly(samples.flatten(), RATE * 100, source_rate * 118)
    voice = signal.sosfilt(signal.butter(2, 65, "highpass", fs=RATE, output="sos"), voice)
    peak = np.max(np.abs(voice))
    if not np.isfinite(peak) or peak < 1e-5:
        raise ValueError("음성 합성 결과가 비었습니다.")
    active = np.flatnonzero(np.abs(voice) > peak * 0.006)
    voice = voice[max(0, active[0] - RATE // 25):active[-1] + RATE // 12]

    # 비음을 살리고, 말끝을 슬쩍 치켜올려 흥정하는 느낌을 낸다.
    nasal = signal.iirpeak(1250, 2.2, fs=RATE)
    voice += 0.85 * signal.lfilter(*nasal, voice)
    t = np.arange(len(voice)) / RATE
    tail = np.clip((t - t[-1] + 0.42) / 0.42, 0, 1)
    pitch = 1 + 0.12 * tail + 0.06 * np.sin(8 * t) + 0.015 * np.sin(32 * t)
    pos = np.cumsum(pitch) - pitch[0]
    pos *= (len(voice) - 1) / pos[-1]
    voice = np.interp(pos, np.arange(len(voice)), voice)

    # 웃음과 말소리에 바람 새는 소리를 살짝 섞는다.
    env = np.sqrt(np.maximum(0, signal.sosfilt(signal.butter(2, 42, fs=RATE, output="sos"), voice**2)))
    air = np.random.default_rng(79).standard_normal(len(voice))
    air = signal.sosfilt(signal.butter(2, [1200, 4900], "bandpass", fs=RATE, output="sos"), air)
    voice += air * env * 0.11

    fade = RATE // 100
    voice[:fade] *= np.linspace(0, 1, fade)
    voice[-fade:] *= np.linspace(1, 0, fade)

    # 돌벽에서 한 번씩 돌아오는 짧고 어두운 반사음만 섞는다.
    wet = np.pad(voice, (0, RATE // 8))
    reflection = signal.sosfilt(signal.butter(2, 3400, fs=RATE, output="sos"), voice)
    for ms, gain in ((23, 0.11), (41, 0.074), (67, 0.046), (103, 0.024)):
        start = round(RATE * ms / 1000)
        wet[start:start + len(voice)] += reflection * gain

    # 세 인사의 체감 크기를 맞추고 큰 피크만 부드럽게 누른다.
    wet *= 0.205 / np.sqrt(np.mean(wet ** 2))
    high = np.abs(wet) > 0.58
    wet[high] = np.sign(wet[high]) * (0.58 + 0.29 * np.tanh((np.abs(wet[high]) - 0.58) / 0.29))
    return wet


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, default=OUT)
    args = parser.parse_args()
    tts = TTS(model="supertonic-3", intra_op_num_threads=4)
    style = tts.get_voice_style(voice_name="M5")
    args.out.mkdir(parents=True, exist_ok=True)
    for i, (seed, line) in enumerate(LINES, 1):
        np.random.seed(seed)
        raw, _ = tts.synthesize(line, style, lang="en", speed=0.88, total_steps=12)
        samples = master(raw, tts.sample_rate)
        path = args.out / f"peddler_greet{i}.wav"
        sf.write(path, samples, RATE, subtype="PCM_16")
        print(f"{path.name}  {len(samples) / RATE:.2f}s  {line}")


if __name__ == "__main__":
    main()

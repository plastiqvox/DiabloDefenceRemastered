"""모르그의 상점 인사 세 개를 Kokoro로 합성한다.

python -I tools/make-peddler-voice.py <Kokoro 폴더> [--supertonic-dir <Supertonic 3 폴더>]
아르켄과 같은 onnx-community/Kokoro-82M-v1.0-ONNX의 onnx/model.onnx와
voices/bm_daniel.bin, voices/bm_lewis.bin, hexgrad/Kokoro-82M의 config.json
(lexicon.json으로 저장)을 한 폴더에 둔다. numpy, scipy, soundfile, onnxruntime,
supertonic==1.3.1이 필요하다. Supertonic 3은 숨과 웃음만 만든다. 경로를 생략하면 처음에 모델을 받는다.
게임 빌드와 실행에는 완성된 WAV만 쓴다.
"""
import argparse
import json
from pathlib import Path

import numpy as np
import onnxruntime as ort
import soundfile as sf
from scipy import signal
from supertonic import TTS

OUT = Path(__file__).resolve().parents[1] / "src/DiabloDefenceRemastered/OwnAssets/sound"
RATE = 24000
# 앞뒤를 따로 합성하면 강세가 두 번 시작된다. 대사마다 한 호흡으로 읽힌다.
LINES = (
    ("spˈɛəɹ ə kˈɔɪn, ɔː θɹˈiː?", 109),  # Spare a coin? Or three?
    ("Q, hævə hˈɑːt! bI tˈuː?", 108),  # Oh, have a heart... buy two!
    ("dɛd mˈɛn… dˈQnt hˈæɡəl.", 106),  # Dead men don't haggle.
)


def trim(samples, rate, pitch):
    x = signal.resample_poly(samples.flatten(), RATE * 100, rate * pitch)
    x = signal.sosfilt(signal.butter(2, 65, "highpass", fs=RATE, output="sos"), x)
    peak = np.max(np.abs(x))
    if not np.isfinite(peak) or peak < 1e-5:
        raise ValueError("빈 음성")
    active = np.flatnonzero(np.abs(x) > peak * .006)
    x = x[max(0, active[0] - RATE // 40):active[-1] + RATE // 25]
    fade = np.linspace(0, 1, RATE // 100)
    x[:len(fade)] *= fade
    x[-len(fade):] *= fade[::-1]
    return x / np.std(x)


def gesture(tts, tag, style, seed, pitch):
    np.random.seed(seed)
    raw, _ = tts.synthesize(tag, tts.get_voice_style(voice_name=style), lang="en", speed=.94, total_steps=12)
    return trim(raw, tts.sample_rate, pitch)


def pause(x, at, duration, gain, pitch=100):
    # 지정한 발음과 속도에서 어절 사이의 무음에 맞춘 편집점이다.
    cut = round(at * RATE)
    left, right = x[:cut], x[cut:]
    fade = np.linspace(0, 1, round(.012 * RATE))
    left[-len(fade):] *= fade[::-1]
    right[:len(fade)] *= fade
    return np.r_[left, np.zeros(round(duration * RATE)), signal.resample_poly(right, 100, pitch) * gain]


def perform(i, speech, tts):
    if i == 1:
        # 한 닢을 청한 뒤 슬쩍 웃으며 세 닢으로 올린다.
        take = pause(speech, .90, .32, .85, pitch=107)
        aside = gesture(tts, "<laugh>", "M5", 447, 115) * .39
        start = round(.90 * RATE)
    elif i == 2:
        # 짧게 숨을 들이쉰 뒤 두 번째 말을 작게 덧붙인다.
        take = np.r_[np.zeros(round(.25 * RATE)), pause(speech, .81, .089, .83)]
        aside = gesture(tts, "<breath>", "M2", 431, 113) * .18
        start = 0
    else:
        # 웃음이 잦아들 때 첫 단어를 꺼낸다.
        take = np.r_[np.zeros(round(.455 * RATE)), speech]
        aside = gesture(tts, "<laugh>", "M2", 435, 108) * .61
        start = 0
    take[start:start + len(aside)] += aside
    return take


def master(take):
    # 같은 방에서 말하는 것처럼 숨과 대사를 합친 뒤 짧은 반사음만 더한다.
    reflection = signal.sosfilt(signal.butter(2, 3500, fs=RATE, output="sos"), take)
    echoes = ((19, .068), (33, .043), (52, .027))
    audio = np.pad(take, (0, round(echoes[-1][0] * RATE / 1000)))
    for ms, gain in echoes:
        start = round(ms * RATE / 1000)
        audio[start:start + len(take)] += gain * reflection
    audio *= min(.15 / np.std(audio), .87 / np.max(np.abs(audio)))
    return audio


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("model_dir", type=Path)
    parser.add_argument("--out", type=Path, default=OUT)
    parser.add_argument("--supertonic-dir", type=Path)
    args = parser.parse_args()
    p = args.model_dir
    vocab = json.loads((p / "lexicon.json").read_text(encoding="utf-8"))["vocab"]
    # 음색을 합성 단계에서 섞어 한 사람의 발화로 만든다.
    daniel = np.fromfile(p / "bm_daniel.bin", dtype=np.float32).reshape(-1, 256)
    lewis = np.fromfile(p / "bm_lewis.bin", dtype=np.float32).reshape(-1, 256)
    voice = .72 * daniel + .28 * lewis
    options = ort.SessionOptions()
    options.intra_op_num_threads = 4
    model = ort.InferenceSession(str(p / "model.onnx"), options, providers=["CPUExecutionProvider"])
    args.out.mkdir(parents=True, exist_ok=True)
    tts = TTS(model="supertonic-3", model_dir=args.supertonic_dir,
              auto_download=args.supertonic_dir is None, intra_op_num_threads=4)
    for i, (text, pitch) in enumerate(LINES, 1):
        ids = np.array([[0, *[vocab[c] for c in text], 0]], dtype=np.int64)
        inputs = dict(input_ids=ids, style=voice[[len(text) - 1]], speed=np.array([.99], dtype=np.float32))
        speech = trim(model.run(None, inputs)[0], RATE, pitch)
        audio = master(perform(i, speech, tts))
        if len(audio) > 2 * RATE:
            raise ValueError(f"인사 {i}번이 2초 자막보다 깁니다.")
        path = args.out / f"peddler_greet{i}.wav"
        sf.write(path, audio, RATE, subtype="PCM_16")
        print(f"{path.name}  {len(audio) / RATE:.3f}s")


if __name__ == "__main__":
    main()

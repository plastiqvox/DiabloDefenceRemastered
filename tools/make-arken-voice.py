"""아르켄의 등장과 2페이즈 대사를 합성한다. 게임은 완성한 WAV와 길이 색인만 읽는다.

python -I tools/make-arken-voice.py <모델 폴더>
onnx-community/Kokoro-82M-v1.0-ONNX의 onnx/model.onnx, voices/bm_george.bin과
hexgrad/Kokoro-82M의 config.json(lexicon.json으로 저장)을 한 폴더에 둔다.
필요한 모듈은 numpy, scipy, soundfile, onnxruntime이다.
"""
import argparse
import json
from pathlib import Path

import numpy as np
import onnxruntime as ort
import soundfile as sf
from scipy import signal

OUT = Path(__file__).resolve().parents[1] / "src/DiabloDefenceRemastered/OwnAssets/sound"
RATE = 22050
# 단어 강세, 호흡, 영국식 발음을 고정한다.
LINES = {
    "arken_arrival": "I pɹˈɒmɪst mI pˈiːpəl, ɪtˈɜːnəl lˈIf.",  # I promised my people eternal life.
    "arken_phase": "bɪhˈQld! ðA lˈɪv wɪðˈɪn mˈiː!",  # Behold! They live within me!
}


def master(raw, phase):
    # 목소리의 중심은 유지하고, 자음 아래로 저주가 끓어오르는 거친 울림을 겹친다.
    dry = signal.resample_poly(raw, RATE * 100, 24000 * 84)
    dry = signal.sosfilt(signal.butter(2, 54, "highpass", fs=RATE, output="sos"), dry)
    peak = np.max(np.abs(dry))
    if not np.isfinite(peak) or peak < 1e-5:
        raise ValueError("빈 대사")
    active = np.flatnonzero(np.abs(dry) > peak * .006)
    dry = dry[max(0, active[0] - RATE // 18):active[-1] + RATE // 11]
    dry = np.tanh(dry * 1.7 / peak)
    t = np.arange(len(dry)) / RATE
    low = signal.sosfilt(signal.butter(2, 910, fs=RATE, output="sos"), dry)
    dry += (.32 if phase else .15) * low * np.sin(2 * np.pi * 32 * t + 2 * np.sin(13 * t))
    dry += .32 * signal.lfilter(*signal.iirpeak(2100, 1.35, fs=RATE), dry)

    # 두 번째 대사에는 서로 다른 높이의 잔향이 단어마다 따라붙는다.
    rng = np.random.default_rng(318)
    mix = dry.copy()
    if phase:
        for delay, cents, gain in [(45, -350, .32), (83, 235, .18), (108, -590, .15)]:
            # 짧은 구간을 겹쳐 음절 길이를 보존한다.
            n = round(.085 * RATE)
            win = np.hanning(n)
            offset = round(delay * RATE / 1000)
            src = np.arange(len(dry))
            for i in range(0, len(dry) - n - offset, n // 2):
                idx = i + n / 2 + (np.arange(n) - n / 2) * 2 ** (cents / 1200)
                mix[i + offset:i + offset + n] += gain * win * np.interp(idx, src, dry)

    # 묘실 벽의 초기 반사음과 고역이 빨리 잦아드는 잔향.
    time = np.arange(round(.75 * RATE)) / RATE
    ir = rng.standard_normal(len(time)) * np.exp(-time * 6.8)
    ir[time < .046] = 0
    ir = signal.sosfilt(signal.butter(2, 3600, fs=RATE, output="sos"), ir)
    ir *= (.24 if phase else .19) / np.linalg.norm(ir)
    for ms, gain in [(26, .14), (52, .11), (87, .08), (132, .06)]:
        ir[round(RATE * ms / 1000)] += gain
    ir[0] = 1
    wet = signal.fftconvolve(mix, ir)[:len(mix) + round(.55 * RATE)]
    wet *= .20 / np.sqrt(np.mean(wet[:len(mix)] ** 2))
    wet = .92 * np.tanh(wet / .92)
    wet[:220] *= np.linspace(0, 1, 220)
    wet[-2205:] *= np.linspace(1, 0, 2205)
    return wet


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("model_dir", type=Path)
    parser.add_argument("--out", type=Path, default=OUT)
    args = parser.parse_args()
    p = args.model_dir
    vocab = json.loads((p / "lexicon.json").read_text(encoding="utf-8"))["vocab"]
    style = np.fromfile(p / "bm_george.bin", dtype=np.float32).reshape(-1, 256)
    options = ort.SessionOptions()
    options.intra_op_num_threads = 4
    model = ort.InferenceSession(str(p / "model.onnx"), options, providers=["CPUExecutionProvider"])
    args.out.mkdir(exist_ok=True, parents=True)
    files = []
    for name, line in LINES.items():
        ids = np.array([[0, *[vocab[c] for c in line], 0]], dtype=np.int64)
        params = dict(input_ids=ids, style=style[[len(line) - 1]], speed=np.array([.96], dtype=np.float32))
        samples = master(model.run(None, params)[0].flatten(), name == "arken_phase")
        sf.write(args.out / f"{name}.wav", samples, RATE, subtype="PCM_16")
        files.append(dict(path=f"own/sound/{name}.wav", samples=len(samples), rate=RATE, channels=1))
        print(f"{name} {len(samples) / RATE:.2f}s")
    index = json.dumps(dict(format=1, files=files), indent=2)
    (args.out / "arken.json").write_text(index + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()

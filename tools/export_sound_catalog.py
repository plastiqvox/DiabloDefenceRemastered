"""게임의 현행 사운드 표와 듣기 페이지를 뽑는다. Python 3.10 이상, 표준 라이브러리만 사용."""
import csv
import hashlib
import json
import os
import re
from collections import defaultdict
from html import escape
from pathlib import Path
from urllib.parse import quote

ROOT = Path(__file__).resolve().parents[1]
GAME = ROOT / "src/DiabloDefenceRemastered"
OUTPUT = ROOT.parent / "art-previews/DiabloDefenceRemastered/sound-catalog"
ELEVEN = "ElevenLabs"
ORIGINAL = "원작"
OTHER = "기타 제작"
UNKNOWN = "출처 미확인"


def read_config(name):
    text = (GAME / "Data/audio" / name).read_text(encoding="utf-8-sig")
    # 문자열 안의 //는 주석이 아니다.
    text = re.sub(r'("(?:[^"\\]|\\.)*")|//[^\n]*', r'\1', text)
    return json.loads(re.sub(r',\s*(?=[}\]])', '', text))


def collect_uses(bindings, uses, prefix=""):
    for key, value in bindings.items():
        path = f"{prefix}.{key}" if prefix else key
        if isinstance(value, dict):
            collect_uses(value, uses, path)
        elif isinstance(value, str):
            uses[value].append(path)


def identify(file, source):
    if not file.is_file():
        return UNKNOWN, "파일 없음"
    if not source:
        return UNKNOWN, "출처 미등록"
    if hashlib.sha256(file.read_bytes()).hexdigest() != source["sha256"]:
        return UNKNOWN, "등록된 파일과 다름"
    return source["provider"], source["model"]


def export():
    table = json.loads((ROOT / "docs/audio-sources.json").read_text(encoding="utf-8-sig"))
    effects = json.loads((ROOT / "docs/elevenlabs-sfx.json").read_text(encoding="utf-8-sig"))
    sources = table["sources"]
    for item in effects["files"]:
        if item.get("generation_id"):
            sources[item["path"]] = dict(item, provider=ELEVEN, model=effects["model"])

    uses = defaultdict(list)
    collect_uses(read_config("bindings.json")["sound_bindings"], uses)
    config = read_config("sounds.json")
    # 같은 파일을 여러 ID가 공유해도 한 행에 표시한다.
    ids = defaultdict(list)
    for sound in config["sounds"]:
        for path in sound["files"]:
            ids[path].append(sound["id"])
    for track in config["music"]:
        ids[track["file"]].append(track["id"])

    OUTPUT.mkdir(parents=True, exist_ok=True)
    rows, categories = [], set()
    with (OUTPUT / "sounds.csv").open("w", newline="", encoding="utf-8-sig") as stream:
        writer = csv.writer(stream)
        writer.writerow(["이름", "분류", "ElevenLabs 사용", "제작 방식", "사운드 ID", "현재 경로", "연결표 기준 사용처"])
        for path, keys in ids.items():
            category, name = table["labels"].get(path, ("기타", Path(path).stem))
            categories.add(category)
            file = (GAME / "OwnAssets" / path[4:] if path.startswith("own/")
                    else GAME / "Assets" / path)
            if not file.is_file() and path.startswith("d2/"):
                file = GAME / "bin/Release/net9.0/Assets" / path
            provider, model = identify(file, sources.get(path))
            status = {ELEVEN: "예", "OpenAI": "아니요", ORIGINAL: "아니요", OTHER: "아니요", UNKNOWN: "미확인"}[provider]
            references = " / ".join(use for key in keys for use in uses[key])
            writer.writerow([name, category, status, model, " / ".join(keys), path, references])
            url = quote(Path(os.path.relpath(file, OUTPUT)).as_posix())
            disabled = "" if file.is_file() else " disabled"
            rows.append(
                f'<li data-provider="{escape(provider)}" data-category="{escape(category)}">'
                f'<button data-src="{url}" aria-label="{escape(name)} 듣기"{disabled}>▶</button>'
                f'<div><b>{escape(name)}</b><small>{escape(category)} · {escape(Path(path).name)}</small>'
                f'<small>{escape(" / ".join(keys))}</small></div>'
                f'<div class="source">{escape(provider)}<small>{escape(model)}</small></div></li>'
            )

    proposals = json.loads((ROOT / "docs/audio-proposals.json").read_text(encoding="utf-8-sig"))
    with (OUTPUT / "elevenlabs-todo.csv").open("w", newline="", encoding="utf-8-sig") as stream:
        writer = csv.writer(stream)
        writer.writerow(["제안 ID", "분류", "장면", "재생 시점", "소리 연출", "우선순위"])
        for item in proposals:
            writer.writerow([item[key] for key in ("id", "category", "name", "trigger", "design", "priority")])
            categories.add(item["category"])
            p = {key: escape(value) for key, value in item.items()}
            rows.append(
                f'<li data-idea data-category="{p["category"]}">'
                f'<div><b>{p["name"]}</b><small>{p["trigger"]}</small>{p["design"]}</div>'
                f'<div class="source">우선순위 {p["priority"]}<small>{p["category"]} · {p["id"]}</small></div></li>'
            )

    options = "".join(f"<option>{escape(cat)}</option>" for cat in sorted(categories))
    template = Path(__file__).with_name("sound_catalog.html").read_text(encoding="utf-8")
    page = template.replace("<!--categories-->", options).replace("<!--rows-->", "\n".join(rows))
    (OUTPUT / "index.html").write_text(page, encoding="utf-8")
    print(OUTPUT / "index.html")


if __name__ == "__main__":
    export()

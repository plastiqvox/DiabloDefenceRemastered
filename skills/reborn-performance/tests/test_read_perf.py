"""read_perf.py 시험. 게임 로그 형식을 그대로 본뜬 줄로 확인한다.

python -X utf8 skills/reborn-performance/tests/test_read_perf.py
"""
import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

SCRIPT = Path(__file__).resolve().parents[1] / "scripts/read_perf.py"

HEADER = 'seed=42 config=Release commit=7968e46abcde data=cbd42732470e7e93 hero=sorcerer start=stage_cathedral room=1:9 args="--room 1:9 --cheat \\"gold=5; next\\""'
HITCH = ("PERF_HITCH act=1 room=4 map=cathedral_room_a at=6.915 frame_ms=47.2 update_ms=11.7 draw_ms=21.2 prev_present_ms=0.0 "
         "alloc_b=840088 gc=0/0/0 pause_ms=0.0 texture_ms=3.0 slowest_texture=own/ui/boss bar.png slowest_ms=3.0 play_save_ms=0.0 "
         "enemies=8 shots=0 lights=16 draws=420 gpu_ms=30.2")
ROOM = "PERF_ROOM act=1 room=4 map=cathedral_room_a s=77 fps=60 low=47 worst_ms=47 hitches=3 cpu=3 gpu_ms=11.8 gpu=71 vram_mb=7962/12288"

CROSS = "PERF_CROSS from=stage_shrine to=cathedral_room_a load=screen load_ms=1204 frames=171 worst_ms=96.4 worst_at=0.31 hitches=3 after_s=2.0"


class ReadPerfTests(unittest.TestCase):
    def run_tool(self, *logs, options=()):
        with tempfile.TemporaryDirectory() as folder:
            paths = [Path(folder) / f"run{n}.log" for n in range(len(logs))]
            for path, lines in zip(paths, logs):
                path.write_text("\n".join(lines) + "\n", encoding="utf-8")
            return subprocess.run([sys.executable, "-I", "-X", "utf8", str(SCRIPT), *options, *map(str, paths)],
                                  capture_output=True, text=True, encoding="utf-8")

    def read(self, *lines, top=5):
        done = self.run_tool(lines, options=("--top", str(top)))
        return json.loads(done.stdout)[0], done.returncode

    def test_run_conditions(self):
        report, _ = self.read(HEADER, 'GRAPHICS backbuffer=2560x1440 vsync=1 gpu="NVIDIA GeForce"', "GPU timer=off vram=off",
                              "WINDOW size=1280x720 fullscreen=0 vsync=0 fps_limit=60", ROOM)
        self.assertEqual(("Release", 42, "1:9"), tuple(report["run"][key] for key in ("config", "seed", "room")))
        self.assertEqual('--room 1:9 --cheat "gold=5; next"', report["run"]["args"])
        self.assertNotIn("gold", report["run"])
        self.assertEqual(["GRAPHICS", "GPU", "WINDOW"], [row["setting"] for row in report["settings"]])

    def test_log_without_header_or_arguments(self):
        self.assertIsNone(self.read(ROOM)[0]["run"])
        self.assertEqual("", self.read('seed=1 config=Debug args=""', ROOM)[0]["run"]["args"])

    def test_loading_is_listed_apart_from_room_hitches(self):
        report, _ = self.read(HEADER, "ASSETS manifest=ok format=3", "ASSETS stage=stage_shrine textures=270 vram_mb=2014.9 load_ms=1331",
                              "ROOM3D map=isle parts=32 load_ms=1895 tris=3347010 vista= textures=26",
                              "PERF_ROOM act=1 room=1 map=isle s=8 fps=60 low=53 worst_ms=26 hitches=0 cpu=3 gpu_ms=13.8 gpu=83 vram_mb=5674/12288")
        self.assertEqual([("ASSETS", "stage_shrine", 1331), ("ROOM3D", "isle", 1895)],
                         [(row["kind"], row["name"], row["load_ms"]) for row in report["loads"]])
        self.assertEqual(0, report["reported_room_hitches"])

    def test_time_outside_the_measured_parts(self):
        report, code = self.read(HEADER, HITCH, ROOM)
        sample = report["slowest_samples"][0]
        self.assertEqual((14.3, 30.2, "own/ui/boss bar.png"), (sample["other_ms"], sample["gpu_ms"], sample["slowest_texture"]))
        self.assertEqual(2.3, report["rooms"][0]["hitches_per_min"])
        self.assertEqual(0, code)

    def test_every_part_of_the_frame_is_accounted_for(self):
        report, _ = self.read(HITCH.replace("prev_present_ms=0.0 ", "prev_present_ms=0.0 prev_rest_ms=1.3 between_ms=12.9 ") + " gpu_top=방:1.16,법선:1.06 cpu_top=효과:54.70")
        sample = report["slowest_samples"][0]
        self.assertEqual((0.1, 30.2, "방:1.16,법선:1.06"), (sample["other_ms"], sample["gpu_ms"], sample["gpu_top"]))

    def test_gpu_stages_belong_to_the_room_before_them(self):
        stages = "PERF_GPU act=1 room=4 map=cathedral_room_a 방=1.29 법선=1.13 FXAA=0.09"
        report, _ = self.read(stages, ROOM, stages)
        self.assertEqual({"방": 1.29, "법선": 1.13, "FXAA": 0.09}, report["rooms"][0]["gpu_stages"])
        self.assertEqual([1], report["skipped_lines"])
        done = self.run_tool([ROOM, stages], [ROOM, stages.replace("1.29", "0.80").replace(" FXAA=0.09", "")], options=("--compare",))
        found = json.loads(done.stdout)["rooms"]["matched"][0]["gpu_stages"]
        self.assertEqual((-0.49, 0, -0.09), tuple(found[key]["change"] for key in ("방", "법선", "FXAA")))

    def test_missing_values_stay_null(self):
        report, _ = self.read("PERF_DIP act=1 room=1 map=x at=5.0 fps=30 avg=50 cpu= gpu_ms= enemies=3",
                              "PERF_HITCH act=1 room=1 map=x at=1.0 frame_ms=40.0 gpu_ms=-",
                              "PERF_ROOM act=1 room=1 map=x s=10 fps=60 low=47 worst_ms=47 hitches=3 cpu=- gpu_ms=- gpu=- vram_mb=-",
                              "PERF_ROOM act=1 room=2 ma")
        self.assertEqual((None, None, 3), tuple(report["dips"][0][key] for key in ("cpu", "gpu_ms", "enemies")))
        self.assertIsNone(report["slowest_samples"][0]["other_ms"])
        self.assertIsNone(report["rooms"][0]["vram_mb"])
        self.assertEqual([4], report["skipped_lines"])
        self.assertIsNone(report["exit_code"])

    def test_top_keeps_only_the_slowest(self):
        lines = [f"PERF_HITCH act=1 room=1 map=x at={n}.0 frame_ms={40 + n}.0 gpu_ms=-" for n in range(4)]
        report, _ = self.read(*lines, top=2)
        self.assertEqual((4, [43.0, 42.0]), (report["hitch_sample_count"], [row["frame_ms"] for row in report["slowest_samples"]]))

    def test_log_without_performance_lines_returns_one(self):
        self.assertEqual(1, self.read(HEADER, "ROOM3D map=isle load_ms=1895", "EXIT code=0")[1])

    def test_crossing_is_read_even_without_a_room_record(self):
        report, code = self.read(HEADER, CROSS, "PERF_CROSS from=a to=b load=scr")
        self.assertEqual(("stage_shrine", "cathedral_room_a", "screen", 96.4, 3), tuple(report["crossings"][0][key] for key in ("from", "to", "load", "worst_ms", "hitches")))
        self.assertEqual(([3], 0), (report["skipped_lines"], code))

    def test_compare_pairs_the_same_place_in_order(self):
        slower = ROOM.replace("fps=60", "fps=48").replace("gpu_ms=11.8", "gpu_ms=-")
        done = self.run_tool([HEADER, "GRAPHICS vsync=0", "WARMUP methods=9 failed=0 ms=800", ROOM, CROSS, slower, "PERF_ROOM stage=stage_shrine s=9 hitches=0"],
                             [HEADER.replace("seed=42", "seed=7"), "GRAPHICS vsync=1", "WARMUP methods=9 failed=0 ms=950", slower, CROSS.replace("96.4", "30.0"), ROOM],
                             options=("--compare",))
        report = json.loads(done.stdout)
        self.assertEqual({"run.seed": {"before": 42, "after": 7}, "GRAPHICS": {"before": ["vsync=0"], "after": ["vsync=1"]}}, report["condition_differences"])
        first, second = report["rooms"]["matched"]
        self.assertEqual((1, {"before": 60, "after": 48, "change": -12}, {"before": 11.8, "after": None, "change": None}), (first["occurrence"], first["fps"], first["gpu_ms"]))
        self.assertEqual((2, 12), (second["occurrence"], second["fps"]["change"]))
        self.assertEqual([{"stage": "stage_shrine", "occurrence": 1}], report["rooms"]["only_before"])
        self.assertEqual(-66.4, report["crossings"]["matched"][0]["worst_ms"]["change"])
        self.assertEqual(0, done.returncode)

    def test_compare_needs_two_logs(self):
        self.assertEqual(2, self.run_tool([ROOM], options=("--compare",)).returncode)


if __name__ == "__main__":
    unittest.main()

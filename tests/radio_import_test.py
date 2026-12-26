"""Exercise the offline intake path using local stock audio in a disposable workspace."""
import csv
import json
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
from types import SimpleNamespace
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
import radio


class ImportTest(unittest.TestCase):
    def test_catalog(self):
        pack = radio.read(radio.PACK)
        self.assertEqual([p["n"] for p in pack], list(range(1, 29)))
        self.assertEqual([len(p["items"]) for p in pack], [4]*20 + [32]*5 + [12]*3)
        self.assertEqual(len({c["name"] for p in pack[:20] for c in p["items"]}), 80)
        for p in pack:
            self.assertTrue(all(i["text"].strip() for i in p["items"]))
        index = radio.read(radio.RADIO / "score.json")
        for c in index:
            file = radio.ROOT / c["path"].removeprefix("res://")
            self.assertEqual(c["sha256"], radio.hashlib.sha256(file.read_bytes()).hexdigest())
            self.assertEqual(len(radio.base64.b64decode(c["frames"])) % 6, 0)

    def test_import(self):
        source = radio.ROOT / "assets/audio/music/game/PTX_01_MeterGlow_A.ogg"
        with TemporaryDirectory() as tmp:
            root = Path(tmp)
            archive = root / "audio_masters/radio"
            output = root / "assets/audio/radio"
            output.parent.mkdir(parents=True)
            manifest = output.parent / "audio_asset_manifest.csv"
            manifest.write_text("local_path,source_page,creator,license,original_file,required_credit,download_date,notes\n")
            with patch.multiple(radio, ROOT=root, ARCHIVE=archive, RADIO=output):
                info = [{"batch":9, "plan":"Free", "clips":[{
                    "id":"test", "duration":radio.seconds(source), "starts":[.1, 4.9, 10.3, 16]
                }]}]
                radio.save(archive / "takes.json", info)
                sheet = root / "cuts.csv"
                radio.propose(9, source, sheet, "test")
                with sheet.open() as f:
                    rows = list(csv.reader(f))
                self.assertEqual(len(rows), 5)
                self.assertEqual(rows[1][0], "PTX_09_01")
                args = SimpleNamespace(file=source, batch=9, csv=sheet, song_id="test",
                                       plan="Free", created="2026-01-01", release=False, replace=False)
                with self.assertRaises(ValueError):
                    radio.ingest(args)
                rows[1][4] = "yes"
                with sheet.open("w", newline="") as f:
                    csv.writer(f).writerows(rows)
                radio.ingest(args)
                self.assertFalse(output.exists())
                item, = radio.read(archive / "preview/on_air.json")
                self.assertEqual(item["station"], 2)
                self.assertTrue(item["frames"])
                self.assertTrue(4 < item["seconds"] < 5)
                with self.assertRaises(ValueError):
                    radio.ingest(args)
                args.release = True
                args.acquired = "2026-01-01"
                with self.assertRaises(ValueError):
                    radio.ingest(args)
                args.plan = "Pro"
                with self.assertRaises(ValueError):
                    radio.ingest(args)
                args.song_id = "fixture2"
                radio.ingest(args)
                self.assertIn("PTX_09_01.ogg", manifest.read_text(encoding="utf8"))
                self.assertEqual(len(radio.read(output / "on_air.json")), 1)

    def test_short_clip(self):
        # Tiny clips still have centred windows and must not get invalid tempo data.
        file = radio.ROOT / "assets/audio/ui/hover.ogg"
        data = radio.analyse(file)
        self.assertGreater(len(data["frames"]), 0)


if __name__ == "__main__":
    unittest.main()

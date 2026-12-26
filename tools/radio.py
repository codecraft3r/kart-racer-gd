"""PAIN TAXI radio asset builder. Requires Python 3, NumPy, SciPy, ffmpeg and ffprobe."""
import argparse
import base64
import csv
from datetime import date
import hashlib
import json
import re
import shutil
import subprocess
import tempfile
from pathlib import Path

import numpy as np
from scipy.ndimage import gaussian_filter1d
from scipy.signal import correlate, find_peaks

ROOT = Path(__file__).resolve().parents[1]
RADIO = ROOT / "assets/audio/radio"
ARCHIVE = ROOT / "audio_masters/radio"
PACK = ROOT / "docs/radio/prompts.json"
RATE = 16000
HZ = 25


def run(*args):
    return subprocess.run(args, check=True, stdout=subprocess.PIPE).stdout


def read(path):
    return json.loads(path.read_text(encoding="utf-8"))


def save(path, obj):
    path.parent.mkdir(parents=True, exist_ok=True)
    temp = path.with_suffix(".tmp")
    temp.write_text(json.dumps(obj, ensure_ascii=False, indent=1, allow_nan=False) + "\n", encoding="utf-8")
    temp.replace(path)


def seconds(path):
    return float(run("ffprobe", "-v", "error", "-show_entries", "format=duration",
                     "-of", "csv=p=0", path))


def norm(y):
    return np.clip(y / max(1e-6, np.percentile(y, 96)), 0, 1)


def analyse(path):
    samples = np.frombuffer(run("ffmpeg", "-v", "error", "-i", path, "-ac", "1",
                                "-ar", str(RATE), "-f", "f32le", "-"), dtype="<f4")
    # Centred 128 ms windows, 40 ms steps. Keep peak memory bounded for long recordings.
    frames = np.lib.stride_tricks.sliding_window_view(np.pad(samples, 1024), 2048)[::RATE // HZ]
    win = np.hanning(2048)
    freq = np.fft.rfftfreq(len(win), 1 / RATE)
    chroma = np.zeros(12)
    band = (freq > 55) & (freq < 1050)
    notes = np.rint(69 + 12 * np.log2(freq[band] / 440)).astype(int) % 12
    features = []
    last = np.zeros(len(freq))
    for start in range(0, len(frames), 384):
        spectrum = np.abs(np.fft.rfft(frames[start:start+384] * win))
        chroma += np.bincount(notes, spectrum[:, band].sum(axis=0), minlength=12)
        flux = np.maximum(0, np.diff(np.log1p(spectrum), axis=0, prepend=last[None]))
        last = np.log1p(spectrum[-1])
        features.append(np.stack([np.linalg.norm(spectrum[:, freq < 155], axis=1),
                                  flux[:, (freq >= 155) & (freq < 3500)].sum(axis=1),
                                  flux[:, freq >= 3500].sum(axis=1),
                                  np.linalg.norm(spectrum[:, band], axis=1),
                                  np.linalg.norm(spectrum, axis=1)], axis=1))
    bass, snare, hats, melody, rms = np.concatenate(features).T
    energy = norm(gaussian_filter1d(rms, HZ * 1.6))
    onset = norm(norm(np.maximum(0, np.diff(bass, prepend=0))) + norm(snare) + .3 * norm(hats))
    ac = correlate(onset - onset.mean(), onset - onset.mean(), mode="full")[len(onset)-1:]
    # Local attacks are authoritative even when the tempo estimate halves or doubles.
    lag = int(np.argmax(ac[8:22])) + 8 if len(ac) > 9 else 10
    peaks = find_peaks(onset, distance=max(3, lag * .66), prominence=.25)[0]
    drops = find_peaks(energy, prominence=.14, distance=HZ * 6)[0]
    # A chorus/return begins on the rising edge preceding a broad energy peak.
    sections = [int(max(0, d - np.argmax(energy[d::-1] < energy[d] - .09))) for d in drops]
    profile = np.array([6.33,2.68,3.52,5.38,2.6,3.53,2.54,4.75,3.98,2.69,3.34,3.17])
    key = int(np.argmax([chroma @ np.roll(profile, i) for i in range(12)]))
    root = round(440 * 2 ** ((24 + key + (12 if key < 3 else 0) - 69) / 12), 5)
    data = np.stack([norm(bass), norm(snare), norm(hats), norm(gaussian_filter1d(melody, 7)),
                     norm(rms), energy], axis=1)
    return dict(frames=base64.b64encode(np.rint(255 * data).astype("u1")).decode(),
                beats=peaks.tolist(), drops=sections, bpm=round(60 * HZ / lag, 2), root=root)


def entry(file, title, artist, station, kind):
    item = dict(path="res://" + file.relative_to(ROOT).as_posix(), title=title, artist=artist,
                station=station, kind=kind, seconds=seconds(file),
                sha256=hashlib.sha256(file.read_bytes()).hexdigest())
    if kind in ("song", "jingle"):
        item.update(analyse(file))
    return item


def captions():
    # Only show these short scripts until the matching recorded breaks have been ingested.
    cards = []
    for p in read(PACK):
        if not 21 <= p["n"] <= 27:
            continue
        for cut in p["items"]:
            cards.append(dict(station=p["station"], kind=cut["kind"], title=cut["text"],
                              artist=p["artist"] if p["n"] < 26 else cut["name"],
                              seconds=round(min(14, max(3, len(cut["text"]) / 16)), 1)))
    save(RADIO / "captions.json", cards)


def stock():
    # Temporary rotation. Original track metadata is retained while new EPs arrive.
    placements = {"01":2, "02":0, "03":2, "04":4, "05":1, "06":3, "07":1, "08":4,
                  "09":4, "10":3, "11":2, "12":3, "15":0, "16":3}
    items = []
    for file in sorted((ROOT / "assets/audio/music/game").glob("PTX*.ogg")):
        num, name, version = file.stem.split("_")[-3:]
        title = re.sub(r"(?<!^)([A-Z])", r" \1", name) + " " + version
        item = entry(file, title, "PAIN TAXI • Original score", placements[num], "song")
        if num == "03" and version == "B":
            item.update(root=43.65353, bpm=150)
        if num == "04" and version == "B":
            item.update(root=51.91309, bpm=153)
        items.append(item)
        print(title, item["seconds"], item["bpm"], flush=True)
    if not items:
        raise ValueError("No stock OGG files")
    save(RADIO / "score.json", items)


def clips(n):
    pack = next(p for p in read(PACK) if p["n"] == n)
    return {f"PTX_{n:02}_{i:02}": dict(title=c["name"], artist=pack["artist"],
                                      station=pack["station"], kind=c["kind"])
            for i, c in enumerate(pack["items"], 1)}


def propose(n, file, out, song_id=None):
    info = subprocess.run(["ffmpeg", "-hide_banner", "-i", file, "-af",
                           "silencedetect=n=-40dB:d=0.38", "-f", "null", "-"],
                          stderr=subprocess.PIPE, check=True).stderr.decode(errors="replace")
    spans = re.findall(r"silence_end: ([\d.]+) \| silence_duration: ([\d.]+)", info)
    length = seconds(file)
    ids = clips(n)
    gaps = [(float(d), float(end) - float(d)/2) for end, d in spans
            if .4 < float(end) - float(d)/2 < length - .4]
    # Align each title to the gap before its first spoken/sung word when available.
    if song_id:
        matches = [(take, clip) for take in read(ARCHIVE / "takes.json") if take["batch"] == n
                   for clip in take["clips"] if clip["id"] == song_id]
        if not matches:
            raise ValueError("Unknown take for this batch")
        take, clip = matches[0]
        if abs(clip["duration"] - length) > 2:
            raise ValueError("Duration differs from the Suno take. Use the untrimmed master.")
        if take.get("pickUp"):
            k = list(ids)[take["pickUp"] - 1]
            ids = {k: ids[k]}
        ids = {k: v for (k, v), t in zip(ids.items(), clip["starts"]) if t is not None}
        times = [0]
        for onset in [x for x in clip["starts"] if x is not None][1:]:
            before = [t for d, t in gaps if max(times[-1], onset - (14 if n <= 20 else 2)) < t <= onset]
            times.append(max(before, default=round(max(times[-1], onset - .15), 3)))
        times.append(length)
    else:
        times = [0] + sorted(t for d, t in sorted(gaps, reverse=True)[:len(ids)-1]) + [length]
    with out.open("x", encoding="utf-8", newline="") as f:
        w = csv.writer(f)
        w.writerow(["id", "start", "end", "title", "approved", "root_hz", "bpm"])
        for i, (key, data) in enumerate(ids.items()):
            w.writerow([key, times[i] if i < len(times)-1 else "",
                        times[i+1] if i+1 < len(times) else "", data["title"], "", "", ""])
    print(f"Proposed {len(times)-1}/{len(ids)} cuts. Review by ear, edit times, mark good rows yes.")


def register_release(dest, source, imported):
    manifest = ROOT / "assets/audio/audio_asset_manifest.csv"
    local = dest.relative_to(ROOT).as_posix()
    with manifest.open(encoding="utf-8-sig", newline="") as f:
        rows = [row for row in csv.reader(f) if row and row[0] != local]
    rows.append([local, "https://suno.com", "Suno", "Suno Paid-Plan Commercial",
                 source.name, "Suno (suno.com)", imported, "Radio • see private production archive"])
    tmp = manifest.with_suffix(".tmp")
    with tmp.open("w", encoding="utf8", newline="") as f:
        csv.writer(f, lineterminator="\n").writerows(rows)
    tmp.replace(manifest)


def ingest(args):
    file = args.file.resolve()
    ids = clips(args.batch)
    length = seconds(file)
    with args.csv.open(encoding="utf-8-sig") as f:
        rows = [r for r in csv.DictReader(f) if r["approved"].strip().lower() == "yes"]
    if not rows:
        raise ValueError("No approved rows")
    seen = set()
    if args.release and (args.plan.lower() not in ("pro", "premier", "platinum") or not args.acquired):
        raise ValueError("For release supply a verified paid generation plan and --acquired YYYY-MM-DD")
    output = RADIO if args.release else ARCHIVE / "preview"
    index = output / "on_air.json"
    if args.release:
        date.fromisoformat(args.acquired)
    known = ARCHIVE / "takes.json"
    if known.exists():
        for take in read(known):
            if any(c["id"] == args.song_id for c in take["clips"]):
                if take["plan"].lower() != args.plan.lower() or args.batch != take["batch"]:
                    raise ValueError("Generation plan or batch does not match the take")
                if take.get("pickUp"):
                    ids = {k: v for i, (k, v) in enumerate(ids.items(), 1) if i == take["pickUp"]}
    items = {Path(i["path"]).stem: i for i in read(index)} if index.exists() else {}
    for r in rows:
        key = r["id"]
        if key not in ids or key in seen or not (0 <= float(r["start"]) < float(r["end"]) <= length+.01):
            raise ValueError("Invalid cut " + key)
        if key in items and not args.replace:
            raise ValueError(f"{key} already on air. Pass --replace to change it.")
        seen.add(key)
    sha = hashlib.sha256(file.read_bytes()).hexdigest()
    folder = ARCHIVE / sha
    folder.mkdir(parents=True, exist_ok=True)
    if not (folder / file.name).exists():
        shutil.copyfile(file, folder / file.name)
    save(folder / "source.json", dict(id=args.song_id, created=args.created, plan=args.plan,
                                     hash=sha, batch=args.batch, original=file.name))
    output.mkdir(parents=True, exist_ok=True)
    for r in rows:
        key = r["id"]
        with tempfile.TemporaryDirectory(dir=folder) as temp:
            master = Path(temp) / (key + ".wav")
            encoded = Path(temp) / (key + ".ogg")
            # Trim before loudness normalization. Keep a short edge ramp on hard cuts.
            seconds_in = float(r["end"])-float(r["start"])
            filters = (f"atrim=start={r['start']}:end={r['end']},asetpts=PTS-STARTPTS,"
                       f"afade=t=in:d=0.008,afade=t=out:st={max(0, seconds_in-.012)}:d=0.012,"
                       "loudnorm=I=-16:TP=-1.5:LRA=9")
            run("ffmpeg", "-v", "error", "-i", file, "-af", filters, "-ar", "48000",
                "-ac", "2", "-c:a", "pcm_s24le", master)
            run("ffmpeg", "-v", "error", "-i", master, "-c:a", "libvorbis", "-q:a", "6", encoded)
            dest = output / encoded.name
            item = entry(encoded, **ids[key])
            item["path"] = "res://" + dest.relative_to(ROOT).as_posix()
            for col, field, lo, hi in [("root_hz","root",25,75), ("bpm","bpm",50,220)]:
                if r.get(col):
                    val = float(r[col])
                    if not lo <= val <= hi:
                        raise ValueError(col)
                    item[field] = val
            save(folder / (key+".json"), dict(cut=r, output=item["sha256"]))
            master.replace(folder / master.name)
            encoded.replace(dest)
            if args.release:
                register_release(dest, file, args.acquired)
            items[key] = item
            save(index, [items[k] for k in sorted(items)])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(required=True, dest="command")
    commands.add_parser("stock")
    commands.add_parser("captions")
    for mode in ("propose", "ingest"):
        sub = commands.add_parser(mode)
        sub.add_argument("batch", type=int, choices=range(1,29))
        sub.add_argument("file", type=Path)
        sub.add_argument("csv", type=Path)
        if mode == "propose":
            sub.add_argument("--song-id")
    for name in ("song-id", "created", "plan"):
        sub.add_argument("--"+name, required=True)
    sub.add_argument("--replace", action="store_true")
    sub.add_argument("--release", action="store_true", help="Publish cleared masters to the game assets")
    sub.add_argument("--acquired", help="Acquisition date for released audio, YYYY-MM-DD")
    args = parser.parse_args()
    if args.command == "stock":
        stock()
    elif args.command == "captions":
        captions()
    elif args.command == "propose":
        propose(args.batch, args.file, args.csv, args.song_id)
    else:
        ingest(args)

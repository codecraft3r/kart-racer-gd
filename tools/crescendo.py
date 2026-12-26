"""Build Crescendo FM from the Commons masters in artifacts/radio (see docs/radio)."""
import base64
from pathlib import Path
import sys
import mido
import numpy as np
from scipy.ndimage import median_filter
from radio import read, ROOT, RADIO, run, entry, save

cuts = [
    ("mountain", "Mountain King", "Grieg", 76, 153),
    ("new_world", "New World IV", "Dvorak", 0, 88),
    ("overture", "1812 Finale", "Tchaikovsky", 920, 999),
    ("tell", "William Tell", "Rossini", 580, 659),
    ("scherzo", "New World III", "Dvorak", 434, 505),
    ("winter", "Winter I", "Vivaldi", 107, 196),
    ("carmen", "Carmen Prelude", "Bizet", 0, 125),
    ("figaro", "Figaro Overture", "Mozart", 162, 239.9),
    ("egmont", "Egmont Overture", "Beethoven", 449, 540.8),
    ("eroica", "Eroica III", "Beethoven", 264, 349.3),
]


def transcribe(audio, item, target):
    # One dominant partial per register. All tracks share a 40 ms time base.
    x = np.frombuffer(run("ffmpeg", "-v", "error", "-i", audio, "-ac", "1",
                          "-ar", "8000", "-f", "f32le", "-"), "<f4")
    windows = np.lib.stride_tricks.sliding_window_view(np.pad(x, 800), 1600)[::320]
    spectrum = np.abs(np.fft.rfft(windows * np.hanning(1600), n=4096))
    midi = mido.MidiFile(ticks_per_beat=500)
    end = round(item["seconds"] * 1000)
    for ch, (name, lo, hi, program) in enumerate([
        ("Low strings", 40, 160, 42), ("Middle voices", 160, 520, 60),
        ("Upper strings", 520, 1500, 48), ("Accents", 0, 0, 0)
    ]):
        track = midi.add_track(name)
        if ch == 0:
            track.append(mido.MetaMessage("set_tempo", tempo=500000))
        if ch == 3:
            events = [(i, i+1, 36, 95) for i in item["beats"]]
            events += [(i, i+1, 49, 120) for i in item["drops"]]
            ch = 9
        else:
            track.append(mido.Message("program_change", channel=ch, program=program))
            a, b = round(lo * .512), round(hi * .512)
            bins = spectrum[:, a:b].argmax(axis=1) + a
            power = spectrum[np.arange(len(bins)), bins]
            vel = np.clip(100 * np.sqrt(power / max(.001, np.percentile(power, 97))), 0, 127)
            pitches = median_filter(np.rint(69 + 12*np.log2(bins / (.512*440))), 5)
            pitches[vel < 16] = 0
            borders = np.r_[0, np.flatnonzero(np.diff(pitches))+1, len(pitches)]
            events = [(i, j, pitches[i], vel[i:j].max()) for i, j in zip(borders, borders[1:])
                      if pitches[i] and j-i >= 2]
        last = 0
        for t, kind, n, v in sorted((min(end, int(k)*40), typ, int(note), int(velocity))
                                     for i, j, note, velocity in events
                                     for k, typ in [(i, "note_on"), (j, "note_off")]):
            track.append(mido.Message(kind, channel=ch, note=n, velocity=v, time=t-last))
            last = t
        track.append(mido.MetaMessage("end_of_track", time=end-last))
    midi.save(target)


def bake(item, target):
    frames = np.frombuffer(base64.b64decode(item["frames"]), "u1").reshape(-1, 6).copy()
    frames[:, :3] = 0
    item["beats"], item["drops"] = [], []
    clock = 0
    active = {}
    for msg in mido.MidiFile(target):
        clock += msg.time
        if msg.type not in ("note_on", "note_off"):
            continue
        i = round(clock * 25)
        if msg.channel == 9:
            if msg.type == "note_on":
                item["beats" if msg.note == 36 else "drops"].append(i)
        elif msg.type == "note_on":
            active[msg.channel] = (i, msg.velocity)
        else:
            start, strength = active.pop(msg.channel)
            frames[start:i, msg.channel] = strength * 2
    assert abs(clock-item["seconds"]) < .002 and not active and item["beats"]
    item["frames"] = base64.b64encode(frames).decode()


if __name__ == "__main__":
    out = RADIO / "crescendo"
    out.mkdir(exist_ok=True)
    folder = ROOT / "docs/radio/midi"
    folder.mkdir(exist_ok=True)
    catalogue = RADIO / "crescendo.json"
    existing = {Path(c["path"]).stem: c for c in read(catalogue)} if catalogue.exists() else {}
    playlist = []
    for index, (slug, title, artist, start, stop) in enumerate(cuts):
        audio = out / (slug + ".ogg")
        target = folder / (slug + ".mid")
        if len(sys.argv) > 1 and slug not in sys.argv[1:]:
            playlist.append(existing[slug])
            continue
        ext = "flac" if index in (8, 9) else "ogg"
        run("ffmpeg", "-v", "error", "-y", "-ss", str(start), "-i",
            ROOT / f"artifacts/radio/{index}.{ext}", "-t", str(stop-start),
            "-map_metadata", "-1", "-af",
            f"atrim=duration={stop-start},afade=in:d=0.35,afade=out:st={stop-start-2}:d=2,loudnorm=I=-16:TP=-2:LRA=11",
            "-ar", "48000", "-c:a", "libvorbis", "-q:a", "6", audio)
        item = entry(audio, title, artist, 7, "song")
        transcribe(audio, item, target)
        bake(item, target)
        print(title, item["seconds"], len(item["beats"]), len(item["drops"]))
        playlist.append(item)
    save(catalogue, playlist)
    rows = ["#EXTM3U"]
    for c in playlist:
        rows.extend([f"#EXTINF:{round(c['seconds'])},{c['artist']} - {c['title']}",
                     "../../" + c["path"].removeprefix("res://")])
    (folder.parent / "Crescendo.m3u8").write_text("\n".join(rows) + "\n", encoding="utf8")

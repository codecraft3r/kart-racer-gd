"""Check a Harbour movie against the music clock that fed the shader globals."""
import csv
from pathlib import Path
import subprocess

import numpy as np
from scipy.signal import correlate

base = Path("artifacts/radio")
rows = list(csv.DictReader((base / "Harbour.csv").open()))
rate = 48000
fps = 30


def decode(path):
    command = ["ffmpeg", "-v", "error", "-i", str(path), "-vn", "-ac", "1",
               "-ar", str(rate), "-f", "f32le", "-"]
    return np.frombuffer(subprocess.check_output(command), "<f4")


mix = decode(base / "Harbour.mp4")
source = decode("assets/audio/radio/crescendo/winter.ogg")
assert len(mix) > 0 and np.isfinite(mix).all()
assert max(int(r["skips"]) for r in rows) == 0
changes = []
for i, r in enumerate(rows):
    if not i or r["song"] != rows[i-1]["song"] or r["aboard"] != rows[i-1]["aboard"]:
        changes.append((int(r["frame"]) / fps, r["song"], int(r["aboard"]), int(r["cash"])))
print("State changes (s, song, aboard, cash)", changes)
board = next(t for t, _, aboard, _ in changes if aboard)
start = next(t for t, song, _, _ in changes if song == "winter")
paid = next(t for t, _, _, cash in changes if cash > 0)
back = next(t for t, song, _, _ in changes if t >= paid and song == "marina")
assert 0 <= start-board <= 30/96 + 2/fps and back-paid <= 2/fps
for key in ("roll", "drift", "voice", "duck", "eq", "speed", "high", "low", "attack"):
    v = np.array([float(r[key]) for r in rows])
    print(key, "range", round(v.min(), 3), round(v.max(), 3), "active frames", np.count_nonzero(abs(v) > .01))

# Compare the actual AAC waveform to the in-game source at three separate times.
# Use sections clear of crossfades. A low correlation flags an inconclusive test.
assert any(int(r["voice"]) and float(r["eq"]) > 2.3 for r in rows)
assert float(rows[-1]["eq"]) == 0
# Select one speech-free, one-second passage in each third of the ride.
times = []
for group in np.array_split(np.arange(start + 1, paid - 2, .25), 3):
    candidates = [t for t in group if all(float(r["duck"]) > -.25 and int(r["voice"]) == 0
                  for r in rows[round(t * fps):round((t + 1) * fps)])]
    assert candidates, "no unmasked one-second passage"
    times.append(candidates[len(candidates) // 2])
for time in times:
    row = min(rows, key=lambda r: abs(int(r["frame"])/fps-time))
    i = round(int(row["frame"]) / fps * rate)
    j = round(float(row["position"]) * rate)
    ref = source[j:j+rate]
    search = rate // 5
    segment = mix[i-search:i+len(ref)+search]
    corr = correlate(segment, ref, mode="valid")
    best = int(corr.argmax())
    score = corr[best] / np.linalg.norm(ref) / np.linalg.norm(segment[best:best+len(ref)])
    offset = (best - search) / rate
    print(f"{time:.2f}s waveform offset {offset*1000:+.1f} ms, correlation {score:.3f}")
    assert score > .3 and abs(offset) <= 1/fps, "music clock differs from encoded mix"

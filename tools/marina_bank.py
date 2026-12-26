"""Pack the CC0 FreePats banks documented in docs/radio/Cruise.md into fixed PCM slots."""
from pathlib import Path
import numpy as np
from scipy import signal
import soundfile as sf

root = Path("artifacts/radio")
rate = 32000
size = rate * 2
slots = []


def add(pattern, low, high):
    src = next(root.glob(pattern))
    data, sr = sf.read(src, always_2d=True)
    x = signal.resample_poly(data.mean(axis=1), rate, sr)
    x = signal.sosfilt(signal.butter(2, [low, high], 'bandpass', fs=rate, output='sos'), x)
    # Keep the front of each pluck, trim room lead-in and level by first 140 ms.
    start = max(0, np.argmax(abs(x) > .038 * abs(x).max()) - 96)
    x = x[start:start + size].copy()
    x *= min(.9 / abs(x).max(), .157 / np.sqrt(np.mean(x[:4480] ** 2)))
    x[:24] *= np.linspace(0, 1, 24)
    x[-900:] *= np.linspace(1, 0, 900)
    slots.append(np.pad(x, (0, size-len(x))))


def note(k):
    return 'C C# D D# E F F# G G# A A# B'.split()[k % 12]


for k in range(28, 40):
    add(f"FingerBass*/samples/finger/{note(k)}.flac", 32, 3000)
for k in range(52, 77):
    if k != 68:
        add(f"Spanish*/samples/{note(k)}{k//12-1}.flac", 100, 10400)
for k in range(48, 88, 3):
    add(f"Upright*/samples/{note(k)}{k//12-1}vL.flac", 90, 12500)
for k in [109, 115, 205, 208, 101, 103, 104, 105]:
    add(f"World*/samples/CajonFlamenco/{k}.flac", 48, 7500)
for k in [1, 2, 3, 4, 6, 7]:
    add(f"World*/samples/EggShaker/fast_{k:02}.flac", 800, 13400)
for k in [1, 2, 3, 4]:
    add(f"World*/samples/Claves/{k:02}.flac", 450, 9500)
# CC0 FreePats tenor sax, compact SFZ/FLAC. Use the softer velocity where available.
for k in range(52, 77, 4):
    layer = 2 if k <= 60 else 3
    add(f"TenorSax*/samples/{note(k)}{k//12-1}_v{layer}.flac", 105, 8400)
assert len(slots) == 75
sf.write("assets/audio/radio/marina.wav", np.concatenate(slots), rate, subtype='PCM_16')

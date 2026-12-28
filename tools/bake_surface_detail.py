"""Bake a seamless linear data texture. Run with Python, NumPy and Pillow."""
from pathlib import Path

import numpy as np
from PIL import Image


def bake(size=512):
    rng = np.random.default_rng(7235)
    y, x = np.mgrid[:size, :size] / size

    def noise(count):
        grid = rng.random((count, count)) - 0.5
        u, v = x * count, y * count
        i, j = u.astype(int), v.astype(int)
        u, v = u - i, v - j
        u, v = u*u*(3-2*u), v*v*(3-2*v)
        right, down = (i+1) % count, (j+1) % count
        return ((1-v) * ((1-u)*grid[j, i] + u*grid[j, right])
                + v * ((1-u)*grid[down, i] + u*grid[down, right]))

    # A broken, branching hairline in a field of mineral aggregate.
    patches, chips, grit = noise(10), noise(78), noise(210)
    fissure = np.maximum(0, 1 - np.abs(noise(6) + .23*noise(24) + .05*chips)*58)
    fissure *= np.clip(patches*4 + .36, 0, 1)
    height = chips*.8 + grit*.45 + noise(size)*.17 - fissure*.72
    dx, dy = [np.roll(height, 1, axis) - np.roll(height, -1, axis) for axis in (1, 0)]
    scale = .5 / np.sqrt(1 + dx*dx + dy*dy)
    roughness = .5 + .54*patches + .3*chips + .25*grit + .25*fissure
    cavity = 1 - .63*fissure - .32*np.maximum(0, -height)
    fields = np.stack((.5 + dx*scale, .5 + dy*scale, roughness, cavity), axis=-1)
    out = Path(__file__).resolve().parents[1] / "assets/shader/surface_detail.png"
    Image.fromarray(np.rint(np.clip(fields, 0, 1)*255).astype(np.uint8)).save(out)


if __name__ == "__main__":
    bake()

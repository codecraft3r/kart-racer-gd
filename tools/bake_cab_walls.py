"""Bake cab-height wall segments from the visible OpenCities near meshes.
Run from repository root with numpy and shapely 2.1. No network access.
"""
import json
from pathlib import Path
import numpy as np
import shapely as geo
from shapely.geometry import LineString, Point, Polygon

root = Path("assets/maps/opencities_vancouver")
city = json.loads((root.parent / "downtown_vancouver.json").read_text(encoding="utf8"))
tri = np.fromfile(root / "buildings_near.bin", "<f4").reshape(-1, 3, 16)[:,:,:3]
# A horizontal slice avoids overhead structures and includes recessed ground floors.
edges = []
for face in tri[(tri[:,:,1].min(1) <= 1) & (tri[:,:,1].max(1) > 1)]:
    hits = []
    for a, b in zip(face, face[[1,2,0]]):
        if (a[1] <= 1) != (b[1] <= 1):
            hits.append((a + (b-a)*((1-a[1])/(b[1]-a[1])))[[0,2]].round(2))
    if len(hits) == 2 and not np.array_equal(*hits):
        edges.append(hits)
# Merge collinear triangle seams. Only exterior walls bordering playable ground matter.
walls = geo.line_merge(geo.union_all(geo.linestrings(edges), grid_size=.02))
island = Polygon(city["boundary"]).buffer(0)
protected = [LineString(road["p"]).buffer(road["width"]*.5+.5) for road in city["roads"] if len(road["p"]) > 1]
for bay in city["repair_bays"]:
    axis = np.array([np.sin(bay["yaw"]), np.cos(bay["yaw"])])
    center = np.array([bay["x"],bay["z"]])
    protected.append(LineString([center-25*axis, center+25*axis]).buffer(5))
protected.append(Point(city["spawn"]["x"], city["spawn"]["z"]).buffer(6))
clear = geo.union_all(protected)
segments = []
for line in geo.get_parts(walls.simplify(.12).intersection(island).difference(clear)):
    for a,b in zip(line.coords, list(line.coords)[1:]):
        if geo.distance(Point(a), Point(b)) >= .2:
            segments.append([*a,*b])
data = np.array(sorted(segments), dtype="<f4")
assert len(data) > 1000 and np.isfinite(data).all()
assert not geo.intersects(geo.linestrings(data.reshape(-1,2,2)), clear.buffer(-.01)).any()
data.tofile(root / "cab_walls.bin")
print(len(data), "walls outside protected lanes")

#!/usr/bin/env python3
"""Compile OpenStreetMap extracts into PAIN TAXI's compact Downtown Vancouver map.

Inputs (cached under tools/geodata):
  downtown_vancouver_boundary.json  Nominatim relation 11674025
  downtown_vancouver_streets.json   Overpass drivable streets
  downtown_vancouver_green.json     parks, pitches and green landuse

Output: assets/maps/downtown_vancouver.json
Coordinates are metres, +X east and +Z south, origin at the Downtown bounds centre.
Buildings use the existing CityBlockKit variants at native scale (width/height kept).
"""
from pathlib import Path
import json, math, random, re, time
from collections import defaultdict
import shapely
from shapely.geometry import shape, Point, LineString, Polygon, MultiLineString
from shapely.ops import transform, unary_union
from shapely import affinity
from scipy.spatial import cKDTree

ROOT = Path(__file__).resolve().parents[1]
GEO = ROOT / "tools" / "geodata"
OUT = ROOT / "assets" / "maps"
OUT.mkdir(parents=True, exist_ok=True)
LAT0, LON0 = 49.282975, -123.118070
KX = 111320.0 * math.cos(math.radians(LAT0))
KZ = 110574.0

def proj(lon, lat):
    return ((lon - LON0) * KX, -(lat - LAT0) * KZ)

def project_geom(geom):
    return transform(lambda xs, ys, zs=None: tuple(zip(*[proj(x, y) for x, y in zip(xs, ys)])), geom)

boundary_doc = json.loads((GEO / "downtown_vancouver_boundary.json").read_text(encoding="utf-8"))
downtown = project_geom(shape(boundary_doc["geojson"]))
if not downtown.is_valid:
    downtown = downtown.buffer(0)

street_doc = json.loads((GEO / "downtown_vancouver_streets.json").read_text(encoding="utf-8"))
green_doc = json.loads((GEO / "downtown_vancouver_green.json").read_text(encoding="utf-8"))

roads = []
graph_lines = []
parks = []
road_half_default = {"trunk": 6.3, "primary": 6.6, "secondary": 5.6, "tertiary": 4.6,
                     "residential": 3.6, "unclassified": 3.3}

def road_width(tags, cls):
    base = road_half_default.get(cls, 3.5) * 2.0
    lanes_txt = str(tags.get("lanes", ""))
    m = re.search(r"[0-9]+", lanes_txt)
    if m:
        lanes = max(1, min(6, int(m.group(0))))
        base = max(base, min(17.0, lanes * 2.85 + 2.0))
    return round(min(17.0, max(5.8, base)), 2)

for el in street_doc["elements"]:
    if el.get("type") != "way" or "geometry" not in el:
        continue
    tags = el.get("tags", {})
    cls = tags.get("highway")
    if cls not in road_half_default or tags.get("area") == "yes":
        continue
    if tags.get("access") in ("no", "private") or tags.get("motor_vehicle") in ("no", "private"):
        continue
    pts = [proj(p["lon"], p["lat"]) for p in el["geometry"]]
    if len(pts) < 2:
        continue
    line = LineString(pts)
    clipped = line.intersection(downtown.buffer(-0.35))
    parts = []
    if clipped.geom_type == "LineString":
        parts = [clipped]
    elif clipped.geom_type in ("MultiLineString", "GeometryCollection"):
        parts = [g for g in clipped.geoms if g.geom_type == "LineString"]
    width = road_width(tags, cls)
    for part in parts:
        if part.length < 2.0:
            continue
        simple = part.simplify(0.35, preserve_topology=False)
        coords = [[round(x, 2), round(z, 2)] for x, z in simple.coords]
        roads.append({"name": str(tags.get("name", "")), "class": cls, "width": width,
                      "oneway": tags.get("oneway") in ("yes", "true", "1", "-1"), "p": coords})
        graph_lines.append(part)

for el in green_doc["elements"]:
    if el.get("type") != "way" or "geometry" not in el:
        continue
    tags = el.get("tags", {})
    if tags.get("leisure") not in ("park", "garden", "pitch", "playground", "recreation_ground", "marina") and tags.get("landuse") not in ("grass", "forest", "recreation_ground", "cemetery", "railway"):
        continue
    geom = el["geometry"]
    if len(geom) < 4:
        continue
    pts = [proj(p["lon"], p["lat"]) for p in geom]
    if pts[0] != pts[-1]:
        pts.append(pts[0])
    poly = Polygon(pts)
    if not poly.is_valid or poly.area < 35.0:
        continue
    clipped = poly.intersection(downtown)
    if not clipped.is_empty and clipped.area > 25.0:
        parks.append(clipped)

parks_union = unary_union(parks) if parks else Polygon()
road_corridor = unary_union([LineString(r["p"]).buffer(r["width"] * 0.5 + 2.0, cap_style="flat", join_style="mitre")
                             for r in roads]) if roads else Polygon()
buildable = downtown.buffer(-4.5).difference(road_corridor).difference(parks_union.buffer(0.5))

# Routing graph: dissolving the clipped road linework splits edges at every true crossing.
merged = unary_union(graph_lines) if graph_lines else MultiLineString()
line_geoms = []
if merged.geom_type == "LineString":
    line_geoms = [merged]
elif merged.geom_type == "MultiLineString":
    line_geoms = list(merged.geoms)
elif merged.geom_type == "GeometryCollection":
    line_geoms = [g for g in merged.geoms if g.geom_type == "LineString"]
node_lookup = {}
nodes = []
adj = []
edges = set()
def node_id(x, z):
    key = (round(float(x), 2), round(float(z), 2))
    nid = node_lookup.get(key)
    if nid is None:
        nid = len(nodes)
        node_lookup[key] = nid
        nodes.append([key[0], key[1]])
        adj.append(set())
    return nid
for ln in line_geoms:
    if ln.length < 0.8:
        continue
    coords = list(ln.coords)
    for a, b in zip(coords, coords[1:]):
        if math.hypot(a[0] - b[0], a[1] - b[1]) < 0.25:
            continue
        ia, ib = node_id(a[0], a[1]), node_id(b[0], b[1])
        if ia == ib:
            continue
        e = (ia, ib) if ia < ib else (ib, ia)
        if e not in edges:
            edges.add(e)
            adj[ia].add(ib)
            adj[ib].add(ia)
graph_edges = [[a, b, round(math.hypot(nodes[a][0] - nodes[b][0], nodes[a][1] - nodes[b][1]), 2)] for a, b in sorted(edges)]
intersections = [i for i, n in enumerate(adj) if len(n) >= 3]

# Landmarks in WGS84, projected to the island frame. Native procedural meshes are built by C#.
landmark_specs = [
    ("canada_place", "Canada Place", -123.1111425, 49.2885373, 37.0, 0.0),
    ("harbour_centre", "Harbour Centre", -123.1119122, 49.2846668, 24.0, 0.0),
    ("marine_building", "Marine Building", -123.1170986, 49.2874964, 22.0, 0.0),
    ("bc_place", "BC Place", -123.1120062, 49.2766905, 58.0, 0.0),
    ("rogers_arena", "Rogers Arena", -123.1089417, 49.2779085, 43.0, 0.0),
    ("science_world", "Science World", -123.1036739, 49.2734536, 32.0, 0.0),
    ("central_library", "Central Library", -123.1151000, 49.2796500, 36.0, 0.0),
    ("art_gallery", "Vancouver Art Gallery", -123.1206248, 49.2828495, 24.0, 0.0),
    ("steam_clock", "Gastown Steam Clock", -123.1088900, 49.2843841, 10.0, 0.0),
]
landmarks = []
exclusions = []
for kind, name, lon, lat, radius, yaw in landmark_specs:
    x, z = proj(lon, lat)
    landmarks.append({"kind": kind, "name": name, "x": round(x, 2), "z": round(z, 2), "yaw": yaw})
    exclusions.append(Point(x, z).buffer(radius))

# Native kit footprints. All procedural buildings stay at scale 1.0, preserving width and height.
HW, HD = 5.10, 4.90
roof_specs = {
    0: (4.90, 4.20, 8.00, True), 1: (4.50, 4.40, 11.00, True), 2: (5.10, 4.10, 8.20, True),
    3: (4.60, 4.40, 11.10, True), 4: (4.22, 3.86, 16.70, True), 5: (5.00, 4.30, 16.60, True),
    6: (4.05, 3.84, 19.55, True), 7: (3.62, 3.34, 22.30, True), 8: (3.88, 3.68, 23.10, False),
    9: (3.92, 3.78, 23.00, False), 10: (4.14, 3.90, 19.90, False), 11: (3.80, 3.68, 25.95, True),
}
roof_front_reserve = {0: 1.02, 1: 1.02, 2: 0.72, 3: 1.30, 4: 1.02, 5: 1.30, 6: 1.02, 7: 1.30, 11: 1.30}

def oriented_footprint(cx, cz, tangent, hw, hd):
    tx, tz = tangent
    nx, nz = -tz, tx
    pts = []
    for a, b in ((-hw, -hd), (hw, -hd), (hw, hd), (-hw, hd)):
        pts.append((cx + tx * a + nx * b, cz + tz * a + nz * b))
    return Polygon(pts)

def sample_line(line, step, phase):
    coords = list(line.coords)
    res = []
    nxt = phase
    walked = 0.0
    for a, b in zip(coords, coords[1:]):
        dx, dz = b[0] - a[0], b[1] - a[1]
        seg = math.hypot(dx, dz)
        if seg < 0.2:
            continue
        tx, tz = dx / seg, dz / seg
        while nxt <= walked + seg:
            t = (nxt - walked) / seg
            res.append((a[0] + dx * t, a[1] + dz * t, tx, tz))
            nxt += step
        walked += seg
    return res

rng = random.Random(20261222)

# Reserve three drive-through pit bays in recognisable districts. They occupy
# a 7.6 x 25.2 m corridor between the pavement and block interior, so the
# procedural buildings leave a clean opening and the real RepairShop Area3D
# can be dropped in without overlapping any footprint or park.
bay_targets = [(-250.0, 170.0), (340.0, 650.0), (560.0, -95.0)]
repair_bays = []
bay_corridors = []
junction_tree = cKDTree([(pt[0], pt[1]) for r in roads for pt in (r["p"][0], r["p"][-1])])
for target_x, target_z in bay_targets:
    best = None
    for r in roads:
        if r["class"] not in ("primary", "secondary", "tertiary"):
            continue
        line = LineString(r["p"])
        for px, pz, tx, tz in sample_line(line, 9.0, 4.5):
            # Keep the bay mouth well away from corners so its approach stays
            # aligned with the hosting avenue instead of a cramped junction.
            if junction_tree.query((px, pz), k=1)[0] < 29.0:
                continue
            for side in (-1.0, 1.0):
                nx, nz = tz * side, -tx * side
                off = r["width"] * 0.5 + 2.65 + 12.6
                cx, cz = px + nx * off, pz + nz * off
                corridor = oriented_footprint(cx, cz, (tx, tz), 3.8, 12.6)
                if not buildable.contains(corridor):
                    continue
                if any(corridor.intersects(zone) for zone in exclusions):
                    continue
                if any(corridor.distance(other) < 36.0 for other in bay_corridors):
                    continue
                score = math.hypot(cx - target_x, cz - target_z)
                if best is None or score < best[0]:
                    best = (score, corridor, cx, cz, math.atan2(nx, nz), off)
    if best is not None:
        _, corridor, cx, cz, yaw, road_offset = best
        bay_corridors.append(corridor)
        repair_bays.append({"x": round(cx, 2), "z": round(cz, 2), "yaw": round(yaw, 4), "road_offset": round(road_offset, 2)})

candidates = []
for r in roads:
    if r["class"] == "trunk":
        continue
    line = LineString(r["p"])
    phase = rng.uniform(1.5, 9.5)
    for px, pz, tx, tz in sample_line(line, 11.8, phase):
        for side in (-1.0, 1.0):
            nx, nz = tz * side, -tx * side
            off = r["width"] * 0.5 + 2.05 + HD + 0.35
            candidates.append((px + nx * off, pz + nz * off, tx, tz, nx, nz, r["class"]))
rng.shuffle(candidates)
buildings = []
blocked = []
MAX_BUILDINGS = 920
for cx, cz, tx, tz, nx, nz, road_class in candidates:
    if len(buildings) >= MAX_BUILDINGS:
        break
    fp = oriented_footprint(cx, cz, (tx, tz), HW, HD)
    if not buildable.contains(fp):
        continue
    if any(fp.intersects(zone) for zone in exclusions) or any(fp.intersects(zone) for zone in bay_corridors):
        continue
    if any(fp.distance(other) < 0.75 for other in blocked[-70:]):
        continue
    if any(fp.intersects(other) for other in blocked):
        continue
    blocked.append(fp)
    roll = rng.random()
    # Real neighbourhood character, expressed with the existing twelve native
    # variants: financial/Coal Harbour towers, Gastown low-rise shopfronts,
    # West End residential mid-rises, Yaletown's glass-and-brick mix.
    west_end = cx < -430 and -520 < cz < 880
    gastown = cx > 410 and cz < 130
    yaletown = cx > 130 and cz > 290
    financial = -360 < cx < 660 and -760 < cz < -170
    if gastown:
        kind = "tower" if roll < .08 else "mid" if roll < .39 else "shop"
        groups = {"shop": [0, 2, 1, 3, 2, 0], "mid": [5, 6, 4, 7], "tower": [10, 9, 11]}
    elif west_end:
        kind = "tower" if roll < .20 else "mid" if roll < .76 else "shop"
        groups = {"shop": [1, 3, 2, 0], "mid": [4, 7, 4, 6, 5], "tower": [8, 11, 9, 10]}
    elif yaletown:
        kind = "tower" if roll < .34 else "mid" if roll < .82 else "shop"
        groups = {"shop": [1, 2, 0, 3], "mid": [6, 7, 4, 5], "tower": [10, 11, 8, 9]}
    elif financial:
        kind = "tower" if roll < .70 else "mid" if roll < .92 else "shop"
        groups = {"shop": [1, 2, 3, 0], "mid": [4, 6, 7, 5], "tower": [8, 10, 11, 9]}
    elif road_class in ("primary", "secondary"):
        kind = "tower" if roll < .52 else "mid" if roll < .82 else "shop"
        groups = {"shop": [0, 1, 2, 3], "mid": [4, 5, 6, 7], "tower": [8, 9, 10, 11]}
    else:
        kind = "tower" if roll < .20 else "mid" if roll < .58 else "shop"
        groups = {"shop": [0, 1, 2, 3], "mid": [4, 5, 6, 7], "tower": [8, 9, 10, 11]}
    model = rng.choice(groups[kind])
    # Godot's +Y basis maps local +Z to (sin, cos). The kit's front is local
    # -Z, so choosing yaw=n points the shopfront back toward the road.
    yaw = math.atan2(nx, nz)
    buildings.append({"m": model, "x": round(cx, 2), "z": round(cz, 2), "yaw": round(yaw, 4)})

props = []
for b in buildings:
    m = b["m"]
    if not roof_specs[m][3] or rng.random() > 0.57:
        continue
    hw, hd, top, _ = roof_specs[m]
    half_x = hw - 0.66
    half_z = hd - roof_front_reserve.get(m, 0.72)
    if min(half_x, half_z) < 2.0:
        continue
    ox = rng.uniform(-max(0.0, half_x - 1.95), max(0.0, half_x - 1.95))
    oz = rng.uniform(-max(0.0, half_z - 1.85), max(0.0, half_z - 1.85))
    c, s = math.cos(b["yaw"]), math.sin(b["yaw"])
    # Godot +Y rotation: x' = c*x + s*z, z' = -s*x + c*z.
    x = b["x"] + c * ox + s * oz
    z = b["z"] - s * ox + c * oz
    props.append({"m": rng.randrange(6), "x": round(x, 2), "z": round(z, 2), "y": top, "yaw": round(rng.uniform(0, math.tau), 4)})

# Street trees and lamps live on the kerb side of the pavement, clear of the building fronts.
palms = []
lights = []
for r in roads:
    line = LineString(r["p"])
    if r["class"] in ("primary", "secondary", "tertiary"):
        for px, pz, tx, tz in sample_line(line, 29.0, rng.uniform(2, 14)):
            side = rng.choice((-1.0, 1.0))
            nx, nz = tz * side, -tx * side
            x, z = px + nx * (r["width"] * 0.5 + 1.25), pz + nz * (r["width"] * 0.5 + 1.25)
            if downtown.contains(Point(x, z)):
                palms.append({"x": round(x, 2), "z": round(z, 2), "scale": round(rng.uniform(0.74, 1.02), 3), "yaw": round(rng.uniform(0, math.tau), 3)})
    if r["class"] in ("primary", "secondary", "tertiary"):
        for j, (px, pz, tx, tz) in enumerate(sample_line(line, 31.0, rng.uniform(2, 14))):
            side = -1.0 if j % 2 == 0 else 1.0
            nx, nz = tz * side, -tx * side
            x, z = px + nx * (r["width"] * 0.5 + 0.85), pz + nz * (r["width"] * 0.5 + 0.85)
            if downtown.contains(Point(x, z)):
                # forward points toward the carriageway (-normal)
                lights.append({"x": round(x, 2), "z": round(z, 2), "fx": round(-nx, 3), "fz": round(-nz, 3), "color": rng.randrange(3)})

# Land triangles for the ground mesh.
crowd_candidates = []
crowd_rng = random.Random(7741)
for r in roads:
    if r["class"] not in ("primary", "secondary"):
        continue
    line = LineString(r["p"])
    for j, (px, pz, tx, tz) in enumerate(sample_line(line, 43.0, 6.0)):
        side = 1.0 if (j + len(r["name"])) % 2 == 0 else -1.0
        nx, nz = tz * side, -tx * side
        x, z = px + nx * (r["width"] * 0.5 + 1.24), pz + nz * (r["width"] * 0.5 + 1.24)
        if not downtown.buffer(-1.0).contains(Point(x, z)):
            continue
        crowd_candidates.append((x, z, tx, tz))
crowd_rng.shuffle(crowd_candidates)
crowds = []
for x, z, tx, tz in crowd_candidates:
    if len(crowds) >= 40:
        break
    if any(math.hypot(x - c["x"], z - c["z"]) < 55.0 for c in crowds):
        continue
    yaw = math.atan2(tx, tz) + (math.pi if crowd_rng.random() < 0.5 else 0.0)
    crowds.append({"x": round(x, 2), "z": round(z, 2), "yaw": round(yaw, 4), "v": crowd_rng.randrange(3)})

triangles = []
for tri in shape(downtown).geoms if hasattr(downtown, "geoms") else [downtown]:
    pass
for tri in shapely.ops.triangulate(downtown.simplify(1.2)):
    if not tri.is_empty and tri.area > 40.0 and downtown.covers(tri.representative_point()):
        triangles.append([[round(x, 2), round(z, 2)] for x, z in list(tri.exterior.coords)[:3]])

boundary_pts = [[round(x, 2), round(z, 2)] for x, z in list(downtown.exterior.coords)[:-1]]
burrard = max((r for r in roads if r["name"] == "Burrard Street"), key=lambda r: LineString(r["p"]).length)
spawn_line = LineString(burrard["p"])
spawn_pt = spawn_line.interpolate(0.5, normalized=True)
spawn_a = spawn_line.interpolate(max(0.0, spawn_line.length * 0.5 - 2.0))
spawn_b = spawn_line.interpolate(min(spawn_line.length, spawn_line.length * 0.5 + 2.0))
spawn_yaw = math.atan2(spawn_b.x - spawn_a.x, spawn_b.y - spawn_a.y)
payload = {
    "source": "OpenStreetMap contributors, ODbL 1.0; Downtown Vancouver relation 11674025",
    "origin": {"lat": LAT0, "lon": LON0},
    "size": [round(downtown.bounds[2] - downtown.bounds[0], 2), round(downtown.bounds[3] - downtown.bounds[1], 2)],
    "boundary": boundary_pts,
    "land_triangles": triangles,
    "roads": roads,
    "nodes": nodes,
    "edges": graph_edges,
    "intersections": intersections,
    "buildings": buildings,
    "props": props,
    "palms": palms,
    "lights": lights,
    "landmarks": landmarks,
    "crowds": crowds,
    "repair_bays": repair_bays,
    "spawn": {"x": round(spawn_pt.x, 2), "z": round(spawn_pt.y, 2), "yaw": round(spawn_yaw, 4)},
}
(OUT / "downtown_vancouver.json").write_text(json.dumps(payload, separators=(",", ":")), encoding="utf-8")
print("Vancouver map compiled", "size", payload["size"], "boundary", len(boundary_pts), "land_tri", len(triangles))
print("roads", len(roads), "nodes", len(nodes), "edges", len(graph_edges), "intersections", len(intersections))
print("buildings", len(buildings), "props", len(props), "palms", len(palms), "lights", len(lights), "parks", len(parks))
print("models", {i: sum(1 for b in buildings if b["m"] == i) for i in range(12)})
print("output bytes", (OUT / "downtown_vancouver.json").stat().st_size)

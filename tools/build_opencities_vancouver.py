#!/usr/bin/env python3
"""Build compact Godot-ready OpenCities Vancouver assets.

Reads OpenCities Vancouver source data and writes aligned binary batches + manifest.
Deterministic output. Uses shapely for polygon triangulation.
"""
from __future__ import annotations

import json, math, os, struct, hashlib, sys
from pathlib import Path
from collections import defaultdict

import shapely
from shapely.geometry import Polygon, MultiPolygon, Point, LineString, MultiLineString, GeometryCollection
from shapely.ops import unary_union, triangulate
from shapely import affinity
from shapely import constrained_delaunay_triangles

ROOT = Path(__file__).resolve().parents[1]
# Reference source (read-only)
OC_SRC = Path(os.environ.get('OPENCITIES_SRC', r'C:\Users\Windows\Documents\kart-racer-gd\work\overnight\opencities_src'))
VAN = OC_SRC / 'places' / 'ca' / 'vancouver'
ENGINE = OC_SRC / 'packages' / 'opencities' / 'src' / 'engine'
OUT_DIR = ROOT / 'assets' / 'maps' / 'opencities_vancouver'
DOCS_DIR = ROOT / 'docs' / 'overnight'
DOWNTOWN = ROOT / 'assets' / 'maps' / 'downtown_vancouver.json'

# Coordinate alignment (task spec)
LAT0 = 49.282975
LON0 = -123.118070
OC_LAT = 49.283
OC_LON = -123.119
KX = 111320.0 * math.cos(math.radians(LAT0))  # 72616.66858701072
KZ = 111320.0
OX = (OC_LON - LON0) * KX   # -67.53350178568517
OZ2 = (OC_LAT - LAT0) * KZ  # 2.783000000092386

# Vancouver style palette (from styles.ts)
WALLS = ['#6f929d','#c9b69a','#658d88','#789da8','#b56f61','#b9c2bd','#9a86a5','#c89b82']
ROOFS = ['#6a777d','#59666d','#7f8582','#706272']
TILES = ['#505b63','#495257','#765447']

# Facade codes
F_PUNCHED = 0
F_GLASS = 1
F_RIBBON = 2
F_PIERS = 3
F_PLANT = 4
F_PLAIN = 5
F_LIT = 6

BAY = [3.4, 1.9, 4.2, 2.8, 3.0, 3.0]  # indexed by facade code (punched,glass,ribbon,piers,plant,plain)

# parts LOOKS: [null, GLASS, RIBBON, PLAIN, PUNCHED]
LOOKS = [None, F_GLASS, F_RIBBON, F_PLAIN, F_PUNCHED]

# Model face kind -> facade code
MODEL_KIND = {
    'plain': F_PLAIN,
    'windows': F_PUNCHED,
    'glass': F_GLASS,
    'stone': F_PIERS,
    'bands': F_RIBBON,
    'lit': F_LIT,
}


def oc_to_game(xh: float, yh: float) -> tuple[float, float]:
    """OpenCities flat half-metre (east,north) -> game (x east, z south)."""
    return (xh / 2.0 + OX, -(yh / 2.0) - OZ2)


def model_corner_to_game(sum_x_dm: float, sum_y_dm: float, sum_z_dm_north: float) -> tuple[float, float, float]:
    """Model cumulative decimeters (east, up, north) -> game (x,y,z south)."""
    return (sum_x_dm / 10.0 + OX, sum_y_dm / 10.0, -(sum_z_dm_north / 10.0) - OZ2)


def hex_rgb(hexstr: str) -> tuple[float, float, float]:
    h = hexstr.lstrip('#')
    if len(h) != 6:
        return (-1.0, -1.0, -1.0)
    return (int(h[0:2], 16) / 255.0, int(h[2:4], 16) / 255.0, int(h[4:6], 16) / 255.0)


def clamp01(v: float) -> float:
    return 0.0 if v < 0.0 else (1.0 if v > 1.0 else v)


def roll_of(index: int, salt: float) -> float:
    x = math.sin(index * 12.9898 + salt * 78.233) * 43758.5453
    return x - math.floor(x)


def facade_of(height_m: float, roll: float, share: float = 1.0) -> int:
    # height_m is building height in metres. TS compares >60/>18 in same metre units.
    glass = 0.42 if height_m > 60 else (0.14 if height_m > 18 else 0.03)
    piers = 0.74 if height_m > 60 else (0.32 if height_m > 18 else 0.08)
    ribbon = 0.90 if height_m > 60 else (0.55 if height_m > 18 else 0.20)
    if share != 1.0:
        if roll < glass * share:
            roll = 0.0
        else:
            denom = (1.0 - glass * share)
            roll = glass + ((roll - glass * share) / denom) * (1.0 - glass) if denom != 0 else 1.0
    if roll < glass:
        return F_GLASS
    if roll < piers:
        return F_PIERS
    if roll < ribbon:
        return F_RIBBON
    return F_PUNCHED


def pick_wall_color(seed: float, facade: int) -> tuple[float, float, float]:
    idx = int(abs(seed)) % len(WALLS)
    idx = (idx + facade) % len(WALLS)
    return hex_rgb(WALLS[idx])


def pick_roof_color(seed: float) -> tuple[float, float, float]:
    idx = int(abs(seed)) % len(ROOFS)
    return hex_rgb(ROOFS[idx])


def norm3(x: float, y: float, z: float) -> tuple[float, float, float]:
    l = math.sqrt(x*x + y*y + z*z)
    if l < 1e-9:
        return (0.0, 1.0, 0.0)
    return (x/l, y/l, z/l)


def sub3(a,b):
    return (a[0]-b[0], a[1]-b[1], a[2]-b[2])


def cross3(a,b):
    return (a[1]*b[2]-a[2]*b[1], a[2]*b[0]-a[0]*b[2], a[0]*b[1]-a[1]*b[0])


def tri_normal(a,b,c):
    return norm3(*cross3(sub3(b,a), sub3(c,a)))


def vtx(px,py,pz, nx,ny,nz, u,v, cr,cg,cb, facade_code, seed, total_h):
    """Build one vertex tuple (16 floats)."""
    cr = clamp01(cr); cg = clamp01(cg); cb = clamp01(cb)
    a = float(facade_code) / 8.0
    return [float(px),float(py),float(pz),
            float(nx),float(ny),float(nz),
            float(u),float(v),
            float(cr),float(cg),float(cb),float(a),
            float(facade_code),float(seed % 97.0),float(total_h),1.0]


def emit_tri(out, va,vb,vc):
    out.extend(va); out.extend(vb); out.extend(vc)


def poly_area_2d(pts):
    a = 0.0
    for i in range(len(pts)):
        x1,y1 = pts[i]
        x2,y2 = pts[(i+1)%len(pts)]
        a += x1*y2 - x2*y1
    return a / 2.0


def centroid_2d(pts):
    # polygon centroid (simple average fallback for degenerate)
    n = len(pts)
    if n == 0:
        return (0.0,0.0)
    a = 0.0; cx = 0.0; cy = 0.0
    for i in range(n):
        x1,y1 = pts[i]
        x2,y2 = pts[(i+1)%n]
        cross = x1*y2 - x2*y1
        a += cross
        cx += (x1+x2)*cross
        cy += (y1+y2)*cross
    if abs(a) < 1e-9:
        return (sum(p[0] for p in pts)/n, sum(p[1] for p in pts)/n)
    a *= 0.5
    return (cx/(6*a), cy/(6*a))


def ring_points(flat):
    pts = []
    for i in range(0, len(flat), 2):
        pts.append((float(flat[i]), float(flat[i+1])))
    return pts


def ring_game_points(flat):
    # flat is half-meter east,north pairs
    pts = []
    for i in range(0, len(flat), 2):
        pts.append(oc_to_game(float(flat[i]), float(flat[i+1])))
    return pts


def safe_triangulate_polygon(poly: Polygon):
    """Return list of triangles (each 3 tuples (x,z)) in game coords."""
    tris = []
    if poly.is_empty:
        return tris
    # buffer(0) to fix self-intersections
    poly = poly.buffer(0)
    if poly.is_empty:
        return tris
    polys = [poly] if isinstance(poly, Polygon) else list(poly.geoms)
    for p in polys:
        if p.is_empty or p.area < 0.01:
            continue
        # try constrained delaunay
        try:
            tset = shapely.constrained_delaunay_triangles(p)
            geoms = list(tset.geoms) if hasattr(tset,'geoms') else [tset]
            for t in geoms:
                if t.is_empty or t.area < 0.001:
                    continue
                # keep triangles whose representative point is within polygon
                rp = t.representative_point()
                if p.contains(rp) or p.boundary.distance(rp) < 0.01:
                    coords = list(t.exterior.coords)[:3]
                    tris.append([(coords[0][0], coords[0][1]), (coords[1][0], coords[1][1]), (coords[2][0], coords[2][1])])
            if tris:
                continue
        except Exception:
            pass
        # fallback: shapely.triangulate + filter
        try:
            raw = triangulate(p)
            for t in raw:
                if t.is_empty or t.area < 0.001:
                    continue
                rp = t.representative_point()
                if p.contains(rp):
                    coords = list(t.exterior.coords)[:3]
                    tris.append([(coords[0][0], coords[0][1]), (coords[1][0], coords[1][1]), (coords[2][0], coords[2][1])])
            if tris:
                continue
        except Exception:
            pass
        # convex-safe fan fallback
        ext = list(p.exterior.coords)[:-1]
        if len(ext) >= 3:
            # check convexity roughly
            sign = 0
            convex = True
            for i in range(len(ext)):
                ax,ay = ext[i]
                bx,by = ext[(i+1)%len(ext)]
                cx,cy = ext[(i+2)%len(ext)]
                zc = (bx-ax)*(cy-ay) - (by-ay)*(cx-ax)
                if abs(zc) < 1e-9:
                    continue
                if sign == 0:
                    sign = 1 if zc > 0 else -1
                elif (zc > 0 and sign < 0) or (zc < 0 and sign > 0):
                    convex = False
                    break
            if convex:
                cxp = sum(x for x,y in ext)/len(ext)
                cyp = sum(y for x,y in ext)/len(ext)
                for i in range(len(ext)):
                    ax,ay = ext[i]
                    bx,by = ext[(i+1)%len(ext)]
                    tris.append([(cxp,cyp),(ax,ay),(bx,by)])
    return tris


def point_in_poly(x,z, poly: Polygon) -> bool:
    # shapely uses (x,y) - we pass (x,z)
    return poly.contains(Point(x,z))


def make_game_polygon_from_flat(flat):
    pts = ring_game_points(flat)
    if len(pts) < 3:
        return None
    try:
        p = Polygon(pts)
        if not p.is_valid:
            p = p.buffer(0)
        if p.is_empty:
            return None
        return p
    except Exception:
        return None


def bounds_of_verts(verts, stride=16):
    # verts is flat list of floats, stride 16
    if not verts:
        return [0,0,0],[0,0,0]
    xs = verts[0::stride]
    ys = verts[1::stride]
    zs = verts[2::stride]
    return [min(xs),min(ys),min(zs)], [max(xs),max(ys),max(zs)]


def bounds_of_xyz(verts, stride=3):
    if not verts:
        return [0,0,0],[0,0,0]
    xs = verts[0::stride]
    ys = verts[1::stride]
    zs = verts[2::stride]
    return [min(xs),min(ys),min(zs)], [max(xs),max(ys),max(zs)]


def emit_wall_quad(out, ax,az,bx,bz, base_y, top_y, facade, seed, total_h, color, bay_start, normal_sign):
    """Emit wall quad (2 tris) for edge a->b in game coords (x,z)."""
    dx = bx-ax
    dz = bz-az
    length = math.sqrt(dx*dx + dz*dz)
    if length < 0.01:
        return bay_start
    # normal from triangle winding: cross((dx,0,dz),(dx,H,dz)) = (-dz*H,0,dx*H)
    nx,ny,nz = norm3(-dz*normal_sign, 0.0, dx*normal_sign)

    bay = BAY[facade] if 0 <= facade < len(BAY) else 3.0
    whole = length > bay * 1.5
    bfrom = math.ceil(bay_start) if whole else bay_start
    bto = bfrom + (round(length / bay) if whole else (length / bay))

    cr,cg,cb = color
    if normal_sign >= 0:
        va0 = vtx(ax,base_y,az, nx,ny,nz, bfrom, 0.0, cr,cg,cb, facade, seed, total_h)
        vb0 = vtx(bx,base_y,bz, nx,ny,nz, bto,   0.0, cr,cg,cb, facade, seed, total_h)
        vb1 = vtx(bx,top_y,bz,  nx,ny,nz, bto,   top_y-base_y, cr,cg,cb, facade, seed, total_h)
        va1 = vtx(ax,top_y,az,  nx,ny,nz, bfrom, top_y-base_y, cr,cg,cb, facade, seed, total_h)
        emit_tri(out, va0,vb0,vb1)
        emit_tri(out, va0,vb1,va1)
    else:
        va0 = vtx(ax,base_y,az, nx,ny,nz, bfrom, 0.0, cr,cg,cb, facade, seed, total_h)
        vb0 = vtx(bx,base_y,bz, nx,ny,nz, bto,   0.0, cr,cg,cb, facade, seed, total_h)
        vb1 = vtx(bx,top_y,bz,  nx,ny,nz, bto,   top_y-base_y, cr,cg,cb, facade, seed, total_h)
        va1 = vtx(ax,top_y,az,  nx,ny,nz, bfrom, top_y-base_y, cr,cg,cb, facade, seed, total_h)
        emit_tri(out, va0,vb1,vb0)
        emit_tri(out, va0,va1,vb1)
    return bto


def ensure_outward_normals_for_ring(ring_xz):
    """Return sign multiplier for normal (-dz,dx) to point outward."""
    # compute signed area in XZ plane (x,z) where z is south
    # In standard math coords (x right, z down/south) signed area has opposite meaning.
    # Use centroid test.
    n = len(ring_xz)
    if n < 3:
        return 1.0
    cx = sum(p[0] for p in ring_xz)/n
    cz = sum(p[1] for p in ring_xz)/n
    # test first edge
    ax,az = ring_xz[0]
    bx,bz = ring_xz[1]
    dx = bx-ax; dz = bz-az
    mx = (ax+bx)/2; mz = (az+bz)/2
    # candidate normal (-dz, dx)
    # point slightly along normal
    pxp = mx + (-dz)*0.01
    pzp = mz + (dx)*0.01
    # should be farther from centroid than midpoint? or just on outside.
    # outside means dot(p - mid, p-mid from centroid) > 0
    # better: see if moving along normal goes away from centroid
    d0 = (mx-cx)*(mx-cx) + (mz-cz)*(mz-cz)
    d1 = (pxp-cx)*(pxp-cx) + (pzp-cz)*(pzp-cz)
    return 1.0 if d1 >= d0 else -1.0


def build_base_building(out, bld, building_index, default_kind=0):
    """Emit base building walls + flat roof. bld = [id, height, ...flat_ring]."""
    bid = bld[0]
    height_half = float(bld[1])
    ring_flat = bld[2:]
    if len(ring_flat) < 6:
        return 0
    ring_xz = ring_game_points(ring_flat)
    if len(ring_xz) < 3:
        return 0
    # remove duplicate closing point
    if len(ring_xz) > 1 and abs(ring_xz[0][0]-ring_xz[-1][0]) < 1e-6 and abs(ring_xz[0][1]-ring_xz[-1][1]) < 1e-6:
        ring_xz = ring_xz[:-1]
    if len(ring_xz) < 3:
        return 0
    height_m = height_half / 2.0
    if height_m <= 0.1:
        height_m = 3.0
    seed = (building_index * 7.31) % 97.0
    facade = facade_of(height_m, roll_of(building_index, 1), 1.0)
    wall_color = pick_wall_color(seed, facade)
    roof_color = pick_roof_color(seed)
    total_h = height_m
    nsign = ensure_outward_normals_for_ring(ring_xz)

    start_v = len(out) // 16
    # walls
    bays = 0.0
    n = len(ring_xz)
    for i in range(n):
        ax,az = ring_xz[i]
        bx,bz = ring_xz[(i+1)%n]
        bays = emit_wall_quad(out, ax,az,bx,bz, 0.0, height_m, facade, seed, total_h, wall_color, bays, nsign)

    # roof (flat)
    try:
        poly = Polygon(ring_xz)
        if not poly.is_valid:
            poly = poly.buffer(0)
        tris = safe_triangulate_polygon(poly)
        for tri in tris:
            # ensure upward normal winding
            a = (tri[0][0], height_m, tri[0][1])
            b = (tri[1][0], height_m, tri[1][1])
            c = (tri[2][0], height_m, tri[2][1])
            normal = tri_normal(a,b,c)
            # make sure normal points up
            if normal[1] < 0:
                a,b,c = a,c,b
                normal = ( -normal[0], -normal[1], -normal[2] )
            # if degenerate
            if abs(normal[0]) + abs(normal[1]) + abs(normal[2]) < 0.1:
                normal = (0.0,1.0,0.0)
            cr,cg,cb = roof_color
            va = vtx(a[0],a[1],a[2], normal[0],normal[1],normal[2], 0.0,-1.0, cr,cg,cb, facade, seed, total_h)
            vb = vtx(b[0],b[1],b[2], normal[0],normal[1],normal[2], 0.0,-1.0, cr,cg,cb, facade, seed, total_h)
            vc = vtx(c[0],c[1],c[2], normal[0],normal[1],normal[2], 0.0,-1.0, cr,cg,cb, facade, seed, total_h)
            emit_tri(out, va,vb,vc)
    except Exception:
        pass
    return (len(out)//16) - start_v


def emit_box(out, cx, cz, along_x, along_z, long_dim, deep_dim, base_y, top_y, facade, seed, total_h, color):
    """Emit an axis-aligned-in-local box as walls+roof (used for roof units etc)."""
    # along is a 2D direction (along_x, along_z) normalized
    # build 4 corners
    hx = along_x * long_dim / 2.0
    hz = along_z * long_dim / 2.0
    px = -along_z * deep_dim / 2.0
    pz = along_x * deep_dim / 2.0
    corners = [
        (cx - hx - px, cz - hz - pz),
        (cx + hx - px, cz + hz - pz),
        (cx + hx + px, cz + hz + pz),
        (cx - hx + px, cz - hz + pz),
    ]
    nsign = ensure_outward_normals_for_ring(corners)
    bays = 0.0
    for i in range(4):
        ax,az = corners[i]
        bx,bz = corners[(i+1)%4]
        bays = emit_wall_quad(out, ax,az,bx,bz, base_y, top_y, facade, seed, total_h, color, bays, nsign)
    # top
    cr,cg,cb = color
    a = (corners[0][0], top_y, corners[0][1])
    b = (corners[1][0], top_y, corners[1][1])
    c = (corners[2][0], top_y, corners[2][1])
    d = (corners[3][0], top_y, corners[3][1])
    for tri in [(a,b,c),(a,c,d)]:
        nrm = tri_normal(tri[0],tri[1],tri[2])
        if nrm[1] < 0:
            tri = (tri[0],tri[2],tri[1])
            nrm = (-nrm[0],-nrm[1],-nrm[2])
        va = vtx(tri[0][0],tri[0][1],tri[0][2], nrm[0],nrm[1],nrm[2], 0.0,-1.0, cr,cg,cb, facade, seed, total_h)
        vb = vtx(tri[1][0],tri[1][1],tri[1][2], nrm[0],nrm[1],nrm[2], 0.0,-1.0, cr,cg,cb, facade, seed, total_h)
        vc = vtx(tri[2][0],tri[2][1],tri[2][2], nrm[0],nrm[1],nrm[2], 0.0,-1.0, cr,cg,cb, facade, seed, total_h)
        emit_tri(out, va,vb,vc)


def part_roof_kind(roof):
    # OpenCities ROOF enum: point=1,dome=2,gable=3,slope=4,mansard=5 ; 0 means flat
    return int(roof)


def build_part(out, part, group_tops, known_kind_fn=None):
    """Emit one part. Returns vertex count."""
    if len(part) < 11:
        return 0
    top2 = float(part[0]); base2 = float(part[1]); roof = int(part[2]); rise2 = float(part[3])
    turn = float(part[4]); look = int(part[5])
    wall_color_hex = part[6] if isinstance(part[6], str) else ''
    roof_color_hex = part[7] if isinstance(part[7], str) else ''
    group = int(part[8])
    pid = part[9]
    ring_flat = part[10:]
    if len(ring_flat) < 6:
        return 0
    ring_xz = ring_game_points(ring_flat)
    if len(ring_xz) > 1 and abs(ring_xz[0][0]-ring_xz[-1][0]) < 1e-6 and abs(ring_xz[0][1]-ring_xz[-1][1]) < 1e-6:
        ring_xz = ring_xz[:-1]
    if len(ring_xz) < 3:
        return 0

    top = top2 / 2.0
    base = base2 / 2.0 if base2 else 0.0
    rise = rise2 / 2.0
    eaves = top - rise
    group_top = group_tops.get(group, top)

    guess = facade_of(group_top, roll_of(group, 5), 1.0)
    # from parts.ts:
    likely = F_PIERS if rise > 60 else (guess if guess != F_GLASS else (F_PUNCHED if group_top < 80 else (F_PIERS if wall_color_hex else guess)))
    facade = LOOKS[look] if (0 <= look < len(LOOKS) and LOOKS[look] is not None) else likely

    kind = known_kind_fn(pid) if known_kind_fn else 0
    seed = (group * 7.31) % 97.0
    total_h = top

    wall_rgb = hex_rgb(wall_color_hex) if wall_color_hex else pick_wall_color(seed, facade)
    if wall_rgb[0] < 0:
        wall_rgb = pick_wall_color(seed, facade)
    roof_rgb = hex_rgb(roof_color_hex) if roof_color_hex else (pick_wall_color(seed, facade) if roof else pick_roof_color(seed))
    if roof_rgb[0] < 0:
        roof_rgb = pick_roof_color(seed) if not roof else pick_wall_color(seed, facade)

    start_v = len(out) // 16
    nsign = ensure_outward_normals_for_ring(ring_xz)
    n = len(ring_xz)

    # compute along/across for gable/point
    along = (1.0,0.0)
    longest = 0.0
    for i in range(n):
        ax,az = ring_xz[i]
        bx,bz = ring_xz[(i+1)%n]
        dx,dy = bx-ax, bz-az
        l = math.sqrt(dx*dx+dy*dy)
        if l > longest:
            longest = l
            along = (dx/l, dy/l) if l > 0 else (1.0,0.0)
    across = (-along[1], along[0])

    def reach(axis):
        vals = [p[0]*axis[0] + p[1]*axis[1] for p in ring_xz]
        return (min(vals), max(vals))

    # (gable axis handled in roof branch)

    # upTo function and roof geometry
    def up_default(p):
        return eaves

    def emit_roof_tri(a,b,c, color_rgb, facade_code, use_wall_uv=False):
        # a,b,c are (x,y_up,z)
        nrm = tri_normal(a,b,c)
        if nrm[1] < -0.2 and not use_wall_uv:
            # roof facing down? flip
            a,b,c = a,c,b
            nrm = (-nrm[0],-nrm[1],-nrm[2])
        # for sloped roof faces that are steep walls (use_wall_uv) keep normal as is
        cr,cg,cb = color_rgb
        # UVs
        if use_wall_uv:
            # wall-like: u along wall direction, v is height
            side = math.sqrt(nrm[0]*nrm[0] + nrm[2]*nrm[2]) or 1.0
            def uv(p):
                return ((p[0]*(-nrm[2]) - p[2]*nrm[0]) / side / (BAY[facade_code] if 0 <= facade_code < len(BAY) else 3.0),
                        max(0.0, p[1]-base))
        else:
            def uv(p):
                return (0.0, -1.0)
        va = vtx(a[0],a[1],a[2], nrm[0],nrm[1],nrm[2], *uv(a), cr,cg,cb, facade_code, seed, total_h)
        vb = vtx(b[0],b[1],b[2], nrm[0],nrm[1],nrm[2], *uv(b), cr,cg,cb, facade_code, seed, total_h)
        vc = vtx(c[0],c[1],c[2], nrm[0],nrm[1],nrm[2], *uv(c), cr,cg,cb, facade_code, seed, total_h)
        emit_tri(out, va,vb,vc)

    def cover(points_xz, up_fn):
        if len(points_xz) < 3:
            return
        poly = Polygon(points_xz)
        if not poly.is_valid:
            poly = poly.buffer(0)
        tris = safe_triangulate_polygon(poly)
        for tri in tris:
            a = (tri[0][0], up_fn((tri[0][0],tri[0][1])), tri[0][1])
            b = (tri[1][0], up_fn((tri[1][0],tri[1][1])), tri[1][1])
            c = (tri[2][0], up_fn((tri[2][0],tri[2][1])), tri[2][1])
            emit_roof_tri(a,b,c, roof_rgb, facade, False)

    # roof-specific
    upTo = up_default
    outline = ring_xz
    if roof == 4: # slope
        bearing = (turn * math.pi) / 180.0
        down = (math.sin(bearing), math.cos(bearing))
        vals = [p[0]*down[0] + p[1]*down[1] for p in ring_xz]
        lo, hi = min(vals), max(vals)
        span = (hi-lo) if abs(hi-lo) > 1e-6 else 1.0
        def upTo(p):
            return eaves + (rise * (hi - (p[0]*down[0]+p[1]*down[1]))) / span
        cover(ring_xz, upTo)
    elif roof == 3: # gable
        # recompute axes properly
        along2 = (1.0,0.0); longest2=0.0
        for i in range(n):
            ax,az = ring_xz[i]; bx,bz = ring_xz[(i+1)%n]
            dx,dy = bx-ax,bz-az; l=math.sqrt(dx*dx+dy*dy)
            if l>longest2: longest2=l; along2=(dx/l,dy/l) if l>0 else (1.0,0.0)
        across2 = (-along2[1], along2[0])
        # swap condition from TS
        loA,hiA = min(p[0]*across2[0]+p[1]*across2[1] for p in ring_xz), max(p[0]*across2[0]+p[1]*across2[1] for p in ring_xz)
        loB,hiB = min(p[0]*along2[0]+p[1]*along2[1] for p in ring_xz), max(p[0]*along2[0]+p[1]*along2[1] for p in ring_xz)
        cond1 = (hiA-loA) > (hiB-loB)
        cond2 = (int(turn) == 1)
        if cond1 != cond2:
            along2, across2 = across2, (-along2[1], along2[0])
        loA,hiA = min(p[0]*across2[0]+p[1]*across2[1] for p in ring_xz), max(p[0]*across2[0]+p[1]*across2[1] for p in ring_xz)
        ridge = (loA+hiA)/2.0
        half = ((hiA-loA)/2.0) or 1.0
        def off(p, across2=across2, ridge=ridge):
            return p[0]*across2[0] + p[1]*across2[1] - ridge
        def upTo_gable(p, eaves=eaves, rise=rise, half=half, across2=across2, ridge=ridge):
            return eaves + rise * (1.0 - min(1.0, abs((p[0]*across2[0] + p[1]*across2[1] - ridge))/half))
        # split outline at ridge crossings
        outline2 = []
        for i in range(n):
            a = ring_xz[i]; b = ring_xz[(i+1)%n]
            outline2.append(a)
            pa = off(a); pb = off(b)
            if pa*pb < -1e-6:
                t = pa/(pa-pb)
                outline2.append((a[0] + (b[0]-a[0])*t, a[1] + (b[1]-a[1])*t))
        outline = outline2
        upTo = upTo_gable
        for sgn in (1,-1):
            seq = [p for p in outline if off(p)*sgn > -1e-3]
            if len(seq) >= 3:
                cover(seq, upTo_gable)
    elif roof == 1: # point / hip
        l0,l1 = reach(along)
        w0,w1 = reach(across)
        long_span = (l1-l0)/2.0
        wide_span = (w1-w0)/2.0
        ridge = (long_span - wide_span) if long_span > wide_span*1.4 else 0.0
        def tip(p):
            # emit_roof_tri expects (x, y_up, z); top must be the Y ordinate.
            if not ridge:
                # centroid
                cx = sum(pt[0] for pt in ring_xz)/n
                cz = sum(pt[1] for pt in ring_xz)/n
                return (cx,top,cz)
            pd = p[0]*along[0] + p[1]*along[1]
            mid_l = (l0+l1)/2.0
            clamped = max(-ridge, min(ridge, pd - mid_l))
            qx = along[0]*(mid_l + clamped) + across[0]*((w0+w1)/2.0)
            qz = along[1]*(mid_l + clamped) + across[1]*((w0+w1)/2.0)
            return (qx,top,qz)
        for i in range(n):
            a = ring_xz[i]; b = ring_xz[(i+1)%n]
            ta = tip(a); tb = tip(b)
            emit_roof_tri((a[0],eaves,a[1]), (b[0],eaves,b[1]), (tb[0],tb[1],tb[2]), roof_rgb, facade, False)
            emit_roof_tri((a[0],eaves,a[1]), (tb[0],tb[1],tb[2]), (ta[0],ta[1],ta[2]), roof_rgb, facade, False)
        upTo = lambda p: eaves # walls go to eaves
        outline = ring_xz
    elif roof == 2: # dome
        cx = sum(p[0] for p in ring_xz)/n
        cz = sum(p[1] for p in ring_xz)/n
        def at(p,k):
            t = (k/7.0) * (math.pi/2.0)
            qx = cx + (p[0]-cx)*math.cos(t)
            qz = cz + (p[1]-cz)*math.cos(t)
            return (qx, eaves + rise*math.sin(t), qz)
        for k in range(7):
            for i in range(n):
                a = ring_xz[i]; b = ring_xz[(i+1)%n]
                emit_roof_tri(at(a,k), at(b,k), at(b,k+1), roof_rgb, facade, False)
                emit_roof_tri(at(a,k), at(b,k+1), at(a,k+1), roof_rgb, facade, False)
        upTo = lambda p: eaves
    elif roof == 5:
        # mansard not needed in Vancouver; fallback to flat
        roof = 0
    if roof == 0:
        # flat roof: TS uses deck = top-1 when top-base>6 and longest>9 and facade != plain else top
        deck = top-1.0 if (top-base > 6 and longest > 9 and facade != F_PLAIN) else top
        # but task says "flat roof/top at height"; using deck is closer to OC. Use deck for roof surface.
        poly = Polygon(ring_xz)
        if not poly.is_valid:
            poly = poly.buffer(0)
        tris = safe_triangulate_polygon(poly)
        for tri in tris:
            a = (tri[0][0], deck, tri[0][1])
            b = (tri[1][0], deck, tri[1][1])
            c = (tri[2][0], deck, tri[2][1])
            nrm = tri_normal(a,b,c)
            if nrm[1] < 0:
                a,b,c = a,c,b
                nrm = (-nrm[0],-nrm[1],-nrm[2])
            cr,cg,cb = roof_rgb
            va = vtx(a[0],a[1],a[2], nrm[0],nrm[1],nrm[2], 0.0,-1.0, cr,cg,cb, facade, seed, total_h)
            vb = vtx(b[0],b[1],b[2], nrm[0],nrm[1],nrm[2], 0.0,-1.0, cr,cg,cb, facade, seed, total_h)
            vc = vtx(c[0],c[1],c[2], nrm[0],nrm[1],nrm[2], 0.0,-1.0, cr,cg,cb, facade, seed, total_h)
            emit_tri(out, va,vb,vc)
        upTo = lambda p: deck
        outline = ring_xz

    # walls
    bays = 0.0
    for i in range(len(outline)):
        a = outline[i]
        b = outline[(i+1)%len(outline)]
        ax,az = a; bx,bz = b
        dx = bx-ax; dz = bz-az
        length = math.sqrt(dx*dx+dz*dz)
        if length < 0.01:
            continue
        ha = upTo(a)
        hb = upTo(b)
        bay = BAY[facade] if 0 <= facade < len(BAY) else 3.0
        whole = length > bay * 1.5
        bfrom = math.ceil(bays) if whole else bays
        bto = bfrom + (round(length / bay) if whole else (length / bay))
        # normal
        nrm_sign = nsign
        nx,ny,nz = norm3(-dz*nrm_sign, 0.0, dx*nrm_sign)
        cr,cg,cb = wall_rgb
        # quad a_base, b_base, b_top, a_top (but top may differ ha/hb)
        if nrm_sign >= 0:
            va0 = vtx(ax,base,az, nx,ny,nz, bfrom, 0.0, cr,cg,cb, facade, seed, total_h)
            vb0 = vtx(bx,base,bz, nx,ny,nz, bto,   0.0, cr,cg,cb, facade, seed, total_h)
            vb1 = vtx(bx,hb,  bz, nx,ny,nz, bto,   hb-base, cr,cg,cb, facade, seed, total_h)
            va1 = vtx(ax,ha,  az, nx,ny,nz, bfrom, ha-base, cr,cg,cb, facade, seed, total_h)
            emit_tri(out, va0,vb0,vb1)
            emit_tri(out, va0,vb1,va1)
        else:
            va0 = vtx(ax,base,az, nx,ny,nz, bfrom, 0.0, cr,cg,cb, facade, seed, total_h)
            vb0 = vtx(bx,base,bz, nx,ny,nz, bto,   0.0, cr,cg,cb, facade, seed, total_h)
            vb1 = vtx(bx,hb,  bz, nx,ny,nz, bto,   hb-base, cr,cg,cb, facade, seed, total_h)
            va1 = vtx(ax,ha,  az, nx,ny,nz, bfrom, ha-base, cr,cg,cb, facade, seed, total_h)
            emit_tri(out, va0,vb1,vb0)
            emit_tri(out, va0,va1,vb1)
        bays = bto

    return (len(out)//16) - start_v


def build_model(out, model, model_index):
    """Emit one model. Returns vertex count."""
    corners_raw = model.get('corners', [])
    faces = model.get('faces', [])
    foot_dm = float(model.get('foot', 0))
    if not corners_raw or not faces:
        return 0
    # decode corners
    pts = []
    sx=sy=sz=0.0
    for i in range(0, len(corners_raw), 3):
        sx += float(corners_raw[i])
        sy += float(corners_raw[i+1]) if i+1 < len(corners_raw) else 0.0
        sz += float(corners_raw[i+2]) if i+2 < len(corners_raw) else 0.0
        x,y,z = model_corner_to_game(sx,sy,sz)
        pts.append((x,y,z))
    if not pts:
        return 0
    street = foot_dm / 10.0
    tall = max((p[1] for p in pts), default=0.0) - street
    if tall < 0.5:
        tall = max((p[1] for p in pts), default=1.0)
    seed = 11 + (model_index % 89)
    start_v = len(out)//16

    # precompute per-triangle normals per face and also accumulate per-vertex for smoothing
    # collect all triangles with their face info
    # For smoothing: accumulate normal per vertex index when gentle
    GENTLE = math.cos((38 * math.pi) / 180.0)
    vert_norm_accum = [(0.0,0.0,0.0)] * len(pts)
    tri_normals = []  # list per face of list of triangle normals
    face_tris = []    # list per face of list of (i0,i1,i2)
    for face in faces:
        if not face or len(face) < 5:
            tri_normals.append([])
            face_tris.append([])
            continue
        indices = face[2:]
        tnorms = []
        tris = []
        for i in range(0, len(indices), 3):
            if i+2 >= len(indices):
                break
            i0,i1,i2 = int(indices[i]), int(indices[i+1]), int(indices[i+2])
            if i0>=len(pts) or i1>=len(pts) or i2>=len(pts) or i0<0 or i1<0 or i2<0:
                tnorms.append((0.0,1.0,0.0))
                tris.append((i0,i1,i2))
                continue
            nrm = cross3(sub3(pts[i1], pts[i0]), sub3(pts[i2], pts[i0]))
            tnorms.append(nrm)  # not normalized yet
            tris.append((i0,i1,i2))
        tri_normals.append(tnorms)
        face_tris.append(tris)
        # accumulate for smoothing
        for t, (i0,i1,i2) in zip(tnorms, tris):
            tl = math.sqrt(t[0]*t[0]+t[1]*t[1]+t[2]*t[2])
            if tl < 1e-9:
                continue
            for vi in (i0,i1,i2):
                if 0 <= vi < len(vert_norm_accum):
                    a = vert_norm_accum[vi]
                    vert_norm_accum[vi] = (a[0]+t[0], a[1]+t[1], a[2]+t[2])

    # emit
    for fi, face in enumerate(faces):
        if not face or len(face) < 5:
            continue
        color_hex = face[0] if isinstance(face[0], str) else ''
        kind = face[1] if isinstance(face[1], str) else 'plain'
        facade = MODEL_KIND.get(kind, F_PLAIN)
        color_rgb = hex_rgb(color_hex) if color_hex else pick_wall_color(seed + fi*3, facade)
        if color_rgb[0] < 0:
            color_rgb = pick_wall_color(seed + fi*3, facade)
        tris = face_tris[fi]
        tnorms = tri_normals[fi]
        for ti, (i0,i1,i2) in enumerate(tris):
            if i0>=len(pts) or i1>=len(pts) or i2>=len(pts) or i0<0 or i1<0 or i2<0:
                continue
            raw_n = tnorms[ti]
            nl = math.sqrt(raw_n[0]*raw_n[0]+raw_n[1]*raw_n[1]+raw_n[2]*raw_n[2])
            if nl < 1e-9:
                continue
            n_unit = (raw_n[0]/nl, raw_n[1]/nl, raw_n[2]/nl)
            for vi in (i0,i1,i2):
                p = pts[vi]
                # smooth normal: average accumulated normals that are gentle relative to this face
                acc = vert_norm_accum[vi]
                al = math.sqrt(acc[0]*acc[0]+acc[1]*acc[1]+acc[2]*acc[2])
                if al > 1e-9:
                    s_norm = (acc[0]/al, acc[1]/al, acc[2]/al)
                    # check gentleness against face normal
                    dot = s_norm[0]*n_unit[0] + s_norm[1]*n_unit[1] + s_norm[2]*n_unit[2]
                    use_n = s_norm if dot > GENTLE else n_unit
                else:
                    use_n = n_unit
                up = use_n[1]
                # UV
                if up > 0.25:
                    u,vv = 0.0, -1.0
                else:
                    side = max(0.2, math.sqrt(use_n[0]*use_n[0] + use_n[2]*use_n[2]))
                    u = (p[0]*use_n[2] - p[2]*use_n[0]) / side / (BAY[facade] if 0 <= facade < len(BAY) else 3.0)
                    vv = max(0.0, p[1] - street)
                # roof color rule: if flat roof over windows, use palette? TS: const color = up > 0.95 && facade < FACADE.plain ? [-1,-1,-1] : tint;
                # task says "color/height rules from models.ts" and "rgb is final facade/roof paint colour..."
                if up > 0.95 and facade < F_PLAIN:
                    # use roof-ish palette color deterministically
                    cr,cg,cb = pick_roof_color(seed + fi)
                else:
                    cr,cg,cb = color_rgb
                # height: tall
                total_h = tall
                out_v = vtx(p[0],p[1],p[2], use_n[0],use_n[1],use_n[2], u,vv, cr,cg,cb, facade, seed, total_h)
                out.extend(out_v)
    return (len(out)//16) - start_v


def road_class(width_m):
    # width_m is full width in meters
    if width_m >= 18.0: return 0
    if width_m >= 14.0: return 1
    if width_m >= 11.0: return 2
    if width_m >= 8.0: return 3
    return 4


def build_roads(scene_roads):
    out = []  # 7 floats per vertex
    total_tris = 0
    for road in scene_roads:
        if not road or len(road) < 5:
            continue
        # OpenCities roadGeometry consumes road[0] directly as full width in
        # metres (only the point pairs are half-metres). Dividing it again
        # produced half-width carriageways with no lanes.
        width_m = float(road[0])
        if width_m < 2.0:
            width_m = 2.0
        half = width_m / 2.0
        cls = road_class(width_m)
        # points
        pts = []
        for i in range(1, len(road), 2):
            if i+1 >= len(road):
                break
            x,z = oc_to_game(float(road[i]), float(road[i+1]))
            pts.append((x,z))
        # remove consecutive duplicates
        clean = []
        for p in pts:
            if not clean or (abs(p[0]-clean[-1][0])>0.01 or abs(p[1]-clean[-1][1])>0.01):
                clean.append(p)
        pts = clean
        if len(pts) < 2:
            continue
        cum = 0.0
        for i in range(len(pts)-1):
            ax,az = pts[i]
            bx,bz = pts[i+1]
            dx = bx-ax; dz = bz-az
            seg_len = math.sqrt(dx*dx+dz*dz)
            if seg_len < 0.05:
                continue
            inv = 1.0/seg_len
            along_x, along_z = dx*inv, dz*inv
            side_x, side_z = -along_z, along_x  # perpendicular
            ext = 0.23 * width_m
            # extend ends for overlap
            a0x = ax - along_x*ext; a0z = az - along_z*ext
            b0x = bx + along_x*ext; b0z = bz + along_z*ext
            # quad corners
            p00 = (a0x - side_x*half, 0.083, a0z - side_z*half)
            p10 = (b0x - side_x*half, 0.083, b0z - side_z*half)
            p11 = (b0x + side_x*half, 0.083, b0z + side_z*half)
            p01 = (a0x + side_x*half, 0.083, a0z + side_z*half)
            u0 = -half; u1 = half
            v0 = cum - ext
            v1 = cum + seg_len + ext
            # two triangles p00,p10,p11 and p00,p11,p01
            def emit(px,py,pz,u,v):
                out.extend([float(px),float(py),float(pz), float(u),float(v), float(half), float(cls)])
            emit(*p00,u0,v0); emit(*p10,u0,v1); emit(*p11,u1,v1)
            emit(*p00,u0,v0); emit(*p11,u1,v1); emit(*p01,u1,v0)
            total_tris += 2
            cum += seg_len
    return out, total_tris


def build_ground_polys(polys, y):
    """Build pos-only float32 triangles for a list of flat half-meter polygons."""
    out = []
    total_tris = 0
    for flat in polys:
        if not flat or len(flat) < 6:
            continue
        pts = ring_game_points(flat)
        # clean duplicates
        clean = []
        for p in pts:
            if not clean or (abs(p[0]-clean[-1][0])>1e-6 or abs(p[1]-clean[-1][1])>1e-6):
                clean.append(p)
        if len(clean) > 1 and abs(clean[0][0]-clean[-1][0])<1e-6 and abs(clean[0][1]-clean[-1][1])<1e-6:
            clean = clean[:-1]
        if len(clean) < 3:
            continue
        try:
            poly = Polygon(clean)
            if not poly.is_valid:
                poly = poly.buffer(0)
            if poly.is_empty:
                continue
            tris = safe_triangulate_polygon(poly)
            for tri in tris:
                for px,pz in tri:
                    out.extend([float(px), float(y), float(pz)])
                total_tris += 1
        except Exception:
            continue
    return out, total_tris


def build_ground_union(polys):
    """Union half-metre source polygons after conversion to game metres."""
    shapes = []
    for flat in polys:
        if not flat or len(flat) < 6:
            continue
        clean = ring_game_points(flat)
        if len(clean) > 1 and abs(clean[0][0]-clean[-1][0]) < 1e-6 and abs(clean[0][1]-clean[-1][1]) < 1e-6:
            clean = clean[:-1]
        if len(clean) < 3:
            continue
        try:
            poly = Polygon(clean)
            if not poly.is_valid:
                poly = poly.buffer(0)
            if not poly.is_empty:
                shapes.append(poly)
        except Exception:
            continue
    return unary_union(shapes) if shapes else GeometryCollection()


def triangulate_visible_ground(geom, y):
    """Triangulate an already-disjoint ground layer (respecting holes)."""
    out = []
    tris = 0
    if geom is None or geom.is_empty:
        return out, tris
    try:
        tset = constrained_delaunay_triangles(geom)
        candidates = list(tset.geoms) if hasattr(tset, 'geoms') else [tset]
    except Exception:
        candidates = []
    for tri in candidates:
        if tri.is_empty or tri.area < 0.001:
            continue
        rp = tri.representative_point()
        if not (geom.contains(rp) or geom.boundary.distance(rp) < 0.02):
            continue
        coords = list(tri.exterior.coords)[:3]
        if len(coords) < 3:
            continue
        for px, pz in coords:
            out.extend([float(px), float(y), float(pz)])
        tris += 1
    return out, tris


def build_trees(trees_bin_path: Path, boundary_poly: Polygon, buffer_m: float = 300.0):
    data = trees_bin_path.read_bytes()
    n = len(data) // 6
    kept = []  # (x,z,scale,variant)
    buf = boundary_poly.buffer(buffer_m)
    for i in range(n):
        east_half, north_half, scale_tenth = struct.unpack_from('<hhh', data, i*6)
        x,z = oc_to_game(float(east_half), float(north_half))
        if not buf.contains(Point(x,z)):
            continue
        scale = float(scale_tenth) / 10.0
        # deterministic variant hash
        h = ((int(round(x*100)) * 73856093) ^ (int(round(z*100)) * 19349663) ^ (i * 83492791)) & 0xFFFFFFFF
        m = h % 100
        if m < 25:
            variant = 0  # palm-like
        elif m < 75:
            variant = 1  # broadleaf
        else:
            variant = 2  # conifer
        kept.append((x,z,scale,float(variant)))
    out = []
    for x,z,scale,variant in kept:
        out.extend([float(x),float(z),float(scale),float(variant)])
    # bounds
    xs = [t[0] for t in kept]
    zs = [t[1] for t in kept]
    bounds = {
        'min_x': min(xs) if xs else 0, 'max_x': max(xs) if xs else 0,
        'min_z': min(zs) if zs else 0, 'max_z': max(zs) if zs else 0,
        'min_scale': min((t[2] for t in kept), default=0),
        'max_scale': max((t[2] for t in kept), default=0),
    }
    # variant counts
    vc = {0:0,1:0,2:0}
    for t in kept: vc[int(t[3])] += 1
    return out, len(kept), bounds, vc

def chunk_name(prefix, cx, cz, size):
    # stable chunk naming by grid index
    ix = int(math.floor(cx / size))
    iz = int(math.floor(cz / size))
    return prefix + '_' + str(ix) + '_' + str(iz)


def bbox_of_flat16(verts):
    if not verts:
        return [0.0,0.0,0.0],[0.0,0.0,0.0]
    xs=[]; ys=[]; zs=[]
    for i in range(0, len(verts), 16):
        xs.append(verts[i]); ys.append(verts[i+1]); zs.append(verts[i+2])
    return [min(xs),min(ys),min(zs)], [max(xs),max(ys),max(zs)]


def bbox_of_flat3(verts):
    if not verts:
        return [0.0,0.0,0.0],[0.0,0.0,0.0]
    xs=[]; ys=[]; zs=[]
    for i in range(0, len(verts), 3):
        xs.append(verts[i]); ys.append(verts[i+1]); zs.append(verts[i+2])
    return [min(xs),min(ys),min(zs)], [max(xs),max(ys),max(zs)]


def write_f32(path: Path, floats):
    arr = struct.pack('<' + 'f'*len(floats), *floats) if floats else b''
    path.write_bytes(arr)
    return len(arr)


def sha256(path: Path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def simplify_footprint_convex_or_box(ring_xz):
    # convex hull
    try:
        poly = Polygon(ring_xz).convex_hull
        if poly.is_empty:
            return ring_xz
        if isinstance(poly, Polygon):
            coords = list(poly.exterior.coords)[:-1]
            if len(coords) >= 3:
                return [(float(x),float(z)) for x,z in coords]
    except Exception:
        pass
    # oriented box fallback
    try:
        mrr = Polygon(ring_xz).minimum_rotated_rectangle
        coords = list(mrr.exterior.coords)[:-1]
        if len(coords) >= 3:
            return [(float(x),float(z)) for x,z in coords]
    except Exception:
        pass
    # bbox
    xs=[p[0] for p in ring_xz]; zs=[p[1] for p in ring_xz]
    return [(min(xs),min(zs)),(max(xs),min(zs)),(max(xs),max(zs)),(min(xs),max(zs))]


def main():
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    DOCS_DIR.mkdir(parents=True, exist_ok=True)

    # Load inputs
    downtown = json.loads(DOWNTOWN.read_text(encoding='utf-8'))
    boundary_pts = [(float(p[0]), float(p[1])) for p in downtown['boundary']]
    boundary_poly = Polygon(boundary_pts)
    if not boundary_poly.is_valid:
        boundary_poly = boundary_poly.buffer(0)

    scene = json.loads((VAN / 'scene.json').read_text(encoding='utf-8'))
    place = json.loads((VAN / 'place.json').read_text(encoding='utf-8'))

    buildings = scene.get('buildings', [])
    parts = scene.get('parts', [])
    models = scene.get('models', [])
    roads = scene.get('roads', [])
    land = scene.get('land', [])
    water = scene.get('water', [])
    piers = scene.get('piers', [])
    green = scene.get('green', [])
    islands = scene.get('islands', [])

    near_buf = boundary_poly.buffer(500.0)
    far_origin_radius = 3200.0

    # The gameplay landmarks for Harbour Centre, Marine Building, Rogers Arena,
    # Central Library, Art Gallery and the Steam Clock are authored as layered
    # neon hero meshes. Clear OpenCities geometry out of their footprints and
    # plazas so both sets never interpenetrate or occlude the landmark camera.
    landmark_zones = [
        ('harbour_centre', Point(447.16, -187.07), 24.0),
        ('marine_building', Point(70.54, -499.95), 16.0),
        ('rogers_arena', Point(662.87, 560.22), 36.0),
        ('central_library', Point(215.67, 367.66), 32.0),
        ('art_gallery', Point(-185.52, 13.88), 15.0),
        ('steam_clock', Point(666.62, -155.81), 8.5),
    ]
    # A 36 m northwest approach to Harbour Centre keeps the landmark's spire
    # visible from the fixed gallery/holdout camera and the neighbourhood
    # forecourt instead of hiding it behind two unrelated high-rise slabs.
    landmark_sightlines = [
        (LineString([Point(357.16, -67.07), Point(447.16, -187.07)]), 18.0),
    ]
    def in_landmark_clearance(ring_xz):
        try:
            shape = Polygon(ring_xz).buffer(0)
        except Exception:
            return False
        if shape.is_empty:
            return False
        if any(shape.distance(zone) < radius for _, zone, radius in landmark_zones):
            return True
        return any(shape.distance(line) < width for line, width in landmark_sightlines)

    excluded_part_groups = set()
    for p in parts:
        if len(p) < 18:
            continue
        try:
            if in_landmark_clearance(ring_game_points(p[10:])):
                excluded_part_groups.add(int(p[8]))
        except Exception:
            pass

    # Precompute part ids for dedupe (base buildings replaced by parts)
    part_ids = set()
    for p in parts:
        if len(p) > 9:
            part_ids.add(p[9])

    # group tops for parts
    group_tops = {}
    for p in parts:
        if len(p) > 8:
            g = int(p[8]); top = float(p[0]) / 2.0
            group_tops[g] = max(group_tops.get(g, 0.0), top)

    # --- Buildings selection ---
    near_buildings = []  # (building_index, bld, cx, cz)
    far_buildings = []   # (building_index, bld, cx, cz)
    near_base_skipped_as_part = 0
    near_base_skipped_landmark = 0
    for i, b in enumerate(buildings):
        if len(b) < 6:
            continue
        ring_flat = b[2:]
        ring_xz = ring_game_points(ring_flat)
        if len(ring_xz) < 3:
            continue
        cx = sum(p[0] for p in ring_xz)/len(ring_xz)
        cz = sum(p[1] for p in ring_xz)/len(ring_xz)
        in_near = near_buf.contains(Point(cx,cz))
        if in_near:
            if in_landmark_clearance(ring_xz):
                near_base_skipped_landmark += 1
                continue
            # skip base building if replaced by part id (avoid obvious double)
            if b[0] in part_ids:
                near_base_skipped_as_part += 1
                continue
            near_buildings.append((i,b,cx,cz))
        else:
            # far: within 3200m of current origin
            if math.sqrt(cx*cx + cz*cz) <= far_origin_radius:
                far_buildings.append((i,b,cx,cz))

    # Parts selection (near only)
    near_parts = []
    for p in parts:
        if len(p) < 11:
            continue
        ring_flat = p[10:]
        ring_xz = ring_game_points(ring_flat)
        if len(ring_xz) < 3:
            continue
        cx = sum(p[0] for p in ring_xz)/len(ring_xz)
        cz = sum(p[1] for p in ring_xz)/len(ring_xz)
        if near_buf.contains(Point(cx,cz)):
            if int(p[8]) in excluded_part_groups or in_landmark_clearance(ring_xz):
                continue
            near_parts.append((p,cx,cz))

    # Models selection
    near_models = []
    model_buf = boundary_poly.buffer(1400.0)
    for mi, m in enumerate(models):
        corners_raw = m.get('corners', [])
        if len(corners_raw) < 3:
            continue
        sx=sy=sz=0.0
        xs=[]; zs=[]
        for k in range(0, len(corners_raw), 3):
            sx += float(corners_raw[k])
            sy += float(corners_raw[k+1]) if k+1 < len(corners_raw) else 0.0
            sz += float(corners_raw[k+2]) if k+2 < len(corners_raw) else 0.0
            x,y,z = model_corner_to_game(sx,sy,sz)
            xs.append(x); zs.append(z)
        if not xs:
            continue
        cx = sum(xs)/len(xs)
        cz = sum(zs)/len(zs)
        if model_buf.contains(Point(cx,cz)):
            near_models.append((mi,m,cx,cz))

    # --- Build near chunks (384m) ---
    near_chunks = defaultdict(list)  # name -> verts list

    def add_near_verts(cx,cz, verts, prefix='near'):
        name = chunk_name(prefix, cx, cz, 384)
        near_chunks[name].extend(verts)

    near_base_tris = 0
    near_part_tris = 0
    near_model_tris = 0

    for i,b,cx,cz in near_buildings:
        out = []
        build_base_building(out, b, i)
        if out:
            add_near_verts(cx,cz,out,'near')
            near_base_tris += len(out)//(16*3)

    for p,cx,cz in near_parts:
        out = []
        build_part(out, p, group_tops)
        if out:
            add_near_verts(cx,cz,out,'near')
            near_part_tris += len(out)//(16*3)

    for mi,m,cx,cz in near_models:
        out = []
        build_model(out, m, mi)
        if out:
            add_near_verts(cx,cz,out,'near')
            near_model_tris += len(out)//(16*3)

    # --- Build far chunks (640m) ---
    far_chunks = defaultdict(list)
    def add_far_verts(cx,cz, verts):
        name = chunk_name('far', cx, cz, 640)
        far_chunks[name].extend(verts)

    far_tris = 0
    for i,b,cx,cz in far_buildings:
        ring_flat = b[2:]
        ring_xz = ring_game_points(ring_flat)
        if len(ring_xz) < 3:
            continue
        simp = simplify_footprint_convex_or_box(ring_xz)
        height_m = float(b[1]) / 2.0
        if height_m <= 0.1: height_m = 3.0
        seed = (i * 7.31) % 97.0
        facade = facade_of(height_m, roll_of(i, 1), 1.0)
        wall_color = pick_wall_color(seed, facade)
        roof_color = pick_roof_color(seed)
        nsign = ensure_outward_normals_for_ring(simp)
        out = []
        bays = 0.0
        for k in range(len(simp)):
            ax,az = simp[k]; bx,bz = simp[(k+1)%len(simp)]
            bays = emit_wall_quad(out, ax,az,bx,bz, 0.0, height_m, facade, seed, height_m, wall_color, bays, nsign)
        try:
            poly = Polygon(simp)
            if not poly.is_valid: poly = poly.buffer(0)
            for tri in safe_triangulate_polygon(poly):
                a3=(tri[0][0],height_m,tri[0][1]); b3=(tri[1][0],height_m,tri[1][1]); c3=(tri[2][0],height_m,tri[2][1])
                nrm = tri_normal(a3,b3,c3)
                if nrm[1] < 0:
                    a3,b3,c3=a3,c3,b3; nrm=(-nrm[0],-nrm[1],-nrm[2])
                cr,cg,cb = roof_color
                emit_tri(out, vtx(a3[0],a3[1],a3[2],nrm[0],nrm[1],nrm[2],0.0,-1.0,cr,cg,cb,facade,seed,height_m),
                              vtx(b3[0],b3[1],b3[2],nrm[0],nrm[1],nrm[2],0.0,-1.0,cr,cg,cb,facade,seed,height_m),
                              vtx(c3[0],c3[1],c3[2],nrm[0],nrm[1],nrm[2],0.0,-1.0,cr,cg,cb,facade,seed,height_m))
        except Exception:
            pass
        if out:
            add_far_verts(cx,cz,out)
            far_tris += len(out)//(16*3)

    # Far buildings are always convex-hull simplified to save size.
    simplified_far = True
    if False and far_tris > 450000:
        simplified_far = True
        far_chunks = defaultdict(list)
        far_tris = 0
        for i,b,cx,cz in far_buildings:
            ring_flat = b[2:]
            ring_xz = ring_game_points(ring_flat)
            if len(ring_xz) < 3:
                continue
            simp = simplify_footprint_convex_or_box(ring_xz)
            height_m = float(b[1]) / 2.0
            if height_m <= 0.1: height_m = 3.0
            seed = (i * 7.31) % 97.0
            facade = facade_of(height_m, roll_of(i, 1), 1.0)
            wall_color = pick_wall_color(seed, facade)
            roof_color = pick_roof_color(seed)
            nsign = ensure_outward_normals_for_ring(simp)
            out = []
            bays = 0.0
            for k in range(len(simp)):
                ax,az = simp[k]; bx,bz = simp[(k+1)%len(simp)]
                bays = emit_wall_quad(out, ax,az,bx,bz, 0.0, height_m, facade, seed, height_m, wall_color, bays, nsign)
            try:
                poly = Polygon(simp)
                if not poly.is_valid: poly = poly.buffer(0)
                for tri in safe_triangulate_polygon(poly):
                    a3=(tri[0][0],height_m,tri[0][1]); b3=(tri[1][0],height_m,tri[1][1]); c3=(tri[2][0],height_m,tri[2][1])
                    nrm = tri_normal(a3,b3,c3)
                    if nrm[1] < 0:
                        a3,b3,c3=a3,c3,b3; nrm=(-nrm[0],-nrm[1],-nrm[2])
                    cr,cg,cb = roof_color
                    emit_tri(out, vtx(a3[0],a3[1],a3[2],nrm[0],nrm[1],nrm[2],0.0,-1.0,cr,cg,cb,facade,seed,height_m),
                                  vtx(b3[0],b3[1],b3[2],nrm[0],nrm[1],nrm[2],0.0,-1.0,cr,cg,cb,facade,seed,height_m),
                                  vtx(c3[0],c3[1],c3[2],nrm[0],nrm[1],nrm[2],0.0,-1.0,cr,cg,cb,facade,seed,height_m))
            except Exception:
                pass
            if out:
                add_far_verts(cx,cz,out)
                far_tris += len(out)//(16*3)

    # --- write building binaries ---
    near_batches = []
    near_blob = bytearray()
    for name in sorted(near_chunks.keys()):
        verts = near_chunks[name]
        vcount = len(verts)//16
        vcount -= (vcount % 3)
        verts = verts[:vcount*16]
        if vcount == 0:
            continue
        offset = len(near_blob)
        near_blob.extend(struct.pack('<' + 'f'*len(verts), *verts))
        mn,mx = bbox_of_flat16(verts)
        near_batches.append({
            'name': name,
            'lod': 'near',
            'file': 'buildings_near.bin',
            'offset_bytes': offset,
            'vertex_count': vcount,
            'triangle_count': vcount//3,
            'min': [round(x,4) for x in mn],
            'max': [round(x,4) for x in mx],
        })
    (OUT_DIR / 'buildings_near.bin').write_bytes(bytes(near_blob))

    far_batches = []
    far_blob = bytearray()
    for name in sorted(far_chunks.keys()):
        verts = far_chunks[name]
        vcount = len(verts)//16
        vcount -= (vcount % 3)
        verts = verts[:vcount*16]
        if vcount == 0:
            continue
        offset = len(far_blob)
        far_blob.extend(struct.pack('<' + 'f'*len(verts), *verts))
        mn,mx = bbox_of_flat16(verts)
        far_batches.append({
            'name': name,
            'lod': 'far',
            'file': 'buildings_far.bin',
            'offset_bytes': offset,
            'vertex_count': vcount,
            'triangle_count': vcount//3,
            'min': [round(x,4) for x in mn],
            'max': [round(x,4) for x in mx],
        })
    (OUT_DIR / 'buildings_far.bin').write_bytes(bytes(far_blob))

    # --- ground polys ---
    # OpenCities draws land, green, water and piers with depthWrite disabled in
    # priority order. The source polygons intentionally overlap (100% of water
    # and green sit on top of land). Bake the visible topmost disjoint regions
    # so the Godot depth buffer gives deterministic results from street level
    # through an 840 m whole-island camera.
    land_geom = build_ground_union(land)
    water_geom = build_ground_union(water)
    green_geom = build_ground_union(green)
    piers_geom = build_ground_union(piers)
    piers_visible = piers_geom
    water_visible = water_geom.difference(piers_visible)
    green_visible = green_geom.difference(piers_visible).difference(water_visible)
    land_visible = land_geom.difference(piers_visible).difference(water_visible).difference(green_visible)

    def write_ground(name, geom, y):
        verts, tris = triangulate_visible_ground(geom, y)
        b = struct.pack('<' + 'f'*len(verts), *verts) if verts else b''
        (OUT_DIR / name).write_bytes(b)
        mn,mx = bbox_of_flat3(verts)
        return {'file': name, 'vertex_count': len(verts)//3, 'triangle_count': tris, 'y': y, 'min': [round(x,4) for x in mn], 'max': [round(x,4) for x in mx], 'bytes': len(b)}

    land_info = write_ground('land.bin', land_visible, 0.048)
    water_info = write_ground('water.bin', water_visible, 0.050)
    piers_info = write_ground('piers.bin', piers_visible, 0.054)
    green_info = write_ground('green.bin', green_visible, 0.064)

    # --- roads ---
    road_floats, road_tris = build_roads(roads)
    (OUT_DIR / 'roads.bin').write_bytes(struct.pack('<' + 'f'*len(road_floats), *road_floats) if road_floats else b'')
    if road_floats:
        rxs = road_floats[0::7]; rys = road_floats[1::7]; rzs = road_floats[2::7]
        road_mn = [min(rxs), min(rys), min(rzs)]
        road_mx = [max(rxs), max(rys), max(rzs)]
    else:
        road_mn = road_mx = [0.0,0.0,0.0]

    # --- trees ---
    trees_out, trees_count, trees_bounds, trees_variants = build_trees(VAN / 'trees.bin', boundary_poly, 300.0)
    (OUT_DIR / 'trees.bin').write_bytes(struct.pack('<' + 'f'*len(trees_out), *trees_out) if trees_out else b'')

    # --- manifest ---
    files = {}
    for fn in ['buildings_near.bin','buildings_far.bin','land.bin','water.bin','piers.bin','green.bin','roads.bin','trees.bin']:
        p = OUT_DIR / fn
        files[fn] = {'bytes': p.stat().st_size, 'sha256': sha256(p)}

    manifest = {
        'format_version': 1,
        'source': {
            'repo': 'https://github.com/william-wei-zhu/opencities',
            'commit': '2972f76',
            'path': 'places/ca/vancouver',
            'code_license': 'MIT',
            'data_licenses': [
                'ODbL-1.0',
                'Open Government Licence - Vancouver',
                'Open Government License - British Columbia'
            ]
        },
        'alignment': {
            'opencities_center': [OC_LAT, OC_LON],
            'game_origin': [LAT0, LON0],
            'kx': KX,
            'kz': KZ,
            'offset_x_m': OX,
            'offset_z_subtract_m': OZ2,
            'formula_flat_half_m': 'x = xh/2 + (OC_LON-LON0)*KX; z = -(yh/2) - (OC_LAT-LAT0)*KZ',
            'formula_model_dm': 'x = sum_x_dm/10 + (OC_LON-LON0)*KX; y = sum_y_dm/10; z = -(sum_z_dm_north/10) - (OC_LAT-LAT0)*KZ'
        },
        'files': files,
        'batches': near_batches + far_batches,
        'polygons': {
            'land': land_info,
            'water': water_info,
            'piers': piers_info,
            'green': green_info,
        },
        'roads': {
            'file': 'roads.bin',
            'vertex_count': len(road_floats)//7,
            'triangle_count': road_tris,
            'stride_floats': 7,
            'y': 0.083,
            'min': [round(x,4) for x in road_mn],
            'max': [round(x,4) for x in road_mx],
            'bytes': (OUT_DIR/'roads.bin').stat().st_size,
        },
        'trees': {
            'file': 'trees.bin',
            'record_count': trees_count,
            'stride_floats': 4,
            'record_bytes': 16,
            'bounds': {k:(round(v,4) if isinstance(v,float) else v) for k,v in trees_bounds.items()},
            'variant_counts': {'palm_like': trees_variants.get(0,0), 'broadleaf': trees_variants.get(1,0), 'conifer': trees_variants.get(2,0)},
            'bytes': (OUT_DIR/'trees.bin').stat().st_size,
        },
        'counts': {
            'scene_buildings_total': len(buildings),
            'scene_parts_total': len(parts),
            'scene_models_total': len(models),
            'scene_roads_total': len(roads),
            'near_base_buildings': len(near_buildings),
            'near_base_skipped_replaced_by_part': near_base_skipped_as_part,
            'near_parts': len(near_parts),
            'near_models': len(near_models),
            'far_buildings': len(far_buildings),
            'near_building_triangles': near_base_tris,
            'near_part_triangles': near_part_tris,
            'near_model_triangles': near_model_tris,
            'near_total_triangles': sum(b['triangle_count'] for b in near_batches),
            'far_total_triangles': sum(b['triangle_count'] for b in far_batches),
            'building_total_triangles': sum(b['triangle_count'] for b in near_batches) + sum(b['triangle_count'] for b in far_batches),
            'road_triangles': road_tris,
            'ground_triangles': land_info['triangle_count'] + water_info['triangle_count'] + piers_info['triangle_count'] + green_info['triangle_count'],
            'tree_records': trees_count,
            'far_simplified_to_convex_or_box': simplified_far,
        },
        'notes': 'Buildings are sequential triangle lists, 16 float32 per vertex (64 bytes). Roads are sequential triangles, 7 float32 per vertex. Ground polys are pos-only xyz float32 sequential triangles, baked as disjoint visible regions (priority piers > water > green > land) to prevent aerial depth fighting. Trees are float32 x,z,scale,variant records. All coords in Godot metres (+X east, +Y up, +Z south) aligned to current game origin. Islands omitted (documented). No exterior roof clutter. Far buildings use convex-hull footprint simplification to keep size under budget; near base buildings/parts/models keep original footprints/geometry rules.'
    }

    (OUT_DIR / 'manifest.json').write_text(json.dumps(manifest, indent=2), encoding='utf-8')

    # --- license/attribution files ---
    lic_src = OC_SRC / 'LICENSE'
    if lic_src.exists():
        (OUT_DIR / 'LICENSE_OPENCITIES_MIT.txt').write_text(lic_src.read_text(encoding='utf-8', errors='replace'), encoding='utf-8')
    else:
        (OUT_DIR / 'LICENSE_OPENCITIES_MIT.txt').write_text('MIT License (see OpenCities repo)\n', encoding='utf-8')

    data_lic = OC_SRC / 'DATA-LICENSE.md'
    if data_lic.exists():
        (OUT_DIR / 'DATA-LICENSE.md').write_text(data_lic.read_text(encoding='utf-8', errors='replace'), encoding='utf-8')

    attribution = '# Attribution\n\n'
    attribution += '3D Vancouver map geometry derived from OpenCities (https://github.com/william-wei-zhu/opencities, commit 2972f76), with data from OpenStreetMap contributors (ODbL 1.0), City of Vancouver (Open Government Licence - Vancouver), and LidarBC (Open Government License - British Columbia). Modified for alignment, filtering, geometry baking and Godot rendering.\n\n'
    attribution += '## Original place.json sources (verbatim)\n\n'
    for src in place.get('sources', []):
        attribution += '- **' + str(src.get('name','')) + '** (' + str(src.get('license','')) + ') ' + str(src.get('url','')) + '\n  - Used: ' + str(src.get('used','')) + '\n'
    attribution += '\n## OpenCities source\n- Repository: https://github.com/william-wei-zhu/opencities\n- Commit: 2972f76\n- Path: places/ca/vancouver\n- Code license: MIT (see LICENSE_OPENCITIES_MIT.txt)\n- Data licenses: see DATA-LICENSE.md\n'
    (OUT_DIR / 'ATTRIBUTION.md').write_text(attribution, encoding='utf-8')

    # --- docs ---
    total_bytes = sum(v['bytes'] for v in files.values())
    doc_lines = []
    doc_lines.append('# OpenCities Vancouver compact assets')
    doc_lines.append('')
    doc_lines.append('Generated for PAIN TAXI (Godot 4.6.3 C#/GL Compatibility) as data for a future C# runtime loader.')
    doc_lines.append('This pass emits geometry/data only; no existing tracked files were modified.')
    doc_lines.append('')
    doc_lines.append('## Source')
    doc_lines.append('- Repo: https://github.com/william-wei-zhu/opencities')
    doc_lines.append('- Commit: 2972f76')
    doc_lines.append('- Path: places/ca/vancouver')
    doc_lines.append('- Code license: MIT (assets/maps/opencities_vancouver/LICENSE_OPENCITIES_MIT.txt)')
    doc_lines.append('- Data licenses: ODbL 1.0, Open Government Licence - Vancouver, Open Government License - British Columbia (assets/maps/opencities_vancouver/DATA-LICENSE.md)')
    doc_lines.append('- Attribution: assets/maps/opencities_vancouver/ATTRIBUTION.md')
    doc_lines.append('')
    doc_lines.append('## Alignment')
    doc_lines.append('OpenCities scene coordinates are half-metres, +X east, +Y north, relative to OpenCities center [49.283, -123.119].')
    doc_lines.append('Current game uses metres, +X east, +Z south, origin [49.282975, -123.118070], KX=111320*cos(lat0)=' + str(KX) + ', KZ=111320.')
    doc_lines.append('')
    doc_lines.append('Flat points (half-metres east/north):')
    doc_lines.append('- dx = xh/2; dy = yh/2')
    doc_lines.append('- x = dx + (OC_LON - LON0)*KX = dx + (' + str(OX) + ')')
    doc_lines.append('- z = -(yh/2) - (OC_LAT - LAT0)*KZ = -dy - (' + str(OZ2) + ')')
    doc_lines.append('')
    doc_lines.append('Model corners (cumulative decimeters; stored as east, up, north deltas):')
    doc_lines.append('- x = sum_x_dm/10 + (OC_LON - LON0)*KX')
    doc_lines.append('- y = sum_y_dm/10 (preserved)')
    doc_lines.append('- z = -(sum_z_dm_north/10) - (OC_LAT - LAT0)*KZ')
    doc_lines.append('')
    doc_lines.append('## Output files')
    doc_lines.append('All binary files are little-endian float32.')
    doc_lines.append('')
    doc_lines.append('### Buildings (buildings_near.bin, buildings_far.bin)')
    doc_lines.append('- Sequential triangle lists, no index buffer.')
    doc_lines.append('- Stride: 16 float32 = 64 bytes per vertex.')
    doc_lines.append('- Vertex layout:')
    doc_lines.append('  1. position.xyz (x,y,z) metres, Godot axes (+X east, +Y up, +Z south)')
    doc_lines.append('  2. normal.xyz (nx,ny,nz)')
    doc_lines.append('  3. uv.xy (u,v): wall u = bay coordinate along wall (accumulated bay units), v = height in metres above local base; roof v = -1')
    doc_lines.append('  4. color.rgba: rgb = final facade/roof paint colour in 0..1 (recorded colour when available, else deterministic OpenCities Vancouver style palette); a = facadeCode/8.0')
    doc_lines.append('  5. tangent.xyzw (stored for Godot ARRAY_TANGENT): x = facadeCode (0..6), y = seed (0..96), z = building total height metres, w = 1.0')
    doc_lines.append('  Runtime note: Godot normalizes Mesh ARRAY_TANGENT, so OpenCitiesVancouver.cs forwards x/y through UV2 and total height through COLOR.a, and opencities_facade.gdshader reads them there. The binary layout is unchanged.')
    doc_lines.append('- Facade codes: punched=0, glass=1, ribbon=2, piers=3, plant=4, plain=5, lit=6.')
    doc_lines.append('- Every vertex count is divisible by 3.')
    doc_lines.append('')
    doc_lines.append('Near (384 m chunks): base buildings whose centroid is inside playable boundary buffered +500 m (excluding base buildings whose id is replaced by a part), parts sections whose centroid is inside boundary +500 m, and models whose centroid is inside boundary +1400 m.')
    doc_lines.append('Far (640 m chunks): simplified base buildings outside near region within 3200 m of current origin (convex-hull footprint simplification for size budget; original height/palette/facade rules).')
    doc_lines.append('')
    doc_lines.append('### Ground polygons (land.bin, water.bin, piers.bin, green.bin)')
    doc_lines.append('- Sequential triangle lists, pos-only.')
    doc_lines.append('- Stride: 3 float32 per vertex: x,y,z.')
    doc_lines.append('- Y values: land=0.048, water=0.050, piers=0.054, green=0.064.')
    doc_lines.append('- OpenCities source polygons intentionally overlap (water and green sit on land). The converter unions each family, then bakes disjoint visible regions in priority order piers > water > green > land, so the Godot depth buffer cannot flicker between overlapping coplanar layers from aerial cameras.')
    doc_lines.append('- Triangulated with shapely buffer(0) repair + constrained Delaunay, keeping triangles whose representative point lies inside the visible region and excluding holes.')
    doc_lines.append('')
    doc_lines.append('### Roads (roads.bin)')
    doc_lines.append('- Sequential triangle lists.')
    doc_lines.append('- Stride: 7 float32 per vertex: x,y,z,u_across,v_along,half_width_m,packed_class.')
    doc_lines.append('- y = 0.083 m.')
    doc_lines.append('- u_across ranges from -half_width_m to +half_width_m; v_along is cumulative road length in metres.')
    doc_lines.append('- packed_class: 0 trunk (>=18m), 1 primary (>=14), 2 secondary (>=11), 3 tertiary (>=8), 4 residential (<8).')
    doc_lines.append('- Each segment is a ribbon quad extended by 0.23*width_m at each end for bend overlap.')
    doc_lines.append('')
    doc_lines.append('### Trees (trees.bin)')
    doc_lines.append('- Float32 records, 4 float32 = 16 bytes per record: x,z,scale,variant.')
    doc_lines.append('- Decoded from OpenCities trees.bin Int16 triplets (east_half_m, north_half_m, scale_tenth).')
    doc_lines.append('- scale = scale_tenth/10.')
    doc_lines.append('- variant: 0=palm-like, 1=broadleaf, 2=conifer (deterministic hash of converted x/z plus index; ~25/50/25).')
    doc_lines.append('- Filtered to playable boundary buffered +300 m.')
    doc_lines.append('')
    doc_lines.append('## Manifest')
    doc_lines.append('assets/maps/opencities_vancouver/manifest.json lists format version, source/alignment, per-file byte sizes+sha256, every building batch (name/lod/file/offset_bytes/vertex_count/triangle_count/min/max), polygon/road/tree metadata, counts and notes.')
    doc_lines.append('')
    doc_lines.append('## Counts')
    doc_lines.append('- Scene totals: buildings=' + str(len(buildings)) + ', parts=' + str(len(parts)) + ', models=' + str(len(models)) + ', roads=' + str(len(roads)) + '.')
    doc_lines.append('- Near: base buildings=' + str(len(near_buildings)) + ' (skipped ' + str(near_base_skipped_as_part) + ' replaced by parts), parts=' + str(len(near_parts)) + ', models=' + str(len(near_models)) + '.')
    doc_lines.append('- Near triangles: base=' + str(near_base_tris) + ', parts=' + str(near_part_tris) + ', models=' + str(near_model_tris) + ', total=' + str(sum(b["triangle_count"] for b in near_batches)) + '.')
    doc_lines.append('- Far: buildings=' + str(len(far_buildings)) + ', triangles=' + str(sum(b["triangle_count"] for b in far_batches)) + ', simplified=' + str(simplified_far) + '.')
    doc_lines.append('- Combined building triangles: ' + str(sum(b["triangle_count"] for b in near_batches) + sum(b["triangle_count"] for b in far_batches)) + '.')
    doc_lines.append('- Roads: ' + str(len(roads)) + ' roads, ' + str(road_tris) + ' triangles.')
    doc_lines.append('- Ground triangles: land=' + str(land_info["triangle_count"]) + ', water=' + str(water_info["triangle_count"]) + ', piers=' + str(piers_info["triangle_count"]) + ', green=' + str(green_info["triangle_count"]) + '.')
    doc_lines.append('- Trees kept: ' + str(trees_count) + ' (variants palm=' + str(trees_variants.get(0,0)) + ' broadleaf=' + str(trees_variants.get(1,0)) + ' conifer=' + str(trees_variants.get(2,0)) + '), bounds=' + str(trees_bounds) + '.')
    doc_lines.append('- Output total bytes: ' + str(total_bytes) + ' (' + str(round(total_bytes/1024/1024,2)) + ' MB).')
    doc_lines.append('')
    doc_lines.append('## Conversion command')
    doc_lines.append('    $env:OPENCITIES_SRC="C:\\Users\\Windows\\Documents\\kart-racer-gd\\work\\overnight\\opencities_src"')
    doc_lines.append('    python tools/build_opencities_vancouver.py')
    doc_lines.append('')
    doc_lines.append('## Limitations')
    doc_lines.append('- Flat terrain in this pass (no hill/deck elevation baking; y from footprint/part/model data only).')
    doc_lines.append('- Trees are exported as point records and instantiated by the Godot runtime as low-poly palm, broadleaf and conifer batches; no species-specific LiDAR crowns are reconstructed.')
    doc_lines.append('- No exterior roof clutter/AC units on exported buildings (not required).')
    doc_lines.append('- Parts mansard roofs not present in Vancouver data; fallback would be flat if encountered.')
    doc_lines.append('- Base buildings whose OSM id is replaced by a detailed part are omitted from base-building export to avoid doubles.')
    doc_lines.append('- Islands polygons omitted (not required; land/water/piers/green emitted).')
    doc_lines.append('- Runtime integration keeps the existing 8,502-triangle Vancouver gameplay collision and road-routing graph as the movement authority while OpenCities supplies the visual buildings, roads, land, water, piers, parks, models, and tree records. Building collisions therefore remain an approximation of the new visual footprints.')
    doc_lines.append('- Base buildings in the landmark clearances for Harbour Centre, Marine Building, Rogers Arena, Central Library, Art Gallery and the Steam Clock are omitted so six layered gameplay landmark meshes do not interpenetrate OpenCities geometry. A 36 m northwest sightline to Harbour Centre is also cleared for landmark readability.')
    doc_lines.append('- Road widths follow OpenCities road geometry in metres (not half-metres); points remain half-metre encoded. Runtime roads use the proven wet vancouver_road.gdshader and street-light map for visual continuity.')
    doc_lines.append('- Model normals are smoothed for gentle-adjacent faces (38 degree threshold) as a simple approximation.')
    doc_lines.append('- Road ribbon overlap uses 0.23*width_m extension per segment (no full miter/bevel solver).')
    (DOCS_DIR / 'opencities_vancouver.md').write_text(chr(10).join(doc_lines) + chr(10), encoding='utf-8')

    # --- print report ---
    print('== OpenCities Vancouver conversion ==')
    print('Output dir: ' + str(OUT_DIR))
    print('Near buildings: ' + str(len(near_buildings)) + ' (skipped replaced by parts: ' + str(near_base_skipped_as_part) + ', landmark clearance: ' + str(near_base_skipped_landmark) + ')')
    print('Landmark part groups cleared: ' + str(len(excluded_part_groups)))
    print('Near parts: ' + str(len(near_parts)) + '  Near models: ' + str(len(near_models)))
    print('Far buildings: ' + str(len(far_buildings)) + '  simplified=' + str(simplified_far))
    print('Near triangles: base=' + str(near_base_tris) + ' parts=' + str(near_part_tris) + ' models=' + str(near_model_tris) + ' total=' + str(sum(b['triangle_count'] for b in near_batches)))
    print('Far triangles: ' + str(sum(b['triangle_count'] for b in far_batches)))
    print('Combined building triangles: ' + str(sum(b['triangle_count'] for b in near_batches) + sum(b['triangle_count'] for b in far_batches)))
    print('Road triangles: ' + str(road_tris) + ' (roads=' + str(len(roads)) + ')')
    print('Ground triangles: land=' + str(land_info['triangle_count']) + ' water=' + str(water_info['triangle_count']) + ' piers=' + str(piers_info['triangle_count']) + ' green=' + str(green_info['triangle_count']))
    print('Trees: ' + str(trees_count) + ' bounds=' + str(trees_bounds) + ' variants=' + str(trees_variants))
    print('Files:')
    for fn,meta in files.items():
        print('  ' + fn + ': ' + str(meta['bytes']) + ' bytes  sha256=' + meta['sha256'])
    print('Total bytes: ' + str(total_bytes) + ' (' + str(round(total_bytes/1024/1024,2)) + ' MB)')
    print('Batches: near=' + str(len(near_batches)) + ' far=' + str(len(far_batches)))
    # validation
    bad = []
    for fn in ['buildings_near.bin','buildings_far.bin']:
        b = (OUT_DIR/fn).read_bytes()
        if len(b) % 64 != 0:
            bad.append(fn + ' size not multiple of 64')
    rb = (OUT_DIR/'roads.bin').read_bytes()
    if len(rb) % 28 != 0:
        bad.append('roads.bin not multiple of 28')
    tb = (OUT_DIR/'trees.bin').read_bytes()
    if len(tb) % 16 != 0:
        bad.append('trees.bin not multiple of 16')
    for fn in ['land.bin','water.bin','piers.bin','green.bin']:
        b=(OUT_DIR/fn).read_bytes()
        if len(b) % 12 != 0:
            bad.append(fn + ' not multiple of 12')
    print('Validation issues: ' + (str(bad) if bad else 'none'))

if __name__ == '__main__':
    main()

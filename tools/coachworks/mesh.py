"""Offline bodywork tools. Metres, +Z nose, +Y up from the tyre contact patch."""
import math
from collections import defaultdict

# UV.x = finish, UV.y = detachable module (or rotating assembly).
INK, PAINT, TRIM, GLASS, CHROME, LOW, STOP, NEON, SIGN, RIM, SPOKE, CAP, PIPE = range(13)
BODY, NOSE, TAIL, HOOD, BOOT, PORT, STARBOARD, TAXI, SCREEN, BACKLIGHT, LEFT, RIGHT = range(12)
WHEEL = 20
DRIVER = 25
BLACK = "0b1020"
RUBBER = "141627"
STEEL = "55647b"
SILVER = "d9e3eb"
WHITE = "ffffff"
X, Y, Z = (1, 0, 0), (0, 1, 0), (0, 0, 1)


def add(a, b):
    return tuple(x+y for x,y in zip(a,b))


def sub(a, b):
    return tuple(x-y for x,y in zip(a,b))


def mul(a, k):
    return tuple(x*k for x in a)


def cross(a, b):
    x,y,z = a
    i,j,k = b
    return y*k-z*j, z*i-x*k, x*j-y*i


def length(a):
    return math.sqrt(sum(x*x for x in a))


def unit(a):
    return mul(a, 1/max(1e-10, length(a)))


def lerp(a, b, t):
    return add(a, mul(sub(b,a), t))


def chamfer(w, h, r):
    x, y = w/2, h/2
    r = min(r, x*.95, y*.95)
    return [(-x+r,-y), (x-r,-y), (x,-y+r), (x,y-r), (x-r,y), (-x+r,y), (-x,y-r), (-x,-y+r)]


class Builder:
    """Flat facets, explicit normals and indexed corners. No runtime geometry work."""
    def __init__(self, coarse=False):
        self.groups = defaultdict(list)
        self.coarse = coarse

    def face(self, points, outward, color=WHITE, finish=INK, part=BODY):
        p = [point for i,point in enumerate(points) if length(sub(point,points[i-1])) > .000001]
        if len(p) < 3:
            return
        normal = unit(cross(sub(p[1],p[0]), sub(p[-1],p[0])))
        if length(normal) < .99:
            return
        # Godot's outward faces use clockwise winding.
        if sum(x*y for x,y in zip(normal,outward)) < 0:
            normal = mul(normal,-1)
        else:
            p.reverse()
        self.groups[part].append((p,normal,color,finish))

    def band(self, a, b, center, color, finish, part, closed=True):
        for i in range(0 if closed else 1, len(a)):
            n = sub(lerp(a[i-1], a[i], .5), center)
            self.face([a[i-1], a[i], b[i], b[i-1]], n, color, finish, part)

    def box(self, center, size, color=WHITE, finish=INK, part=BODY, bevel=0, yaw=0, pitch=0):
        if self.coarse:
            bevel = 0
        x,y,z = [d/2 for d in size]
        a,b,c,d = math.cos(yaw), math.sin(yaw), math.cos(pitch), math.sin(pitch)
        def point(u,v,w):
            h = w*c+v*d
            return add(center,(u*a+h*b,v*c-w*d,h*a-u*b))
        rail = chamfer(2*x,2*z,bevel) if bevel else [(-x,-z),(x,-z),(x,z),(-x,z)]
        bot,top = [[point(u,h,w) for u,w in rail] for h in (-y,y)]
        self.band(bot,top,center,color,finish,part)
        self.face(top,sub(point(0,1,0),center),color,finish,part)
        self.face(bot,sub(point(0,-1,0),center),color,finish,part)

    def strip(self, a, b, width, n, color=WHITE, finish=INK, part=BODY):
        v = mul(unit(cross(sub(b,a),n)),width*.5)
        self.face([sub(a,v), sub(b,v), add(b,v), add(a,v)], n, color, finish, part)

    def pipe(self, a, b, radius, color=WHITE, finish=INK, part=BODY, steps=6):
        axis = unit(sub(b,a))
        u = mul(unit(cross(axis, Y if abs(axis[1]) < .98 else X)),radius)
        v = cross(axis,u)
        ring = [add(mul(u, math.cos(i*math.tau/steps)),mul(v, math.sin(i*math.tau/steps))) for i in range(steps)]
        start,end = [[add(origin,offset) for offset in ring] for origin in (a,b)]
        self.band(start,end,a,color,finish,part)
        self.face(start,mul(axis,-1),color,finish,part)
        self.face(end,axis,color,finish,part)

    def disk(self, p, u, v, r, n, color, finish, part, sides=12, inner=0):
        def ring(radius):
            return [add(p,add(mul(u,radius*math.cos(math.tau*i/sides)),mul(v,radius*math.sin(math.tau*i/sides)))) for i in range(sides)]
        outer = ring(r)
        if not inner:
            self.face(outer,n,color,finish,part)
            return
        inset = ring(inner)
        for i in range(sides):
            self.face([outer[i-1],outer[i],inset[i],inset[i-1]],n,color,finish,part)

    def compile(self, modules=None, pivot=(0,.21,0)):
        cache = {}
        vertices,normals,colors,uv,indices = [],[],[],[],[]
        for part in (self.groups if modules is None else modules):
            for points,normal,color,finish in self.groups[part]:
                corners = []
                n = tuple(round(x,5) for x in normal)
                for p in points:
                    v = tuple(round(x,5) for x in sub(p,pivot))
                    key = (v,n,color,finish,part)
                    if key not in cache:
                        cache[key] = len(cache)
                        vertices.extend(v)
                        normals.extend(n)
                        colors.append(int(color,16))
                        uv.extend([finish,part if modules is None else 0])
                    corners.append(cache[key])
                for i in range(2,len(corners)):
                    indices.extend([corners[0],corners[i-1],corners[i]])
        return [vertices,normals,colors,uv,indices]

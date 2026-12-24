"""The night shift. Each coach has its own steelwork, glazing and lighting signature.

Run from the project root with python tools/coachworks/fleet.py --godot <path>.
The shipping .res files are all that is needed by the game.
"""
import argparse
import json
import subprocess
import tempfile
from dataclasses import dataclass
from pathlib import Path
from mesh import *


@dataclass(frozen=True)
class Cab:
    name: str
    paint: str
    trim: str
    number: str
    length: float       # half length
    width: float        # half width
    rear: float         # axle positions
    front: float
    radius: float
    sill: float         # beltline
    height: float       # roof
    waist: tuple        # rear and front corners at belt, then at roof
    glass: float        # top half-width
    nose: float         # hood height at grille
    deck: float
    floor: float
    sign: float


#           primary   accent   fleet #   L     W     rear front  R    sill roof    cabin envelope               glass   hood deck ground sign
FLEET = (
    Cab("neon", "ffad14","13eeeb","07", 1.46,.735,-.91,.905,.278, .738,1.190, (-.91,.63,-.61,.26),             .531,.661,.704,.145,.235),
    Cab("city", "ff5334","f8efca","12", 1.375,.736,-.86,.900,.275,.850,1.435, (-1.245,1.11,-1.13,.76),        .620,.780,.773,.170,.18),
    Cab("sport","e92a50","fff5d1","23", 1.55,.734,-.94,.960,.265,.698,1.114, (-1.19,.617,-.61,.17),           .505,.554,.696,.120,-.22),
    Cab("future","c6ecff","9f57fb","88",1.56,.761,-.96,.965,.276,.708,.995, (-1.265,1.0,-.525,.155),         .394,.445,.620,.117,-.205),
    Cab("luxury","086074","ffb853","55",1.55,.755,-.98,.974,.315,.883,1.384, (-1.32,.75,-1.09,.418),          .584,.846,.872,.209,-.262),
    Cab("crown","ffc422","132238","61", 1.64,.719,-1.01,.988,.267,.730,1.165, (-1.108,.72,-.585,.296),         .506,.681,.695,.169,-.110)
)


# Raised lettering cut from the fascia. A run of pixels is one quad.
FONT = {
    "T":("111","010","010","010","010"), "A":("010","101","111","101","101"),
    "X":("101","101","010","101","101"), "I":("111","010","010","010","111"),
    "0":("111","101","101","101","111"), "1":("010","110","010","010","111"),
    "2":("111","001","111","100","111"), "3":("111","001","111","001","111"),
    "4":("101","101","111","001","001"), "5":("111","100","111","001","111"),
    "6":("111","100","111","101","111"), "7":("111","001","010","010","010"),
    "8":("111","101","111","101","111"), "9":("111","101","111","001","111")
}


def lettering(m, center, u, v, n, text, size, color, finish, part):
    def p(x,y):
        return add(center,add(mul(u,(x-(4*len(text)-1)/2)*size),mul(v,(2.5-y)*size)))
    for y in range(5):
        start = None
        for x,mark in enumerate("0".join(FONT[c][y] for c in text)+"0"):
            if mark=="1" and start is None:
                start=x
            elif mark=="0" and start is not None:
                m.face([p(start,y),p(x,y),p(x,y+1),p(start,y+1)],n,color,finish,part)
                start=None


def wheels(m, v):
    # All four assemblies are in the main surface. Tags allow pivoting the
    # complete wheel around its own axle without four per-frame node updates.
    r = v.radius
    track = v.width-.055
    count = 10 if m.coarse else 20
    for k,z in enumerate((v.rear,v.front)):
        for s in (-1,1):
            part = WHEEL+2*k+int(s>0)
            n = mul(X,s)
            def point(depth, radius=0, angle=0):
                return (s*(track+depth),r+radius*r*math.cos(angle),z+radius*r*math.sin(angle))
            def ring(depth, radius):
                return [point(depth,radius,i*math.tau/count) for i in range(count)]
            def disc(depth,radius,color,finish=INK,inner=0):
                m.disk(point(depth),Y,Z,radius*r,n,color,finish,part,count,inner*r)
            if m.coarse:
                # At 30+ m a wheel is only a few pixels across. Keep the tire,
                # hub, paint and pivot, omitting the nuts and recessed spokes.
                m.band(ring(-.106,1),ring(.093,1),point(0),"171a2a",INK,part)
                m.face(ring(-.106,1),mul(n,-1),BLACK,INK,part)
                disc(.093,1,BLACK)
                disc(.099,.68,"78859b",CHROME)
                disc(.102,.54,"262b41",INK)
                disc(.104,.21,WHITE,TRIM)
                continue
            rings = [(-.106,.90),(-.083,1),(.065,1),(.093,.93),(.098,.78),(.088,.72)]
            for (a,b),(c,d),col in zip(rings,rings[1:],("101321","191b26","292a37","1c1e2c","343648")):
                m.band(ring(a,b),ring(c,d),point(0),col,INK,part)
            m.face(ring(-.106,.9),mul(n,-1),BLACK,INK,part)
            disc(.089,.72,BLACK)
            disc(.099,.72,SILVER if v.name!="luxury" else WHITE,TRIM if v.name=="luxury" else CHROME,.63)
            disc(.092,.53,"42475a",INK,.37)
            disc(.101,.81,"333749",RIM,.768)
            if v.name=="future":
                disc(.100,.68,"252450",CHROME)
                disc(.101,.635,"75f4ff",NEON,.566)
                disc(.102,.48,WHITE,PAINT)
            if v.name=="crown":
                disc(.100,.515,"a7b5cd",CHROME)
                disc(.102,.415,BLACK,INK,.395)
                disc(.103,.32,SILVER,CHROME)
            spokes = {"neon":5,"city":4,"sport":6,"future":3,"luxury":9,"crown":8}[v.name]
            for j in range(spokes):
                a = j*math.tau/spokes
                sweep = .47 if v.name in ("future","sport") else .09
                w = (.195 if v.name in ("neon","city","future") else .095)
                inner = .44 if v.name=="crown" else .10
                m.face([point(.105,inner,a-w*1.5),point(.105,.65,a+sweep-w),
                        point(.105,.65,a+sweep+w),point(.105,inner,a+w*1.5)],n,
                       WHITE if v.name in ("sport","future","city") else "8091a9",
                       TRIM if v.name in ("sport","future","city") else CHROME,part)
            # The rank marks on the rolling assembly are controlled by the same
            # upgrade bitfield as the rocker stripes, not another surface.
            disc(.109,.215,BLACK,CAP)
            disc(.112,.127,WHITE,TRIM)
            for j in range(3):
                phi = j * math.tau / 3
                m.face([point(.114,t,phi+a) for t,a in ((.86,0),(.86,.44),(.93,.44),(.93,0))],
                       n,"212334",SPOKE,part)
            for i in range(5):
                m.disk(point(.114,.177,i*math.tau/5),Y,Z,.008,n,SILVER,CHROME,part,5)


def cutout(m, v, z, s):
    # Polygonal eyebrows cap inset liners, with the tyre visible underneath.
    n = mul(X,s)
    r = v.radius
    lip = .065 if v.name in ("neon","luxury","future") else .038
    segments = 7 if m.coarse else 12
    def arc(x,offset):
        ring = [(s*x,v.floor,z-r-offset)]
        for i in range(segments+1):
            a = i*math.pi/segments
            ring.append((s*x,r+(r+offset)*math.sin(a),z-(r+offset)*math.cos(a)))
        ring.append((s*x,v.floor,z+r+offset))
        return ring
    width = v.width
    inner = arc(width+.023,.024)
    shoulder = arc(width+.030,.024+lip*.72)
    outer = arc(width,.024+lip)
    lining = arc(width-.192,.024)
    m.face(lining,n,BLACK)
    accent = v.name in ("city","luxury")
    for i in range(1,len(inner)):
        m.face([lining[i-1],inner[i-1],inner[i],lining[i]],sub((0,r,z),inner[i]),BLACK)
        m.face([inner[i-1],inner[i],shoulder[i],shoulder[i-1]],n,"252838" if accent else "c8c9d3",INK if accent else PAINT)
        m.face([shoulder[i-1],shoulder[i],outer[i],outer[i-1]],n,"444754" if accent else WHITE,INK if accent else PAINT)
        # Metal connecting each arch section to the shoulder crease.
        if 1 < i < len(inner)-1:
            a,b = outer[i-1],outer[i]
            m.face([a,b,(b[0],v.sill-.047,b[2]),(a[0],v.sill-.047,a[2])],n,WHITE,PAINT)
    return outer[0][2], outer[-1][2]


def chassis(m, v):
    w,h,L = v.width,v.sill,v.length
    # Dark continuous inner tub. A stripped car still has seats, bulkheads,
    # longitudinal members and a recessed engine, not a hole through the world.
    m.box((0,(min(h,v.nose,v.deck)+v.floor)/2-.032,0),(2*w-.455,min(h,v.nose,v.deck)-v.floor-.10,2*L-.15),"171c30",INK,BODY,.075)
    m.box((0,v.floor+.037,0),(2*w-.15,.065,2*L-.15),BLACK,INK,BODY,.10)
    for s in (-1,1):
        n = mul(X,s)
        p = PORT if s<0 else STARBOARD
        z0,a = cutout(m,v,v.rear,s)
        b,z1 = cutout(m,v,v.front,s)
        if not m.coarse:
            m.box((s*(w-.116),h*.59,(b+a)/2),(.13,h*.63,b-a-.02),BLACK)
            for i in range(4):
                m.box((s*(w-.043),v.floor+.103+i*.082,(b+a)/2),(.014,.024,(b-a)*.86),STEEL)
            m.pipe((s*(w-.047),v.floor+.085,a),(s*(w-.047),h-.12,b),.018,"b99f71",CHROME)
        # Shoulders and folded beltline. Cut the door skins free below it.
        for begin,end,part in ((-L+.064,z0,BODY),(a,b,p),(z1,L-.064,BODY)):
            def rail(y,x):
                return [(s*x,y,begin),(s*x,y,end)]
            for lo,hi,col in ((rail(v.floor,w-.047),rail(v.floor+.09,w-.005),"8a93ad"),
                              (rail(v.floor+.09,w-.005),rail(h-.113,w),"ebefff"),
                              (rail(h-.113,w),rail(h-.047,w),WHITE)):
                m.face(lo+hi[::-1],n,col,PAINT,part)
            for z in (begin,end):
                m.face([(s*w,h-.05,z),(s*(w-.047),v.floor,z),(s*(w-.107),v.floor,z),(s*(w-.107),h-.05,z)],
                       (0,0,-1 if z==begin else 1),BLACK,INK,part)
        m.box((s*(w-.035),v.floor+.035,(b+a)/2),(.125,.081,b-a+.028),"181c2e",INK,BODY,.021)
        m.box((s*(w+.026),v.floor+.055,(b+a)/2),(.014,.028,b-a+.003),WHITE,TRIM)
        for j,(z,top) in enumerate(((-L+.064,v.deck), (L-.064,v.nose))):
            t = v.waist[j]
            # Wheel pod top runs down toward each bumper, framing a narrower deck.
            side = (s*w,h-.047,z)
            # Wrap the upper pod into the cut-down lamp surround. This seals
            # the shoulder on the two wedge-shaped cars and the high SUVs.
            lift = max(top,h-.042)
            inset = z + (-.092 if j==0 else .092)
            # A folded return closes the outboard face above the cut-down beam.
            # It belongs to the fender, so it remains after a front/rear hit.
            m.face([side, (s*w,h-.047,inset), (s*w,top-.081,inset),
                    (s*w,top-.081,z)],n,"e6edff",PAINT)
            m.face([(s*(w-.162),top,z), (s*(w-.162),top,inset),
                    (s*(w-.162),top-.081,inset), (s*(w-.162),top-.081,z)],mul(n,-1),BLACK)
            m.face([side,(s*(w-.065),lift,z),(s*(w-.162),top,z),
                    (s*(w-.162),top-.08,z),(s*w,top-.08,z)],mul(Z,1 if j else -1),BLACK)
            m.face([(s*w,h-.047,z),(s*(w-.065),lift,z),(s*(w-.067),lift,inset),
                    (s*w,h-.047,inset)],n,WHITE,PAINT)
            m.face([(s*(w-.066),lift,inset),(s*(w-.162),top,inset),
                    (s*(w-.162),top,z),(s*(w-.065),lift,z)],Y,WHITE,PAINT)
            m.face([(s*w,h-.047,inset),(s*(w-.067),lift,inset),
                    (s*(w-.162),top,inset),(s*(w-.162),top-.081,inset),(s*w,top-.081,inset)],
                    mul(Z,1 if j else -1),"aab8c8",PAINT)
            deck = (s*(w-.162),top,z)
            inner = (s*(w-.162),h,t)
            corner = (s*(w-.066),h,t)
            m.face([(s*w,h-.047,t),side,(s*(w-.065),max(top,h-.042),z),corner],n,"f2f4ff",PAINT)
            m.face([corner,(s*(w-.065),max(top,h-.042),z),deck,inner],Y,WHITE,PAINT)
        m.face([(s*w,h-.047,z) for z in v.waist[:2]]+
               [(s*(w-.066),h,z) for z in v.waist[1::-1]],n,WHITE,PAINT)
        m.face([(s*x,h-.001,z) for x,z in ((w-.066,v.waist[0]),(w-.066,v.waist[1]),
                   (w-.19,v.waist[1]),(w-.19,v.waist[0]))],Y,BLACK)
        door(m,v,s,a,b,p)
    for j,face in enumerate((-1,1)):
        p = BOOT if j==0 else HOOD
        z0,z1 = v.waist[j],face*(L-.064)
        h1 = v.deck if j==0 else v.nose
        width = w-.163
        # Raised central stamp flanked by two narrow bevels.
        def deck_point(x,t,rise=0):
            return (width*x,h+(h1-h)*t+rise,z0+(z1-z0)*t)
        for u,du,f,g,shade in [(-1,-.76,0,.019,"d0d8e9"),(-.76,.76,.019,.019,WHITE),(.76,1,.019,0,"dbdfec")]:
            m.face([deck_point(u,0,f),deck_point(du,0,g),deck_point(du,1,g),deck_point(u,1,f)],Y,shade,PAINT,p)
            m.face([deck_point(u,1,f),deck_point(du,1,g),deck_point(du,1,-.042),deck_point(u,1,-.042)],mul(Z,face),shade,PAINT,p)
        m.face([deck_point(x,q,rise) for x,q,rise in ((-1,0,-.056),(-1,0,.008),(1,0,.008),(1,0,-.056))],
               mul(Z,face),BLACK)
        if not m.coarse:
            zc=(z0+z1)/2
            span=abs(z1-z0)
            m.box((0,min(h,h1)-.123,zc),(width*1.8,.113,span*.92),BLACK,INK,BODY,.038)
            m.box((0,min(h,h1)-.052,zc),(width*.78,.058,span*.68),STEEL,CHROME,BODY,.02)
            for s in (-1,1):
                for i in range(4):
                    m.box((s*width*.56,min(h,h1)-.062,zc+span*(i-1.5)*.16),
                          (width*.39,.032,span*.115),"393d4a",CHROME)
            m.box((0,min(h,h1)-.016,zc),(.07,.013,span*.55),WHITE,TRIM)
        if j and v.name in ("neon","sport","future"):
            for s in (-1,1):
                for k in range(3):
                    t = .285+.095*k
                    m.face([deck_point(s*x,q,.023) for x,q in ((.35,t),(.66,t-.04),(.66,t+.008),(.37,t+.053))],Y,BLACK,INK,p)
        if j and v.name in ("neon","luxury","crown"):
            m.face([deck_point(x,t,.022) for x,t in ((-.053,.90),(0,.847),(.053,.90),(0,.953))],Y,SILVER,CHROME,p)
        fascia(m,v,face)


def door(m,v,s,a,b,part):
    x = v.width+.004
    h = v.sill
    n = mul(X,s)
    center = (a+b)*.5
    def side(y,z,offset=0):
        return (s*(x+offset),y,z)
    def line(y,z0,z1,width,c,finish=INK):
        m.strip(side(y,z0,.004),side(y,z1,.004),width,n,c,finish,part)
    # Separations, latch and flank liveries are attached to each outer skin.
    for z in (a+.006,b-.006):
        m.strip(side(h-.048,z),side(v.floor+.087,z),.012,n,BLACK,INK,part)
    m.box(side(h-.103,a+.121,.009),(.027,.026,.133),SILVER,CHROME,part,.011)
    if v.name in ("city","luxury","crown"):
        m.strip(side(h-.062,center),side(v.floor+.10,center),.007,n,"384355",INK,part)
        m.box(side(h-.103,center+.12,.01),(.027,.026,.13),SILVER,CHROME,part,.009)
        line(v.floor+.137,a,b,.056,BLACK)
        line(v.floor+.145,a,b,.018,SILVER,CHROME)
    if v.name in ("sport","neon","future"):
        for i,c in enumerate((BLACK,WHITE)):
            y = v.floor+.14+.057*i
            m.face([side(y,a,.003),side(y+.053,a,.003),side(y+.194,b-.012,.003),side(y+.141,b-.012,.003)],n,c,INK if not i else TRIM,part)
    if v.name in ("city","neon","crown"):
        count = 16 if v.name!="city" else 12
        dz = (b-a)/count
        y = h-.211 if v.name!="neon" else h-.145
        for i in range(count):
            z = a+i*dz
            u = y+dz*(i%2)
            m.face([side(u,z,.002),side(u,z+dz,.002),side(u+dz,z+dz,.002),side(u+dz,z,.002)],n,BLACK,INK,part)
    if v.name!="luxury" and not m.coarse:
        y = (h+v.floor)/2+.024
        m.disk(side(y,center,.009),Y,Z,.111,n,WHITE,TRIM,part,14)
        m.disk(side(y,center,.010),Y,Z,.096,n,BLACK,INK,part,14)
        lettering(m,side(y,center,.013),mul(Z,-s),Y,n,v.number,.020,WHITE,INK,part)
    if m.coarse:
        return
    # Driver mirrors sit clear of the A-pillar and travel with the door skin.
    z = min(v.waist[1]-.10,b-.036)
    m.pipe((s*(v.width-.049),h-.03,z),(s*(v.width+.053),h+.064,z+.012),.023,BLACK,INK,part,5)
    m.box((s*(v.width+.071),h+.071,z),(.144,.074,.095),WHITE,TRIM if v.name=="neon" else PAINT,part,.029)
    m.box((s*(v.width+.071),h+.071,z-.049),(.102,.047,.007),"879eb5",CHROME,part)


def cabriolet(m,v):
    # The side quarter lights and rear windscreen are separate breakable panes.
    h,H=v.sill,v.height
    m.box((0,h,-.14),(1.325,.046,1.52),"301933",INK,BODY,.08)
    m.box((0,h+.088,-.68),(1.13,.168,.135),"70304a",INK,BODY,.04)
    m.box((0,h+.196,-.791),(1.01,.148,.021),"426786",GLASS,BACKLIGHT)
    m.box((0,H-.027,.248),(1.174,.057,.193),SILVER,CHROME,BODY,.048)
    m.box((0,h+.036,.486),(1.246,.087,.234),"34283d",INK,BODY,.05)
    for s in (-1,1):
        a=(s*.638,h,.603)
        b=(s*.55,H-.035,.269)
        m.pipe(a,b,.028,SILVER,CHROME)
        m.pipe((s*.649,h+.015,-.87),a,.02,SILVER,CHROME)
        m.face([a,b,(s*.613,h+.147,.036),(s*.652,h,-.44)],mul(X,s),"486184",GLASS,LEFT if s<0 else RIGHT)
        m.box((s*.29,h+.079,-.178),(.478,.259,.121),"b55657",INK,BODY,.052,pitch=.14)
        m.box((s*.29,h+.215,-.19),(.435,.037,.11),"f6c698",INK,BODY,.048)
        m.box((s*.29,h+.257,-.19),(.232,.079,.095),"914049",INK,BODY,.033)
    m.face([(-.635,h,.603),(.635,h,.603),(.55,H-.034,.269),(-.55,H-.034,.269)],Z,"4b6275",GLASS,SCREEN)
    # Driver in a deep amber/cream work jacket, dark cap and collar.
    # Keep the baked seated driver in its own group so the shader can hide it
    # while the handheld DriverRig replaces the same person in combat stances.
    m.box((.29,.905,.010),(.300,.16,.210),"1f2230",INK,DRIVER,.08)    # hips/trousers (tapered)
    m.box((.29,.995,.020),(.400,.34,.250),"bd7a2e",INK,DRIVER,.10)    # broad jacket chest
    m.box((.29,.930,.020),(.330,.10,.225),"bd7a2e",INK,DRIVER,.06)    # waist taper
    m.box((.29,.875,.020),(.360,.04,.235),"1a1b24",INK,DRIVER,.03)    # belt/hem
    m.box((.29,1.010,.125),(.170,.24,.03),"f2e6c8",INK,DRIVER,.02)    # cream chest panel
    m.box((.29,1.120,.095),(.150,.05,.06),"f2e6c8",INK,DRIVER,.02)    # collar inner
    m.box((.24,1.112,.105),(.070,.055,.05),"1a1b24",INK,DRIVER,.02)   # dark collar
    m.box((.34,1.112,.105),(.070,.055,.05),"1a1b24",INK,DRIVER,.02)
    m.box((.12,1.060,.018),(.140,.13,.190),"bd7a2e",INK,DRIVER,.05)   # shoulders
    m.box((.46,1.060,.018),(.140,.13,.190),"bd7a2e",INK,DRIVER,.05)
    m.box((.29,1.165,.030),(.120,.11,.115),"d79c72",INK,DRIVER,.04)   # neck
    m.box((.29,1.255,.040),(.240,.24,.220),"df9868",INK,DRIVER,.06)   # head
    m.box((.29,1.355,.012),(.270,.09,.255),"20162a",INK,DRIVER,.06)   # cap crown
    m.box((.292,1.305,.145),(.290,.035,.150),"20162a",INK,DRIVER,.04, pitch=-.10) # brim
    m.box((.29,1.300,-.010),(.255,.05,.245),"1a1522",INK,DRIVER,.03)  # cap band
    m.box((.255,1.265,.145),(.045,.04,.02),"1a192b",INK,DRIVER,.01)   # eyes
    m.box((.325,1.265,.145),(.045,.04,.02),"1a192b",INK,DRIVER,.01)
    m.box((.29,1.235,.155),(.05,.04,.03),"d8906a",INK,DRIVER,.01)     # nose
    m.box((.29,1.200,.145),(.07,.02,.02),"1a192b",INK,DRIVER,.01)     # mouth
    if not m.coarse:
        m.disk((.29,.935,.324),X,Y,.121,Z,BLACK,INK,BODY,12,.097)
        for s in (-1,1):
            m.pipe((.29+s*.165,1.020,.005),(.29+s*.185,.885,.135),.062,"f2e6c8",INK,DRIVER)  # sleeves
            m.pipe((.29+s*.185,.885,.135),(.29+s*.107,.946,.317),.046,"d3835d",INK,DRIVER)  # forearms
            m.box((.29+s*.102,.951,.319),(.090,.090,.085),"da9160",INK,DRIVER,.03)          # hands on wheel
    # Swept tail fins are stamped with the trunk lid.
    for s in (-1,1):
        outer=[(s*.709,y,z) for y,z in ((.665,-1.432),(.904,-1.432),(.715,-.761),(.645,-.712))]
        inner=[add(a,(-s*.123,0,0)) for a in outer]
        m.band(outer,inner,(s*.64,.719,-1.22),WHITE,PAINT,BOOT)
        m.face(outer,mul(X,s),WHITE,PAINT,BOOT)
        m.face(inner,mul(X,-s),WHITE,PAINT,BOOT)
        m.pipe((s*.659,.905,-1.433),(s*.657,.715,-.761),.015,SILVER,CHROME,BOOT)


def greenhouse(m,v):
    if v.name=="neon":
        cabriolet(m,v)
        roof_sign(m,v,v.height)
        return
    # Four independent panes, with fixed posts and a shadowed cabin behind them.
    h,H = v.sill,v.height
    w,W = v.width-.077,v.glass
    r,f,R,F = v.waist
    cap = H-.044
    def ring(hw,y,a,b):
        return [(-hw,y,a),(hw,y,a),(hw,y,b),(-hw,y,b)]
    bottom = ring(w,h,r,f)
    top = ring(W,cap,R,F)
    ends = (BACKLIGHT,RIGHT,SCREEN,LEFT)
    for i,(normal,glass) in enumerate(zip((mul(Z,-1),X,Z,mul(X,-1)),ends)):
        j = (i+1)%4
        def pane(x,y,off=0):
            return add(lerp(lerp(bottom[i],bottom[j],x),lerp(top[i],top[j],x),y),mul(normal,off))
        def patch(a,b,c,d,color,finish,part,off=0):
            m.face([pane(a,c,off),pane(b,c,off),pane(b,d,off),pane(a,d,off)],normal,color,finish,part)
        # The inset window gasket and the seat backs are exposed by a broken pane.
        patch(0,1,0,.076,BLACK,INK,BODY)
        patch(0,1,.938,1,BLACK,INK,BODY)
        pillar = .117 if i%2 and v.name in ("luxury","neon","crown") else .058
        col = BLACK if v.name in ("future","luxury") else WHITE
        role = INK if col==BLACK else PAINT
        patch(0,pillar+.01,0,1,BLACK,INK,BODY)
        patch(.99-pillar,1,0,1,BLACK,INK,BODY)
        patch(0,pillar,0,1,col,role,BODY,.002)
        patch(1-pillar,1,0,1,col,role,BODY,.002)
        patch(.001,.999,.009,.047,SILVER if v.name!="future" else "63edff",
              CHROME if v.name!="future" else NEON,BODY,.004)
        patch(pillar+.009,1-pillar-.009,.075,.939,"34537a",GLASS,glass,.006)
        # The laminated remnants/wind deflector survive the break.
        if not m.coarse:
            for k in range(8):
                a = pillar+.009+k*(.982-2*pillar)/8
                b = a+(.982-2*pillar)/8
                m.face([pane(a,.075,.003),pane(b,.075,.003),pane((a+b)/2,.128+(k*17%7)*.021,.003)],normal,"506683",CHROME)
        if i%2 and v.name!="future":
            offset = .53 if v.name!="sport" else .37
            if i==3:
                offset=1-offset
            patch(offset-.026,offset+.026,0,1,BLACK,INK,BODY,.012)
            if v.name in ("luxury","city","crown"):
                patch(offset-.016,offset+.016,.043,.95,"657085",CHROME,BODY,.014)
                a=.214 if i==1 else .786
                patch(a-.011,a+.011,.055,.95,BLACK,INK,BODY,.012)
        if i==0 and v.name in ("neon","sport","future"):
            for t in (.18,.36,.54,.72):
                patch(.077,.923,t,t+.029,BLACK,INK,glass,.012)
        if i==2 and v.name in ("neon","sport","future"):
            patch(.067,.933,.78,.932,WHITE,TRIM,glass,.011)
            patch(.068,.932,.833,.905,BLACK,INK,glass,.013)
        if i==2 and not m.coarse:
            for x in (.124,.498):
                m.strip(pane(x,.096,.014),pane(x+.345,.166,.014),.012,normal,BLACK,INK,glass)
    # Opaque glazing costs one pass. The interior appears only when a pane goes.
    m.face(bottom,Y,"191829")
    m.face(top,mul(Y,-1),BLACK)
    for s in (-1,1):
        seat = min(F-.043,.059)
        m.box((s*.283,h+(H-h)*.092,seat),(.347,.19,.109),"232136",INK,BODY,.036)
        m.box((s*.283,h+(H-h)*.403,seat-.015),(.181,.10,.087),"373451",INK,BODY,.027)
        m.box((s*.283,h+(H-h)*.429,seat-.015),(.185,.017,.089),WHITE,TRIM,BODY,.021)
    roof_color,roof_finish = {"neon":("19233a",INK),"city":(WHITE,TRIM),"future":("20244a",GLASS),
                              "luxury":("202436",CHROME)}.get(v.name,(WHITE,PAINT))
    roof = ring(W-.048,H,R+.043,F-.043)
    m.band(top,roof,(0,cap,(R+F)/2),roof_color,roof_finish,BODY)
    m.face(roof,Y,roof_color,roof_finish)
    for s in (-1,1):
        if v.name in ("city","luxury"):
            for z in (F-.14,R+.15):
                m.box((s*(W-.111),H+.021,z),(.046,.051,.102),BLACK)
            m.box((s*(W-.111),H+.058,(R+F)/2),(.046,.032,F-R-.169),SILVER,CHROME,BODY,.019)
        if v.name=="neon":
            m.strip((s*(W-.075),H+.002,F-.049),(s*(W-.075),H+.002,R+.049),.035,Y,WHITE,TRIM)
    roof_sign(m,v,H)


def roof_sign(m,v,H):
    # The sign and its lettering are a single physical part.
    width = .53 if v.name!="future" else .435
    sign_h = .167 if v.name!="future" else .123
    m.box((0,H+.017,v.sign),(width+.035,.035,.207),BLACK,INK,TAXI,.034)
    m.box((0,H+.031+sign_h/2,v.sign),(width,sign_h,.175),"ffcb33",SIGN,TAXI,.028)
    for s in (-1,1):
        lettering(m,(0,H+.031+sign_h/2,v.sign+s*.089),mul(X,s),Y,mul(Z,s),"TAXI",.024 if v.name!="future" else .018,BLACK,INK,TAXI)
        for k in (-1,1):
            m.box((s*(width/2+.001),H+.032+sign_h/2,v.sign+k*.03),(.004,.058,.031),BLACK,INK,TAXI)
    if v.name=="future":
        # Canopy buttresses taper into the engine deck.
        for s in (-1,1):
            outer = [(s*x,y,z) for x,y,z in ((.45,cap-.01,R),(.643,h-.023,-1.42),(.655,h-.02,-.77))]
            m.face(outer,mul(X,s),WHITE,PAINT,BOOT)
            inner = [add(a,(-s*.051,0,.007)) for a in outer]
            m.face(inner,mul(X,-s),BLACK,INK,BOOT)
            m.face([inner[0],outer[0],outer[1],inner[1]],Y,WHITE,TRIM,BOOT)


def wing(m,v):
    z,h = -v.length+.125, v.deck+.235
    if v.name=="sport":
        h+=.082
        for s in (-1,1):
            m.box((s*.456,(v.deck+h)/2,z+.012),(.042,h-v.deck,.129),BLACK,INK,BOOT,.012)
            m.box((s*.765,h,z),(.034,.144,.276),WHITE,PAINT,BOOT,.015)
            m.box((s*.763,h+.06,z),(.043,.025,.265),WHITE,TRIM,BOOT)
        m.box((0,h,z),(1.532,.057,.228),"242440",INK,BOOT,.041,pitch=.084)
        m.box((0,h+.018,z-.103),(1.482,.035,.037),WHITE,TRIM,BOOT)
    if v.name=="future":
        for s in (-1,1):
            m.box((s*.601,h-.126,z),(.066,.25,.20),BLACK,INK,BOOT)
            m.box((s*.557,h,z),(.488,.046,.254),WHITE,TRIM,BOOT,.019,yaw=s*.246)
    if v.name in ("city","luxury"):
        m.box((0,v.height-.032,v.waist[2]-.033),(2*v.glass,.052,.166),BLACK,INK,BOOT,.032)
        m.box((0,v.height-.048,v.waist[2]-.117),(.383,.026,.012),"ff1827",STOP,BOOT)


def fascia(m,v,s):
    p = NOSE if s>0 else TAIL
    w,h,L = v.width, v.nose if s>0 else v.deck, v.length
    n = mul(Z,s)
    front = s>0
    sporty = v.name in ("sport","future")
    classic = v.name in ("city","crown")
    lamp = "e0f9ff" if front else "fe142e"
    lit = LOW if front else STOP
    f = v.floor
    lamp_y = h-(.103 if v.name!="future" else .056)
    def bar(x,y,offset,width,height,depth,col=WHITE,finish=INK,bevel=0):
        m.box((x,y,(L+offset)*s),(width,height,depth),col,finish,p,bevel)
    def panel(x,y,offset,wd,ht,rad,col,finish):
        m.face([(x+i,y+j,(L+offset)*s) for i,j in chamfer(wd,ht,rad)],n,col,finish,p)
    # Permanent bumper beam, vents and crossmember are revealed in a wreck.
    m.box((0,(h+f)/2,s*(L-.077)),(2*w-.13,h-f-.047,.048),"303447",INK,BODY,.02)
    m.box((0,f+.115,s*(L-.041)),(2*w-.164,.071,.058),STEEL,CHROME,BODY,.023)
    for x in (() if m.coarse else (-.41,-.25,.25,.41)):
        m.box((x,(h+f)/2,s*(L-.049)),(.049,(h-f)*.74,.019),BLACK)
    bar(0,(h+f)/2,-.038,2*w-.021,h-f+.006,.133,WHITE,PAINT,.052)
    bar(0,f+.045,.027,2*w+.014,.10,.153,BLACK,INK,.067)
    bar(0,f+.013,.061,2*w+.049,.033,.121,SILVER if classic else WHITE,CHROME if classic else TRIM,.051)
    if v.name=="future":
        for t in (-1,1):
            # The light line sweeps into the fender.
            points = [(t*x,y,s*(L+.039)) for x,y in ((.267,h-.003),(.655,h+.178),(.702,h+.158),(.68,h-.122),(.31,h-.088))]
            m.face(points,n,BLACK,INK,p)
            m.strip((t*.31,h-.043,s*(L+.041)),(t*.658,h+.128,s*(L+.041)),.031,n,lamp,lit,p)
            m.strip((t*.477,h-.012,s*(L+.042)),(t*.658,h+.075,s*(L+.042)),.021,n,WHITE,TRIM,p)
        panel(0,h-.069,.036,.653,.096,.043,BLACK,INK)
        panel(0,h-.058,.039,.636,.015,.006,lamp,lit)
    elif front and v.name in ("neon","city"):
        # Four sealed round rally lamps or two large city lamps.
        panel(0,lamp_y,.035,2*w-.133,.214,.047,BLACK,INK)
        for t in (-1,1):
            for x in ([.417,.579] if v.name=="neon" else [.533]):
                r=.071 if v.name=="neon" else .095
                m.disk((t*x,lamp_y,s*(L+.041)),X,Y,r,n,"a2aec2",CHROME,p)
                m.disk((t*x,lamp_y,s*(L+.045)),X,Y,r*.77,n,lamp,lit,p)
            panel(t*.551,lamp_y-.14,.041,.178,.034,.009,"ff830d",NEON)
    elif v.name=="neon":
        panel(0,h-.148,.037,1.204,.178,.009,BLACK,INK)
        for row in range(2):
            for i in range(row,14,2):
                panel((i-6.5)*.086,h-.191+row*.086,.043,.086,.086,0,WHITE,INK)
        for t in (-1,1):
            panel(t*.65,h-.071,.065,.162,.468,.07,SILVER,CHROME)
            panel(t*.65,h-.069,.072,.128,.424,.054,lamp,lit)
            for k in (-1,1):
                panel(t*.65,h-.069+k*.082,.078,.131,.017,0,"e98849",CHROME)
        bar(0,h-.347,.077,1.47,.133,.116,SILVER,CHROME,.042)
    elif v.name=="luxury":
        panel(0,lamp_y,.035,2*w-.099,.178,.035,BLACK,INK)
        for t in (-1,1):
            for i in range(2):
                panel(t*.523,lamp_y-.023+i*.061,.038,.333,.024,.007,lamp,lit)
            panel(t*.678,lamp_y-.06,.040,.02,.133,.008,lamp,lit)
        if not front:
            panel(0,lamp_y+.036,.039,.79,.019,.006,lamp,lit)
    elif v.name=="sport":
        panel(0,lamp_y,.036,2*w-.137,.156,.035,BLACK,INK)
        for t in (-1,1):
            if front:
                for i in range(3):
                    panel(t*(.371+i*.112),lamp_y+.01*i,.038,.098,.055,.014,lamp,lit)
            else:
                for x in (.396,.568):
                    m.disk((t*x,lamp_y,s*(L+.038)),X,Y,.068,n,lamp,lit,p,12,.033)
    else:
        panel(0,lamp_y,.036,2*w-.105,.199,.03,BLACK,INK)
        for t in (-1,1):
            if v.name=="neon":
                for i in range(3):
                    panel(t*(.358+i*.131),lamp_y,.039,.095,.122,.017,lamp,lit)
            else:
                panel(t*.508,lamp_y,.038,.306,.13,.01,SILVER,CHROME)
                panel(t*.48,lamp_y,.040,.221,.106,.012,lamp,lit)
                panel(t*.62,lamp_y,.041,.048,.103,.006,"ff8118",NEON)
    # Side returns, recessed cooling ducts and amber corner markers.
    for t in (() if m.coarse else (-1,1)):
        z = s*(L-.109)
        m.box((t*(w+.003),lamp_y,z),(.021,.057,.156),BLACK,INK,p,.008)
        m.box((t*(w+.018),lamp_y,z),(.009,.032,.126),"ff8e29" if front else "ff2341",
              NEON if front else STOP,p)
        if v.name in ("sport","future","luxury"):
            for i in range(3):
                m.box((t*(w+.005),f+.137+i*.037,z),(.014,.018,.154),BLACK,INK,p)
    # Front grille or rear apron, exhausts, recessed plate recess.
    avail = h-f
    if front and v.name!="future":
        grille = .654 if classic else .561
        ht = .221 if v.name in ("crown","luxury") else .134
        panel(0,lamp_y,.044,grille+.028,ht+.025,.029,SILVER if classic else "35384c",CHROME)
        panel(0,lamp_y,.046,grille,ht,.024,BLACK,INK)
        if not m.coarse:
            for i in range(-5,6):
                panel(i*grille*.081,lamp_y,.048,.018,ht-.012,.003,SILVER if classic else STEEL,CHROME)
        panel(0,lamp_y,.051,.079,.069,.022,WHITE,TRIM)
        if avail>.395:
            panel(0,f+.163,.037,.836,.122,.028,BLACK,INK)
            for t in (-1,1):
                panel(t*.543,f+.156,.041,.167,.087,.021,"16182a",INK)
                panel(t*.543,f+.156,.044,.128,.034,.007,"ffc253",NEON)
    elif not front:
        for t in (-1,1):
            for x in ([.452,.559] if sporty else [.517]):
                m.disk((t*x,f+.064,s*(L+.108)),X,Y,.048,n,SILVER,CHROME,p,10)
                m.disk((t*x,f+.064,s*(L+.11)),X,Y,.034,n,"070b1a",INK,p,10)
        plate_y = h-.347 if v.name=="neon" else lamp_y-.012 if h>.60 else f+.17
        if v.name=="neon":
            lettering(m,(0,plate_y,-L-.146),mul(X,-1),Y,n,"T"+v.number,.016,BLACK,INK,p)
            panel(0,plate_y,.142,.297,.117,.012,"fff3dd",INK)
            return
        panel(0,plate_y,.053,.303,.134,.022,SILVER,CHROME)
        panel(0,plate_y,.055,.283,.106,.016,"ffd457",INK)
        if not m.coarse:
            lettering(m,(0,plate_y,s*(L+.057)),mul(X,s),Y,n,"T"+v.number,.016,BLACK,INK,p)
        if avail > .33:
            # A stepped undertray and reflectors give the chase view scale.
            panel(0,f+.108,.059,1.36,.148,.059,"14172d",INK)
            if not sporty:
                panel(0,f+.175,.060,1.26,.027,.011,WHITE,CHROME if classic else TRIM)
            for x in (-.56,.56):
                panel(x,f+.145,.064,.133,.027,.007,"ff293a",STOP)
            if v.name in ("city","luxury"):
                panel(0,lamp_y-.143,.047,.286,.045,.018,"1d2137",INK)
                panel(0,lamp_y-.135,.049,.21,.012,.004,SILVER,CHROME)
        for x in (() if m.coarse else (-.298,-.152,0,.152,.298)):
            m.box((x,f+.054,s*(L+.085)),(.026,.127,.145),"292947",INK,p,.011)
    if v.name in ("luxury","city"):
        bar(0,f+.093,.077,1.202,.062,.08,"aab4c1",CHROME,.029)
    if v.name=="crown":
        for t in (-1,1):
            bar(t*.314,f+.13,.111,.062,.177,.067,BLACK,INK,.017)


def tuning(m,v):
    # Optional modules are hidden by the same bit mask as the detachable skins.
    # Stage marks use their own IDs so the garage preview reflects each purchase.
    for i in range(3):
        # Short exhaust stacks below the rear lip, sidewall inlays, crash bar.
        for s in (-1,1):
            x = s*(.325-i*.095)
            m.box((x,v.floor+.075,-v.length-.114),(.081,.066,.092),STEEL,CHROME,12+i,.014)
            m.box((x,v.floor+.075,-v.length-.162),(.06,.036,.012),"58e2ff",PIPE,12+i)
            m.box((s*(v.width+.018),v.floor+.081,-.355+i*.146),(.052,.089,.088),WHITE,TRIM,15+i,.012,pitch=-.38)
            z = v.length+.122
            if i==0:
                m.pipe((s*.317,v.floor+.014,z),(s*.317,v.floor+.246,z),.033,"6a7183",CHROME,18)
            if i==1:
                m.pipe((s*.317,v.floor+.136,z),(s*.608,v.floor+.128,z-.032),.026,"6a7183",CHROME,19)
            if i==2:
                m.pipe((s*.618,v.floor+.176,z-.028),(s*.618,v.floor+.032,z-.028),.029,WHITE,TRIM,24)
    for part,y in ((18,.227),(19,.128),(24,.053)):
        m.pipe((-.318,v.floor+y,v.length+.122),(.318,v.floor+y,v.length+.122),.022,
               "677388" if part!=24 else WHITE,CHROME if part!=24 else TRIM,part)


def form_panels(m,v):
    # Pull front and rear corners around the wheel wells. Apply the same die to
    # lamps, badges, skins and their hidden backing plates before splitting parts.
    style = {"neon":(.047,.072), "city":(.065,.055), "sport":(.104,.121),
             "future":(.122,.149), "luxury":(.061,.069), "crown":(.082,.088)}
    taper,cut = style[v.name]
    def point(q):
        x,y,z=q
        end = max(0,min(1,(abs(z)-v.length+.335)/.335))
        if y > v.sill+.065:
            return q
        shoulder = min(1,abs(x)/v.width)
        crown = max(0,1-(x/v.width)**2)
        delta = max(0,min(1,(y-v.floor)/.33))
        ex = taper*end*end
        ez = cut*end*shoulder**2*.84
        if v.name=="future" and z>0:
            ez *= 1.25
        return (x*(1-ex),y+.010*crown*delta*end,z-math.copysign(ez,z))
    # Give wide strips the same bends as the fascia underneath them. Otherwise
    # straight lines between their end points would cut into the rounded nose.
    def slice_at(points, axis, value):
        left,right=[],[]
        for i,b in enumerate(points):
            a = points[i-1]
            if (a[axis]-value)*(b[axis]-value)<0:
                q = lerp(a,b,(value-a[axis])/(b[axis]-a[axis]))
                left.append(q)
                right.append(q)
            if b[axis] <= value:
                left.append(b)
            if b[axis] >= value:
                right.append(b)
        return [piece for piece in (left,right) if len(piece)>=3]

    for part,faces in m.groups.items():
        if 20<=part<=23 or part in (7,8,9,10,11,15,16,17):
            continue
        baked = []
        for points,n,c,f in faces:
            if all(abs(q[2]) < v.length-.335 or q[1] > v.sill+.065 for q in points):
                baked.append((points,n,c,f))
                continue
            cuts = [points]
            planes = [(2,side*(v.length-.335)) for side in (-1,1)]
            planes += [(0,j*.178) for j in range(-3,4)]
            if m.coarse:
                planes = planes[:2] + [(0, j*.356) for j in range(-1,2)]
            for axis,value in planes:
                split=[]
                for face in cuts:
                    if min(q[axis] for q in face)<value-.0001 and max(q[axis] for q in face)>value+.0001:
                        split.extend(slice_at(face,axis,value))
                    else:
                        split.append(face)
                cuts=split
            for face in cuts:
                shaped=list(map(point,face))
                normal = unit(cross(sub(shaped[-1],shaped[0]),sub(shaped[1],shaped[0])))
                if length(normal)<.9: normal=n
                baked.append((shaped,normal,c,f))
        m.groups[part]=baked


def form(v,coarse=False):
    m=Builder(coarse)
    chassis(m,v)
    greenhouse(m,v)
    wing(m,v)
    wheels(m,v)
    if not coarse:
        tuning(m,v)
    form_panels(m,v)
    return m


def lod_indices(hi,lo):
    # Godot takes one vertex buffer plus several index buffers. Share every
    # identical corner between them, including paint and damage module tags.
    def corners(mesh):
        xyz,nrm,col,uv,_=mesh
        for i,c in enumerate(col):
            yield (tuple(xyz[3*i:3*i+3]),tuple(nrm[3*i:3*i+3]),c,tuple(uv[2*i:2*i+2]))
    cache={key:i for i,key in enumerate(corners(hi))}
    mapping=[]
    for key in corners(lo):
        if key not in cache:
            cache[key]=len(hi[2])
            hi[0].extend(key[0])
            hi[1].extend(key[1])
            hi[2].append(key[2])
            hi[3].extend(key[3])
        mapping.append(cache[key])
    return [mapping[i] for i in lo[-1]]


def build(v):
    m=form(v)
    data = {"name":v.name,"paint":v.paint,"trim":v.trim,"number":v.number,
            "mount":[0,v.height-.21,v.sign],"axles":[v.width-.055,v.radius-.21,v.front,v.rear],
            "body":m.compile(),"parts":[]}
    data["distant"]=lod_indices(data["body"],form(v,True).compile())
    assert len(data["distant"]) < len(data["body"][-1]) // 2
    for i in range(1,12):
        points = [p for face in m.groups[i] for p in face[0]]
        pivot = tuple((min(col)+max(col))/2 for col in zip(*points))
        data["parts"].append([sub(pivot,(0,.21,0)),m.compile([i],pivot)])
    print(v.name,len(data["body"][0])//3,"vertices",len(data["body"][-1])//3,"triangles,",len(data["distant"])//3,"at distance")
    return data


if __name__=="__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--godot",default="godot")
    parser.add_argument("models",nargs="*")
    args=parser.parse_args()
    root=Path(__file__).resolve().parents[2]
    with tempfile.TemporaryDirectory() as d:
        output = Path(d)/"fleet.json"
        output.write_text(json.dumps([build(v) for v in FLEET if not args.models or v.name in args.models], separators=(",",":")))
        # Run the baker without starting gameplay autoloads or touching player data.
        (Path(d)/"project.godot").write_text("config_version=5\n")
        destination = root/"assets/coachworks"
        destination.mkdir(exist_ok=True)
        subprocess.run([args.godot,"--headless","--path",d,"--script",str(root/"tools/coachworks/bake.gd"),
                        "--",str(output),str(destination)],check=True)

"""Décharge du secteur 1 : pylône effondré, abri en tôle, grillage et portail métallique.

Pièces (avant -Y Blender = +Z Unity, origine au centre de la base de la boîte englobante) :
- Pylon : pylône électrique en treillis plié à 3,2 m : souche debout sur ses dés de béton, fût couché
  vers l'arrière jusqu'au sol, trois consoles, isolateurs et câbles tombés. On passe sous le fût.
- Shelter : abri de 3,3 x 2,6 m en tôles ondulées dépareillées, ouvert à l'avant, banc et poêle.
- Fence : travée de grillage de 3 m raccordable bout à bout le long de X (poteaux à +/- 0,75 m, mailles
  de période MESH_STEP aux deux extrémités), barbelés, trou rapiécé d'une tôle.
- Gate : portail de 4,5 m à deux vantaux, droit fermé, gauche ouvert vers l'arrière (passage de 2 m).
  L'axe des poteaux, à aligner sur celui du grillage, est à GATE_POST de l'avant de la pièce (il n'est
  pas à l'origine, à cause du vantail ouvert) ; le décalage est affiché à la génération.

Primitives, règles (UV 64 px/m, "Col" = ombrage ambiant x teinte, COL_), contrôles et relecture des FBX :
gen_sector1_a.py. Texture prévue : T_RustedMetal.
Contrôles propres : raccord du grillage, pylône posé au sol.

Sorties :
- Assets/_Project/Art/Models/Sector1/SM_Sector1_<Pièce>.fbx
- Docs/sector1_b_preview.png : 3/4 avant, 3/4 arrière, colliders (échelle propre à chaque pièce, repères
  de 1,8 m), puis les pièces assemblées à la même échelle.

Exécution :
    blender --background --factory-startup --python-exit-code 1 --python gen_sector1_b.py
"""

import math
import os
import random
import sys

import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import harmont_common as hc  # noqa: E402
import gen_sector1_a as s1  # noqa: E402
from gen_sector1_a import (BLUE, BURNT, DARK, GREEN, OCHRE, ORANGE, RUBBLE, RUST, TYRE,  # noqa: E402
                           Parts, about, box, extrude_x, frustum, hexa, move, prism, tilted, tube)

PREVIEW = os.path.join(s1.ROOT, "Docs", "sector1_b_preview.png")

STEEL = (0.72, 0.74, 0.78)
WIRE = (0.8, 0.82, 0.84)
CERAMIC = (0.5, 0.3, 0.24)
WOOD = (0.62, 0.52, 0.4)

MESH_STEP = 0.15        # période horizontale des mailles : divise la travée de 3 m
FENCE_HALF = 1.5
GATE_POST = 0.08        # demi-côté des poteaux du portail
GATE_HALF = 2.25


# --- Primitives propres --------------------------------------------------------

def strut(p0, p1, r, n=4):
    return prism(p0, p1, r, n=n, roll=math.pi / n)


def polyline(points, r, n=3):
    return [strut(a, b, r, n) for a, b in zip(points, points[1:])]


def sheet(origin, along, across, length, width, waves, depth=0.028, thick=0.012):
    """Tôle ondulée : ondes en zigzag réparties sur width, extrudées sur length."""
    a, c = Vector(along).normalized(), Vector(across).normalized()
    n = a.cross(c)
    m = Matrix((a, c, n)).transposed().to_4x4()
    m.translation = Vector(origin)
    crest = [(i * width / (2 * waves), depth / 2 * (-1) ** i) for i in range(2 * waves + 1)]
    return move(extrude_x(crest + [(y, z - thick) for y, z in reversed(crest)], 0, length), m)


def inside(p, poly):
    odd = False
    for (ax, az), (bx, bz) in zip(poly, poly[1:] + poly[:1]):
        if (az > p[1]) != (bz > p[1]) and p[0] < ax + (p[1] - az) * (bx - ax) / (bz - az):
            odd = not odd
    return odd


def clip(p, q, outer, holes):
    """Morceaux du segment pq (plan x, z) situés dans outer et hors des trous."""
    d = (q[0] - p[0], q[1] - p[1])
    cuts = {0.0, 1.0}
    for poly in [outer] + holes:
        for a, b in zip(poly, poly[1:] + poly[:1]):
            e = (b[0] - a[0], b[1] - a[1])
            det = d[0] * e[1] - d[1] * e[0]
            if abs(det) < 1e-9:
                continue
            w = (a[0] - p[0], a[1] - p[1])
            t, u = (w[0] * e[1] - w[1] * e[0]) / det, (w[0] * d[1] - w[1] * d[0]) / det
            if 0 < t < 1 and -1e-9 <= u <= 1 + 1e-9:
                cuts.add(t)
    cuts = sorted(cuts)

    def at(t):
        return p[0] + d[0] * t, p[1] + d[1] * t

    pieces = []
    for t0, t1 in zip(cuts, cuts[1:]):
        mid = at((t0 + t1) / 2)
        if math.hypot(*d) * (t1 - t0) > 0.03 and inside(mid, outer) and not any(inside(mid, h) for h in holes):
            pieces.append((at(t0), at(t1)))
    return pieces


def chain_link(outer, holes=(), r=0.006):
    """Mailles losangées à 45° : fils des deux sens, légèrement décalés en Y, coupés au contour."""
    xs, zs = [p[0] for p in outer], [p[1] for p in outer]
    x0, x1, z0, h = min(xs), max(xs), min(zs), max(zs) - min(zs)
    wires = []
    for k in range(math.floor((x0 - h) / MESH_STEP), math.ceil((x1 + h) / MESH_STEP) + 1):
        x = k * MESH_STEP
        for s in (1, -1):
            for a, b in clip((x, z0), (x + s * h, z0 + h), outer, list(holes)):
                wires.append(prism((a[0], s * 0.004, a[1]), (b[0], s * 0.004, b[1]), r, n=3))
    return wires


# --- Pylône effondré -------------------------------------------------------------

BREAK_Z, BREAK_HALF, TIP_Z = 3.2, 0.85, 12.6


def corners(half, z):
    return [Vector((sx * half, sy * half, z)) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]


def lattice(p, levels, cross):
    """Fût à quatre montants ; levels : (demi-côté, z). cross : croix par panneau, sinon diagonale alternée."""
    rings = [corners(h, z) for h, z in levels]
    for i in range(4):
        p.put(STEEL, strut(rings[0][i], rings[-1][i], 0.07))
    for k, (lo, hi) in enumerate(zip(rings, rings[1:])):
        for i in range(4):
            j = (i + 1) % 4
            p.put(RUST, strut(hi[i], hi[j], 0.035))
            if cross or (i + k) % 2:
                p.put(RUST, strut(lo[i], hi[j], 0.035))
            if cross or not (i + k) % 2:
                p.put(RUST, strut(lo[j], hi[i], 0.035))


def pylon():
    p = Parts()

    def half_low(z):
        return 1.25 + (BREAK_HALF - 1.25) * z / BREAK_Z

    def half_up(z):
        return BREAK_HALF + (0.26 - BREAK_HALF) * (z - BREAK_Z) / (TIP_Z - BREAK_Z)

    lattice(p, [(half_low(z), z) for z in (0.25, 1.75, BREAK_Z)], True)
    for c in corners(half_low(0.2), 0):
        p.put(RUBBLE, frustum((c.x, c.y, 0), (0.32, 0.32), (c.x, c.y, 0.34), (0.24, 0.24)))
    # Montants avant arrachés : moignons tordus au-dessus de la cassure
    for s, bend in ((1, (0.10, -0.32, 0.50)), (-1, (-0.22, -0.12, 0.38))):
        a = Vector((s * BREAK_HALF, -BREAK_HALF, BREAK_Z - 0.03))
        p.put(STEEL, strut(a, a + Vector(bend), 0.065))

    # Fût supérieur, dans le repère du pylône debout
    up = Parts()
    levels = [BREAK_Z + 0.05, 4.9, 6.5, 8.0, 9.4, 10.6, 11.6, TIP_Z]
    lattice(up, [(half_up(z), z) for z in levels], False)
    arms = ((8.0, 2.5, 0.85), (9.8, 2.9, 0.75), (11.5, 2.0, 0.6))
    for z, reach, rise in arms:
        for s in (1, -1):
            tip = Vector((s * reach, 0, z + 0.08))
            roots = [Vector((s * half_up(zz), sy * half_up(zz), zz)) for zz in (z, z + rise) for sy in (-1, 1)]
            for root in roots:
                up.put(STEEL, strut(root, tip, 0.04))
            for f in (0.33, 0.66):
                ring = [r.lerp(tip, f) for r in roots]
                for i, j in ((0, 1), (0, 2), (1, 3)):
                    up.put(RUST, strut(ring[i], ring[j], 0.025))
            up.put(RUST, strut(roots[0], roots[1].lerp(tip, 0.33), 0.025),
                   strut(roots[1].lerp(tip, 0.33), roots[0].lerp(tip, 0.66), 0.025))
    ax, ay = half_up(TIP_Z), TIP_Z + 0.75
    for c in corners(ax, TIP_Z):
        up.put(STEEL, strut(c, (0, 0, ay), 0.045))

    # Bascule autour de l'arête arrière de la souche, jusqu'à toucher le sol
    pivot = Vector((0, BREAK_HALF, BREAK_Z))
    roll = Matrix.Rotation(math.radians(6), 4, "Z")

    def fallen(angle):
        return about(pivot, Matrix.Rotation(-angle, 4, "X") @ roll)

    verts = [v for faces, _ in up for vs, _ in faces for v in vs]
    lo, hi = math.radians(90), math.radians(130)
    for _ in range(40):
        mid = (lo + hi) / 2
        lo, hi = (mid, hi) if min((fallen(mid) @ v).z for v in verts) > 0 else (lo, mid)
    m = fallen(lo)
    p += up.moved(m)

    # Isolateurs pendants et câbles traînant au sol
    for (z, reach, _), s, run in ((arms[0], 1, ((0.2, 1.0), (-0.3, 2.2), (0.1, 3.8))),
                                  (arms[1], -1, ((0.3, -0.9), (0.1, -2.0), (0.6, -3.6), (0.2, -5.2))),
                                  (arms[0], -1, ((-0.2, 0.8), (0.3, 1.9)))):
        tip = m @ Vector((s * reach, 0, z + 0.08))
        length = min(0.85, tip.z - 0.12)
        end = tip - Vector((0, 0, length))
        p.put(DARK, strut(tip, end, 0.015, 3))
        for k in range(max(1, int(length / 0.17))):
            zc = tip.z - 0.12 - k * 0.16
            p.put(CERAMIC, prism((tip.x, tip.y, zc - 0.05), (tip.x, tip.y, zc), 0.10, 0.05, n=6))
        p.put(DARK, *polyline([end] + [Vector((end.x + dx, end.y + dy, 0.02)) for dx, dy in run], 0.016))

    a, b = half_low(0) + 0.06, BREAK_HALF + 0.05
    cols = [frustum((0, 0, 0), (a, a), (0, 0, BREAK_Z), (b, b)),
            move(frustum((0, 0, BREAK_Z), (BREAK_HALF, BREAK_HALF), (0, 0, TIP_Z + 0.2), (0.2, 0.2)), m)]
    for z, reach, rise in arms:
        cols.append(move(hexa([Vector((x, y, zz)) for zz in (z - 0.03, z + rise * 0.55) for y in (-0.16, 0.16)
                               for x in (-reach, reach)]), m))
    return p, cols


# --- Abri en tôle -----------------------------------------------------------------

def shelter():
    p = Parts()
    rng = random.Random(17)
    w, d = 1.6, 1.3

    def roof_z(y):
        return 2.36 - (y + d) * 0.40 / (2 * d)

    # Ossature de tubes
    for x in (-w, w):
        for y in (-d, d):
            p.put(STEEL, strut((x, y, 0), (x, y, roof_z(y) - 0.03), 0.05))
        p.put(STEEL, strut((x, -d - 0.02, roof_z(-d) - 0.05), (x, d + 0.02, roof_z(d) - 0.05), 0.045),
              strut((x, -d, 1.05), (x, d, 1.05), 0.035))
    for y in (-d, 0.0, d):
        p.put(STEEL, strut((-w, y, roof_z(y) - 0.05), (w, y, roof_z(y) - 0.05), 0.045))
    p.put(STEEL, strut((-w, d, 1.05), (w, d, 1.05), 0.035), strut((0, d, 0), (0, d, roof_z(d) - 0.05), 0.045))

    # Bardage : tôles dépareillées, posées à l'extérieur de l'ossature
    def cladding(x, y, across, width, height, tint, base=0.02):
        lean = Vector((0, 0, 1)) + Vector(across) * rng.uniform(-0.012, 0.012)
        p.put(tint, sheet((x, y, base), lean, across, height, width, 4))

    for i, tint in enumerate((GREEN, RUST, BLUE, RUST)):
        cladding(-w - 0.02 + i * 0.81, d + 0.07 + 0.012 * (i % 2), (1, 0, 0), 0.83,
                 roof_z(d) - 0.06 - 0.05 * (i % 3), tint)
    for i, tint in enumerate((RUST, ORANGE, GREEN)):
        y = -d - 0.02 + i * 0.88
        cladding(-w - 0.07 - 0.012 * (i % 2), y, (0, 1, 0), 0.89, roof_z(y + 0.89) - 0.05, tint)
        # Flanc droit : tôle avant coupée à mi-hauteur
        cladding(w + 0.07 + 0.012 * (i % 2), y, (0, 1, 0), 0.89,
                 1.12 if i == 0 else roof_z(y + 0.89) - 0.05, (OCHRE, RUST, RUST)[i])

    # Toit : quatre tôles, la troisième de travers, lestées
    slope = Vector((0, 2 * d, roof_z(d) - roof_z(-d))).normalized()
    for i, tint in enumerate((RUST, BLUE, OCHRE, RUST)):
        skew = Matrix.Rotation(math.radians(-5 if i == 2 else 0), 4, "Z")
        along = skew @ -slope
        p.put(tint, sheet((-1.80 + i * 0.89 + (0.12 if i == 2 else 0), d + 0.22, roof_z(d + 0.22) + 0.025
                           + (0.03 if i % 2 else 0) + (0.02 if i == 2 else 0)),
                          along, skew @ Vector((1, 0, 0)), 2.95, 0.93, 4))
    pitch = math.degrees(math.atan2(slope.z, slope.y))
    p.put(TYRE, move(tube((0, 0, 0), (0, 0, 0.17), 0.29, 0.18, 10),
                     tilted((-0.65, -0.35, roof_z(-0.35) + 0.075), pitch, 0, 0)))
    for x, y, rz in ((0.55, 0.75, 20), (1.05, -0.95, -35)):
        p.put(RUBBLE, box(-0.17, -0.10, 0, 0.17, 0.10, 0.13, tilted((x, y, roof_z(y) + 0.08), pitch, 0, rz)))

    # Banc de planches sur parpaings, caisse, poêle fait d'un fût et sa cheminée
    for x in (-1.25, 0.15):
        p.put(RUBBLE, box(x - 0.10, 0.72, 0, x + 0.10, 1.12, 0.38))
    for k in range(3):
        y = 0.68 + k * 0.165
        p.put(WOOD, box(-1.45 + 0.03 * k, y, 0.38, 0.38 - 0.04 * k, y + 0.15, 0.42))
    p.put(WOOD, box(-0.28, -0.19, 0, 0.28, 0.19, 0.34, tilted((-1.15, -0.45, 0), 0, 0, 14)),
          box(-0.31, -0.22, 0.34, 0.31, 0.22, 0.37, tilted((-1.15, -0.45, 0), 0, 0, 14)))
    sx, sy = 1.12, 0.78
    for k in range(3):
        a = 2 * math.pi * k / 3
        p.put(DARK, strut((sx + 0.18 * math.cos(a), sy + 0.18 * math.sin(a), 0),
                          (sx + 0.18 * math.cos(a), sy + 0.18 * math.sin(a), 0.16), 0.025))
    p.put(BURNT, prism((sx, sy, 0.15), (sx, sy, 0.82), 0.27, n=10, roll=math.pi / 10))
    p.put(DARK, box(sx - 0.12, sy - 0.29, 0.30, sx + 0.12, sy - 0.24, 0.55),
          prism((sx, sy, 0.80), (sx, sy, 2.62), 0.055, n=6), prism((sx, sy, 2.60), (sx, sy, 2.70), 0.13, 0.03, n=6))

    e = 0.09
    side_top = [(-d, 0.0), (d + e, 0.0), (d + e, roof_z(d + e)), (-d, roof_z(-d))]
    y1 = -d - 0.02 + 0.88
    cols = [box(-w - e, d, 0, w + e, d + e + 0.02, roof_z(d)),
            extrude_x(side_top, -w - e, -w),
            extrude_x([(y1, 0.0), (d + e, 0.0), (d + e, roof_z(d + e)), (y1, roof_z(y1))], w, w + e),
            box(w, -d, 0, w + e, y1, 1.12),
            extrude_x([(-d - 0.16, roof_z(-d - 0.16)), (d + 0.22, roof_z(d + 0.22)),
                       (d + 0.22, roof_z(d + 0.22) + 0.10), (-d - 0.16, roof_z(-d - 0.16) + 0.10)], -1.8, 1.8),
            box(-1.45, 0.68, 0, 0.38, 1.16, 0.42),
            box(sx - 0.24, sy - 0.24, 0, sx + 0.24, sy + 0.24, 2.6)]
    return p, cols


# --- Grillage -----------------------------------------------------------------------

def fence():
    p = Parts()
    top, half = 1.95, FENCE_HALF - 0.004
    sag = [(-half, top), (-0.75, top), (0.05, top - 0.16), (0.75, top), (half, top)]
    outer = [(-half, 0.06), (half, 0.06)] + sag[::-1]
    hole = [(0.18, 0.55), (0.46, 0.48), (0.62, 0.80), (0.50, 1.12), (0.27, 1.05), (0.12, 0.82)]
    tear = [(-0.52, 1.30), (-0.30, 1.22), (-0.22, 1.48), (-0.40, 1.62)]
    p.put(WIRE, *chain_link(outer, [hole, tear]))
    for x in (-0.75, 0.75):
        p.put(STEEL, prism((x, 0, 0), (x, 0, 2.42), 0.04, n=6), prism((x, 0, 2.42), (x, 0, 2.46), 0.05, 0.02, n=6))
    for z in (0.06, 1.0):
        p.put(DARK, strut((-half, 0, z), (half, 0, z), 0.009, 3))
    p.put(DARK, *polyline([(x, 0, z) for x, z in sag], 0.010))
    # Barbelés : trois rangs, le deuxième détendu entre les poteaux
    for z, drop in ((2.08, 0.03), (2.22, 0.12), (2.36, 0.02)):
        p.put(RUST, *polyline([(-half, 0, z), (-0.75, 0, z), (0, 0, z - drop), (0.75, 0, z), (half, 0, z)], 0.007))
        for k in range(10):
            x = -1.35 + 0.3 * k
            zb = z - drop * max(0.0, 1 - abs(x) / 0.75)
            p.put(RUST, prism((x - 0.02, -0.03, zb - 0.025), (x + 0.02, 0.03, zb + 0.025), 0.005, n=3))
    # Tôle fixée sur le trou
    p.put(OCHRE, sheet((0.66, -0.035, 0.40), (0.03, 0, 1), (-1, 0, 0), 0.80, 0.60, 4))
    return p, [box(-FENCE_HALF, -0.05, 0, FENCE_HALF, 0.05, 2.44)]


# --- Portail -----------------------------------------------------------------------

LEAF = 2.03


def gate_leaf(tint, patch):
    """Vantail dans son repère : gond en x = 0, vers +X."""
    p = Parts()
    z0, zm, z1, r = 0.10, 1.12, 2.12, 0.036

    def bar(a, b, rr=r):
        p.put(tint, strut((a[0], 0, a[1]), (b[0], 0, b[1]), rr))

    for x in (0.03, LEAF - 0.03):
        bar((x, z0 - 0.025), (x, z1 + 0.025))
    for z in (z0, zm, z1):
        bar((0.03, z), (LEAF - 0.03, z))
    p.put(tint, box(0.05, -0.008, z0 + 0.01, LEAF - 0.05, 0.008, zm - 0.01))
    bar((0.05, z0 + 0.03), (LEAF - 0.05, zm - 0.03), 0.026)
    bar((LEAF / 2, zm), (LEAF / 2, z1), 0.026)
    p.put(WIRE, *chain_link([(0.05, zm), (LEAF - 0.05, zm), (LEAF - 0.05, z1), (0.05, z1)]))
    for z in (0.35, 1.85):                                                  # gonds
        p.put(DARK, prism((-0.02, 0, z - 0.09), (-0.02, 0, z + 0.09), 0.028, n=6),
              box(-0.02, -0.035, z - 0.03, 0.32, 0.035, z + 0.03))
    if patch:
        p.put(RUST, box(0.55, -0.030, 0.32, 1.10, 0.030, 0.78))
    return p


def gate():
    p = Parts()
    post, px = GATE_POST, GATE_HALF - GATE_POST
    for s in (1, -1):
        p.put(STEEL, box(s * px - post, -post, 0, s * px + post, post, 2.30))
        p.put(DARK, frustum((s * px, 0, 2.30), (post, post), (s * px, 0, 2.38), (0.02, 0.02)))
    hx = GATE_HALF - 2 * post - 0.05
    # Droit (-X) fermé, gauche (+X) ouvert de 85° vers l'arrière et affaissé
    closed = Matrix.Translation((-hx, 0, 0))
    opened = (Matrix.Translation((hx, 0, 0)) @ Matrix.Rotation(math.radians(95), 4, "Z")
              @ Matrix.Rotation(math.radians(1.5), 4, "Y"))
    p += gate_leaf(GREEN, False).moved(closed)
    p += gate_leaf(GREEN, True).moved(opened)
    # Verrou de sol, serrure et chaîne rompue sur le vantail fermé
    x = -hx + LEAF - 0.10
    p.put(DARK, prism((x, -0.05, 0.0), (x, -0.05, 0.75), 0.016, n=6), box(x - 0.09, -0.06, 1.02, x + 0.09, 0.06, 1.22))
    links = [(x + 0.06, 1.24), (x + 0.12, 1.10), (x + 0.08, 0.94), (x + 0.11, 0.78), (x + 0.09, 0.62)]
    p.put(RUST, *polyline([(a, -0.055, z) for a, z in links], 0.018, 4))
    p.put(OCHRE, box(links[-1][0] - 0.045, -0.075, 0.51, links[-1][0] + 0.045, -0.035, 0.62))

    leaf = box(0, -0.04, 0.05, LEAF, 0.04, 2.15)
    cols = [box(s * px - post, -post, 0, s * px + post, post, 2.38) for s in (1, -1)]
    return p, cols + [move(leaf, closed), move(leaf, opened)]


# Constructeur, triangles max, cotes attendues x, y, z (m)
PIECES = {
    "Pylon": (pylon, 2600, (5.88, 12.11, 4.86)),
    "Shelter": (shelter, 1800, (3.60, 2.99, 2.70)),
    "Fence": (fence, 1300, (3.00, 0.10, 2.46)),
    "Gate": (gate, 1200, (4.50, 2.16, 2.38)),
}


# --- Contrôles propres ----------------------------------------------------------------

def check_fence_tiling(obj):
    """Les fils coupés aux deux extrémités de la travée doivent se faire face."""
    ends = []
    for s in (-1, 1):
        ends.append(sorted({round(v.co.z, 2) for v in obj.data.vertices if s * v.co.x > FENCE_HALF - 0.012}))
    far = [z for a, b in (ends, ends[::-1]) for z in a if min((abs(z - o) for o in b), default=9) > 0.03]
    return [f"{obj.name} : raccord manquant à z = {far}"] if far or not ends[0] else []


def check_pylon_rest(obj):
    """Le bout du fût couché touche le sol."""
    _, mx = s1.bounds(obj.data)
    low = min(v.co.z for v in obj.data.vertices if v.co.y > mx[1] - 2.5)
    return [f"{obj.name} : fût à {low:.2f} m du sol"] if low > 0.03 else []


def gate_line(obj):
    """Position en Y (Blender) de l'axe des poteaux du portail."""
    return s1.bounds(obj.data)[0][1] + GATE_POST


# --- Planche ------------------------------------------------------------------------------

def render_preview(pieces):
    scene = bpy.context.scene
    tex_mat = s1.preview_material("M_Sector1Preview", s1.TEXTURE)
    col_mat = s1.flat_material("M_Collider", (0.12, 0.5, 0.2))
    elev = math.radians(24)
    face_cam = (math.pi / 2 - elev, 0, 0)
    pole = s1.build_mesh("SM_Scale", [(box(-0.05, -0.05, 0, 0.05, 0.05, 1.8), RUST)], keep_bottom=False)[0]
    pole.materials.append(s1.flat_material("M_Scale", (0.6, 0.15, 0.1)))

    def place(data, loc, angle=0.0, scale=1.0):
        inst = bpy.data.objects.new("View", data)
        inst.location, inst.scale = loc, (scale,) * 3
        inst.rotation_euler = (0, 0, math.radians(angle))
        bpy.context.collection.objects.link(inst)

    # Colonne, échelle et angles de vue (avant, arrière), écart du repère
    layout = {"Pylon": (-13.2, 0.72, 50, 235, 5.4), "Shelter": (-3.6, 1.35, -35, 145, 3.4),
              "Fence": (4.6, 1.75, -25, 155, 3.4), "Gate": (13.6, 1.4, -25, 155, 4.2)}
    rows = (38.0, 19.0, 0.0)
    for key, (obj, col, _, _) in pieces.items():
        x, k, front, back, gap = layout[key]
        obj.data.materials.append(tex_mat)
        col.data.materials.append(col_mat)
        obj.hide_render = col.hide_render = True
        for y, angle, data in zip(rows, (front, back, front), (obj.data, obj.data, col.data)):
            place(data, (x, y, 0), angle, k)
            place(pole, (x - gap, y, 0), 0, k)
        mn, mx = s1.bounds(obj.data)
        size = " x ".join(f"{mx[a] - mn[a]:.2f}" for a in range(3)).replace(".", ",")
        for y, text in zip(rows, (f"{key}  {s1.tri_count(obj.data)} tris", f"{size} m",
                                  f"collider {s1.tri_count(col.data)} tris")):
            s1.add_label(text, (x, y - 5.6, 0.05), 0.6, face_cam)

    # Pièces assemblées à la même échelle : clôture, portail, abri et pylône derrière
    y, k = -31.0, 1.35
    data = {key: piece[0].data for key, piece in pieces.items()}
    for i in (-2, -1, 1, 2):
        place(data["Fence"], (math.copysign((GATE_HALF + FENCE_HALF + (abs(i) - 1) * 2 * FENCE_HALF) * k, i), y, 0),
              0, k)
    place(data["Gate"], (0, y - gate_line(pieces["Gate"][0]) * k, 0), 0, k)
    place(data["Shelter"], (-5.6 * k, y + 4.0 * k, 0), 18, k)
    place(data["Pylon"], (4.2 * k, y + 6.0 * k, 0), -62, k)
    place(pole, (0.9 * k, y - 0.6 * k, 0), 0, k)
    s1.add_label("Assemblage, repères de 1,8 m", (0, y - 3.2, 0.05), 0.6, face_cam)

    bpy.ops.mesh.primitive_plane_add(size=200, location=(0, 0, 0))
    bpy.context.active_object.data.materials.append(s1.flat_material("M_Ground", (0.08, 0.08, 0.075)))
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 3.5
    sun.rotation_euler = (math.radians(45), 0, math.radians(-35))
    bpy.context.collection.objects.link(sun)
    world = bpy.data.worlds.new("World")
    background = world.node_tree.nodes["Background"]
    background.inputs["Color"].default_value = (0.35, 0.37, 0.4, 1)
    background.inputs["Strength"].default_value = 1.4
    scene.world = world

    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = 40
    cam.data.clip_end = 300
    cam.rotation_euler = face_cam
    cam.location = Vector((0, 6.5, 0)) + Vector((0, -math.cos(elev), math.sin(elev))) * 90
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 2800, 2520
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "Standard"
    scene.render.image_settings.file_format = "PNG"
    scene.render.filepath = PREVIEW
    bpy.ops.render.render(write_still=True)


# --- Principal -------------------------------------------------------------------------------

def main():
    s1.PIECES = PIECES      # make_piece et check_piece lisent la table du module
    hc.new_scene()
    pieces = {key: s1.make_piece(key) for key in PIECES}
    errors = check_fence_tiling(pieces["Fence"][0]) + check_pylon_rest(pieces["Pylon"][0])
    for key, piece in pieces.items():
        errors += s1.check_piece(key, *piece)
    if errors:
        raise AssertionError("gen_sector1_b : " + " ; ".join(errors))
    for obj, col, _, _ in pieces.values():
        path = hc.export_fbx(os.path.join(s1.OUT_DIR, f"{obj.name}.fbx"), [obj, col])
        errors += s1.check_export(path, obj)
        print(f"GEN_SECTOR1_B: export {path}")
    if errors:
        raise AssertionError("gen_sector1_b : " + " ; ".join(errors))
    print(f"GEN_SECTOR1_B: axe des poteaux du portail à y = {gate_line(pieces['Gate'][0]):.3f} m (Blender)")
    render_preview(pieces)
    print(f"GEN_SECTOR1_B: OK planche {PREVIEW}")


if __name__ == "__main__":
    main()

"""Décharge du secteur 1 : deux carcasses de voitures rouillées et deux bennes métalliques.

Pièces (avant -Y Blender = +Z Unity, origine au centre de la base) :
- CarWagon : break générique à galerie, désossé : capot et portes droites absents, moteur visible,
  porte avant gauche entrouverte ; posé à l'avant sur les tambours de frein, à l'arrière sur deux
  pneus à plat (piqué du nez).
- CarFlipped : petite voiture à hayon retournée sur son toit écrasé : dessous de caisse visible
  (échappement, réservoir, essieux), une roue absente, porte droite absente.
- SkipSmall : benne à gravats trapézoïdale de 3,6 m, à tourillons de levage, remplie de déblais.
- SkipLarge : benne amovible de 5,4 m à nervures et crochet, porte arrière gauche ouverte : on peut
  y entrer (plancher à 0,26 m, 2,28 m de large à l'intérieur).

Règles du kit (gen_car_wreck.py, dont viennent les primitives) : mètres, transformations appliquées,
préfixes SM_ / COL_, UV à 64 px/m pour des textures de 256 px, ombrage plat, pas de face de dessous
posée au sol, pas de matériau exporté. Attribut "Col" par coin : ombrage ambiant multiplié par la
teinte de la partie (peinture passée, pneus, déblais). Texture prévue : T_RustedMetal.
Collider COL_ : quelques volumes convexes simples, enfant du mesh (MeshCollider à l'import).

Contrôles (échec = code de sortie 1) : triangles, transformations, origine au sol, parties et volumes
de collision fermés et orientés vers l'extérieur, densité UV à UV_TOL près, cotes réelles attendues à
SIZE_TOL près, collider dans le gabarit (COL_FIT_TOL) et le couvrant à COL_COVER sur chaque axe, puis
mêmes cotes relues dans chaque FBX exporté.

Sorties :
- Assets/_Project/Art/Models/Sector1/SM_Sector1_<Pièce>.fbx
- Docs/sector1_a_preview.png : 3/4 avant, 3/4 arrière, colliders ; repères de 1,8 m.

Exécution :
    blender --background --factory-startup --python-exit-code 1 --python gen_sector1_a.py
"""

import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import harmont_common as hc  # noqa: E402

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
OUT_DIR = os.path.join(ROOT, "Assets", "_Project", "Art", "Models", "Sector1")
PREVIEW = os.path.join(ROOT, "Docs", "sector1_a_preview.png")
TEXTURE_DIR = os.path.join(ROOT, "Assets", "_Project", "Art", "Textures")
TEXTURE = "T_RustedMetal"

PX_PER_M = 64
TEXTURE_PX = 256
UV_SCALE = PX_PER_M / TEXTURE_PX

COL_MAX_TRIS = 100
AO_SAMPLES = 16
AO_DISTANCE = 0.9
AO_MIN = 0.3
AO_SEED = 1972
UV_TOL = 0.01
SIZE_TOL = 0.03
COL_FIT_TOL = 0.02
COL_COVER = 0.9
EPS = 1e-4

UP = Vector((0, 0, 1))

# Teintes multipliées par la texture de rouille
RUST = (1.0, 1.0, 1.0)
BURNT = (0.62, 0.56, 0.52)
DARK = (0.34, 0.34, 0.36)
TYRE = (0.2, 0.21, 0.24)
SEAT = (0.42, 0.4, 0.42)
OCHRE = (1.0, 0.95, 0.68)
BLUE = (0.62, 0.86, 1.0)
GREEN = (0.66, 0.95, 0.74)
ORANGE = (1.0, 0.8, 0.55)
RUBBLE = (0.6, 0.62, 0.62)


# --- Primitives : chaque partie est une liste de faces (sommets, uv) ---------

def newell(verts):
    n = Vector((0, 0, 0))
    for i, a in enumerate(verts):
        b = verts[(i + 1) % len(verts)]
        n += Vector(((a.y - b.y) * (a.z + b.z), (a.z - b.z) * (a.x + b.x), (a.x - b.x) * (a.y + b.y)))
    return n.normalized()


def planar_uv(verts):
    """Projection sur le plan de la face (normale de Newell : faces concaves comprises)."""
    n = newell(verts)
    t = Vector((1, 0, 0)) if abs(n.z) > 0.9 else UP.cross(n)
    t = (t - n * t.dot(n)).normalized()             # repère orthonormé même pour une face inclinée
    b = n.cross(t)
    return [(v.dot(t) * UV_SCALE, v.dot(b) * UV_SCALE) for v in verts]


def planar(verts):
    return (verts, planar_uv(verts))


def hexa(c):
    """Hexaèdre à faces planes, coins dans l'ordre (z bas puis haut, y bas puis haut, x bas puis haut)."""
    quads = [(0, 2, 3, 1), (4, 5, 7, 6), (0, 1, 5, 4), (3, 2, 6, 7), (1, 3, 7, 5), (2, 0, 4, 6)]
    return [planar([c[i] for i in q]) for q in quads]


def box(x0, y0, z0, x1, y1, z1, matrix=None):
    m = matrix or Matrix.Identity(4)
    return hexa([m @ Vector((x, y, z)) for z in (z0, z1) for y in (y0, y1) for x in (x0, x1)])


def frustum(lo, lo_half, hi, hi_half):
    """Tronc à bases horizontales rectangulaires (centres lo, hi ; demi-tailles x, y) : faces planes."""
    c = []
    for (cx, cy, cz), (hx, hy) in ((lo, lo_half), (hi, hi_half)):
        c += [Vector((cx + sx * hx, cy + sy * hy, cz)) for sy in (-1, 1) for sx in (-1, 1)]
    return hexa(c)


def pillar(bottom, top, half_x, half_y):
    return frustum(bottom, (half_x, half_y), top, (half_x, half_y))


def frame(p0, p1, roll):
    p0, p1 = Vector(p0), Vector(p1)
    d = p1 - p0
    return (Matrix.Translation(p0) @ UP.rotation_difference(d.normalized()).to_matrix().to_4x4()
            @ Matrix.Rotation(roll, 4, "Z")), d.length


def ring(r, n, z):
    return [Vector((r * math.cos(2 * math.pi * i / n), r * math.sin(2 * math.pi * i / n), z))
            for i in range(n)]


def side_faces(r0, r1, n, length, m, inward=False):
    c0, c1 = 2 * r0 * math.sin(math.pi / n), 2 * r1 * math.sin(math.pi / n)
    h = math.hypot(length, (r1 - r0) * math.cos(math.pi / n))
    bot, top = ring(r0, n, 0), ring(r1, n, length)
    faces = []
    for i in range(n):
        j = (i + 1) % n
        vs = [m @ bot[i], m @ bot[j], m @ top[j], m @ top[i]]
        uv = [(i * c0, 0), ((i + 1) * c0, 0), ((i + 1) * c1, h), (i * c1, h)]
        uv = [(u * UV_SCALE, v * UV_SCALE) for u, v in uv]
        if inward:
            vs.reverse()
            uv.reverse()
        faces.append((vs, uv))
    return faces


def prism(p0, p1, r0, r1=None, n=12, roll=0.0):
    r1 = r0 if r1 is None else r1
    m, length = frame(p0, p1, roll)
    faces = side_faces(r0, r1, n, length, m)
    faces.append(planar([m @ v for v in reversed(ring(r0, n, 0))]))
    faces.append(planar([m @ v for v in ring(r1, n, length)]))
    return faces


def tube(p0, p1, r_out, r_in, n=12, roll=0.0):
    m, length = frame(p0, p1, roll)
    faces = side_faces(r_out, r_out, n, length, m) + side_faces(r_in, r_in, n, length, m, True)
    for z, flip in ((0, True), (length, False)):
        o, i_ = ring(r_out, n, z), ring(r_in, n, z)
        for a in range(n):
            b = (a + 1) % n
            vs = [m @ o[a], m @ o[b], m @ i_[b], m @ i_[a]]
            if flip:
                vs.reverse()
            faces.append(planar(vs))
    return faces


def extrude_x(profile, x0, x1):
    """Profil (y, z) extrudé de x0 à x1 : deux flancs (concaves acceptés) et une bande de quads."""
    area = sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(profile, profile[1:] + profile[:1]))
    if area < 0:
        profile = profile[::-1]
    faces = [planar([Vector((x1, y, z)) for y, z in profile]),
             planar([Vector((x0, y, z)) for y, z in reversed(profile)])]
    for a, b in zip(profile, profile[1:] + profile[:1]):
        faces.append(planar([Vector((x1, *a)), Vector((x0, *a)), Vector((x0, *b)), Vector((x1, *b))]))
    return faces


def about(pivot, rot):
    p = Vector(pivot)
    return Matrix.Translation(p) @ rot @ Matrix.Translation(-p)


class Parts(list):
    """Liste de (faces, teinte)."""

    def put(self, tint, *shapes):
        for faces in shapes:
            self.append((faces, tint))

    def moved(self, m):
        return Parts((move(faces, m), tint) for faces, tint in self)


def move(faces, m):
    return [([m @ v for v in vs], uv) for vs, uv in faces]


def mirror_box(s, x0, x1, y0, y1, z0, z1, matrix=None):
    """Boîte du côté s (+1 gauche, -1 droite), x0 et x1 en distances à l'axe."""
    a, b = sorted((s * x0, s * x1))
    return box(a, y0, z0, b, y1, z1, matrix)


def arch(center, radius, z=0.30, steps=5):
    """Demi-cercle de passage de roue, de l'avant vers l'arrière."""
    return [(center + radius * math.cos(math.pi * (1 - i / steps)),
             z + radius * math.sin(math.pi * (1 - i / steps))) for i in range(steps + 1)]


def wheel_arch(s, center, radius, half_w):
    """Doublure de passage de roue : voûte et paroi intérieure."""
    x0, x1 = sorted((s * 0.52, s * (half_w - 0.03)))
    vault = arch(center, radius + 0.04) + arch(center, radius)[::-1]
    w0, w1 = sorted((s * 0.49, s * 0.53))
    return extrude_x(vault, x0, x1), extrude_x(arch(center, radius + 0.03), w0, w1)


def wheel(parts, s, x, y, z, r, n=10, tyre=True, turn=0.0):
    """Roue d'axe X centrée en (x, y, z), un pan à plat en bas ; sans pneu : jante nue."""
    m = Matrix.Translation((x, y, z)) @ Matrix.Rotation(turn, 4, "Z")
    roll, hw = math.pi / n, 0.08
    if tyre:
        parts.put(TYRE, move(tube((-hw, 0, 0), (hw, 0, 0), r, r * 0.62, n, roll), m))
    rim = prism((-hw * 0.6, 0, 0), (hw * 0.6, 0, 0), r * 0.64, n=n, roll=roll)
    hub = prism((s * hw * 0.5, 0, 0), (s * hw * 0.95, 0, 0), r * 0.25, n=6)
    parts.put(BURNT, move(rim, m), move(hub, m))


def heap(x0, x1, y0, y1, z_base, height, nx, ny, seed):
    """Tas fermé : dessus en facettes triangulées, height(u, v) en mètres pour u, v dans [0, 1]."""
    rng = random.Random(seed)
    top, bot = {}, {}
    for j in range(ny + 1):
        for i in range(nx + 1):
            u, v = i / nx, j / ny
            inner_x, inner_y = 0 < i < nx, 0 < j < ny
            x = x0 + (x1 - x0) * u + (rng.uniform(-0.25, 0.25) * (x1 - x0) / nx if inner_x else 0)
            y = y0 + (y1 - y0) * v + (rng.uniform(-0.25, 0.25) * (y1 - y0) / ny if inner_y else 0)
            z = z_base + max(0.02, height(u, v) + rng.uniform(-0.06, 0.06))
            top[i, j], bot[i, j] = Vector((x, y, z)), Vector((x, y, z_base))
    faces = []
    for j in range(ny):
        for i in range(nx):
            a, b, c, d = top[i, j], top[i + 1, j], top[i + 1, j + 1], top[i, j + 1]
            tris = ((a, b, c), (a, c, d)) if (i + j) % 2 else ((a, b, d), (b, c, d))
            faces += [planar(list(t)) for t in tris]
    edge = ([(i, 0) for i in range(nx)] + [(nx, j) for j in range(ny)]
            + [(i, ny) for i in range(nx, 0, -1)] + [(0, j) for j in range(ny, 0, -1)])
    for p, q in zip(edge, edge[1:] + edge[:1]):
        faces.append(planar([bot[p], bot[q], top[q], top[p]]))
    faces.append(planar([bot[p] for p in reversed(edge)]))
    return faces


def tilted(center, rx, ry, rz):
    return (Matrix.Translation(center) @ Matrix.Rotation(math.radians(rz), 4, "Z")
            @ Matrix.Rotation(math.radians(ry), 4, "Y") @ Matrix.Rotation(math.radians(rx), 4, "X"))


# --- Carcasse 1 : break désossé ------------------------------------------------

def car_wagon():
    p = Parts()
    w, front, rear, ar = 0.82, -1.28, 1.22, 0.36
    side = ([(-2.08, 0.42), (-2.0, 0.32)] + arch(front, ar) + [(-0.86, 0.25), (0.80, 0.25)]
            + arch(rear, ar) + [(2.02, 0.34), (2.08, 0.42), (2.08, 0.90), (0.92, 0.90), (0.84, 0.72),
                                (0.78, 0.36), (-0.80, 0.36), (-0.80, 0.88), (-2.02, 0.82),
                                (-2.08, 0.76)])
    for s in (1, -1):
        a, b = sorted((s * w, s * (w - 0.05)))
        p.put(OCHRE, extrude_x(side, a, b))
        for c in (front, rear):
            p.put(DARK, *wheel_arch(s, c, ar, w))
        p.put(OCHRE, pillar((s * 0.775, -0.82, 0.85), (s * 0.665, -0.42, 1.39), 0.03, 0.04),
              pillar((s * 0.775, 0.08, 0.34), (s * 0.775, 0.08, 0.89), 0.03, 0.05),
              pillar((s * 0.775, 0.08, 0.89), (s * 0.67, 0.08, 1.39), 0.03, 0.04),
              pillar((s * 0.775, 0.96, 0.87), (s * 0.67, 0.90, 1.39), 0.03, 0.05),
              pillar((s * 0.775, 2.00, 0.87), (s * 0.665, 1.68, 1.39), 0.03, 0.06))
        p.put(DARK, mirror_box(s, 0.42, 0.50, -2.0, -0.86, 0.30, 0.38))              # longerons
        p.put(RUST, mirror_box(s, 0.60, 0.65, -0.35, 1.60, 1.43, 1.49))              # galerie
    # Plancher, tablier, planche de bord, moteur à nu
    p.put(BURNT, box(-0.52, -0.86, 0.27, 0.52, 2.04, 0.33), box(-0.78, -0.84, 0.275, 0.78, 0.80, 0.325),
          box(-0.78, 1.60, 0.275, 0.78, 2.04, 0.325), box(-0.77, -0.90, 0.31, 0.77, -0.84, 0.90))
    p.put(DARK, box(-0.75, -0.84, 0.66, 0.75, -0.58, 0.88))
    p.put(BURNT, box(-0.19, -1.66, 0.36, 0.19, -1.02, 0.66), box(-0.10, -1.62, 0.66, 0.10, -1.06, 0.76),
          prism((0.24, -1.36, 0.62), (0.24, -1.36, 0.74), 0.15, n=8),
          box(-0.66, -1.14, 0.38, -0.40, -0.94, 0.62))
    p.put(DARK, box(-0.34, -1.90, 0.38, 0.34, -1.84, 0.76), box(-0.52, -1.34, 0.26, 0.52, -1.22, 0.36))
    p.put(BURNT, prism((0.36, -0.62, 0.76), (0.36, -0.34, 0.90), 0.025, n=6))        # colonne sans volant
    # Face avant : traverse, calandre, logements de phares vides, pare-chocs pendant à droite
    p.put(OCHRE, box(-0.775, -2.06, 0.70, 0.775, -2.0, 0.80), box(-0.775, -2.06, 0.36, 0.775, -2.0, 0.50))
    p.put(DARK, box(-0.40, -2.045, 0.50, 0.40, -2.02, 0.70))
    for s in (1, -1):
        p.put(OCHRE, mirror_box(s, 0.40, 0.45, -2.07, -2.0, 0.49, 0.71),
              mirror_box(s, 0.72, 0.78, -2.07, -2.0, 0.49, 0.71))
        p.put(DARK, mirror_box(s, 0.44, 0.73, -2.03, -2.0, 0.49, 0.71))
    hang = about((0.80, -2.12, 0.47), Matrix.Rotation(math.radians(6), 4, "Y"))
    p.put(RUST, box(-0.80, -2.15, 0.42, 0.80, -2.08, 0.52, hang), box(-0.80, 2.09, 0.44, 0.80, 2.16, 0.54))
    # Hayon sans vitre, feux arrachés, toit
    p.put(OCHRE, box(-0.765, 2.02, 0.40, 0.765, 2.075, 0.90))
    for s in (1, -1):
        p.put(DARK, mirror_box(s, 0.62, 0.78, 2.06, 2.09, 0.60, 0.84))
    p.put(OCHRE, frustum((0, 0.63, 1.37), (0.71, 1.12), (0, 0.63, 1.43), (0.65, 1.07)))
    for y in (-0.25, 0.35, 0.95, 1.50):
        p.put(RUST, box(-0.68, y - 0.025, 1.48, 0.68, y + 0.025, 1.51))
    # Portes gauches : avant entrouverte, arrière fermée ; portes droites absentes
    swing = about((w, -0.80, 0), Matrix.Rotation(math.radians(-38), 4, "Z"))
    p.put(OCHRE, box(w - 0.05, -0.80, 0.35, w + 0.005, 0.07, 0.90, swing))
    p.put(DARK, box(w - 0.07, -0.72, 0.42, w - 0.045, 0.0, 0.84, swing))
    p.put(RUST, box(w, -0.08, 0.76, w + 0.025, 0.03, 0.79, swing))
    p.put(BLUE, extrude_x([(0.09, 0.35), (0.76, 0.35), (0.83, 0.72), (0.91, 0.90), (0.09, 0.90)],
                          w - 0.045, w + 0.006))
    # Siège conducteur basculé, banquette
    p.put(SEAT, box(0.12, -0.18, 0.33, 0.60, 0.30, 0.56),
          box(-0.24, -0.05, 0, 0.24, 0.05, 0.55, tilted((0.36, 0.28, 0.54), -30, 0, 0)),
          box(-0.70, 0.45, 0.33, 0.70, 0.84, 0.60),
          box(-0.70, -0.05, 0, 0.70, 0.05, 0.42, tilted((0, 0.86, 0.58), -12, 0, 0)))

    cols = [box(-w, -2.15, 0.27, w, 2.15, 0.90),
            frustum((0, 0.58, 0.90), (0.79, 1.42), (0, 0.62, 1.50), (0.69, 1.06)),
            box(w - 0.05, -0.80, 0.35, w, 0.07, 0.90, swing)]

    # Avant sur tambours, arrière sur pneus à plat
    drum, tyre_r, n = 0.13, 0.28, 10
    zf, zr = drum * math.cos(math.pi / 8), tyre_r * math.cos(math.pi / n)
    pitch = math.asin((zr - zf) / (rear - front))
    tilt = Matrix.Rotation(pitch, 4, "X")
    m = Matrix.Translation((0, 0, zf - (tilt @ Vector((0, front, 0.29))).z)) @ tilt
    p = p.moved(m)
    hub_f, hub_r = m @ Vector((0, front, 0.29)), m @ Vector((0, rear, 0.29))
    for s in (1, -1):
        a, b = sorted((s * 0.52, s * 0.72))
        p.put(BURNT, prism((a, hub_f.y, zf), (b, hub_f.y, zf), drum, n=8, roll=math.pi / 8))
        wheel(p, s, s * 0.69, hub_r.y, zr, tyre_r, n)
    p.put(DARK, prism((-0.62, hub_r.y, zr), (0.62, hub_r.y, zr), 0.05, n=6))
    return p, [move(c, m) for c in cols]


# --- Carcasse 2 : petite voiture retournée --------------------------------------

def car_flipped():
    p = Parts()
    w, front, rear, ar = 0.78, -1.16, 1.14, 0.33
    slope = 0.1536                                  # plan du toit écrasé, passant par le bord du capot

    def ground(y):
        return 0.82 + slope * (y + 1.80)

    side = ([(-1.80, 0.40), (-1.74, 0.30)] + arch(front, ar) + [(-0.78, 0.24), (0.74, 0.24)]
            + arch(rear, ar) + [(1.78, 0.34), (1.84, 0.42), (1.84, 0.84), (0.44, 0.84), (0.36, 0.36),
                                (-0.72, 0.36), (-0.72, 0.82), (-1.74, 0.79), (-1.80, 0.72)])
    lean = 0.09                                     # toit poussé de côté par l'écrasement
    for s in (1, -1):
        a, b = sorted((s * w, s * (w - 0.05)))
        p.put(BLUE, extrude_x(side, a, b))
        for c in (front, rear):
            p.put(DARK, *wheel_arch(s, c, ar, w))
        for y0, y1, h in ((-0.74, -0.26, 0.035), (0.40, 0.42, 0.045), (1.76, 0.98, 0.06)):
            p.put(BLUE, pillar((s * 0.735, y0, 0.80), (s * 0.63 + lean, y1, ground(y1) - 0.03), 0.03, h))
    roof = [Vector((sx * hx + lean, y, ground(y) - dz)) for dz, hx, ys in
            ((0.05, 0.68, (-0.34, 1.06)), (0.0, 0.63, (-0.30, 1.02))) for y in ys for sx in (-1, 1)]
    p.put(BLUE, hexa(roof))
    # Capot, faces avant et arrière, pare-chocs
    p.put(BLUE, box(-0.735, -1.80, 0.785, 0.735, -0.70, 0.82), box(-0.735, -1.79, 0.36, 0.735, -1.74, 0.79),
          box(-0.735, 1.78, 0.40, 0.735, 1.835, 0.85))
    p.put(DARK, box(-0.38, -1.81, 0.54, 0.38, -1.78, 0.70))
    for s in (1, -1):
        p.put(DARK, prism((s * 0.55, -1.785, 0.62), (s * 0.55, -1.815, 0.62), 0.095, n=8),
              mirror_box(s, 0.52, 0.72, 1.82, 1.85, 0.60, 0.76))
    p.put(RUST, box(-0.76, -1.88, 0.40, 0.76, -1.79, 0.50), box(-0.76, 1.84, 0.42, 0.76, 1.92, 0.52))
    p.put(OCHRE, extrude_x([(-0.71, 0.35), (0.35, 0.35), (0.43, 0.84), (-0.71, 0.82)], w - 0.045, w + 0.006))
    # Habitacle vu à l'envers
    p.put(DARK, box(-0.72, -0.70, 0.60, 0.72, -0.48, 0.80))
    for s in (1, -1):
        p.put(SEAT, box(s * 0.35 - 0.22, -0.15, 0.32, s * 0.35 + 0.22, 0.28, 0.54),
              box(-0.22, -0.045, 0, 0.22, 0.045, 0.46, tilted((s * 0.35, 0.28, 0.52), -14, 0, 0)))
    p.put(SEAT, box(-0.50, 0.62, 0.32, 0.50, 1.02, 0.62))
    # Dessous de caisse : plancher, longerons, moteur, réservoir, échappement, essieux
    p.put(BURNT, box(-0.52, -1.72, 0.29, 0.52, 1.80, 0.34), box(-0.74, -0.80, 0.285, 0.74, 0.78, 0.335),
          box(-0.74, 1.49, 0.285, 0.74, 1.80, 0.335))
    for s in (1, -1):
        p.put(DARK, mirror_box(s, 0.38, 0.46, -1.70, 1.76, 0.235, 0.30))
    p.put(DARK, box(-0.24, -1.50, 0.17, 0.16, -0.98, 0.30), box(-0.34, 1.28, 0.18, 0.10, 1.70, 0.30),
          prism((-0.56, front, 0.26), (0.56, front, 0.26), 0.035, n=6),
          prism((-0.62, rear, 0.26), (0.62, rear, 0.26), 0.045, n=6))
    p.put(RUST, prism((0.24, -1.0, 0.24), (0.24, 0.45, 0.24), 0.03, n=6),
          prism((0.24, 0.45, 0.23), (0.24, 0.90, 0.23), 0.085, n=8),
          prism((0.24, 0.90, 0.24), (0.30, 1.90, 0.27), 0.03, n=6))
    wheel(p, 1, 0.66, rear, 0.26, 0.27)
    wheel(p, -1, -0.66, rear, 0.26, 0.27, tyre=False)
    wheel(p, 1, 0.66, front, 0.26, 0.27, turn=math.radians(-20))
    p.put(BURNT, prism((-0.72, front, 0.26), (-0.55, front, 0.26), 0.11, n=8))

    cab = [Vector((sx * hx + off, y, z)) for hx, off, ys, top in
           ((0.76, 0, (-0.72, 1.80), None), (0.65, lean, (-0.32, 1.04), 1)) for y in ys
           for z in ((0.84 if top is None else ground(y)),) for sx in (-1, 1)]
    cols = [box(-w, -1.80, 0.25, w, 1.86, 0.81), hexa(cab)]
    for y in (front, rear):
        cols.append(box(-0.72, y - 0.20, 0.03, 0.72, y + 0.20, 0.25))

    m = Matrix.Rotation(math.atan(slope), 4, "X") @ Matrix.Rotation(math.pi, 4, "Y")
    low = min((m @ v).z for v in roof)
    m = Matrix.Translation((0, 0, -low)) @ m
    return p.moved(m), [move(c, m) for c in cols]


# --- Benne à gravats ------------------------------------------------------------

def skip_small():
    p = Parts()
    w, half_top, half_bot, z0, z1, t = 0.86, 1.78, 1.02, 0.10, 1.45, 0.045

    def end_y(z):
        return half_bot + (half_top - half_bot) * (z - z0) / (z1 - z0)

    side = [(-half_bot, z0), (half_bot, z0), (half_top, z1), (-half_top, z1)]
    for s in (1, -1):
        a, b = sorted((s * w, s * (w - t)))
        p.put(ORANGE, extrude_x(side, a, b))
        p.put(ORANGE, mirror_box(s, w - 0.06, w + 0.03, -half_top - 0.02, half_top + 0.02, 1.38, 1.47))
        for y in (-0.62, 0.0, 0.62):
            p.put(ORANGE, mirror_box(s, w - 0.01, w + 0.04, y - 0.05, y + 0.05, z0 + 0.02, 1.39))
        for y in (-0.95, 0.95):                                            # tourillons de levage
            a, b = sorted((s * (w - 0.01), s * (w + 0.09)))
            p.put(BURNT, prism((a, y, 0.95), (b, y, 0.95), 0.045, n=8),
                  mirror_box(s, w - 0.01, w + 0.02, y - 0.12, y + 0.12, 0.83, 1.07))
        p.put(DARK, mirror_box(s, 0.50, 0.62, -0.98, 0.98, 0.0, 0.11))     # patins
        # Parois d'extrémité inclinées
        prof = [(s * half_bot, z0), (s * half_top, z1), (s * (half_top - 0.05), z1),
                (s * (half_bot - 0.05), z0)]
        p.put(ORANGE, extrude_x(prof, -w + 0.02, w - 0.02))
        ya, yb = sorted((s * (half_top - 0.06), s * (half_top + 0.03)))
        p.put(ORANGE, box(-w + 0.05, ya, 1.385, w - 0.05, yb, 1.465))
    p.put(ORANGE, box(-w + 0.02, -half_bot + 0.02, z0 + 0.005, w - 0.02, half_bot - 0.02, z0 + 0.05))
    # Déblais et ferraille
    fill = 0.72
    y_fill = end_y(fill + 0.16) - 0.03
    p.put(RUBBLE, heap(-w + 0.02, w - 0.02, -y_fill, y_fill, fill,
                       lambda u, v: 0.16 + 0.42 * math.sin(math.pi * u) * math.sin(math.pi * v) ** 0.8,
                       4, 7, 5))
    p.put(BURNT, box(-0.45, -0.30, 0, 0.45, 0.30, 0.02, tilted((0.25, -0.85, 1.12), 28, 12, 25)),
          prism((-0.55, 0.05, 1.05), (0.45, 1.15, 1.40), 0.04, n=6),
          box(-0.06, -0.55, 0, 0.06, 0.55, 0.08, tilted((-0.40, -0.35, 1.18), 10, 0, -30)))
    p.put(BLUE, box(-0.30, -0.35, 0, 0.30, 0.35, 0.025, tilted((-0.35, 0.80, 1.16), -22, 15, 10)))
    p.put(TYRE, move(tube((0, 0, -0.08), (0, 0, 0.08), 0.29, 0.18, 10), tilted((0.32, 0.30, 1.28), 14, -10, 0)))

    cols = []
    for s in (1, -1):
        a, b = sorted((s * w, s * (w - 0.08)))
        cols.append(extrude_x(side, a, b))
        cols.append(extrude_x([(s * half_bot, z0), (s * half_top, z1), (s * (half_top - 0.10), z1),
                               (s * (half_bot - 0.10), z0)], -w, w))
    cols.append(extrude_x([(-half_bot, 0.0), (half_bot, 0.0), (end_y(1.05), 1.05), (-end_y(1.05), 1.05)],
                          -w + 0.02, w - 0.02))
    return p, cols


# --- Benne amovible ---------------------------------------------------------------

def skip_large():
    p = Parts()
    w, half_l, floor, top, t = 1.19, 2.70, 0.26, 2.20, 0.05
    p.put(BURNT, box(-w, -half_l, 0.20, w, half_l, floor))
    for s in (1, -1):
        p.put(DARK, mirror_box(s, 0.42, 0.54, -half_l + 0.02, half_l - 0.25, 0.05, 0.205))   # longerons
        for y in (-2.3, 2.3):
            a, b = sorted((s * 0.56, s * 0.76))
            p.put(BURNT, prism((a, y, 0.10 * math.cos(math.pi / 10)), (b, y, 0.10 * math.cos(math.pi / 10)),
                               0.10, n=10, roll=math.pi / 10))                             # galets
        p.put(GREEN, mirror_box(s, w - t, w, -half_l, half_l, 0.21, top - 0.05))
        p.put(GREEN, mirror_box(s, w - 0.08, w + 0.05, -half_l - 0.01, half_l + 0.01, top - 0.10, top))
        for i in range(7):
            y = -half_l + 0.06 + i * (2 * half_l - 0.12) / 6
            p.put(GREEN, mirror_box(s, w - 0.01, w + 0.06, y - 0.05, y + 0.05, 0.205, top - 0.09))
    # Paroi avant, traverses et crochet de levage (axe à 1,57 m)
    p.put(GREEN, box(-w + 0.03, -half_l + 0.005, 0.21, w - 0.03, -half_l + t, top - 0.05),
          box(-w + 0.07, -half_l - 0.012, top - 0.095, w - 0.07, -half_l + 0.08, top - 0.005))
    for s in (1, -1):
        p.put(RUST, hexa([Vector((s * (0.5 - 0.34 * k) + dx,
                                  -half_l + dy, z))
                          for k, z in ((0, 0.21), (1, 1.66)) for dy in (-0.10, 0.01) for dx in (-0.05, 0.05)]))
    p.put(RUST, prism((-0.22, -half_l - 0.15, 1.57), (0.22, -half_l - 0.15, 1.57), 0.03, n=8))
    for s in (1, -1):
        p.put(RUST, mirror_box(s, 0.13, 0.19, -half_l - 0.19, -half_l + 0.01, 1.51, 1.63))
    # Portes arrière : droite fermée, gauche ouverte à 105°
    leaf_w = w - 0.02
    hinge = Matrix.Translation((w, half_l + 0.03, 0)) @ Matrix.Rotation(math.radians(-105), 4, "Z")
    closed = Matrix.Translation((-w, half_l + 0.03, 0))
    for m, s in ((hinge, -1), (closed, 1)):
        a, b = sorted((0.0, s * leaf_w))
        p.put(GREEN, box(a, -0.02, 0.23, b, 0.03, top - 0.11, m))
        for z in (0.45, 1.20, 1.90):
            c, d = sorted((s * 0.03, s * (leaf_w - 0.03)))
            p.put(GREEN, box(c, 0.02, z - 0.05, d, 0.07, z + 0.05, m))
        p.put(RUST, prism(m @ Vector((s * (leaf_w - 0.10), 0.095, 0.30)),
                          m @ Vector((s * (leaf_w - 0.10), 0.095, 2.0)), 0.025, n=6))
    # Échelle sur le flanc droit, entre deux nervures
    for y in (-2.10, -1.80):
        p.put(RUST, box(-w - 0.11, y - 0.02, 0.50, -w - 0.07, y + 0.02, 2.0))
    for k in range(5):
        z = 0.62 + k * 0.32
        p.put(RUST, box(-w - 0.10, -2.09, z - 0.015, -w - 0.075, -1.81, z + 0.015))
    for z in (0.56, 1.94):
        for y in (-2.10, -1.80):
            p.put(RUST, box(-w - 0.09, y - 0.015, z - 0.015, -w + 0.01, y + 0.015, z + 0.015))
    # Déblais contre la paroi avant
    p.put(RUBBLE, heap(-w + t - 0.01, w - t + 0.01, -half_l + t - 0.01, -0.75, floor - 0.02,
                       lambda u, v: 0.85 * (1 - v) ** 1.2 * (0.75 + 0.25 * math.sin(math.pi * u)),
                       5, 5, 11))
    p.put(BURNT, box(-0.55, -0.40, 0, 0.55, 0.40, 0.02, tilted((-0.45, -1.55, 0.78), -28, 8, 20)),
          prism((0.75, -2.45, 1.25), (0.25, -0.95, 0.42), 0.05, n=8),
          box(-0.07, -0.70, 0, 0.07, 0.70, 0.09, tilted((-0.65, 0.70, 0.262), 0, 0, 24)))
    p.put(TYRE, move(tube((0, 0, 0), (0, 0, 0.17), 0.29, 0.18, 10), tilted((0.60, 0.45, 0.262), 0, 0, 0)))

    cols = [box(-w, -half_l, 0.0, w, half_l, floor),
            box(-w, -half_l, floor, -w + 0.08, half_l, top), box(w - 0.08, -half_l, floor, w, half_l, top),
            box(-w, -half_l, floor, w, -half_l + 0.08, top),
            box(-0.0, -0.05, 0.23, leaf_w, 0.05, top - 0.05, closed),
            box(-leaf_w, -0.05, 0.23, 0.0, 0.05, top - 0.05, hinge),
            extrude_x([(-half_l + 0.05, floor), (-0.95, floor), (-half_l + 0.05, 1.05)], -w + 0.05, w - 0.05)]
    return p, cols


# Constructeur, triangles max, cotes attendues x, y, z (m)
PIECES = {
    "CarWagon": (car_wagon, 1500, (2.18, 4.32, 1.50)),
    "CarFlipped": (car_flipped, 1500, (1.61, 3.77, 1.27)),
    "SkipSmall": (skip_small, 1000, (1.90, 3.62, 1.47)),
    "SkipLarge": (skip_large, 1200, (2.88, 6.76, 2.20)),
}


# --- Construction --------------------------------------------------------------

def signed_volume(faces):
    vol = 0.0
    for vs, _ in faces:
        for k in range(1, len(vs) - 1):
            vol += vs[0].dot(vs[k].cross(vs[k + 1])) / 6
    return vol


def on_ground_bottom(vs):
    return newell(vs).z < -0.999 and all(abs(v.z) < EPS for v in vs)


def build_mesh(name, parts, keep_bottom):
    """Maillage des parties ; rend aussi la teinte de chaque face."""
    bm = bmesh.new()
    uv_data, tints = [], []
    for p, (faces, tint) in enumerate(parts):
        verts = {}
        for vs, uv in faces:
            if not keep_bottom and on_ground_bottom(vs):
                continue
            keys = [tuple(round(c, 5) for c in v) for v in vs]
            for k, v in zip(keys, vs):
                if k not in verts:
                    verts[k] = bm.verts.new(v)
            bm.faces.new([verts[k] for k in keys])
            uv_data.append(uv)
            tints.append(tint)
    layer = bm.loops.layers.uv.new("UVMap")
    bm.faces.ensure_lookup_table()
    for f, uv in zip(bm.faces, uv_data):
        for loop, coord in zip(f.loops, uv):
            loop[layer].uv = coord
    bm.normal_update()
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    return mesh, tints


def hemisphere_dirs(count, seed):
    rng = random.Random(seed)
    dirs = []
    for a in range(count * count):
        r1 = (a // count + rng.random()) / count
        r2 = (a % count + rng.random()) / count
        r, phi = math.sqrt(r1), 2 * math.pi * r2
        dirs.append(Vector((r * math.cos(phi), r * math.sin(phi), math.sqrt(max(0.0, 1 - r1)))))
    return dirs


def bake_colors(mesh, tints):
    """Attribut "Col" par coin : occlusion ambiante (pièce + sol z = 0) x teinte de la face."""
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    tree = BVHTree.FromBMesh(bm)
    bm.free()
    base = hemisphere_dirs(AO_SAMPLES, AO_SEED)
    cache = {}

    def ao_at(co, n):
        key = (tuple(round(c, 4) for c in co), tuple(round(c, 3) for c in n))
        if key in cache:
            return cache[key]
        rot = UP.rotation_difference(n).to_matrix()
        origin = co + n * 1e-3
        hits = 0
        for d in base:
            d = rot @ d
            if d.z < -1e-6 and -origin.z / d.z < AO_DISTANCE:
                hits += 1
                continue
            # Face touchée par l'intérieur : coin noyé dans une autre partie, pas une occultation.
            hit, normal, _, _ = tree.ray_cast(origin, d, AO_DISTANCE)
            if hit is not None and normal.dot(d) < 0:
                hits += 1
        cache[key] = AO_MIN + (1 - AO_MIN) * (1 - hits / len(base))
        return cache[key]

    attr = mesh.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
    for poly in mesh.polygons:
        tint = tints[poly.index]
        for li in poly.loop_indices:
            a = ao_at(mesh.vertices[mesh.loops[li].vertex_index].co, poly.normal)
            attr.data[li].color_srgb = (a * tint[0], a * tint[1], a * tint[2], 1.0)
    mesh.color_attributes.active_color = attr


def tri_count(mesh):
    return sum(len(p.vertices) - 2 for p in mesh.polygons)


def make_piece(key):
    parts, cols = PIECES[key][0]()
    allv = [v for faces, _ in parts for vs, _ in faces for v in vs]
    lo = [min(v[a] for v in allv) for a in range(3)]
    hi = [max(v[a] for v in allv) for a in range(3)]
    shift = Matrix.Translation((-(lo[0] + hi[0]) / 2, -(lo[1] + hi[1]) / 2, -lo[2]))
    parts, cols = parts.moved(shift), Parts((move(c, shift), RUST) for c in cols)

    name = hc.asset_name("static_mesh", f"Sector1_{key}")
    mesh, tints = build_mesh(name, parts, keep_bottom=False)
    bake_colors(mesh, tints)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    col_name = hc.asset_name("collider", f"Sector1_{key}")
    col = bpy.data.objects.new(col_name, build_mesh(col_name, cols, keep_bottom=True)[0])
    bpy.context.collection.objects.link(col)
    col.parent = obj
    return obj, col, parts, cols


# --- Contrôles -----------------------------------------------------------------

def bounds(mesh):
    cs = [v.co for v in mesh.vertices]
    return [min(c[a] for c in cs) for a in range(3)], [max(c[a] for c in cs) for a in range(3)]


def check_piece(key, obj, col, parts, cols):
    errors = []
    _, max_tris, expected = PIECES[key]
    tris, col_tris = tri_count(obj.data), tri_count(col.data)
    if tris >= max_tris:
        errors.append(f"{tris} triangles (max {max_tris - 1})")
    if col_tris > COL_MAX_TRIS:
        errors.append(f"collider de {col_tris} triangles (max {COL_MAX_TRIS})")
    if not hc.transforms_applied(obj) or not hc.origin_on_ground(obj):
        errors.append("transformations ou origine non conformes")
    for label, group in (("parties", parts), ("volumes de collision", cols)):
        bad = [i for i, (faces, _) in enumerate(group) if signed_volume(faces) <= 0]
        if bad:
            errors.append(f"{label} {bad} retournés ou ouverts")

    uv = obj.data.uv_layers["UVMap"].data
    worst = 0.0
    for poly in obj.data.polygons:
        if poly.area < 1e-6:
            continue
        pts = [uv[li].uv for li in poly.loop_indices]
        uv_area = abs(sum(pts[i].x * pts[i - 1].y - pts[i - 1].x * pts[i].y
                          for i in range(len(pts)))) / 2
        worst = max(worst, abs(uv_area / (poly.area * UV_SCALE ** 2) - 1))
    if worst > UV_TOL:
        errors.append(f"densité UV écartée de {worst:.1%}")

    (mn, mx), (cn, cx) = bounds(obj.data), bounds(col.data)
    size = [mx[a] - mn[a] for a in range(3)]
    for a in range(3):
        if abs(size[a] - expected[a]) > SIZE_TOL:
            errors.append(f"cote {'XYZ'[a]} de {size[a]:.3f} m, {expected[a]:.2f} attendu")
        inside = cn[a] >= mn[a] - COL_FIT_TOL and cx[a] <= mx[a] + COL_FIT_TOL
        if not (inside and cx[a] - cn[a] >= COL_COVER * size[a]):
            errors.append(f"collider hors gabarit sur l'axe {'XYZ'[a]} ({cn[a]:.2f} à {cx[a]:.2f}, "
                          f"mesh {mn[a]:.2f} à {mx[a]:.2f})")
    print(f"GEN_SECTOR1_A: {obj.name} {tris} tris, {' x '.join(f'{c:.2f}' for c in size)} m, "
          f"collider {len(cols)} volumes / {col_tris} tris, écart UV {worst:.2%}")
    return [f"{obj.name} : {e}" for e in errors]


def check_export(path, obj):
    """Relit le FBX : mesh et collider présents, cotes identiques à l'échelle 1."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    new = [o for o in bpy.data.objects if o not in before]
    bpy.context.view_layer.update()
    errors = []
    visual = [o for o in new if o.name.startswith(hc.PREFIXES["static_mesh"])]
    if len(new) != 2 or len(visual) != 1:
        errors.append(f"{path} : objets relus {[o.name for o in new]}")
    else:
        mn, mx = bounds(obj.data)
        got = [visual[0].matrix_world @ v.co for v in visual[0].data.vertices]
        for a in range(3):
            size = max(c[a] for c in got) - min(c[a] for c in got)
            if abs(size - (mx[a] - mn[a])) > 1e-3:
                errors.append(f"{path} : cote {'XYZ'[a]} relue {size:.3f} m")
    for o in new:
        bpy.data.objects.remove(o, do_unlink=True)
    return errors


# --- Planche -------------------------------------------------------------------

def preview_material(name, texture):
    mat = bpy.data.materials.new(name)
    nt = mat.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    bsdf.inputs["Roughness"].default_value = 1.0
    vc = nt.nodes.new("ShaderNodeVertexColor")
    vc.layer_name = "Col"
    mul = nt.nodes.new("ShaderNodeMix")
    mul.data_type = "RGBA"
    mul.blend_type = "MULTIPLY"
    mul.inputs["Factor"].default_value = 1.0
    mul.inputs[6].default_value = (0.55, 0.55, 0.55, 1.0)
    if texture:
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = bpy.data.images.load(os.path.join(TEXTURE_DIR, f"{texture}.png"))
        tex.interpolation = "Closest"
        nt.links.new(tex.outputs["Color"], mul.inputs[6])
    nt.links.new(vc.outputs["Color"], mul.inputs[7])
    nt.links.new(mul.outputs[2], bsdf.inputs["Base Color"])
    return mat


def flat_material(name, rgb):
    mat = bpy.data.materials.new(name)
    mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*rgb, 1)
    return mat


def add_label(text, loc, size, rot):
    curve = bpy.data.curves.new("Label", "FONT")
    curve.body = text
    curve.size = size
    curve.align_x = "CENTER"
    curve.materials.append(flat_material("M_Label", (0.9, 0.85, 0.6)))
    obj = bpy.data.objects.new("Label", curve)
    obj.location = loc
    obj.rotation_euler = rot
    bpy.context.collection.objects.link(obj)


def render_preview(pieces):
    """Trois rangées (3/4 avant, 3/4 arrière, colliders), caméra orthographique plongeante."""
    scene = bpy.context.scene
    tex_mat = preview_material("M_Sector1Preview", TEXTURE)
    col_mat = flat_material("M_Collider", (0.12, 0.5, 0.2))
    gauge = flat_material("M_Scale", (0.6, 0.15, 0.1))
    elev = math.radians(28)
    face_cam = (math.pi / 2 - elev, 0, 0)
    xs, rows = (-9.6, -3.6, 1.9, 8.2), (14.0, 0.0, -14.0)
    angles = (-40, 140, -40)
    for x, (key, (obj, col, _, _)) in zip(xs, pieces.items()):
        obj.data.materials.append(tex_mat)
        col.data.materials.append(col_mat)
        obj.hide_render = col.hide_render = True
        for y, angle, data in zip(rows, angles, (obj.data, obj.data, col.data)):
            inst = bpy.data.objects.new(f"View_{key}", data)
            inst.location = (x, y, 0)
            inst.rotation_euler = (0, 0, math.radians(angle))
            bpy.context.collection.objects.link(inst)
        mn, mx = bounds(obj.data)
        size = " x ".join(f"{mx[a] - mn[a]:.2f}" for a in range(3)).replace(".", ",")
        add_label(f"{key}  {tri_count(obj.data)} tris", (x, rows[0] - 6.0, 0.05), 0.42, face_cam)
        add_label(f"{size} m", (x, rows[1] - 6.0, 0.05), 0.42, face_cam)
        add_label(f"collider {tri_count(col.data)} tris", (x, rows[2] - 6.0, 0.05), 0.42, face_cam)
    pole = build_mesh("SM_Scale", [(box(-0.1, -0.1, 0, 0.1, 0.1, 1.8), RUST)], keep_bottom=False)[0]
    pole.materials.append(gauge)
    for y in rows:
        inst = bpy.data.objects.new("Scale", pole)
        inst.location = (-13.0, y, 0)
        bpy.context.collection.objects.link(inst)
        add_label("1,8 m", (-13.0, y - 1.2, 0.05), 0.42, face_cam)

    bpy.ops.mesh.primitive_plane_add(size=120, location=(0, 0, 0))
    bpy.context.active_object.data.materials.append(flat_material("M_Ground", (0.08, 0.08, 0.075)))

    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 3.5
    sun.rotation_euler = (math.radians(45), 0, math.radians(-35))
    bpy.context.collection.objects.link(sun)
    world = bpy.data.worlds.new("World")
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.35, 0.37, 0.4, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 1.4
    scene.world = world

    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = 27.5
    cam.data.clip_end = 200
    cam.rotation_euler = face_cam
    cam.location = Vector((-0.8, -1.2, 0.6)) + Vector((0, -math.cos(elev), math.sin(elev))) * 60
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 2400, 1800
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "Standard"
    scene.render.image_settings.file_format = "PNG"
    scene.render.filepath = PREVIEW
    os.makedirs(os.path.dirname(PREVIEW), exist_ok=True)
    bpy.ops.render.render(write_still=True)


# --- Principal -----------------------------------------------------------------

def main():
    hc.new_scene()
    pieces = {key: make_piece(key) for key in PIECES}
    errors = []
    for key, piece in pieces.items():
        errors += check_piece(key, *piece)
    if errors:
        raise AssertionError("gen_sector1_a : " + " ; ".join(errors))
    for obj, col, _, _ in pieces.values():
        path = hc.export_fbx(os.path.join(OUT_DIR, f"{obj.name}.fbx"), [obj, col])
        errors += check_export(path, obj)
        print(f"GEN_SECTOR1_A: export {path}")
    if errors:
        raise AssertionError("gen_sector1_a : " + " ; ".join(errors))
    render_preview(pieces)
    print(f"GEN_SECTOR1_A: OK planche {PREVIEW}")


if __name__ == "__main__":
    main()

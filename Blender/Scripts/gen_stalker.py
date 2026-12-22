"""S06-T06 — Modèle provisoire du Stalker (le modèle définitif viendra au sprint d'art).

Humanoïde low-poly de 1 500 à 3 000 triangles, pose en T, regard vers -Y (avant Blender) :
veste, pantalon, bottes, gants, capuche épaisse (deux coques et un bord), masque à gaz
(plaque, deux oculaires, cartouche filtrante), sac à dos (corps, rabat, poches, couchage
roulé, bretelles), ceinturon à poches et conteneurs.

Rig Humanoid (S06-T07) : armature aux noms Humanoid de Unity (Hips, Spine, Chest, Neck, Head,
Left/Right Shoulder, UpperArm, LowerArm, Hand, UpperLeg, LowerLeg, Foot, Toes). Poids
automatiques (diffusion de chaleur de Blender) sur les parties souples (veste, manches,
poignets, pantalon, tiges de bottes, capuche), puis corrigés : os limités à ceux de la zone et
à leurs voisins dans la hiérarchie, jamais du côté opposé ; poids dessinés en secours si la
diffusion échoue et pour les pièces rigides (tête et masque, poches, mains, pieds, sac,
ceinturon) ; 4 influences au plus, poids < 0,01 retirés, normalisation, symétrie gauche/droite.
Origine au sol entre les pieds (le sac décale la boîte englobante vers +Y : l'origine reste
celle du squelette, pas le centre de la boîte).

Texture 512 générée (atlas 4 × 4 de cellules de 128 px, tramage Bayer, graine fixe).

Écrit Assets/_Project/Art/Models/Characters/SK_Stalker.fbx,
      Assets/_Project/Art/Textures/T_Stalker.png et Docs/stalker_preview.png (face, profil, dos).

    blender --background --factory-startup --python-exit-code 1 --python gen_stalker.py
"""

import math
import os
import sys

import bpy
import numpy as np
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import harmont_common as hc  # noqa: E402

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
OUT_DIR = os.path.join(ROOT, "Assets", "_Project", "Art", "Models", "Characters")
TEXTURE_PATH = os.path.join(ROOT, "Assets", "_Project", "Art", "Textures", "T_Stalker.png")
PREVIEW = os.path.join(ROOT, "Docs", "stalker_preview.png")

NAME = "SK_Stalker"
RIG_NAME = "SK_Stalker_Rig"
TRI_MIN, TRI_MAX = 1500, 3000
TEX_SIZE = 512
GRID = 4
SEED = 606

# --- Squelette (mètres, pose en T) ----------------------------------------------

SPINE_BONES = [
    ("Hips", None, (0, 0, 0.97), (0, 0, 1.07)),
    ("Spine", "Hips", (0, 0, 1.07), (0, 0, 1.25)),
    ("Chest", "Spine", (0, 0, 1.25), (0, 0, 1.44)),
    ("Neck", "Chest", (0, 0, 1.44), (0, 0, 1.53)),
    ("Head", "Neck", (0, 0, 1.53), (0, 0, 1.76)),
]
# Côté gauche (+X : l'avant étant -Y, la gauche du personnage est +X) ; le droit en miroir.
SIDE_BONES = [
    ("Shoulder", "Chest", (0.03, 0, 1.40), (0.17, 0, 1.41)),
    ("UpperArm", "Shoulder", (0.17, 0, 1.41), (0.46, 0, 1.41)),
    ("LowerArm", "UpperArm", (0.46, 0, 1.41), (0.72, 0, 1.41)),
    ("Hand", "LowerArm", (0.72, 0, 1.41), (0.88, 0, 1.41)),
    ("UpperLeg", "Hips", (0.10, 0, 0.93), (0.10, 0.005, 0.50)),
    ("LowerLeg", "UpperLeg", (0.10, 0.005, 0.50), (0.10, 0.02, 0.09)),
    ("Foot", "LowerLeg", (0.10, 0.02, 0.09), (0.10, -0.11, 0.025)),
    ("Toes", "Foot", (0.10, -0.11, 0.025), (0.10, -0.19, 0.025)),
]
HUMANOID_REQUIRED = ["Hips", "Spine", "Head"] + [
    f"{s}{b}" for s in ("Left", "Right")
    for b in ("UpperArm", "LowerArm", "Hand", "UpperLeg", "LowerLeg", "Foot")]


def side_name(side, bone):
    return ("Left" if side > 0 else "Right") + bone


def bone_list():
    bones = list(SPINE_BONES)
    for side in (1, -1):
        for name, parent, head, tail in SIDE_BONES:
            par = parent if parent in ("Chest", "Hips") else side_name(side, parent)
            mirror = lambda p: (side * p[0], p[1], p[2])  # noqa: E731
            bones.append((side_name(side, name), par, mirror(head), mirror(tail)))
    return bones


# --- Atlas de texture ------------------------------------------------------------

CELLS = {
    "jacket": (0, 0), "sleeve": (1, 0), "pants": (2, 0), "boots": (3, 0),
    "gloves": (0, 1), "hood": (1, 1), "rubber": (2, 1), "lens": (3, 1),
    "filter": (0, 2), "canvas": (1, 2), "strap": (2, 2), "dark": (3, 2),
    "pads": (0, 3), "metal": (1, 3), "sole": (2, 3), "leather": (3, 3),
}


def cell_rect(cell):
    cx, cy = CELLS[cell]
    pad = 2.0 / TEX_SIZE
    return (cx / GRID + pad, cy / GRID + pad, (cx + 1) / GRID - pad, (cy + 1) / GRID - pad)


def cuv(rect, u, v):
    return (rect[0] + u * (rect[2] - rect[0]), rect[1] + v * (rect[3] - rect[1]))


# --- Construction du maillage ------------------------------------------------------

def norm_w(w):
    w = {k: v for k, v in w.items() if v > 1e-6}
    total = sum(w.values())
    return {k: v / total for k, v in w.items()}


def blend(w0, w1, t):
    t = min(1.0, max(0.0, t))
    out = {}
    for k, v in w0.items():
        out[k] = out.get(k, 0.0) + v * (1 - t)
    for k, v in w1.items():
        out[k] = out.get(k, 0.0) + v * t
    return out


def newell(points):
    n = Vector((0, 0, 0))
    for i, p in enumerate(points):
        q = points[(i + 1) % len(points)]
        n.x += (p.y - q.y) * (p.z + q.z)
        n.y += (p.z - q.z) * (p.x + q.x)
        n.z += (p.x - q.x) * (p.y + q.y)
    return n


class Builder:
    def __init__(self):
        self.verts, self.weights, self.faces, self.uvs, self.smooth = [], [], [], [], []
        self.soft = []  # sommet d'une partie souple : poids automatiques
        self.auto = False
        self.follow = {}  # sommet d'une protection -> sommet du tissu dont il recopie les poids finaux
        self.rigid = set()  # sommets des mains : exclus de la diffusion de chaleur

    def vert(self, p, w):
        self.verts.append(Vector(p))
        self.weights.append(norm_w(w))
        self.soft.append(self.auto)
        return len(self.verts) - 1

    def face(self, idx, uv, smooth):
        self.faces.append(list(idx))
        self.uvs.append([tuple(x) for x in uv])
        self.smooth.append(smooth)

    def face_toward(self, idx, uv, smooth, direction):
        """Face orientée pour que sa normale aille dans le sens de `direction`."""
        if newell([self.verts[i] for i in idx]).dot(direction) < 0:
            idx, uv = list(reversed(idx)), list(reversed(uv))
        self.face(idx, uv, smooth)


def tube(b, rings, axis, cell, n, start="flat", end="flat", smooth=True, phase=0.0, cap_cell=None):
    """Tube à sections elliptiques. rings : (centre, rx, ry, poids) ; rx suit `axis` projeté.

    start/end : "flat" (bouchon plat), None (ouvert) ou un point (pôle en éventail).
    """
    rect, cap_rect = cell_rect(cell), cell_rect(cap_cell or cell)
    centers = [Vector(r[0]) for r in rings]
    m = len(rings)
    angles = [phase + 2 * math.pi * j / n for j in range(n)]
    ids = []
    for i, (_, rx, ry, w) in enumerate(rings):
        t = (centers[min(i + 1, m - 1)] - centers[max(i - 1, 0)]).normalized()
        a = Vector(axis)
        a = (a - t * a.dot(t)).normalized()
        bb = t.cross(a)
        ids.append([b.vert(centers[i] + a * (math.cos(an) * rx) + bb * (math.sin(an) * ry), w)
                    for an in angles])
    s = [0.0]
    for i in range(1, m):
        s.append(s[-1] + (centers[i] - centers[i - 1]).length)
    total = s[-1] or 1.0
    for i in range(m - 1):
        v0, v1 = s[i] / total, s[i + 1] / total
        for j in range(n):
            j2 = (j + 1) % n
            u0, u1 = j / n, (j + 1) / n
            b.face([ids[i][j], ids[i][j2], ids[i + 1][j2], ids[i + 1][j]],
                   [cuv(rect, u0, v0), cuv(rect, u1, v0), cuv(rect, u1, v1), cuv(rect, u0, v1)],
                   smooth)
    disc = [cuv(cap_rect, 0.5 + 0.5 * math.cos(an), 0.5 + 0.5 * math.sin(an)) for an in angles]

    def cap(kind, ri, reverse):
        row = ids[ri]
        if kind is None:
            return
        if isinstance(kind, str):
            order = list(range(n))[::-1] if reverse else list(range(n))
            b.face([row[j] for j in order], [disc[j] for j in order], False)
            return
        v_ring = s[ri] / total
        pole = b.vert(kind, rings[ri][3])
        for j in range(n):
            j2 = (j + 1) % n
            uv = [cuv(rect, (j + 0.5) / n, 0.0 if reverse else 1.0),
                  cuv(rect, j / n, v_ring), cuv(rect, (j + 1) / n, v_ring)]
            if reverse:
                b.face([pole, row[j2], row[j]], [uv[0], uv[2], uv[1]], smooth)
            else:
                b.face([pole, row[j], row[j2]], uv, smooth)

    cap(start, 0, True)
    cap(end, m - 1, False)
    return ids, centers


def pad_shell(b, ids, centers, rows, direction, count, thickness, cell):
    """Protection souple (genouillère, coudière) posée sur un tube : coque de `count` colonnes du tube, les plus
    tournées vers `direction`, sur les anneaux `rows` ; épaisseur `thickness` vers l'extérieur. Chaque sommet
    recopie ensuite les poids finaux du sommet du tissu sous lui (Builder.follow) : la protection plie avec
    l'articulation au lieu de rester rigide."""
    rect = cell_rect(cell)
    n = len(ids[0])
    r0 = rows[len(rows) // 2]
    dots = [(b.verts[ids[r0][j]] - centers[r0]).normalized().dot(direction) for j in range(n)]
    best = max(range(n), key=lambda j: dots[j])
    # Fenêtre de `count` colonnes consécutives (circulaire) de plus grand alignement total.
    first = max(range(best - count + 1, best + 1),
                key=lambda s: sum(dots[(s + k) % n] for k in range(count)))
    cols = [(first + k) % n for k in range(count)]
    outer, inner = [], []
    for r in rows:
        orow, irow = [], []
        for j in cols:
            src = ids[r][j]
            p = b.verts[src]
            out = (p - centers[r]).normalized()
            for shell, offset in ((orow, thickness), (irow, -0.004)):
                v = b.vert(p + out * offset, b.weights[src])
                b.follow[v] = src
                shell.append(v)
        outer.append(orow)
        inner.append(irow)
    nr, nc = len(rows), len(cols)

    def uv(r, c):
        return cuv(rect, c / (nc - 1), r / (nr - 1))

    def quad_dir(idx):
        return sum((b.verts[k] for k in idx), Vector()) / len(idx)

    for r in range(nr - 1):
        for c in range(nc - 1):
            mid_center = (centers[rows[r]] + centers[rows[r + 1]]) / 2
            for shell, sign in ((outer, 1.0), (inner, -1.0)):
                idx = [shell[r][c], shell[r][c + 1], shell[r + 1][c + 1], shell[r + 1][c]]
                b.face_toward(idx, [uv(r, c), uv(r, c + 1), uv(r + 1, c + 1), uv(r + 1, c)], False,
                              (quad_dir(idx) - mid_center) * sign)
    along = (centers[rows[0]] - centers[rows[-1]]).normalized()
    edge_uv = [cuv(rect, 0, 0), cuv(rect, 1, 0), cuv(rect, 1, 0.1), cuv(rect, 0, 0.1)]
    for r, sign in ((0, 1.0), (nr - 1, -1.0)):  # bords haut et bas
        for c in range(nc - 1):
            b.face_toward([outer[r][c], outer[r][c + 1], inner[r][c + 1], inner[r][c]], edge_uv, False,
                          along * sign)
    for c, c_in in ((0, 1), (nc - 1, nc - 2)):  # bords latéraux
        for r in range(nr - 1):
            side = b.verts[outer[r][c]] - b.verts[outer[r][c_in]]
            b.face_toward([outer[r][c], outer[r + 1][c], inner[r + 1][c], inner[r][c]], edge_uv, False, side)


BOX_FACES = [(0, 4, 6, 2), (1, 3, 7, 5), (0, 1, 5, 4), (2, 6, 7, 3), (0, 2, 3, 1), (4, 5, 7, 6)]


def box(b, lo, hi, w, cell):
    rect = cell_rect(cell)
    corners = [Vector((hi[0] if k & 1 else lo[0], hi[1] if k & 2 else lo[1],
                       hi[2] if k & 4 else lo[2])) for k in range(8)]
    ids = [b.vert(c, w(c) if callable(w) else w) for c in corners]
    quad = [cuv(rect, 0, 0), cuv(rect, 1, 0), cuv(rect, 1, 1), cuv(rect, 0, 1)]
    for f in BOX_FACES:
        b.face([ids[k] for k in f], quad, False)


def sbox(b, side, x0, x1, y0, y1, z0, z1, w, cell):
    """Boîte décrite côté gauche (x > 0), placée en miroir pour side = -1."""
    xa, xb = side * x0, side * x1
    box(b, (min(xa, xb), y0, z0), (max(xa, xb), y1, z1), w, cell)


def ellipsoid(b, c, r, n, lat, w_fn, cell):
    rings = []
    for k in range(1, lat):
        th = -math.pi / 2 + math.pi * k / lat
        z = c[2] + r[2] * math.sin(th)
        rings.append(((c[0], c[1], z), r[0] * math.cos(th), r[1] * math.cos(th), w_fn(z)))
    tube(b, rings, (1, 0, 0), cell, n,
         start=(c[0], c[1], c[2] - r[2]), end=(c[0], c[1], c[2] + r[2]))


# --- Parties du corps ------------------------------------------------------------

HEAD = {"Head": 1.0}
PACK = {"Chest": 0.7, "Spine": 0.3}
HOOD_CENTER = Vector((0.0, 0.02, 1.615))
HOOD_RADII = Vector((0.13, 0.145, 0.16))


def head_weight(z):
    if z >= 1.53:
        return HEAD
    return blend({"Neck": 1.0}, HEAD, (z - 1.47) / 0.06)


def hood_weight(p):
    if p.z >= 1.46:
        return blend({"Neck": 1.0}, HEAD, (p.z - 1.46) / 0.10)
    return blend({"Chest": 1.0}, {"Neck": 1.0}, (p.z - 1.36) / 0.10)


def build_torso(b):
    rings = [
        ((0, 0, 0.86), 0.170, 0.122, {"Hips": 1}),
        ((0, 0, 0.97), 0.166, 0.116, {"Hips": 1}),
        ((0, 0, 1.10), 0.158, 0.110, {"Spine": 0.8, "Hips": 0.2}),
        ((0, 0, 1.25), 0.178, 0.120, {"Chest": 0.5, "Spine": 0.5}),
        ((0, 0.005, 1.36), 0.188, 0.116, {"Chest": 1}),
        ((0, 0.01, 1.44), 0.125, 0.092, {"Chest": 0.8, "Neck": 0.2}),
        ((0, 0.01, 1.49), 0.062, 0.060, {"Neck": 1}),
    ]
    # Avant (-Y) en u = 0,75 de la cellule : fermeture éclair peinte à cet endroit.
    soft(b, tube, rings, (1, 0, 0), "jacket", 12)
    for side in (1, -1):  # poches de poitrine
        sbox(b, side, 0.03, 0.10, -0.128, -0.10, 1.20, 1.31, {"Chest": 1}, "pads")


# Mains : pose en T, paume vers le bas (-Z), pouce vers l'avant (-Y), en mètres côté gauche (x > 0). Pas d'os de doigts :
# la main gauche s'ouvre en C (garde-main du fusil, main qui tient l'arme), la droite se referme sur une poignée.
FINGERS = [  # nom, y de la base, rayon, longueur relative
    ("index", -0.0305, 0.0098, 0.96), ("middle", -0.0100, 0.0102, 1.0),
    ("ring", 0.0105, 0.0098, 0.95), ("pinky", 0.0295, 0.0084, 0.80),
]
FINGER_BASE = (0.794, 1.410)  # (x, z) des articulations de base
FINGER_PATHS = {  # (x, z) du dessus des doigts : base, phalanges, bout
    "support": [(0.794, 1.410), (0.830, 1.409), (0.853, 1.398), (0.868, 1.378), (0.868, 1.355), (0.860, 1.338)],
    "grip": [(0.794, 1.410), (0.820, 1.405), (0.831, 1.391), (0.830, 1.370), (0.818, 1.355), (0.799, 1.352)],
}
TRIGGER_PATH = [(0.794, 1.410), (0.828, 1.408), (0.847, 1.400), (0.858, 1.387), (0.860, 1.372), (0.856, 1.360)]
THUMB_PATHS = {
    "support": [(0.738, -0.020, 1.403), (0.744, -0.034, 1.392), (0.750, -0.046, 1.374), (0.760, -0.053, 1.352),
                (0.770, -0.056, 1.334)],
    "grip": [(0.738, -0.020, 1.403), (0.745, -0.034, 1.388), (0.755, -0.042, 1.364), (0.777, -0.046, 1.352),
             (0.803, -0.047, 1.349)],
}
THUMB_RADII = (0.0165, 0.0150, 0.0125, 0.0115, 0.0100)
FINGER_TAPER = (0.95, 1.06, 1.05, 0.98, 0.92, 0.80)


def build_hand(b, side, w):
    """Main gantée : paume ovale galbée, quatre doigts courbés et un pouce, sections arrondies, bouts en pôle."""
    shape = "support" if side > 0 else "grip"
    palm = [(0.700, 0.027, 0.023), (0.728, 0.029, 0.022), (0.752, 0.036, 0.0205), (0.780, 0.0415, 0.0175),
            (0.804, 0.0420, 0.0150), (0.816, 0.0360, 0.0105)]
    tube(b, [((side * x, 0.0, 1.411), ry, rz, w) for x, ry, rz in palm], (0, 1, 0), "gloves", 10,
         "flat", (side * 0.822, 0.0, 1.411))

    def digit(points, radii):
        pts = [Vector((side * x, y, z)) for x, y, z in points]
        tip = pts[-1] + (pts[-1] - pts[-2]).normalized() * radii[-1] * 0.75
        tube(b, [(p, r, r, w) for p, r in zip(pts, radii)], (0, 1, 0), "gloves", 6, None, tip)

    for name, y, radius, length in FINGERS:
        path = TRIGGER_PATH if shape == "grip" and name == "index" else FINGER_PATHS[shape]
        # Doigts plus courts : même courbe, ramenée vers la base ; ils s'écartent légèrement en éventail.
        points = [(FINGER_BASE[0] + (x - FINGER_BASE[0]) * length, y * (1 + 0.04 * i),
                   FINGER_BASE[1] + (z - FINGER_BASE[1]) * length) for i, (x, z) in enumerate(path)]
        digit(points, [radius * t for t in FINGER_TAPER])
    digit(THUMB_PATHS[shape], THUMB_RADII)


def build_arm(b, side):
    sh, ua, la, hand = (side_name(side, k) for k in ("Shoulder", "UpperArm", "LowerArm", "Hand"))

    def at(x):
        return (side * x, 0.005, 1.41)

    # Manche fermée qui part du cœur du buste (pôle) : bras baissé, son haut ne s'ouvre jamais sur le vide.
    # Anneau à l'articulation de l'épaule (moitié épaule, moitié bras) et trois anneaux autour du coude.
    sleeve = [
        (at(0.09), 0.064, 0.068, {"Chest": 0.5, sh: 0.5}),
        (at(0.17), 0.074, 0.079, {sh: 0.5, ua: 0.5}),
        (at(0.25), 0.067, 0.071, {ua: 0.9, sh: 0.1}),
        (at(0.33), 0.060, 0.062, {ua: 1}),
        (at(0.40), 0.056, 0.058, {ua: 0.85, la: 0.15}),
        (at(0.46), 0.054, 0.056, {ua: 0.5, la: 0.5}),
        (at(0.52), 0.052, 0.053, {ua: 0.15, la: 0.85}),
        (at(0.60), 0.050, 0.050, {la: 1}),
        (at(0.69), 0.047, 0.047, {la: 1}),
    ]
    ids, centers = soft(b, tube, sleeve, (0, 0, 1), "sleeve", 10, at(0.02), "flat")
    pad_shell(b, ids, centers, (4, 5, 6), Vector((0, 1, 0)), 4, 0.012, "pads")  # coudière
    # Poignet du gant, refermé autour de la main (jamais creux).
    soft(b, tube, [(at(0.665), 0.053, 0.053, {la: 1}), (at(0.708), 0.049, 0.049, {la: 0.4, hand: 0.6}),
                   (at(0.722), 0.034, 0.034, {la: 0.2, hand: 0.8})], (0, 0, 1), "gloves", 8, "flat", at(0.726))
    first = len(b.verts)
    build_hand(b, side, {hand: 1})
    b.rigid.update(range(first, len(b.verts)))


def build_leg(b, side):
    ul, ll, foot, toes = (side_name(side, k) for k in ("UpperLeg", "LowerLeg", "Foot", "Toes"))
    x = side * 0.10
    # Jambe fermée en haut (pôle dans le bassin) ; trois anneaux autour du genou (articulation à 0,50 m).
    pants = [
        ((x, 0.0, 0.95), 0.092, 0.096, {"Hips": 0.6, ul: 0.4}),
        ((x, 0.0, 0.74), 0.080, 0.084, {ul: 1}),
        ((x, 0.002, 0.57), 0.068, 0.072, {ul: 0.85, ll: 0.15}),
        ((x, 0.004, 0.50), 0.064, 0.068, {ul: 0.5, ll: 0.5}),
        ((x, 0.006, 0.43), 0.062, 0.067, {ul: 0.15, ll: 0.85}),
        ((x, 0.008, 0.33), 0.059, 0.065, {ll: 1}),
        ((x, 0.012, 0.20), 0.050, 0.054, {ll: 1}),
    ]
    ids, centers = soft(b, tube, pants, (1, 0, 0), "pants", 10, (x, 0.0, 1.02), "flat")
    pad_shell(b, ids, centers, (2, 3, 4), Vector((0, -1, 0)), 4, 0.014, "pads")  # genouillère
    # Botte : tige (lacets peints à l'avant), pied, bout, semelle.
    soft(b, tube, [((x, 0.012, 0.27), 0.060, 0.066, {ll: 1}),
                   ((x, 0.015, 0.11), 0.058, 0.068, {foot: 0.6, ll: 0.4})],
         (1, 0, 0), "boots", 10, "flat", None)
    sbox(b, side, 0.044, 0.156, -0.10, 0.08, 0.02, 0.115, {foot: 1}, "leather")
    sbox(b, side, 0.048, 0.152, -0.205, -0.10, 0.02, 0.085, {toes: 1}, "leather")
    sbox(b, side, 0.04, 0.16, -0.215, 0.09, 0.0, 0.022,
         lambda p: {toes: 1} if p.y < -0.1 else {foot: 1}, "sole")


def build_head(b):
    ellipsoid(b, (0, 0.01, 1.60), (0.095, 0.11, 0.12), 10, 6, head_weight, "dark")
    # Masque à gaz : plaque faciale bombée vers l'avant, oculaires, cartouche filtrante.
    tube(b, [((0, -0.05, 1.595), 0.094, 0.110, HEAD),
             ((0, -0.085, 1.593), 0.092, 0.106, HEAD),
             ((0, -0.10, 1.590), 0.084, 0.098, HEAD)],
         (1, 0, 0), "rubber", 10, start=None, end=(0, -0.112, 1.585))
    for side in (1, -1):
        x = side * 0.042
        tube(b, [((x, -0.085, 1.628), 0.036, 0.036, HEAD), ((x, -0.112, 1.628), 0.036, 0.036, HEAD)],
             (1, 0, 0), "metal", 8, start=None, end=None)
        tube(b, [((x, -0.09, 1.628), 0.029, 0.029, HEAD), ((x, -0.121, 1.628), 0.029, 0.029, HEAD)],
             (1, 0, 0), "rubber", 8, start=None, end="flat", cap_cell="lens")
    tube(b, [((0, -0.095, 1.552), 0.024, 0.024, HEAD), ((0, -0.128, 1.530), 0.024, 0.024, HEAD)],
         (1, 0, 0), "rubber", 8, start=None, end=None)
    d = Vector((0, -0.55, -0.835)).normalized()
    p0 = Vector((0, -0.118, 1.537))
    tube(b, [(p0, 0.043, 0.043, HEAD), (p0 + d * 0.09, 0.043, 0.043, HEAD)],
         (1, 0, 0), "filter", 10, cap_cell="metal")


def build_hood(b):
    """Capuche épaisse : coque extérieure, doublure, bord ; tombe sur les épaules à l'arrière."""
    alphas = [52, 70, 95, 125, 155]  # angle depuis l'avant (-Y) ; 52° = bord de l'ouverture
    nb = 12
    c, r = HOOD_CENTER, HOOD_RADII

    def point(alpha, j, scale):
        al, be = math.radians(alpha), 2 * math.pi * j / nb
        dx, dy, dz = math.sin(al) * math.cos(be), -math.cos(al), math.sin(al) * math.sin(be)
        k = max(0.0, -dz)  # bas de la capuche : tombe et s'élargit sur les épaules
        return Vector((c.x + r.x * scale * dx * (1 + 0.45 * k),
                       c.y + r.y * scale * dy * (1 + 0.2 * k),
                       c.z + r.z * scale * dz * (1 + 0.7 * k)))

    rims = []
    for scale, cell, outward in ((1.0, "hood", 1.0), (0.88, "dark", -1.0)):
        rect = cell_rect(cell)
        grid = []
        for alpha in alphas:
            row = []
            for j in range(nb):
                p = point(alpha, j, scale)
                row.append(b.vert(p, hood_weight(p)))
            grid.append(row)
        back = point(180, 0, scale)
        pole = b.vert(back, hood_weight(back))
        nv = len(alphas)
        for i in range(nv - 1):
            for j in range(nb):
                j2 = (j + 1) % nb
                idx = [grid[i][j], grid[i][j2], grid[i + 1][j2], grid[i + 1][j]]
                uv = [cuv(rect, j / nb, i / nv), cuv(rect, (j + 1) / nb, i / nv),
                      cuv(rect, (j + 1) / nb, (i + 1) / nv), cuv(rect, j / nb, (i + 1) / nv)]
                mid = sum((b.verts[k] for k in idx), Vector()) / 4
                b.face_toward(idx, uv, True, (mid - c) * outward)
        for j in range(nb):
            j2 = (j + 1) % nb
            idx = [grid[-1][j], grid[-1][j2], pole]
            uv = [cuv(rect, j / nb, (nv - 1) / nv), cuv(rect, (j + 1) / nb, (nv - 1) / nv),
                  cuv(rect, (j + 0.5) / nb, 1.0)]
            mid = sum((b.verts[k] for k in idx), Vector()) / 3
            b.face_toward(idx, uv, True, (mid - c) * outward)
        rims.append(grid[0])
    rect = cell_rect("hood")
    outer, inner = rims
    for j in range(nb):
        j2 = (j + 1) % nb
        b.face_toward([outer[j], outer[j2], inner[j2], inner[j]],
                      [cuv(rect, j / nb, 0), cuv(rect, (j + 1) / nb, 0),
                       cuv(rect, (j + 1) / nb, 0.04), cuv(rect, j / nb, 0.04)],
                      False, Vector((0, -1, 0)))


def build_gear(b):
    # Sac à dos : corps, rabat, poche extérieure, poches latérales, couchage roulé dessous.
    tube(b, [((0, 0.225, 1.00), 0.150, 0.085, PACK), ((0, 0.225, 1.04), 0.168, 0.098, PACK),
             ((0, 0.225, 1.34), 0.168, 0.098, PACK), ((0, 0.22, 1.41), 0.150, 0.082, PACK)],
         (1, 0, 0), "canvas", 10)
    box(b, (-0.155, 0.135, 1.385), (0.155, 0.318, 1.428), PACK, "canvas")
    box(b, (-0.11, 0.31, 1.06), (0.11, 0.35, 1.24), PACK, "canvas")
    for side in (1, -1):
        sbox(b, side, 0.16, 0.20, 0.17, 0.28, 1.05, 1.22, PACK, "canvas")
    tube(b, [((-0.21, 0.225, 0.935), 0.06, 0.06, {"Spine": 0.6, "Chest": 0.4}),
             ((0.21, 0.225, 0.935), 0.06, 0.06, {"Spine": 0.6, "Chest": 0.4})],
         (0, 0, 1), "pads", 10)
    # Bretelles : du haut du sac, par-dessus l'épaule, jusqu'au ceinturon.
    k = 1 / math.sqrt(2)
    for side in (1, -1):
        path = [(0.10, 0.15, 1.40), (0.11, 0.06, 1.475), (0.115, -0.05, 1.47),
                (0.12, -0.125, 1.38), (0.125, -0.13, 1.20), (0.125, -0.125, 1.04)]
        tube(b, [((side * x, y, z), 0.028 / k, 0.007 / k, {"Chest": 1}) for x, y, z in path],
             (1, 0, 0), "strap", 4, smooth=False, phase=math.pi / 4)
    # Ceinturon, boucle, poches, conteneurs à artefacts.
    hips = {"Hips": 1}
    tube(b, [((0, 0, 0.925), 0.174, 0.124, hips), ((0, 0, 0.985), 0.172, 0.122, hips)],
         (1, 0, 0), "strap", 12, start=None, end=None, smooth=False)
    box(b, (-0.03, -0.132, 0.93), (0.03, -0.118, 0.98), hips, "metal")
    for side in (1, -1):
        sbox(b, side, 0.06, 0.13, -0.15, -0.105, 0.88, 0.97, hips, "pads")
        tube(b, [((side * 0.18, 0.02, 0.87), 0.033, 0.033, hips),
                 ((side * 0.18, 0.02, 0.97), 0.033, 0.033, hips)],
             (1, 0, 0), "metal", 8)


def soft(b, fn, *args):
    """Construit une partie souple (poids automatiques corrigés)."""
    b.auto = True
    result = fn(b, *args)
    b.auto = False
    return result


def build_body():
    b = Builder()
    build_torso(b)
    for side in (1, -1):
        build_arm(b, side)
        build_leg(b, side)
    build_head(b)
    soft(b, build_hood)
    build_gear(b)
    return b


# --- Texture ---------------------------------------------------------------------

BAYER4 = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16.0


def paint_texture():
    rng = np.random.default_rng(SEED)
    c = TEX_SIZE // GRID
    yy, xx = np.mgrid[0:c, 0:c]
    u, v = (xx + 0.5) / c, (yy + 0.5) / c

    def noise(block):
        g = rng.random((c // block + 1, c // block + 1))
        return np.kron(g, np.ones((block, block)))[:c, :c]

    def fabric(rgb, amount=0.12, weave=True):
        n = 0.6 * noise(8) + 0.4 * noise(2) - 0.5
        f = 1 + 2 * amount * n
        if weave:
            f -= 0.04 * ((xx + yy) % 4 == 0)
        return np.array(rgb)[None, None, :] * f[..., None]

    def shade(img, mask, factor):
        img[mask] *= factor

    def seam(img, along_u, pos, width=1.0, factor=0.72):
        coord = u if along_u else v
        d = np.abs(((coord - pos) + 0.5) % 1.0 - 0.5) * c
        shade(img, d < width, factor)
        stitch = (np.abs(d - width - 1.5) < 0.6) & (((yy if along_u else xx) // 3) % 2 == 0)
        shade(img, stitch, 1.18)

    cells = {}
    img = fabric((0.40, 0.42, 0.27))  # veste : avant en u = 0,75
    for pos in (0.0, 0.25, 0.5):
        seam(img, True, pos)
    shade(img, v < 0.07, 0.78)
    shade(img, v > 0.86, 0.88)
    zip_d = np.abs(u - 0.75) * c
    img[zip_d < 1.5] = (0.10, 0.10, 0.09)
    img[(zip_d < 1.5) & (yy % 4 < 2)] = (0.55, 0.55, 0.50)
    cells["jacket"] = img

    img = fabric((0.40, 0.42, 0.27))  # manche : couture dessous (u = 0,5), poignet
    seam(img, True, 0.5)
    shade(img, v > 0.9, 0.75)
    cells["sleeve"] = img

    img = fabric((0.28, 0.30, 0.24))  # pantalon
    seam(img, True, 0.0)
    seam(img, True, 0.5)
    cells["pants"] = img

    img = fabric((0.12, 0.11, 0.095), 0.2, weave=False)  # tige de botte : lacets à l'avant
    laces = (np.abs(u - 0.25) < 0.07) & (yy % 10 < 2)
    img[laces] = (0.30, 0.27, 0.22)
    img[(np.abs(np.abs(u - 0.25) - 0.075) < 0.012) & (yy % 10 < 3)] = (0.45, 0.45, 0.42)
    cells["boots"] = img

    img = fabric((0.15, 0.15, 0.14), 0.15, weave=False)  # gants
    shade(img, (xx % 32 < 1), 0.7)
    cells["gloves"] = img

    img = fabric((0.43, 0.45, 0.29))  # capuche : couture sommitale (u = 0,25), bord
    seam(img, True, 0.25)
    shade(img, v < 0.08, 0.7)
    cells["hood"] = img

    img = fabric((0.19, 0.20, 0.18), 0.08, weave=False)  # caoutchouc du masque
    shade(img, noise(2) > 0.92, 1.3)
    cells["rubber"] = img

    rr = np.hypot(u - 0.5, v - 0.5) * 2  # oculaire : verre sombre, reflet, sertissage
    img = np.zeros((c, c, 3))
    img[:] = (0.05, 0.09, 0.08)
    img += (0.10 * (1 - rr))[..., None]
    hl = np.hypot((u - 0.36) / 1.4, v - 0.66) < 0.11
    img[hl] = (0.62, 0.72, 0.66)
    img[rr > 0.86] = (0.42, 0.43, 0.41)
    cells["lens"] = img

    img = fabric((0.32, 0.35, 0.21), 0.1, weave=False)  # cartouche : peinture olive, côtes, éclats
    shade(img, yy % 16 < 3, 0.65)
    img[noise(2) > 0.94] = (0.48, 0.48, 0.45)
    cells["filter"] = img

    img = fabric((0.46, 0.42, 0.29))  # toile du sac : surpiqûres au bord
    edge = np.minimum(np.minimum(xx, c - 1 - xx), np.minimum(yy, c - 1 - yy))
    shade(img, edge < 3, 0.78)
    shade(img, (edge == 6) & (((xx + yy) // 3) % 2 == 0), 0.75)
    cells["canvas"] = img

    img = fabric((0.27, 0.21, 0.13), 0.1)  # sangles
    for pos in (0.0, 0.25, 0.5, 0.75):
        seam(img, True, pos, 0.8, 0.7)
    cells["strap"] = img

    cells["dark"] = fabric((0.06, 0.06, 0.06), 0.25, weave=False)

    img = fabric((0.21, 0.22, 0.17))  # rembourrages, poches, couchage
    shade(img, (xx % 21 == 0) | (yy % 21 == 0), 0.7)
    cells["pads"] = img

    img = fabric((0.44, 0.45, 0.44), 0.15, weave=False)  # métal
    shade(img, noise(1) > 0.97, 1.35)
    cells["metal"] = img

    img = fabric((0.08, 0.08, 0.08), 0.15, weave=False)  # semelle crantée
    shade(img, yy % 8 < 3, 0.55)
    cells["sole"] = img

    cells["leather"] = fabric((0.13, 0.115, 0.10), 0.2, weave=False)

    tex = np.zeros((TEX_SIZE, TEX_SIZE, 3))
    for name, (cx, cy) in CELLS.items():
        tex[cy * c:(cy + 1) * c, cx * c:(cx + 1) * c] = cells[name]
    levels = 31
    th = np.tile(BAYER4, (TEX_SIZE // 4, TEX_SIZE // 4))[..., None]
    tex = np.floor(np.clip(tex, 0, 1) * levels + th) / levels
    return np.clip(tex, 0, 1)


def make_texture():
    tex = paint_texture()
    rgba = np.concatenate([tex, np.ones((TEX_SIZE, TEX_SIZE, 1))], axis=2).astype(np.float32)
    img = bpy.data.images.new("T_Stalker_Gen", TEX_SIZE, TEX_SIZE, alpha=False)
    img.pixels.foreach_set(rgba.ravel())
    os.makedirs(os.path.dirname(TEXTURE_PATH), exist_ok=True)
    img.filepath_raw = TEXTURE_PATH
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)
    loaded = bpy.data.images.load(TEXTURE_PATH)
    loaded.name = "T_Stalker"
    return loaded


def make_material(image):
    mat = bpy.data.materials.new("M_Stalker")
    nt = mat.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    bsdf.inputs["Roughness"].default_value = 0.9
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = image
    tex.interpolation = "Closest"
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    return mat


# --- Objets ----------------------------------------------------------------------

def make_rig():
    data = bpy.data.armatures.new(RIG_NAME)
    rig = bpy.data.objects.new(RIG_NAME, data)
    bpy.context.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    for name, parent, head, tail in bone_list():
        eb = data.edit_bones.new(name)
        eb.head, eb.tail, eb.roll = head, tail, 0.0
        if parent:
            eb.parent = data.edit_bones[parent]
            eb.use_connect = False
    bpy.ops.object.mode_set(mode="OBJECT")
    return rig


def make_stalker():
    b = build_body()
    me = bpy.data.meshes.new(NAME)
    me.from_pydata([tuple(p) for p in b.verts], [], b.faces)
    if len(me.polygons) != len(b.faces):
        raise AssertionError("from_pydata a modifié le nombre de faces")
    uv = me.uv_layers.new(name="UVMap")
    uv.data.foreach_set("uv", [c for face in b.uvs for p in face for c in p])
    me.polygons.foreach_set("use_smooth", b.smooth)
    me.update()
    obj = bpy.data.objects.new(NAME, me)
    bpy.context.collection.objects.link(obj)

    rig = make_rig()
    auto = auto_weights(obj, rig, b.rigid)
    weights, stats = correct_weights(b, auto)
    for i, src in b.follow.items():  # protections : poids finaux du tissu dessous
        weights[i] = dict(weights[src])
    for g in list(obj.vertex_groups):
        obj.vertex_groups.remove(g)
    groups = {name: obj.vertex_groups.new(name=name) for name, *_ in bone_list()}
    for i, w in enumerate(weights):
        for bone, value in w.items():
            groups[bone].add([i], value, "REPLACE")
    me.materials.append(make_material(make_texture()))
    return obj, rig, b, stats


# --- Poids automatiques corrigés ---------------------------------------------------

MAX_INFLUENCES = 4      # limite de Unity (Skin Weights : 4 Bones)
MIN_WEIGHT = 0.01
SIDE_X = 0.02           # au-delà, un sommet central appartient à un côté
MIRROR_TOL = 1e-5
FALLBACK_MAX = 0.10     # part maximale de sommets souples sans solution de diffusion


def auto_weights(obj, rig, rigid):
    """Parente le maillage à l'armature ; renvoie {os: poids} par sommet (diffusion de chaleur de Blender).

    La diffusion se calcule sur une copie sans les sommets `rigid` (mains : les doigts, qu'aucun os ne traverse,
    rendraient le système sans solution pour tout le corps) ; ils reçoivent {} et gardent leurs poids dessinés."""
    keep = [i for i in range(len(obj.data.vertices)) if i not in rigid]
    index = {v: k for k, v in enumerate(keep)}
    me = bpy.data.meshes.new("HeatCopy")
    me.from_pydata([tuple(obj.data.vertices[i].co) for i in keep], [],
                   [[index[i] for i in p.vertices] for p in obj.data.polygons if all(i in index for i in p.vertices)])
    copy = bpy.data.objects.new("HeatCopy", me)
    bpy.context.collection.objects.link(copy)

    def parent(child, kind):
        bpy.ops.object.select_all(action="DESELECT")
        child.select_set(True)
        rig.select_set(True)
        bpy.context.view_layer.objects.active = rig
        bpy.ops.object.parent_set(type=kind)

    parent(copy, "ARMATURE_AUTO")
    names = {g.index: g.name for g in copy.vertex_groups}
    weights = [{} for _ in obj.data.vertices]
    for k, v in enumerate(me.vertices):
        weights[keep[k]] = {names[g.group]: g.weight for g in v.groups if g.weight > 0}
    bpy.data.objects.remove(copy)
    bpy.data.meshes.remove(me)

    parent(obj, "ARMATURE")
    if obj.parent != rig or not any(m.type == "ARMATURE" and m.object == rig for m in obj.modifiers):
        raise AssertionError("parentage ARMATURE non appliqué")
    return weights


def bone_side(name):
    return 1 if name.startswith("Left") else -1 if name.startswith("Right") else 0


def mirror_bone(name):
    side = bone_side(name)
    if side == 0:
        return name
    return ("Right" + name[4:]) if side > 0 else ("Left" + name[5:])


def bone_neighbours():
    near = {name: {name} for name, *_ in bone_list()}
    for name, parent, *_ in bone_list():
        if parent:
            near[name].add(parent)
            near[parent].add(name)
    return near


def allowed_bones(designed, x, near):
    """Os de la zone (poids dessinés) et leurs voisins directs, sans ceux du côté opposé."""
    allowed = set().union(*(near[k] for k in designed))
    sides = {bone_side(k) for k in designed} - {0}
    if not sides and abs(x) > SIDE_X:
        sides = {1 if x > 0 else -1}
    if len(sides) == 1:
        allowed = {k for k in allowed if bone_side(k) in (0, *sides)}
    return allowed


def finish_weights(w):
    """Garde les 4 plus fortes influences, retire les poids < 0,01, normalise."""
    top = sorted(w.items(), key=lambda kv: (-kv[1], kv[0]))[:MAX_INFLUENCES]
    top = [(k, v) for k, v in top if v >= MIN_WEIGHT] or top[:1]
    total = sum(v for _, v in top)
    return {k: v / total for k, v in top}


def finish_weights_centered(w):
    """Comme finish_weights pour un sommet de l'axe : garde ou retire chaque paire gauche/droite entière."""
    pairs = {}
    for k, v in w.items():
        pairs.setdefault(k.replace("Right", "Left"), []).append((k, v))
    kept, count = {}, 0
    for _, members in sorted(pairs.items(), key=lambda kv: (-kv[1][0][1], kv[0])):
        if members[0][1] < MIN_WEIGHT or count + len(members) > MAX_INFLUENCES:
            continue
        kept.update(members)
        count += len(members)
    if not kept:
        return finish_weights(w)
    total = sum(kept.values())
    return {k: v / total for k, v in kept.items()}


def mirror_index(verts, soft):
    from mathutils.kdtree import KDTree
    tree = KDTree(len(verts))
    for i, p in enumerate(verts):
        tree.insert(p, i)
    tree.balance()
    mirror = {}
    for i, p in enumerate(verts):
        if not soft[i]:
            continue
        found = [(d, j) for _, j, d in tree.find_range(Vector((-p.x, p.y, p.z)), MIRROR_TOL) if soft[j]]
        if found:
            mirror[i] = min(found)[1]
    return mirror


def correct_weights(b, auto):
    near = bone_neighbours()
    stats = {"soft": 0, "fallback": 0, "trimmed": 0.0, "asym": 0.0, "unmirrored": 0}
    raw = []
    for i, designed in enumerate(b.weights):
        if not b.soft[i]:
            raw.append(finish_weights(designed))
            continue
        stats["soft"] += 1
        allowed = allowed_bones(designed, b.verts[i].x, near)
        heat = auto[i]
        kept = {k: v for k, v in heat.items() if k in allowed}
        stats["trimmed"] += sum(heat.values()) - sum(kept.values())
        if sum(kept.values()) < 0.05:  # diffusion sans solution : poids dessinés
            stats["fallback"] += 1
            kept = designed
        raw.append(finish_weights(kept))
    # Symétrie : côté gauche (x ≥ 0) moyenné avec son miroir, côté droit recopié en miroir.
    mirror = mirror_index(b.verts, b.soft)
    out = list(raw)
    for i in range(len(raw)):
        if not b.soft[i]:
            continue
        j = mirror.get(i)
        if j is None:
            stats["unmirrored"] += 1
            continue
        mw = {mirror_bone(k): v for k, v in raw[j].items()}
        keys = set(raw[i]) | set(mw)
        stats["asym"] = max(stats["asym"], max(abs(raw[i].get(k, 0) - mw.get(k, 0)) for k in keys))
        avg = {k: 0.5 * (raw[i].get(k, 0) + mw.get(k, 0)) for k in keys}
        if abs(b.verts[i].x) <= MIRROR_TOL:
            out[i] = finish_weights_centered(avg)
        elif b.verts[i].x > 0:
            out[i] = finish_weights(avg)
    for i, j in mirror.items():
        if b.verts[i].x < -MIRROR_TOL:
            out[i] = {mirror_bone(k): v for k, v in out[j].items()}
    return out, stats


# --- Contrôles -------------------------------------------------------------------

def tri_count(mesh):
    return sum(len(p.vertices) - 2 for p in mesh.polygons)


def check_weights(obj, b, stats):
    errors = []
    names = {g.index: g.name for g in obj.vertex_groups}
    final = [{names[g.group]: g.weight for g in v.groups} for v in obj.data.vertices]
    over = sum(1 for w in final if len(w) > MAX_INFLUENCES)
    if over:
        errors.append(f"{over} sommets à plus de {MAX_INFLUENCES} influences")
    if any(v < MIN_WEIGHT - 1e-6 for w in final for v in w.values()):
        errors.append(f"poids < {MIN_WEIGHT} restants")
    if stats["fallback"] > FALLBACK_MAX * stats["soft"]:
        errors.append(f"diffusion sans solution sur {stats['fallback']}/{stats['soft']} sommets souples")
    if stats["unmirrored"]:
        errors.append(f"{stats['unmirrored']} sommets souples sans miroir")
    asym = 0.0
    for i, j in mirror_index(b.verts, b.soft).items():
        mw = {mirror_bone(k): v for k, v in final[j].items()}
        asym = max(asym, max(abs(final[i].get(k, 0) - mw.get(k, 0)) for k in set(final[i]) | set(mw)))
    if asym > 1e-3:
        errors.append(f"poids non symétriques (écart {asym:.4f})")
    near = bone_neighbours()
    leak = sum(1 for i, w in enumerate(final)
               if not set(w) <= allowed_bones(b.weights[i], b.verts[i].x, near))
    if leak:
        errors.append(f"{leak} sommets influencés hors de leur zone")
    print(f"GEN_STALKER: poids automatiques sur {stats['soft']} sommets souples, "
          f"{stats['fallback']} en secours, {stats['trimmed']:.2f} de poids hors zone retirés, "
          f"asymétrie brute {stats['asym']:.3f} -> {asym:.4f}")
    return errors


def check_stalker(obj, rig):
    errors = []
    me = obj.data
    tris = tri_count(me)
    if not TRI_MIN <= tris <= TRI_MAX:
        errors.append(f"{tris} triangles hors de [{TRI_MIN}, {TRI_MAX}]")
    bones = {bone.name for bone in rig.data.bones}
    missing = [n for n in HUMANOID_REQUIRED if n not in bones]
    if missing:
        errors.append(f"os Humanoid manquants : {missing}")
    names = {g.index: g.name for g in obj.vertex_groups}
    for v in me.vertices:
        total = sum(g.weight for g in v.groups)
        if not v.groups or abs(total - 1.0) > 1e-4:
            errors.append(f"sommet {v.index} : poids total {total:.3f}")
            break
        if any(names[g.group] not in bones for g in v.groups):
            errors.append(f"sommet {v.index} : groupe sans os")
            break
    zs = [v.co.z for v in me.vertices]
    xs = [v.co.x for v in me.vertices]
    height = max(zs)
    if not hc.origin_on_ground(obj):
        errors.append(f"origine hors sol (z min {min(zs):.4f})")
    if not 1.70 <= height <= 1.90:
        errors.append(f"hauteur {height:.3f} m")
    arms = [x for x in xs if abs(x) < 0.70]  # mains exclues : prises différentes à gauche et à droite
    if abs(min(arms) + max(arms)) > 1e-4:
        errors.append("silhouette non symétrique en X")
    for side in ("Left", "Right"):  # pose en T : bras horizontaux, dans l'axe X
        for n in ("UpperArm", "LowerArm", "Hand"):
            bone = rig.data.bones[side + n]
            d = (bone.tail_local - bone.head_local).normalized()
            if abs(abs(d.x) - 1.0) > 1e-4:
                errors.append(f"{side}{n} n'est pas horizontal")
    if rig.data.bones["LeftHand"].head_local.x <= 0:
        errors.append("main gauche du côté -X")
    for p in me.polygons:
        if p.area < 1e-8:
            errors.append(f"face {p.index} dégénérée")
            break
    img = me.materials[0].node_tree.nodes["Image Texture"].image
    if tuple(img.size) != (TEX_SIZE, TEX_SIZE):
        errors.append(f"texture {tuple(img.size)}")
    if hc.check_names():
        errors += hc.check_names()
    print(f"GEN_STALKER: {tris} triangles, {len(me.vertices)} sommets, {len(bones)} os, "
          f"hauteur {height:.3f} m, envergure {max(xs) - min(xs):.3f} m")
    return errors


# --- Planche d'aperçu --------------------------------------------------------------

def flat_material(name, rgb):
    mat = bpy.data.materials.new(name)
    mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*rgb, 1)
    return mat


def add_label(text, loc, size):
    curve = bpy.data.curves.new(f"Label_{text}", "FONT")
    curve.body = text
    curve.size = size
    curve.align_x = "CENTER"
    obj = bpy.data.objects.new(curve.name, curve)
    obj.location = loc
    obj.rotation_euler = (math.radians(90), 0, 0)
    obj.data.materials.append(flat_material("M_Label", (0.9, 0.85, 0.6)))
    bpy.context.collection.objects.link(obj)


def render_preview(obj, rig):
    scene = bpy.context.scene
    obj.hide_render = True
    rig.hide_render = True
    views = [(-1.35, 0, "Face"), (0.0, -90, "Profil"), (1.35, 180, "Dos")]
    for i, (x, rot, label) in enumerate(views):
        view = bpy.data.objects.new(f"View_{i}", obj.data)  # copie sans armature, pose de repos
        bpy.context.collection.objects.link(view)
        view.location = (x, 0, 0)
        view.rotation_euler = (0, 0, math.radians(rot))
        add_label(label, (x, -0.6, 1.95), 0.11)
    height = max(v.co.z for v in obj.data.vertices)
    add_label(f"{NAME} — {tri_count(obj.data)} tris — {height:.2f} m — texture 512".replace(".", ","),
              (0, -0.6, -0.22), 0.09)
    floor = bpy.data.objects.new("Floor", bpy.data.meshes.new("Floor"))
    floor.data.from_pydata([(-2.6, -0.6, -0.03), (2.6, -0.6, -0.03), (2.6, -0.6, 0.0),
                            (-2.6, -0.6, 0.0)], [], [(0, 1, 2, 3)])
    floor.data.materials.append(flat_material("M_Ground", (0.08, 0.08, 0.075)))
    bpy.context.collection.objects.link(floor)

    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 3.0
    sun.rotation_euler = (math.radians(55), 0, math.radians(-30))
    bpy.context.collection.objects.link(sun)
    world = bpy.data.worlds.new("World")
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.33, 0.35, 0.38, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 1.0
    scene.world = world

    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = 4.9
    cam.location = (0.0, -8.0, 0.98)
    cam.rotation_euler = (math.radians(90), 0, 0)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 1600, 900
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "Standard"
    scene.render.image_settings.file_format = "PNG"
    scene.render.filepath = PREVIEW
    os.makedirs(os.path.dirname(PREVIEW), exist_ok=True)
    bpy.ops.render.render(write_still=True)


# --- Principal -----------------------------------------------------------------

def main():
    hc.new_scene()
    obj, rig, b, stats = make_stalker()
    errors = check_stalker(obj, rig) + check_weights(obj, b, stats)
    if errors:
        raise AssertionError("gen_stalker : " + " ; ".join(errors))
    path = hc.export_fbx(os.path.join(OUT_DIR, f"{NAME}.fbx"), [obj, rig])
    print(f"GEN_STALKER: export {path}")
    render_preview(obj, rig)
    print(f"GEN_STALKER: OK planche {PREVIEW}")


if __name__ == "__main__":
    main()

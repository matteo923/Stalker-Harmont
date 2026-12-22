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

Variante PNJ (S12-T02) : SK_Stalker_NPC, même armature et mêmes mains, triangles sans plafond, low-poly
réaliste : manteau long à capuche fendu devant, visage et bonnet, tour de cou, sac à dos équipé, ceinturon, bottes ;
masque à gaz optionnel en maillage séparé (SK_Stalker_NPC_GasMask, rigide sur Head). Atlas 512 cuit (Cycles) puis peint.

Écrit Assets/_Project/Art/Models/Characters/SK_Stalker.fbx et SK_Stalker_NPC.fbx,
      Assets/_Project/Art/Textures/T_Stalker.png et T_Stalker_NPC.png,
      Docs/stalker_preview.png et Docs/stalker_npc_preview.png.

    blender --background --factory-startup --python-exit-code 1 --python gen_stalker.py [-- player npc]
    (sans argument : les deux variantes)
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
    return save_texture(paint_texture(), TEXTURE_PATH)


def save_texture(tex, path):
    name = os.path.splitext(os.path.basename(path))[0]
    rgba = np.concatenate([tex, np.ones((TEX_SIZE, TEX_SIZE, 1))], axis=2).astype(np.float32)
    img = bpy.data.images.new(name + "_Gen", TEX_SIZE, TEX_SIZE, alpha=False)
    img.pixels.foreach_set(rgba.ravel())
    os.makedirs(os.path.dirname(path), exist_ok=True)
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)
    loaded = bpy.data.images.load(path)
    loaded.name = name
    return loaded


def make_material(image, name="M_Stalker"):
    mat = bpy.data.materials.new(name)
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


# --- Variante PNJ (S12-T02) --------------------------------------------------------
#
# Même armature et mêmes mains que le joueur ; corps, visage et équipement plus détaillés, sans plafond de triangles.
# Poids analytiques (fonctions lisses de la position) ; sangles et poches recopient les poids du tissu qu'elles touchent.
# Atlas : dépliage métrique, cuisson de la position, de l'occlusion et des arêtes, puis peinture par pixel.

NPC_NAME = "SK_Stalker_NPC"
NPC_MASK_NAME = "SK_Stalker_NPC_GasMask"  # objet séparé : masque retiré en désactivant son renderer
NPC_TEXTURE_PATH = os.path.join(os.path.dirname(TEXTURE_PATH), "T_Stalker_NPC.png")
NPC_PREVIEW = os.path.join(ROOT, "Docs", "stalker_npc_preview.png")
NPC_SEED = 1202
NPC_SAMPLES = 24
NPC_BAKE = 1024  # cuisson à 2 x TEX_SIZE, réduite ensuite
NPC_CELLS = ["void", "coat", "hood", "lining", "pants", "boots", "sole", "gloves", "scarf", "beanie", "skin", "eye",
             "canvas", "bedroll", "strap", "pads", "metal", "leather", "rubber", "lens", "filter", "patch"]
# Densité de texture par matière (1 = moyenne du corps).
NPC_UV_SCALE = {"skin": 2.4, "eye": 4.0, "lining": 0.35, "sole": 0.6, "rubber": 1.5, "lens": 2.0, "beanie": 0.8,
                "pants": 0.9}


def smooth(e0, e1, x):
    t = min(1.0, max(0.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


def keyed(table, x):
    """Interpolation lisse (Catmull-Rom) d'une table triée [(x, a, b, ...)]."""
    if x <= table[0][0]:
        return table[0][1:]
    if x >= table[-1][0]:
        return table[-1][1:]
    i = next(k for k in range(len(table) - 1) if table[k + 1][0] >= x)
    t = (x - table[i][0]) / (table[i + 1][0] - table[i][0])
    p = [table[min(max(i + d, 0), len(table) - 1)] for d in (-1, 0, 1, 2)]
    return tuple(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3)
                 for a, b, c, d in zip(*(q[1:] for q in p)))


def spline(points, count):
    keys = [(i, *p) for i, p in enumerate(points)]
    return [Vector(keyed(keys, (len(points) - 1) * k / (count - 1))) for k in range(count)]


def fold(p, freq, seed):
    """Plis de tissu : bruit anisotrope à crêtes arrondies, entre -1 et 1."""
    from mathutils import noise
    q = Vector((p[0] * freq[0] + seed, p[1] * freq[1] - seed, p[2] * freq[2] + 0.37 * seed))
    return 0.7 * (1 - 2 * abs(noise.noise(q))) + 0.6 * noise.noise(q * 2.1) - 0.35


class NpcBuilder(Builder):
    def __init__(self):
        super().__init__()
        self.cell, self.part = "coat", 0
        self.manual = False  # UV métriques fournies ; sinon projection automatique
        self.cells, self.parts, self.metric = [], [], []

    def face(self, idx, uv, smooth_):
        super().face(idx, uv, smooth_)
        self.cells.append(self.cell)
        self.parts.append(self.part)
        self.metric.append(self.manual)


def grid(b, rows, w, cell, closed=True, inside=False):
    """Nappe de rangées de points, normales vers l'extérieur des rangées (ou l'intérieur), UV en mètres."""
    b.cell = cell
    ids = [[b.vert(p, w(p) if callable(w) else w) for p in row] for row in rows]
    nr, nc = len(rows), len(rows[0])
    cols = nc if closed else nc - 1
    us, vs = [0.0], [0.0]
    for j in range(cols):
        us.append(us[-1] + sum((rows[i][(j + 1) % nc] - rows[i][j]).length for i in range(nr)) / nr)
    for i in range(nr - 1):
        vs.append(vs[-1] + sum((rows[i + 1][j] - rows[i][j]).length for j in range(nc)) / nc)
    quads, total = [], 0.0
    for i in range(nr - 1):
        c = (sum(rows[i], Vector()) + sum(rows[i + 1], Vector())) / (2 * nc)
        for j in range(cols):
            k = (j + 1) % nc
            idx = [ids[i][j], ids[i][k], ids[i + 1][k], ids[i + 1][j]]
            pts = [b.verts[v] for v in idx]
            total += newell(pts).dot(sum(pts, Vector()) / 4 - c)
            quads.append((idx, [(us[j], vs[i]), (us[j + 1], vs[i]), (us[j + 1], vs[i + 1]), (us[j], vs[i + 1])]))
    b.manual = True
    for idx, uv in quads:
        if (total < 0) != inside:
            idx, uv = idx[::-1], uv[::-1]
        b.face(idx, uv, True)
    b.manual = False
    return ids


def row_normals(b, ids, closed=True):
    """Normales extérieures d'une nappe (sens : loin du centre de chaque rangée)."""
    nr, nc = len(ids), len(ids[0])
    out = []
    for i in range(nr):
        c = sum((b.verts[k] for k in ids[i]), Vector()) / nc
        row = []
        for j in range(nc):
            j0, j1 = ((j - 1) % nc, (j + 1) % nc) if closed else (max(j - 1, 0), min(j + 1, nc - 1))
            du = b.verts[ids[i][j1]] - b.verts[ids[i][j0]]
            dv = b.verts[ids[min(i + 1, nr - 1)][j]] - b.verts[ids[max(i - 1, 0)][j]]
            n = du.cross(dv).normalized()
            row.append(n if n.dot(b.verts[ids[i][j]] - c) >= 0 else -n)
        out.append(row)
    return out


def displace(b, ids, fn, closed=True):
    normals = row_normals(b, ids, closed)
    moves = [(k, n * fn(b.verts[k])) for r, nrow in zip(ids, normals) for k, n in zip(r, nrow)]
    for k, d in moves:
        b.verts[k] += d


def fan(b, row, pole, w, cell):
    """Ferme une rangée par un éventail vers `pole`."""
    b.cell = cell
    c = sum((b.verts[k] for k in row), Vector()) / len(row)
    p = Vector(pole)
    out = p - c
    if out.length < 1e-5:
        out = newell([b.verts[k] for k in row])
    v = b.vert(p, w(p) if callable(w) else w)
    for j in range(len(row)):
        idx = [row[j], row[(j + 1) % len(row)], v]
        b.face_toward(idx, [(0, 0), (1, 0), (0.5, 1)], True, out)


def sring(center, rx, ry, n, e=2.0, phase=0.0, ax=(1, 0, 0), ay=(0, 1, 0)):
    """Anneau superelliptique (e = 2 : ellipse ; plus grand : rectangle arrondi)."""
    c, ax, ay = Vector(center), Vector(ax), Vector(ay)
    pts = []
    for j in range(n):
        a = phase + 2 * math.pi * j / n
        cs, sn = math.cos(a), math.sin(a)
        pts.append(c + ax * (rx * math.copysign(abs(cs) ** (2 / e), cs))
                   + ay * (ry * math.copysign(abs(sn) ** (2 / e), sn)))
    return pts


def frame(axis, hint=(0, 0, 1)):
    t = Vector(axis).normalized()
    a = Vector(hint) - t * t.dot(Vector(hint))
    a = a.normalized() if a.length > 1e-4 else t.orthogonal().normalized()
    return t, a, t.cross(a)


def barrel(b, p0, axis, profile, n, w, cell, cap_cell=None, e=2.0):
    """Pièce de révolution : profil [(distance le long de l'axe, rayon)], fermée aux deux bouts."""
    t, a, c = frame(axis)
    rows = [sring(Vector(p0) + t * d, r, r, n, e, 0.0, a, c) for d, r in profile]
    ids = grid(b, rows, w, cell)
    fan(b, ids[0], Vector(p0) + t * profile[0][0], w, cell)
    fan(b, ids[-1], Vector(p0) + t * profile[-1][0], w, cap_cell or cell)
    return ids


def rbox(b, center, size, yaw, w, cell, bevel=0.008, pitch=0.0):
    """Boîte aux arêtes arrondies : size (largeur, profondeur, hauteur) ; yaw = 0 regarde vers -Y."""
    from mathutils import Matrix
    m = Matrix.Rotation(yaw, 3, "Z") @ Matrix.Rotation(pitch, 3, "X")
    ax, ay, az = m @ Vector((1, 0, 0)), m @ Vector((0, 1, 0)), m @ Vector((0, 0, 1))
    hx, hy, hz = (s / 2 for s in size)
    bv = min(bevel, hx * 0.9, hy * 0.9, hz * 0.9)

    def ring(z, inset):
        x, y, q = hx - inset, hy - inset, bv * 0.7
        pts = [(x - q, -y), (x, -y + q), (x, y - q), (x - q, y), (-x + q, y), (-x, y - q), (-x, -y + q), (-x + q, -y)]
        return [Vector(center) + ax * px + ay * py + az * z for px, py in pts]

    ids = grid(b, [ring(-hz, bv), ring(-hz + bv, 0), ring(hz - bv, 0), ring(hz, bv)], w, cell)
    fan(b, ids[0], Vector(center) - az * hz, w, cell)
    fan(b, ids[-1], Vector(center) + az * hz, w, cell)


def ribbon(b, points, normals, width, thick, w, cell, closed=False):
    """Sangle plate de section rectangulaire posée le long de `points`."""
    m = len(points)
    rows = []
    for i, (p, n) in enumerate(zip(points, normals)):
        a, c = (points[(i - 1) % m], points[(i + 1) % m]) if closed else (points[max(i - 1, 0)], points[min(i + 1, m - 1)])
        t = (c - a).normalized()
        n = (n - t * n.dot(t)).normalized()
        s = t.cross(n) * (width / 2)
        rows.append([p - s, p + s, p + s + n * thick, p - s + n * thick])
    if closed:
        rows.append([q.copy() for q in rows[0]])
    ids = grid(b, rows, w, cell)
    if not closed:
        for row in (ids[0], ids[-1]):
            other = ids[1] if row is ids[0] else ids[-2]
            b.face_toward(row, [(0, 0), (1, 0), (1, 1), (0, 1)], True, b.verts[row[0]] - b.verts[other[0]])


class Surface:
    """Surface déjà construite : projection des sangles et poches, et copie des poids du tissu."""
    def __init__(self, b, first, last):
        from mathutils.bvhtree import BVHTree
        self.b, self.faces = b, b.faces[first:last]
        self.tree = BVHTree.FromPolygons(b.verts, self.faces)

    def near(self, p):
        return self.tree.find_nearest(Vector(p))

    def weight(self, p):
        q, _, f, _ = self.near(p)
        w = {}
        for k in self.faces[f]:
            s = 1 / ((self.b.verts[k] - q).length + 1e-3)
            for bone, v in self.b.weights[k].items():
                w[bone] = w.get(bone, 0) + s * v
        return finish_weights(norm_w(w))

    def lay(self, points, offset):
        """Points posés sur la surface à `offset` et normales lissées."""
        hits = [self.near(p) for p in points]
        normals = [h[1] for h in hits]
        for _ in range(3):
            normals = [(normals[max(i - 1, 0)] + normals[i] * 2 + normals[min(i + 1, len(hits) - 1)]).normalized()
                       for i in range(len(hits))]
        pts = [h[0] + n * offset for h, n in zip(hits, normals)]
        for _ in range(2):
            pts = [pts[0]] + [(pts[i - 1] + pts[i] * 2 + pts[i + 1]) / 4 for i in range(1, len(pts) - 1)] + [pts[-1]]
        return pts, normals


# Manteau : z, centre y, demi-largeur, demi-profondeur.
COAT = [
    (0.550, 0.012, 0.236, 0.186), (0.65, 0.012, 0.222, 0.172), (0.76, 0.010, 0.208, 0.158), (0.87, 0.006, 0.194, 0.146),
    (0.945, 0.004, 0.182, 0.136), (0.985, 0.003, 0.172, 0.129), (1.03, 0.003, 0.180, 0.135), (1.12, 0.003, 0.186, 0.136),
    (1.22, 0.004, 0.194, 0.138), (1.31, 0.006, 0.200, 0.136), (1.375, 0.008, 0.196, 0.128), (1.42, 0.010, 0.168, 0.114),
    (1.455, 0.010, 0.128, 0.101), (1.49, 0.006, 0.096, 0.092),
]


def coat_point(z, theta, offset=0.0):
    """theta = 0 devant (-Y), croissant vers la gauche du personnage (+X)."""
    cy, rx, ry = keyed(COAT, z)
    sn, cs, e = math.sin(theta), math.cos(theta), 2 / 2.35
    return Vector(((rx + offset) * math.copysign(abs(sn) ** e, sn), cy - (ry + offset) * math.copysign(abs(cs) ** e, cs), z))


def coat_yaw(z, theta):
    d = coat_point(z, theta + 0.05) - coat_point(z, theta - 0.05)
    return math.atan2(d.y, d.x)


def coat_weight(p):
    x, z = p[0], p[2]
    if z < 0.97:
        leg = 0.88 * smooth(0.97, 0.66, z)
        left = smooth(-0.09, 0.09, x)
        return {"Hips": 1 - leg, "LeftUpperLeg": leg * left, "RightUpperLeg": leg * (1 - left)}
    if z < 1.16:
        return blend({"Hips": 1.0}, {"Spine": 1.0}, smooth(1.0, 1.14, z))
    w = blend({"Spine": 1.0}, {"Chest": 1.0}, smooth(1.16, 1.32, z))
    w = blend(w, {"Neck": 1.0}, 0.8 * smooth(1.44, 1.51, z))
    arm = 0.45 * smooth(0.10, 0.19, abs(x)) * smooth(1.30, 1.40, z)
    return blend(w, {side_name(1 if x > 0 else -1, "Shoulder"): 1.0}, arm)


def npc_coat(b):
    n = 46
    zs = [0.55 + (1.49 - 0.55) * i / 38 for i in range(39)]

    def gap(z):  # pan ouvert sous la ceinture
        return 0.20 * smooth(0.93, 0.55, z)

    rows = [[coat_point(z, gap(z) + (2 * math.pi - 2 * gap(z)) * j / n) for j in range(n + 1)] for z in zs]
    ids = grid(b, rows, coat_weight, "coat", closed=False)

    def folds(p):
        z = p.z
        waist = math.exp(-((z - 1.05) / 0.045) ** 2)
        skirt = smooth(0.97, 0.75, z)
        torso = 1 - smooth(0.93, 1.02, z)
        body = (1 - skirt) * (1 - torso) * smooth(1.48, 1.40, z)
        edge = smooth(0.015, 0.05, abs(p.x)) if p.y < 0 else 1.0  # devant à plat sous la patte de boutonnage
        return edge * (0.0075 * skirt * fold(p, (13, 13, 2.2), 3.1) + 0.0065 * body * fold(p, (6, 6, 13), 7.7)
                       + 0.006 * waist * fold(p, (16, 16, 9), 1.3))

    displace(b, ids, folds, closed=False)
    # Doublure du pan, bords cousus.
    normals = row_normals(b, ids, closed=False)
    low = [i for i, z in enumerate(zs) if z < 0.97]
    inner = [[b.verts[ids[i][j]] - normals[i][j] * 0.009 for j in range(n + 1)] for i in low]
    lin = grid(b, inner, coat_weight, "lining", closed=False, inside=True)
    b.cell = "coat"
    quad = [(0, 0), (1, 0), (1, 1), (0, 1)]
    for j in range(n):
        b.face_toward([ids[0][j], ids[0][j + 1], lin[0][j + 1], lin[0][j]], quad, True, Vector((0, 0, -1)))
    for i in low[:-1]:
        for j, away in ((0, 1), (n, n - 1)):
            b.face_toward([ids[i][j], ids[i + 1][j], lin[i + 1][j], lin[i][j]], quad, True,
                          b.verts[ids[i][j]] - b.verts[ids[i][away]])
    return ids


def npc_sleeve(b, side):
    sh, ua, la, hand = (side_name(side, k) for k in ("Shoulder", "UpperArm", "LowerArm", "Hand"))
    radii = [(0.05, 0.060), (0.11, 0.073), (0.17, 0.080), (0.25, 0.074), (0.33, 0.068), (0.40, 0.064), (0.46, 0.063),
             (0.52, 0.062), (0.60, 0.058), (0.65, 0.054), (0.675, 0.050), (0.70, 0.053)]

    def w(p):
        x = abs(p[0])
        if x < 0.17:
            return blend({"Chest": 0.7, sh: 0.3}, {sh: 0.5, ua: 0.5}, smooth(0.05, 0.17, x))
        if x < 0.36:
            return blend({sh: 0.5, ua: 0.5}, {ua: 1.0}, smooth(0.17, 0.27, x))
        return blend({ua: 1.0}, {la: 1.0}, smooth(0.39, 0.53, x))

    def ring(x, r, n=18):
        return sring((side * x, 0.005, 1.41), r, r * 0.97, n, ax=(0, 0, 1), ay=(0, 1, 0))

    xs = [0.05 + 0.65 * i / 30 for i in range(31)]
    ids = grid(b, [ring(x, keyed(radii, x)[0]) for x in xs], w, "coat")

    def folds(p):
        x = abs(p.x)
        elbow = math.exp(-((x - 0.46) / 0.07) ** 2)
        wrist = math.exp(-((x - 0.61) / 0.05) ** 2)
        arm = smooth(0.10, 0.20, x) * smooth(0.69, 0.66, x)
        inner = 0.5 + 0.5 * max(0.0, -(p.y - 0.005) / 0.06)
        crease = math.sin(x * 2 * math.pi / 0.052 + 1.5 * math.sin(6 * p.z) + side)
        return arm * (0.0055 * fold(p, (15, 9, 9), 4.4 + side) + 0.0045 * elbow * inner * crease + 0.0035 * wrist * crease)

    displace(b, ids, folds)
    fan(b, ids[0], (side * 0.02, 0.005, 1.41), w, "coat")
    # Revers du poignet, refermé sur le gant.
    lip = grid(b, [ring(0.70, 0.0525), ring(0.698, 0.045), ring(0.68, 0.043)], {la: 1}, "lining")
    fan(b, lip[-1], (side * 0.675, 0.005, 1.41), {la: 1}, "lining")
    centers = [Vector((side * x, 0.005, 1.41)) for x in xs]
    b.cell = "patch"
    pad_shell(b, ids, centers, tuple(range(16, 24)), Vector((0, 1, 0)), 7, 0.006, "pads")  # coudière cousue
    # Patte de serrage au poignet.
    band = [Vector((side * 0.655, 0.005 + 0.0565 * math.sin(a), 1.41 + 0.0575 * math.cos(a)))
            for a in (2 * math.pi * k / 18 for k in range(18))]
    ribbon(b, band, [(p - Vector((side * 0.655, 0.005, 1.41))).normalized() for p in band], 0.022, 0.004, {la: 1},
           "strap", closed=True)
    rbox(b, (side * 0.655, -0.054, 1.425), (0.030, 0.010, 0.026), 0, {la: 1}, "metal", 0.003)
    # Gant : manchette puis main du joueur (mêmes prises d'arme).
    cuff = grid(b, [ring(x, r, 14) for x, r in ((0.672, 0.040), (0.70, 0.040), (0.712, 0.037), (0.724, 0.031))],
                {la: 0.35, hand: 0.65}, "gloves")
    fan(b, cuff[-1], (side * 0.727, 0.005, 1.41), {hand: 1}, "gloves")
    b.cell = "gloves"
    build_hand(b, side, {hand: 1})
    for y in (-0.031, -0.010, 0.0105, 0.030):  # renforts des phalanges
        rbox(b, (side * 0.800, y * 1.02, 1.4245), (0.024, 0.016, 0.009), 0, {hand: 1}, "leather", 0.004)


def npc_leg(b, side):
    ul, ll, foot, toes = (side_name(side, k) for k in ("UpperLeg", "LowerLeg", "Foot", "Toes"))
    x = side * 0.10
    table = [(0.24, 0.012, 0.047, 0.051), (0.285, 0.011, 0.060, 0.066), (0.33, 0.010, 0.066, 0.072),
             (0.40, 0.008, 0.066, 0.071), (0.50, 0.004, 0.069, 0.073), (0.60, 0.002, 0.075, 0.079),
             (0.74, 0.0, 0.085, 0.090), (0.88, 0.0, 0.092, 0.099), (0.96, 0.0, 0.088, 0.096)]

    def w(p):
        if p[2] > 0.7:
            return blend({ul: 1.0}, {"Hips": 1.0}, 0.65 * smooth(0.84, 0.97, p[2]))
        return blend({ll: 1.0}, {ul: 1.0}, smooth(0.42, 0.58, p[2]))

    zs = [0.24 + 0.72 * i / 32 for i in range(33)]
    rows = [sring((x, cy, z), rx, ry, 18, 2.1) for z in zs for cy, rx, ry in [keyed(table, z)]]
    ids = grid(b, rows, w, "pants")

    def folds(p):
        knee = math.exp(-((p.z - 0.47) / 0.07) ** 2)
        blouse = math.exp(-((p.z - 0.34) / 0.05) ** 2)
        crease = math.sin(p.z * 2 * math.pi / 0.055 + 1.2 * math.sin(9 * p.x) + 2 * side)
        return smooth(0.24, 0.29, p.z) * (0.006 * fold(p, (9, 9, 13), 9.2 + 2 * side) + 0.003 * knee * crease
                                          + 0.0045 * blouse * crease)

    displace(b, ids, folds)
    fan(b, ids[0], (x, 0.012, 0.235), {ll: 1}, "pants")
    fan(b, ids[-1], (x, 0.0, 1.00), {"Hips": 1}, "pants")
    centers = [Vector((x, keyed(table, z)[0], z)) for z in zs]
    # Genouillère : semelle souple, coque rigide et deux sangles.
    b.cell = "pads"
    pad_shell(b, ids, centers, tuple(range(8, 16)), Vector((0, -1, 0)), 7, 0.011, "pads")
    shell = [sring((x, -0.078 - d, 0.495), r, r * 1.22, 14, 2.6, ax=(1, 0, 0), ay=(0, 0, 1))
             for d, r in ((0.0, 0.046), (0.012, 0.044), (0.022, 0.034), (0.027, 0.018))]
    cap = grid(b, shell, {ul: 0.5, ll: 0.5}, "rubber")
    fan(b, cap[-1], (x, -0.108, 0.495), {ul: 0.5, ll: 0.5}, "rubber")
    for z in (0.440, 0.555):
        cy, rx, ry = keyed(table, z)
        pts = sring((x, cy, z), rx + 0.007, ry + 0.007, 18, 2.1)
        ribbon(b, pts, [(p - Vector((x, cy, z))).normalized() for p in pts], 0.024, 0.004, w, "strap", closed=True)

    # Botte : pied lofté du talon à la pointe, semelle à talon, tige, col, lacets et sangle.
    sections = [(0.088, 0.026, 0.080), (0.076, 0.037, 0.106), (0.045, 0.0425, 0.128), (0.0, 0.0425, 0.130),
                (-0.04, 0.0435, 0.115), (-0.08, 0.047, 0.094), (-0.12, 0.050, 0.080), (-0.16, 0.049, 0.071),
                (-0.188, 0.041, 0.062), (-0.205, 0.027, 0.050)]

    def foot_w(p):
        return blend({foot: 1.0}, {toes: 1.0}, smooth(-0.09, -0.13, p[1]))

    ys = [0.088 - 0.293 * i / 17 for i in range(18)]
    rows = []
    for y in ys:
        hw, top = keyed([(-s[0], *s[1:]) for s in sections], -y)
        rows.append(sring((x, y, (top + 0.018) / 2), hw, (top - 0.018) / 2, 16, 2.5, ax=(1, 0, 0), ay=(0, 0, 1)))
    fid = grid(b, rows, foot_w, "boots")
    displace(b, fid, lambda p: 0.0022 * smooth(-0.02, -0.06, p.y) * smooth(-0.15, -0.11, p.y)
             * math.sin(p.y * 2 * math.pi / 0.022) * smooth(0.05, 0.08, p.z))  # plis de marche
    fan(b, fid[0], (x, 0.093, 0.05), {foot: 1}, "boots")
    fan(b, fid[-1], (x, -0.212, 0.036), {toes: 1}, "boots")

    def slab(y0, y1, z0, z1, grow, count):
        lines = [y0 + (y1 - y0) * k / count for k in range(count + 1)]
        hw = [keyed([(-s[0], *s[1:]) for s in sections], -y)[0] + grow for y in lines]
        out = [Vector((x + h, y, 0)) for h, y in zip(hw, lines)] + [Vector((x - h, y, 0)) for h, y in
                                                                  zip(hw[::-1], lines[::-1])]
        side_ids = grid(b, [[p + Vector((0, 0, z)) for p in out] for z in (z0, z1)], foot_w, "sole")
        for row, d in ((side_ids[0], -1), (side_ids[1], 1)):
            m = len(row)
            for k in range(count):
                b.face_toward([row[k], row[k + 1], row[m - 2 - k], row[m - 1 - k]], [(0, 0), (1, 0), (1, 1), (0, 1)],
                              True, Vector((0, 0, d)))

    slab(0.094, -0.213, 0.013, 0.030, 0.006, 14)
    slab(0.094, 0.020, 0.0, 0.014, 0.004, 4)
    slab(-0.030, -0.206, 0.0, 0.014, 0.004, 8)

    shaft = [(0.095, 0.018, 0.0435, 0.062), (0.13, 0.015, 0.0465, 0.058), (0.18, 0.012, 0.051, 0.057),
             (0.24, 0.011, 0.057, 0.062), (0.29, 0.011, 0.061, 0.067), (0.305, 0.011, 0.066, 0.072)]

    def shaft_w(p):
        return blend({foot: 1.0}, {ll: 1.0}, smooth(0.075, 0.165, p[2]))

    szs = [0.095 + 0.21 * i / 11 for i in range(12)]
    rows = [sring((x, cy, z), rx, ry, 18) for z in szs for cy, rx, ry in [keyed(shaft, z)]]
    sid = grid(b, rows, shaft_w, "boots")
    displace(b, sid, lambda p: 0.0025 * smooth(0.20, 0.13, p.z) * math.sin(p.z * 2 * math.pi / 0.03 + 4 * p.x))
    rim = [sring((x, 0.011, z), 0.066 - d, 0.072 - d, 18) for z, d in ((0.305, 0), (0.314, 0.003), (0.310, 0.010),
                                                                    (0.290, 0.012))]
    grid(b, rim, {ll: 1}, "leather")
    for k in range(7):  # lacets croisés
        z = 0.128 + 0.022 * k
        cy, rx, ry = keyed(shaft, z)
        for lean in (1, -1):
            pts = []
            for a in (-0.42, -0.14, 0.14, 0.42):
                pts.append(Vector((x + (rx + 0.003) * math.sin(a), cy - (ry + 0.003) * math.cos(a), z + lean * a * 0.022)))
            ribbon(b, pts, [Vector((0, -1, 0))] * 4, 0.0055, 0.003, shaft_w, "strap")
    cy, rx, ry = keyed(shaft, 0.272)
    pts = sring((x, cy, 0.272), rx + 0.001, ry + 0.001, 18)
    ribbon(b, pts, [(p - Vector((x, cy, 0.272))).normalized() for p in pts], 0.022, 0.004, {ll: 1}, "leather", closed=True)
    rbox(b, (x + side * (rx + 0.006), cy - 0.01, 0.272), (0.026, 0.009, 0.028), side * math.pi / 2, {ll: 1}, "metal", 0.003)


# Tête : z, avancée du visage, arrière, demi-largeur.
HEAD_TABLE = [
    (1.480, 0.050, 0.052, 0.052), (1.510, 0.060, 0.056, 0.053), (1.526, 0.080, 0.060, 0.054), (1.540, 0.089, 0.066, 0.058),
    (1.560, 0.089, 0.076, 0.0645), (1.580, 0.087, 0.084, 0.0685), (1.600, 0.086, 0.090, 0.0715), (1.625, 0.085, 0.095, 0.0745),
    (1.650, 0.084, 0.098, 0.0755), (1.675, 0.086, 0.099, 0.0765), (1.700, 0.084, 0.098, 0.0755), (1.725, 0.072, 0.089, 0.068),
    (1.745, 0.050, 0.068, 0.051), (1.756, 0.026, 0.036, 0.027),
]
EYE = Vector((0.0315, -0.0632, 1.6515))
EYE_R = 0.0126


def skull_point(z, theta, offset=0.0):
    f, back, half = keyed(HEAD_TABLE, z)
    sn, cs, e = math.sin(theta), math.cos(theta), 2 / 2.25
    y = -(f + offset if cs > 0 else back + offset) * math.copysign(abs(cs) ** e, cs)
    return Vector(((half + offset) * math.copysign(abs(sn) ** e, sn), y, z))


def bell(x, z, cx, cz, sx, sz):
    return math.exp(-((x - cx) / sx) ** 2 - ((z - cz) / sz) ** 2)


def face_relief(p):
    """Avancée (vers -Y) des traits du visage."""
    x, z = abs(p.x), p.z
    nose = keyed([(1.592, 0.0, 0.013), (1.600, 0.012, 0.0135), (1.608, 0.0255, 0.0125), (1.618, 0.0245, 0.0105),
                  (1.640, 0.0145, 0.0085), (1.660, 0.0075, 0.0085), (1.675, 0.004, 0.012), (1.69, 0.0, 0.014)], z)
    d = max(0.0, nose[0]) * math.exp(-(x / nose[1]) ** 2)
    d += 0.007 * bell(x, z, 0.0125, 1.604, 0.0060, 0.0065)  # ailes du nez
    d -= 0.0125 * bell(x, z, 0.031, 1.651, 0.0165, 0.0105)  # orbites
    d += 0.0060 * bell(x, z, 0.026, 1.6715, 0.022, 0.0070)  # arcades
    d += 0.0055 * bell(x, z, 0.047, 1.628, 0.016, 0.012)  # pommettes
    d -= 0.0055 * bell(x, z, 0.046, 1.588, 0.014, 0.018)  # joues creuses
    d -= 0.0030 * bell(x, z, 0.026, 1.594, 0.005, 0.014)  # sillon
    d += 0.0060 * bell(x, z, 0.0, 1.5845, 0.021, 0.0052)  # lèvres
    d += 0.0060 * bell(x, z, 0.0, 1.5725, 0.018, 0.0052)
    d -= 0.0035 * bell(x, z, 0.0, 1.5785, 0.024, 0.0025)
    d -= 0.0035 * bell(x, z, 0.0, 1.5625, 0.020, 0.0050)
    d += 0.0060 * bell(x, z, 0.0, 1.5450, 0.017, 0.0110)  # menton
    return d


def npc_head(b):
    n = 48
    # Colonnes resserrées sur le visage, rangées resserrées entre le menton et les arcades.
    thetas = [2 * math.pi * j / n - 0.62 * math.sin(2 * math.pi * j / n) for j in range(n)]
    # Le crâne s'arrête sous le bonnet.
    zs = [1.48, 1.50, 1.515, 1.526] + [1.533 + 0.0052 * i for i in range(31)] + [1.697]
    rows = []
    for z in zs:
        row = [skull_point(z, t) for t in thetas]
        for p, t in zip(row, thetas):
            if math.cos(t) > 0:
                p.y -= face_relief(p) * smooth(0.0, 0.35, math.cos(t))
        rows.append(row)
    ids = grid(b, rows, head_weight_npc, "skin")
    for side in (1, -1):
        c = Vector((side * EYE.x, EYE.y, EYE.z))

        def globe(r, a0, a1, na, yaw=1.25, nb=12, cell="skin", close=False):
            """Calotte autour de l'axe X : a = angle depuis l'avant, vers le haut."""
            strip = []
            for i in range(na + 1):
                a = math.radians(a0 + (a1 - a0) * i / na)
                strip.append([c + Vector((r * math.sin(t), -r * math.cos(t) * math.cos(a), r * math.cos(t) * math.sin(a)))
                              for t in (yaw * (2 * k / nb - 1) for k in range(nb + 1))])
            b.cell = cell
            pid = [[b.vert(p, HEAD) for p in row] for row in strip]
            for i in range(na):
                for k in range(nb):
                    idx = [pid[i][k], pid[i][k + 1], pid[i + 1][k + 1], pid[i + 1][k]]
                    mid = sum((b.verts[v] for v in idx), Vector()) / 4
                    b.face_toward(idx, [(0, 0), (1, 0), (1, 1), (0, 1)], True, mid - c)

        globe(EYE_R, -60, 60, 8, cell="eye")
        globe(EYE_R + 0.0020, 15, 95, 6)  # paupières
        globe(EYE_R + 0.0016, -80, -17, 5)
    # Bonnet de laine sous la capuche.
    bz = [1.688, 1.690, 1.700, 1.712, 1.716, 1.728, 1.742, 1.754, 1.762]
    off = [0.002, 0.009, 0.0105, 0.009, 0.0065, 0.007, 0.007, 0.008, 0.007]
    rows = [[skull_point(min(z, 1.756), t, o) + Vector((0, 0, max(0, z - 1.756) - 0.004 * math.cos(t)))
             for t in (2 * math.pi * j / 32 for j in range(32))] for z, o in zip(bz, off)]
    ids = grid(b, rows, HEAD, "beanie")
    fan(b, ids[-1], (0, 0.005, 1.767), HEAD, "beanie")


def head_weight_npc(p):
    return blend({"Neck": 1.0}, HEAD, smooth(1.485, 1.535, p[2]))


def npc_scarf(b):
    """Tour de cou : trois bourrelets, rentrés dans le col et sous le menton."""
    prof = [(1.440, 0.070), (1.452, 0.078), (1.464, 0.094), (1.468, 0.095), (1.474, 0.102), (1.489, 0.104), (1.500, 0.095),
            (1.511, 0.097), (1.523, 0.092), (1.530, 0.080), (1.522, 0.066)]

    def w(p):
        return blend({"Chest": 1.0}, blend({"Neck": 1.0}, HEAD, 0.6 * smooth(1.49, 1.53, p[2])), smooth(1.41, 1.47, p[2]))

    rows = [[Vector((r * 0.92 * math.sin(t), 0.004 - r * (1.0 if math.cos(t) > 0 else 0.9) * math.cos(t),
                     z + 0.007 * math.sin(2 * t + 9 * z) - 0.006 * max(0, math.cos(t))))
             for t in (2 * math.pi * j / 30 for j in range(30))] for z, r in prof]
    ids = grid(b, rows, w, "scarf")
    displace(b, ids, lambda p: 0.0045 * fold(p, (14, 14, 26), 5.5))


def npc_hood(b):
    """Capuche relevée : coque plissée, ourlet épais, doublure ; tombe sur les épaules."""
    nb, c, r = 40, Vector((0.0, 0.024, 1.640)), Vector((0.124, 0.152, 0.150))
    alphas = [47, 49, 55, 63, 72, 82, 92, 103, 114, 126, 138, 150, 161, 171]

    def point(alpha, j, inset):
        al, be = math.radians(alpha), 2 * math.pi * j / nb
        dx, dy, dz = math.sin(al) * math.cos(be), -math.cos(al), math.sin(al) * math.sin(be)
        k = max(0.0, -dz)
        peak = 0.10 * max(0.0, dz) * abs(dx)  # flancs hauts pincés : couture sommitale marquée
        return Vector((c.x + (r.x - inset) * dx * (1 + 0.42 * k ** 2 - peak),
                       c.y + (r.y - inset) * dy * (1 + 0.12 * k) + 0.012 * k,
                       c.z + (r.z - inset) * dz * (1 + 0.42 * k)))

    def w(p):
        return hood_weight(Vector(p))

    ids = grid(b, [[point(a, j, 0.0) for j in range(nb)] for a in alphas], w, "hood")

    def folds(p):
        side = smooth(1.70, 1.52, p.z)
        return smooth(-0.075, -0.03, p.y) * (0.007 * side * fold(p, (7, 9, 12), 2.2) + 0.003 * fold(p, (10, 10, 10), 6.1))

    displace(b, ids, folds)
    def bottom(row):  # fond légèrement bombé
        return sum((b.verts[k] for k in row), Vector()) / nb + Vector((0, 0.002, 0))

    fan(b, ids[-1], bottom(ids[-1]), w, "hood")
    inner = grid(b, [[point(a, j, 0.016) for j in range(nb)] for a in alphas[2:]], w, "lining", inside=True)
    fan(b, inner[-1], bottom(inner[-1]), w, "lining")
    for k in range(nb):  # le fond de la doublure regarde vers l'avant
        b.faces[-1 - k].reverse()
        b.uvs[-1 - k].reverse()
    # Ourlet : bourrelet entre la coque et la doublure.
    front = [b.verts[k] for k in ids[0]]
    back = [b.verts[k] for k in inner[0]]
    rows = []
    for t, push in ((0.0, 0.0), (0.12, 0.007), (0.45, 0.011), (0.8, 0.006), (1.0, 0.0)):
        rows.append([p.lerp(q, t) + Vector((0, -push, 0)) for p, q in zip(front, back)])
    b.cell = "hood"
    hem = [ids[0]] + [[b.vert(p, w(p)) for p in row] for row in rows[1:-1]] + [inner[0]]
    for i in range(len(hem) - 1):
        for j in range(nb):
            j2 = (j + 1) % nb
            idx = [hem[i][j], hem[i][j2], hem[i + 1][j2], hem[i + 1][j]]
            mid = sum((b.verts[k] for k in idx), Vector()) / 4
            b.face_toward(idx, [(0, 0), (1, 0), (1, 1), (0, 1)], True,
                          Vector((0, -1, 0)) + (mid - c).normalized() * (0.6 - 0.5 * i))
    for side in (1, -1):  # cordons de serrage
        pts = spline([(side * 0.040, -0.098, 1.462), (side * 0.046, -0.119, 1.43), (side * 0.043, -0.133, 1.38),
                      (side * 0.047, -0.143, 1.335)], 9)
        tube(b, [(p, 0.0032, 0.0032, {"Chest": 1}) for p in pts], (1, 0, 0), "strap", 5)
        barrel(b, pts[-1], (0, 0, -1), [(0, 0.0048), (0.014, 0.0055), (0.018, 0.003)], 6, {"Chest": 1}, "metal")


def npc_details(b, cloth):
    """Patte de boutonnage, poches, pattes d'épaule, ceinturon."""
    # Patte de boutonnage : bande posée du col à la ceinture, puis le long du pan gauche.
    zs = [1.430 - 0.485 * i / 24 for i in range(25)]
    pts = [Vector((0.008, coat_point(z, 0.0).y, z)) for z in zs]
    pts, nrm = cloth.lay(pts, 0.0005)
    ribbon(b, pts, nrm, 0.048, 0.006, cloth.weight, "coat")
    for i in range(2, 24, 4):
        t = nrm[i]
        barrel(b, pts[i] + t * 0.004, t, [(0, 0.0085), (0.0045, 0.0085), (0.006, 0.006)], 10, cloth.weight(pts[i]), "metal")
    for side in (1, -1):
        for z, th, size, flap in ((1.255, 0.62, (0.088, 0.020, 0.100), 0.034), (0.800, 0.86, (0.125, 0.024, 0.135), 0.046)):
            p = cloth.near(coat_point(z, side * th))[0]
            yaw = coat_yaw(z, side * th)
            w = cloth.weight  # la poche plie avec le tissu
            rbox(b, p, size, yaw, w, "coat", 0.008)
            out = Vector((math.sin(yaw), -math.cos(yaw), 0))
            q = p + out * 0.004 + Vector((0, 0, size[2] / 2 - flap / 2 + 0.006))
            rbox(b, q, (size[0] + 0.008, size[1] + 0.006, flap), yaw, w, "coat", 0.006)
            barrel(b, q + out * (size[1] / 2 + 0.002) - Vector((0, 0, flap * 0.2)), out,
                   [(0, 0.0075), (0.004, 0.0075), (0.0055, 0.005)], 8, w(q), "metal")
        # Patte d'épaule.
        pts, nrm = cloth.lay([(side * (0.158 - 0.060 * k / 6), 0.005, 1.50) for k in range(7)], -0.001)
        ribbon(b, pts, nrm, 0.034, 0.005, cloth.weight, "coat")
        barrel(b, pts[-2] + nrm[-2] * 0.004, nrm[-2], [(0, 0.007), (0.005, 0.006)], 8, cloth.weight(pts[-2]), "metal")

    hips = {"Hips": 0.9, "Spine": 0.1}
    m = 40
    loop = [coat_point(0.985, 2 * math.pi * k / m, 0.006) for k in range(m)]
    nrm = [Vector((p.x / 0.172 ** 2, p.y / 0.129 ** 2, 0)).normalized() for p in loop]
    ribbon(b, loop, nrm, 0.046, 0.005, hips, "leather", closed=True)
    y = coat_point(0.985, 0).y
    rbox(b, (0, y - 0.013, 0.985), (0.066, 0.008, 0.056), 0, hips, "metal", 0.004)
    rbox(b, (0, y - 0.018, 0.985), (0.040, 0.006, 0.030), 0, hips, "leather", 0.002)

    def on_belt(theta, depth, z):
        yaw = coat_yaw(0.985, theta)
        out = Vector((math.sin(yaw), -math.cos(yaw), 0))
        p = coat_point(0.985, theta, 0.010) + out * (depth / 2)
        return Vector((p.x, p.y, z)), yaw, out

    for theta in (0.50, 0.92, -0.50, -0.92):  # porte-chargeurs
        p, yaw, out = on_belt(theta, 0.036, 0.950)
        rbox(b, p, (0.064, 0.036, 0.125), yaw, hips, "canvas", 0.008)
        q = p + out * 0.003 + Vector((0, 0, 0.040))
        rbox(b, q, (0.070, 0.042, 0.058), yaw, hips, "canvas", 0.007)
        rbox(b, q + out * 0.022 - Vector((0, 0, 0.022)), (0.016, 0.006, 0.030), yaw, hips, "strap", 0.002)
    for theta in (1.45, -1.45):  # conteneurs à artefacts
        p, yaw, out = on_belt(theta, 0.062, 0.945)
        barrel(b, p - Vector((0, 0, 0.066)), (0, 0, 1),
               [(0, 0.024), (0.005, 0.031), (0.022, 0.031), (0.025, 0.028), (0.100, 0.028), (0.103, 0.032), (0.124, 0.032),
                (0.130, 0.026), (0.132, 0.012), (0.140, 0.012)], 14, hips, "metal")
        for z in (0.918, 0.972):
            ring = sring((p.x, p.y, z), 0.0285, 0.0285, 14)
            ribbon(b, ring, [(k - Vector((p.x, p.y, z))).normalized() for k in ring], 0.012, 0.003, hips, "strap", closed=True)
    # Gourde (hanche gauche arrière), trousse de soins (droite arrière), couteau.
    p, yaw, out = on_belt(2.05, 0.056, 0.930)
    side_axis = Vector((math.cos(yaw), math.sin(yaw), 0))
    rows = [sring(p + Vector((0, 0, z)), rx, ry, 16, 2.5, ax=side_axis, ay=out)
            for z, rx, ry in ((-0.085, 0.034, 0.018), (-0.075, 0.046, 0.026), (0.0, 0.050, 0.029), (0.045, 0.046, 0.027),
                              (0.064, 0.028, 0.018), (0.068, 0.015, 0.014), (0.082, 0.015, 0.014))]
    ids = grid(b, rows, hips, "canvas")
    fan(b, ids[0], p - Vector((0, 0, 0.086)), hips, "canvas")
    barrel(b, p + Vector((0, 0, 0.078)), (0, 0, 1), [(0, 0.018), (0.018, 0.018), (0.021, 0.014)], 10, hips, "metal")
    p, yaw, out = on_belt(-2.05, 0.050, 0.945)
    rbox(b, p, (0.105, 0.050, 0.100), yaw, hips, "pads", 0.010)
    rbox(b, p + out * 0.003 + Vector((0, 0, 0.030)), (0.111, 0.054, 0.048), yaw, hips, "pads", 0.008)
    p, yaw, out = on_belt(-1.72, 0.018, 0.880)
    rbox(b, p, (0.034, 0.016, 0.170), yaw, hips, "leather", 0.006)
    barrel(b, p + Vector((0, 0, 0.082)), (0, 0, 1), [(0, 0.017), (0.006, 0.017), (0.008, 0.011), (0.05, 0.013),
                                                     (0.085, 0.011), (0.090, 0.007)], 10, hips, "leather")


def npc_pack(b, cloth):
    """Sac à dos militaire : corps plissé, rabat, poches, sangles à boucles, couchage roulé, gamelle, corde."""
    first = len(b.faces)
    prof = [(0.985, 0.118, 0.066), (0.995, 0.142, 0.084), (1.03, 0.158, 0.096), (1.12, 0.164, 0.102), (1.24, 0.162, 0.102),
            (1.34, 0.156, 0.097), (1.40, 0.148, 0.088), (1.435, 0.128, 0.070)]
    cy = 0.243
    zs = [0.985, 0.995] + [1.01 + 0.425 * i / 17 for i in range(18)]
    rows = [sring((0, cy + (0.102 - ry) * -0.35, z), rx, ry, 36, 3.4) for z in zs for rx, ry in [keyed(prof, z)]]
    ids = grid(b, rows, PACK, "canvas")
    displace(b, ids, lambda p: smooth(0.99, 1.04, p.z) * (0.007 if p.y > 0.2 else 0.003) * fold(p, (8, 8, 12), 8.8))
    fan(b, ids[0], (0, cy, 0.982), PACK, "canvas")
    fan(b, ids[-1], (0, cy, 1.445), PACK, "canvas")
    # Rabat : calotte débordante au bord ourlé.
    lid = [(1.350, 0.160, 0.100), (1.352, 0.170, 0.110), (1.372, 0.170, 0.110), (1.420, 0.164, 0.104), (1.452, 0.144, 0.088),
           (1.468, 0.108, 0.062), (1.474, 0.054, 0.030)]
    rows = [[Vector((p.x, p.y, p.z - 0.055 * smooth(0.25, 0.35, p.y) * smooth(1.45, 1.35, p.z)))
             for p in sring((0, cy + 0.004, z), rx, ry, 36, 3.2)] for z, rx, ry in lid]
    lid_ids = grid(b, rows, PACK, "canvas")
    displace(b, lid_ids, lambda p: 0.004 * fold(p, (9, 9, 9), 12.4))
    fan(b, lid_ids[-1], (0, cy + 0.004, 1.476), PACK, "canvas")
    back = cy + 0.102
    pack = Surface(b, first, len(b.faces))
    rbox(b, (0, back + 0.020, 1.115), (0.205, 0.062, 0.175), math.pi, PACK, "canvas", 0.016)
    rbox(b, (0, back + 0.024, 1.178), (0.213, 0.066, 0.066), math.pi, PACK, "canvas", 0.012)
    for side in (1, -1):
        rbox(b, (side * 0.180, cy, 1.100), (0.150, 0.058, 0.170), side * math.pi / 2, PACK, "canvas", 0.016)
        rbox(b, (side * 0.183, cy, 1.165), (0.156, 0.062, 0.056), side * math.pi / 2, PACK, "canvas", 0.012)
        # Sangles du rabat et boucles.
        x = side * 0.082
        path, nrm = pack.lay(spline([(x, 0.165, 1.468), (x, cy, 1.482), (x, 0.318, 1.462), (x, 0.366, 1.385),
                                     (x, 0.368, 1.30), (x, 0.384, 1.215)], 26), 0.002)
        ribbon(b, path, nrm, 0.026, 0.004, PACK, "strap")
        k = min(range(len(path)), key=lambda i: abs(path[i].z - 1.27) + (0 if path[i].y > cy else 9))
        rbox(b, path[k] + nrm[k] * 0.004, (0.036, 0.010, 0.030), math.pi, PACK, "metal", 0.003)
        # Bretelle : sort du haut du sac, passe l'épaule, descend sur la poitrine et revient sous le bras.
        route = spline([(side * 0.085, 0.165, 1.40), (side * 0.092, 0.115, 1.455), (side * 0.100, 0.03, 1.51),
                        (side * 0.104, -0.06, 1.49), (side * 0.106, -0.13, 1.40), (side * 0.112, -0.15, 1.29),
                        (side * 0.138, -0.14, 1.19), (side * 0.190, -0.05, 1.11), (side * 0.190, 0.06, 1.075),
                        (side * 0.150, 0.135, 1.05)], 46)
        pts, nrm = cloth.lay(route, 0.003)
        ribbon(b, pts[:27], nrm[:27], 0.052, 0.010, cloth.weight, "canvas")  # partie matelassée
        ribbon(b, pts[24:], [n for n in nrm[24:]], 0.026, 0.005, cloth.weight, "strap")
        k = 26
        yaw = math.atan2(nrm[k].x, -nrm[k].y)
        rbox(b, pts[k] + nrm[k] * 0.009, (0.040, 0.008, 0.030), yaw, cloth.weight(pts[k]), "metal", 0.003)
    # Sangle de poitrine.
    pts, nrm = cloth.lay([(0.105 - 0.21 * k / 12, -0.16, 1.315) for k in range(13)], 0.008)
    ribbon(b, pts, nrm, 0.020, 0.004, {"Chest": 1}, "strap")
    rbox(b, pts[6] + nrm[6] * 0.005, (0.036, 0.010, 0.028), 0, {"Chest": 1}, "rubber", 0.004)
    # Radio sur la bretelle gauche.
    p, n, *_ = cloth.near((0.106, -0.15, 1.365))
    w, q = cloth.weight(p), p + n * 0.030
    yaw = math.atan2(n.x, -n.y) * 0.6
    rbox(b, q, (0.050, 0.030, 0.092), yaw, w, "rubber", 0.006)
    rbox(b, q + Vector((0, -0.016, 0.018)), (0.036, 0.004, 0.026), yaw, w, "metal", 0.0015)
    barrel(b, q + Vector((0.014, 0, 0.044)), (0, 0, 1), [(0, 0.0055), (0.012, 0.0055), (0.014, 0.0032), (0.085, 0.0026)],
           6, w, "rubber")
    barrel(b, q + Vector((-0.012, 0, 0.044)), (0, 0, 1), [(0, 0.007), (0.010, 0.007)], 8, w, "metal")
    # Couchage roulé sous le sac, bouts en spirale.
    r = 0.068
    c0 = Vector((-0.205, 0.235, 0.912))
    prof = [(0.0, 0.020), (0.004, 0.034), (-0.002, 0.036), (0.006, 0.050), (0.0, 0.052), (0.008, r - 0.004)] + [
        (0.02 + 0.37 * k / 8, r) for k in range(9)] + [(0.402, r - 0.004), (0.410, 0.052), (0.404, 0.050), (0.412, 0.036),
                                                     (0.406, 0.034), (0.410, 0.020)]
    roll = barrel(b, c0, (1, 0, 0), prof, 20, PACK, "bedroll")
    displace(b, roll[6:15], lambda p: 0.004 * fold(p, (18, 6, 6), 3.9))
    for x in (-0.120, 0.120):
        ring = [Vector((x, 0.235 + (r + 0.003) * math.sin(a), 0.912 + (r + 0.003) * math.cos(a)))
                for a in (2 * math.pi * k / 20 for k in range(20))]
        ribbon(b, ring, [(p - Vector((x, 0.235, 0.912))).normalized() for p in ring], 0.022, 0.004, PACK, "strap", closed=True)
        rbox(b, (x, 0.235 + r + 0.008, 0.925), (0.030, 0.008, 0.026), math.pi, PACK, "metal", 0.003)
    # Gamelle à droite, corde lovée à gauche.
    barrel(b, (-0.212, cy + 0.01, 1.215), (0, 0, 1), [(0, 0.030), (0.004, 0.036), (0.075, 0.036), (0.077, 0.039),
                                                     (0.086, 0.039), (0.090, 0.028)], 14, PACK, "metal")
    for k in range(4):
        loop = [Vector((0.180 + 0.010 * (k % 2) + 0.004 * k, cy + (0.036 + 0.003 * k) * math.sin(a),
                        1.275 + (0.062 + 0.004 * k) * math.cos(a))) for a in (2 * math.pi * j / 18 for j in range(18))]
        rows = []
        for i, p in enumerate(loop):
            t = (loop[(i + 1) % 18] - loop[i - 1]).normalized()
            _, a, c = frame(t, (1, 0, 0))
            rows.append(sring(p, 0.0065, 0.0065, 6, ax=a, ay=c))
        rows.append([q.copy() for q in rows[0]])
        grid(b, rows, PACK, "strap")


def npc_mask(b):
    """Masque à gaz : pièce faciale moulée, oculaires cerclés, soupape, cartouche latérale, brides."""
    b.part = 1
    n = 40
    span = math.radians(104)

    def surface(z, t, off):
        p = skull_point(z, t, off)
        front = smooth(0.1, 0.8, math.cos(t))
        x = abs(p.x)
        d = 0.031 * bell(x, z, 0.0, 1.594, 0.031, 0.036) + 0.004 * bell(x, z, 0.0, 1.668, 0.030, 0.010)
        d -= 0.004 * bell(x, z, 0.034, 1.652, 0.018, 0.016)
        d += 0.012 * bell(x, z, 0.0, 1.535, 0.040, 0.014)
        return p + Vector((0, -d * front, 0))

    def edge(z, t):  # bord dégagé des tempes et remontant sous l'oreille
        return z + 0.020 * smooth(0.9, 1.8, abs(t)) * smooth(1.62, 1.54, z)

    zs = [1.520 + 0.196 * i / 24 for i in range(25)]
    ts = [span * (2 * j / n - 1) for j in range(n + 1)]
    rows = [[surface(edge(z, t), t, 0.0095) for t in ts] for z in zs]
    ids = grid(b, rows, HEAD, "rubber", closed=False)
    # Bourrelet d'étanchéité sur tout le pourtour.
    border = ids[0] + [r[-1] for r in ids[1:]] + ids[-1][::-1][1:] + [r[0] for r in ids[::-1][1:-1]]
    pts = [b.verts[k].copy() for k in border]
    m = len(pts)
    rim = []
    for i, p in enumerate(pts):
        _, a, c = frame(pts[(i + 1) % m] - pts[i - 1], Vector((p.x, p.y, 0.0)))
        rim.append(sring(p - a * 0.004, 0.0062, 0.0062, 6, ax=a, ay=c))
    rim.append([q.copy() for q in rim[0]])
    grid(b, rim, HEAD, "rubber")
    for side in (1, -1):
        axis = Vector((side * 0.30, -1, 0.04)).normalized()
        p0 = Vector((side * 0.0345, -0.080, 1.6535))
        t, a, c = frame(axis)
        prof = [(0.0, 0.0315), (0.017, 0.0305), (0.019, 0.0325), (0.026, 0.0325), (0.028, 0.0295), (0.025, 0.0262)]
        grid(b, [sring(p0 + t * d, r, r, 20, ax=a, ay=c) for d, r in prof], HEAD, "metal")
        glass = grid(b, [sring(p0 + t * d, r, r, 20, ax=a, ay=c) for d, r in ((0.024, 0.0268), (0.0265, 0.018),
                                                                          (0.0278, 0.009))], HEAD, "lens")
        fan(b, glass[-1], p0 + t * 0.0282, HEAD, "lens")
    # Soupape et membrane phonique.
    barrel(b, (0, -0.112, 1.590), (0, -1, -0.22), [(0, 0.029), (0.012, 0.028), (0.014, 0.0305), (0.022, 0.0305),
                                                 (0.024, 0.026), (0.021, 0.023), (0.021, 0.012), (0.024, 0.010)],
           20, HEAD, "rubber", "metal")
    # Cartouche filtrante à gauche, raccord fileté.
    axis = Vector((0.66, -0.62, -0.42)).normalized()
    p0 = Vector((0.036, -0.088, 1.566))
    barrel(b, p0, axis, [(0, 0.022), (0.022, 0.022), (0.024, 0.026), (0.032, 0.026), (0.033, 0.038), (0.036, 0.041),
                         (0.044, 0.041), (0.046, 0.039), (0.056, 0.039), (0.058, 0.041), (0.064, 0.041), (0.066, 0.039),
                         (0.076, 0.039), (0.078, 0.041), (0.086, 0.041), (0.090, 0.036), (0.088, 0.030), (0.090, 0.010)],
           20, HEAD, "filter", "metal")
    # Brides élastiques, passées sur le bonnet, et boucles.
    for z0, z1 in ((1.700, 1.722), (1.655, 1.672), (1.572, 1.585)):
        for side in (1, -1):
            pts, nrm = [], []
            for k in range(13):
                t = 1.62 + (math.pi - 1.62) * k / 12
                z = z0 + (z1 - z0) * k / 12
                p = skull_point(z, t, 0.0125)
                p.x *= side
                pts.append(p)
                nrm.append(Vector((p.x, p.y * 0.8, 0)).normalized())
            ribbon(b, pts, nrm, 0.015, 0.003, HEAD, "strap")
            rbox(b, pts[0] + nrm[0] * 0.004, (0.022, 0.006, 0.020), math.atan2(nrm[0].x, -nrm[0].y), HEAD, "metal", 0.002)
    b.part = 0


def build_npc():
    b = NpcBuilder()
    npc_coat(b)
    for side in (1, -1):
        npc_sleeve(b, side)
    cloth = Surface(b, 0, len(b.faces))
    for side in (1, -1):
        npc_leg(b, side)
    npc_head(b)
    npc_scarf(b)
    npc_hood(b)
    npc_details(b, cloth)
    npc_pack(b, cloth)
    npc_mask(b)
    return b


# --- PNJ : dépliage, cuisson et peinture -----------------------------------------------

def unwrap_npc(obj, b):
    """Nappes en UV métriques, autres faces projetées, densité par matière, un seul atlas sans recouvrement."""
    me = obj.data
    scene = bpy.context.scene
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    scene.tool_settings.use_uv_select_sync = True
    scene.tool_settings.mesh_select_mode = (False, False, True)
    me.vertices.foreach_set("select", [False] * len(me.vertices))
    me.edges.foreach_set("select", [False] * len(me.edges))
    me.polygons.foreach_set("select", [not m for m in b.metric])
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.0)
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.average_islands_scale()
    bpy.ops.object.mode_set(mode="OBJECT")
    uv = np.empty(len(me.loops) * 2)
    me.uv_layers[0].data.foreach_get("uv", uv)
    scale = np.concatenate([[NPC_UV_SCALE.get(c, 1.0)] * len(f) for c, f in zip(b.cells, b.faces)])
    me.uv_layers[0].data.foreach_set("uv", (uv.reshape(-1, 2) * scale[:, None]).ravel())
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.pack_islands(rotate=True, scale=True, margin_method="FRACTION", margin=0.0035)
    bpy.ops.object.mode_set(mode="OBJECT")


def split_part(obj, b, part, name):
    """Copie de l'objet réduite aux faces d'une partie."""
    import bmesh
    copy = obj.copy()
    copy.data = obj.data.copy()
    copy.name = copy.data.name = name
    bpy.context.collection.objects.link(copy)
    bm = bmesh.new()
    bm.from_mesh(copy.data)
    bm.faces.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[bm.faces[i] for i, p in enumerate(b.parts) if p != part], context="FACES")
    bm.to_mesh(copy.data)
    bm.free()
    return copy


def bake_maps(objects):
    """Cuit position, occlusion, arêtes et matière ; le visage est cuit sans l'ombre du masque."""
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.use_denoising = False
    scene.cycles.seed = NPC_SEED
    scene.render.bake.margin = 4
    scene.render.bake.margin_type = "EXTEND"
    mat = bpy.data.materials.new("M_Bake")
    nt = mat.node_tree
    nt.nodes.clear()
    out, emit = nt.nodes.new("ShaderNodeOutputMaterial"), nt.nodes.new("ShaderNodeEmission")
    nt.links.new(emit.outputs[0], out.inputs["Surface"])
    target = nt.nodes.new("ShaderNodeTexImage")
    nt.nodes.active = target
    geo = nt.nodes.new("ShaderNodeNewGeometry")
    shift = nt.nodes.new("ShaderNodeVectorMath")
    shift.inputs[1].default_value = (2, 2, 2)  # émission positive
    nt.links.new(geo.outputs["Position"], shift.inputs[0])
    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 8
    ao.inputs["Distance"].default_value = 0.14
    bevel = nt.nodes.new("ShaderNodeBevel")
    bevel.samples = 8
    bevel.inputs["Radius"].default_value = 0.006
    dot = nt.nodes.new("ShaderNodeVectorMath")
    dot.operation = "DOT_PRODUCT"
    nt.links.new(bevel.outputs[0], dot.inputs[0])
    nt.links.new(geo.outputs["Normal"], dot.inputs[1])
    cell = nt.nodes.new("ShaderNodeAttribute")
    cell.attribute_name = "cell"
    pack = nt.nodes.new("ShaderNodeCombineColor")
    nt.links.new(ao.outputs["AO"], pack.inputs[0])
    nt.links.new(dot.outputs["Value"], pack.inputs[1])
    nt.links.new(cell.outputs["Fac"], pack.inputs[2])
    for obj in objects:
        obj.data.materials.clear()
        obj.data.materials.append(mat)

    maps = []
    for name, source, samples in (("Bake_Position", shift.outputs[0], 1), ("Bake_Masks", pack.outputs[0], NPC_SAMPLES)):
        for link in list(emit.inputs["Color"].links):
            nt.links.remove(link)
        nt.links.new(source, emit.inputs["Color"])
        img = bpy.data.images.new(name, NPC_BAKE, NPC_BAKE, alpha=False, float_buffer=True, is_data=True)
        target.image = img
        scene.cycles.samples = samples
        for i, obj in enumerate(objects):
            for other in objects[i + 1:]:
                other.hide_render = True  # le corps est cuit sans le masque
            bpy.ops.object.select_all(action="DESELECT")
            obj.select_set(True)
            bpy.context.view_layer.objects.active = obj
            bpy.ops.object.bake(type="EMIT", use_clear=i == 0)
            for other in objects[i + 1:]:
                other.hide_render = False
        px = np.empty(NPC_BAKE * NPC_BAKE * 4, dtype=np.float32)
        img.pixels.foreach_get(px)
        maps.append(px.reshape(NPC_BAKE, NPC_BAKE, 4)[..., :3].astype(np.float64))
        target.image = None
        bpy.data.images.remove(img)
    for obj in objects:
        obj.data.materials.clear()
    bpy.data.materials.remove(mat)
    return maps[0] - 2.0, maps[1]


def paint_npc(position, masks):
    """Couleurs par pixel d'après la position 3D : étoffes usées, boue en bas, crasse dans les creux, visage."""
    rng = np.random.default_rng(NPC_SEED)
    lattice = rng.random((32, 32, 32))

    def noise(freq, stretch=(1, 1, 1)):
        q = position * freq * np.array(stretch) + 100.0
        i = np.floor(q).astype(int)
        f = q - i
        f = f * f * (3 - 2 * f)
        total = 0.0
        for dx in (0, 1):
            for dy in (0, 1):
                for dz in (0, 1):
                    w = (np.where(dx, f[..., 0], 1 - f[..., 0]) * np.where(dy, f[..., 1], 1 - f[..., 1])
                         * np.where(dz, f[..., 2], 1 - f[..., 2]))
                    total = total + w * lattice[(i[..., 0] + dx) % 32, (i[..., 1] + dy) % 32, (i[..., 2] + dz) % 32]
        return total

    def step(e0, e1, v):
        t = np.clip((v - e0) / (e1 - e0), 0, 1)
        return t * t * (3 - 2 * t)

    def mix(img, color, amount):
        return img + (np.array(color) - img) * np.clip(amount, 0, 1)[..., None]

    x, y, z = np.abs(position[..., 0]), position[..., 1], position[..., 2]
    ao, edge = np.clip(masks[..., 0], 0, 1), np.clip(1 - masks[..., 1], 0, 1)
    cell = np.rint(masks[..., 2]).astype(int)
    big, mid, fine = noise(5), noise(22), noise(110)
    grain = rng.random(x.shape)
    stain = noise(9.0)

    base = {  # couleur, variation, usure des arêtes (couleur, force), boue
        "void": ((0.20, 0.19, 0.15), 0.1, None, 0), "coat": ((0.385, 0.350, 0.245), 0.20, ((0.55, 0.51, 0.39), 0.5), 1),
        "hood": ((0.375, 0.345, 0.245), 0.20, ((0.55, 0.51, 0.39), 0.5), 0), "lining": ((0.15, 0.14, 0.12), 0.15, None, 0.5),
        "pants": ((0.235, 0.245, 0.225), 0.18, None, 1), "boots": ((0.165, 0.130, 0.100), 0.25, ((0.36, 0.29, 0.22), 0.8), 1),
        "sole": ((0.085, 0.080, 0.075), 0.2, None, 1), "gloves": ((0.205, 0.175, 0.140), 0.22, ((0.36, 0.31, 0.25), 0.6), 0),
        "scarf": ((0.315, 0.220, 0.175), 0.22, None, 0), "beanie": ((0.150, 0.160, 0.165), 0.2, None, 0),
        "skin": ((0.660, 0.490, 0.395), 0.08, None, 0), "eye": ((0.70, 0.67, 0.62), 0.03, None, 0),
        "canvas": ((0.265, 0.290, 0.195), 0.20, ((0.46, 0.47, 0.34), 0.6), 0.3), "bedroll": ((0.300, 0.300, 0.285), 0.2, None, 0.3),
        "strap": ((0.230, 0.185, 0.125), 0.18, ((0.40, 0.33, 0.24), 0.5), 0.5),
        "pads": ((0.180, 0.190, 0.150), 0.18, ((0.36, 0.36, 0.30), 0.5), 0.6),
        "metal": ((0.350, 0.350, 0.335), 0.22, ((0.66, 0.65, 0.60), 0.9), 0.3),
        "leather": ((0.235, 0.170, 0.115), 0.24, ((0.46, 0.33, 0.22), 0.8), 0.4),
        "rubber": ((0.130, 0.135, 0.125), 0.16, ((0.27, 0.27, 0.25), 0.6), 0.2), "lens": ((0.075, 0.110, 0.100), 0.05, None, 0),
        "filter": ((0.295, 0.325, 0.205), 0.16, ((0.52, 0.52, 0.47), 0.9), 0), "patch": ((0.265, 0.225, 0.155), 0.2, None, 0),
    }
    img = np.zeros((*x.shape, 3))
    for i, name in enumerate(NPC_CELLS):
        color, vary, wear, mud = base[name]
        tone = 1 + vary * (0.9 * (big - 0.5) + 1.1 * (mid - 0.5) + 0.7 * (fine - 0.5) + 0.35 * (grain - 0.5))
        c = np.array(color)[None, None, :] * tone[..., None]
        if name in ("coat", "hood", "pants", "canvas", "scarf", "beanie", "bedroll", "patch"):  # taches et délavage
            c = mix(c, np.array(color) * 0.62, 0.65 * step(0.62, 0.78, stain))
            c = mix(c, np.array(color) * 1.30, 0.45 * step(0.60, 0.80, noise(13, (1, 1, 0.45))))
        if name in ("scarf", "beanie"):  # côtes de laine
            angle = np.arctan2(position[..., 0], y)
            c *= (1 - 0.22 * (np.sin(angle * 58) > 0.25))[..., None]
        if name == "metal":  # rouille
            c = mix(c, (0.30, 0.17, 0.09), 0.75 * step(0.60, 0.74, 0.6 * mid + 0.4 * fine))
        if name in ("filter", "rubber"):
            c = mix(c, (0.40, 0.38, 0.32), 0.25 * step(0.6, 0.8, mid))
        if wear:
            c = mix(c, wear[0], wear[1] * step(0.02, 0.16, edge) * step(0.25, 0.65, mid * 0.5 + fine * 0.5))
        if mud:
            c = mix(c, (0.245, 0.195, 0.135), mud * 0.85 * step(0.72, 0.02, z + 0.45 * (mid - 0.5) + 0.25 * (fine - 0.5)))
        if name == "skin":
            c = mix(c, (0.66, 0.38, 0.31), 0.45 * np.exp(-((x) / 0.016) ** 2 - ((z - 1.609) / 0.012) ** 2))
            c = mix(c, (0.64, 0.39, 0.32), 0.35 * np.exp(-((x - 0.043) / 0.018) ** 2 - ((z - 1.622) / 0.014) ** 2))
            c = mix(c, (0.36, 0.24, 0.20), 0.45 * np.exp(-((x - 0.031) / 0.017) ** 2 - ((z - 1.6445) / 0.010) ** 2))
            beard = np.maximum(step(1.583, 1.560, z + 0.25 * np.maximum(0, 0.04 - x) - 0.55 * np.maximum(0, x - 0.040)),
                               np.exp(-(x / 0.026) ** 4 - ((z - 1.5925) / 0.0055) ** 2))
            c = mix(c, (0.205, 0.150, 0.115), beard * (0.58 + 0.30 * (grain - 0.3)) * (y < 0.035))
            lips = np.exp(-(x / 0.021) ** 4 - ((z - 1.5785) / 0.0075) ** 4)
            c = mix(c, (0.52, 0.31, 0.27), 0.85 * lips)
            c = mix(c, (0.20, 0.11, 0.09), 0.9 * np.exp(-(x / 0.022) ** 6 - ((z - 1.5785) / 0.0016) ** 2))
            brow = 1.6705 + 0.004 * np.sin(np.clip((x - 0.012) / 0.038, 0, 1) * math.pi) - 0.10 * np.maximum(0, x - 0.040)
            c = mix(c, (0.150, 0.105, 0.080), 0.92 * (np.abs(z - brow) < 0.0038) * (x > 0.012) * (x < 0.049))
            c = mix(c, (0.30, 0.23, 0.18), 0.45 * step(0.58, 0.78, noise(28)))  # crasse
        if name == "eye":
            r = np.hypot(x - EYE.x, z - EYE.z)
            c = mix(c, (0.50, 0.36, 0.32), 0.5 * step(0.007, 0.012, r))
            c = np.where((r < 0.0062)[..., None], np.array((0.24, 0.27, 0.25)), c)
            c = np.where((r < 0.0028)[..., None], np.array((0.03, 0.03, 0.03)), c)
        if name == "lens":
            hl = step(0.55, 0.0, np.abs((z - 1.664) / 0.010 + (x - 0.028) / 0.02))
            c = mix(c, (0.42, 0.50, 0.47), 0.7 * hl)
        occlusion = 0.55 + 0.60 * ao ** 0.8
        if name in ("skin", "eye"):
            occlusion = 0.65 + 0.45 * ao
        img = np.where((cell == i)[..., None], c * occlusion[..., None], img)
    small = img.reshape(TEX_SIZE, 2, TEX_SIZE, 2, 3).mean(axis=(1, 3))
    levels = 31
    th = np.tile(BAYER4, (TEX_SIZE // 4, TEX_SIZE // 4))[..., None]
    return np.clip(np.floor(np.clip(small, 0, 1) * levels + th) / levels, 0, 1)


def make_npc():
    b = build_npc()
    me = bpy.data.meshes.new(NPC_NAME)
    me.from_pydata([tuple(p) for p in b.verts], [], b.faces)
    if len(me.polygons) != len(b.faces):
        raise AssertionError("from_pydata a modifié le nombre de faces")
    me.uv_layers.new(name="UVMap").data.foreach_set("uv", [c for face in b.uvs for p in face for c in p])
    me.polygons.foreach_set("use_smooth", [True] * len(b.faces))
    me.attributes.new("cell", "FLOAT", "FACE").data.foreach_set("value", [float(NPC_CELLS.index(c)) for c in b.cells])
    me.update()
    me.set_sharp_from_angle(angle=math.radians(42))
    whole = bpy.data.objects.new("SK_Whole", me)
    bpy.context.collection.objects.link(whole)
    groups = {name: whole.vertex_groups.new(name=name) for name, *_ in bone_list()}
    for i, designed in enumerate(b.weights):
        for bone, value in finish_weights(designed).items():
            groups[bone].add([i], value, "REPLACE")
    unwrap_npc(whole, b)
    body = split_part(whole, b, 0, NPC_NAME)
    mask = split_part(whole, b, 1, NPC_MASK_NAME)
    bpy.data.objects.remove(whole)
    bpy.data.meshes.remove(me)

    image = save_texture(paint_npc(*bake_maps([body, mask])), NPC_TEXTURE_PATH)
    material = make_material(image, "M_Stalker_NPC")
    rig = make_rig()
    for obj in (body, mask):
        obj.data.attributes.remove(obj.data.attributes["cell"])
        obj.data.materials.append(material)
        obj.parent = rig
        obj.modifiers.new("Armature", "ARMATURE").object = rig
    return body, mask, rig


def check_npc(body, mask, rig):
    errors = check_stalker(body, rig, triangles=None, symmetric=False)
    head = mask.vertex_groups["Head"].index
    if any([g.group for g in v.groups] != [head] for v in mask.data.vertices):
        errors.append("masque non rigide sur Head")
    for obj in (body, mask):
        if any(len(v.groups) > MAX_INFLUENCES for v in obj.data.vertices):
            errors.append(f"{obj.name} : plus de {MAX_INFLUENCES} influences")
        uv = np.empty(len(obj.data.loops) * 2)
        obj.data.uv_layers[0].data.foreach_get("uv", uv)
        if uv.min() < -1e-4 or uv.max() > 1 + 1e-4:
            errors.append(f"{obj.name} : UV hors de l'atlas")
    used = {body.vertex_groups[g.group].name for v in body.data.vertices for g in v.groups}
    if used != {name for name, *_ in bone_list()}:
        errors.append(f"os sans poids : {sorted({name for name, *_ in bone_list()} - used)}")
    print(f"GEN_STALKER: masque {tri_count(mask.data)} triangles")
    return errors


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


def check_stalker(obj, rig, triangles=(TRI_MIN, TRI_MAX), symmetric=True):
    errors = []
    me = obj.data
    tris = tri_count(me)
    if triangles and not triangles[0] <= tris <= triangles[1]:
        errors.append(f"{tris} triangles hors de {list(triangles)}")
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
    if symmetric and abs(min(arms) + max(arms)) > 1e-4:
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
    views = [(-1.35, 0, "Face", [obj]), (0.0, -90, "Profil", [obj]), (1.35, 180, "Dos", [obj])]
    height = max(v.co.z for v in obj.data.vertices)
    render_board([obj, rig], views, f"{NAME} — {tri_count(obj.data)} tris — {height:.2f} m — texture 512", PREVIEW)


def render_npc_preview(body, mask, rig):
    views = [(-1.35, 0, "Face, masque", [body, mask]), (0.0, -90, "Profil", [body, mask]), (1.35, 180, "Dos", [body])]
    height = max(v.co.z for v in body.data.vertices)
    title = (f"{NPC_NAME} — {tri_count(body.data)} tris + masque {tri_count(mask.data)} — {height:.2f} m — "
             f"texture {TEX_SIZE}")
    render_board([body, mask, rig], views, title, NPC_PREVIEW, busts=[(-0.675, 25, [body, mask]), (0.675, 25, [body])])


def cut_bust(obj, low=1.44):
    """Copie réduite à la tête, pour les portraits."""
    import bmesh
    copy = bpy.data.objects.new("SK_Bust", obj.data.copy())
    bm = bmesh.new()
    bm.from_mesh(copy.data)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < low or v.co.y > 0.20 or abs(v.co.x) > 0.135],
                     context="VERTS")
    bm.to_mesh(copy.data)
    bm.free()
    return copy


def render_board(hidden, views, title, path, busts=()):
    """Planche : vues en pied et, en option, portraits agrandis entre elles. Vue : (x, rotation, titre, maillages)."""
    scene = bpy.context.scene
    for obj in hidden:
        obj.hide_render = True

    def place(meshes, location, rot, size=1.0):
        for obj in meshes:
            view = bpy.data.objects.new("View", obj.data)  # copie sans armature, pose de repos
            bpy.context.collection.objects.link(view)
            view.location = location
            view.rotation_euler = (0, 0, math.radians(rot))
            view.scale = (size, size, size)

    for x, rot, label, meshes in views:
        place(meshes, (x, 0, 0), rot)
        add_label(label, (x, -0.6, 1.95), 0.11)
    for x, rot, meshes in busts:
        place([cut_bust(obj) for obj in meshes], (x, 0, 0.62 - 1.62 * 1.65), rot, 1.65)
    add_label(title.replace(".", ","), (0, -0.6, -0.22), 0.09)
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
    scene.render.filepath = path
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.render.render(write_still=True)


# --- Principal -----------------------------------------------------------------

def build_player_variant():
    hc.new_scene()
    obj, rig, b, stats = make_stalker()
    errors = check_stalker(obj, rig) + check_weights(obj, b, stats)
    if errors:
        raise AssertionError("gen_stalker : " + " ; ".join(errors))
    path = hc.export_fbx(os.path.join(OUT_DIR, f"{NAME}.fbx"), [obj, rig])
    print(f"GEN_STALKER: export {path}")
    render_preview(obj, rig)
    print(f"GEN_STALKER: OK planche {PREVIEW}")


def build_npc_variant():
    hc.new_scene()
    body, mask, rig = make_npc()
    errors = check_npc(body, mask, rig)
    if errors:
        raise AssertionError("gen_stalker (PNJ) : " + " ; ".join(errors))
    path = hc.export_fbx(os.path.join(OUT_DIR, f"{NPC_NAME}.fbx"), [body, mask, rig])
    print(f"GEN_STALKER: export {path}")
    render_npc_preview(body, mask, rig)
    print(f"GEN_STALKER: OK planche {NPC_PREVIEW}")


def main():
    variants = {"player": build_player_variant, "npc": build_npc_variant}
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else list(variants)
    for name in args:
        variants[name]()


if __name__ == "__main__":
    main()

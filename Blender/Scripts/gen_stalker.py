"""Personnages Stalker (S06-T06, rig S06-T07, PNJ S12-T02, civils S15-T08) : joueur, PNJ et habitués du bar, low-poly réaliste.

Pose en T, regard vers -Y (avant Blender), triangles sans plafond. Tous partagent l'armature aux noms Humanoid de
Unity (21 os), les mains (prises d'arme), les manches, les jambes et le masque à gaz ; tenue, visage et couleurs propres :
- joueur (SK_Stalker) : tête nue, cheveux courts, balafre, veste courte à capuche rabattue, gilet porte-chargeurs, treillis
  camouflé, étui de cuisse, sac d'assaut où pend le masque ; poches à chargeur du ceinturon là où MagazineSwap amène la main ;
- PNJ (SK_Stalker_NPC) : manteau long à capuche relevée, bonnet, tour de cou, gros sac et couchage ; masque optionnel en
  maillage séparé (SK_Stalker_NPC_GasMask, rigide sur Head).
- habitués (SK_Civil_*) : Barman, Receleur, Tomas et trois clients, sans équipement de Zone, distingués par couleurs et accessoires.
Poids analytiques (4 influences au plus) ; sangles et poches recopient ceux du tissu. Origine au sol entre les pieds.
Atlas 512 par personnage : dépliage métrique, cuisson Cycles (position, occlusion, arêtes), peinture par pixel, tramage Bayer.

Écrit Assets/_Project/Art/Models/Characters/{SK_Stalker,SK_Stalker_NPC,SK_Civil_*}.fbx,
      Assets/_Project/Art/Textures/{T_Stalker,T_Stalker_NPC,T_Civil_*}.png, Docs/{stalker,stalker_npc,civils}_preview.png.

    blender --background --factory-startup --python-exit-code 1 --python gen_stalker.py [-- player npc civils]
    (sans argument : tous ; `civils` : les six habitués, ou un seul : barman receleur tomas client1 client2 client3 ;
    `planche` : seulement la planche commune des habitués, depuis leurs FBX)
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
TEX_SIZE = 512
SEED = 1202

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


UNIT = (0.0, 0.0, 1.0, 1.0)  # UV provisoires, refaites au dépliage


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
        self.cell, self.part = "coat", 0
        self.manual = False  # UV métriques fournies ; sinon projection automatique
        self.cells, self.parts, self.metric = [], [], []

    def vert(self, p, w):
        self.verts.append(Vector(p))
        self.weights.append(norm_w(w))
        return len(self.verts) - 1

    def face(self, idx, uv, smooth):
        self.faces.append(list(idx))
        self.uvs.append([tuple(x) for x in uv])
        self.smooth.append(smooth)
        self.cells.append(self.cell)
        self.parts.append(self.part)
        self.metric.append(self.manual)

    def face_toward(self, idx, uv, smooth, direction):
        """Face orientée pour que sa normale aille dans le sens de `direction`."""
        if newell([self.verts[i] for i in idx]).dot(direction) < 0:
            idx, uv = list(reversed(idx)), list(reversed(uv))
        self.face(idx, uv, smooth)


def tube(b, rings, axis, cell, n, start="flat", end="flat", smooth=True, phase=0.0):
    """Tube à sections elliptiques. rings : (centre, rx, ry, poids) ; rx suit `axis` projeté.

    start/end : "flat" (bouchon plat), None (ouvert) ou un point (pôle en éventail).
    """
    rect = cap_rect = UNIT
    b.cell = cell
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
    recopie les poids du sommet du tissu sous lui : la protection plie avec
    l'articulation au lieu de rester rigide."""
    rect = UNIT
    b.cell = cell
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


# --- Parties du corps ------------------------------------------------------------

HEAD = {"Head": 1.0}
PACK = {"Chest": 0.7, "Spine": 0.3}


def hood_weight(p):
    if p.z >= 1.46:
        return blend({"Neck": 1.0}, HEAD, (p.z - 1.46) / 0.10)
    return blend({"Chest": 1.0}, {"Neck": 1.0}, (p.z - 1.36) / 0.10)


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


# --- Texture ---------------------------------------------------------------------

BAYER4 = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16.0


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


# --- Poids -----------------------------------------------------------------------

MAX_INFLUENCES = 4      # limite de Unity (Skin Weights : 4 Bones)
MIN_WEIGHT = 0.01


def finish_weights(w):
    """Garde les 4 plus fortes influences, retire les poids < 0,01, normalise."""
    top = sorted(w.items(), key=lambda kv: (-kv[1], kv[0]))[:MAX_INFLUENCES]
    top = [(k, v) for k, v in top if v >= MIN_WEIGHT] or top[:1]
    total = sum(v for _, v in top)
    return {k: v / total for k, v in top}


# --- Modelage commun et PNJ --------------------------------------------------------
#
# Même armature et mêmes mains que le joueur ; corps, visage et équipement plus détaillés, sans plafond de triangles.
# Poids analytiques (fonctions lisses de la position) ; sangles et poches recopient les poids du tissu qu'elles touchent.
# Atlas : dépliage métrique, cuisson de la position, de l'occlusion et des arêtes, puis peinture par pixel.

NPC_NAME = "SK_Stalker_NPC"
NPC_MASK_NAME = "SK_Stalker_NPC_GasMask"  # objet séparé : masque retiré en désactivant son renderer
NPC_TEXTURE_PATH = os.path.join(os.path.dirname(TEXTURE_PATH), "T_Stalker_NPC.png")
NPC_PREVIEW = os.path.join(ROOT, "Docs", "stalker_npc_preview.png")
BAKE_SAMPLES = 24
PACK_SHAPE = "CONCAVE"  # "AABB" : dépliage plus rapide, atlas moins dense (essais)
BAKE_SIZE = 1024  # multiple de TEX_SIZE, réduit ensuite
MATERIALS = ["void", "coat", "hood", "lining", "pants", "boots", "sole", "gloves", "scarf", "beanie", "skin", "eye",
             "canvas", "bedroll", "strap", "pads", "metal", "leather", "rubber", "lens", "filter", "patch", "hair", "vest",
             "shirt", "apron", "hat", "fur", "accent"]
# Densité de texture par matière (1 = moyenne du corps).
UV_SCALE = {"skin": 2.4, "eye": 4.0, "lining": 0.35, "sole": 0.6, "rubber": 1.5, "lens": 2.0, "beanie": 0.8,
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
    def __init__(self, b, first=0, last=None, faces=None):
        from mathutils.bvhtree import BVHTree
        self.b, self.faces = b, faces or b.faces[first:last]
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


class Garment:
    """Coupe d'un vêtement : table (z, centre y, demi-largeur, demi-profondeur), section superelliptique."""
    def __init__(self, table, leg=(0.88, 0.66)):
        self.table = table
        self.leg = leg  # part des cuisses dans les poids du pan, et hauteur où elle est atteinte

    def point(self, z, theta, offset=0.0):
        """theta = 0 devant (-Y), croissant vers la gauche du personnage (+X)."""
        cy, rx, ry = keyed(self.table, z)
        sn, cs, e = math.sin(theta), math.cos(theta), 2 / 2.35
        return Vector(((rx + offset) * math.copysign(abs(sn) ** e, sn),
                       cy - (ry + offset) * math.copysign(abs(cs) ** e, cs), z))

    def yaw(self, z, theta):
        d = self.point(z, theta + 0.05) - self.point(z, theta - 0.05)
        return math.atan2(d.y, d.x)


COAT = Garment([
    (0.550, 0.012, 0.236, 0.186), (0.65, 0.012, 0.222, 0.172), (0.76, 0.010, 0.208, 0.158), (0.87, 0.006, 0.194, 0.146),
    (0.945, 0.004, 0.182, 0.136), (0.985, 0.003, 0.172, 0.129), (1.03, 0.003, 0.180, 0.135), (1.12, 0.003, 0.186, 0.136),
    (1.22, 0.004, 0.194, 0.138), (1.31, 0.006, 0.200, 0.136), (1.375, 0.008, 0.196, 0.128), (1.42, 0.010, 0.168, 0.114),
    (1.455, 0.010, 0.128, 0.101), (1.49, 0.006, 0.096, 0.092),
])


def coat_weight(p, leg_share=(0.88, 0.66)):
    x, z = p[0], p[2]
    if z < 0.97:
        leg = leg_share[0] * smooth(0.97, leg_share[1], z)
        left = smooth(-0.09, 0.09, x)
        return {"Hips": 1 - leg, "LeftUpperLeg": leg * left, "RightUpperLeg": leg * (1 - left)}
    if z < 1.16:
        return blend({"Hips": 1.0}, {"Spine": 1.0}, smooth(1.0, 1.14, z))
    w = blend({"Spine": 1.0}, {"Chest": 1.0}, smooth(1.16, 1.32, z))
    w = blend(w, {"Neck": 1.0}, 0.8 * smooth(1.44, 1.51, z))
    arm = 0.45 * smooth(0.10, 0.19, abs(x)) * smooth(1.30, 1.40, z)
    return blend(w, {side_name(1 if x > 0 else -1, "Shoulder"): 1.0}, arm)


def coat(b, cut, hem, top, count, slit):
    """Veste ou manteau : nappe plissée, pan ouvert devant (`slit` : demi-angle à l'ourlet), doublure sous la ceinture."""
    def w(p):
        return coat_weight(p, cut.leg)

    n = 46
    zs = [hem + (top - hem) * i / count for i in range(count + 1)]

    def gap(z):  # pan ouvert sous la ceinture
        return slit * smooth(0.93, hem, z)

    rows = [[cut.point(z, gap(z) + (2 * math.pi - 2 * gap(z)) * j / n) for j in range(n + 1)] for z in zs]
    ids = grid(b, rows, w, "coat", closed=False)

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
    lin = grid(b, inner, w, "lining", closed=False, inside=True)
    b.cell = "coat"
    quad = [(0, 0), (1, 0), (1, 1), (0, 1)]
    for j in range(n):
        b.face_toward([ids[0][j], ids[0][j + 1], lin[0][j + 1], lin[0][j]], quad, True, Vector((0, 0, -1)))
    for i in low[:-1]:
        for j, away in ((0, 1), (n, n - 1)):
            b.face_toward([ids[i][j], ids[i + 1][j], lin[i + 1][j], lin[i][j]], quad, True,
                          b.verts[ids[i][j]] - b.verts[ids[i][away]])
    return ids


def sleeve(b, side, gear=True, bare=False):
    """Manche et main ; `gear` : coudière, serrage et gant renforcé ; `bare` : manche retroussée au coude, avant-bras nu."""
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

    end = 0.50 if bare else 0.70
    xs = [0.05 + (end - 0.05) * i / 30 for i in range(31)]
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
    if bare:
        edge = [(0.455, 0.066), (0.458, 0.074), (0.505, 0.073), (0.510, 0.066), (0.500, 0.047), (0.480, 0.045)]
        roll = grid(b, [ring(x, r) for x, r in edge], w, "coat")  # revers roulé
        displace(b, roll[1:3], lambda p: 0.003 * fold(p, (30, 12, 12), 2.6))
        arm = [(0.470, 0.046), (0.510, 0.0475), (0.550, 0.0470), (0.600, 0.0420), (0.650, 0.0350), (0.690, 0.0300), (0.727, 0.0285)]
        skin = grid(b, [ring(x, r, 14) for x, r in arm],
                    lambda p: blend(w(p), {hand: 1.0}, 0.65 * smooth(0.665, 0.715, abs(p[0]))), "gloves")
        fan(b, skin[-1], (side * 0.730, 0.005, 1.41), {hand: 1}, "gloves")
        build_hand(b, side, {hand: 1})
        return
    # Revers du poignet, refermé sur le gant.
    lip = grid(b, [ring(0.70, 0.0525), ring(0.698, 0.045), ring(0.68, 0.043)], {la: 1}, "lining")
    fan(b, lip[-1], (side * 0.675, 0.005, 1.41), {la: 1}, "lining")
    if gear:
        centers = [Vector((side * x, 0.005, 1.41)) for x in xs]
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
    build_hand(b, side, {hand: 1})
    if not gear:
        return
    for y in (-0.031, -0.010, 0.0105, 0.030):  # renforts des phalanges
        rbox(b, (side * 0.800, y * 1.02, 1.4245), (0.024, 0.016, 0.009), 0, {hand: 1}, "leather", 0.004)


# Pantalon : z, centre y, demi-largeur, demi-profondeur.
PANTS = [(0.24, 0.012, 0.047, 0.051), (0.285, 0.011, 0.060, 0.066), (0.33, 0.010, 0.066, 0.072),
         (0.40, 0.008, 0.066, 0.071), (0.50, 0.004, 0.069, 0.073), (0.60, 0.002, 0.075, 0.079),
         (0.74, 0.0, 0.085, 0.090), (0.88, 0.0, 0.092, 0.099), (0.96, 0.0, 0.088, 0.096)]

# Pantalon civil droit, tombant sur la chaussure.
PANTS_LOOSE = [(0.085, 0.014, 0.070, 0.082), (0.20, 0.012, 0.070, 0.079), (0.30, 0.010, 0.074, 0.082), (0.40, 0.008, 0.076, 0.082),
               (0.50, 0.004, 0.077, 0.082), (0.60, 0.002, 0.080, 0.084)] + PANTS[6:]


def leg(b, side, gear=True, loose=False):
    """Jambe et botte ; `gear` : genouillère ; `loose` : pantalon droit par-dessus la tige."""
    ul, ll, foot, toes = (side_name(side, k) for k in ("UpperLeg", "LowerLeg", "Foot", "Toes"))
    x = side * 0.10

    def w(p):
        if p[2] > 0.7:
            return blend({ul: 1.0}, {"Hips": 1.0}, 0.65 * smooth(0.84, 0.97, p[2]))
        return blend({ll: 1.0}, {ul: 1.0}, smooth(0.42, 0.58, p[2]))

    cut, low = (PANTS_LOOSE, 0.085) if loose else (PANTS, 0.24)
    if not gear:  # hanches rentrées sous les hauts civils, plus ajustés
        cut = cut[:-2] + [(0.88, 0.0, 0.082, 0.096), (0.96, 0.0, 0.068, 0.086)]
    zs = [low + (0.96 - low) * i / 32 for i in range(33)]
    rows = [sring((x, cy, z), rx, ry, 18, 2.1) for z in zs for cy, rx, ry in [keyed(cut, z)]]
    ids = grid(b, rows, w, "pants")

    def folds(p):
        knee = math.exp(-((p.z - 0.47) / 0.07) ** 2)
        blouse = math.exp(-((p.z - 0.34) / 0.05) ** 2)
        crease = math.sin(p.z * 2 * math.pi / 0.055 + 1.2 * math.sin(9 * p.x) + 2 * side)
        return smooth(0.24, 0.29, p.z) * (0.006 * fold(p, (9, 9, 13), 9.2 + 2 * side) + 0.003 * knee * crease
                                          + 0.0045 * blouse * crease)

    displace(b, ids, folds)
    fan(b, ids[0], (x, 0.012, low - 0.005), {ll: 1}, "pants")
    fan(b, ids[-1], (x, 0.0, 1.00), {"Hips": 1}, "pants")
    centers = [Vector((x, keyed(PANTS, z)[0], z)) for z in zs]
    if gear:
        # Genouillère : semelle souple, coque rigide et deux sangles.
        pad_shell(b, ids, centers, tuple(range(8, 16)), Vector((0, -1, 0)), 7, 0.011, "pads")
        shell = [sring((x, -0.078 - d, 0.495), r, r * 1.22, 14, 2.6, ax=(1, 0, 0), ay=(0, 0, 1))
                 for d, r in ((0.0, 0.046), (0.012, 0.044), (0.022, 0.034), (0.027, 0.018))]
        cap = grid(b, shell, {ul: 0.5, ll: 0.5}, "rubber")
        fan(b, cap[-1], (x, -0.108, 0.495), {ul: 0.5, ll: 0.5}, "rubber")
        for z in (0.440, 0.555):
            cy, rx, ry = keyed(PANTS, z)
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
    if loose:
        return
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


def skull_point(z, theta, offset=0.0, table=HEAD_TABLE):
    f, back, half = keyed(table, z)
    sn, cs, e = math.sin(theta), math.cos(theta), 2 / 2.25
    y = -(f + offset if cs > 0 else back + offset) * math.copysign(abs(cs) ** e, cs)
    return Vector(((half + offset) * math.copysign(abs(sn) ** e, sn), y, z))


def bell(x, z, cx, cz, sx, sz):
    return math.exp(-((x - cx) / sx) ** 2 - ((z - cz) / sz) ** 2)


NPC_FACE = {
    "table": HEAD_TABLE, "top": [1.697], "neck": [],
    "nose": [(1.592, 0.0, 0.013), (1.600, 0.012, 0.0135), (1.608, 0.0255, 0.0125), (1.618, 0.0245, 0.0105),
             (1.640, 0.0145, 0.0085), (1.660, 0.0075, 0.0085), (1.675, 0.004, 0.012), (1.69, 0.0, 0.014)],
    "wings": 0.007, "brow": 0.0060, "cheek": 0.0055, "hollow": 0.0055, "lips": 0.0060, "chin": (0.0060, 0.017),
}
# Joueur : mâchoire large, joues creuses, nez long et busqué, arcades marquées, menton carré.
PLAYER_FACE = {
    "table": [(1.480, 0.054, 0.056, 0.056), (1.510, 0.063, 0.060, 0.057), (1.526, 0.082, 0.062, 0.057),
              (1.540, 0.091, 0.067, 0.0605), (1.560, 0.090, 0.076, 0.0662), (1.580, 0.087, 0.085, 0.0690)]
             + [(z, f, r, h * 0.985) for z, f, r, h in HEAD_TABLE[6:]],
    "top": [1.697, 1.708, 1.720, 1.730], "neck": [1.440, 1.460],
    "nose": [(1.590, 0.0, 0.011), (1.598, 0.011, 0.0115), (1.606, 0.0245, 0.0105), (1.617, 0.0250, 0.0088),
             (1.638, 0.0190, 0.0076), (1.655, 0.0110, 0.0078), (1.675, 0.0055, 0.011), (1.69, 0.0, 0.014)],
    "wings": 0.0055, "brow": 0.0085, "cheek": 0.0070, "hollow": 0.0050, "lips": 0.0046, "chin": (0.0075, 0.023),
}


def face_relief(p, face):
    """Avancée (vers -Y) des traits du visage."""
    x, z = abs(p.x), p.z
    nose = keyed(face["nose"], z)
    d = max(0.0, nose[0]) * math.exp(-(x / nose[1]) ** 2)
    d += face["wings"] * bell(x, z, 0.0125, 1.604, 0.0060, 0.0065)  # ailes du nez
    d -= 0.0125 * bell(x, z, 0.031, 1.651, 0.0165, 0.0105)  # orbites
    d += face["brow"] * bell(x, z, 0.026, 1.6715, 0.022, 0.0070)  # arcades
    d += face["cheek"] * bell(x, z, 0.047, 1.628, 0.016, 0.012)  # pommettes
    d -= face["hollow"] * bell(x, z, 0.046, 1.588, 0.014, 0.018)  # joues creuses
    d -= 0.0030 * bell(x, z, 0.026, 1.594, 0.005, 0.014)  # sillon
    d += face["lips"] * bell(x, z, 0.0, 1.5845, 0.021, 0.0052)  # lèvres
    d += face["lips"] * bell(x, z, 0.0, 1.5725, 0.018, 0.0052)
    d -= 0.0035 * bell(x, z, 0.0, 1.5785, 0.024, 0.0025)
    d -= 0.0035 * bell(x, z, 0.0, 1.5625, 0.020, 0.0050)
    d += face["chin"][0] * bell(x, z, 0.0, 1.5450, face["chin"][1], 0.0110)  # menton
    return d


def head(b, face):
    """Visage sculpté, yeux et paupières ; le crâne s'arrête sous le bonnet ou les cheveux."""
    n = 48
    # Colonnes resserrées sur le visage, rangées resserrées entre le menton et les arcades.
    thetas = [2 * math.pi * j / n - 0.62 * math.sin(2 * math.pi * j / n) for j in range(n)]
    zs = face["neck"] + [1.48, 1.50, 1.515, 1.526] + [1.533 + 0.0052 * i for i in range(31)] + face["top"]
    rows = []
    for z in zs:
        row = [skull_point(z, t, 0.0, face["table"]) for t in thetas]
        for p, t in zip(row, thetas):
            if math.cos(t) > 0:
                p.y -= face_relief(p, face) * smooth(0.0, 0.35, math.cos(t))
        rows.append(row)
    ids = grid(b, rows, head_weight, "skin")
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


def npc_beanie(b):
    """Bonnet de laine sous la capuche."""
    bz = [1.688, 1.690, 1.700, 1.712, 1.716, 1.728, 1.742, 1.754, 1.762]
    off = [0.002, 0.009, 0.0105, 0.009, 0.0065, 0.007, 0.007, 0.008, 0.007]
    rows = [[skull_point(min(z, 1.756), t, o) + Vector((0, 0, max(0, z - 1.756) - 0.004 * math.cos(t)))
             for t in (2 * math.pi * j / 32 for j in range(32))] for z, o in zip(bz, off)]
    ids = grid(b, rows, HEAD, "beanie")
    fan(b, ids[-1], (0, 0.005, 1.767), HEAD, "beanie")


def head_weight(p):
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


def placket(b, cloth, cut, z0, z1):
    """Patte de boutonnage posée sur le devant, du col vers le bas."""
    pts = [Vector((0.008, cut.point(z, 0.0).y, z)) for z in (z0 - (z0 - z1) * i / 24 for i in range(25))]
    pts, nrm = cloth.lay(pts, 0.0005)
    ribbon(b, pts, nrm, 0.048, 0.006, cloth.weight, "coat")
    step = max(4, round(4 * 0.485 / (z0 - z1)))
    for i in range(2, 24, step):
        t = nrm[i]
        barrel(b, pts[i] + t * 0.004, t, [(0, 0.0085), (0.0045, 0.0085), (0.006, 0.006)], 10, cloth.weight(pts[i]), "metal")


def npc_details(b, cloth, cut):
    """Poches, pattes d'épaule, ceinturon."""
    for side in (1, -1):
        for z, th, size, flap in ((1.255, 0.62, (0.088, 0.020, 0.100), 0.034), (0.800, 0.86, (0.125, 0.024, 0.135), 0.046)):
            p = cloth.near(cut.point(z, side * th))[0]
            yaw = cut.yaw(z, side * th)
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
    loop = [cut.point(0.985, 2 * math.pi * k / m, 0.006) for k in range(m)]
    nrm = [Vector((p.x / 0.172 ** 2, p.y / 0.129 ** 2, 0)).normalized() for p in loop]
    ribbon(b, loop, nrm, 0.046, 0.005, hips, "leather", closed=True)
    y = cut.point(0.985, 0).y
    rbox(b, (0, y - 0.013, 0.985), (0.066, 0.008, 0.056), 0, hips, "metal", 0.004)
    rbox(b, (0, y - 0.018, 0.985), (0.040, 0.006, 0.030), 0, hips, "leather", 0.002)

    def on_belt(theta, depth, z):
        yaw = cut.yaw(0.985, theta)
        out = Vector((math.sin(yaw), -math.cos(yaw), 0))
        p = cut.point(0.985, theta, 0.010) + out * (depth / 2)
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


def gas_mask(b, part=1, straps=True):
    """Masque à gaz : pièce faciale moulée, oculaires cerclés, soupape, cartouche latérale, brides."""
    b.part = part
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
    for z0, z1 in ((1.700, 1.722), (1.655, 1.672), (1.572, 1.585)) if straps else ():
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
    b = Builder()
    coat(b, COAT, hem=0.55, top=1.49, count=38, slit=0.20)
    for side in (1, -1):
        sleeve(b, side)
    cloth = Surface(b)
    for side in (1, -1):
        leg(b, side)
    head(b, NPC_FACE)
    npc_beanie(b)
    npc_scarf(b)
    npc_hood(b)
    placket(b, cloth, COAT, 1.430, 0.945)
    npc_details(b, cloth, COAT)
    npc_pack(b, cloth)
    gas_mask(b)
    return b


# --- Joueur ---------------------------------------------------------------------------
#
# Tête nue, veste courte à capuche rabattue, gilet porte-chargeurs, treillis camouflé, sac d'assaut, masque accroché au sac.

JACKET = Garment([
    (0.785, 0.006, 0.216, 0.164), (0.86, 0.006, 0.209, 0.156), (0.93, 0.004, 0.196, 0.144), (0.985, 0.003, 0.176, 0.131),
    (1.03, 0.003, 0.174, 0.130), (1.12, 0.003, 0.179, 0.130), (1.22, 0.004, 0.188, 0.131), (1.31, 0.006, 0.195, 0.129),
    (1.375, 0.008, 0.191, 0.122), (1.42, 0.010, 0.162, 0.110), (1.455, 0.010, 0.122, 0.097), (1.475, 0.008, 0.102, 0.089),
], leg=(0.95, 0.82))


def player_hair(b, table=PLAYER_FACE["table"]):
    """Cheveux courts : dégradé sur les tempes et la nuque, plus longs et en mèches dessus ; oreilles."""
    n = 44

    def line(t):  # implantation : front, tempes, contour de l'oreille, nuque
        a = abs(math.atan2(math.sin(t), math.cos(t)))
        return keyed([(0.0, 1.7120), (0.45, 1.7120), (0.80, 1.7060), (1.05, 1.6700), (1.28, 1.6350), (1.45, 1.6660),
                      (1.75, 1.6680), (2.05, 1.6320), (2.40, 1.5930), (math.pi, 1.5850)], a)[0] + (
            0.0035 * math.sin(9 * t + 0.7) * smooth(0.9, 0.6, a))

    rows = []
    for i in range(15):
        s = i / 14
        row = []
        for j in range(n):
            t = 2 * math.pi * j / n
            z = line(t) + (1.755 - line(t)) * s ** 0.9
            row.append(skull_point(z, t, 0.0012 + 0.0038 * smooth(0, 0.25, s) + 0.0085 * smooth(1.690, 1.735, z),
                                   table) + Vector((0, 0, 0.017 * smooth(1.705, 1.755, z))))
        rows.append(row)
    ids = grid(b, rows, HEAD, "hair")
    displace(b, ids, lambda p: (0.0015 + 0.0060 * smooth(1.695, 1.735, p.z)) * fold(p, (55, 16, 30), 4.1))
    fan(b, ids[-1], (0, 0.006, 1.778), HEAD, "hair")
    ears(b)


def ears(b):
    for side in (1, -1):
        out = Vector((side * 0.90, 0.42, 0.04)).normalized()
        up = Vector((side * 0.05, 0.16, 1.0)).normalized()
        across = up.cross(out).normalized()
        c = Vector((side * 0.0705, 0.014, 1.634))
        prof = [(0.000, 0.62, 0), (0.007, 0.80, 0), (0.0135, 1.0, 0), (0.0165, 0.98, 0), (0.0160, 0.86, 0), (0.0115, 0.70, 0.001),
                (0.0085, 0.40, 0.002)]
        rows = []
        for d, s, dy in prof:
            ring = sring(c + out * d + Vector((0, dy, 0)), 0.0175 * s, 0.0315 * s, 16, 2.0, 0.0, across, up)
            for p in ring:  # lobe plus étroit
                k = smooth(0.0, -0.030, (p - c).dot(up))
                p -= across * (p - c).dot(across) * 0.45 * k
            rows.append(ring)
        ear = grid(b, rows, HEAD, "skin")
        fan(b, ear[-1], c + out * 0.0075, HEAD, "skin")


def player_collar(b):
    """Col montant ouvert, encolure du tee-shirt et capuche rabattue sur la nuque."""
    n = 32

    def w(p):
        return blend({"Chest": 1.0}, {"Neck": 1.0}, 0.85 * smooth(1.44, 1.51, p[2]))

    def ring(z, rx, ry, gap=0.42):
        row = []
        for j in range(n + 1):
            t = gap + (2 * math.pi - 2 * gap) * j / n
            low = 0.5 + 0.5 * math.cos(t)
            row.append(Vector((rx * math.sin(t), 0.008 - ry * math.cos(t), z - 0.030 * low * smooth(1.468, 1.53, z))))
        return row

    outer = grid(b, [ring(1.462, 0.108, 0.094), ring(1.478, 0.098, 0.088), ring(1.498, 0.091, 0.085), ring(1.518, 0.089, 0.085),
                     ring(1.536, 0.092, 0.088), ring(1.540, 0.089, 0.085), ring(1.534, 0.084, 0.080), ring(1.505, 0.081, 0.077),
                     ring(1.465, 0.086, 0.078)], w, "coat", closed=False)
    displace(b, outer[:5], lambda p: 0.0025 * fold(p, (14, 14, 20), 6.6), closed=False)
    shirt = [[Vector((rx * math.sin(t), 0.006 - ry * math.cos(t), z)) for t in (2 * math.pi * j / 24 for j in range(24))]
             for z, rx, ry in ((1.448, 0.104, 0.094), (1.462, 0.075, 0.074), (1.472, 0.061, 0.063), (1.480, 0.058, 0.060),
                               (1.474, 0.052, 0.053))]
    grid(b, shirt, w, "beanie")

    # Capuche rabattue : bourrelet en croissant autour de la nuque, creusé d'une ouverture.
    def crescent(scale, cell, lift, inset):
        rows = []
        for i in range(27):
            a = math.radians(-128 + 256 * i / 26)  # 0 = nuque
            back = max(0.0, math.cos(a)) ** 0.8
            end = smooth(128, 100, abs(math.degrees(a)))
            c = Vector((0.112 * math.sin(a), 0.012 + 0.108 * math.cos(a) + 0.026 * back, 1.474 + 0.018 * back + lift))
            out = Vector((math.sin(a), math.cos(a), -0.25)).normalized()
            up = Vector((0, 0, 1))
            wide, high = (0.014 + 0.036 * back) * scale * (0.35 + 0.65 * end), (0.014 + 0.024 * back) * scale * (0.35 + 0.65 * end)
            rows.append(sring(c - out * inset, wide, high, 16, 2.2, 0.0, out, up))
        ids = grid(b, rows, lambda p: blend({"Chest": 1.0}, {"Neck": 1.0}, 0.55 * smooth(1.45, 1.52, p[2])), cell)
        fan(b, ids[0], sum(rows[0], Vector()) / 16, w, cell)
        fan(b, ids[-1], sum(rows[-1], Vector()) / 16, w, cell)
        return ids

    displace(b, crescent(1.0, "hood", 0.0, 0.0), lambda p: 0.0085 * fold(p, (13, 13, 20), 2.9))
    displace(b, crescent(0.72, "hood", 0.022, 0.012), lambda p: 0.0060 * fold(p, (18, 18, 22), 7.3))
    for side in (1, -1):  # cordons
        pts = spline([(side * 0.052, -0.083, 1.470), (side * 0.054, -0.106, 1.44), (side * 0.050, -0.125, 1.395)], 7)
        tube(b, [(p, 0.0030, 0.0030, {"Chest": 1}) for p in pts], (1, 0, 0), "strap", 5)
        barrel(b, pts[-1], (0, 0, -1), [(0, 0.0045), (0.012, 0.0052), (0.016, 0.003)], 6, {"Chest": 1}, "metal")


def player_vest(b, cloth):
    """Gilet : plastron matelassé, ceinture latérale, sangles MOLLE, trois porte-chargeurs, radio, couteau."""
    cut = JACKET
    nz, nt = 14, 22

    def panel(p_row, p_col):
        z = 1.060 + 0.300 * p_row
        half = 0.95 - 0.38 * smooth(1.24, 1.34, z)  # échancrure des bras
        rim = min(p_row, 1 - p_row, 0.6 * p_col, 0.6 * (1 - p_col))
        return cut.point(z, half * (2 * p_col - 1), 0.003 + 0.017 * smooth(-0.01, 0.055, rim))

    steps = [0.0, 0.012, 0.045] + [0.045 + 0.91 * k / (nz - 5) for k in range(1, nz - 5)] + [0.955, 0.988, 1.0]
    cols = [0.0, 0.012, 0.045] + [0.045 + 0.91 * k / (nt - 5) for k in range(1, nt - 5)] + [0.955, 0.988, 1.0]
    first = len(b.faces)
    grid(b, [[panel(r, c) for c in cols] for r in steps], cloth.weight, "vest", closed=False)
    m = 40
    belt = [[cut.point(z, 2 * math.pi * k / m, o) for k in range(m)] for z, o in
            ((1.070, 0.002), (1.073, 0.011), (1.115, 0.012), (1.158, 0.011), (1.161, 0.002))]
    grid(b, belt, cloth.weight, "vest")
    front = Surface(b, first, len(b.faces))
    for z in (1.085, 1.215, 1.250):
        pts, nrm = front.lay([cut.point(z, 0.66 * (2 * k / 14 - 1), 0.03) for k in range(15)], 0.0005)
        ribbon(b, pts, nrm, 0.022, 0.0025, cloth.weight, "strap")
    for theta in (-0.50, 0.0, 0.50):  # chargeurs dépassant des poches
        yaw = cut.yaw(1.13, theta)
        out = Vector((math.sin(yaw), -math.cos(yaw), 0))
        p = cut.point(1.130, theta, 0.031)
        w = cloth.weight(p)
        rbox(b, p, (0.076, 0.026, 0.120), yaw, w, "vest", 0.008)
        rbox(b, p + Vector((0, 0, 0.068)), (0.056, 0.018, 0.036), yaw, w, "metal", 0.004)
        rbox(b, p + out * 0.0135 + Vector((0, 0, 0.034)), (0.020, 0.005, 0.086), yaw, w, "strap", 0.002)
        rbox(b, p + out * 0.0160 + Vector((0, 0, 0.006)), (0.026, 0.006, 0.016), yaw, w, "rubber", 0.002)
    # Poche administrative, bandeau et tube lumineux.
    p = cut.point(1.312, -0.16, 0.026)
    w, yaw = cloth.weight(p), cut.yaw(1.312, -0.16)
    rbox(b, p, (0.092, 0.018, 0.058), yaw, w, "vest", 0.006)
    rbox(b, p + Vector((0.002, -0.004, 0.018)), (0.096, 0.020, 0.024), yaw, w, "vest", 0.005)
    p = cut.point(1.312, 0.27, 0.027)
    w, yaw = cloth.weight(p), cut.yaw(1.312, 0.27)
    rbox(b, p, (0.050, 0.024, 0.084), yaw, w, "rubber", 0.005)  # détecteur de poche
    out = Vector((math.sin(yaw), -math.cos(yaw), 0))
    rbox(b, p + out * 0.012 + Vector((0, 0, 0.016)), (0.036, 0.004, 0.026), yaw, w, "lens", 0.0015)
    for k in (-1, 0, 1):
        barrel(b, p + out * 0.011 + Vector((0.012 * k, 0, -0.020)), out, [(0, 0.0045), (0.004, 0.004)], 8, w, "metal")


def player_belt(b):
    """Ceinturon : deux poches à chargeur sous la main gauche (MagazineSwap), sacoche à boulons, conteneur, trousse."""
    cut, hips = JACKET, {"Hips": 0.9, "Spine": 0.1}
    m = 40
    loop = [cut.point(0.985, 2 * math.pi * k / m, 0.005) for k in range(m)]
    nrm = [Vector((p.x / 0.176 ** 2, p.y / 0.131 ** 2, 0)).normalized() for p in loop]
    ribbon(b, loop, nrm, 0.050, 0.006, hips, "strap", closed=True)
    y = cut.point(0.985, 0).y
    rbox(b, (0, y - 0.013, 0.985), (0.074, 0.009, 0.050), 0, hips, "rubber", 0.004)
    rbox(b, (0, y - 0.018, 0.985), (0.034, 0.006, 0.030), 0, hips, "metal", 0.002)

    def on_belt(theta, depth, z):
        yaw = cut.yaw(0.985, theta)
        out = Vector((math.sin(yaw), -math.cos(yaw), 0))
        p = cut.point(0.985, theta, 0.011) + out * (depth / 2)
        return Vector((p.x, p.y, z)), yaw, out

    for theta in (0.62, 1.12):
        p, yaw, out = on_belt(theta, 0.034, 0.945)
        rbox(b, p, (0.070, 0.034, 0.120), yaw, hips, "vest", 0.007)
        rbox(b, p + Vector((0, 0, 0.061)), (0.056, 0.022, 0.004), yaw, hips, "lining", 0.001)  # ouverture
        for z in (-0.020, 0.024):
            rbox(b, p + out * 0.017 + Vector((0, 0, z)), (0.072, 0.004, 0.016), yaw, hips, "strap", 0.0015)
    # Sacoche à boulons, à cordon.
    p, yaw, out = on_belt(-0.72, 0.056, 0.935)
    along = Vector((math.cos(yaw), math.sin(yaw), 0))
    rows = [sring(p + Vector((0, 0, z)), rx, ry, 18, 2.4, ax=along, ay=out) for z, rx, ry in
            ((-0.075, 0.030, 0.016), (-0.066, 0.046, 0.026), (-0.030, 0.053, 0.031), (0.015, 0.049, 0.029),
             (0.036, 0.034, 0.020), (0.044, 0.032, 0.019), (0.060, 0.044, 0.026))]
    ids = grid(b, rows, hips, "canvas")
    displace(b, ids, lambda q: 0.0045 * fold(q, (26, 26, 12), 1.9))
    fan(b, ids[0], p - Vector((0, 0, 0.077)), hips, "canvas")
    fan(b, ids[-1], p + Vector((0, 0, 0.040)), hips, "lining")
    ring = sring(p + Vector((0, 0, 0.040)), 0.035, 0.022, 18, 2.4, ax=along, ay=out)
    ribbon(b, ring, [(q - p - Vector((0, 0, 0.040))).normalized() for q in ring], 0.007, 0.003, hips, "strap", closed=True)
    # Conteneur à artefact (gauche arrière), trousse de soins (droite arrière).
    p, yaw, out = on_belt(1.95, 0.066, 0.940)
    barrel(b, p - Vector((0, 0, 0.066)), (0, 0, 1),
           [(0, 0.026), (0.005, 0.033), (0.020, 0.033), (0.023, 0.029), (0.098, 0.029), (0.101, 0.033), (0.122, 0.033),
            (0.128, 0.026), (0.130, 0.012), (0.139, 0.012)], 16, hips, "metal")
    p, yaw, out = on_belt(-1.95, 0.052, 0.945)
    rbox(b, p, (0.110, 0.052, 0.105), yaw, hips, "vest", 0.010)
    rbox(b, p + out * 0.003 + Vector((0, 0, 0.032)), (0.115, 0.056, 0.046), yaw, hips, "vest", 0.008)


def player_thighs(b, legs):
    """Étui de cuisse à droite, poches cargo."""
    w = {"RightUpperLeg": 1.0}
    c = Vector((-0.204, 0.004, 0.665))
    rbox(b, c, (0.078, 0.030, 0.165), -math.pi / 2, w, "rubber", 0.010)
    rbox(b, c + Vector((0, 0, 0.083)), (0.060, 0.020, 0.004), -math.pi / 2, w, "lining", 0.001)
    rbox(b, c + Vector((-0.016, -0.004, 0.045)), (0.030, 0.006, 0.085), -math.pi / 2, w, "strap", 0.002)
    for z in (0.625, 0.700):
        cy, rx, ry = keyed(PANTS, z)
        o = Vector((-0.10, cy, z))
        pts = sring(o, rx + 0.006, ry + 0.006, 20, 2.1)
        ribbon(b, pts, [(p - o).normalized() for p in pts], 0.024, 0.004, legs.weight, "strap", closed=True)
    c = Vector((0.186, 0.012, 0.655))
    rbox(b, c, (0.120, 0.026, 0.145), math.pi / 2, legs.weight, "pants", 0.009)
    rbox(b, c + Vector((0.002, 0, 0.056)), (0.126, 0.030, 0.044), math.pi / 2, legs.weight, "pants", 0.007)
    for y in (-0.034, 0.034):
        barrel(b, c + Vector((0.016, y, 0.046)), (1, 0, 0), [(0, 0.0065), (0.003, 0.0065), (0.0045, 0.004)], 8,
               {"LeftUpperLeg": 1}, "metal")


def player_pack(b, cloth):
    """Sac d'assaut : corps compact, deux poches, rangées MOLLE, sangles de compression, gourde, bâche, masque accroché."""
    prof = [(1.005, 0.116, 0.062), (1.015, 0.138, 0.078), (1.05, 0.150, 0.087), (1.16, 0.154, 0.091), (1.30, 0.150, 0.089),
            (1.385, 0.138, 0.080), (1.425, 0.116, 0.064), (1.442, 0.080, 0.042)]
    cy, n = 0.232, 36
    zs = [1.005, 1.015] + [1.03 + 0.412 * i / 18 for i in range(19)]
    first = len(b.faces)
    ids = grid(b, [sring((0, cy - (0.091 - ry) * 0.6, z), rx, ry, n, 3.6) for z in zs for rx, ry in [keyed(prof, z)]],
               PACK, "canvas")
    displace(b, ids, lambda p: smooth(1.01, 1.05, p.z) * (0.0055 if p.y > 0.2 else 0.002) * fold(p, (8, 8, 11), 3.3))
    fan(b, ids[0], (0, cy, 1.003), PACK, "canvas")
    fan(b, ids[-1], (0, cy - 0.028, 1.446), PACK, "canvas")
    # Poche avant étagée, à coins ronds.
    low = [sring((0, cy + 0.066, z), rx, ry, 28, 3.4) for z, rx, ry in
           ((1.030, 0.098, 0.040), (1.040, 0.112, 0.058), (1.120, 0.116, 0.066), (1.225, 0.112, 0.060), (1.250, 0.096, 0.044),
            (1.256, 0.060, 0.026))]
    pocket = grid(b, low, PACK, "canvas")
    displace(b, pocket, lambda p: 0.003 * fold(p, (10, 10, 12), 9.9) if p.y > cy + 0.06 else 0.0)
    fan(b, pocket[0], (0, cy + 0.066, 1.028), PACK, "canvas")
    fan(b, pocket[-1], (0, cy + 0.066, 1.258), PACK, "canvas")
    shell = Surface(b, first, len(b.faces))
    for z, half in ((1.300, 0.112), (1.340, 0.108), (1.380, 0.098)):
        pts, nrm = shell.lay([Vector((half * (2 * k / 12 - 1), 0.36, z)) for k in range(13)], 0.0005)
        ribbon(b, pts, nrm, 0.022, 0.0025, PACK, "strap")
    zipper, nrm = shell.lay([Vector((0.116 * math.sin(a), 0.40, 1.225 - 0.012 * abs(math.sin(a)) ** 4)) for a in
                             (math.pi * (k / 20 - 0.5) for k in range(21))], 0.0002)
    ribbon(b, zipper, nrm, 0.010, 0.0025, PACK, "rubber")
    rbox(b, zipper[5] + nrm[5] * 0.005 - Vector((0, 0, 0.012)), (0.008, 0.004, 0.026), math.pi, PACK, "metal", 0.0015)
    for side in (1, -1):
        rbox(b, (side * 0.166, cy, 1.110), (0.120, 0.048, 0.150), side * math.pi / 2, PACK, "canvas", 0.014)
        for z in (1.215, 1.350):  # compression
            pts, nrm = shell.lay([Vector((side * 0.20 * math.cos(a), cy + 0.13 * math.sin(a), z)) for a in
                                  (math.radians(-55 + 110 * k / 14) for k in range(15))], 0.0025)
            ribbon(b, pts, nrm, 0.020, 0.003, PACK, "strap")
            yaw = math.atan2(nrm[9].x, -nrm[9].y)
            rbox(b, pts[9] + nrm[9] * 0.005, (0.030, 0.008, 0.028), yaw, PACK, "rubber", 0.003)
        route = spline([(side * 0.080, 0.150, 1.385), (side * 0.092, 0.110, 1.445), (side * 0.102, 0.03, 1.50),
                        (side * 0.106, -0.06, 1.485), (side * 0.108, -0.15, 1.40), (side * 0.116, -0.17, 1.30),
                        (side * 0.150, -0.15, 1.20), (side * 0.200, -0.05, 1.125), (side * 0.200, 0.06, 1.09),
                        (side * 0.150, 0.135, 1.06)], 46)
        pts, nrm = cloth.lay(route, 0.003)
        ribbon(b, pts[:25], nrm[:25], 0.054, 0.011, cloth.weight, "vest")
        ribbon(b, pts[22:], nrm[22:], 0.024, 0.005, cloth.weight, "strap")
        yaw = math.atan2(nrm[24].x, -nrm[24].y)
        rbox(b, pts[24] + nrm[24] * 0.010, (0.038, 0.008, 0.028), yaw, cloth.weight(pts[24]), "rubber", 0.003)
    # Poignée, gourde à droite, bâche roulée dessous.
    pts = spline([(-0.040, 0.176, 1.432), (-0.030, 0.176, 1.458), (0.0, 0.176, 1.466), (0.030, 0.176, 1.458),
                  (0.040, 0.176, 1.432)], 12)
    ribbon(b, pts, [Vector((p.x * 8, 0, 0.6)).normalized() for p in pts], 0.022, 0.005, PACK, "strap")
    barrel(b, (-0.172, cy, 1.150), (0, 0, 1), [(0, 0.030), (0.004, 0.034), (0.085, 0.034), (0.105, 0.028), (0.116, 0.017),
                                             (0.118, 0.020), (0.134, 0.020), (0.137, 0.016)], 16, PACK, "metal", "rubber")
    r = 0.050
    roll = barrel(b, (-0.165, 0.226, 0.952), (1, 0, 0), [(0.0, 0.016), (0.005, 0.028), (0.0, 0.030), (0.008, r - 0.004)]
                  + [(0.018 + 0.294 * k / 7, r) for k in range(8)] + [(0.322, r - 0.004), (0.330, 0.030), (0.325, 0.028),
                                                                     (0.330, 0.016)], 18, PACK, "bedroll")
    displace(b, roll[4:12], lambda p: 0.0035 * fold(p, (20, 7, 7), 5.2))
    for x in (-0.095, 0.095):
        o = Vector((x, 0.226, 0.952))
        ring = [o + Vector((0, (r + 0.003) * math.sin(a), (r + 0.003) * math.cos(a))) for a in
                (2 * math.pi * k / 18 for k in range(18))]
        ribbon(b, ring, [(p - o).normalized() for p in ring], 0.020, 0.004, PACK, "strap", closed=True)
    # Masque à gaz accroché à la poche avant, tourné vers l'arrière.
    from mathutils import Matrix
    start = len(b.verts)
    gas_mask(b, part=0, straps=False)
    move = (Matrix.Translation((0.0, cy + 0.106, 1.150)) @ Matrix.Rotation(math.radians(9), 4, "Y")
            @ Matrix.Rotation(math.radians(-10), 4, "X") @ Matrix.Rotation(math.pi, 4, "Z") @ Matrix.Scale(0.92, 4)
            @ Matrix.Translation((0.0, 0.0, -1.618)))
    for k in range(start, len(b.verts)):
        b.verts[k] = move @ b.verts[k]
        b.weights[k] = dict(PACK)
    for side in (1, -1):  # sangles de fixation
        pts = spline([(side * 0.030, 0.300, 1.300), (side * 0.036, 0.345, 1.275), (side * 0.042, 0.372, 1.243)], 7)
        ribbon(b, pts, [Vector((0, 0.8, 0.6))] * 7, 0.014, 0.003, PACK, "strap")
    barrel(b, (0.0, 0.318, 1.292), (0, 1, 0), [(0, 0.012), (0.006, 0.012), (0.008, 0.008)], 10, PACK, "metal")


def build_player():
    b = Builder()
    coat(b, JACKET, hem=0.785, top=1.475, count=30, slit=0.07)
    for side in (1, -1):
        sleeve(b, side)
    jacket = Surface(b, 0, len(b.faces))
    first = len(b.faces)
    for side in (1, -1):
        leg(b, side)
    legs = Surface(b, first, len(b.faces))
    head(b, PLAYER_FACE)
    player_hair(b)
    player_collar(b)
    player_vest(b, jacket)
    placket(b, jacket, JACKET, 1.440, 1.372)
    player_belt(b)
    player_thighs(b, legs)
    # Les bretelles passent sur la veste et le gilet.
    faces = [f for f, c in zip(b.faces, b.cells) if c in ("coat", "vest")]
    player_pack(b, Surface(b, faces=faces))
    return b


# --- Habitués du bar (civils) ----------------------------------------------------------
#
# Même armature, mêmes mains, jambes et visages ; sans équipement de Zone. Chacun a une couleur dominante et une silhouette
# (coiffure ou couvre-chef, coupe, accessoire) pour être reconnu de loin dans la salle sombre.

SHOULDERS = [(1.375, 0.008, 0.196, 0.128), (1.42, 0.010, 0.168, 0.114), (1.455, 0.010, 0.128, 0.101), (1.49, 0.006, 0.096, 0.092)]
SHIRT = Garment([(0.830, 0.004, 0.212, 0.158), (0.93, 0.004, 0.200, 0.146), (1.03, 0.003, 0.186, 0.137), (1.12, 0.003, 0.186, 0.135),
                 (1.22, 0.004, 0.194, 0.138), (1.31, 0.006, 0.200, 0.136)] + SHOULDERS, leg=(0.90, 0.78))
BELLY = Garment([(0.830, -0.004, 0.224, 0.176), (0.90, -0.012, 0.226, 0.184), (0.99, -0.024, 0.228, 0.194), (1.08, -0.028, 0.228, 0.196),
                 (1.17, -0.020, 0.220, 0.180), (1.26, -0.006, 0.210, 0.154), (1.32, 0.004, 0.203, 0.138)] + SHOULDERS, leg=(0.90, 0.78))
PADDED = Garment([(0.760, 0.004, 0.226, 0.172), (0.86, 0.004, 0.222, 0.166), (0.985, 0.003, 0.208, 0.156), (1.12, 0.003, 0.210, 0.156),
                  (1.22, 0.004, 0.212, 0.154), (1.31, 0.006, 0.210, 0.146)] + SHOULDERS, leg=(0.95, 0.80))
SLIM = Garment([(0.850, 0.002, 0.194, 0.136), (0.93, 0.003, 0.188, 0.136), (1.03, 0.003, 0.180, 0.133), (1.12, 0.003, 0.184, 0.134),
                (1.22, 0.004, 0.194, 0.138), (1.31, 0.006, 0.200, 0.136)] + SHOULDERS, leg=(0.90, 0.78))
FITTED = Garment([(0.500, 0.012, 0.250, 0.205), (0.65, 0.012, 0.226, 0.180), (0.80, 0.008, 0.208, 0.158), (0.92, 0.004, 0.190, 0.142),
                  (1.04, 0.003, 0.160, 0.122), (1.14, 0.003, 0.168, 0.126), (1.23, 0.002, 0.186, 0.142), (1.31, 0.005, 0.192, 0.135)]
                 + SHOULDERS, leg=(0.88, 0.66))

BARE_NECK = {"neck": [1.440, 1.460], "top": [1.697, 1.708, 1.720, 1.730]}
BALD_FACE = PLAYER_FACE | {"top": [1.697, 1.708, 1.720, 1.732, 1.742, 1.750, 1.756], "cheek": 0.0085, "hollow": 0.0005}
GAUNT_FACE = NPC_FACE | BARE_NECK | {"hollow": 0.0085, "cheek": 0.0075, "chin": (0.0085, 0.013)}
YOUNG_FACE = NPC_FACE | BARE_NECK | {"brow": 0.0040, "hollow": 0.0020, "cheek": 0.0045}
OLD_FACE = PLAYER_FACE | {"top": NPC_FACE["top"], "hollow": 0.0075, "wings": 0.0085}
WOMAN_FACE = NPC_FACE | {
    "table": [(z, f, r, h * (1 - 0.09 * smooth(1.60, 1.545, z))) for z, f, r, h in HEAD_TABLE], "top": BARE_NECK["top"],
    "nose": [(z, d * 0.80, w * 0.88) for z, d, w in NPC_FACE["nose"]],
    "wings": 0.0045, "brow": 0.0020, "cheek": 0.0050, "hollow": 0.0010, "lips": 0.0078, "chin": (0.0040, 0.012),
}


def slab(b, point, zs, half, thick, cell, w, back=False, cols=26):
    """Pièce de tissu épaisse posée sur le corps : point(z, theta, décalage), demi-angle half(z), devant ou dos."""
    turn = math.pi if back else 0.0
    rows = []
    for z in zs:
        ts = [turn + half(z) * (2 * k / cols - 1) for k in range(cols + 1)]
        rows.append([point(z, t, thick) for t in ts] + [point(z, t, 0.0) for t in reversed(ts)])
    ids = grid(b, rows, w, cell)
    m = len(rows[0])
    for row, other in ((ids[0], ids[1]), (ids[-1], ids[-2])):
        for k in range(cols):
            idx = [row[k], row[k + 1], row[m - 2 - k], row[m - 1 - k]]
            b.face_toward(idx, [(0, 0), (1, 0), (1, 1), (0, 1)], True, b.verts[row[0]] - b.verts[other[0]])
    return ids


def spread(z0, z1, count):
    return [z0 + (z1 - z0) * i / count for i in range(count + 1)]


def girdle(b, cut, z, off, width, thick, w, cell):
    """Bande horizontale autour du vêtement : ceinture, cordon ou bande réfléchissante ; `off` : décalage, ou fonction de theta."""
    cy, rx, ry = keyed(cut.table, z)
    pts = [cut.point(z, t, off(t) if callable(off) else off) for t in (2 * math.pi * k / 44 for k in range(44))]
    ribbon(b, pts, [Vector((p.x / rx ** 2, (p.y - cy) / ry ** 2, 0)).normalized() for p in pts], width, thick, w, cell, closed=True)


def pocket(b, cloth, cut, z, theta, size, cell="coat"):
    p = cloth.near(cut.point(z, theta))[0]
    yaw = cut.yaw(z, theta)
    out = Vector((math.sin(yaw), -math.cos(yaw), 0))
    rbox(b, p, size, yaw, cloth.weight, cell, 0.007)
    rbox(b, p + out * 0.003 + Vector((0, 0, size[2] * 0.36)), (size[0] + 0.007, size[1] + 0.006, size[2] * 0.32), yaw, cloth.weight,
         cell, 0.005)


def collar_weight(p):
    return blend({"Chest": 1.0}, {"Neck": 1.0}, 0.85 * smooth(1.44, 1.51, p[2]))


def civil_collar(b, cell, under, gap=0.42, rise=0.035, folded=True):
    """Encolure du tee-shirt (`under`) et col de chemise rabattu ou col droit, ouvert de `gap` devant."""
    n = 32
    shirt = [[Vector((rx * math.sin(t), 0.006 - ry * math.cos(t), z)) for t in (2 * math.pi * j / 24 for j in range(24))]
             for z, rx, ry in ((1.440, 0.136, 0.100), (1.462, 0.082, 0.080), (1.472, 0.063, 0.065), (1.480, 0.058, 0.060),
                               (1.474, 0.052, 0.053))]
    grid(b, shirt, collar_weight, under)
    top = 1.490 + rise
    prof = [(1.462, 0.126, 0.110), (1.484, 0.108, 0.101), (top, 0.087, 0.083), (top + 0.004, 0.083, 0.079), (top - 0.004, 0.079, 0.075),
            (1.462, 0.086, 0.078)]
    if not folded:
        prof[1] = (1.484, 0.103, 0.098)
        prof[2] = (top, 0.094, 0.090)
    rows = []
    for z, rx, ry in prof:
        ts = [gap + (2 * math.pi - 2 * gap) * j / n for j in range(n + 1)]
        rows.append([Vector((rx * math.sin(t), 0.008 - ry * math.cos(t),
                             z - 0.030 * (0.5 + 0.5 * math.cos(t)) * smooth(1.480, 1.53, z))) for t in ts])
    grid(b, rows, collar_weight, cell, closed=False)


def hat(b, prof, cell, peak=0.0, lift=0.0, pole=None):
    """Couvre-chef de révolution : profil (z, débord, part de bord) ; `peak` allonge l'avant du bord, `lift` relève ses côtés."""
    rows = []
    for z, o, brim in prof:
        row = []
        for t in (2 * math.pi * j / 40 for j in range(40)):
            front = max(0.0, math.cos(t))
            row.append(Vector(((0.0765 + o) * math.sin(t), 0.007 - (0.092 + o + peak * brim * front ** 2) * math.cos(t),
                               z + brim * lift * (math.sin(t) ** 2 - 0.45 * front))))
        rows.append(row)
    ids = grid(b, rows, HEAD, cell)
    fan(b, ids[-1], pole or (0, 0.007, prof[-1][0] + 0.004), HEAD, cell)
    return ids


def face_front(b, first):
    """Point du visage déjà construit à (x, z), avancé de `off` vers l'avant."""
    skin = Surface(b, faces=[f for f, c in zip(b.faces[first:], b.cells[first:]) if c == "skin"])

    def at(x, z, off=0.0):
        p = skin.tree.ray_cast(Vector((x, -0.4, z)), Vector((0, 1, 0)))[0]
        return p + Vector((0, -off, 0))
    return at


def moustache(b, at, droop, size, cell="hair"):
    for side in (1, -1):
        pts = spline([at(side * x, z, 0.003) for x, z in ((0.001, 1.5945), (0.014, 1.5935), (0.028, 1.5880), (0.040, 1.5880 - droop))], 9)
        tube(b, [(p, size * r, size * r * 0.8, HEAD) for p, r in zip(pts, (0.8, 1.0, 1.05, 1.05, 1.0, 0.9, 0.75, 0.55, 0.3))],
             (0, 0, 1), cell, 8)


def glasses(b, at, radius):
    """Lunettes rondes : verres teintés, cercles, pont et branches."""
    y = min(at(x, 1.652).y for x in (0.018, 0.032, 0.046)) - 0.008
    for side in (1, -1):
        c = Vector((side * 0.0325, y, 1.652))
        barrel(b, c, (side * 0.14, -1, 0), [(0, radius), (0.003, radius), (0.0045, radius * 0.7)], 18, HEAD, "lens")
        ring = sring(c + Vector((0, -0.001, 0)), radius + 0.001, radius + 0.001, 18, ax=(1, 0, 0), ay=(0, 0, 1))
        ribbon(b, ring, [(p - c).normalized() for p in ring], 0.004, 0.0028, HEAD, "accent", closed=True)
        arm = [c + Vector((side * radius, 0, 0.004)), Vector((side * 0.077, -0.050, 1.656)), Vector((side * 0.083, 0.005, 1.655))]
        tube(b, [(p, 0.0018, 0.0018, HEAD) for p in arm], (0, 0, 1), "accent", 5)
    tube(b, [((x, y - 0.004, 1.656), 0.0018, 0.0018, HEAD) for x in (-0.013, 0.0, 0.013)], (0, 0, 1), "accent", 5)


def satchel(b, cloth, cut, cell="leather"):
    """Besace à la hanche gauche, bandoulière de l'épaule droite."""
    route = spline([(0.205, 0.010, 0.99), (0.165, -0.12, 1.08), (0.060, -0.17, 1.22), (-0.060, -0.15, 1.36), (-0.108, -0.05, 1.49),
                    (-0.108, 0.04, 1.50), (-0.050, 0.16, 1.36), (0.070, 0.17, 1.20), (0.170, 0.12, 1.06), (0.205, 0.030, 0.99)], 60)
    pts, nrm = cloth.lay(route, 0.016)
    ribbon(b, pts, nrm, 0.030, 0.004, cloth.weight, "strap")
    c, hips = Vector((keyed(cut.table, 0.90)[1] + 0.040, 0.020, 0.900)), {"Hips": 0.8, "LeftUpperLeg": 0.2}
    rbox(b, c, (0.230, 0.070, 0.175), math.pi / 2, hips, cell, 0.014)
    rbox(b, c + Vector((0.004, 0, 0.040)), (0.238, 0.076, 0.110), math.pi / 2, hips, cell, 0.012)
    for y in (-0.055, 0.055):
        rbox(b, c + Vector((0.042, y, -0.012)), (0.020, 0.006, 0.050), math.pi / 2, hips, "strap", 0.002)
        rbox(b, c + Vector((0.046, y, -0.026)), (0.026, 0.006, 0.018), math.pi / 2, hips, "accent", 0.002)


def dress(b, cut, hem, count, slit=0.0, bare=False, loose=True):
    """Haut, manches et jambes ; renvoie le tissu où poser les accessoires et les nappes du haut."""
    ids = coat(b, cut, hem=hem, top=1.49, count=count, slit=slit)
    for side in (1, -1):
        sleeve(b, side, gear=False, bare=bare)
    cloth = Surface(b)
    for side in (1, -1):
        leg(b, side, gear=False, loose=loose)
    return cloth, ids


def build_barman():
    """Barman : ventru, chauve à moustache blanche, chemise claire aux manches retroussées, tablier bordeaux, torchon."""
    b, cut = Builder(), BELLY
    cloth, _ = dress(b, cut, 0.83, 28, bare=True)
    first = len(b.faces)
    head(b, BALD_FACE)
    crown = [k for k in range(len(b.verts)) if b.cells and abs(b.verts[k].z - 1.756) < 1e-6 and abs(b.verts[k].x) < 0.05]
    row = sorted(crown, key=lambda k: math.atan2(b.verts[k].x, -b.verts[k].y))
    fan(b, row, (0, 0.005, 1.7615), HEAD, "skin")
    ears(b)
    table = BALD_FACE["table"]
    fringe = slab(b, lambda z, t, o: skull_point(z, t, 0.0005 + o, table), spread(1.590, 1.694, 14),
                  lambda z: 1.10 + 0.52 * smooth(1.622, 1.652, z) - 0.55 * smooth(1.664, 1.696, z),
                  0.0075, "hair", HEAD, back=True, cols=34)
    displace(b, fringe, lambda p: 0.0022 * fold(p, (50, 30, 18), 4.1))
    moustache(b, face_front(b, first), 0.016, 0.0095)
    civil_collar(b, "coat", "coat", gap=0.30)

    def apron_w(p):
        return coat_weight(p, (0.80, 0.62))

    slab(b, lambda z, t, o: cut.point(z, t, 0.013 + o), spread(0.52, 1.315, 34),
         lambda z: 0.44 + 0.76 * smooth(1.27, 1.07, z), 0.006, "apron", apron_w)
    girdle(b, cut, 1.015, lambda t: 0.008 + 0.012 * smooth(-0.15, 0.40, math.cos(t)), 0.024, 0.004, apron_w, "strap")
    p = cut.point(0.855, 0.0, 0.020)
    rbox(b, p, (0.200, 0.012, 0.130), 0, apron_w, "apron", 0.003)  # grande poche
    for side in (1, -1):  # bride autour du cou
        pts, nrm = cloth.lay(spline([(side * 0.080, -0.16, 1.300), (side * 0.092, -0.13, 1.40), (side * 0.100, -0.05, 1.49),
                                     (side * 0.092, 0.05, 1.49), (side * 0.040, 0.12, 1.455), (0.0, 0.13, 1.45)], 26), 0.010)
        ribbon(b, pts, nrm, 0.024, 0.004, cloth.weight, "strap")
    pts, nrm = cloth.lay(spline([(0.135, -0.17, 1.20), (0.137, -0.15, 1.33), (0.140, -0.05, 1.47), (0.140, 0.05, 1.47),
                                 (0.137, 0.15, 1.33), (0.135, 0.17, 1.17)], 30), 0.017)
    ribbon(b, pts, nrm, 0.092, 0.008, cloth.weight, "bedroll")  # torchon sur l'épaule
    return b


def build_receleur():
    """Receleur : feutre à large bord, lunettes rondes teintées, long manteau de cuir noir, chemise rouge, chaîne en or."""
    b, cut = Builder(), COAT
    cloth, _ = dress(b, cut, 0.50, 40, slit=0.34)
    first = len(b.faces)
    head(b, GAUNT_FACE)
    player_hair(b, GAUNT_FACE["table"])
    at = face_front(b, first)
    glasses(b, at, 0.0205)
    moustache(b, at, 0.004, 0.0045)
    civil_collar(b, "coat", "shirt", gap=0.55, rise=0.045, folded=False)

    def opening(z):
        return 0.03 + 0.50 * smooth(1.13, 1.46, z)

    slab(b, lambda z, t, o: cut.point(z, t, 0.004 + o), spread(1.12, 1.482, 18), opening, 0.006, "shirt", cloth.weight, cols=14)
    for side in (1, -1):  # revers
        pts, nrm = cloth.lay([cut.point(z, side * (opening(z) + 0.13), 0.0) for z in spread(1.478, 1.12, 22)], 0.009)
        ribbon(b, pts, nrm, 0.056, 0.007, cloth.weight, "coat")
        pocket(b, cloth, cut, 0.800, side * 0.80, (0.130, 0.022, 0.120))
    chain = spline([(-0.066, -0.098, 1.455), (-0.052, -0.130, 1.395), (-0.024, -0.150, 1.335), (0.0, -0.154, 1.318), (0.024, -0.150, 1.335),
                    (0.052, -0.130, 1.395), (0.066, -0.098, 1.455)], 25)
    chain = [Vector((p.x, cut.point(p.z, math.asin(max(-1, min(1, p.x / 0.17))), 0.015).y, p.z)) for p in chain]
    tube(b, [(p, 0.0036 + 0.0012 * (i % 2), 0.0036 + 0.0012 * (i % 2), {"Chest": 1}) for i, p in enumerate(chain)], (0, 0, 1), "accent", 6)
    barrel(b, chain[12] + Vector((0, 0.002, -0.018)), (0, -1, 0), [(0, 0.015), (0.004, 0.015), (0.006, 0.011)], 14, {"Chest": 1}, "accent")
    for z in (1.095, 1.025):  # boutons
        barrel(b, cut.point(z, 0.10, 0.004), (0, -1, 0), [(0, 0.011), (0.006, 0.011), (0.008, 0.007)], 12, cloth.weight, "accent")
    ids = hat(b, [(1.706, 0.000, 0), (1.700, 0.030, 0.6), (1.699, 0.064, 1), (1.703, 0.066, 1), (1.706, 0.032, 0.6), (1.710, 0.017, 0),
                  (1.730, 0.016, 0), (1.765, 0.011, 0), (1.800, 0.004, 0), (1.814, -0.012, 0), (1.810, -0.036, 0)], "hat", lift=0.014,
              pole=(0, 0.007, 1.798))
    for k in {k for r in ids[6:] for k in r}:  # calotte pincée devant
        p = b.verts[k]
        p.x *= 1 - 0.30 * smooth(0.0, -0.09, p.y) * smooth(1.735, 1.80, p.z)
    band = [Vector((0.0935 * math.sin(t), 0.007 - 0.109 * math.cos(t), 1.722)) for t in (2 * math.pi * j / 40 for j in range(40))]
    ribbon(b, band, [Vector((p.x, p.y, 0)).normalized() for p in band], 0.022, 0.003, HEAD, "strap", closed=True)
    return b


def build_tomas():
    """Tomas : jeune rouquin tête nue, pull moutarde, salopette bleue, foulard rouge, besace de cuir."""
    b, cut = Builder(), SLIM
    cloth, _ = dress(b, cut, 0.90, 26)
    head(b, YOUNG_FACE | {"neck": []})
    player_hair(b, YOUNG_FACE["table"])
    npc_scarf(b)

    def wear_w(p):
        return coat_weight(p, cut.leg)

    legs = slab(b, lambda z, t, o: cut.point(z, t, 0.004 + o), spread(0.845, 1.080, 12), lambda z: math.pi, 0.009, "pants", wear_w, cols=44)
    b.cell = "pants"  # entrejambe
    inner = legs[0][45:89]
    fan(b, inner, (0, 0.0, 0.89), wear_w, "pants")
    for back in (False, True):
        slab(b, lambda z, t, o: cut.point(z, t, 0.011 + o), spread(1.06, 1.305 if not back else 1.22, 14),
             lambda z: 0.98 - 0.42 * smooth(1.07, 1.22, z), 0.006, "pants", cloth.weight, back=back)
    girdle(b, cut, 1.070, 0.014, 0.030, 0.004, cloth.weight, "pants")
    rbox(b, cut.point(1.215, 0.0, 0.019), (0.120, 0.012, 0.095), 0, cloth.weight, "pants", 0.004)
    for side in (1, -1):  # bretelles et boucles
        pts, nrm = cloth.lay(spline([(side * 0.082, -0.17, 1.275), (side * 0.092, -0.14, 1.39), (side * 0.104, -0.05, 1.49),
                                     (side * 0.104, 0.04, 1.49), (side * 0.090, 0.14, 1.37), (side * 0.070, 0.16, 1.20)], 30), 0.013)
        ribbon(b, pts, nrm, 0.036, 0.005, cloth.weight, "pants")
        rbox(b, pts[1] + nrm[1] * 0.006, (0.042, 0.007, 0.030), 0, cloth.weight(pts[1]), "accent", 0.003)
    satchel(b, cloth, cut)
    return b


def build_client_old():
    """Client 1 : vieux buveur à longue barbe grise, chapka de fourrure, veste matelassée brune, corde en ceinture."""
    b, cut = Builder(), PADDED
    cloth, ids = dress(b, cut, 0.76, 32, slit=0.05, loose=False)
    displace(b, ids, lambda p: 0.014 * abs(math.sin(5.5 * math.atan2(p.x, -p.y))) * smooth(1.42, 1.34, p.z) - 0.003, closed=False)
    first = len(b.faces)
    head(b, OLD_FACE)
    at = face_front(b, first)
    beard = [sring((0, cy, z), rx, ry, 28) for z, cy, rx, ry in
             ((1.5665, -0.040, 0.0600, 0.0560), (1.560, -0.040, 0.0700, 0.0640), (1.540, -0.042, 0.0730, 0.0690), (1.515, -0.048, 0.0700, 0.0680),
              (1.485, -0.062, 0.0610, 0.0600), (1.450, -0.082, 0.0500, 0.0500), (1.415, -0.104, 0.0370, 0.0400), (1.385, -0.122, 0.0230, 0.0270),
              (1.362, -0.134, 0.0100, 0.0130))]
    beard_w = lambda p: blend({"Chest": 0.4, "Neck": 0.6}, HEAD, smooth(1.40, 1.52, p[2]))  # noqa: E731
    bid = grid(b, beard, beard_w, "hair")
    displace(b, bid, lambda p: 0.0065 * fold(p, (42, 42, 9), 3.7))
    fan(b, bid[0], (0, -0.040, 1.5670), HEAD, "hair")
    fan(b, bid[-1], (0, -0.140, 1.350), beard_w, "hair")
    moustache(b, at, 0.022, 0.0085)
    civil_collar(b, "coat", "beanie", gap=0.35, rise=0.030, folded=False)
    placket(b, cloth, cut, 1.400, 0.800)
    for side in (1, -1):
        pocket(b, cloth, cut, 0.880, side * 0.80, (0.130, 0.024, 0.120))
    hips = {"Hips": 0.9, "Spine": 0.1}
    for z, off in ((0.990, 0.013), (1.006, 0.015)):
        girdle(b, cut, z, off, 0.012, 0.010, hips, "strap")
    for x, low in ((0.045, 0.86), (0.062, 0.83)):
        y = cut.point(0.99, 0.25).y - 0.030
        tube(b, [((x, y, 0.995), 0.006, 0.006, hips), ((x + 0.004, y - 0.004, 0.93), 0.006, 0.006, hips),
                 ((x + 0.002, y - 0.006, low), 0.008, 0.008, hips)], (1, 0, 0), "strap", 7)
    # Chapka : fond de drap, bandeau et rabats de fourrure.
    hat(b, [(1.725, 0.012, 0), (1.770, 0.014, 0), (1.800, 0.006, 0), (1.816, -0.014, 0), (1.822, -0.045, 0)], "hat")
    fur = grid(b, [[Vector(((0.0765 + o) * math.sin(t), 0.007 - (0.092 + o) * math.cos(t), z + 0.010 * math.cos(t)))
                    for t in (2 * math.pi * j / 44 for j in range(44))] for z, o in
                   ((1.700, 0.000), (1.688, 0.014), (1.692, 0.030), (1.712, 0.038), (1.742, 0.039), (1.768, 0.032), (1.776, 0.020), (1.768, 0.006))],
               HEAD, "fur")
    displace(b, fur, lambda p: 0.006 * fold(p, (40, 40, 40), 8.3))
    for side in (1, -1):
        rows = [sring((side * x, 0.012, z), ry, rx, 18, 2.6, ax=(0, 1, 0), ay=(1, 0, 0)) for z, x, rx, ry in
                ((1.715, 0.092, 0.018, 0.050), (1.680, 0.096, 0.020, 0.052), (1.645, 0.098, 0.020, 0.050), (1.610, 0.097, 0.019, 0.045),
                 (1.580, 0.094, 0.016, 0.036), (1.562, 0.091, 0.010, 0.022))]
        flap = grid(b, rows, HEAD, "fur")
        displace(b, flap, lambda p: 0.005 * fold(p, (40, 40, 40), 5.1))
        fan(b, flap[0], (side * 0.092, 0.012, 1.718), HEAD, "fur")
        fan(b, flap[-1], (side * 0.090, 0.012, 1.556), HEAD, "fur")
    return b


def build_client_worker():
    """Client 2 : ouvrier, veste de chantier orange à bandes réfléchissantes, casque jaune, moustache noire, gants."""
    b, cut = Builder(), SHIRT
    cloth, _ = dress(b, cut, 0.83, 28, loose=False)
    first = len(b.faces)
    head(b, PLAYER_FACE)
    player_hair(b)
    moustache(b, face_front(b, first), 0.012, 0.0075)
    civil_collar(b, "coat", "beanie", gap=0.36)
    placket(b, cloth, cut, 1.430, 0.845)
    for z in (0.915, 1.120):
        girdle(b, cut, z, 0.011, 0.050, 0.003, cloth.weight, "accent")
    for side in (1, -1):
        pts, nrm = cloth.lay(spline([(side * 0.100, -0.16, 1.13), (side * 0.104, -0.15, 1.30), (side * 0.112, -0.05, 1.49),
                                     (side * 0.112, 0.04, 1.49), (side * 0.104, 0.15, 1.30), (side * 0.100, 0.16, 1.13)], 34), 0.005)
        ribbon(b, pts, nrm, 0.050, 0.003, cloth.weight, "accent")
        for x, r in ((0.360, 0.0745), (0.590, 0.0650)):
            o = Vector((side * x, 0.005, 1.41))
            pts = sring(o, r, r, 20, ax=(0, 0, 1), ay=(0, 1, 0))
            ribbon(b, pts, [(p - o).normalized() for p in pts], 0.042, 0.003, cloth.weight, "accent", closed=True)
    ids = hat(b, [(1.706, 0.000, 0), (1.700, 0.016, 0.7), (1.699, 0.030, 1), (1.704, 0.031, 1), (1.710, 0.021, 0.3), (1.735, 0.021, 0),
                  (1.765, 0.014, 0), (1.792, -0.002, 0), (1.810, -0.024, 0), (1.819, -0.050, 0)], "hat", peak=0.038)
    top = Surface(b, faces=b.faces[-(40 * 10):])
    for x in (-0.026, 0.0, 0.026):  # nervures
        pts, nrm = top.lay([(x, 0.007 - 0.108 * math.cos(a), 1.735 + 0.085 * math.sin(a)) for a in spread(0.25, math.pi - 0.25, 18)], 0.0)
        ribbon(b, pts, nrm, 0.011, 0.005, HEAD, "hat")
    assert len(ids) == 10
    return b


def build_client_woman():
    """Client 3 : femme aux longs cheveux noirs, manteau prune cintré à ceinture, grande écharpe turquoise."""
    b, cut = Builder(), FITTED
    cloth, _ = dress(b, cut, 0.50, 40, slit=0.12, loose=False)
    head(b, WOMAN_FACE)
    table = WOMAN_FACE["table"]
    player_hair(b, table)
    npc_scarf(b)

    def lock(z, t, o):  # chevelure lâchée, rentrée dans l'écharpe
        low = smooth(1.60, 1.50, z)
        tuck = 0.25 + 0.75 * smooth(1.750, 1.705, z)  # le haut passe sous les cheveux du dessus
        p = skull_point(max(z, 1.585), t, (0.013 + 0.010 * smooth(1.71, 1.64, z) + o) * tuck, table)
        return Vector((p.x * (1 - 0.06 * low), p.y - 0.004 * low, z))

    hair = slab(b, lock, spread(1.475, 1.748, 26), lambda z: 2.02 - 0.22 * smooth(1.67, 1.72, z), 0.010, "hair", head_weight, back=True, cols=44)
    displace(b, hair, lambda p: 0.0050 * fold(p, (45, 38, 7), 2.4))
    placket(b, cloth, cut, 1.420, 0.900)
    hips = {"Hips": 0.35, "Spine": 0.65}
    girdle(b, cut, 1.045, 0.010, 0.044, 0.005, hips, "strap")
    rbox(b, (0, cut.point(1.045, 0).y - 0.016, 1.045), (0.058, 0.008, 0.054), 0, hips, "accent", 0.004)
    for side in (1, -1):
        pocket(b, cloth, cut, 0.840, side * 0.75, (0.120, 0.018, 0.050))
    # Pans de l'écharpe sur la poitrine.
    for x, low, w0 in ((0.040, 1.12, 0.066), (-0.034, 1.20, 0.062)):
        pts, nrm = cloth.lay(spline([(x * 0.8, -0.115, 1.462), (x, -0.15, 1.38), (x * 1.15, -0.16, 1.28), (x * 1.2, -0.16, low)], 20), 0.016)
        pts[0] += Vector((0, -0.004, 0.012))
        ribbon(b, pts, nrm, w0, 0.010, cloth.weight, "scarf")
    return b


# --- Dépliage, cuisson et peinture ---------------------------------------------------

def unwrap(obj, b):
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
    scale = np.concatenate([[UV_SCALE.get(c, 1.0)] * len(f) for c, f in zip(b.cells, b.faces)])
    me.uv_layers[0].data.foreach_set("uv", (uv.reshape(-1, 2) * scale[:, None]).ravel())
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.pack_islands(rotate=True, scale=True, shape_method=PACK_SHAPE, margin_method="FRACTION", margin=0.0035)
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
    scene.cycles.seed = SEED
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
    for name, source, samples in (("Bake_Position", shift.outputs[0], 1), ("Bake_Masks", pack.outputs[0], BAKE_SAMPLES)):
        for link in list(emit.inputs["Color"].links):
            nt.links.remove(link)
        nt.links.new(source, emit.inputs["Color"])
        img = bpy.data.images.new(name, BAKE_SIZE, BAKE_SIZE, alpha=False, float_buffer=True, is_data=True)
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
        px = np.empty(BAKE_SIZE * BAKE_SIZE * 4, dtype=np.float32)
        img.pixels.foreach_get(px)
        maps.append(px.reshape(BAKE_SIZE, BAKE_SIZE, 4)[..., :3].astype(np.float64))
        target.image = None
        bpy.data.images.remove(img)
    for obj in objects:
        obj.data.materials.clear()
    bpy.data.materials.remove(mat)
    return maps[0] - 2.0, maps[1]


NPC_LOOK = {
    "colors": {}, "camo": None, "beard": 0.58, "beard_color": (0.205, 0.150, 0.115), "brow_color": (0.150, 0.105, 0.080),
    "brow_arch": 0.004, "iris": (0.24, 0.27, 0.25), "scar": False,
}
PLAYER_LOOK = {
    "colors": {
        "coat": ((0.305, 0.318, 0.240), 0.20, ((0.47, 0.49, 0.37), 0.5), 0.4),
        "hood": ((0.295, 0.308, 0.235), 0.20, ((0.47, 0.49, 0.37), 0.5), 0),
        "pants": ((0.330, 0.335, 0.245), 0.14, None, 0.9), "boots": ((0.115, 0.110, 0.105), 0.25, ((0.30, 0.28, 0.25), 0.7), 0.45),
        "gloves": ((0.120, 0.125, 0.120), 0.2, ((0.28, 0.28, 0.27), 0.5), 0),
        "beanie": ((0.165, 0.170, 0.175), 0.12, None, 0), "skin": ((0.690, 0.520, 0.425), 0.07, None, 0),
        "canvas": ((0.245, 0.235, 0.205), 0.18, ((0.44, 0.42, 0.36), 0.6), 0.2),
        "bedroll": ((0.270, 0.305, 0.225), 0.2, None, 0.3), "strap": ((0.155, 0.150, 0.130), 0.18, ((0.32, 0.31, 0.27), 0.5), 0.3),
        "pads": ((0.165, 0.170, 0.160), 0.18, ((0.34, 0.34, 0.31), 0.5), 0.5),
        "leather": ((0.150, 0.140, 0.130), 0.2, ((0.34, 0.31, 0.27), 0.6), 0.3),
    },
    "camo": ((0.215, 0.235, 0.150), (0.235, 0.185, 0.125), (0.125, 0.130, 0.105)),
    "beard": 0.26, "beard_color": (0.300, 0.225, 0.170), "brow_color": (0.225, 0.160, 0.110), "brow_arch": 0.0018,
    "iris": (0.31, 0.40, 0.45), "scar": True,
}


def dye(rgb, vary=0.16, mud=0.15, wear=0.35):
    """Teinture : couleur, variation, usure plus claire des arêtes, boue."""
    return rgb, vary, (tuple(min(1.0, c * 1.45 + 0.05) for c in rgb), wear) if wear else None, mud


def civil_look(skin, beard, hair, iris, colors, brow_arch=0.003):
    """Mains nues peintes comme la peau, sauf gants précisés dans `colors`."""
    return NPC_LOOK | {
        "beard": beard, "beard_color": hair, "brow_color": tuple(c * 0.8 for c in hair), "iris": iris, "brow_arch": brow_arch,
        "grime": 0.12,
        "colors": {"skin": (skin, 0.07, None, 0), "gloves": (tuple(c * 0.95 for c in skin), 0.08, None, 0), "hair": (hair, 0.12, None, 0),
                   "sole": dye((0.10, 0.09, 0.08), wear=0)} | colors,
    }


BARMAN_LOOK = civil_look((0.720, 0.500, 0.410), 0.30, (0.660, 0.640, 0.600), (0.30, 0.38, 0.42), {
    "coat": dye((0.760, 0.730, 0.640), 0.10), "apron": dye((0.360, 0.075, 0.070)), "strap": dye((0.250, 0.055, 0.050)),
    "bedroll": dye((0.420, 0.560, 0.640), 0.10), "pants": dye((0.150, 0.150, 0.165)), "boots": dye((0.110, 0.095, 0.085)),
    "lining": dye((0.560, 0.530, 0.460), wear=0)})
RECELEUR_LOOK = civil_look((0.640, 0.500, 0.390), 0.40, (0.075, 0.065, 0.060), (0.20, 0.16, 0.10), {
    "coat": dye((0.080, 0.072, 0.072), 0.14, 0.10, 0.6), "shirt": dye((0.520, 0.060, 0.065), 0.10), "hat": dye((0.105, 0.095, 0.095), mud=0),
    "strap": dye((0.450, 0.055, 0.060), mud=0), "accent": ((0.830, 0.610, 0.180), 0.10, ((1.0, 0.85, 0.45), 0.8), 0),
    "pants": dye((0.170, 0.165, 0.175)), "boots": dye((0.200, 0.085, 0.055)), "lens": ((0.260, 0.090, 0.040), 0.05, None, 0),
    "lining": dye((0.250, 0.045, 0.050), wear=0)})
TOMAS_LOOK = civil_look((0.780, 0.580, 0.480), -0.30, (0.600, 0.250, 0.085), (0.28, 0.42, 0.30), {
    "coat": dye((0.720, 0.510, 0.130), 0.12), "pants": dye((0.160, 0.270, 0.450), 0.16, 0.35), "scarf": dye((0.600, 0.090, 0.080), mud=0),
    "leather": dye((0.360, 0.205, 0.105)), "strap": dye((0.290, 0.165, 0.085)), "boots": dye((0.270, 0.170, 0.100), mud=0.4),
    "lining": dye((0.480, 0.340, 0.100), wear=0)}, brow_arch=0.0045)
CLIENT_OLD_LOOK = civil_look((0.680, 0.430, 0.350), 0.75, (0.520, 0.510, 0.490), (0.36, 0.42, 0.46), {
    "coat": dye((0.330, 0.215, 0.130), 0.20, 0.5), "hat": dye((0.200, 0.140, 0.095), mud=0), "fur": ((0.390, 0.290, 0.200), 0.20, None, 0),
    "strap": dye((0.560, 0.460, 0.300)), "pants": dye((0.215, 0.210, 0.180), mud=0.7), "beanie": dye((0.300, 0.330, 0.290), mud=0),
    "boots": dye((0.150, 0.130, 0.115), mud=0.7)}, brow_arch=0.002)
CLIENT_WORKER_LOOK = civil_look((0.560, 0.390, 0.290), 0.45, (0.070, 0.055, 0.050), (0.20, 0.13, 0.08), {
    "coat": dye((0.850, 0.300, 0.055), 0.12, 0.25), "hat": dye((0.900, 0.720, 0.090), 0.08, 0), "beanie": dye((0.160, 0.170, 0.190), mud=0),
    "accent": ((0.800, 0.820, 0.800), 0.06, None, 0.10), "gloves": dye((0.300, 0.300, 0.290), mud=0), "pants": dye((0.130, 0.160, 0.250), mud=0.5),
    "boots": dye((0.420, 0.270, 0.130), mud=0.4), "lining": dye((0.300, 0.120, 0.040), wear=0)}, brow_arch=0.002)
CLIENT_WOMAN_LOOK = civil_look((0.780, 0.600, 0.510), -0.30, (0.075, 0.060, 0.065), (0.26, 0.36, 0.26), {
    "coat": dye((0.330, 0.115, 0.310), 0.14, 0.25), "scarf": dye((0.120, 0.560, 0.540), mud=0), "strap": dye((0.100, 0.080, 0.090)),
    "accent": ((0.720, 0.640, 0.420), 0.10, ((1.0, 0.92, 0.70), 0.8), 0), "pants": dye((0.110, 0.110, 0.130)),
    "boots": dye((0.130, 0.085, 0.075)), "lining": dye((0.160, 0.060, 0.150), wear=0)}, brow_arch=0.0060)


def paint(position, masks, look):
    """Couleurs par pixel d'après la position 3D : étoffes usées, boue en bas, crasse dans les creux, visage."""
    rng = np.random.default_rng(SEED)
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
        "hair": ((0.215, 0.155, 0.105), 0.12, None, 0), "vest": ((0.185, 0.195, 0.165), 0.18, ((0.38, 0.38, 0.32), 0.6), 0.1),
        "shirt": ((0.50, 0.48, 0.42), 0.12, None, 0), "apron": ((0.30, 0.28, 0.24), 0.16, None, 0.2),
        "hat": ((0.20, 0.18, 0.16), 0.14, None, 0), "fur": ((0.35, 0.27, 0.19), 0.20, None, 0),
        "accent": ((0.70, 0.70, 0.68), 0.08, None, 0),
    } | look["colors"]
    img = np.zeros((*x.shape, 3))
    for i, name in enumerate(MATERIALS):
        color, vary, wear, mud = base[name]
        tone = 1 + vary * (0.9 * (big - 0.5) + 1.1 * (mid - 0.5) + 0.7 * (fine - 0.5) + 0.35 * (grain - 0.5))
        c = np.array(color)[None, None, :] * tone[..., None]
        if name in ("coat", "hood", "pants", "canvas", "scarf", "beanie", "bedroll", "patch", "apron", "shirt"):  # taches et délavage
            c = mix(c, np.array(color) * 0.62, 0.65 * step(0.62, 0.78, stain))
            c = mix(c, np.array(color) * 1.30, 0.45 * step(0.60, 0.80, noise(13, (1, 1, 0.45))))
        if name == "pants" and look["camo"]:
            for k, tint in enumerate(look["camo"]):
                blot = 0.7 * noise(10 + 2 * k, (1, 1, 1.5)) + 0.3 * noise(34 + 5 * k)
                c = mix(c, np.array(tint) * tone[..., None], 0.95 * (blot > (0.53, 0.57, 0.62)[k]))
        if name == "hair":  # mèches
            c *= (0.62 + 0.76 * noise(120, (1, 1, 0.22)))[..., None]
            c = mix(c, (0.40, 0.36, 0.32), 0.35 * step(1.68, 1.62, z) * (grain > 0.55))
        if name == "fur":  # poils
            c *= (0.55 + 0.90 * noise(150, (1, 1, 0.45)))[..., None]
        if name == "vest":  # trame
            c *= (1 - 0.10 * (np.sin(z * 900) > 0.3))[..., None]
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
            front = y < 0  # rien du visage sur la nuque
            c = mix(c, (0.66, 0.38, 0.31), 0.45 * front * np.exp(-((x) / 0.016) ** 2 - ((z - 1.609) / 0.012) ** 2))
            c = mix(c, (0.64, 0.39, 0.32), 0.35 * front * np.exp(-((x - 0.043) / 0.018) ** 2 - ((z - 1.622) / 0.014) ** 2))
            c = mix(c, (0.36, 0.24, 0.20), 0.45 * front * np.exp(-((x - 0.031) / 0.017) ** 2 - ((z - 1.6445) / 0.010) ** 2))
            beard = np.maximum(step(1.583, 1.560, z + 0.25 * np.maximum(0, 0.04 - x) - 0.55 * np.maximum(0, x - 0.040)),
                               np.exp(-(x / 0.026) ** 4 - ((z - 1.5925) / 0.0055) ** 2))
            c = mix(c, look["beard_color"], beard * (look["beard"] + 0.30 * (grain - 0.3)) * (y < 0.035) * (z > 1.51))
            lips = np.exp(-(x / 0.021) ** 4 - ((z - 1.5785) / 0.0075) ** 4)
            c = mix(c, (0.52, 0.31, 0.27), 0.85 * front * lips)
            c = mix(c, (0.20, 0.11, 0.09), 0.9 * front * np.exp(-(x / 0.022) ** 6 - ((z - 1.5785) / 0.0016) ** 2))
            brow = 1.6705 + look["brow_arch"] * np.sin(np.clip((x - 0.012) / 0.038, 0, 1) * math.pi) - 0.10 * np.maximum(0, x - 0.040)
            c = mix(c, look["brow_color"], 0.92 * front * (np.abs(z - brow) < 0.0038) * (x > 0.012) * (x < 0.049))
            c = mix(c, (0.30, 0.23, 0.18), look.get("grime", 0.45) * step(0.58, 0.78, noise(28)))  # crasse
            if look["scar"]:  # balafre de la pommette gauche à la mâchoire
                sx = position[..., 0]
                path = np.abs(sx - (0.050 - 0.35 * (1.632 - z)))
                c = mix(c, (0.80, 0.60, 0.53), 0.55 * (path < 0.0016) * (z < 1.634) * (z > 1.578) * (y < 0))
                c = mix(c, (0.47, 0.29, 0.25), 0.45 * (path >= 0.0016) * (path < 0.0034) * (z < 1.636) * (z > 1.576) * (y < 0))
        if name == "eye":
            r = np.hypot(x - EYE.x, z - EYE.z)
            c = mix(c, (0.50, 0.36, 0.32), 0.5 * step(0.007, 0.012, r))
            c = np.where((r < 0.0062)[..., None], np.array(look["iris"]), c)
            c = np.where((r < 0.0028)[..., None], np.array((0.03, 0.03, 0.03)), c)
        if name == "lens":
            hl = step(0.55, 0.0, np.abs((z - 1.664) / 0.010 + (x - 0.028) / 0.02))
            c = mix(c, (0.42, 0.50, 0.47), 0.7 * hl)
        occlusion = 0.55 + 0.60 * ao ** 0.8
        if name in ("skin", "eye"):
            occlusion = 0.65 + 0.45 * ao
        img = np.where((cell == i)[..., None], c * occlusion[..., None], img)
    ratio = BAKE_SIZE // TEX_SIZE
    small = img.reshape(TEX_SIZE, ratio, TEX_SIZE, ratio, 3).mean(axis=(1, 3))
    levels = 31
    th = np.tile(BAYER4, (TEX_SIZE // 4, TEX_SIZE // 4))[..., None]
    return np.clip(np.floor(np.clip(small, 0, 1) * levels + th) / levels, 0, 1)


def make_character(name, build, look, texture_path, mask_name=None):
    b = build()
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(p) for p in b.verts], [], b.faces)
    if len(me.polygons) != len(b.faces):
        raise AssertionError("from_pydata a modifié le nombre de faces")
    me.uv_layers.new(name="UVMap").data.foreach_set("uv", [c for face in b.uvs for p in face for c in p])
    me.polygons.foreach_set("use_smooth", [True] * len(b.faces))
    me.attributes.new("cell", "FLOAT", "FACE").data.foreach_set("value", [float(MATERIALS.index(c)) for c in b.cells])
    me.update()
    me.set_sharp_from_angle(angle=math.radians(42))
    whole = bpy.data.objects.new("SK_Whole", me)
    bpy.context.collection.objects.link(whole)
    groups = {bone: whole.vertex_groups.new(name=bone) for bone, *_ in bone_list()}
    for i, designed in enumerate(b.weights):
        for bone, value in finish_weights(designed).items():
            groups[bone].add([i], value, "REPLACE")
    unwrap(whole, b)
    parts = [split_part(whole, b, 0, name)]
    if mask_name:
        parts.append(split_part(whole, b, 1, mask_name))
    bpy.data.objects.remove(whole)
    bpy.data.meshes.remove(me)

    image = save_texture(paint(*bake_maps(parts), look), texture_path)
    material = make_material(image, name.replace("SK_", "M_"))
    rig = make_rig()
    for obj in parts:
        obj.data.attributes.remove(obj.data.attributes["cell"])
        obj.data.materials.append(material)
        obj.parent = rig
        obj.modifiers.new("Armature", "ARMATURE").object = rig
    return parts[0], parts[1] if mask_name else None, rig


# --- Contrôles -------------------------------------------------------------------

def tri_count(mesh):
    return sum(len(p.vertices) - 2 for p in mesh.polygons)


def check_stalker(obj, rig):
    errors = []
    me = obj.data
    tris = tri_count(me)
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


def check_character(body, mask, rig):
    errors = check_stalker(body, rig)
    for obj in (o for o in (body, mask) if o):
        if any(len(v.groups) > MAX_INFLUENCES for v in obj.data.vertices):
            errors.append(f"{obj.name} : plus de {MAX_INFLUENCES} influences")
        uv = np.empty(len(obj.data.loops) * 2)
        obj.data.uv_layers[0].data.foreach_get("uv", uv)
        if uv.min() < -1e-4 or uv.max() > 1 + 1e-4:
            errors.append(f"{obj.name} : UV hors de l'atlas")
    bones = {name for name, *_ in bone_list()}
    used = {body.vertex_groups[g.group].name for v in body.data.vertices for g in v.groups}
    if used != bones:
        errors.append(f"os sans poids : {sorted(bones - used)}")
    if mask:
        head_group = mask.vertex_groups["Head"].index
        if any([g.group for g in v.groups] != [head_group] for v in mask.data.vertices):
            errors.append("masque non rigide sur Head")
        print(f"GEN_STALKER: masque {tri_count(mask.data)} triangles")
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


def render_preview(body, mask, rig, path):
    full = [body, mask] if mask else [body]
    views = [(-1.35, 0, "Face", full), (0.0, -90, "Profil", full), (1.35, 180, "Dos", [body])]
    height = max(v.co.z for v in body.data.vertices)
    extra = f" + masque {tri_count(mask.data)}" if mask else ""
    title = f"{body.name} — {tri_count(body.data)} tris{extra} — {height:.2f} m — texture {TEX_SIZE}"
    busts = [(-0.675, 25, full), (0.675, 25 if mask else 150, [body])]
    render_board([o for o in (body, mask, rig) if o], views, title, path, busts)


def cut_bust(obj, low=1.44, width=0.135):
    """Copie réduite à la tête, pour les portraits."""
    import bmesh
    copy = bpy.data.objects.new("SK_Bust", obj.data.copy())
    bm = bmesh.new()
    bm.from_mesh(copy.data)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < low or v.co.y > 0.20 or abs(v.co.x) > width],
                     context="VERTS")
    bm.to_mesh(copy.data)
    bm.free()
    return copy


def render_lineup(path):
    """Planche des habitués, réimportés des FBX et bras baissés (éprouve aussi les poids) : face, dos, portraits."""
    from mathutils import Matrix
    hc.new_scene()
    scene = bpy.context.scene
    figures = []
    for variant in CIVILS:
        name = VARIANTS[variant][0]
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=os.path.join(OUT_DIR, f"{name}.fbx"))
        new = [o for o in bpy.data.objects if o not in before]
        rig = next(o for o in new if o.type == "ARMATURE")
        body = next(o for o in new if o.type == "MESH")
        for side in (1, -1):
            bone = rig.pose.bones[side_name(side, "UpperArm")]
            world = rig.matrix_world @ bone.matrix
            pivot = Matrix.Translation(world.translation)
            turn = pivot @ Matrix.Rotation(math.radians(side * 68), 4, "Y") @ pivot.inverted()
            bone.matrix = rig.matrix_world.inverted() @ turn @ world
        bpy.context.view_layer.update()
        posed = body.evaluated_get(bpy.context.evaluated_depsgraph_get())
        mesh = bpy.data.meshes.new_from_object(posed)
        mesh.transform(body.matrix_world)
        mesh.materials.clear()
        image = bpy.data.images.load(VARIANTS[variant][3])
        image.name = os.path.splitext(os.path.basename(image.filepath))[0]
        mesh.materials.append(make_material(image, name.replace("SK_", "M_") + "_View"))
        for obj in new:
            bpy.data.objects.remove(obj)
        figures.append((name, mesh))
    for i, (name, mesh) in enumerate(figures):
        x = (i - (len(figures) - 1) / 2) * 0.84
        bust = cut_bust(bpy.data.objects.new("SK_Source", mesh), width=0.17)
        for data, loc, rot, size in ((mesh, (x, 0, 2.05), 0, 1.0), (mesh, (x, 0, 0), 180, 1.0),
                                     (bust.data, (x, 0, 4.12 - 1.44 * 1.7), 22, 1.7)):
            view = bpy.data.objects.new("View", data)
            view.location, view.rotation_euler, view.scale = loc, (0, 0, math.radians(rot)), (size,) * 3
            bpy.context.collection.objects.link(view)
        add_label(name.replace("SK_Civil_", ""), (x, -0.6, 3.92), 0.10)
    light_and_render(path, (0.0, -8.0, 2.38), 5.25, (1600, 1520))


def render_board(hidden, views, title, path, busts=()):
    """Planche : vues en pied et, en option, portraits agrandis entre elles. Vue : (x, rotation, titre, maillages)."""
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
    light_and_render(path, (0.0, -8.0, 0.98), 4.9, (1600, 900))


def light_and_render(path, camera, scale, size):
    scene = bpy.context.scene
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
    cam.data.ortho_scale = scale
    cam.location = camera
    cam.rotation_euler = (math.radians(90), 0, 0)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = size
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "Standard"
    scene.render.image_settings.file_format = "PNG"
    scene.render.filepath = path
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.render.render(write_still=True)


# --- Principal -----------------------------------------------------------------

VARIANTS = {
    "player": (NAME, build_player, PLAYER_LOOK, TEXTURE_PATH, None, PREVIEW),
    "npc": (NPC_NAME, build_npc, NPC_LOOK, NPC_TEXTURE_PATH, NPC_MASK_NAME, NPC_PREVIEW),
}
CIVILS = {
    "barman": ("Barman", build_barman, BARMAN_LOOK), "receleur": ("Receleur", build_receleur, RECELEUR_LOOK),
    "tomas": ("Tomas", build_tomas, TOMAS_LOOK), "client1": ("Client1", build_client_old, CLIENT_OLD_LOOK),
    "client2": ("Client2", build_client_worker, CLIENT_WORKER_LOOK), "client3": ("Client3", build_client_woman, CLIENT_WOMAN_LOOK),
}
CIVIL_PREVIEW = os.path.join(ROOT, "Docs", "civils_preview.png")  # planche commune
VARIANTS |= {key: (f"SK_Civil_{name}", build, look, os.path.join(os.path.dirname(TEXTURE_PATH), f"T_Civil_{name}.png"), None, None)
             for key, (name, build, look) in CIVILS.items()}


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else list(VARIANTS)
    wanted = [v for arg in args if arg != "planche" for v in (CIVILS if arg == "civils" else [arg])]
    for variant in wanted:
        name, build, look, texture, mask_name, preview = VARIANTS[variant]
        hc.new_scene()
        body, mask, rig = make_character(name, build, look, texture, mask_name)
        errors = check_character(body, mask, rig)
        if errors:
            raise AssertionError(f"gen_stalker ({variant}) : " + " ; ".join(errors))
        path = hc.export_fbx(os.path.join(OUT_DIR, f"{name}.fbx"), [o for o in (body, mask, rig) if o])
        print(f"GEN_STALKER: export {path}")
        if preview:
            render_preview(body, mask, rig, preview)
            print(f"GEN_STALKER: OK planche {preview}")
    if "planche" in args or set(CIVILS) <= set(wanted):
        render_lineup(CIVIL_PREVIEW)
        print(f"GEN_STALKER: OK planche {CIVIL_PREVIEW}")


if __name__ == "__main__":
    main()

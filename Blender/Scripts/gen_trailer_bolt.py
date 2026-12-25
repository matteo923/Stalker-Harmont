"""Génère le boulon de gros plan du trailer (plan P03).

- échelle réelle : 5 cm de long, 24 mm au plus large de la tête, comme le cylindre de BoltConfig ;
- filetage hélicoïdal à gros pas (à droite), bout chanfreiné, tête hexagonale chanfreinée à
  empreinte et trois marques en relief ;
- bout de chiffon : une seule bande balayée le long d'une courbe (pan, double noeud, deux tours
  de tige, double noeud, pan), plis, bords irréguliers et fils défaits ;
- triangles sans plafond, ombrage lisse à arêtes vives ;
- texture 256 x 256, 32 couleurs, tramage Bayer 4 x 4, graine fixe : métal terni (creux du filet
  encrassés, crêtes et arêtes polies) et toile sale en atlas ; filtre Point.

Tête en haut (+Z), origine au sol sur l'axe du boulon : il tourne sur lui-même sans décalage.

Sorties :
- Assets/_Project/Art/Models/SM_BoltHero.fbx
- Assets/_Project/Art/Textures/T_BoltHero.png
- Blender/Source/bolt_preview.png : boulon entier (à gauche) et gros plan (à droite), FBX relu.

Contrôles (échec = code de sortie 1) : fermeture, normales, longueur, sol, transformations, UV, texture.

Exécution :
    blender --background --factory-startup --python-exit-code 1 --python gen_trailer_bolt.py
"""

import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import harmont_common as hc  # noqa: E402

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
PREVIEW = os.path.join(ROOT, "Blender", "Source", "bolt_preview.png")
OUT_FBX = os.path.join(ROOT, "Assets", "_Project", "Art", "Models", "SM_BoltHero.fbx")
OUT_TEX = os.path.join(ROOT, "Assets", "_Project", "Art", "Textures", "T_BoltHero.png")

NAME = "BoltHero"
SEED = 1986
TEX_SIZE = 256
COLORS = 32
SHARP_ANGLE = math.radians(38)

# --- Cotes, en mm (converties en mètres à la création du maillage) -------------

LENGTH = 50.0
SHANK_R = 6.5
PITCH = 3.6
THREAD_DEPTH = 1.35
THREAD_TOP = 26.0      # fin du filetage, la tige lisse commence
TIP_R = 4.2            # rayon du bout chanfreiné
COLUMNS = 48           # facettes autour de la tige

HEAD_Z = 41.5          # dessous de la tête
HEAD_APOTHEM = 10.6
HEAD_FILLET = 1.6      # arrondi des arêtes verticales
HEAD_TOP_R = 10.0      # cercle du chanfrein supérieur

KNOT_Z = 32.5

# Atlas, en pixels depuis le coin haut gauche : (x, y, largeur, hauteur).
UV_SHANK = (0, 0, 160, 160)
UV_TOP = (160, 0, 96, 96)
UV_UNDER = (160, 96, 96, 64)
UV_SIDE = (0, 160, 256, 32)
UV_CLOTH = (0, 192, 256, 64)
CLOTH_MM = 64.0        # longueur de toile couverte par la largeur de l'atlas


def uv(px, py):
    return px / TEX_SIZE, 1.0 - py / TEX_SIZE


# --- Assemblage ----------------------------------------------------------------

def add_grid(bm, layer, points, uvs):
    """Quadrillage de points[i][j] ; les points confondus sont soudés ensuite par weld()."""
    rows = [[bm.verts.new(p) for p in row] for row in points]
    for i in range(len(rows) - 1):
        for j in range(len(rows[0]) - 1):
            ids = ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))
            face = bm.faces.new([rows[a][b] for a, b in ids])
            for loop, (a, b) in zip(face.loops, ids):
                loop[layer].uv = uvs[a][b]
    return [v for row in rows for v in row]


def weld(bm, verts):
    """Soude une pièce fermée et oriente ses normales vers l'extérieur."""
    bmesh.ops.remove_doubles(bm, verts=verts, dist=1e-4)
    faces = list({f for v in verts if v.is_valid for f in v.link_faces})
    bmesh.ops.recalc_face_normals(bm, faces=faces)


# --- Tige et filetage ------------------------------------------------------------

def thread_height(phase):
    """Hauteur du filet (0 = fond, 1 = crête) selon la fraction de pas."""
    d = np.abs((np.asarray(phase) + 0.5) % 1.0 - 0.5)
    return np.clip((d - 0.09) / 0.3, 0, 1)


def shank_radius(angle, z):
    """Rayon de la tige : filet qui meurt vers la tige lisse, bout chanfreiné, crêtes usées."""
    phase = z / PITCH - angle / math.tau
    fade = min(max((THREAD_TOP - z) / (1.4 * PITCH), 0.0), 1.0)
    wear = 0.09 * (math.sin(3 * angle + 0.9 * z) + math.sin(5 * angle - 1.7 * z))
    height = float(thread_height(phase))
    r = SHANK_R - fade * (THREAD_DEPTH * (1 - height) + max(wear, 0) * height)
    return min(r, TIP_R + 1.1 * z)


def shank_uv(i, z):
    x, y, w, h = UV_SHANK
    return uv(x + w * i / COLUMNS, y + h - 0.5 - (h - 1) * z / HEAD_Z)


def add_shank(bm, layer):
    # Points de rupture du profil dans chaque colonne, bornés au filetage : les arêtes suivent
    # l'hélice, et la dernière colonne retombe sur la première, décalée d'un pas.
    fractions = (0.0, 0.09, 0.24, 0.39, 0.5, 0.61, 0.76, 0.91)
    turns = math.ceil(THREAD_TOP / PITCH) + 1
    points, uvs = [], []
    for i in range(COLUMNS + 1):
        a = math.tau * i / COLUMNS
        c, s = math.cos(a), math.sin(a)
        heights = [min(max((m + f + i / COLUMNS) * PITCH, 0.0), THREAD_TOP)
                   for m in range(-1, turns) for f in fractions]
        column = [(shank_radius(a, z), z) for z in heights]
        column = [(0.0, 0.35), (column[0][0] * 0.75, 0.0)] + column  # bout, légèrement creux
        column += [(SHANK_R, 34.0), (SHANK_R, 40.6), (SHANK_R + 0.25, 41.1),
                   (SHANK_R + 0.9, HEAD_Z), (SHANK_R + 0.9, HEAD_Z + 1), (0.0, HEAD_Z + 1)]
        points.append([(r * c, r * s, z) for r, z in column])
        uvs.append([shank_uv(i, min(z, HEAD_Z)) for _, z in column])
    weld(bm, add_grid(bm, layer, points, uvs))


# --- Tête --------------------------------------------------------------------

def hex_outline():
    """Hexagone à angles arrondis, points dans le sens direct, premier point répété à la fin."""
    core = (HEAD_APOTHEM - HEAD_FILLET) / math.cos(math.pi / 6)
    pts = []
    for k in range(6):
        corner = math.pi / 3 * k + math.pi / 6
        arc = [(core * math.cos(corner) + HEAD_FILLET * math.cos(corner + t),
                core * math.sin(corner) + HEAD_FILLET * math.sin(corner + t))
               for t in np.linspace(-math.pi / 6, math.pi / 6, 5)]
        if pts:
            pts += face_points(pts[-1], arc[0])
        pts += arc
    pts += face_points(pts[-1], pts[0])
    return pts + pts[:1]


def face_points(a, b, n=6):
    return [(a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t) for t in np.linspace(0, 1, n + 1)[1:-1]]


def disc_uv(rect, x, y):
    ox, oy, w, h = rect
    half = HEAD_APOTHEM / math.cos(math.pi / 6)
    return uv(ox + w / 2 + x / half * (w / 2 - 1), oy + h / 2 - y / half * (h / 2 - 1))


def add_head(bm, layer):
    points, uvs = [], []
    outline = hex_outline()
    lengths = [0.0]
    for a, b in zip(outline, outline[1:]):
        lengths.append(lengths[-1] + math.dist(a, b))
    sx, sy, sw, sh = UV_SIDE
    top = LENGTH
    for (x, y), run in zip(outline, lengths):
        rho = math.hypot(x, y)
        cx, cy = x / rho, y / rho
        arc_z = top - (rho - HEAD_TOP_R) * math.tan(math.radians(33))  # cône : arcs sur les pans
        low = rho - 0.5
        # (rayon, z, zone d'atlas) ; un rayon doublé change de zone.
        column = [(0, HEAD_Z, "under"), (9.6, HEAD_Z, "under"), (9.8, HEAD_Z + 0.6, "under"),
                  (low, HEAD_Z + 0.6, "under"), (low, HEAD_Z + 0.6, "side"), (rho, HEAD_Z + 1.1, "side"),
                  (rho, arc_z, "side"), (rho, arc_z, "top"), (HEAD_TOP_R, top, "top"),
                  (8.1, top, "top"), (7.4, top - 0.7, "top"), (0, top - 0.7, "top")]
        points.append([(r * cx, r * cy, z) for r, z, _ in column])
        u = sx + sw * run / lengths[-1]
        uvs.append([uv(u, sy + sh - 1 - (sh - 2) * (z - HEAD_Z) / (top - HEAD_Z)) if zone == "side"
                    else disc_uv(UV_TOP if zone == "top" else UV_UNDER, r * cx, r * cy)
                    for r, z, zone in column])
    weld(bm, add_grid(bm, layer, points, uvs))

    # Trois marques radiales en relief dans l'empreinte.
    for k in range(3):
        angle = math.tau * k / 3 + math.pi / 2
        d, n = (math.cos(angle), math.sin(angle)), (-math.sin(angle), math.cos(angle))
        capsule = [(1.3 + 0.55 * math.cos(t), 0.55 * math.sin(t))
                   for t in np.linspace(-math.pi / 2, math.pi / 2, 6)]
        capsule += [(-x, -y) for x, y in capsule]
        pts, tex = [], []
        for u, w in capsule + capsule[:1]:
            row = [(s * u, s * w, z) for s, z in ((0, -1.2), (1, -1.2), (1, -0.45), (0.8, -0.2), (0, -0.2))]
            row = [(d[0] * (4.6 + a) + n[0] * b, d[1] * (4.6 + a) + n[1] * b, top + z) for a, b, z in row]
            pts.append(row)
            tex.append([disc_uv(UV_TOP, p[0], p[1]) for p in row])
        weld(bm, add_grid(bm, layer, pts, tex))


# --- Chiffon -------------------------------------------------------------------

def rag_path():
    """Points de contrôle : (position, sens de la largeur, largeur, épaisseur, plis)."""
    def half_knot(side, y, spin, start):
        """Un brin qui traverse le noeud vers -side en tournant autour de l'autre."""
        keys = []
        for t in np.linspace(0, 1, 7):
            a = math.radians(start + spin * t) + (0 if side > 0 else math.pi)
            pos = (side * (3.4 - 6.8 * t), y + 1.35 * math.cos(a), KNOT_Z + 1.75 * math.sin(a))
            keys.append((pos, (0.15 * side, -math.sin(a), math.cos(a)), 3.9, 1.5, 0.42))
        return keys

    def strand(side, tail):
        """De la tige vers le bout du pan ; side : côté d'où le brin quitte la tige."""
        keys = half_knot(side, -9.6, 300, 30)
        keys += half_knot(-side, -12.2, -300, 150)
        return keys + tail

    right = strand(1, [((7.0, -12.6, 32.4), (0.2, 0.1, 1), 4.6, 1.0, 0.7),
                       ((11.5, -12.8, 30.4), (0.5, 0.2, 0.9), 7.0, 0.7, 0.75),
                       ((15.5, -11.0, 26.0), (0.8, 0.1, 0.6), 8.6, 0.6, 0.6),
                       ((18.0, -9.6, 20.5), (0.95, -0.25, 0.4), 9.2, 0.55, 0.5),
                       ((20.8, -10.6, 15.0), (0.9, 0.2, 0.45), 9.4, 0.55, 0.45),
                       ((24.6, -11.4, 10.4), (0.75, 0.35, 0.6), 9.2, 0.55, 0.4)])
    left = strand(-1, [((-7.0, -12.8, 33.0), (-0.1, 0.1, 1), 4.6, 1.0, 0.7),
                       ((-11.8, -13.2, 32.6), (-0.3, 0.3, 1), 7.2, 0.7, 0.75),
                       ((-16.4, -11.8, 29.4), (-0.6, 0.1, 0.8), 8.8, 0.6, 0.6),
                       ((-20.0, -10.2, 24.6), (-0.8, -0.3, 0.6), 9.2, 0.55, 0.5),
                       ((-23.2, -11.0, 19.8), (-0.75, 0.2, 0.7), 9.0, 0.55, 0.4)])
    wrap = []
    for t in np.linspace(0, 1, 27):
        a = math.radians(-52 + 644 * t)  # presque deux tours, du brin droit au brin gauche
        r = 7.15 + 0.6 * t
        z = KNOT_Z - 1.0 + 2.2 * t + 0.5 * math.sin(2 * a)
        pinch = min(t, 1 - t, 0.12) / 0.12
        wrap.append(((r * math.cos(a), r * math.sin(a), z), (0, 0, 1),
                     4.4 + 3.0 * pinch, 1.1 - 0.3 * pinch, 0.32))
    return right[::-1] + wrap + left


def smooth_path(keys, step):
    """Catmull-Rom sur toutes les grandeurs, rééchantillonnée à pas constant."""
    data = np.array([[*p, *(np.array(w) / np.linalg.norm(w)), width, thick, fold]
                     for p, w, width, thick, fold in keys])
    for i in range(1, len(data)):  # largeur sans demi-tour brutal
        if data[i, 3:6] @ data[i - 1, 3:6] < 0:
            data[i:, 3:6] *= -1
    padded = np.vstack([2 * data[0] - data[1], data, 2 * data[-1] - data[-2]])
    dense = []
    for p0, p1, p2, p3 in zip(padded, padded[1:], padded[2:], padded[3:]):
        for t in np.linspace(0, 1, 16, endpoint=False):
            dense.append(0.5 * (2 * p1 + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t
                                + (3 * p1 - p0 - 3 * p2 + p3) * t ** 3))
    dense = np.array(dense + [data[-1]])
    run = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(dense[:, :3], axis=0), axis=1))])
    at = np.linspace(0, run[-1], round(run[-1] / step) + 1)
    return at, np.stack([np.interp(at, run, dense[:, c]) for c in range(dense.shape[1])], axis=1)


def add_rag(bm, layer, rng):
    run, path = smooth_path(rag_path(), 0.8)
    pos = path[:, :3]
    tangent = np.gradient(pos, axis=0)
    tangent /= np.linalg.norm(tangent, axis=1)[:, None]
    across = path[:, 3:6] - tangent * np.sum(path[:, 3:6] * tangent, axis=1)[:, None]
    across /= np.linalg.norm(across, axis=1)[:, None]
    normal = np.cross(tangent, across)

    n = 13
    us = np.linspace(-1, 1, n)
    jitter = np.interp(run, np.linspace(0, run[-1], 90), rng.uniform(-1, 1, 90))
    jitter2 = np.interp(run, np.linspace(0, run[-1], 90), rng.uniform(-1, 1, 90))
    fray = rng.uniform(-1.3, 0.5, (2, n))
    cx, cy, cw, ch = UV_CLOTH
    points, uvs, ends = [], [], {}
    last = len(run) - 1
    for i in range(last + 1):
        width, thick, fold = path[i, 6:]
        sheet = []
        for k, u in enumerate(us):
            edge = jitter[i] if u < 0 else jitter2[i]
            side = u * width / 2 * (1 + 0.1 * edge * abs(u))
            lift = fold * (0.7 * math.sin(4.6 * u + 0.11 * run[i] + jitter[i] * 0.5)
                           + 0.45 * math.sin(8.3 * u - 0.17 * run[i] + 1.3))
            p = pos[i] + across[i] * side + normal[i] * lift
            if i in (0, last):  # coupe déchirée
                p = p + tangent[i] * fray[int(i > 0), k] * (1 if i else -1)
            sheet.append(p)
        half = [thick / 2 * (1 - 0.65 * abs(u) ** 6) for u in us]
        front = [p + normal[i] * h for p, h in zip(sheet, half)]
        back = [p - normal[i] * h for p, h in zip(sheet, half)]
        points.append([Vector(p) for p in front + back[::-1] + front[:1]])
        px = cx + cw * run[i] / CLOTH_MM
        rows = [1 + (ch / 2 - 2) * (u + 1) / 2 for u in us]
        tex = [uv(px, cy + r) for r in rows] + [uv(px, cy + ch - r) for r in rows[::-1]]
        uvs.append(tex + [uv(px, cy + 0.5)])
        if i in (0, last):
            ends[i] = (sheet, front, back, tex)
    verts = add_grid(bm, layer, points, uvs)
    for _, front, back, tex in ends.values():
        verts += add_grid(bm, layer, [[Vector(p) for p in front], [Vector(p) for p in back]],
                          [tex[:n], tex[:n]])
    weld(bm, verts)

    # Fils défaits : tubes à trois côtés, effilés, le long des deux coupes.
    for i, (sheet, _, _, _) in ends.items():
        out = tangent[i] * (1 if i else -1)
        for _ in range(13):
            f = rng.uniform(0, n - 1.001)
            base = sheet[int(f)] * (1 - f % 1) + sheet[int(f) + 1] * (f % 1) - out * 0.8
            length = rng.uniform(2.2, 5.5)
            bend = across[i] * rng.uniform(-0.6, 0.6) + normal[i] * rng.uniform(-0.6, 0.6) + np.array([0, 0, -0.35])
            rings, tex = [], []
            for t, r in ((0, 0), (0, 0.17), (0.35, 0.16), (0.7, 0.13), (1, 0.08), (1, 0)):
                c = base + out * length * t + bend * length * t * t
                rings.append([Vector(c + r * (math.cos(a) * across[i] + math.sin(a) * normal[i]))
                              for a in np.linspace(0, math.tau, 4)])
                tex.append([uv(cx + 20 + 14 * t, cy + 8 + q) for q in range(4)])
            weld(bm, add_grid(bm, layer, rings, tex))


# --- Maillage ------------------------------------------------------------------

def make_bolt(material):
    bm = bmesh.new()
    layer = bm.loops.layers.uv.new("UVMap")
    add_shank(bm, layer)
    add_head(bm, layer)
    bolt_z = [v.co.z for v in bm.verts]
    add_rag(bm, layer, np.random.default_rng(SEED))

    errors = []
    if abs(min(bolt_z)) > 1e-3 or abs(max(bolt_z) - LENGTH) > 1e-3:
        errors.append(f"longueur du boulon : {min(bolt_z):.3f} à {max(bolt_z):.3f} mm")
    if min(v.co.z for v in bm.verts) < -1e-3:
        errors.append("chiffon sous le sol")
    bad = sum(1 for e in bm.edges if not e.is_manifold or not e.is_contiguous)
    if bad:
        errors.append(f"{bad} arêtes ouvertes ou à normales incohérentes")
    if any(not v.link_faces for v in bm.verts):
        errors.append("sommets isolés")
    if bm.calc_volume(signed=True) <= 0:
        errors.append("normales vers l'intérieur")

    bmesh.ops.triangulate(bm, faces=bm.faces)
    bmesh.ops.scale(bm, vec=(0.001,) * 3, verts=bm.verts)
    mesh = bpy.data.meshes.new(NAME)
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(material)
    mesh.shade_smooth()
    mesh.set_sharp_from_angle(angle=SHARP_ANGLE)
    obj = bpy.data.objects.new(hc.asset_name("static_mesh", NAME), mesh)
    mesh.name = obj.name
    bpy.context.collection.objects.link(obj)

    if not hc.transforms_applied(obj) or not hc.origin_on_ground(obj):
        errors.append("transformations non appliquées ou origine hors du sol")
    uvs = np.empty(len(mesh.loops) * 2, dtype=np.float32)
    mesh.uv_layers[0].data.foreach_get("uv", uvs)
    if uvs[1::2].min() < 0 or uvs[1::2].max() > 1 or not np.isfinite(uvs).all():
        errors.append("UV hors de l'atlas")
    return obj, errors


# --- Texture -------------------------------------------------------------------

def noise(rng, h, w, fy, fx):
    """Bruit de valeur lissé sur un réseau fx x fy qui boucle."""
    grid = rng.random((fy, fx))

    def axis(size, freq):
        c = np.arange(size) * freq / size
        i = np.floor(c).astype(int)
        t = c - i
        return i % freq, (i + 1) % freq, t * t * (3 - 2 * t)

    y0, y1, ty = axis(h, fy)
    x0, x1, tx = axis(w, fx)
    top = grid[y0][:, x0] * (1 - tx) + grid[y0][:, x1] * tx
    low = grid[y1][:, x0] * (1 - tx) + grid[y1][:, x1] * tx
    return top * (1 - ty[:, None]) + low * ty[:, None]


def fbm(rng, h, w, fy, fx, octaves=4):
    total = sum(0.5 ** o * noise(rng, h, w, fy * 2 ** o, fx * 2 ** o) for o in range(octaves))
    lo, hi = np.percentile(total, [1, 99])
    return np.clip((total - lo) / (hi - lo), 0, 1)


def ramp(keys, n):
    keys = np.array(keys, dtype=np.float64)
    pos = np.linspace(0, len(keys) - 1, n)
    return np.stack([np.interp(pos, np.arange(len(keys)), keys[:, c]) for c in range(3)], axis=1)


STEEL, RUST, CLOTH = 0, 1, 2
RAMPS = (
    ramp([(26, 25, 27), (58, 57, 59), (96, 95, 94), (138, 136, 130), (186, 182, 170)], 16),
    ramp([(42, 24, 17), (84, 46, 27), (128, 74, 40)], 6),
    ramp([(62, 50, 38), (116, 99, 76), (164, 147, 118), (204, 190, 160)], 10),
)


def make_texture():
    """Atlas RGB uint8 : valeur 0 à 1 et rampe de couleurs par pixel, puis tramage."""
    rng = np.random.default_rng(SEED)
    value = np.zeros((TEX_SIZE, TEX_SIZE))
    kind = np.zeros((TEX_SIZE, TEX_SIZE), dtype=int)

    def put(rect, val, rust=None):
        x, y, w, h = rect
        value[y:y + h, x:x + w] = val
        if rust is not None:
            kind[y:y + h, x:x + w] = np.where(rust, RUST, STEEL)

    def metal(h, w, fy, fx):
        """Acier terni : grandes taches, grain, rayures ; et carte des dépôts de rouille."""
        base = 0.24 + 0.3 * fbm(rng, h, w, fy, fx) + 0.12 * rng.random((h, w))
        scratches = noise(rng, h, w, h, max(fx, 4)) > 0.95
        return base + 0.16 * scratches, fbm(rng, h, w, fy * 2, fx * 2)

    # Tige : fond du filet encrassé et rouillé, crêtes polies ; le même calcul que le maillage.
    x, y, w, h = UV_SHANK
    z = ((h - 0.5 - (np.arange(h) + 0.5)) / (h - 1) * HEAD_Z)[:, None]
    turn = ((np.arange(w) + 0.5) / w)[None, :]
    height = thread_height(z / PITCH - turn)
    fade = np.clip((THREAD_TOP - z) / (1.4 * PITCH), 0, 1)
    val, stain = metal(h, w, 4, 4)
    val = val + fade * (0.34 * (height > 0.95) - 0.2 * (1 - height)) + 0.1 * (1 - fade)
    val = np.where(z > HEAD_Z - 1.6, val * 0.6, val)
    rust = stain > 0.78 - 0.3 * fade * (1 - height)
    put(UV_SHANK, np.where(rust, val + 0.12, val), rust)

    # Pans de la tête : arêtes verticales (tous les sixièmes) et bords usés.
    x, y, w, h = UV_SIDE
    val, stain = metal(h, w, 2, 12)
    corner = np.abs(((np.arange(w) + 0.5) / w * 6 - 0.08 + 0.5) % 1.0 - 0.5)[None, :]
    rim = np.minimum(np.arange(h), h - 1 - np.arange(h))[:, None]
    wear = np.maximum(np.clip(1 - corner / 0.08, 0, 1), np.clip(1 - rim / 4, 0, 1))
    val = val + 0.05 + 0.34 * wear * (0.5 + 0.5 * noise(rng, h, w, 8, 64))
    rust = (stain > 0.72) & (wear < 0.6)
    put(UV_SIDE, np.where(rust, val + 0.1, val), rust)

    # Dessus et dessous : cercles d'usinage, fond d'empreinte sale, couronne polie.
    for rect in (UV_TOP, UV_UNDER):
        x, y, w, h = rect
        half = HEAD_APOTHEM / math.cos(math.pi / 6)
        dx = (np.arange(w) + 0.5 - w / 2) / (w / 2 - 1) * half
        dy = (np.arange(h) + 0.5 - h / 2) / (h / 2 - 1) * half
        r = np.hypot(dx[None, :], dy[:, None])
        val, stain = metal(h, w, 4, 4)
        val = val + 0.05 * np.sin(r * 7)
        if rect == UV_TOP:
            groove = np.exp(-((r - 7.2) / 0.55) ** 2)
            val = val + 0.2 * ((r > 8.2) & (r < 10.2)) - 0.3 * groove
            rust = stain > 0.76 - 0.35 * groove
            for k in range(3):  # sommet des marques poli
                a = math.tau * k / 3 + math.pi / 2
                along = dx[None, :] * math.cos(a) - dy[:, None] * math.sin(a) - 4.6
                over = -dx[None, :] * math.sin(a) - dy[:, None] * math.cos(a)
                mark = (np.abs(along) < 1.6) & (np.abs(over) < 0.45)
                val, rust = np.where(mark, 0.8, val), rust & ~mark
        else:
            val, rust = val * 0.75, stain > 0.66
        put(rect, np.where(rust, val + 0.12, val), rust)

    # Toile : armure croisée, fils inégaux, taches de graisse, liserés effilochés plus sombres.
    x, y, w, h = UV_CLOTH
    yy, xx = np.mgrid[0:h, 0:w]
    weave = np.where((xx // 2 + yy // 2) % 2 == 0, 0.07, -0.07)
    threads = 0.1 * (rng.random((h, 1)) - 0.5) + 0.1 * (rng.random((1, w)) - 0.5)
    dirt = fbm(rng, h, w, 2, 8)
    edge = np.minimum(yy % (h // 2), h // 2 - 1 - yy % (h // 2))
    val = 0.95 - 0.55 * dirt ** 1.5 + weave + threads - 0.14 * (edge < 2)
    val = val - 0.3 * (fbm(rng, h, w, 3, 12, 3) > 0.86)
    put(UV_CLOTH, val)
    kind[y:y + h, x:x + w] = CLOTH

    bayer = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]])
    threshold = (np.tile(bayer, (TEX_SIZE // 4, TEX_SIZE // 4)) + 0.5) / 16
    out = np.zeros((TEX_SIZE, TEX_SIZE, 3), dtype=np.uint8)
    for k, colors in enumerate(RAMPS):
        n = len(colors)
        index = np.clip(np.floor(value * (n - 1) + threshold), 0, n - 1).astype(int)
        mask = kind == k
        out[mask] = colors.round().astype(np.uint8)[index[mask]]
    return out


# --- Images --------------------------------------------------------------------

def save_png(path, rgb):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    h, w, _ = rgb.shape
    img = bpy.data.images.new(os.path.basename(path), w, h, alpha=False)
    rgba = np.concatenate([rgb, np.full((h, w, 1), 255, np.uint8)], axis=2)
    img.pixels.foreach_set((np.flipud(rgba).astype(np.float32) / 255).ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def load_png(path):
    img = bpy.data.images.load(path, check_existing=False)
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    bpy.data.images.remove(img)
    return np.flipud(np.round(px.reshape(h, w, 4) * 255).astype(np.uint8))[:, :, :3]


def bolt_material():
    mat = bpy.data.materials.new(hc.asset_name("material", NAME))
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(OUT_TEX)
    tex.interpolation = "Closest"
    bsdf = nodes["Principled BSDF"]
    bsdf.inputs["Roughness"].default_value = 0.6
    bsdf.inputs["Metallic"].default_value = 0.25
    links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    return mat


# --- Aperçu --------------------------------------------------------------------

def render_preview(material):
    """Relit le FBX exporté : boulon entier, puis gros plan sur le filetage et le noeud."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=OUT_FBX)
    bolt = next(o for o in bpy.data.objects if o not in before and o.type == "MESH")
    bolt.data.materials.clear()
    bolt.data.materials.append(material)

    scene = bpy.context.scene
    world = bpy.data.worlds.new("World")
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.03, 0.035, 0.045, 1)
    scene.world = world
    for name, energy, rot, color in (("Key", 4.5, (66, 0, -22), (1, 0.93, 0.82)),
                                     ("Fill", 0.9, (70, 0, 55), (0.75, 0.85, 1)),
                                     ("Rim", 3.0, (-60, 0, 25), (0.8, 0.9, 1))):
        light = bpy.data.objects.new(name, bpy.data.lights.new(name, "SUN"))
        light.data.energy = energy
        light.data.color = color
        light.rotation_euler = [math.radians(a) for a in rot]
        scene.collection.objects.link(light)

    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    cam.data.clip_start = 0.001
    cam.data.lens = 85
    scene.collection.objects.link(cam)
    scene.camera = cam
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 24
    scene.view_settings.view_transform = "Standard"
    scene.render.resolution_x = scene.render.resolution_y = 1000
    scene.render.image_settings.file_format = "PNG"

    views = []
    for label, target, distance, yaw, pitch in (("entier", (0.001, -0.004, 0.026), 0.155, 14, 24),
                                                ("gros_plan", (0, -0.004, 0.024), 0.095, -20, 10)):
        yaw, pitch = math.radians(yaw), math.radians(pitch)
        direction = Vector((math.sin(yaw) * math.cos(pitch), -math.cos(yaw) * math.cos(pitch), math.sin(pitch)))
        cam.location = Vector(target) + direction * distance
        cam.rotation_euler = (-direction).to_track_quat("-Z", "Y").to_euler()
        path = os.path.join(bpy.app.tempdir, f"bolt_{label}.png")
        scene.render.filepath = path
        bpy.ops.render.render(write_still=True)
        views.append(load_png(path))
    save_png(PREVIEW, np.concatenate(views, axis=1))


def main():
    hc.new_scene()

    texture = make_texture()
    save_png(OUT_TEX, texture)
    errors = []
    back = load_png(OUT_TEX)
    if back.shape != (TEX_SIZE, TEX_SIZE, 3) or not np.array_equal(back, texture):
        errors.append("texture : relecture différente")
    colors = len(np.unique(back.reshape(-1, 3), axis=0))
    if colors > COLORS:
        errors.append(f"texture : {colors} couleurs > {COLORS}")

    material = bolt_material()
    bolt, bolt_errors = make_bolt(material)
    errors += bolt_errors
    size = bolt.dimensions * 1000
    print(f"{bolt.name} : {len(bolt.data.polygons)} triangles, {size.x:.1f} x {size.y:.1f} x {size.z:.1f} mm "
          f"chiffon compris, texture {colors} couleurs")
    if errors:
        raise RuntimeError("Contrôles échoués :\n" + "\n".join(errors))

    hc.export_fbx(OUT_FBX, [bolt])
    bpy.data.objects.remove(bolt, do_unlink=True)
    render_preview(material)
    print(f"Aperçu : {PREVIEW}")


main()

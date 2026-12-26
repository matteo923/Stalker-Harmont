"""Génère la pancarte russe du trailer : planches clouées et mot cyrillique en relief.

- mot lu dans Blender/Source/trailer_title_ru.txt (une ligne, UTF-8 ; fichier absent : créé avec « ОБОЧИНА ») ;
- lettres tirées de la police par défaut de Blender, sinon du premier .ttf de Blender/Source/Fonts/
  qui les dessine toutes ; arrêt si une lettre est vide ou remplacée par le carré « glyphe absent » ;
- quatre planches, deux traverses au dos, clous, deux anneaux d'attache ; 800 triangles au plus ;
- atlas 256 x 256, 32 couleurs, tramage Bayer 4 x 4, graine fixe : bois, peinture écaillée, bois de bout,
  métal, raccordable en U ; filtre Point (Closest ici, imposé dans Unity par HarmontAssetPostprocessor) ;
- pivot au centre du panneau de planches, avant en -Y.

Sorties :
- Assets/_Project/Art/Models/SM_SignRu.fbx
- Assets/_Project/Art/Textures/T_SignRu.png
- Blender/Source/sign_preview.png : face (en haut) et trois quarts (en bas), depuis le FBX relu.

Exécution (échec = message « ERREUR » et code de sortie 1) :
    blender --background --factory-startup --python-exit-code 1 --python gen_trailer_sign.py
"""

import glob
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Vector
from mathutils.geometry import tessellate_polygon

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import harmont_common as hc  # noqa: E402

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SOURCE = os.path.join(ROOT, "Blender", "Source")
WORD_FILE = os.path.join(SOURCE, "trailer_title_ru.txt")
FONTS = os.path.join(SOURCE, "Fonts")
PREVIEW = os.path.join(SOURCE, "sign_preview.png")
OUT_FBX = os.path.join(ROOT, "Assets", "_Project", "Art", "Models", "SM_SignRu.fbx")
OUT_TEX = os.path.join(ROOT, "Assets", "_Project", "Art", "Textures", "T_SignRu.png")

NAME = "SignRu"
DEFAULT_WORD = "ОБОЧИНА"
TRIS_MAX = 800
SEED = 1972

# Dimensions en mètres.
CAP_HEIGHT = 0.28      # hauteur du « Н »
LETTER_GAP = 0.05
WORD_SPACE = 0.14
LETTER_DEPTH = 0.026   # dont LETTER_SINK dans la planche
LETTER_SINK = 0.005
BOLD = 0.018           # graisse ajoutée au contour, en corps de police
SIMPLIFY = 0.0015      # écart maximal des sommets retirés du contour
PLANKS = 4
PLANK_HEIGHT = 0.125
PLANK_GAP = 0.006
PLANK_DEPTH = 0.026
SIDE_MARGIN = 0.15     # planche de part et d'autre du mot : traverses, clous et anneaux
BATTEN = (0.075, 0.022)
RING = (0.042, 0.007)  # rayon, demi-épaisseur

# Atlas : première ligne (depuis le haut) et hauteur de chaque zone, en pixels.
TEX_SIZE = 256
TEXELS_PER_M = 256
COLORS = 32
WOOD, PAINT, END_GRAIN, METAL = (0, 128), (128, 80), (208, 16), (224, 32)
PLANK_ROWS = WOOD[1] // PLANKS


class SignError(Exception):
    """Erreur attendue, affichée sans trace."""


# --- Mot et contours des lettres ---------------------------------------------

def read_word():
    """Première ligne du fichier, en capitales ; crée le fichier par défaut s'il manque."""
    if not os.path.exists(WORD_FILE):
        os.makedirs(SOURCE, exist_ok=True)
        with open(WORD_FILE, "w", encoding="utf-8", newline="\n") as f:
            f.write(DEFAULT_WORD + "\n")
    try:
        with open(WORD_FILE, encoding="utf-8-sig") as f:
            word = f.readline().strip().upper()
    except UnicodeDecodeError:
        raise SignError(f"{WORD_FILE} n'est pas en UTF-8") from None
    if not word:
        raise SignError(f"{WORD_FILE} : mot vide")
    return word


def signed_area(loop):
    return 0.5 * sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(loop, loop[1:] + loop[:1]))


def glyph_loops(font, char, offset=0.0):
    """Contours orientés d'un caractère (extérieurs directs, trous à rebours), corps 1 ; [] si vide."""
    curve = bpy.data.curves.new("glyph", "FONT")
    if font:
        curve.font = font
    curve.body = char
    curve.resolution_u = 1
    curve.offset = offset
    obj = bpy.data.objects.new("glyph", curve)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.update()
    bm = bmesh.new()
    bm.from_mesh(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh())
    bpy.data.objects.remove(obj, do_unlink=True)
    bpy.data.curves.remove(curve)

    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    following = {}
    for face in bm.faces:
        for corner in face.loops:
            if corner.edge.is_boundary:
                a, b = corner.vert, corner.link_loop_next.vert
                if face.normal.z < 0:
                    a, b = b, a
                if a in following:
                    raise SignError(f"lettre « {char} » : contour qui se touche")
                following[a] = b
    loops = []
    while following:
        vert = next(iter(following))
        loop = []
        while vert in following:
            loop.append((vert.co.x, vert.co.y))
            vert = following.pop(vert)
        loops.append(loop)
    bm.free()
    return loops


def pick_font(word):
    """Première police qui dessine toutes les lettres (None : police par défaut de Blender)."""
    letters = sorted(set(word) - {" "})
    problems = []
    for path in [None] + sorted(glob.glob(os.path.join(FONTS, "*.ttf"))):
        font = bpy.data.fonts.load(path) if path else None
        # Un caractère absent n'est pas vide : la police dessine un carré, celui d'un code non attribué.
        absent = glyph_loops(font, "\U0010fffd")
        missing = [c for c in letters if glyph_loops(font, c) in ([], absent)]
        label = os.path.basename(path) if path else "police par défaut de Blender"
        if not missing:
            return font, label
        problems.append(f"{label} : aucune géométrie pour " + ", ".join(f"« {c} » (U+{ord(c):04X})" for c in missing))
    raise SignError("lettres non dessinées\n  " + "\n  ".join(problems)
                    + f"\n  Corriger {WORD_FILE} ou poser un .ttf complet dans {FONTS}")


def simplify(loop):
    """Retire un à un les sommets presque alignés avec leurs voisins."""
    loop = list(loop)
    while len(loop) > 3:
        def gap(i):
            a, p, b = Vector(loop[i - 1]), Vector(loop[i]), Vector(loop[(i + 1) % len(loop)])
            side = b - a
            return abs(side.cross(p - a)) / max(side.length, 1e-9)
        i = min(range(len(loop)), key=gap)
        if gap(i) > SIMPLIFY:
            break
        loop.pop(i)
    return loop


def layout(word, font):
    """Contours en mètres, ligne de base à z = 0 : [(caractère, contours, x)], largeur totale."""
    cap = max(p[1] for loop in glyph_loops(font, "Н", BOLD) for p in loop)
    scale = CAP_HEIGHT / cap
    placed, x = [], 0.0
    for char in word:
        if char == " ":
            x += WORD_SPACE
            continue
        loops = [simplify([(px * scale, pz * scale) for px, pz in loop])
                 for loop in glyph_loops(font, char, BOLD)]
        left = min(p[0] for loop in loops for p in loop)
        loops = [[(px - left, pz) for px, pz in loop] for loop in loops]
        placed.append((char, loops, x))
        x += max(p[0] for loop in loops for p in loop) + LETTER_GAP
    return placed, x - LETTER_GAP


# --- Maillage ----------------------------------------------------------------

def zone_uv(zone, u_m, v_m, density=TEXELS_PER_M):
    """UV d'un point donné en mètres depuis le bas d'une zone, sans déborder sur la voisine."""
    top, rows = zone
    row = min(max(v_m * density, 0.5), rows - 0.5)
    return u_m * density / TEX_SIZE, 1 - (top + rows - row) / TEX_SIZE


def add_face(bm, uv_layer, verts, uvs):
    face = bm.faces.new(verts)
    for corner, uv in zip(face.loops, uvs):
        corner[uv_layer].uv = uv


def inside(point, loop):
    x, z = point
    crossings = [a[0] + (b[0] - a[0]) * (z - a[1]) / (b[1] - a[1])
                 for a, b in zip(loop, loop[1:] + loop[:1]) if (a[1] > z) != (b[1] > z)]
    return sum(c > x for c in crossings) % 2 == 1


def triangulate(loops):
    """Triangles (indices dans les contours mis bout à bout), morceau par morceau : Ё, Й et Ы en ont plusieurs."""
    starts = [sum(len(loop) for loop in loops[:i]) for i in range(len(loops))]
    triangles = []
    for i, outer in enumerate(loops):
        if signed_area(outer) < 0:
            continue
        part = [i] + [j for j, hole in enumerate(loops) if signed_area(hole) < 0 and inside(hole[0], outer)]
        ids = [starts[j] + k for j in part for k in range(len(loops[j]))]
        filled = tessellate_polygon([[Vector((x, z, 0)) for x, z in loops[j]] for j in part])
        triangles += [[ids[k] for k in tri] for tri in filled]
    return triangles


def add_prism(bm, uv_layer, loops, front_y, back_y, face_uv, side_uv, place=lambda p: p, back=True):
    """Extrude des contours (x, z) entre deux profondeurs ; place : déplacement final d'un point."""
    flat = [p for loop in loops for p in loop]
    points = [place(p) for p in flat]
    front = [bm.verts.new((x, front_y, z)) for x, z in points]
    rear = [bm.verts.new((x, back_y, z)) for x, z in points]
    area = 0.0
    for tri in triangulate(loops):
        tri_area = signed_area([flat[i] for i in tri])
        if tri_area < 0:
            tri = tri[::-1]
        area += abs(tri_area)
        add_face(bm, uv_layer, [front[i] for i in tri], [face_uv(*flat[i]) for i in tri])
        if back:
            add_face(bm, uv_layer, [rear[i] for i in reversed(tri)], [face_uv(*flat[i]) for i in reversed(tri)])
    if abs(area - sum(signed_area(loop) for loop in loops)) > 1e-5:
        raise SignError("contour mal rempli")

    start = 0
    for loop in loops:
        n = len(loop)
        for i in range(n):
            a, b = start + i, start + (i + 1) % n
            pa, pb = flat[a], flat[b]
            depth = back_y - front_y
            quad = [(front[b], side_uv(pa, pb, pb, 0)), (front[a], side_uv(pa, pb, pa, 0)),
                    (rear[a], side_uv(pa, pb, pa, depth)), (rear[b], side_uv(pa, pb, pb, depth))]
            for ids in ((0, 1, 2), (0, 2, 3)):
                add_face(bm, uv_layer, [quad[k][0] for k in ids], [quad[k][1] for k in ids])
        start += n


def rectangle(x0, z0, x1, z1):
    return [(x0, z0), (x1, z0), (x1, z1), (x0, z1)]


def tilted(cx, cz, angle):
    c, s = math.cos(angle), math.sin(angle)
    return lambda p: (cx + (p[0] - cx) * c - (p[1] - cz) * s, cz + (p[0] - cx) * s + (p[1] - cz) * c)


def add_plank(bm, uv_layer, rng, index, width):
    """Planche de longueur inégale, un coin cassé à chaque bout, légèrement de travers."""
    pitch = PLANK_HEIGHT + PLANK_GAP
    z0 = (index - PLANKS / 2) * pitch + PLANK_GAP / 2
    z1 = z0 + PLANK_HEIGHT
    x0, x1 = -width / 2 + rng.uniform(0, 0.035), width / 2 - rng.uniform(0, 0.035)
    cut_x, cut_z = rng.uniform(0.012, 0.035, 2), rng.uniform(0.03, 0.08, 2)
    outline = [(x0, z0), (x1, z0), (x1, z1 - cut_z[1]), (x1 - cut_x[1], z1), (x0, z1)]
    if index % 2:
        outline = [(x0 + cut_x[0], z0), (x1, z0), (x1, z1 - cut_z[1]), (x1 - cut_x[1], z1), (x0, z1), (x0, z0 + cut_z[0])]
    shift = rng.random()
    row_zone = (WOOD[0] + index * PLANK_ROWS, PLANK_ROWS)

    def face_uv(x, z):
        return zone_uv(row_zone, x + shift, z - z0)

    def side_uv(a, b, p, depth):
        if abs(b[1] - a[1]) > abs(b[0] - a[0]):
            return zone_uv(END_GRAIN, p[1] + shift, depth)
        return zone_uv(row_zone, p[0] + shift, 0.04 + depth)

    y = rng.uniform(-0.002, 0.002)
    place = tilted(0, (z0 + z1) / 2, math.radians(rng.uniform(-0.12, 0.12)))
    add_prism(bm, uv_layer, [outline], y - PLANK_DEPTH / 2, y + PLANK_DEPTH / 2, face_uv, side_uv, place)
    return (z0 + z1) / 2


def add_batten(bm, uv_layer, x, height):
    w, depth = BATTEN
    zone = (WOOD[0] + PLANK_ROWS, PLANK_ROWS)
    y = PLANK_DEPTH / 2 - 0.002
    add_prism(bm, uv_layer, [rectangle(x - w / 2, -height / 2 + 0.02, x + w / 2, height / 2 - 0.02)], y, y + depth,
              lambda px, pz: zone_uv(zone, pz + x, px - x + w / 2 + 0.02),
              lambda a, b, p, d: zone_uv(END_GRAIN if a[1] == b[1] else zone, p[0] if a[1] == b[1] else p[1], d))


def add_nail(bm, uv_layer, x, z, angle):
    """Tête de clou : pyramide basse posée sur la planche."""
    y = -PLANK_DEPTH / 2
    r, sides = 0.015, 6
    base = [(math.cos(angle + k * math.tau / sides) * r, math.sin(angle + k * math.tau / sides) * r)
            for k in range(sides)]
    verts = [bm.verts.new((x + dx, y + 0.003, z + dz)) for dx, dz in base]
    tip = bm.verts.new((x, y - 0.007, z))
    for k in range(sides):
        add_face(bm, uv_layer, [verts[k], verts[(k + 1) % sides], tip],
                 [zone_uv(METAL, x + p[0], 0.06 + p[1]) for p in (base[k], base[(k + 1) % sides], (0, 0))])


def add_ring(bm, uv_layer, x, top):
    """Patte de métal repliée sur le chant supérieur et anneau vertical pris dedans."""
    radius, thick = RING

    def metal(px, pz):
        return zone_uv(METAL, px, pz - top + 0.06)

    add_prism(bm, uv_layer, [rectangle(x - 0.018, top - 0.05, x + 0.018, top + 0.024)],
              -PLANK_DEPTH / 2 - 0.006, PLANK_DEPTH / 2 + 0.006, metal,
              lambda a, b, p, d: zone_uv(METAL, p[0] + p[1], 0.03 + d))
    major, minor = 8, 3
    center = top + 0.012 + radius
    grid = []
    for i in range(major):
        a = 2 * math.pi * (i + 0.5) / major
        ring = []
        for j in range(minor):
            b = 2 * math.pi * j / minor
            r = radius + thick * math.cos(b)
            ring.append(bm.verts.new((x + r * math.cos(a), thick * math.sin(b), center + r * math.sin(a))))
        grid.append(ring)
    for i in range(major):
        for j in range(minor):
            i1, j1 = (i + 1) % major, (j + 1) % minor
            quad = [(grid[i][j], (i, j)), (grid[i][j1], (i, j + 1)), (grid[i1][j1], (i + 1, j + 1)), (grid[i1][j], (i + 1, j))]
            for ids in ((0, 1, 2), (0, 2, 3)):
                add_face(bm, uv_layer, [quad[k][0] for k in ids],
                         [zone_uv(METAL, quad[k][1][0] * 0.033, 0.02 + quad[k][1][1] * 0.014) for k in ids])


def add_letter(bm, uv_layer, rng, loops, x):
    """Lettre découpée, peinte, un peu de travers ; dos ouvert, noyé dans la planche."""
    zs = [p[1] for loop in loops for p in loop]
    low, high = min(zs), max(zs)
    right = max(p[0] for loop in loops for p in loop)
    # Une lettre plus haute que la zone de peinture (Щ, Й, Ё) la remplit à densité réduite.
    density = min(TEXELS_PER_M, (PAINT[1] - 1) / (high - low))
    shift = rng.random()
    tilt = tilted(right / 2, CAP_HEIGHT / 2, math.radians(rng.uniform(-1.6, 1.6)))
    drop = rng.uniform(-0.005, 0.005) - CAP_HEIGHT / 2

    def place(p):
        px, pz = tilt(p)
        return px + x, pz + drop

    back_y = -PLANK_DEPTH / 2 + LETTER_SINK
    add_prism(bm, uv_layer, loops, back_y - LETTER_DEPTH, back_y,
              lambda px, pz: zone_uv(PAINT, px + shift, pz - low, density),
              lambda a, b, p, d: zone_uv(PAINT, p[0] + p[1] + shift, 0.12 + d), place, back=False)


def make_sign(word, font, material):
    rng = np.random.default_rng(SEED)
    placed, text_width = layout(word, font)
    width = text_width + 2 * SIDE_MARGIN
    height = PLANKS * (PLANK_HEIGHT + PLANK_GAP) - PLANK_GAP
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    nail_x = width / 2 - SIDE_MARGIN / 2 - 0.01
    for index in range(PLANKS):
        z = add_plank(bm, uv_layer, rng, index, width)
        for side in (-1, 1):
            for k in (-1, 1):
                # Clous du haut écartés : la patte de l'anneau passe entre les deux.
                add_nail(bm, uv_layer, side * nail_x + k * 0.027 + rng.uniform(-0.004, 0.004),
                         z + k * 0.028 + rng.uniform(-0.006, 0.006), rng.uniform(0, 1.5))
    for side in (-1, 1):
        add_batten(bm, uv_layer, side * nail_x, height)
        add_ring(bm, uv_layer, side * nail_x, height / 2)
    for _, loops, x in placed:
        add_letter(bm, uv_layer, rng, loops, x - text_width / 2)

    mesh = bpy.data.meshes.new(hc.asset_name("static_mesh", NAME))
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(material)
    obj = bpy.data.objects.new(mesh.name, mesh)
    bpy.context.collection.objects.link(obj)

    tris = len(mesh.polygons)
    if tris > TRIS_MAX:
        raise SignError(f"{tris} triangles > {TRIS_MAX} : mot trop long")
    return obj, (width, height)


# --- Texture -----------------------------------------------------------------

def noise(rng, fx, fy):
    """Bruit de valeur lissé sur un réseau fx x fy qui boucle : raccordable."""
    grid = rng.random((fy, fx))

    def axis(freq):
        c = np.arange(TEX_SIZE) * freq / TEX_SIZE
        i = np.floor(c).astype(int)
        t = c - i
        return i % freq, (i + 1) % freq, t * t * (3 - 2 * t)

    y0, y1, ty = axis(fy)
    x0, x1, tx = axis(fx)
    top = grid[y0][:, x0] * (1 - tx) + grid[y0][:, x1] * tx
    low = grid[y1][:, x0] * (1 - tx) + grid[y1][:, x1] * tx
    return top * (1 - ty[:, None]) + low * ty[:, None]


def fbm(rng, fx, fy, octaves):
    """Somme d'octaves périodiques étirée sur [0, 1]."""
    total = sum(0.5 ** o * noise(rng, min(fx * 2 ** o, TEX_SIZE), min(fy * 2 ** o, TEX_SIZE)) for o in range(octaves))
    lo, hi = np.percentile(total, [1, 99])
    return np.clip((total - lo) / (hi - lo), 0, 1)


def ramp(keys, n):
    keys = np.array(keys, dtype=np.float64)
    pos = np.linspace(0, len(keys) - 1, n)
    return np.stack([np.interp(pos, np.arange(len(keys)), keys[:, c]) for c in range(3)], axis=1)


def make_texture():
    """Bois gris-brun veiné, peinture blanche écaillée sur ce bois, bois de bout, métal rouillé : RGB uint8."""
    rng = np.random.default_rng(SEED)
    yy, xx = np.mgrid[0:TEX_SIZE, 0:TEX_SIZE]
    grain = rng.random((TEX_SIZE, TEX_SIZE))

    # Bois : fibres horizontales déviées autour des noeuds, fentes sombres.
    rows = yy.astype(float)
    knots = np.zeros((TEX_SIZE, TEX_SIZE))
    for plank in range(PLANKS):
        cx, cy = rng.uniform(0, TEX_SIZE), plank * PLANK_ROWS + rng.uniform(9, PLANK_ROWS - 9)
        dx = (xx - cx + TEX_SIZE / 2) % TEX_SIZE - TEX_SIZE / 2
        dist = np.hypot(dx / 2.2, yy - cy)
        rows += np.sign(yy - cy) * -5 * np.exp(-(dist / 7) ** 2)
        knots = np.maximum(knots, np.clip(1.4 - dist / 3.2, 0, 1))
    source = fbm(rng, 3, 48, 3)
    fibres = source[np.clip(rows, 0, TEX_SIZE - 1).round().astype(int), xx]
    wood = 0.1 + 0.55 * fibres + 0.25 * fbm(rng, 4, 8, 3) + 0.14 * grain
    wood *= 1 - 0.75 * knots
    wood[fbm(rng, 4, 128, 1) > 0.95] *= 0.3
    edge = yy % PLANK_ROWS
    wood[((edge == 0) | (edge == PLANK_ROWS - 1)) & (yy < WOOD[1])] *= 0.45

    # Peinture : écailles allongées dans le fil du bois, liseré d'ombre, crasse.
    peel = 0.65 * fbm(rng, 10, 24, 4) + 0.35 * fbm(rng, 4, 48, 2)
    paint = 0.55 + 0.35 * fbm(rng, 5, 7, 4) + 0.2 * (grain - 0.5) - 0.25 * (fbm(rng, 6, 40, 2) > 0.9)
    bare = peel > 0.79
    paint[(peel > 0.75) & ~bare] *= 0.5

    end = 0.05 + 0.4 * fbm(rng, 40, 12, 2) + 0.15 * grain
    metal = 0.15 + 0.6 * fbm(rng, 16, 16, 3) + 0.25 * grain

    sizes = (16, 9, 7)
    palette = np.concatenate([
        ramp([(24, 19, 16), (52, 40, 31), (82, 64, 48), (112, 92, 70), (138, 118, 94)], sizes[0]),
        ramp([(112, 108, 96), (176, 172, 156), (226, 223, 208)], sizes[1]),
        ramp([(38, 28, 24), (92, 56, 38), (118, 108, 100)], sizes[2])]).round().astype(np.uint8)

    def rows_of(zone):
        return (yy >= zone[0]) & (yy < zone[0] + zone[1])

    kind = np.where(rows_of(PAINT) & ~bare, 1, np.where(rows_of(METAL), 2, 0))
    value = np.select([kind == 1, kind == 2, rows_of(END_GRAIN)], [paint, metal, end], wood)
    bayer = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]])
    threshold = (np.tile(bayer, (TEX_SIZE // 4, TEX_SIZE // 4)) + 0.5) / 16
    n = np.array(sizes)[kind]
    index = np.clip(np.floor(value * (n - 1) + threshold), 0, n - 1).astype(int)
    return palette[index + np.array([0, sizes[0], sizes[0] + sizes[1]])[kind]]


# --- Images ------------------------------------------------------------------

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


def sign_material():
    mat = bpy.data.materials.new(hc.asset_name("material", NAME))
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(OUT_TEX)
    tex.interpolation = "Closest"
    bsdf = nodes["Principled BSDF"]
    bsdf.inputs["Roughness"].default_value = 0.9
    # Comme dans Unity : faces arrière invisibles, une face à l'envers se voit dans l'aperçu.
    geometry, hidden, mix = (nodes.new(n) for n in
                             ("ShaderNodeNewGeometry", "ShaderNodeBsdfTransparent", "ShaderNodeMixShader"))
    links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    links.new(geometry.outputs["Backfacing"], mix.inputs[0])
    links.new(bsdf.outputs[0], mix.inputs[1])
    links.new(hidden.outputs[0], mix.inputs[2])
    links.new(mix.outputs[0], nodes["Material Output"].inputs["Surface"])
    return mat


# --- Aperçu ------------------------------------------------------------------

def render_preview(material, tris):
    """Relit le FBX exporté, le contrôle et le rend de face puis de trois quarts."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=OUT_FBX)
    meshes = [o for o in bpy.data.objects if o not in before and o.type == "MESH"]
    if len(meshes) != 1 or len(meshes[0].data.polygons) != tris:
        raise SignError("FBX relu différent du maillage exporté")
    sign = meshes[0]
    sign.data.materials.clear()
    sign.data.materials.append(material)
    bpy.context.view_layer.update()

    scene = bpy.context.scene
    world = bpy.data.worlds.new("World")
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.05, 0.055, 0.07, 1)
    scene.world = world
    for name, energy, rot in (("Key", 3.5, (50, 0, -35)), ("Fill", 0.8, (70, 0, 60))):
        light = bpy.data.objects.new(name, bpy.data.lights.new(name, "SUN"))
        light.data.energy = energy
        light.rotation_euler = [math.radians(a) for a in rot]
        scene.collection.objects.link(light)

    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 16
    scene.view_settings.view_transform = "Standard"
    scene.render.resolution_x, scene.render.resolution_y = 1600, 600
    scene.render.image_settings.file_format = "PNG"

    corners = [c for v in sign.bound_box for c in sign.matrix_world @ Vector(v)]
    cam.data.lens = 70
    views = []
    for label, yaw, pitch in (("face", 0, 0), ("trois_quarts", 35, 12)):
        yaw, pitch = math.radians(yaw), math.radians(pitch)
        direction = Vector((math.sin(yaw) * math.cos(pitch), -math.cos(yaw) * math.cos(pitch), math.sin(pitch)))
        cam.rotation_euler = (-direction).to_track_quat("-Z", "Y").to_euler()
        bpy.context.view_layer.update()
        location, _ = cam.camera_fit_coords(bpy.context.evaluated_depsgraph_get(), corners)
        cam.location = location + direction * sign.dimensions.length * 0.12
        path = os.path.join(bpy.app.tempdir, f"sign_{label}.png")
        scene.render.filepath = path
        bpy.ops.render.render(write_still=True)
        views.append(load_png(path))
    save_png(PREVIEW, np.concatenate(views, axis=0))


def main():
    word = read_word()
    hc.new_scene()
    font, font_label = pick_font(word)

    texture = make_texture()
    save_png(OUT_TEX, texture)
    colors = len(np.unique(load_png(OUT_TEX).reshape(-1, 3), axis=0))
    if colors > COLORS:
        raise SignError(f"texture : {colors} couleurs > {COLORS}")

    material = sign_material()
    sign, (width, height) = make_sign(word, font, material)
    tris = len(sign.data.polygons)
    size = sign.dimensions
    print(f"{sign.name} « {word} » ({font_label}) : {tris} triangles, panneau {width:.2f} x {height:.2f} m, "
          f"hors tout {size.x:.2f} x {size.y:.2f} x {size.z:.2f} m, texture {colors} couleurs")

    hc.export_fbx(OUT_FBX, [sign])
    bpy.data.objects.remove(sign, do_unlink=True)
    render_preview(material, tris)
    print(f"Aperçu : {PREVIEW}")


try:
    main()
except SignError as error:
    print(f"ERREUR : {error}", file=sys.stderr, flush=True)
    sys.exit(1)

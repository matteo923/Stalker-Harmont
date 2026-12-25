"""Génère le logo 3D du titre pour le trailer.

- titre lu dans Blender/Source/trailer_title.txt (une ligne ; fichier absent : créé avec « WAYSIDE ») ;
- lettres en polygones droits (GLYPHS : A-Z, 0-9, espace, tiret, apostrophe, point), extrudées sans
  biseau, réunies en un seul maillage fermé par lettre, 400 triangles au plus ;
- texture de rouille raccordable 256 x 256, 32 couleurs, tramage Bayer 4 x 4, graine fixe ;
  filtre Point (Closest ici, imposé dans Unity par HarmontAssetPostprocessor).

Sorties :
- Assets/_Project/Art/Models/SM_TitleLogo.fbx
- Assets/_Project/Art/Textures/T_TitleLogo.png
- Blender/Source/logo_preview.png : face (en haut) et trois quarts (en bas), depuis le FBX relu.

Contrôles (échec = code de sortie 1) : triangles, fermeture, volume, sol, transformations, texture.

Exécution :
    blender --background --factory-startup --python-exit-code 1 --python gen_trailer_logo.py
"""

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
TITLE_FILE = os.path.join(ROOT, "Blender", "Source", "trailer_title.txt")
PREVIEW = os.path.join(ROOT, "Blender", "Source", "logo_preview.png")
OUT_FBX = os.path.join(ROOT, "Assets", "_Project", "Art", "Models", "SM_TitleLogo.fbx")
OUT_TEX = os.path.join(ROOT, "Assets", "_Project", "Art", "Textures", "T_TitleLogo.png")

NAME = "TitleLogo"
DEFAULT_TITLE = "WAYSIDE"
TRIS_MAX = 400
LETTER_HEIGHT = 1.0  # m
DEPTH = 0.28         # m
TEXELS_PER_M = 128   # la texture couvre 2 m

TEX_SIZE = 256
COLORS = 32
SEED = 1986

# --- Lettres -----------------------------------------------------------------
# Unités de dessin : hauteur de capitale 7, trait 1,5. Contour extérieur, puis trous éventuels.

CAP = 7.0
UNIT = LETTER_HEIGHT / CAP
GAP = 0.75         # écart entre deux lettres, au plus près
MAX_TUCK = 1.3     # recouvrement horizontal maximal des lettres en biais (A et Y, par exemple)
SPACE = 3.0


def box(x0, y0, x1, y1):
    return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]


BOWL_TOP = box(1.5, 3.8, 3.5, 5.6)
RING = [(0.9, 0), (4.1, 0), (5, 0.9), (5, 6.1), (4.1, 7), (0.9, 7), (0, 6.1), (0, 0.9)]

GLYPHS = {
    "A": [[(0, 0), (1.6, 0), (2.02, 1.4), (3.98, 1.4), (4.4, 0), (6, 0), (3.9, 7), (2.1, 7)],
          [(2.44, 2.8), (3.56, 2.8), (3, 4.67)]],
    "B": [[(0, 0), (4.1, 0), (5, 0.9), (5, 2.8), (4.3, 3.5), (5, 4.2), (5, 6.1), (4.1, 7), (0, 7)],
          box(1.5, 1.4, 3.5, 2.8), box(1.5, 4.2, 3.5, 5.6)],
    "C": [[(0.9, 0), (4.1, 0), (5, 0.9), (5, 2.3), (3.5, 2.3), (3.5, 1.5), (1.5, 1.5), (1.5, 5.5),
           (3.5, 5.5), (3.5, 4.7), (5, 4.7), (5, 6.1), (4.1, 7), (0.9, 7), (0, 6.1), (0, 0.9)]],
    "D": [[(0, 0), (3.8, 0), (5, 1.2), (5, 5.8), (3.8, 7), (0, 7)],
          [(1.5, 1.5), (3.1, 1.5), (3.5, 1.9), (3.5, 5.1), (3.1, 5.5), (1.5, 5.5)]],
    "E": [[(0, 0), (4.6, 0), (4.6, 1.5), (1.5, 1.5), (1.5, 2.75), (4, 2.75), (4, 4.25), (1.5, 4.25),
           (1.5, 5.5), (4.6, 5.5), (4.6, 7), (0, 7)]],
    "F": [[(0, 0), (1.5, 0), (1.5, 2.6), (4, 2.6), (4, 4.1), (1.5, 4.1), (1.5, 5.5), (4.6, 5.5),
           (4.6, 7), (0, 7)]],
    "G": [[(0.9, 0), (5, 0), (5, 3.8), (2.7, 3.8), (2.7, 2.5), (3.5, 2.5), (3.5, 1.5), (1.5, 1.5),
           (1.5, 5.5), (5, 5.5), (5, 6.1), (4.1, 7), (0.9, 7), (0, 6.1), (0, 0.9)]],
    "H": [[(0, 0), (1.5, 0), (1.5, 2.75), (3.5, 2.75), (3.5, 0), (5, 0), (5, 7), (3.5, 7),
           (3.5, 4.25), (1.5, 4.25), (1.5, 7), (0, 7)]],
    "I": [box(0, 0, 1.5, 7)],
    "J": [[(0.9, 0), (3.6, 0), (4.5, 0.9), (4.5, 7), (3, 7), (3, 1.5), (1.5, 1.5), (1.5, 2.6),
           (0, 2.6), (0, 0.9)]],
    "K": [[(0, 0), (1.5, 0), (1.5, 2.4), (2, 3), (3.6, 0), (5.4, 0), (3.1, 4.2), (5.2, 7),
           (3.4, 7), (1.5, 4.5), (1.5, 7), (0, 7)]],
    "L": [[(0, 0), (4.5, 0), (4.5, 1.5), (1.5, 1.5), (1.5, 7), (0, 7)]],
    "M": [[(0, 0), (1.5, 0), (1.5, 4.4), (3.25, 1.8), (5, 4.4), (5, 0), (6.5, 0), (6.5, 7),
           (5, 7), (3.25, 4.2), (1.5, 7), (0, 7)]],
    "N": [[(0, 0), (1.5, 0), (1.5, 4.2), (3.7, 0), (5.2, 0), (5.2, 7), (3.7, 7), (3.7, 2.8),
           (1.5, 7), (0, 7)]],
    "O": [RING, box(1.5, 1.5, 3.5, 5.5)],
    "P": [[(0, 0), (1.5, 0), (1.5, 2.4), (4.1, 2.4), (5, 3.3), (5, 6.1), (4.1, 7), (0, 7)], BOWL_TOP],
    "Q": [[(0.9, 0), (3.5, 0), (4.3, -0.8), (5.3, 0.2), (5, 0.9), (5, 6.1), (4.1, 7), (0.9, 7),
           (0, 6.1), (0, 0.9)], box(1.5, 1.5, 3.5, 5.5)],
    "R": [[(0, 0), (1.5, 0), (1.5, 2.4), (2.4, 2.4), (3.5, 0), (5.1, 0), (3.9, 2.6), (5, 3.6),
           (5, 6.1), (4.1, 7), (0, 7)], BOWL_TOP],
    "S": [[(0.9, 0), (4.1, 0), (5, 0.9), (5, 3.35), (4.1, 4.25), (1.5, 4.25), (1.5, 5.5), (5, 5.5),
           (5, 6.1), (4.1, 7), (0.9, 7), (0, 6.1), (0, 3.65), (0.9, 2.75), (3.5, 2.75), (3.5, 1.5),
           (0, 1.5), (0, 0.9)]],
    "T": [[(1.75, 0), (3.25, 0), (3.25, 5.5), (5, 5.5), (5, 7), (0, 7), (0, 5.5), (1.75, 5.5)]],
    "U": [[(0.9, 0), (4.1, 0), (5, 0.9), (5, 7), (3.5, 7), (3.5, 1.5), (1.5, 1.5), (1.5, 7),
           (0, 7), (0, 0.9)]],
    "V": [[(2.2, 0), (3.8, 0), (6, 7), (4.4, 7), (3, 2.4), (1.6, 7), (0, 7)]],
    "W": [[(1.3, 0), (3.1, 0), (4, 3.6), (4.9, 0), (6.7, 0), (8, 7), (6.4, 7), (5.7, 2.6),
           (4.8, 6.2), (3.2, 6.2), (2.3, 2.6), (1.6, 7), (0, 7)]],
    "X": [[(0, 0), (1.7, 0), (2.8, 2.2), (3.9, 0), (5.6, 0), (3.7, 3.5), (5.6, 7), (3.9, 7),
           (2.8, 4.8), (1.7, 7), (0, 7), (1.9, 3.5)]],
    "Y": [[(2.1, 0), (3.7, 0), (3.7, 2.8), (5.8, 7), (4.1, 7), (2.9, 4.4), (1.7, 7), (0, 7),
           (2.1, 2.8)]],
    "Z": [[(0, 0), (5, 0), (5, 1.5), (1.9, 1.5), (5, 5.7), (5, 7), (0, 7), (0, 5.5), (3.1, 5.5),
           (0, 1.3)]],
    "0": [RING, box(1.5, 1.5, 3.5, 5.5)],
    "1": [[(1, 0), (2.5, 0), (2.5, 7), (1.3, 7), (0, 5.9), (0, 4.6), (1, 5.2)]],
    "2": [[(0, 0), (5, 0), (5, 1.5), (1.5, 1.5), (1.5, 2.75), (4.1, 2.75), (5, 3.65), (5, 6.1),
           (4.1, 7), (0, 7), (0, 5.5), (3.5, 5.5), (3.5, 4.25), (0.9, 4.25), (0, 3.35)]],
    "3": [[(0, 0), (4.1, 0), (5, 0.9), (5, 2.8), (4.3, 3.5), (5, 4.2), (5, 6.1), (4.1, 7), (0, 7),
           (0, 5.5), (3.5, 5.5), (3.5, 4.25), (1.2, 4.25), (1.2, 2.75), (3.5, 2.75), (3.5, 1.5),
           (0, 1.5)]],
    "4": [[(3.5, 0), (5, 0), (5, 7), (3.5, 7), (3.5, 3.6), (1.5, 3.6), (1.5, 7), (0, 7),
           (0, 2.1), (3.5, 2.1)]],
    "5": [[(0, 0), (4.1, 0), (5, 0.9), (5, 3.35), (4.1, 4.25), (1.5, 4.25), (1.5, 5.5), (5, 5.5),
           (5, 7), (0, 7), (0, 2.75), (3.5, 2.75), (3.5, 1.5), (0, 1.5)]],
    "6": [[(0.9, 0), (4.1, 0), (5, 0.9), (5, 3.35), (4.1, 4.25), (1.5, 4.25), (1.5, 5.5), (5, 5.5),
           (5, 7), (0.9, 7), (0, 6.1), (0, 0.9)], box(1.5, 1.4, 3.5, 2.85)],
    "7": [[(1, 0), (2.6, 0), (5, 5.7), (5, 7), (0, 7), (0, 5.5), (3.3, 5.5)]],
    "8": [[(0.9, 0), (4.1, 0), (5, 0.9), (5, 2.8), (4.3, 3.5), (5, 4.2), (5, 6.1), (4.1, 7),
           (0.9, 7), (0, 6.1), (0, 4.2), (0.7, 3.5), (0, 2.8), (0, 0.9)],
          box(1.5, 1.4, 3.5, 2.8), box(1.5, 4.2, 3.5, 5.6)],
    "9": [[(0, 0), (4.1, 0), (5, 0.9), (5, 6.1), (4.1, 7), (0.9, 7), (0, 6.1), (0, 3.65),
           (0.9, 2.75), (3.5, 2.75), (3.5, 1.5), (0, 1.5)], box(1.5, 4.15, 3.5, 5.6)],
    "-": [box(0, 2.75, 3, 4.25)],
    "'": [box(0, 4.8, 1.3, 7)],
    ".": [box(0, 0, 1.5, 1.5)],
}


def read_title():
    """Première ligne du fichier, en capitales ; crée le fichier par défaut s'il manque."""
    if not os.path.exists(TITLE_FILE):
        os.makedirs(os.path.dirname(TITLE_FILE), exist_ok=True)
        with open(TITLE_FILE, "w", encoding="utf-8", newline="\n") as f:
            f.write(DEFAULT_TITLE + "\n")
    with open(TITLE_FILE, encoding="utf-8-sig") as f:
        title = f.readline().strip().upper().replace("\u2019", "'")
    if not title:
        raise ValueError(f"{TITLE_FILE} : titre vide")
    missing = sorted({c for c in title if c != " " and c not in GLYPHS})
    if missing:
        raise ValueError(f"Caractères sans dessin dans GLYPHS : {' '.join(missing)}")
    return title


def signed_area(loop):
    return 0.5 * sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(loop, loop[1:] + loop[:1]))


def profile(glyph):
    """Abscisses extrêmes du contour à plusieurs hauteurs (None hors de la lettre)."""
    outer = glyph[0]
    rows = []
    for y in np.linspace(0.05, CAP - 0.05, 40):
        xs = [a[0] + (b[0] - a[0]) * (y - a[1]) / (b[1] - a[1])
              for a, b in zip(outer, outer[1:] + outer[:1]) if (a[1] > y) != (b[1] > y)]
        rows.append((min(xs), max(xs)) if xs else None)
    return rows


def layout(title):
    """Place les lettres : [(caractère, x)], écart GAP au plus près."""
    placed, right, previous, extra = [], 0.0, None, 0.0
    for char in title:
        if char == " ":
            extra += SPACE
            continue
        glyph = GLYPHS[char]
        rows = profile(glyph)
        x = 0.0
        if previous:
            x0, rows0 = previous
            near = [x0 + a[1] - b[0] for a, b in zip(rows0, rows) if a and b]
            x = max(max(near, default=right), right - MAX_TUCK) + GAP + extra
        placed.append((char, x))
        right = x + max(p[0] for p in glyph[0])
        previous, extra = (x, rows), 0.0
    return placed


def add_letter(bm, uv_layer, glyph, x_offset):
    """Extrude une lettre (face avant en -Y) ; renvoie les erreurs de fermeture et de volume."""
    loops = []
    for i, loop in enumerate(glyph):
        ccw = signed_area(loop) > 0
        loops.append(list(loop) if ccw == (i == 0) else list(loop)[::-1])  # trous à rebours
    loops = [[((x + x_offset) * UNIT, z * UNIT) for x, z in loop] for loop in loops]
    flat = [p for loop in loops for p in loop]
    half = DEPTH / 2
    front = [bm.verts.new((x, -half, z)) for x, z in flat]
    back = [bm.verts.new((x, half, z)) for x, z in flat]
    scale = TEXELS_PER_M / TEX_SIZE
    faces = []

    def add_face(verts, uvs):
        face = bm.faces.new(verts)
        for corner, (u, v) in zip(face.loops, uvs):
            corner[uv_layer].uv = (u * scale, v * scale)
        face.normal_update()
        faces.append(face)

    for tri in tessellate_polygon([[Vector((x, z, 0)) for x, z in loop] for loop in loops]):
        if signed_area([flat[i] for i in tri]) < 0:
            tri = tri[::-1]
        add_face([front[i] for i in tri], [flat[i] for i in tri])
        # Dos en miroir, décalé d'un demi-motif pour ne pas répéter la face.
        add_face([back[i] for i in reversed(tri)], [(1.0 - flat[i][0], flat[i][1]) for i in reversed(tri)])

    start = 0
    for loop in loops:
        n, run = len(loop), loop[0][0]
        for i in range(n):
            a, b = start + i, start + (i + 1) % n
            end = run + math.dist(flat[a], flat[b])
            # Tranche : longueur du contour en U, profondeur en V ; coupée en deux triangles.
            quad = [(front[b], (end, 0)), (front[a], (run, 0)), (back[a], (run, DEPTH)), (back[b], (end, DEPTH))]
            for ids in ((0, 1, 2), (0, 2, 3)):
                add_face([quad[k][0] for k in ids], [quad[k][1] for k in ids])
            run = end
        start += n

    errors = []
    if any(not e.is_manifold or not e.is_contiguous for f in faces for e in f.edges):
        errors.append("arête ouverte ou normales incohérentes")
    volume = sum(f.calc_center_median().dot(f.normal) * f.calc_area() for f in faces) / 3
    expected = sum(signed_area(loop) for loop in loops) * DEPTH
    if abs(volume - expected) > 1e-4:
        errors.append(f"volume {volume:.4f} au lieu de {expected:.4f}")
    return errors


def make_logo(title, material):
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    errors = []
    for char, x in layout(title):
        errors += [f"lettre {char} : {e}" for e in add_letter(bm, uv_layer, GLYPHS[char], x)]
    mesh = bpy.data.meshes.new(NAME)
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(material)
    obj = bpy.data.objects.new(NAME, mesh)
    bpy.context.collection.objects.link(obj)
    hc.prepare_static_mesh(obj, NAME)

    tris = len(mesh.polygons)
    if tris > TRIS_MAX:
        errors.append(f"{tris} triangles > {TRIS_MAX} : titre trop long")
    if not hc.transforms_applied(obj) or not hc.origin_on_ground(obj):
        errors.append("transformations non appliquées ou origine hors du sol")
    return obj, errors


# --- Rouille -----------------------------------------------------------------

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
    total = sum(0.5 ** o * noise(rng, fx * 2 ** o, fy * 2 ** o) for o in range(octaves))
    lo, hi = np.percentile(total, [1, 99])
    return np.clip((total - lo) / (hi - lo), 0, 1)


def ramp(keys, n):
    keys = np.array(keys, dtype=np.float64)
    pos = np.linspace(0, len(keys) - 1, n)
    return np.stack([np.interp(pos, np.arange(len(keys)), keys[:, c]) for c in range(3)], axis=1)


def make_rust():
    """Rouille orangée, coulures verticales, piqûres sombres et restes de métal gris : RGB uint8."""
    rng = np.random.default_rng(SEED)
    grain = rng.random((TEX_SIZE, TEX_SIZE))
    rust = 0.12 + 0.45 * fbm(rng, 4, 4, 5) + 0.25 * fbm(rng, 24, 3, 3) + 0.22 * grain
    pits = fbm(rng, 20, 20, 2) > 0.86
    rust[pits] *= 0.35
    wear = fbm(rng, 5, 4, 5)
    metal = (wear > 0.8) & ~pits
    rust[(wear > 0.74) & ~metal] *= 0.6  # liseré sombre autour du métal nu
    steel = 0.25 + 0.45 * fbm(rng, 4, 32, 3) + 0.3 * grain

    sizes = (24, 8)
    palette = np.concatenate([
        ramp([(44, 20, 12), (98, 42, 20), (152, 74, 32), (196, 112, 52), (222, 150, 84)], sizes[0]),
        ramp([(74, 70, 66), (124, 120, 112), (170, 164, 152)], sizes[1])]).round().astype(np.uint8)
    bayer = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]])
    threshold = (np.tile(bayer, (TEX_SIZE // 4, TEX_SIZE // 4)) + 0.5) / 16
    n = np.where(metal, sizes[1], sizes[0])
    value = np.where(metal, steel, rust)
    index = np.clip(np.floor(value * (n - 1) + threshold), 0, n - 1).astype(int)
    return palette[index + np.where(metal, sizes[0], 0)]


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


def rust_material():
    mat = bpy.data.materials.new(hc.asset_name("material", NAME))
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(OUT_TEX)
    tex.interpolation = "Closest"
    bsdf = nodes["Principled BSDF"]
    bsdf.inputs["Roughness"].default_value = 0.9
    links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    return mat


# --- Aperçu ------------------------------------------------------------------

def render_preview(material):
    """Relit le FBX exporté et le rend de face puis de trois quarts."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=OUT_FBX)
    logo = next(o for o in bpy.data.objects if o not in before and o.type == "MESH")
    logo.data.materials.clear()
    logo.data.materials.append(material)
    bpy.context.view_layer.update()

    scene = bpy.context.scene
    world = bpy.data.worlds.new("World")
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.03, 0.035, 0.045, 1)
    scene.world = world
    for name, energy, rot in (("Key", 4.5, (50, 0, -35)), ("Fill", 0.8, (70, 0, 60))):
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
    scene.render.resolution_x, scene.render.resolution_y = 1600, 480
    scene.render.image_settings.file_format = "PNG"

    corners = [c for v in logo.bound_box for c in logo.matrix_world @ Vector(v)]
    cam.data.lens = 70
    views = []
    for label, yaw, pitch in (("face", 0, 0), ("trois_quarts", 35, 12)):
        yaw, pitch = math.radians(yaw), math.radians(pitch)
        direction = Vector((math.sin(yaw) * math.cos(pitch), -math.cos(yaw) * math.cos(pitch), math.sin(pitch)))
        cam.rotation_euler = (-direction).to_track_quat("-Z", "Y").to_euler()
        bpy.context.view_layer.update()
        # Titre entier dans le cadre, quelle que soit sa longueur, puis recul pour la marge.
        location, _ = cam.camera_fit_coords(bpy.context.evaluated_depsgraph_get(), corners)
        cam.location = location + direction * logo.dimensions.length * 0.2
        path = os.path.join(bpy.app.tempdir, f"logo_{label}.png")
        scene.render.filepath = path
        bpy.ops.render.render(write_still=True)
        views.append(load_png(path))
    save_png(PREVIEW, np.concatenate(views, axis=0))


def main():
    title = read_title()
    hc.new_scene()

    rust = make_rust()
    save_png(OUT_TEX, rust)
    errors = []
    back = load_png(OUT_TEX)
    if back.shape != (TEX_SIZE, TEX_SIZE, 3) or not np.array_equal(back, rust):
        errors.append("texture : relecture différente")
    colors = len(np.unique(back.reshape(-1, 3), axis=0))
    if colors > COLORS:
        errors.append(f"texture : {colors} couleurs > {COLORS}")

    material = rust_material()
    logo, logo_errors = make_logo(title, material)
    errors += logo_errors
    size = logo.dimensions
    print(f"{logo.name} « {title} » : {len(logo.data.polygons)} triangles, "
          f"{size.x:.2f} x {size.y:.2f} x {size.z:.2f} m, texture {colors} couleurs")
    if errors:
        raise RuntimeError("Contrôles échoués :\n" + "\n".join(errors))

    hc.export_fbx(OUT_FBX, [logo])
    bpy.data.objects.remove(logo, do_unlink=True)
    render_preview(material)
    print(f"Aperçu : {PREVIEW}")


main()

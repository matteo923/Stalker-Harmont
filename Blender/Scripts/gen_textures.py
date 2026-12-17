"""Génère les 8 textures de base raccordables de Stalker Harmont.

- 256 x 256, raccordables (bruits sur réseau périodique, motifs de période diviseur de 256) ;
- 32 couleurs par texture (une ou deux rampes dont les tailles font 32) ;
- tramage ordonné Bayer 4 x 4 (période 4 : ne casse pas le raccord) ;
- graine fixe : deux exécutions donnent des fichiers identiques.

Sorties :
- Assets/_Project/Art/Textures/T_<Nom>.png
- Docs/textures_preview.png : chaque texture répétée 3 x 3, grille 4 x 2 dans l'ordre de TEXTURES.

Contrôles en fin d'exécution (échec = code de sortie 1) : relecture des PNG, 32 couleurs au plus,
écart au raccord (colonne 255 -> 0, ligne 255 -> 0) au plus 1,5 fois l'écart médian entre
colonnes (lignes) voisines ; joints et motifs sont décalés pour ne jamais tomber sur le bord.

Exécution :
    blender --background --factory-startup --python-exit-code 1 --python gen_textures.py
"""

import os
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import harmont_common as hc  # noqa: E402

SIZE = 256
COLORS = 32
SEED = 1986
SEAM_TOLERANCE = 1.5  # écart au raccord / écart médian entre voisins intérieurs
ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
OUT_DIR = os.path.join(ROOT, "Assets", "_Project", "Art", "Textures")
PREVIEW = os.path.join(ROOT, "Docs", "textures_preview.png")

BAYER4 = np.array([[0, 8, 2, 10],
                   [12, 4, 14, 6],
                   [3, 11, 1, 9],
                   [15, 7, 13, 5]], dtype=np.float64)

# Coordonnées pixel : Y vers le bas (lignes), X vers la droite (colonnes).
YY, XX = np.mgrid[0:SIZE, 0:SIZE].astype(np.float64)


# --- Bruits périodiques ------------------------------------------------------

def noise(rng, fx, fy=None):
    """Bruit de valeur lissé sur un réseau fx x fy qui boucle : raccordable par construction."""
    fy = fy or fx
    grid = rng.random((fy, fx))

    def axis(freq):
        c = np.arange(SIZE) * freq / SIZE
        i0 = np.floor(c).astype(int)
        t = c - i0
        return i0 % freq, (i0 + 1) % freq, t * t * (3.0 - 2.0 * t)

    y0, y1, ty = axis(fy)
    x0, x1, tx = axis(fx)
    top = grid[y0][:, x0] * (1 - tx) + grid[y0][:, x1] * tx
    bot = grid[y1][:, x0] * (1 - tx) + grid[y1][:, x1] * tx
    return top * (1 - ty[:, None]) + bot * ty[:, None]


def fbm(rng, fx, octaves, fy=None, gain=0.5):
    """Somme d'octaves périodiques, ramenée sur [0, 1]."""
    fy = fy or fx
    total, amp, norm = np.zeros((SIZE, SIZE)), 1.0, 0.0
    for _ in range(octaves):
        total += amp * noise(rng, fx, fy)
        norm += amp
        amp *= gain
        fx, fy = fx * 2, fy * 2
    return stretch(total / norm)


def stretch(a, lo=1.0, hi=99.0):
    """Étire a sur [0, 1] entre deux centiles."""
    p0, p1 = np.percentile(a, [lo, hi])
    return np.clip((a - p0) / max(p1 - p0, 1e-9), 0.0, 1.0)


def wrap_delta(a, b):
    """Écart signé le plus court sur le tore."""
    d = (a - b) % SIZE
    return np.where(d > SIZE / 2, d - SIZE, d)


def stones(rng, count, rmin, rmax):
    """Cailloux ronds répartis sur le tore : (masque, ombrage 0..1 éclairé par le haut)."""
    mask = np.zeros((SIZE, SIZE), dtype=bool)
    shade = np.zeros((SIZE, SIZE))
    for _ in range(count):
        cx, cy = rng.random(2) * SIZE
        r = rmin + (rmax - rmin) * rng.random()
        dx, dy = wrap_delta(XX, cx), wrap_delta(YY, cy)
        inside = dx * dx + dy * dy < r * r
        mask |= inside
        shade[inside] = np.clip(0.55 - 0.45 * dy[inside] / r + 0.2 * (rng.random() - 0.5), 0, 1)
    return mask, shade


def cracks(rng, freq, width):
    """Lignes fines : courbes de niveau d'un bruit périodique."""
    return np.abs(fbm(rng, freq, 3) - 0.5) < width


# --- Palettes ----------------------------------------------------------------

def ramp(keys, n):
    """n couleurs interpolées entre des couleurs clés (0..255), du sombre au clair."""
    keys = np.array(keys, dtype=np.float64)
    pos = np.linspace(0, len(keys) - 1, n)
    i = np.minimum(pos.astype(int), len(keys) - 2)
    t = (pos - i)[:, None]
    return np.round(keys[i] * (1 - t) + keys[i + 1] * t).astype(np.uint8)


# --- Matériaux ---------------------------------------------------------------
# Chaque générateur renvoie (couche, valeur) : couche = indice de rampe par pixel, valeur dans [0, 1].

def gen_concrete(rng):
    v = 0.55 * fbm(rng, 4, 5) + 0.3 * fbm(rng, 32, 3) + 0.15 * rng.random((SIZE, SIZE))
    v = stretch(v)
    holes, _ = stones(rng, 90, 0.8, 1.8)
    v[holes] *= 0.35
    v[cracks(rng, 4, 0.006)] *= 0.3
    # Joints de banche horizontaux, période 128.
    v[((YY + 64) % 128) < 1] *= 0.55
    return np.zeros_like(v, dtype=int), v


def gen_brick(rng):
    bh, bw, joint = 32, 64, 3
    ys = (YY + bh / 2) % SIZE  # joints décalés du bord de l'image
    row = (ys // bh).astype(int)
    xs = (XX + bw / 4 + (row % 2) * bw / 2) % SIZE
    col = (xs // bw).astype(int)
    ly, lx = ys % bh, xs % bw
    jitter = noise(rng, 32) * 1.5
    mortar = (ly < joint + jitter - 0.75) | (lx < joint + jitter - 0.75)
    tone = rng.random((SIZE // bh, SIZE // bw))[row, col]
    edge = np.minimum(np.minimum(ly, bh - ly), np.minimum(lx, bw - lx))
    v = 0.25 + 0.4 * tone + 0.3 * (fbm(rng, 16, 3) - 0.5) + 0.15 * rng.random((SIZE, SIZE))
    v -= 0.15 * (edge < 5)
    v[cracks(rng, 8, 0.01)] *= 0.5
    mv = 0.3 + 0.5 * fbm(rng, 32, 2)
    layer = mortar.astype(int)
    return layer, np.where(mortar, mv, np.clip(v, 0, 1))


def gen_wood(rng):
    pw = 64
    xs = (XX + pw / 2) % SIZE  # joints décalés du bord de l'image
    plank = (xs // pw).astype(int)
    lx = xs % pw
    offs = rng.random(SIZE // pw)[plank]
    warp = 10.0 * fbm(rng, 4, 3, fy=2)
    grain = 0.5 + 0.5 * np.sin(2 * np.pi * (XX + warp + offs * 8) / 8)
    streak = fbm(rng, 64, 2, fy=4)
    tone = rng.random(SIZE // pw)[plank]
    v = 0.25 + 0.3 * grain + 0.25 * streak + 0.25 * tone
    # Bouts de planche : un joint horizontal par planche, à hauteur aléatoire.
    ends = (rng.random(SIZE // pw) * SIZE).astype(int)[plank]
    v[((YY - ends) % SIZE) < 2] = 0.05
    v[lx < 2] = 0.0
    nails = ((lx - 6) ** 2 + ((YY - ends - 8) % SIZE - 0) ** 2 < 3) | \
            ((lx - (pw - 7)) ** 2 + ((YY - ends - 8) % SIZE) ** 2 < 3)
    v[nails] = 0.0
    return np.zeros_like(v, dtype=int), np.clip(v, 0, 1)


def gen_rusted_metal(rng):
    brushed = fbm(rng, 2, 3, fy=64)
    v_metal = 0.3 + 0.35 * brushed + 0.35 * fbm(rng, 8, 3)
    rust_mask = (0.7 * fbm(rng, 4, 5) + 0.3 * fbm(rng, 32, 2)) > 0.6
    v_rust = stretch(0.6 * fbm(rng, 16, 3) + 0.4 * rng.random((SIZE, SIZE)))
    # Joint de tôles vertical et rivets tous les 32 px.
    xs = (XX + 64) % SIZE  # joint décalé du bord de l'image
    seam = (xs % 128) < 2
    ry = (YY % 32) - 16
    rivet_d = ((xs % 128) - 8) ** 2 + ry ** 2
    rivet = rivet_d < 9
    v_metal = np.where(rivet, np.clip(0.9 - 0.12 * ry, 0, 1), v_metal)
    v_metal[seam] = 0.0
    rust_mask &= ~rivet
    layer = rust_mask.astype(int)
    return layer, np.where(rust_mask, v_rust, np.clip(v_metal, 0, 1))


def gen_asphalt(rng):
    v = 0.25 + 0.35 * fbm(rng, 8, 4) + 0.2 * rng.random((SIZE, SIZE))
    v -= 0.2 * (fbm(rng, 3, 3) > 0.75)  # plaques de goudron
    mask, shade = stones(rng, 500, 0.8, 1.6)
    v = np.where(mask, 0.55 + 0.45 * shade, v)
    v[cracks(rng, 3, 0.005)] = 0.0
    return np.zeros_like(v, dtype=int), np.clip(v, 0, 1)


def gen_plaster(rng):
    v = 0.55 + 0.35 * (fbm(rng, 16, 3) - 0.5) + 0.1 * rng.random((SIZE, SIZE))
    stains = fbm(rng, 6, 3, fy=2)
    v -= 0.35 * np.clip(stains - 0.6, 0, 1) / 0.4
    fallen = fbm(rng, 3, 5) > 0.8
    v_under = 0.3 + 0.5 * fbm(rng, 32, 2)
    v[cracks(rng, 5, 0.005)] *= 0.5
    layer = fallen.astype(int)
    return layer, np.where(fallen, v_under, np.clip(v, 0, 1))


def gen_earth(rng):
    v = 0.15 + 0.5 * fbm(rng, 4, 5) + 0.35 * rng.random((SIZE, SIZE)) * fbm(rng, 16, 2)
    mask, shade = stones(rng, 45, 2.0, 5.5)
    layer = mask.astype(int)
    return layer, np.where(mask, shade, np.clip(v, 0, 1))


def gen_corrugated(rng):
    wave = 0.5 + 0.45 * np.sin(2 * np.pi * XX / 16)
    v_metal = 0.15 + 0.6 * wave + 0.25 * fbm(rng, 8, 3)
    streaks = fbm(rng, 16, 3, fy=2)
    patches = fbm(rng, 4, 4)
    rust_mask = (0.55 * streaks + 0.45 * patches) > 0.62
    v_rust = stretch(0.5 * wave + 0.3 * fbm(rng, 32, 2) + 0.2 * rng.random((SIZE, SIZE)))
    # Recouvrement des tôles (période 128) et boulons sur les crêtes.
    ys = (YY + 64) % SIZE  # recouvrement décalé du bord de l'image
    overlap = (ys % 128) < 2
    bolt = ((XX % 32) - 4) ** 2 + ((ys % 128) - 6) ** 2 < 5
    v_metal[overlap] = 0.0
    v_metal[bolt] = 0.95
    rust_mask &= ~(overlap | bolt)
    layer = rust_mask.astype(int)
    return layer, np.where(rust_mask, v_rust, np.clip(v_metal, 0, 1))


# Nom, générateur, rampes (couleurs clés, nombre de couleurs) : total 32 par texture.
TEXTURES = [
    ("Concrete", gen_concrete, [([(38, 38, 36), (92, 91, 86), (140, 138, 130), (178, 175, 166)], 32)]),
    ("Brick", gen_brick, [([(52, 22, 16), (112, 46, 32), (150, 72, 50), (182, 112, 84)], 22),
                          ([(58, 56, 51), (108, 104, 96), (150, 146, 136)], 10)]),
    ("Wood", gen_wood, [([(22, 14, 8), (70, 45, 26), (112, 76, 44), (156, 114, 70)], 32)]),
    ("RustedMetal", gen_rusted_metal, [([(34, 36, 38), (82, 86, 88), (128, 132, 132), (176, 178, 176)], 14),
                                       ([(48, 22, 10), (104, 46, 20), (150, 76, 32), (192, 112, 54)], 18)]),
    ("Asphalt", gen_asphalt, [([(14, 14, 16), (38, 38, 40), (70, 69, 68), (128, 125, 118)], 32)]),
    ("Plaster", gen_plaster, [([(120, 114, 98), (170, 164, 146), (204, 198, 182), (228, 224, 212)], 24),
                              ([(82, 56, 42), (122, 84, 62), (156, 118, 92)], 8)]),
    ("Earth", gen_earth, [([(28, 19, 12), (64, 45, 28), (96, 70, 44), (128, 98, 64)], 24),
                          ([(62, 60, 56), (110, 106, 98), (166, 160, 150)], 8)]),
    ("CorrugatedSheet", gen_corrugated, [([(30, 34, 36), (74, 82, 86), (122, 130, 132), (184, 190, 190)], 20),
                                         ([(50, 24, 12), (110, 52, 22), (164, 88, 38)], 12)]),
]


# --- Quantification ----------------------------------------------------------

def quantize(layer, value, ramps):
    """Tramage Bayer 4 x 4 de value dans la rampe de chaque pixel ; renvoie une image RGB uint8."""
    palette = np.concatenate([ramp(keys, n) for keys, n in ramps])
    assert len(palette) == COLORS, f"palette de {len(palette)} couleurs"
    sizes = np.array([n for _, n in ramps])
    offsets = np.concatenate([[0], np.cumsum(sizes)[:-1]])
    threshold = (BAYER4[(YY % 4).astype(int), (XX % 4).astype(int)] + 0.5) / 16.0
    n = sizes[layer]
    idx = np.clip(np.floor(value * (n - 1) + threshold), 0, n - 1).astype(int)
    return palette[offsets[layer] + idx]


# --- PNG ---------------------------------------------------------------------

def save_png(path, rgb):
    h, w, _ = rgb.shape
    img = bpy.data.images.new(os.path.basename(path), w, h, alpha=False)
    rgba = np.concatenate([rgb, np.full((h, w, 1), 255, np.uint8)], axis=2)
    img.pixels.foreach_set((np.flipud(rgba).astype(np.float32) / 255.0).ravel())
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


# --- Contrôles ---------------------------------------------------------------

def seam_report(rgb):
    """Écart moyen au raccord comparé aux écarts entre colonnes (lignes) voisines intérieures."""
    a = rgb.astype(np.float64)
    out = {}
    for axis, name in ((1, "x"), (0, "y")):
        inner = np.abs(np.diff(a, axis=axis)).mean(axis=(1 - axis, 2))
        first = np.take(a, 0, axis=axis)
        last = np.take(a, -1, axis=axis)
        seam = np.abs(first - last).mean()
        out[name] = (seam, float(np.median(inner)), float(inner.max()))
    return out


def build_preview(images, cols=4, gap=16):
    tile = SIZE * 3
    rows = (len(images) + cols - 1) // cols
    sheet = np.full((rows * tile + (rows + 1) * gap, cols * tile + (cols + 1) * gap, 3), 16, np.uint8)
    for i, rgb in enumerate(images):
        r, c = divmod(i, cols)
        y, x = gap + r * (tile + gap), gap + c * (tile + gap)
        sheet[y:y + tile, x:x + tile] = np.tile(rgb, (3, 3, 1))
    return sheet


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    errors, images = [], []
    for i, (name, gen, ramps) in enumerate(TEXTURES):
        rng = np.random.default_rng(SEED + i)
        layer, value = gen(rng)
        rgb = quantize(layer, value, ramps)
        file_name = hc.asset_name("texture", name) + ".png"
        path = os.path.join(OUT_DIR, file_name)
        save_png(path, rgb)

        back = load_png(path)
        images.append(back)
        if back.shape != (SIZE, SIZE, 3) or not np.array_equal(back, rgb):
            errors.append(f"{file_name} : relecture différente")
        colors = len(np.unique(back.reshape(-1, 3), axis=0))
        if colors > COLORS:
            errors.append(f"{file_name} : {colors} couleurs")
        seams = seam_report(back)
        for axis, (seam, median, peak) in seams.items():
            if seam > SEAM_TOLERANCE * median:
                errors.append(f"{file_name} : raccord {axis} {seam:.1f} > {SEAM_TOLERANCE} x médiane {median:.1f}")
        print(f"{file_name:26s} couleurs={colors:2d}  "
              + "  ".join(f"raccord {a}={s:5.1f} (médiane {m:5.1f}, max {p:5.1f})"
                          for a, (s, m, p) in seams.items()))

    os.makedirs(os.path.dirname(PREVIEW), exist_ok=True)
    save_png(PREVIEW, build_preview(images))
    print(f"Planche : {PREVIEW}")

    if errors:
        raise RuntimeError("Contrôles échoués :\n" + "\n".join(errors))


main()

"""Épave de voiture : berline soviétique générique des années 70-80, sans marque ni logo.

Silhouette trois volumes carrée (capot plat, coffre plat, pavillon mince sur six montants), double
optique ronde de chaque côté de la calandre, pare-chocs fins à butoirs, feux arrière horizontaux.
Gabarit : 4,1 m de long hors pare-chocs (4,3 m avec), 1,62 m de large, empattement 2,42 m, roues de
0,29 m de rayon, voie 1,36 m.

État d'épave : vitres absentes (habitacle visible : planche de bord, volant, sièges), capot entrouvert
(charnière côté pare-brise, 6°), pare-chocs avant pendant d'un côté, une optique arrachée, porte
arrière droite absente, roue avant gauche absente : la caisse repose sur le tambour de frein, inclinée
(roulis 4°, tangage 2,5°), les trois autres roues à plat au sol.

Règles du kit (gen_props_street.py) : mètres, transformations appliquées, origine au centre de la base,
avant -Y Blender (+Z Unity), préfixes SM_ / COL_, UV à 64 px/m pour des textures de 256 px (densité
exacte, faces planes projetées sur leur plan), ombrage ambiant en couleurs de sommet (attribut "Col",
par coin), pas de face de dessous posée au sol, ombrage plat, pas de matériau exporté. Texture
prévue : T_RustedMetal.

Géométrie : parties fermées qui peuvent s'interpénétrer. La caisse basse est le profil latéral
(passages de roue compris, baquet de l'habitacle ouvert vers le haut) extrudé sur la largeur.
Collider COL_ : deux volumes convexes (caisse basse, habitacle en tronc), inclinés comme la caisse.

Contrôles (échec = code de sortie 1) : moins de MAX_TRIS triangles, transformations appliquées,
origine au sol, chaque partie fermée et orientée vers l'extérieur, densité UV à UV_TOL près, collider
dans le gabarit du mesh (COL_FIT_TOL) et le couvrant à au moins COL_COVER sur chaque axe.

Sorties :
- Assets/_Project/Art/Models/Props/SM_Prop_CarWreck.fbx
- Docs/car_wreck_preview.png : ombrage ambiant seul (3/4 avant), texturée (3/4 avant, 3/4 arrière),
  repère de 1,8 m.

Exécution :
    blender --background --factory-startup --python-exit-code 1 --python gen_car_wreck.py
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
OUT_DIR = os.path.join(ROOT, "Assets", "_Project", "Art", "Models", "Props")
PREVIEW = os.path.join(ROOT, "Docs", "car_wreck_preview.png")
TEXTURE_DIR = os.path.join(ROOT, "Assets", "_Project", "Art", "Textures")
TEXTURE = "T_RustedMetal"
NAME = "Prop_CarWreck"

PX_PER_M = 64
TEXTURE_PX = 256
UV_SCALE = PX_PER_M / TEXTURE_PX

MAX_TRIS = 1500
AO_SAMPLES = 16
AO_DISTANCE = 0.9
AO_MIN = 0.3
AO_SEED = 1979
UV_TOL = 0.01
COL_FIT_TOL = 0.02
COL_COVER = 0.9
EPS = 1e-4

UP = Vector((0, 0, 1))

# Gabarit (repère caisse, avant de l'inclinaison)
HALF_W = 0.81
WHEEL_R = 0.29
WHEEL_N = 10
WHEEL_W = 0.165
TRACK_HALF = 0.68
AXLE_F, AXLE_R = -1.265, 1.155          # empattement 2,42 m
HUB_Z = 0.29
ARCH_R, ARCH_Z = 0.37, 0.30
ROLL, PITCH = math.radians(4.0), math.radians(2.5)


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


def flat_down_prism_x(x0, x1, y, r, n, z_bottom=0.0):
    """Prisme d'axe X à n pans, un pan à plat en bas (pneu à plat, tambour posé) à z_bottom."""
    zc = z_bottom + r * math.cos(math.pi / n)
    best = None
    for roll in (0.0, math.pi / n):
        faces = prism((x0, y, zc), (x1, y, zc), r, n=n, roll=roll)
        zs = sorted(v.z for v in faces[-1][0])
        spread = zs[1] - zs[0]
        if best is None or spread < best[0]:
            best = (spread, faces)
    return best[1]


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


def arch(c):
    """Demi-cercle de passage de roue, de l'avant vers l'arrière."""
    return [(c + ARCH_R * math.cos(math.radians(a)), ARCH_Z + ARCH_R * math.sin(math.radians(a)))
            for a in range(180, -1, -30)]


def about(pivot, rot):
    p = Vector(pivot)
    return Matrix.Translation(p) @ rot @ Matrix.Translation(-p)


# --- Caisse (repère caisse) ---------------------------------------------------

def body_parts():
    w = HALF_W
    profile = ([(-2.06, 0.42), (-1.98, 0.32)] + arch(AXLE_F) + [(-0.85, 0.27), (0.75, 0.27)]
               + arch(AXLE_R) + [(1.96, 0.32), (2.04, 0.40), (2.04, 0.86), (2.0, 0.93), (1.05, 0.93),
                                  (1.05, 0.72), (0.55, 0.72), (0.55, 0.45), (-0.85, 0.45),
                                  (-0.85, 0.86), (-2.02, 0.86), (-2.06, 0.80)])
    parts = [extrude_x(profile, -w, w)]
    for c in (AXLE_F, AXLE_R):                                             # fonds de passage de roue
        parts.append(box(-0.56, c - ARCH_R, ARCH_Z, 0.56, c + ARCH_R, 0.72))

    # Portes (5 mm en saillie : joints lisibles), arrière droite (-X) absente ; custodes arrière.
    for s in (1, -1):
        xo, xi = s * (w + 0.005), s * (w - 0.055)
        lo, hi = min(xo, xi), max(xo, xi)
        parts.append(box(lo, -0.85, 0.30, hi, 0.22, 0.93))
        if s == 1:
            parts.append(box(lo, 0.22, 0.30, hi, 0.78, 0.93))
        parts.append(box(lo, 0.78, 0.66, hi, 1.05, 0.93))

    # Pavillon et montants (rentrée de caisse : 0,81 en bas, 0,70 en haut).
    parts.append(frustum((0, 0.20, 1.34), (0.71, 0.54), (0, 0.20, 1.40), (0.66, 0.50)))
    for s in (1, -1):
        parts.append(pillar((s * 0.775, -0.82, 0.90), (s * 0.665, -0.30, 1.36), 0.035, 0.04))   # A
        parts.append(pillar((s * 0.775, 0.22, 0.90), (s * 0.67, 0.22, 1.36), 0.035, 0.045))     # B
        parts.append(pillar((s * 0.775, 1.00, 0.90), (s * 0.665, 0.66, 1.36), 0.035, 0.06))     # C

    # Capot entrouvert : charnière au pied du pare-brise, avant relevé et légèrement de travers.
    hood = about((0, -0.88, 0.86), Matrix.Rotation(math.radians(-6), 4, "X")
                 @ Matrix.Rotation(math.radians(1.5), 4, "Z"))
    parts.append(box(-0.77, -2.02, 0.86, 0.77, -0.88, 0.89, hood))

    # Face avant : calandre, entourages d'optiques, double optique ronde (avant gauche ext. arrachée).
    parts.append(box(-0.42, -2.08, 0.56, 0.42, -2.05, 0.78))
    for s in (1, -1):
        parts.append(box(min(s * 0.44, s * 0.77), -2.08, 0.55, max(s * 0.44, s * 0.77), -2.05, 0.79))
        for x in (0.53, 0.68):
            if s == 1 and x == 0.68:
                continue
            parts.append(prism((s * x, -2.079, 0.67), (s * x, -2.10, 0.67), 0.075, n=8))
    # Pare-chocs avant pendant côté gauche (+X), butoirs ; pare-chocs arrière, feux, échappement.
    hang = about((-0.80, -2.12, 0.47), Matrix.Rotation(math.radians(6), 4, "Y"))
    parts.append(box(-0.80, -2.16, 0.42, 0.80, -2.08, 0.52, hang))
    for x in (-0.45, 0.45):
        parts.append(box(x - 0.05, -2.19, 0.40, x + 0.05, -2.12, 0.54, hang))
    parts.append(box(-0.80, 2.08, 0.42, 0.80, 2.16, 0.52))
    for x in (-0.45, 0.45):
        parts.append(box(x - 0.05, 2.12, 0.40, x + 0.05, 2.19, 0.54))
    for s in (1, -1):
        parts.append(box(min(s * 0.42, s * 0.78), 2.03, 0.64, max(s * 0.42, s * 0.78), 2.065, 0.78))
    parts.append(prism((-0.45, 1.85, 0.24), (-0.45, 2.14, 0.24), 0.028, n=6))
    parts.append(box(w, -0.80, 0.93, w + 0.09, -0.70, 1.01))              # rétroviseur gauche

    # Habitacle : planche de bord, colonne et volant (gauche, +X), sièges, banquette.
    parts.append(box(-0.76, -0.85, 0.72, 0.76, -0.60, 0.93))
    d = Vector((0, 1, 0.55)).normalized()
    hub = Vector((0.36, -0.44, 0.90))
    parts.append(prism((0.36, -0.66, 0.80), hub, 0.025, n=6))
    parts.append(tube(hub - d * 0.015, hub + d * 0.015, 0.19, 0.16, n=8))
    for s, lean in ((1, -14), (-1, -40)):                                  # dossier passager cassé
        parts.append(box(s * 0.36 - 0.24, -0.05, 0.45, s * 0.36 + 0.24, 0.42, 0.70))
        back = Matrix.Translation((s * 0.36, 0.38, 0.68)) @ Matrix.Rotation(math.radians(lean), 4, "X")
        parts.append(box(-0.24, -0.05, 0.0, 0.24, 0.05, 0.52, back))
    parts.append(box(-0.68, 0.55, 0.45, 0.68, 1.0, 0.80))
    back = Matrix.Translation((0, 0.98, 0.78)) @ Matrix.Rotation(math.radians(-15), 4, "X")
    parts.append(box(-0.68, -0.05, 0.0, 0.68, 0.05, 0.40, back))
    return parts


def body_colliders():
    return [box(-HALF_W, -2.16, 0.20, HALF_W, 2.16, 0.93),
            frustum((0, 0.10, 0.93), (0.79, 0.95), (0, 0.21, 1.40), (0.70, 0.51))]


# --- Assemblage incliné et roues -----------------------------------------------

def transform_parts(parts, m):
    return [[([m @ v for v in vs], uv) for vs, uv in faces] for faces in parts]


def build_wreck():
    tilt = Matrix.Rotation(PITCH, 4, "X") @ Matrix.Rotation(ROLL, 4, "Y")
    hubs = {(sx, ax): tilt @ Vector((sx * TRACK_HALF, ax, HUB_Z)) for sx in (1, -1)
            for ax in (AXLE_F, AXLE_R)}
    missing = (1, AXLE_F)                                                   # avant gauche
    wheel_zc = WHEEL_R * math.cos(math.pi / WHEEL_N)
    kept = [h for k, h in hubs.items() if k != missing]
    dz = wheel_zc - sum(h.z for h in kept) / len(kept)
    m = Matrix.Translation((0, 0, dz)) @ tilt

    parts = transform_parts(body_parts(), m)
    cols = transform_parts(body_colliders(), m)

    for key, h in hubs.items():
        h = h + Vector((0, 0, dz))
        sx = key[0]
        if key == missing:
            r = h.z / math.cos(math.pi / 8)                                 # tambour posé au sol
            x0, x1 = sx * (TRACK_HALF - 0.10), sx * (TRACK_HALF - 0.01)
            parts.append(flat_down_prism_x(min(x0, x1), max(x0, x1), h.y, r, 8))
            continue
        xo, xi = h.x + sx * WHEEL_W / 2, h.x - sx * WHEEL_W / 2
        parts.append(flat_down_prism_x(min(xo, xi), max(xo, xi), h.y, WHEEL_R, WHEEL_N))
        cap = (xo, xo + sx * 0.012)
        parts.append(prism((min(cap), h.y, wheel_zc), (max(cap), h.y, wheel_zc), 0.15, n=8))

    # Origine au centre de la base de la boîte englobante.
    allv = [v for faces in parts for vs, _ in faces for v in vs]
    lo = [min(v[a] for v in allv) for a in range(3)]
    hi = [max(v[a] for v in allv) for a in range(3)]
    shift = Matrix.Translation((-(lo[0] + hi[0]) / 2, -(lo[1] + hi[1]) / 2, -lo[2]))
    return transform_parts(parts, shift), transform_parts(cols, shift)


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
    bm = bmesh.new()
    uv_data = []
    for p, faces in enumerate(parts):
        verts = {}
        for vs, uv in faces:
            if not keep_bottom and on_ground_bottom(vs):
                continue
            keys = [(p,) + tuple(round(c, 5) for c in v) for v in vs]
            for k, v in zip(keys, vs):
                if k not in verts:
                    verts[k] = bm.verts.new(v)
            bm.faces.new([verts[k] for k in keys])
            uv_data.append(uv)
    layer = bm.loops.layers.uv.new("UVMap")
    bm.faces.ensure_lookup_table()
    for f, uv in zip(bm.faces, uv_data):
        for loop, coord in zip(f.loops, uv):
            loop[layer].uv = coord
    bm.normal_update()
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    return mesh


def hemisphere_dirs(count, seed):
    rng = random.Random(seed)
    dirs = []
    for a in range(count * count):
        r1 = (a // count + rng.random()) / count
        r2 = (a % count + rng.random()) / count
        r, phi = math.sqrt(r1), 2 * math.pi * r2
        dirs.append(Vector((r * math.cos(phi), r * math.sin(phi), math.sqrt(max(0.0, 1 - r1)))))
    return dirs


def bake_ao(mesh):
    """Occlusion ambiante par coin (épave + sol z = 0), écrite dans l'attribut "Col"."""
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
            if tree.ray_cast(origin, d, AO_DISTANCE)[0] is not None:
                hits += 1
        value = AO_MIN + (1 - AO_MIN) * (1 - hits / len(base))
        cache[key] = value
        return value

    attr = mesh.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            co = mesh.vertices[mesh.loops[li].vertex_index].co
            a = ao_at(co, poly.normal)
            attr.data[li].color_srgb = (a, a, a, 1.0)
    mesh.color_attributes.active_color = attr
    return mesh


def tri_count(mesh):
    return sum(len(p.vertices) - 2 for p in mesh.polygons)


def make_wreck():
    parts, cols = build_wreck()
    name = hc.asset_name("static_mesh", NAME)
    mesh = build_mesh(name, parts, keep_bottom=False)
    bake_ao(mesh)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    col_name = f"{hc.PREFIXES['collider']}{NAME}"
    col = bpy.data.objects.new(col_name, build_mesh(col_name, cols, keep_bottom=True))
    bpy.context.collection.objects.link(col)
    col.parent = obj
    col.display_type = "WIRE"
    return obj, col, parts


# --- Contrôles -----------------------------------------------------------------

def bounds(mesh):
    cs = [v.co for v in mesh.vertices]
    return [min(c[a] for c in cs) for a in range(3)], [max(c[a] for c in cs) for a in range(3)]


def check_wreck(obj, col, parts):
    errors = []
    tris = tri_count(obj.data)
    if tris >= MAX_TRIS:
        errors.append(f"{tris} triangles (max {MAX_TRIS - 1})")
    if not hc.transforms_applied(obj) or not hc.origin_on_ground(obj):
        errors.append("transformations ou origine non conformes")
    bad = [i for i, p in enumerate(parts) if signed_volume(p) <= 0]
    if bad:
        errors.append(f"parties {bad} retournées ou ouvertes")

    uv = obj.data.uv_layers["UVMap"].data
    worst = 0.0
    for poly in obj.data.polygons:
        if poly.area < 1e-6:
            continue
        pts = [uv[li].uv for li in poly.loop_indices]
        uv_area = abs(sum(pts[i].x * pts[i - 1].y - pts[i - 1].x * pts[i].y
                          for i in range(len(pts)))) / 2
        dev = abs(uv_area / (poly.area * UV_SCALE ** 2) - 1)
        if dev > worst:
            worst, where = dev, poly.center
    if worst > UV_TOL:
        errors.append(f"densité UV écartée de {worst:.1%} (face en {tuple(round(c, 2) for c in where)})")

    (mn, mx), (cn, cx) = bounds(obj.data), bounds(col.data)
    for a in range(3):
        inside = cn[a] >= mn[a] - COL_FIT_TOL and cx[a] <= mx[a] + COL_FIT_TOL
        cover = (cx[a] - cn[a]) >= COL_COVER * (mx[a] - mn[a])
        if not (inside and cover):
            errors.append(f"collider hors gabarit sur l'axe {'XYZ'[a]}")
    size = " x ".join(f"{mx[a] - mn[a]:.2f}" for a in range(3))
    print(f"GEN_CAR_WRECK: {obj.name} {tris} tris, {size} m, collider {tri_count(col.data)} tris, "
          f"écart UV {worst:.2%}")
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


def render_preview(obj, col):
    scene = bpy.context.scene
    col.hide_render = True
    obj.data.materials.append(preview_material("M_CarPreview_AO", None))
    tex_mat = preview_material("M_CarPreview_Tex", TEXTURE)
    views = [(-5.2, -35, "Ombrage ambiant", None), (0.0, -35, "Texturée", tex_mat),
             (5.2, 145, "Arrière", tex_mat)]
    for i, (x, rot, label, mat) in enumerate(views):
        target = obj
        if i:
            target = bpy.data.objects.new(f"View_{i}", obj.data)
            bpy.context.collection.objects.link(target)
            target.material_slots[0].link = "OBJECT"
            target.material_slots[0].material = mat
        target.location = (x, 0, 0)
        target.rotation_euler = (0, 0, math.radians(rot))
        add_label(label, (x, -2.9, 0.02), 0.3)
    add_label(f"{tri_count(obj.data)} tris", (0, -3.5, 0.02), 0.25)

    scale = bpy.data.objects.new("Scale", build_mesh("SM_Scale", [box(-0.1, -0.1, 0, 0.1, 0.1, 1.8)],
                                                     keep_bottom=False))
    scale.location = (-8.6, 0, 0)
    scale.data.materials.append(flat_material("M_Scale", (0.6, 0.15, 0.1)))
    bpy.context.collection.objects.link(scale)
    add_label("1,8 m", (-8.6, -1.0, 0.02), 0.25)

    bpy.ops.mesh.primitive_plane_add(size=60, location=(0, 0, 0))
    bpy.context.active_object.data.materials.append(flat_material("M_Ground", (0.08, 0.08, 0.075)))

    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 2.5
    sun.rotation_euler = (math.radians(50), 0, math.radians(-35))
    bpy.context.collection.objects.link(sun)
    world = bpy.data.worlds.new("World")
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.35, 0.37, 0.4, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 1.0
    scene.world = world

    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    cam.location = (-1.7, -13.0, 4.6)
    cam.data.lens = 24
    bpy.context.collection.objects.link(cam)
    target = Vector((-1.7, 0.0, 0.3))
    cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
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
    obj, col, parts = make_wreck()
    errors = check_wreck(obj, col, parts)
    if errors:
        raise AssertionError("gen_car_wreck : " + " ; ".join(errors))
    path = hc.export_fbx(os.path.join(OUT_DIR, f"{obj.name}.fbx"), [obj, col])
    print(f"GEN_CAR_WRECK: export {path}")
    render_preview(obj, col)
    print(f"GEN_CAR_WRECK: OK planche {PREVIEW}")


main()

"""Mobilier de rue : lampadaire, poubelle, caisse, tonneau, banc, tuyau.

Règles du kit (gen_kit_walls.py, gen_kit_ground.py) : mètres, transformations appliquées, origine au
sol, avant -Y Blender (+Z Unity), préfixes SM_ / COL_, UV à 64 px/m pour des textures de 256 px,
ombrage ambiant en couleurs de sommet (attribut "Col", par coin), colliders simples dans un objet
COL_<pièce> enfant du mesh (MeshCollider à l'import), moins de MAX_TRIS triangles, pas de face de
dessous posée au sol. Ombrage plat (facettes), pas de matériau exporté.

Pièces (origine = centre de la base, sauf mention) :
- StreetLamp : socle 0,3 m, mât conique de 5 m, bras de 1,25 m vers l'avant (-Y) et tête ;
  origine au pied du mât, centre de la tête à (0 ; -1,3 ; 4,8) Blender = (0 ; 4,8 ; 1,3) Unity.
- Bin : poubelle cylindrique ouverte, diamètre 0,56 m, hauteur 0,85 m, deux cerclages.
- Crate : caisse de 0,75 m (sous-grille de 0,25 m), planches de cadre sur les arêtes.
- Barrel : fût de 200 L, diamètre 0,58 m, hauteur 0,89 m, cerclages, rebord et bonde.
- Bench : banc de 2 m (grille de 1 m), assise à 0,46 m, dossier incliné vers +Y.
- Pipe : tuyau creux de 2 m selon X, axe à 0,4 m, brides aux bouts (deux tuyaux bout à bout se
  raccordent), sur deux blocs.

Géométrie : assemblage de parties fermées (boîtes, prismes, tubes) qui peuvent s'interpénétrer.
UV : faces planes projetées sur leur propre plan (axe vertical ou X en référence), flancs des prismes
déroulés par longueur de corde : densité exacte de 64 px/m sur chaque face.

Contrôles (échec = code de sortie 1) : moins de MAX_TRIS triangles, transformations appliquées,
origine au sol, chaque partie fermée et orientée vers l'extérieur (volume signé > 0), densité UV de
chaque face à UV_TOL près, boîte du collider dans celle du mesh (COL_FIT_TOL) et la couvrant à au
moins COL_COVER sur chaque axe.

Sorties :
- Assets/_Project/Art/Models/Props/SM_Prop_<Pièce>.fbx
- Docs/props_preview.png : les 6 pièces en ombrage ambiant seul, puis texturées, repère de 1,8 m.

Exécution :
    blender --background --factory-startup --python-exit-code 1 --python gen_props_street.py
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
PREVIEW = os.path.join(ROOT, "Docs", "props_preview.png")
TEXTURE_DIR = os.path.join(ROOT, "Assets", "_Project", "Art", "Textures")

PX_PER_M = 64
TEXTURE_PX = 256
UV_SCALE = PX_PER_M / TEXTURE_PX

MAX_TRIS = 800
AO_SAMPLES = 16
AO_DISTANCE = 0.75
AO_MIN = 0.35
AO_SEED = 1986
UV_TOL = 0.01
COL_FIT_TOL = 0.02
COL_COVER = 0.9
EPS = 1e-4

UP = Vector((0, 0, 1))


# --- Primitives : chaque partie est une liste de faces (sommets, uv) ---------

def planar_uv(verts):
    """Projection sur le plan de la face, repère droit (pas de miroir vu de l'extérieur)."""
    n = (verts[1] - verts[0]).cross(verts[2] - verts[1]).normalized()
    t = Vector((1, 0, 0)) if abs(n.z) > 0.9 else UP.cross(n).normalized()
    b = n.cross(t)
    return [(v.dot(t) * UV_SCALE, v.dot(b) * UV_SCALE) for v in verts]


def planar(verts):
    return (verts, planar_uv(verts))


def box(x0, y0, z0, x1, y1, z1, matrix=None):
    m = matrix or Matrix.Identity(4)
    c = [m @ Vector((x, y, z)) for z in (z0, z1) for y in (y0, y1) for x in (x0, x1)]
    quads = [(0, 2, 3, 1), (4, 5, 7, 6), (0, 1, 5, 4), (3, 2, 6, 7), (1, 3, 7, 5), (2, 0, 4, 6)]
    return [planar([c[i] for i in q]) for q in quads]


def frame(p0, p1, roll):
    """Matrice qui envoie l'axe local Z (de 0 à |p1 - p0|) sur le segment p0 -> p1."""
    p0, p1 = Vector(p0), Vector(p1)
    d = p1 - p0
    return (Matrix.Translation(p0) @ UP.rotation_difference(d.normalized()).to_matrix().to_4x4()
            @ Matrix.Rotation(roll, 4, "Z")), d.length


def ring(r, n, z):
    return [Vector((r * math.cos(2 * math.pi * i / n), r * math.sin(2 * math.pi * i / n), z))
            for i in range(n)]


def side_faces(r0, r1, n, length, m, inward=False):
    """Flanc d'un tronc de prisme : u = longueur de corde déroulée, v = hauteur de la face."""
    c0, c1 = 2 * r0 * math.sin(math.pi / n), 2 * r1 * math.sin(math.pi / n)
    h = math.hypot(length, (r1 - r0) * math.cos(math.pi / n))
    bot, top = ring(r0, n, 0), ring(r1, n, length)
    faces = []
    for i in range(n):
        j = (i + 1) % n
        vs = [m @ bot[i], m @ bot[j], m @ top[j], m @ top[i]]
        # Trapèze de bases c0 et c1, hauteur h : même aire qu'en 3D (le cisaillement n'y change rien).
        uv = [(i * c0, 0), ((i + 1) * c0, 0), ((i + 1) * c1, h), (i * c1, h)]
        uv = [(u * UV_SCALE, v * UV_SCALE) for u, v in uv]
        if inward:
            vs.reverse()
            uv.reverse()
        faces.append((vs, uv))
    return faces


def prism(p0, p1, r0, r1=None, n=12, roll=0.0):
    """Prisme (ou tronc) fermé de p0 à p1, rayons r0 en bas et r1 en haut."""
    r1 = r0 if r1 is None else r1
    m, length = frame(p0, p1, roll)
    faces = side_faces(r0, r1, n, length, m)
    faces.append(planar([m @ v for v in reversed(ring(r0, n, 0))]))
    faces.append(planar([m @ v for v in ring(r1, n, length)]))
    return faces


def tube(p0, p1, r_out, r_in, n=12, roll=0.0):
    """Tube creux fermé (paroi extérieure, paroi intérieure, couronnes aux deux bouts)."""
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


# --- Pièces ------------------------------------------------------------------

def street_lamp():
    parts = [
        box(-0.15, -0.15, 0.0, 0.15, 0.15, 0.4),
        box(-0.17, -0.17, 0.4, 0.17, 0.17, 0.45),
        prism((0, 0, 0.45), (0, 0, 5.0), 0.08, 0.05, n=8, roll=math.pi / 8),
        prism((0, 0, 5.0), (0, 0, 5.12), 0.06, 0.02, n=8, roll=math.pi / 8),
        prism((0, 0.04, 4.9), (0, -1.1, 4.9), 0.035, n=6),
        prism((0, 0, 4.35), (0, -0.62, 4.88), 0.022, n=6),
        box(-0.15, -1.55, 4.74, 0.15, -1.05, 4.88),
        box(-0.1, -1.45, 4.88, 0.1, -1.15, 4.95),
    ]
    cols = [box(-0.17, -0.17, 0.0, 0.17, 0.17, 0.45), box(-0.08, -0.08, 0.45, 0.08, 0.08, 5.12),
            box(-0.15, -1.55, 4.74, 0.15, 0.04, 4.95)]
    return parts, cols


def bin_():
    parts = [
        tube((0, 0, 0), (0, 0, 0.85), 0.28, 0.255),
        prism((0, 0, 0.0), (0, 0, 0.1), 0.256),            # fond intérieur
        prism((0, 0, 0.15), (0, 0, 0.19), 0.29),
        prism((0, 0, 0.66), (0, 0, 0.70), 0.29),
        tube((0, 0, 0.81), (0, 0, 0.86), 0.295, 0.255),     # rebord roulé
    ]
    cols = [prism((0, 0, 0), (0, 0, 0.86), 0.295, n=8, roll=math.pi / 8)]
    return parts, cols


def crate():
    s, t = 0.375, 0.06
    parts = [box(-s + 0.02, -s + 0.02, 0.0, s - 0.02, s - 0.02, 2 * s - 0.02)]
    lo, hi = (-s, -s + t), (s - t, s)
    for a in (lo, hi):
        for b in (lo, hi):
            parts.append(box(-s, a[0], b[0] + s, s, a[1], b[1] + s))    # arêtes selon X
            parts.append(box(a[0], -s, b[0] + s, a[1], s, b[1] + s))    # arêtes selon Y
            parts.append(box(a[0], b[0], 0.0, a[1], b[1], 2 * s))       # arêtes verticales
    for y0, y1 in ((-s, -s + 0.04), (s - 0.04, s)):                    # planche médiane avant/arrière
        parts.append(box(-s + t, y0, s - 0.05, s - t, y1, s + 0.05))
    cols = [box(-s, -s, 0.0, s, s, 2 * s)]
    return parts, cols


def barrel():
    parts = [
        prism((0, 0, 0), (0, 0, 0.87), 0.29),
        tube((0, 0, 0.85), (0, 0, 0.89), 0.295, 0.27),      # rebord du couvercle
        prism((0, 0, 0.0), (0, 0, 0.03), 0.295),             # rebord du fond
        prism((0, 0, 0.28), (0, 0, 0.31), 0.3),
        prism((0, 0, 0.58), (0, 0, 0.61), 0.3),
        prism((0.15, 0.08, 0.87), (0.15, 0.08, 0.885), 0.03, n=6),  # bonde
    ]
    cols = [prism((0, 0, 0), (0, 0, 0.89), 0.3, n=8, roll=math.pi / 8)]
    return parts, cols


def bench():
    parts = []
    for x in (-0.75, 0.75):
        parts.append(box(x - 0.04, -0.22, 0.0, x + 0.04, -0.14, 0.38))         # pied avant
        parts.append(box(x - 0.04, 0.14, 0.0, x + 0.04, 0.22, 0.38))           # pied arrière
        parts.append(box(x - 0.04, -0.24, 0.34, x + 0.04, 0.24, 0.42))         # traverse
        back = Matrix.Translation((0, 0.2, 0.42)) @ Matrix.Rotation(math.radians(-12), 4, "X")
        parts.append(box(x - 0.04, -0.03, -0.04, x + 0.04, 0.03, 0.46, back))   # montant
    for y in (-0.23, -0.07, 0.09):                                              # lattes d'assise
        parts.append(box(-1.0, y, 0.42, 1.0, y + 0.13, 0.46))
    back = Matrix.Translation((0, 0.23, 0.42)) @ Matrix.Rotation(math.radians(-12), 4, "X")
    for z in (0.12, 0.28):                                                      # lattes de dossier
        parts.append(box(-1.0, 0.0, z, 1.0, 0.03, z + 0.12, back))
    cols = [box(-1.0, -0.24, 0.0, 1.0, 0.24, 0.46),
            box(-1.0, 0.17, 0.46, 1.0, 0.33, 0.85)]
    return parts, cols


def pipe():
    z, n = 0.4, 12
    parts = [tube((-0.96, 0, z), (0.96, 0, z), 0.15, 0.12, n)]
    for x0, x1 in ((-1.0, -0.96), (0.96, 1.0)):
        parts.append(tube((x0, 0, z), (x1, 0, z), 0.2, 0.12, n))
    for x in (-0.6, 0.6):
        parts.append(box(x - 0.08, -0.2, 0.0, x + 0.08, 0.2, 0.28))
    cols = [box(-1.0, -0.2, 0.0, 1.0, 0.2, 0.6)]
    return parts, cols


PROPS = {
    "StreetLamp": (street_lamp, "T_RustedMetal"),
    "Bin": (bin_, "T_RustedMetal"),
    "Crate": (crate, "T_Wood"),
    "Barrel": (barrel, "T_RustedMetal"),
    "Bench": (bench, "T_Wood"),
    "Pipe": (pipe, "T_RustedMetal"),
}


# --- Construction ------------------------------------------------------------

def signed_volume(faces):
    vol = 0.0
    for vs, _ in faces:
        for k in range(1, len(vs) - 1):
            vol += vs[0].dot(vs[k].cross(vs[k + 1])) / 6
    return vol


def on_ground_bottom(vs):
    n = (vs[1] - vs[0]).cross(vs[2] - vs[1])
    return n.z < 0 and all(abs(v.z) < EPS for v in vs)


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
    """Occlusion ambiante par coin (pièce + sol z = 0), écrite dans l'attribut "Col"."""
    bm = bmesh.new()
    bm.from_mesh(mesh)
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


def make_prop(key):
    parts, cols = PROPS[key][0]()
    name = hc.asset_name("static_mesh", f"Prop_{key}")
    mesh = build_mesh(name, parts, keep_bottom=False)
    bake_ao(mesh)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    col_name = f"{hc.PREFIXES['collider']}Prop_{key}"
    col = bpy.data.objects.new(col_name, build_mesh(col_name, cols, keep_bottom=True))
    bpy.context.collection.objects.link(col)
    col.parent = obj
    col.display_type = "WIRE"
    return obj, col, parts


def tri_count(mesh):
    return sum(len(p.vertices) - 2 for p in mesh.polygons)


# --- Contrôles ---------------------------------------------------------------

def bounds(mesh):
    cs = [v.co for v in mesh.vertices]
    return [min(c[a] for c in cs) for a in range(3)], [max(c[a] for c in cs) for a in range(3)]


def check_prop(obj, col, parts):
    errors = []
    tris = tri_count(obj.data)
    if tris >= MAX_TRIS:
        errors.append(f"{obj.name} : {tris} triangles (max {MAX_TRIS - 1})")
    if not hc.transforms_applied(obj) or not hc.origin_on_ground(obj):
        errors.append(f"{obj.name} : transformations ou origine non conformes")
    bad = [i for i, p in enumerate(parts) if signed_volume(p) <= 0]
    if bad:
        errors.append(f"{obj.name} : parties {bad} retournées ou ouvertes")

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
        errors.append(f"{obj.name} : densité UV écartée de {worst:.1%}")

    (mn, mx), (cn, cx) = bounds(obj.data), bounds(col.data)
    for a in range(3):
        inside = cn[a] >= mn[a] - COL_FIT_TOL and cx[a] <= mx[a] + COL_FIT_TOL
        cover = (cx[a] - cn[a]) >= COL_COVER * (mx[a] - mn[a])
        if not (inside and cover):
            errors.append(f"{obj.name} : collider hors gabarit sur l'axe {'XYZ'[a]}")
    size = " x ".join(f"{mx[a] - mn[a]:.2f}" for a in range(3))
    print(f"GEN_PROPS_STREET: {obj.name} {tris} tris, {size} m, collider {tri_count(col.data)} tris, "
          f"écart UV {worst:.2%}")
    return errors


# --- Planche -----------------------------------------------------------------

def preview_material(name, texture):
    """Couleur de sommet seule (texture None), ou multipliée par la texture (plus proche voisin)."""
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


def render_preview(props):
    scene = bpy.context.scene
    ao_mat = preview_material("M_PropPreview_AO", None)
    spacing, x0 = 2.6, -6.5
    for idx, (key, (obj, col, _)) in enumerate(props.items()):
        x = x0 + idx * spacing
        col.hide_render = True
        obj.data.materials.append(ao_mat)
        obj.location = (x, -1.5, 0)
        add_label(f"{key}  {tri_count(obj.data)} tris", (x, -2.6, 0.02), 0.2)
        inst = bpy.data.objects.new(f"Tex_{key}", obj.data)
        inst.location = (x, 2.0, 0)
        bpy.context.collection.objects.link(inst)
        inst.material_slots[0].link = "OBJECT"
        inst.material_slots[0].material = preview_material(f"M_PropPreview_{key}", PROPS[key][1])

    scale = bpy.data.objects.new("Scale", build_mesh("SM_Scale", [box(-0.1, -0.1, 0, 0.1, 0.1, 1.8)],
                                                     keep_bottom=False))
    scale.location = (x0 - 1.8, -1.5, 0)
    scale.data.materials.append(flat_material("M_Scale", (0.6, 0.15, 0.1)))
    bpy.context.collection.objects.link(scale)
    add_label("1,8 m", (x0 - 1.8, -2.6, 0.02), 0.2)

    bpy.ops.mesh.primitive_plane_add(size=50, location=(0, 0, 0))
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
    cam.location = (-1.2, -16.5, 6.5)
    cam.data.lens = 30
    bpy.context.collection.objects.link(cam)
    target = Vector((-1.0, 0.5, 1.2))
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


# --- Principal ---------------------------------------------------------------

def main():
    hc.new_scene()
    props = {key: make_prop(key) for key in PROPS}

    errors = []
    for obj, col, parts in props.values():
        errors += check_prop(obj, col, parts)
    if errors:
        raise AssertionError("gen_props_street : " + " ; ".join(errors))

    for obj, col, _ in props.values():
        path = hc.export_fbx(os.path.join(OUT_DIR, f"{obj.name}.fbx"), [obj, col])
        print(f"GEN_PROPS_STREET: export {path}")

    render_preview(props)
    print(f"GEN_PROPS_STREET: OK planche {PREVIEW}")


main()

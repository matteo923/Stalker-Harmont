"""Kit modulaire, sol : chaussée, trottoir, bordure, caniveau, marche.

Même grille et mêmes règles que gen_kit_walls.py : grille de 1 m, pièces de 2 m de long (X), dont les
extrémités tombent sur les nœuds ; origine au centre de la base. Toutes les coordonnées X et Y des
sommets tombent sur une sous-grille de 0,25 m et toutes les hauteurs sur Z_BREAKS : deux pièces qui
se touchent, dans n'importe quel sens et à n'importe quelle rotation de 90°, se raccordent sommet à
sommet. Avant : -Y Blender (+Z Unity), côté chaussée.

Niveaux : chaussée 0,10 m, trottoir 0,25 m (bordure de 0,15 m), pierre de bordure 0,27 m,
caniveau 0,07 puis 0,04 m contre la bordure, marche 0,40 m (contremarche de 0,15 m sur le trottoir).

Pièces (empreinte X x Y) :
- Road (2 x 2), Sidewalk (2 x 2) ;
- Curb (2 x 1) : pierre de 0,25 m côté -Y, puis trottoir ;
- Gutter (2 x 1) : niveau chaussée côté -Y, rigole en deux paliers côté +Y (contre la bordure) ;
- Step (2 x 1) : marche posée au sol, à placer sur la rangée de trottoir devant une porte.
Les pièces 2 x 1 ont leur centre au milieu d'une cellule : elles se placent à 0,5 m près.

Géométrie : surface d'un empilement de cellules (pas de face interne ni de dessous). UV projetées par
axe, 64 px/m (textures de 256 px). Ombrage ambiant en couleurs de sommet ("Col") contre la pièce et
le plan de la chaussée (AO_FLOOR), la pièce répétée sur X pour que les raccords d'une rangée
gardent la même teinte, portée AO_DISTANCE.
Colliders : boîtes exactes dans un objet COL_<pièce>, enfant du mesh.

Contrôles (échec = code de sortie 1) : moins de MAX_TRIS triangles, transformations appliquées,
origine au sol, sommets sur la sous-grille ; assemblage d'une rue de 4 m (trottoir, bordure,
caniveau, 2 chaussées, puis le côté opposé tourné de 180°, deux marches) : aucune face qui en
recouvre une autre autrement qu'exactement (faces de contact retirées), aucune arête ouverte hors
du pied après soudure, écart de teinte aux raccords sous SEAM_COLOR_TOL.

Sorties :
- Assets/_Project/Art/Models/Kit/SM_KitGround_<Pièce>.fbx
- Docs/kit_ground_preview.png : les 5 pièces et la rue assemblée.

Exécution :
    blender --background --factory-startup --python-exit-code 1 --python gen_kit_ground.py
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
OUT_DIR = os.path.join(ROOT, "Assets", "_Project", "Art", "Models", "Kit")
PREVIEW = os.path.join(ROOT, "Docs", "kit_ground_preview.png")
TEXTURES = os.path.join(ROOT, "Assets", "_Project", "Art", "Textures")

SUB = 0.25                       # sous-grille des sommets en X et Y
ROAD = 0.10
WALK = 0.25
CURB = 0.27
GUTTER = (0.07, 0.04)
STEP = 0.40

PX_PER_M = 64
TEXTURE_PX = 256
UV_SCALE = PX_PER_M / TEXTURE_PX

MAX_TRIS = 800
AO_SAMPLES = 16
AO_DISTANCE = 0.75
AO_MIN = 0.35
AO_SEED = 1986
AO_FLOOR = 0.10                  # plan de la chaussée, commun à toutes les pièces
SEAM_COLOR_TOL = 0.02
EPS = 1e-4

Z_BREAKS = [0.0, GUTTER[1], GUTTER[0], ROAD, WALK, CURB, STEP]
XS = [-1.0 + SUB * i for i in range(9)]
YS_2 = XS
YS_1 = [-0.5 + SUB * i for i in range(5)]


def top_curb(y):
    return CURB if y < -0.25 else WALK


def top_gutter(y):
    return ROAD if y < 0.0 else (GUTTER[0] if y < 0.25 else GUTTER[1])


# Hauteur du dessus en fonction de y, texture de la planche.
PIECES = {
    "Road": dict(ys=YS_2, top=lambda y: ROAD, texture="T_Asphalt"),
    "Gutter": dict(ys=YS_1, top=top_gutter, texture="T_Asphalt"),
    "Curb": dict(ys=YS_1, top=top_curb, texture="T_Concrete"),
    "Sidewalk": dict(ys=YS_2, top=lambda y: WALK, texture="T_Concrete"),
    "Step": dict(ys=YS_1, top=lambda y: STEP, texture="T_Concrete"),
}

COLLIDERS = {
    "Road": [(-1, -1, 0, 1, 1, ROAD)],
    "Gutter": [(-1, -0.5, 0, 1, 0, ROAD), (-1, 0, 0, 1, 0.25, GUTTER[0]),
               (-1, 0.25, 0, 1, 0.5, GUTTER[1])],
    "Curb": [(-1, -0.5, 0, 1, -0.25, CURB), (-1, -0.25, 0, 1, 0.5, WALK)],
    "Sidewalk": [(-1, -1, 0, 1, 1, WALK)],
    "Step": [(-1, -0.5, 0, 1, 0.5, STEP)],
}


# --- Géométrie (mêmes règles que gen_kit_walls.py) ----------------------------

def cell_faces(xs, ys, zs, solid):
    """Quads (4 sommets, normale) de la surface des cellules pleines ; pas de face sous z = 0."""
    nx, ny, nz = len(xs) - 1, len(ys) - 1, len(zs) - 1
    full = {}
    for i in range(nx):
        for j in range(ny):
            for k in range(nz):
                c = ((xs[i] + xs[i + 1]) / 2, (ys[j] + ys[j + 1]) / 2, (zs[k] + zs[k + 1]) / 2)
                full[i, j, k] = solid(*c)

    quads = []
    for (i, j, k), f in full.items():
        if not f:
            continue
        x0, x1, y0, y1, z0, z1 = xs[i], xs[i + 1], ys[j], ys[j + 1], zs[k], zs[k + 1]
        sides = [
            ((1, 0, 0), (i + 1, j, k), [(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)]),
            ((-1, 0, 0), (i - 1, j, k), [(x0, y0, z0), (x0, y1, z0), (x0, y1, z1), (x0, y0, z1)]),
            ((0, 1, 0), (i, j + 1, k), [(x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)]),
            ((0, -1, 0), (i, j - 1, k), [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)]),
            ((0, 0, 1), (i, j, k + 1), [(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]),
            ((0, 0, -1), (i, j, k - 1), [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0)]),
        ]
        for normal, nb, verts in sides:
            if full.get(nb, False):
                continue
            if normal[2] < 0 and k == 0:
                continue  # dessous posé au sol
            verts = [Vector(v) for v in verts]
            if (verts[1] - verts[0]).cross(verts[2] - verts[1]).dot(Vector(normal)) < 0:
                verts.reverse()
            quads.append((verts, Vector(normal)))
    return quads


def face_uv(co, n):
    """Projection par axe dominant, 64 px/m, sans miroir vu de l'extérieur."""
    ax = max(range(3), key=lambda a: abs(n[a]))
    s = 1.0 if n[ax] > 0 else -1.0
    if ax == 0:
        u, v = s * co.y, co.z
    elif ax == 1:
        u, v = -s * co.x, co.z
    else:
        u, v = co.x, s * co.y
    return (u * UV_SCALE, v * UV_SCALE)


def build_mesh(name, quads):
    bm = bmesh.new()
    verts = {}

    def vert(co):
        key = tuple(round(c, 5) for c in co)
        if key not in verts:
            verts[key] = bm.verts.new(co)
        return verts[key]

    for vs, _ in quads:
        bm.faces.new([vert(v) for v in vs])
    bm.normal_update()
    uv = bm.loops.layers.uv.new("UVMap")
    for f in bm.faces:
        for loop in f.loops:
            loop[uv].uv = face_uv(loop.vert.co, f.normal)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    return mesh


def hemisphere_dirs(count, seed):
    """count x count directions cosinus-pondérées autour de +Z, stratifiées, tirage fixe."""
    rng = random.Random(seed)
    dirs = []
    for a in range(count * count):
        r1 = (a // count + rng.random()) / count
        r2 = (a % count + rng.random()) / count
        r, phi = math.sqrt(r1), 2 * math.pi * r2
        dirs.append(Vector((r * math.cos(phi), r * math.sin(phi), math.sqrt(max(0.0, 1 - r1)))))
    return dirs


def bake_ao(mesh):
    """Occlusion ambiante par coin, écrite dans l'attribut "Col".

    Occulteurs : le plan de la chaussée (AO_FLOOR) et la pièce répétée sur X (copies à ±2 m), pour
    qu'un bout de pièce voie la même chose que le début de la suivante dans une rangée ; les faces
    de bout (x = ±1), visibles seulement en fin de rangée, ne voient que la pièce seule.
    """
    def tree_of(offsets):
        bm = bmesh.new()
        for dx in offsets:
            tmp = mesh.copy()
            tmp.transform(Matrix.Translation((dx, 0, 0)))
            bm.from_mesh(tmp)
            bpy.data.meshes.remove(tmp)
        tree = BVHTree.FromBMesh(bm)
        bm.free()
        return tree

    trees = {"self": tree_of([0.0]), "run": tree_of([-2.0, 0.0, 2.0])}
    base = hemisphere_dirs(AO_SAMPLES, AO_SEED)
    cache = {}

    def ao_at(co, n, which):
        key = (tuple(round(c, 4) for c in co), tuple(round(c, 3) for c in n), which)
        if key in cache:
            return cache[key]
        tree = trees[which]
        rot = Vector((0, 0, 1)).rotation_difference(n).to_matrix()
        origin = co + n * 1e-3
        hits = 0
        for d in base:
            d = rot @ d
            if d.z < -1e-6 and origin.z > AO_FLOOR and (AO_FLOOR - origin.z) / d.z < AO_DISTANCE:
                hits += 1
                continue
            if tree.ray_cast(origin, d, AO_DISTANCE)[0] is not None:
                hits += 1
        value = AO_MIN + (1 - AO_MIN) * (1 - hits / len(base))
        cache[key] = value
        return value

    attr = mesh.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
    for poly in mesh.polygons:
        end_face = abs(poly.normal.x) > 0.5 and abs(abs(poly.center.x) - 1.0) < EPS
        which = "self" if end_face else "run"
        for li in poly.loop_indices:
            co = mesh.vertices[mesh.loops[li].vertex_index].co
            a = ao_at(co, poly.normal, which)
            attr.data[li].color_srgb = (a, a, a, 1.0)
    mesh.color_attributes.active_color = attr
    return mesh


def box_quads(b):
    x0, y0, z0, x1, y1, z1 = b
    return cell_faces([x0, x1], [y0, y1], [z0, z1], lambda *_: True) + [
        ([Vector((x0, y0, z0)), Vector((x0, y1, z0)), Vector((x1, y1, z0)), Vector((x1, y0, z0))],
         Vector((0, 0, -1)))]


def make_piece(key):
    spec = PIECES[key]
    top = spec["top"]
    name = hc.asset_name("static_mesh", f"KitGround_{key}")
    mesh = build_mesh(name, cell_faces(XS, spec["ys"], Z_BREAKS, lambda x, y, z: z < top(y)))
    bake_ao(mesh)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)

    col_quads = [q for b in COLLIDERS[key] for q in box_quads(b)]
    col_name = f"{hc.PREFIXES['collider']}KitGround_{key}"
    col = bpy.data.objects.new(col_name, build_mesh(col_name, col_quads))
    bpy.context.collection.objects.link(col)
    col.parent = obj
    col.display_type = "WIRE"
    return obj, col


def tri_count(mesh):
    return sum(len(p.vertices) - 2 for p in mesh.polygons)


def on_grid(mesh):
    def snapped(v, step):
        return abs(v / step - round(v / step)) < 1e-4

    zs = set(Z_BREAKS)
    return all(snapped(v.co.x, SUB) and snapped(v.co.y, SUB)
               and any(abs(v.co.z - z) < 1e-5 for z in zs) for v in mesh.vertices)


# --- Contrôles ---------------------------------------------------------------

def street_layout():
    """Rue de 4 m sur X (colonnes x = 1 et 3) : (pièce, centre, rotation Z en degrés)."""
    rows = [("Sidewalk", -4.0, 180), ("Curb", -2.5, 180), ("Gutter", -1.5, 180),
            ("Road", 0.0, 0), ("Road", 2.0, 0), ("Gutter", 3.5, 0), ("Curb", 4.5, 0),
            ("Sidewalk", 6.0, 0)]
    layout = [(key, (x, y), rot) for key, y, rot in rows for x in (1.0, 3.0)]
    layout += [("Step", (1.0, 7.5), 0), ("Step", (3.0, -5.5), 180)]
    return layout


def placement(pos, rot_deg):
    return Matrix.Translation((pos[0], pos[1], 0)) @ Matrix.Rotation(math.radians(rot_deg), 4, "Z")


def rect(vs):
    """Face axiale -> (axe normal, position, bornes sur les deux autres axes)."""
    spans = [(min(v[a] for v in vs), max(v[a] for v in vs)) for a in range(3)]
    ax = min(range(3), key=lambda a: spans[a][1] - spans[a][0])
    others = [a for a in range(3) if a != ax]
    return ax, round(spans[ax][0], 4), [spans[a] for a in others]


def check_assembly(pieces):
    """Assemble la rue test : raccords exacts, surfaces continues, même teinte. Renvoie les erreurs."""
    errors = []
    faces = []
    colors = {}
    for key, pos, rot in street_layout():
        m = placement(pos, rot)
        mesh = pieces[key][0].data
        attr = mesh.color_attributes["Col"]
        nm = m.to_3x3()
        for poly in mesh.polygons:
            vs = [m @ mesh.vertices[i].co for i in poly.vertices]
            n = (nm @ poly.normal).normalized()
            faces.append((vs, n))
            for li, v in zip(poly.loop_indices, vs):
                k = (tuple(round(c, 3) for c in v), tuple(round(c, 2) for c in n))
                colors.setdefault(k, []).append(attr.data[li].color_srgb[0])

    def fkey(vs):
        return frozenset(tuple(round(c, 4) for c in v) for v in vs)

    counts = {}
    for vs, _ in faces:
        counts[fkey(vs)] = counts.get(fkey(vs), 0) + 1
    joints = sum(1 for c in counts.values() if c == 2)
    if any(c > 2 for c in counts.values()):
        errors.append("assemblage : plus de deux faces sur les mêmes sommets")
    rest = [(vs, n) for vs, n in faces if counts[fkey(vs)] == 1]

    # Deux faces restantes dans le même plan qui se recouvrent : raccord inexact (bouts décalés,
    # découpes différentes) ou pièces qui s'interpénètrent.
    planes = {}
    for vs, n in rest:
        ax, pos, bounds = rect(vs)
        planes.setdefault((ax, pos), []).append(bounds)
    overlaps = 0
    for rects in planes.values():
        for a in range(len(rects)):
            for b in range(a + 1, len(rects)):
                (a0, a1), (a2, a3) = rects[a]
                (b0, b1), (b2, b3) = rects[b]
                if min(a1, b1) - max(a0, b0) > EPS and min(a3, b3) - max(a2, b2) > EPS:
                    overlaps += 1
    if overlaps:
        errors.append(f"assemblage : {overlaps} paires de faces superposées")

    bm = bmesh.new()
    for vs, _ in rest:
        bm.faces.new([bm.verts.new(v) for v in vs])
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=EPS)
    open_edges = [e for e in bm.edges if len(e.link_faces) == 1]
    gaps = [e for e in open_edges if any(abs(v.co.z) > EPS for v in e.verts)]
    if gaps:
        e = gaps[0]
        errors.append(f"assemblage : {len(gaps)} arêtes ouvertes hors du pied, "
                      f"ex. {tuple(e.verts[0].co)} - {tuple(e.verts[1].co)}")
    if joints == 0:
        errors.append("assemblage : aucune face de contact")
    worst = max((max(c) - min(c) for c in colors.values() if len(c) > 1), default=0.0)
    if worst > SEAM_COLOR_TOL:
        errors.append(f"assemblage : écart de teinte aux raccords {worst:.3f} > {SEAM_COLOR_TOL}")
    bm.free()
    print(f"GEN_KIT_GROUND: rue 4 m, {len(street_layout())} pièces, {joints} faces de contact, "
          f"{overlaps} superposition, {len(gaps)} arête ouverte, écart de teinte max {worst:.3f}")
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
        tex.image = bpy.data.images.load(os.path.join(TEXTURES, texture + ".png"))
        tex.interpolation = "Closest"
        nt.links.new(tex.outputs["Color"], mul.inputs[6])
    nt.links.new(vc.outputs["Color"], mul.inputs[7])
    nt.links.new(mul.outputs[2], bsdf.inputs["Base Color"])
    return mat


def flat_material(name, rgb):
    mat = bpy.data.materials.new(name)
    mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*rgb, 1)
    return mat


def add_label(text, loc, size=0.22):
    curve = bpy.data.curves.new(f"Label_{text}", "FONT")
    curve.body = text
    curve.size = size
    curve.align_x = "CENTER"
    obj = bpy.data.objects.new(curve.name, curve)
    obj.location = loc
    obj.rotation_euler = (math.radians(90), 0, 0)
    obj.data.materials.append(flat_material("M_Label", (0.9, 0.85, 0.6)))
    bpy.context.collection.objects.link(obj)


def render_preview(pieces):
    scene = bpy.context.scene
    ao_mat = preview_material("M_KitPreview_AO", None)
    tex_mats = {t: preview_material(f"M_KitPreview_{t}", t)
                for t in {spec["texture"] for spec in PIECES.values()}}
    for obj, col in pieces.values():
        obj.data.materials.append(ao_mat)
        col.hide_render = True

    # Devant : les 5 pièces, ombrage ambiant seul. Derrière : la rue assemblée et texturée.
    for idx, key in enumerate(PIECES):
        obj = pieces[key][0]
        x = -6.0 + idx * 3.0
        obj.location = (x, -9.0, 0)
        add_label(f"{obj.name}", (x, -10.8, 0.02), 0.2)
        add_label(f"{tri_count(obj.data)} tris", (x, -10.8, 0.3), 0.2)
    for n, (key, pos, rot) in enumerate(street_layout()):
        inst = bpy.data.objects.new(f"Street_{n}", pieces[key][0].data)
        inst.matrix_world = (Matrix.Translation((0, -1, 0)) @ Matrix.Rotation(math.pi / 2, 4, "Z")
                             @ Matrix.Translation((-2, -1, 0)) @ placement(pos, rot))
        bpy.context.collection.objects.link(inst)
        inst.material_slots[0].link = "OBJECT"
        inst.material_slots[0].material = tex_mats[PIECES[key]["texture"]]

    bpy.ops.mesh.primitive_plane_add(size=60, location=(0, 0, -0.001))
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
    cam.location = (0.0, -22.0, 12.0)
    cam.data.lens = 40
    bpy.context.collection.objects.link(cam)
    target = Vector((0.0, -4.5, 0.0))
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
    pieces = {key: make_piece(key) for key in PIECES}

    errors = []
    for key, (obj, col) in pieces.items():
        tris = tri_count(obj.data)
        print(f"GEN_KIT_GROUND: {obj.name} {tris} tris, collider {tri_count(col.data)} tris")
        if tris >= MAX_TRIS:
            errors.append(f"{obj.name} : {tris} triangles (max {MAX_TRIS - 1})")
        if not hc.transforms_applied(obj) or not hc.origin_on_ground(obj):
            errors.append(f"{obj.name} : transformations ou origine non conformes")
        if not on_grid(obj.data):
            errors.append(f"{obj.name} : sommets hors de la sous-grille")
    errors += check_assembly(pieces)
    if errors:
        raise AssertionError("gen_kit_ground : " + " ; ".join(errors))

    for key, (obj, col) in pieces.items():
        path = hc.export_fbx(os.path.join(OUT_DIR, f"{obj.name}.fbx"), [obj, col])
        print(f"GEN_KIT_GROUND: export {path}")

    render_preview(pieces)
    print(f"GEN_KIT_GROUND: OK planche {PREVIEW}")


main()

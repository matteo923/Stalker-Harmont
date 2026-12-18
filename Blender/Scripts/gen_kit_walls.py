"""Kit modulaire, murs : mur plein, mur à fenêtre, mur à porte, angle.

Grille de 1 m. Murs de 2 m de long, 3 m de haut, 0,2 m d'épaisseur, centrés sur la ligne de grille ;
leurs extrémités tombent sur les nœuds de la grille (origine au centre de la base, x de -1 à +1).
L'angle est un L dont les deux bras de 1 m partent du nœud vers +X et +Y ; son origine est le nœud
(croisement des axes des murs), au sol, pour qu'il se pose sur la grille comme les murs ;
dans Unity ses bras partent vers -X et -Z (avant -Y Blender = +Z Unity).
Avant des murs : -Y Blender (+Z Unity).

Géométrie : surface d'un empilement de cellules sur une grille irrégulière (pas de 0,25 m en
longueur, coupures en hauteur aux appuis et linteaux) : pas de face interne, pas de jonction en T,
mêmes coupures aux extrémités de toutes les pièces pour que les bouts se raccordent sommet à sommet.
Pas de face de dessous (posée sur le sol).

- UV projetées par axe, 64 px/m pour des textures de 256 px (1 UV = 4 m).
- Ombrage ambiant en couleurs de sommet (attribut "Col", par coin) : rayons sur l'hémisphère contre
  la pièce et le sol, portée limitée (AO_DISTANCE) pour que les raccords entre pièces gardent la
  même teinte.
- Colliders : boîtes simples dans un objet COL_<pièce>, enfant du mesh (MeshCollider à l'import).

Contrôles (échec = code de sortie 1) : moins de MAX_TRIS triangles par pièce, transformations
appliquées, origine au sol ; assemblage d'une pièce de 4 x 4 m (4 angles, 4 murs) : chaque bout de
mur recouvre exactement le bout voisin (56 faces de contact, aucun jour ni décalage), et une fois ces
faces retirées et les sommets soudés, aucune arête ouverte hors du pied (surfaces continues) ;
écart de couleur aux raccords sous SEAM_COLOR_TOL.

Sorties :
- Assets/_Project/Art/Models/Kit/SM_KitWall_<Pièce>.fbx
- Docs/kit_walls_preview.png : les 4 pièces et la pièce assemblée.

Exécution :
    blender --background --factory-startup --python-exit-code 1 --python gen_kit_walls.py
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
PREVIEW = os.path.join(ROOT, "Docs", "kit_walls_preview.png")
PREVIEW_TEXTURE = os.path.join(ROOT, "Assets", "_Project", "Art", "Textures", "T_Concrete.png")

GRID = 1.0
LENGTH = 2.0
HEIGHT = 3.0
THICK = 0.2
HALF_T = THICK * 0.5
OPENING_X = (-0.5, 0.5)          # fenêtre et porte : 1 m de large, centrées
WINDOW_Z = (1.0, 2.2)            # appui à 1 m, linteau à 2,2 m
DOOR_Z = (0.0, 2.2)

PX_PER_M = 64
TEXTURE_PX = 256
UV_SCALE = PX_PER_M / TEXTURE_PX

MAX_TRIS = 800
AO_SAMPLES = 16          # 16 x 16 directions stratifiées
AO_DISTANCE = 0.75
AO_MIN = 0.35                    # teinte d'un sommet entièrement occulté
AO_SEED = 1986
SEAM_COLOR_TOL = 0.02
EPS = 1e-4

# Coupures communes à toutes les pièces (les bouts doivent coïncider).
Z_BREAKS = [0.0, 0.2, 0.5, WINDOW_Z[0], 1.6, WINDOW_Z[1], 2.6, HEIGHT]
WALL_X = [-1.0 + 0.25 * i for i in range(9)]
WALL_Y = [-HALF_T, HALF_T]
ARM_BREAKS = [-HALF_T, HALF_T, 0.25, 0.5, 0.75, 1.0]


def in_range(v, lo_hi):
    return lo_hi[0] < v < lo_hi[1]


PIECES = {
    "Plain": dict(xs=WALL_X, ys=WALL_Y, solid=lambda x, y, z: True),
    "Window": dict(xs=WALL_X, ys=WALL_Y,
                   solid=lambda x, y, z: not (in_range(x, OPENING_X) and in_range(z, WINDOW_Z))),
    "Door": dict(xs=WALL_X, ys=WALL_Y,
                 solid=lambda x, y, z: not (in_range(x, OPENING_X) and in_range(z, DOOR_Z))),
    "Corner": dict(xs=ARM_BREAKS, ys=ARM_BREAKS,
                   solid=lambda x, y, z: (abs(y) < HALF_T) or (abs(x) < HALF_T)),
}

# Colliders : boîtes (xmin, ymin, zmin, xmax, ymax, zmax).
COLLIDERS = {
    "Plain": [(-1, -HALF_T, 0, 1, HALF_T, HEIGHT)],
    "Window": [(-1, -HALF_T, 0, -0.5, HALF_T, HEIGHT), (0.5, -HALF_T, 0, 1, HALF_T, HEIGHT),
               (-0.5, -HALF_T, 0, 0.5, HALF_T, WINDOW_Z[0]),
               (-0.5, -HALF_T, WINDOW_Z[1], 0.5, HALF_T, HEIGHT)],
    "Door": [(-1, -HALF_T, 0, -0.5, HALF_T, HEIGHT), (0.5, -HALF_T, 0, 1, HALF_T, HEIGHT),
             (-0.5, -HALF_T, DOOR_Z[1], 0.5, HALF_T, HEIGHT)],
    "Corner": [(-HALF_T, -HALF_T, 0, 1, HALF_T, HEIGHT), (-HALF_T, HALF_T, 0, HALF_T, 1, HEIGHT)],
}


# --- Géométrie ---------------------------------------------------------------

def cell_faces(xs, ys, zs, solid):
    """Quads (4 sommets, normale) de la surface des cellules pleines ; pas de face sous z = 0."""
    nx, ny, nz = len(xs) - 1, len(ys) - 1, len(zs) - 1
    full = {}
    for i in range(nx):
        for j in range(ny):
            for k in range(nz):
                c = ((xs[i] + xs[i + 1]) / 2, (ys[j] + ys[j + 1]) / 2, (zs[k] + zs[k + 1]) / 2)
                full[i, j, k] = solid(*c)

    def is_full(i, j, k):
        return full.get((i, j, k), False)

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
            if is_full(*nb):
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
        rot = Vector((0, 0, 1)).rotation_difference(n).to_matrix()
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


def box_quads(b):
    x0, y0, z0, x1, y1, z1 = b
    return cell_faces([x0, x1], [y0, y1], [z0, z1], lambda *_: True) + [
        ([Vector((x0, y0, z0)), Vector((x0, y1, z0)), Vector((x1, y1, z0)), Vector((x1, y0, z0))],
         Vector((0, 0, -1)))]


def make_piece(key):
    spec = PIECES[key]
    name = hc.asset_name("static_mesh", f"KitWall_{key}")
    mesh = build_mesh(name, cell_faces(spec["xs"], spec["ys"], Z_BREAKS, spec["solid"]))
    bake_ao(mesh)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)

    col_quads = [q for b in COLLIDERS[key] for q in box_quads(b)]
    col_name = f"{hc.PREFIXES['collider']}KitWall_{key}"
    col = bpy.data.objects.new(col_name, build_mesh(col_name, col_quads))
    bpy.context.collection.objects.link(col)
    col.parent = obj
    col.display_type = "WIRE"
    return obj, col


def tri_count(mesh):
    return sum(len(p.vertices) - 2 for p in mesh.polygons)


# --- Contrôles ---------------------------------------------------------------

def room_layout():
    """Pièce 4 x 4 m : (pièce, position du nœud/centre, rotation Z en degrés)."""
    return [
        ("Corner", (0, 0), 0), ("Corner", (4, 0), 90), ("Corner", (4, 4), 180), ("Corner", (0, 4), 270),
        ("Plain", (2, 0), 0), ("Window", (4, 2), 90), ("Door", (2, 4), 180), ("Plain", (0, 2), 270),
    ]


def placement(pos, rot_deg):
    return Matrix.Translation((pos[0], pos[1], 0)) @ Matrix.Rotation(math.radians(rot_deg), 4, "Z")


def check_assembly(pieces):
    """Assemble la pièce test : aucun jour, raccords de même teinte. Renvoie la liste des erreurs."""
    errors = []
    faces = []
    colors = {}
    for key, pos, rot in room_layout():
        m = placement(pos, rot)
        mesh = pieces[key][0].data
        attr = mesh.color_attributes["Col"]
        nm = m.to_3x3()
        for poly in mesh.polygons:
            vs = [m @ mesh.vertices[i].co for i in poly.vertices]
            n = (nm @ poly.normal).normalized()
            faces.append(vs)
            for li, v in zip(poly.loop_indices, vs):
                k = (tuple(round(c, 3) for c in v), tuple(round(c, 2) for c in n))
                colors.setdefault(k, []).append(attr.data[li].color_srgb[0])

    # Faces de contact : deux faces sur les mêmes positions (bouts face à face). On les retire,
    # puis on soude : chaque pièce seule est fermée (hors dessous), donc une fois les bouts retirés
    # toute arête ouverte au-dessus du sol trahit une surface discontinue (jonction en T, décalage).
    def fkey(vs):
        return frozenset(tuple(round(c, 4) for c in v) for v in vs)

    counts = {}
    for vs in faces:
        counts[fkey(vs)] = counts.get(fkey(vs), 0) + 1
    joints = sum(1 for c in counts.values() if c == 2)
    bm = bmesh.new()
    for vs in faces:
        if counts[fkey(vs)] == 1:
            bm.faces.new([bm.verts.new(v) for v in vs])
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=EPS)

    expected_joints = 8 * (len(Z_BREAKS) - 1)  # 8 raccords, une face par tranche de hauteur
    open_edges = [e for e in bm.edges if len(e.link_faces) == 1]
    gaps = [e for e in open_edges if any(abs(v.co.z) > EPS for v in e.verts)]
    if gaps:
        e = gaps[0]
        errors.append(f"assemblage : {len(gaps)} arêtes ouvertes hors du pied, "
                      f"ex. {tuple(e.verts[0].co)} - {tuple(e.verts[1].co)}")
    if joints != expected_joints or any(c > 2 for c in counts.values()):
        errors.append(f"assemblage : {joints} faces de contact, {expected_joints} attendues")
    worst = max((max(c) - min(c) for c in colors.values() if len(c) > 1), default=0.0)
    if worst > SEAM_COLOR_TOL:
        errors.append(f"assemblage : écart de teinte aux raccords {worst:.3f} > {SEAM_COLOR_TOL}")
    bm.free()
    print(f"GEN_KIT_WALLS: assemblage 4 x 4 m, {joints}/{expected_joints} faces de contact, "
          f"{len(gaps)} arête ouverte, "
          f"écart de teinte max {worst:.3f}")
    return errors


# --- Planche -----------------------------------------------------------------

def preview_material(name, textured):
    """Couleur de sommet seule, ou multipliée par T_Concrete (plus proche voisin)."""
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
    mul.inputs[6].default_value = (0.55, 0.55, 0.55, 1.0)  # gris moyen sans texture
    if textured:
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = bpy.data.images.load(PREVIEW_TEXTURE)
        tex.interpolation = "Closest"
        nt.links.new(tex.outputs["Color"], mul.inputs[6])
    nt.links.new(vc.outputs["Color"], mul.inputs[7])
    nt.links.new(mul.outputs[2], bsdf.inputs["Base Color"])
    return mat


def flat_material(name, rgb):
    mat = bpy.data.materials.new(name)
    mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*rgb, 1)
    return mat


def add_label(text, loc, size=0.35):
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
    ao_mat = preview_material("M_KitPreview_AO", False)
    tex_mat = preview_material("M_KitPreview_Concrete", True)
    for obj, col in pieces.values():
        obj.data.materials.append(ao_mat)
        col.hide_render = True

    # Devant : les 4 pièces, ombrage ambiant seul. Derrière : la pièce 4 x 4 m texturée, tournée
    # pour montrer porte et fenêtre.
    for idx, key in enumerate(PIECES):
        obj = pieces[key][0]
        obj.location = (-6 + idx * 4 + (0.0 if key != "Corner" else -0.45), -2, 0)
        add_label(f"{obj.name}  {tri_count(obj.data)} tris", (-6 + idx * 4, -2.6, 0.02), 0.22)
    for n, (key, pos, rot) in enumerate(room_layout()):
        inst = bpy.data.objects.new(f"Room_{n}", pieces[key][0].data)
        inst.matrix_world = (Matrix.Translation((2, 7, 0)) @ Matrix.Rotation(math.pi, 4, "Z")
                            @ placement(pos, rot))
        bpy.context.collection.objects.link(inst)
        inst.material_slots[0].link = "OBJECT"
        inst.material_slots[0].material = tex_mat

    bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 0, 0))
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
    cam.location = (-9.5, -13.5, 9.0)
    cam.data.lens = 35
    bpy.context.collection.objects.link(cam)
    target = Vector((-0.5, 1.2, 1.0))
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
        print(f"GEN_KIT_WALLS: {obj.name} {tris} tris, collider {tri_count(col.data)} tris")
        if tris >= MAX_TRIS:
            errors.append(f"{obj.name} : {tris} triangles (max {MAX_TRIS - 1})")
        if not hc.transforms_applied(obj) or not hc.origin_on_ground(obj):
            errors.append(f"{obj.name} : transformations ou origine non conformes")
    errors += check_assembly(pieces)
    if errors:
        raise AssertionError("gen_kit_walls : " + " ; ".join(errors))

    for key, (obj, col) in pieces.items():
        path = hc.export_fbx(os.path.join(OUT_DIR, f"{obj.name}.fbx"), [obj, col])
        print(f"GEN_KIT_WALLS: export {path}")

    render_preview(pieces)
    print(f"GEN_KIT_WALLS: OK planche {PREVIEW}")


if __name__ == "__main__":  # importable par d'autres scripts (gen_bar_facade.py)
    main()

"""Artefacts : trois petites formes étranges low-poly à matière émissive.

Conventions de harmont_common : mètres, transformations appliquées, origine au sol (centre de la
base), préfixes SM_ / M_, export FBX Unity (avant -Y Blender = +Z Unity). Ombrage plat (facettes).

Pièces (moins de MAX_TRIS triangles chacune, graine fixe) :
- Goutte (gravité, bleu) : goutte renversée, pointe en bas, vrillée d'un anneau de section en
  section, entourée d'un anneau incliné qui flotte sans la toucher. ~16 cm.
- Braise (gelée, orange) : noyau bosselé (icosphère déformée) hérissé d'éclats en bipyramides
  pentagonales. ~15 cm.
- Noeud (cheveux d'ange, blanc) : noeud de trèfle en tube à section carrée (repère de Frenet,
  périodique). ~22 cm.

Matière : un matériau M_Artifact_<Pièce> (couleur sombre, émission de la teinte de lueur) et un
masque d'émission en couleurs de sommet (attribut "Col", gris, par coin) : 1 = pleine lueur,
valeurs basses = croûte peu lumineuse. Les teintes reprennent les lueurs des ArtifactData
(Build Items). Pas d'UV : matière unie.

Contrôles (échec = code de sortie 1) : moins de MAX_TRIS triangles, transformations appliquées,
origine au sol, chaque partie fermée (aucune arête ouverte ou non manifold) et orientée vers
l'extérieur (volume signé > 0), taille dans [SIZE_MIN ; SIZE_MAX].

Sorties :
- Assets/_Project/Art/Models/Artifacts/SM_Artifact_<Pièce>.fbx
- Docs/artifacts_preview.png : en haut à la lumière du jour (argile), en bas dans le noir (émission
  et lueur), triangles et repère de 10 cm.

Exécution :
    blender --background --factory-startup --python-exit-code 1 --python gen_artifacts.py
"""

import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import harmont_common as hc  # noqa: E402

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
OUT_DIR = os.path.join(ROOT, "Assets", "_Project", "Art", "Models", "Artifacts")
PREVIEW = os.path.join(ROOT, "Docs", "artifacts_preview.png")

MAX_TRIS = 300
SIZE_MIN, SIZE_MAX = 0.08, 0.30
SEED = 1986
EMISSION_STRENGTH = 2.5

# Teintes de lueur (normalisées) : mêmes teintes que les ArtifactData de Build Items.
GLOW = {
    "Goutte": (0.35, 0.45, 1.6),
    "Braise": (1.8, 0.6, 0.15),
    "Noeud": (1.3, 1.4, 1.6),
}


# --- Parties : (sommets, faces, masque d'émission) ---------------------------

def lathe(profile, sides, twist):
    """Solide de révolution autour de Z : profile = [(z, r)], pôles aux bouts (r = 0)."""
    verts, faces = [], []
    rings = []
    for i, (z, r) in enumerate(profile):
        if r == 0.0:
            rings.append([len(verts)])
            verts.append(Vector((0, 0, z)))
            continue
        ring = []
        for k in range(sides):
            a = 2 * math.pi * k / sides + i * twist
            ring.append(len(verts))
            verts.append(Vector((r * math.cos(a), r * math.sin(a), z)))
        rings.append(ring)
    for lo, hi in zip(rings, rings[1:]):
        if len(lo) == 1:
            faces += [(lo[0], hi[(k + 1) % sides], hi[k]) for k in range(sides)]
        elif len(hi) == 1:
            faces += [(lo[k], lo[(k + 1) % sides], hi[0]) for k in range(sides)]
        else:
            faces += [(lo[k], lo[(k + 1) % sides], hi[(k + 1) % sides], hi[k]) for k in range(sides)]
    return verts, faces


def torus(major, minor, n_major, n_minor, matrix):
    verts, faces = [], []
    for i in range(n_major):
        u = 2 * math.pi * i / n_major
        for j in range(n_minor):
            v = 2 * math.pi * j / n_minor + math.pi / n_minor
            r = major + minor * math.cos(v)
            verts.append(matrix @ Vector((r * math.cos(u), r * math.sin(u), minor * math.sin(v))))
    for i in range(n_major):
        for j in range(n_minor):
            a, b = i * n_minor, ((i + 1) % n_major) * n_minor
            faces.append((a + j, b + j, b + (j + 1) % n_minor, a + (j + 1) % n_minor))
    return verts, faces


def goutte(rng):
    h, r_max, steps = 0.15, 0.045, 7
    profile = [(0.0, 0.0)]
    for i in range(1, steps):
        t = i / steps
        # Pointe en bas, ventre arrondi en haut.
        profile.append((h * t, r_max * math.sin(math.pi * t ** 0.7) * t ** 0.35))
    profile.append((h, 0.0))
    drop = lathe(profile, 8, math.radians(22))
    ring_m = (Matrix.Translation((0, 0, 0.62 * h))
              @ Matrix.Rotation(math.radians(24), 4, "X")
              @ Matrix.Rotation(math.radians(-15), 4, "Y"))
    ring = torus(0.068, 0.006, 12, 4, ring_m)
    return [(*drop, 1.0), (*ring, 0.55)]


def bipyramid(base, tip, radius, sides, roll):
    axis = (tip - base).normalized()
    side = axis.orthogonal().normalized()
    up = axis.cross(side)
    mid = base.lerp(tip, 0.3)
    verts = [base, tip]
    for k in range(sides):
        a = 2 * math.pi * k / sides + roll
        verts.append(mid + radius * (math.cos(a) * side + math.sin(a) * up))
    faces = []
    for k in range(sides):
        a, b = 2 + k, 2 + (k + 1) % sides
        faces.append((0, b, a))
        faces.append((1, a, b))
    return verts, faces


def braise(rng):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.045)
    for v in bm.verts:
        v.co *= rng.uniform(0.78, 1.18)
    core = ([v.co.copy() for v in bm.verts], [tuple(v.index for v in f.verts) for f in bm.faces])
    bm.free()
    parts = [(*core, 0.12)]
    for i in range(6):
        theta = 2 * math.pi * i / 6 + rng.uniform(-0.3, 0.3)
        phi = math.radians(rng.uniform(15, 80) if i % 3 else rng.uniform(-10, 10))
        d = Vector((math.cos(theta) * math.cos(phi), math.sin(theta) * math.cos(phi), math.sin(phi)))
        length = rng.uniform(0.07, 0.10)
        parts.append((*bipyramid(d * 0.01, d * length, rng.uniform(0.012, 0.018), 5,
                                 rng.uniform(0, math.pi)), 1.0))
    return parts


def noeud(rng):
    n, sides, scale, radius = 36, 4, 0.034, 0.012

    def p(t):
        return scale * Vector((math.sin(t) + 2 * math.sin(2 * t),
                               math.cos(t) - 2 * math.cos(2 * t),
                               -math.sin(3 * t)))

    verts, faces = [], []
    dt = 1e-3
    for i in range(n):
        t = 2 * math.pi * i / n
        d1 = (p(t + dt) - p(t - dt)) / (2 * dt)
        d2 = (p(t + dt) - 2 * p(t) + p(t - dt)) / (dt * dt)
        tan = d1.normalized()
        nor = (d2 - d2.dot(tan) * tan).normalized()  # Frenet : courbure jamais nulle, périodique
        bi = tan.cross(nor)
        c = p(t)
        for k in range(sides):
            a = 2 * math.pi * k / sides + math.pi / 4
            verts.append(c + radius * (math.cos(a) * nor + math.sin(a) * bi))
    for i in range(n):
        a, b = i * sides, ((i + 1) % n) * sides
        for k in range(sides):
            faces.append((a + k, a + (k + 1) % sides, b + (k + 1) % sides, b + k))
    return [(verts, faces, 1.0)]


ARTIFACTS = {"Goutte": goutte, "Braise": braise, "Noeud": noeud}


# --- Construction ------------------------------------------------------------

def part_errors(name, idx, verts, faces):
    bm = bmesh.new()
    bv = [bm.verts.new(v) for v in verts]
    for f in faces:
        bm.faces.new([bv[i] for i in f])
    bm.normal_update()
    errors = []
    if any(not e.is_manifold or e.is_boundary for e in bm.edges):
        errors.append(f"{name} partie {idx} : non fermée")
    if bm.calc_volume(signed=True) <= 0:
        errors.append(f"{name} partie {idx} : normales vers l'intérieur")
    bm.free()
    return errors


def emissive_material(name, glow):
    tint = Vector(glow) / max(glow)
    mat = bpy.data.materials.new(hc.asset_name("material", f"Artifact_{name}"))
    nt = mat.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (*(tint * 0.25), 1)
    bsdf.inputs["Roughness"].default_value = 0.35
    bsdf.inputs["Emission Color"].default_value = (*tint, 1)
    attr = nt.nodes.new("ShaderNodeAttribute")
    attr.attribute_name = "Col"
    mul = nt.nodes.new("ShaderNodeMath")
    mul.operation = "MULTIPLY"
    mul.inputs[1].default_value = EMISSION_STRENGTH
    nt.links.new(attr.outputs["Fac"], mul.inputs[0])
    nt.links.new(mul.outputs[0], bsdf.inputs["Emission Strength"])
    return mat


def make_artifact(name, rng):
    parts = ARTIFACTS[name](rng)
    errors = []
    verts, faces, masks = [], [], []
    for idx, (pv, pf, mask) in enumerate(parts):
        errors += part_errors(name, idx, pv, pf)
        off = len(verts)
        verts += pv
        faces += [tuple(i + off for i in f) for f in pf]
        masks += [mask] * len(pf)

    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([tuple(v) for v in verts], [], faces)
    mesh.validate()
    col = mesh.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
    for poly, mask in zip(mesh.polygons, masks):
        for li in poly.loop_indices:
            col.data[li].color = (mask, mask, mask, 1.0)
    for poly in mesh.polygons:
        poly.use_smooth = False
    mesh.materials.append(emissive_material(name, GLOW[name]))

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    hc.prepare_static_mesh(obj, f"Artifact_{name}")
    return obj, errors


def tri_count(mesh):
    return sum(len(p.vertices) - 2 for p in mesh.polygons)


def check_artifact(obj):
    errors = []
    tris = tri_count(obj.data)
    if tris >= MAX_TRIS:
        errors.append(f"{obj.name} : {tris} triangles (max {MAX_TRIS - 1})")
    if not hc.transforms_applied(obj):
        errors.append(f"{obj.name} : transformations non appliquées")
    if not hc.origin_on_ground(obj):
        errors.append(f"{obj.name} : origine hors du sol")
    size = max(obj.dimensions)
    if not SIZE_MIN <= size <= SIZE_MAX:
        errors.append(f"{obj.name} : taille {size:.3f} m hors de [{SIZE_MIN} ; {SIZE_MAX}]")
    return errors


# --- Planche -----------------------------------------------------------------

def flat_material(name, rgb, roughness=0.9, emission=0.0):
    mat = bpy.data.materials.new(name)
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (*rgb, 1)
    bsdf.inputs["Roughness"].default_value = roughness
    if emission:
        bsdf.inputs["Emission Color"].default_value = (*rgb, 1)
        bsdf.inputs["Emission Strength"].default_value = emission
    return mat


def add_label(text, loc, size, mat):
    curve = bpy.data.curves.new(f"Label_{text}", "FONT")
    curve.body = text
    curve.size = size
    curve.align_x = "CENTER"
    obj = bpy.data.objects.new(curve.name, curve)
    obj.location = loc
    obj.rotation_euler = (math.radians(70), 0, 0)
    obj.data.materials.append(mat)
    bpy.context.collection.objects.link(obj)
    return obj


def setup_glare(scene):
    """Halo de lueur au compositing (API 5.x : groupe de nœuds du compositor)."""
    tree = bpy.data.node_groups.new("Compositing", "CompositorNodeTree")
    tree.interface.new_socket("Image", in_out="OUTPUT", socket_type="NodeSocketColor")
    rl = tree.nodes.new("CompositorNodeRLayers")
    glare = tree.nodes.new("CompositorNodeGlare")
    out = tree.nodes.new("NodeGroupOutput")
    for key, value in (("Type", "Bloom"), ("Quality", "High"), ("Threshold", 1.0),
                       ("Strength", 0.6), ("Size", 0.6)):
        if key in glare.inputs:
            sock = glare.inputs[key]
            try:
                sock.default_value = value
            except TypeError:
                pass
    tree.links.new(rl.outputs["Image"], glare.inputs["Image"])
    tree.links.new(glare.outputs["Image"], out.inputs[0])
    scene.compositing_node_group = tree


def render_pass(scene, path):
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


def stack_vertically(top_path, bottom_path, out_path):
    top = bpy.data.images.load(top_path)
    bottom = bpy.data.images.load(bottom_path)
    w, h = top.size
    pixels = [0.0] * (w * h * 4)
    buf_top = [0.0] * (w * h * 4)
    buf_bot = [0.0] * (w * h * 4)
    top.pixels.foreach_get(buf_top)
    bottom.pixels.foreach_get(buf_bot)
    pixels = buf_bot + buf_top  # rangées de bas en haut
    out = bpy.data.images.new("ArtifactsPreview", w, h * 2, alpha=False)
    out.pixels.foreach_set(pixels)
    out.filepath_raw = out_path
    out.file_format = "PNG"
    out.save()
    for img in (top, bottom):
        bpy.data.images.remove(img)
    os.remove(top_path)
    os.remove(bottom_path)


def render_preview(artifacts):
    scene = bpy.context.scene
    spacing = 0.36
    label_mat = flat_material("M_Label", (0.9, 0.85, 0.6), emission=0.25)
    clay = flat_material("M_Clay", (0.55, 0.53, 0.5))
    slots = []
    for idx, obj in enumerate(artifacts):
        x = (idx - 1) * spacing
        obj.location = (x, 0, 0.0)
        obj.rotation_euler = (0, 0, math.radians(-25))
        add_label(f"{obj.name[len('SM_Artifact_'):]}  {tri_count(obj.data)} tris",
                  (x, -0.15, 0.002), 0.022, label_mat)
        lamp = bpy.data.objects.new(f"Glow_{obj.name}", bpy.data.lights.new(f"Glow_{obj.name}", "POINT"))
        glow = Vector(GLOW[obj.name[len('SM_Artifact_'):]])
        lamp.data.color = tuple(glow / max(glow))
        lamp.data.energy = 6.0
        lamp.data.shadow_soft_size = 0.05
        lamp.location = (x, -0.02, obj.dimensions.z * 0.5)
        bpy.context.collection.objects.link(lamp)
        slots.append((obj, obj.data.materials[0], lamp))

    bar = bpy.data.objects.new("Scale", bpy.data.meshes.new("Scale"))
    bmb = bmesh.new()
    bmesh.ops.create_cube(bmb, size=1.0)
    bmb.to_mesh(bar.data)
    bmb.free()
    bar.scale = (0.1, 0.01, 0.01)
    bar.location = (-0.62, 0.0, 0.005)
    bar.data.materials.append(flat_material("M_Scale", (0.6, 0.15, 0.1)))
    bpy.context.collection.objects.link(bar)
    add_label("10 cm", (-0.62, -0.15, 0.002), 0.022, label_mat)

    bpy.ops.mesh.primitive_plane_add(size=6, location=(0, 0, 0))
    bpy.context.active_object.data.materials.append(flat_material("M_Ground", (0.09, 0.09, 0.085)))

    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.rotation_euler = (math.radians(50), 0, math.radians(-35))
    bpy.context.collection.objects.link(sun)
    world = bpy.data.worlds.new("World")
    bg = world.node_tree.nodes["Background"]
    scene.world = world

    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    cam.location = (-0.1, -1.3, 0.6)
    cam.data.lens = 35
    bpy.context.collection.objects.link(cam)
    target = Vector((-0.1, -0.04, 0.05))
    cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera = cam

    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 1600, 600
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "AgX"
    scene.render.image_settings.file_format = "PNG"
    os.makedirs(os.path.dirname(PREVIEW), exist_ok=True)
    day = os.path.join(os.path.dirname(PREVIEW), "_artifacts_day.png")
    night = os.path.join(os.path.dirname(PREVIEW), "_artifacts_night.png")

    # Jour : argile, soleil, lueurs éteintes.
    sun.data.energy = 3.0
    bg.inputs["Color"].default_value = (0.35, 0.37, 0.4, 1)
    for obj, _, lamp in slots:
        obj.material_slots[0].link = "OBJECT"
        obj.material_slots[0].material = clay
        lamp.hide_render = True
    render_pass(scene, day)

    # Nuit : matière émissive, lueurs ponctuelles, halo.
    sun.data.energy = 0.05
    bg.inputs["Color"].default_value = (0.01, 0.012, 0.015, 1)
    for obj, mat, lamp in slots:
        obj.material_slots[0].material = mat
        lamp.hide_render = False
    try:
        setup_glare(scene)
    except (AttributeError, KeyError, TypeError) as exc:
        print(f"GEN_ARTIFACTS: halo indisponible ({exc})")
    render_pass(scene, night)

    stack_vertically(day, night, PREVIEW)


# --- Principal ---------------------------------------------------------------

def main():
    hc.new_scene()
    rng = random.Random(SEED)
    artifacts, errors = [], []
    for name in ARTIFACTS:
        obj, part_errs = make_artifact(name, rng)
        errors += part_errs + check_artifact(obj)
        artifacts.append(obj)
        print(f"GEN_ARTIFACTS: {obj.name} {tri_count(obj.data)} tris, "
              f"{' x '.join(f'{d:.3f}' for d in obj.dimensions)} m")
    errors += hc.check_names()
    if errors:
        raise AssertionError("gen_artifacts : " + " ; ".join(errors))

    for obj in artifacts:
        path = hc.export_fbx(os.path.join(OUT_DIR, f"{obj.name}.fbx"), [obj])
        print(f"GEN_ARTIFACTS: export {path}")

    render_preview(artifacts)
    print(f"GEN_ARTIFACTS: OK planche {PREVIEW}")


if __name__ == "__main__":
    main()

"""Visiteur : silhouette cible, humanoïde sans visage, droit et immobile (~400 triangles).

Conventions de harmont_common : mètres, transformations appliquées, origine au sol (centre de la
base), préfixes SM_ / M_, export FBX Unity (avant -Y Blender = +Z Unity).

Forme : un seul mesh fait de six volumes fermés qui se recouvrent (tête et cou, buste, deux bras,
deux jambes), chacun lofté d'anneaux horizontaux elliptiques, fermé par un pôle ou une face plane.
Proportions longues (~1,84 m), bras pendants légèrement écartés, tête en oeuf lisse sans aucun
trait. Ombrage lisse, triangulé. Pas d'UV : silhouette unie (cible des poussières du Visiteur).

Contrôles (échec = code de sortie 1) : triangles dans [TRIS_MIN ; TRIS_MAX], chaque volume fermé
(aucune arête ouverte ou non manifold), volume signé > 0 (normales vers l'extérieur), hauteur dans
[HEIGHT_MIN ; HEIGHT_MAX], symétrie gauche / droite, transformations appliquées, origine au sol.

Sorties :
- Assets/_Project/Art/Models/SM_Visitor_Target.fbx
- Docs/visitor_preview.png : face, trois quarts, profil, maillage ; triangles et repère de 1 m.

Exécution :
    blender --background --factory-startup --python-exit-code 1 --python gen_visitor.py
"""

import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import harmont_common as hc  # noqa: E402

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
OUT_FBX = os.path.join(ROOT, "Assets", "_Project", "Art", "Models", "SM_Visitor_Target.fbx")
PREVIEW = os.path.join(ROOT, "Docs", "visitor_preview.png")

NAME = "Visitor_Target"
TRIS_MIN, TRIS_MAX = 360, 440
HEIGHT_MIN, HEIGHT_MAX = 1.75, 1.95

# Volumes : (côtés, anneaux (z, cx, cy, rx, ry), fermeture bas, fermeture haut).
# Fermeture : ("pole", z) pour un pôle, ("flat",) pour une face plane. Côté droit en x > 0.
HEAD = (10, [
    (1.42, 0.0, 0.0, 0.060, 0.060),   # base du cou (dans le buste)
    (1.56, 0.0, 0.0, 0.055, 0.055),   # haut du cou
    (1.61, 0.0, -0.01, 0.085, 0.095), # mâchoire
    (1.71, 0.0, -0.005, 0.095, 0.110),# milieu du crâne
    (1.80, 0.0, 0.0, 0.070, 0.080),   # sommet
], ("flat",), ("pole", 1.845))
TORSO = (12, [
    (0.92, 0.0, 0.0, 0.170, 0.110),   # hanches
    (1.06, 0.0, 0.0, 0.140, 0.095),   # taille
    (1.17, 0.0, 0.0, 0.150, 0.100),   # ventre
    (1.29, 0.0, 0.0, 0.170, 0.110),   # poitrine
    (1.43, 0.0, 0.005, 0.200, 0.090), # épaules
], ("pole", 0.86), ("pole", 1.475))
ARM = (6, [
    (1.39, 0.215, 0.0, 0.050, 0.050),  # épaule (dans le buste)
    (1.12, 0.245, 0.0, 0.042, 0.042),  # coude
    (0.86, 0.260, 0.0, 0.032, 0.032),  # poignet
    (0.80, 0.265, -0.005, 0.020, 0.045),  # main plate
], ("pole", 0.71), ("pole", 1.43))
LEG = (6, [
    (0.90, 0.090, 0.0, 0.075, 0.080),  # cuisse (dans le bassin)
    (0.52, 0.095, 0.0, 0.055, 0.055),  # genou
    (0.09, 0.095, 0.0, 0.040, 0.040),  # cheville
    (0.00, 0.095, -0.05, 0.045, 0.100),  # pied, semelle au sol
], ("flat",), ("pole", 0.95))


def mirrored(part):
    sides, rings, bottom, top = part
    return sides, [(z, -cx, cy, rx, ry) for z, cx, cy, rx, ry in rings], bottom, top


PARTS = [("Head", HEAD), ("Torso", TORSO), ("ArmR", ARM), ("ArmL", mirrored(ARM)),
         ("LegR", LEG), ("LegL", mirrored(LEG))]


# --- Géométrie ---------------------------------------------------------------

def loft(bm, sides, rings, bottom, top):
    """Ajoute un volume fermé ; renvoie ses faces."""
    rings = sorted(rings)  # du bas vers le haut, quel que soit l'ordre des données
    loops = []
    for z, cx, cy, rx, ry in rings:
        loops.append([bm.verts.new((cx + rx * math.cos(2 * math.pi * i / sides),
                                    cy + ry * math.sin(2 * math.pi * i / sides), z))
                      for i in range(sides)])
    faces = []
    for low, high in zip(loops, loops[1:]):
        for i in range(sides):
            j = (i + 1) % sides
            faces.append(bm.faces.new((low[i], low[j], high[j], high[i])))
    # Anneaux tournant dans le sens direct vu de dessus : côtés orientés vers l'extérieur ;
    # les fermetures du bas sont parcourues à rebours pour regarder vers le bas.
    for cap, loop, center, down in ((bottom, loops[0], rings[0], True),
                                    (top, loops[-1], rings[-1], False)):
        order = loop[::-1] if down else loop
        if cap[0] == "flat":
            faces.append(bm.faces.new(order))
        else:
            pole = bm.verts.new((center[1], center[2], cap[1]))
            for i in range(sides):
                faces.append(bm.faces.new((order[i], order[(i + 1) % sides], pole)))
    for face in faces:
        face.normal_update()
    return faces


def part_errors(name, faces):
    errors = []
    edges = {e for f in faces for e in f.edges}
    if any(not e.is_manifold for e in edges):
        errors.append(f"{name} : arête ouverte ou non manifold")
    volume = sum(f.calc_center_median().dot(f.normal) * f.calc_area() for f in faces) / 3.0
    if volume <= 0:
        errors.append(f"{name} : normales vers l'intérieur (volume {volume:.4f})")
    return errors


def make_visitor():
    bm = bmesh.new()
    errors = []
    for name, part in PARTS:
        errors += part_errors(name, loft(bm, *part))
    bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method="BEAUTY", ngon_method="BEAUTY")
    mesh = bpy.data.meshes.new(NAME)
    bm.to_mesh(mesh)
    bm.free()
    for poly in mesh.polygons:
        poly.use_smooth = True
    obj = bpy.data.objects.new(NAME, mesh)
    bpy.context.collection.objects.link(obj)
    mat = bpy.data.materials.new(hc.asset_name("material", NAME))
    mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.5, 0.5, 0.52, 1)
    mesh.materials.append(mat)
    hc.prepare_static_mesh(obj, NAME)
    return obj, errors


def check_visitor(obj):
    errors = []
    tris = len(obj.data.polygons)
    if not TRIS_MIN <= tris <= TRIS_MAX:
        errors.append(f"{obj.name} : {tris} triangles hors de [{TRIS_MIN} ; {TRIS_MAX}]")
    height = obj.dimensions.z
    if not HEIGHT_MIN <= height <= HEIGHT_MAX:
        errors.append(f"{obj.name} : hauteur {height:.3f} m hors de [{HEIGHT_MIN} ; {HEIGHT_MAX}]")
    keys = {(round(v.co.x, 4), round(v.co.y, 4), round(v.co.z, 4)) for v in obj.data.vertices}
    if any((-x, y, z) not in keys for x, y, z in keys):
        errors.append(f"{obj.name} : maillage non symétrique")
    if not hc.transforms_applied(obj):
        errors.append(f"{obj.name} : transformations non appliquées")
    if not hc.origin_on_ground(obj):
        errors.append(f"{obj.name} : origine hors du sol")
    return errors


# --- Planche -----------------------------------------------------------------

def flat_material(name, rgb, roughness=0.8, emission=0.0):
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
    obj.rotation_euler = (math.radians(90), 0, 0)
    obj.data.materials.append(mat)
    bpy.context.collection.objects.link(obj)
    return obj


def render_preview(visitor):
    scene = bpy.context.scene
    clay = flat_material("M_Clay", (0.55, 0.54, 0.52))
    wire = flat_material("M_Wire", (0.05, 0.05, 0.05))
    label_mat = flat_material("M_Label", (0.9, 0.85, 0.6), emission=0.4)
    tris = len(visitor.data.polygons)
    spacing = 0.9
    views = [("face", 0), ("3/4", -40), ("profil", -90), ("maillage", 0)]
    for idx, (label, yaw) in enumerate(views):
        x = (idx - 1.5) * spacing
        obj = visitor if idx == 0 else bpy.data.objects.new(f"View_{idx}", visitor.data)
        if idx:
            bpy.context.collection.objects.link(obj)
        obj.location = (x, 0, 0)
        obj.rotation_euler = (0, 0, math.radians(yaw))
        obj.material_slots[0].link = "OBJECT"
        obj.material_slots[0].material = clay
        if label == "maillage":
            overlay = bpy.data.objects.new("View_Wire", visitor.data)
            bpy.context.collection.objects.link(overlay)
            overlay.location = obj.location
            mod = overlay.modifiers.new("Wire", "WIREFRAME")
            mod.thickness = 0.004
            mod.use_replace = True
            overlay.material_slots[0].link = "OBJECT"
            overlay.material_slots[0].material = wire
        add_label(label, (x, -0.3, -0.13), 0.07, label_mat)
    add_label(f"SM_Visitor_Target  {tris} tris  {visitor.dimensions.z:.2f} m",
              (0, -0.3, 2.0), 0.08, label_mat)

    bar = bpy.data.objects.new("Scale", bpy.data.meshes.new("Scale"))
    bmb = bmesh.new()
    bmesh.ops.create_cube(bmb, size=1.0)
    bmb.to_mesh(bar.data)
    bmb.free()
    bar.scale = (0.02, 0.02, 1.0)
    bar.location = (-2.0 * spacing, 0.0, 0.5)
    bar.data.materials.append(flat_material("M_Scale", (0.6, 0.15, 0.1)))
    bpy.context.collection.objects.link(bar)
    add_label("1 m", (-2.0 * spacing, -0.3, 1.06), 0.07, label_mat)

    bpy.ops.mesh.primitive_plane_add(size=12, location=(0, 0, 0))
    bpy.context.active_object.data.materials.append(flat_material("M_Ground", (0.09, 0.09, 0.085)))

    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.rotation_euler = (math.radians(55), 0, math.radians(-30))
    sun.data.energy = 3.0
    bpy.context.collection.objects.link(sun)
    world = bpy.data.worlds.new("World")
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.35, 0.37, 0.4, 1)
    scene.world = world

    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = 4.2
    cam.location = (-0.45, -6.0, 0.97)
    cam.rotation_euler = (math.radians(90), 0, 0)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 1600, 900
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "AgX"
    scene.render.image_settings.file_format = "PNG"
    os.makedirs(os.path.dirname(PREVIEW), exist_ok=True)
    scene.render.filepath = PREVIEW
    bpy.ops.render.render(write_still=True)


# --- Principal ---------------------------------------------------------------

def main():
    hc.new_scene()
    visitor, errors = make_visitor()
    errors += check_visitor(visitor) + hc.check_names()
    print(f"GEN_VISITOR: {visitor.name} {len(visitor.data.polygons)} tris, "
          f"{' x '.join(f'{d:.3f}' for d in visitor.dimensions)} m")
    if errors:
        raise AssertionError("gen_visitor : " + " ; ".join(errors))
    print(f"GEN_VISITOR: export {hc.export_fbx(OUT_FBX, [visitor])}")
    render_preview(visitor)
    print(f"GEN_VISITOR: OK planche {PREVIEW}")


if __name__ == "__main__":
    main()

"""Visiteur : silhouette cible, humanoïde sans visage, droit et immobile (~400 triangles).

Conventions de harmont_common : mètres, transformations appliquées, origine au sol (centre de la
base), préfixes SM_ / M_, export FBX Unity (avant -Y Blender = +Z Unity).

Forme : un seul mesh fait de six volumes fermés qui se recouvrent (tête et cou, buste, deux bras,
deux jambes), chacun lofté d'anneaux horizontaux elliptiques, fermé par un pôle ou une face plane.
Mannequin élancé (~1,82 m) : petite tête ovale lisse sans aucun trait, cou fin, épaules tombantes,
taille marquée, cambrure (poitrine en avant, fessiers en arrière), jambes serrées et effilées,
bras pendants à peine écartés. Ombrage lisse, triangulé. Pas d'UV : silhouette unie (cible des
poussières du Visiteur).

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
TRIS_MIN, TRIS_MAX = 380, 460
HEIGHT_MIN, HEIGHT_MAX = 1.75, 1.95

# Volumes : (côtés, anneaux (z, cx, cy, rx, ry), fermeture bas, fermeture haut).
# Fermeture : ("pole", z) pour un pôle, ("flat",) pour une face plane. Côté droit en x > 0.
# Silhouette de mannequin élancé : petite tête ovale sur un cou fin, épaules tombantes, poitrine
# en avant, taille marquée, bassin étroit, jambes serrées qui s'affinent jusqu'aux chevilles.
HEAD = (8, [
    (1.42, 0.0, 0.005, 0.048, 0.050),    # base du cou (dans le buste)
    (1.54, 0.0, -0.005, 0.043, 0.045),   # haut du cou, légèrement en avant
    (1.585, 0.0, -0.020, 0.062, 0.072),  # menton et mâchoire
    (1.665, 0.0, -0.010, 0.078, 0.094),  # milieu du crâne, le plus large
    (1.74, 0.0, -0.002, 0.071, 0.086),   # haut du crâne
    (1.785, 0.0, 0.004, 0.046, 0.056),   # calotte
], ("flat",), ("pole", 1.805))
TORSO = (8, [
    (0.92, 0.0, 0.012, 0.145, 0.098),    # bassin, fessiers en arrière
    (1.07, 0.0, 0.004, 0.116, 0.080),    # taille
    (1.21, 0.0, -0.008, 0.142, 0.098),   # côtes
    (1.32, 0.0, -0.014, 0.160, 0.104),   # poitrine en avant
    (1.40, 0.0, 0.004, 0.172, 0.076),    # ligne d'épaules
    (1.45, 0.0, 0.010, 0.095, 0.060),    # trapèzes : épaules tombantes vers le cou
], ("pole", 0.85), ("pole", 1.48))
ARM = (6, [
    (1.425, 0.172, 0.004, 0.034, 0.038),  # sommet de l'épaule
    (1.37, 0.186, 0.004, 0.048, 0.052),   # deltoïde
    (1.12, 0.214, 0.006, 0.031, 0.033),   # coude
    (1.03, 0.220, 0.002, 0.036, 0.034),   # avant-bras
    (0.87, 0.230, -0.004, 0.022, 0.024),  # poignet
    (0.79, 0.234, -0.010, 0.015, 0.040),  # main plate
], ("pole", 0.735), ("pole", 1.445))
LEG = (6, [
    (0.90, 0.078, 0.008, 0.074, 0.080),   # haut de cuisse (dans le bassin)
    (0.50, 0.068, 0.0, 0.044, 0.048),     # genou
    (0.36, 0.066, 0.012, 0.047, 0.054),   # mollet
    (0.08, 0.062, 0.006, 0.028, 0.030),   # cheville
    (0.00, 0.062, -0.040, 0.034, 0.082),  # pied, semelle au sol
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

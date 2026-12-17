"""Test de harmont_common.py.

blender --background --factory-startup --python-exit-code 1 --python Blender/Scripts/test_harmont_common.py
Code de sortie 0 = succès.
"""

import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bpy  # noqa: E402
import harmont_common as hc  # noqa: E402


def check(condition, message):
    if not condition:
        raise AssertionError(message)


def main():
    scene = hc.new_scene()
    check(not bpy.data.objects, "la scène devrait être vide")
    check(scene.unit_settings.system == "METRIC", "système métrique attendu")
    check(scene.unit_settings.length_unit == "METERS", "longueur en mètres attendue")
    check(scene.unit_settings.scale_length == 1.0, "échelle d'unité 1 attendue")

    # Cube de 2 m tourné, étiré et décalé.
    bpy.ops.mesh.primitive_cube_add(size=2.0, location=(3.0, -1.0, 2.0),
                                    rotation=(0.0, 0.0, math.radians(30.0)))
    obj = bpy.context.active_object
    obj.scale = (1.0, 2.0, 0.5)
    obj.name = "Crate"
    world_bottom = min((obj.matrix_basis @ v.co).z for v in obj.data.vertices)

    hc.apply_transforms(obj)
    check(hc.transforms_applied(obj), "rotation/échelle non appliquées")
    check(abs(obj.location.z - 2.0) < 1e-5, "apply_transforms ne doit pas toucher la position")

    hc.set_origin_to_ground(obj)
    check(hc.origin_on_ground(obj), "origine pas au sol")
    check(abs(obj.location.z - world_bottom) < 1e-5, "le mesh ne doit pas bouger dans le monde")

    hc.prepare_static_mesh(obj)
    check(obj.name == "SM_Crate", f"nom inattendu : {obj.name}")
    check(tuple(obj.location) == (0.0, 0.0, 0.0), "objet pas à l'origine du monde")
    height = max(v.co.z for v in obj.data.vertices)
    check(abs(height - 1.0) < 1e-5, f"hauteur 1 m attendue, obtenue {height}")

    mat = bpy.data.materials.new("Rust")
    obj.data.materials.append(mat)
    check(hc.check_names() == ["matériau 'Rust' : préfixe M_ attendu"], "M_ manquant non détecté")
    mat.name = hc.asset_name("material", "Rust")
    check(hc.check_names() == [], f"noms invalides : {hc.check_names()}")
    check(hc.asset_name("texture", "T_Rust_D") == "T_Rust_D", "préfixe doublé")
    check(hc.asset_name("skeletal_mesh", "Stalker") == "SK_Stalker", "préfixe SK_ attendu")

    print("HARMONT_COMMON_TEST: OK")


main()

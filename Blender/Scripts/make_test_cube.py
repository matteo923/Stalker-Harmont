"""Cube de test de l'export FBX : cube de 1 m (SM_TestCube) et flèche avant (SM_TestCube_Arrow).

La flèche, enfant du cube, pointe vers l'avant Blender (-Y) ; dans Unity elle doit pointer vers +Z.
Vérifié par le test EditMode FbxExportTests.

blender --background --factory-startup --python-exit-code 1 --python Blender/Scripts/make_test_cube.py [-- <sortie.fbx>]
Sortie par défaut : Assets/_Project/Art/Models/Test/SM_TestCube.fbx
"""

import math
import os
import sys

SCRIPTS_DIR = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, SCRIPTS_DIR)

import bpy  # noqa: E402
import harmont_common as hc  # noqa: E402

PROJECT_DIR = os.path.normpath(os.path.join(SCRIPTS_DIR, "..", ".."))
DEFAULT_OUTPUT = os.path.join(PROJECT_DIR, "Assets", "_Project", "Art", "Models", "Test",
                              "SM_TestCube.fbx")


def output_path():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    return os.path.abspath(argv[0]) if argv else DEFAULT_OUTPUT


def make_cube():
    bpy.ops.mesh.primitive_cube_add(size=1.0)
    return hc.prepare_static_mesh(bpy.context.active_object, "TestCube")


def make_arrow(parent):
    """Cône couché à mi-hauteur devant la face avant, pointe vers -Y."""
    bpy.ops.mesh.primitive_cone_add(vertices=8, radius1=0.2, radius2=0.0, depth=0.4,
                                    location=(0.0, -0.7, 0.5),
                                    rotation=(math.radians(90.0), 0.0, 0.0))
    arrow = bpy.context.active_object
    hc.apply_transforms(arrow)  # position gardée : (0, -0.7, 0.5) par rapport au cube
    arrow.name = hc.asset_name("static_mesh", "TestCube_Arrow")
    arrow.data.name = arrow.name
    arrow.parent = parent
    return arrow


def main():
    hc.new_scene()
    cube = make_cube()
    arrow = make_arrow(cube)
    tip_y = min(v.co.y for v in arrow.data.vertices) + arrow.location.y
    if tip_y > -0.85:
        raise AssertionError(f"pointe de flèche attendue vers -Y, obtenue y = {tip_y}")
    path = hc.export_fbx(output_path(), [cube, arrow])
    print(f"MAKE_TEST_CUBE: OK {path}")


main()

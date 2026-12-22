"""Outils communs aux scripts Blender de Stalker Harmont.

Conventions imposées à tout asset destiné à Unity :
- unités en mètres (échelle 1, longueur METERS) ;
- transformations appliquées (rotation et échelle à l'identité) ;
- origine au sol : centre de la base de la boîte englobante ;
- noms préfixés : SM_ (mesh statique), SK_ (mesh skinné), T_ (texture), M_ (matériau),
  COL_ (mesh de collision, enfant d'un SM_, converti en MeshCollider à l'import Unity).

Exécution sans interface :
    blender --background --factory-startup --python-exit-code 1 --python <script.py>

Import depuis un autre script du dossier :
    import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import harmont_common as hc
"""

import bpy
from mathutils import Matrix, Vector

PREFIXES = {
    "static_mesh": "SM_",
    "skeletal_mesh": "SK_",
    "texture": "T_",
    "material": "M_",
    "collider": "COL_",
}


# --- Scène -------------------------------------------------------------------

def setup_units(scene=None):
    """Règle la scène en système métrique, 1 unité Blender = 1 m."""
    scene = scene or bpy.context.scene
    units = scene.unit_settings
    units.system = "METRIC"
    units.scale_length = 1.0
    units.length_unit = "METERS"
    return scene


def clear_scene():
    """Supprime tous les objets et les données orphelines de la scène courante."""
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for collection in (bpy.data.meshes, bpy.data.materials, bpy.data.images,
                       bpy.data.armatures, bpy.data.cameras, bpy.data.lights):
        for block in list(collection):
            if block.users == 0:
                collection.remove(block)


def new_scene():
    """Scène vide aux bonnes unités : point de départ de tout script d'asset."""
    clear_scene()
    return setup_units()


# --- Noms --------------------------------------------------------------------

def asset_name(kind, name):
    """Nom préfixé selon le type d'asset (clé de PREFIXES)."""
    prefix = PREFIXES[kind]
    return name if name.startswith(prefix) else prefix + name


def has_valid_prefix(name):
    return any(name.startswith(p) for p in PREFIXES.values())


def check_names():
    """Liste les objets mesh, matériaux et images dont le préfixe ne respecte pas la convention."""
    errors = []
    for obj in bpy.data.objects:
        if obj.type != "MESH" or obj.name.startswith(PREFIXES["collider"]):
            continue
        skinned = obj.find_armature() is not None
        expected = PREFIXES["skeletal_mesh" if skinned else "static_mesh"]
        if not obj.name.startswith(expected):
            errors.append(f"objet '{obj.name}' : préfixe {expected} attendu")
    for mat in bpy.data.materials:
        if mat.users and not mat.name.startswith(PREFIXES["material"]):
            errors.append(f"matériau '{mat.name}' : préfixe M_ attendu")
    for img in bpy.data.images:
        if img.users and img.source == "FILE" and not img.name.startswith(PREFIXES["texture"]):
            errors.append(f"texture '{img.name}' : préfixe T_ attendu")
    return errors


# --- Transformations ---------------------------------------------------------

def apply_transforms(obj, location=False):
    """Applique rotation et échelle (et la position si demandé) dans les données du mesh."""
    if obj.type != "MESH":
        raise TypeError(f"apply_transforms : '{obj.name}' n'est pas un mesh")
    loc, rot, scale = obj.matrix_basis.decompose()
    baked = Matrix.LocRotScale(loc if location else None, rot, scale)
    obj.data.transform(baked)
    obj.data.update()
    obj.matrix_basis = Matrix.Translation(Vector((0, 0, 0)) if location else loc)
    return obj


def set_origin_to_ground(obj):
    """Place l'origine au centre de la base de la boîte englobante, sans déplacer le mesh."""
    if obj.type != "MESH" or not obj.data.vertices:
        raise ValueError(f"set_origin_to_ground : '{obj.name}' n'a pas de sommets")
    coords = [v.co for v in obj.data.vertices]
    pivot = Vector((
        (min(c.x for c in coords) + max(c.x for c in coords)) * 0.5,
        (min(c.y for c in coords) + max(c.y for c in coords)) * 0.5,
        min(c.z for c in coords),
    ))
    obj.data.transform(Matrix.Translation(-pivot))
    obj.data.update()
    obj.matrix_basis = obj.matrix_basis @ Matrix.Translation(pivot)
    return obj


def prepare_static_mesh(obj, name=None):
    """Transformations appliquées, origine au sol, objet posé à l'origine du monde, préfixe SM_."""
    apply_transforms(obj, location=True)
    set_origin_to_ground(obj)
    obj.location = (0.0, 0.0, 0.0)
    obj.name = asset_name("static_mesh", name or obj.name)
    obj.data.name = obj.name
    return obj


def transforms_applied(obj, tol=1e-5):
    """Vrai si rotation et échelle sont à l'identité."""
    _, rot, scale = obj.matrix_basis.decompose()
    identity_rot = abs(abs(rot.w) - 1.0) < tol
    unit_scale = all(abs(s - 1.0) < tol for s in scale)
    return identity_rot and unit_scale


def origin_on_ground(obj, tol=1e-5):
    """Vrai si le point le plus bas du mesh est à z = 0 en local."""
    return abs(min(v.co.z for v in obj.data.vertices)) < tol


# --- Export ------------------------------------------------------------------

def export_fbx(filepath, objects=None, animation=False):
    """Exporte en FBX pour Unity : rotation 0, échelle 1, avant de l'asset vers +Z.

    L'avant d'un asset est -Y dans Blender (vue de face). Les objets passés (par défaut tous
    les meshes de la scène, avec leurs enfants) doivent avoir leurs transformations appliquées
    et des noms conformes ; sinon ValueError. Crée le dossier cible si besoin.
    animation : exporte l'action courante des armatures, image par image, de frame_start à frame_end.
    """
    import os

    objects = list(objects) if objects is not None else [
        o for o in bpy.data.objects if o.type == "MESH"]
    if not objects:
        raise ValueError("export_fbx : aucun objet à exporter")
    errors = [f"'{o.name}' : rotation/échelle non appliquées"
              for o in objects if o.type == "MESH" and not transforms_applied(o)]
    errors += check_names()
    if errors:
        raise ValueError("export_fbx : " + " ; ".join(errors))

    os.makedirs(os.path.dirname(os.path.abspath(filepath)), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]

    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
        object_types={"MESH", "ARMATURE", "EMPTY"},
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",  # 1 m Blender = 1 m Unity, échelle 1
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,  # conversion d'axes dans les sommets : rotation 0 dans Unity
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        use_tspace=False,
        add_leaf_bones=False,
        bake_anim=animation,
        bake_anim_use_all_bones=True,
        bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=False,
        bake_anim_force_startend_keying=True,
        bake_anim_step=1.0,
        bake_anim_simplify_factor=0.0,
        path_mode="AUTO",
    )
    return filepath

"""Rechargement du pistolet (PM) sur le squelette de SK_Stalker, pour la couche haut du corps de AC_Player.

Clip de 1,8 s à 30 images/s : depuis la visée à deux mains, l'arme rentre et s'incline, la main gauche
retire le chargeur vide (talon de la poignée), va chercher le neuf à la hanche gauche, l'engage et le pousse,
puis passe sur la glissière, la tire et la lâche (arme prête à 1,55 s : Animation Event ReloadMagazine posé
par Build Animator) ; retour à la visée. Les poignets suivent des cibles par IK (deux os, pôle de coude
choisi par mesure), les mains recopient l'orientation de leur cible ; tout est cuit image par image en
rotations d'os, contraintes et cibles supprimées.

Contrôles : poignets à moins de 1,5 cm de leurs cibles aux images clés, coudes plus bas que les épaules
en visée, poignets jamais sous la ceinture ni derrière le dos, nuque penchée pendant l'échange, première et
dernière image identiques (retour à la visée).

Écrit Assets/_Project/Art/Animations/Mixamo/Pistol_Reload.fbx (armature seule, sans mesh).

    blender --background --factory-startup --python-exit-code 1 --python gen_anim_pistol_reload.py
"""

import math
import os
import sys

import bpy
from mathutils import Euler, Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import harmont_common as hc  # noqa: E402
import gen_stalker as gs  # noqa: E402  (squelette : mêmes os, même pose en T)

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
OUT_PATH = os.path.join(ROOT, "Assets", "_Project", "Art", "Animations", "Mixamo", "Pistol_Reload.fbx")

ACTION = "Pistol_Reload"
FPS = 30
LENGTH = 1.8            # s
READY_TIME = 1.55       # s : glissière lâchée, arme prête (Animation Event de Build Animator)
REACH_TOL = 0.015       # m

# Repère Blender du personnage : avant -Y, gauche +X, haut +Z.
FWD, LEFT, UP = Vector((0, -1, 0)), Vector((1, 0, 0)), Vector((0, 0, 1))


def basis(x, y, z):
    """Matrice de rotation dont les colonnes sont les axes X, Y, Z d'un os (Y le long de l'os)."""
    x, y, z = Vector(x).normalized(), Vector(y).normalized(), Vector(z).normalized()
    return Matrix((x, y, z)).transposed()


# Main droite (os de RightHand : Y vers les doigts, -X vers le pouce, Z au dos de la main).
# Visée : doigts (et canon) vers l'avant, pouce (dessus de l'arme) vers le haut.
R_AIM = basis(-UP, FWD, -LEFT)
# Main gauche (LeftHand : Y vers les doigts, +X vers le pouce, Z au dos de la main).
L_SUPPORT = basis(UP, (-0.5, -0.85, 0), (0.85, -0.5, 0))      # enveloppe la main droite, pouce en haut
L_UNDER = basis((0.9, -0.4, 0), (-0.4, -0.9, 0), -UP)          # paume en haut sous la poignée
L_POUCH = basis(-LEFT, -UP, FWD)                                # doigts vers le bas, paume contre la hanche
L_RACK = basis(-FWD, -LEFT, UP)                                 # paume sur la glissière, doigts vers la droite


def tilt(pitch_up=0.0, roll_left=0.0):
    """Arme relevée (degrés, bouche vers le haut) et couchée vers la gauche (dessus vers +X)."""
    return (Matrix.Rotation(math.radians(roll_left), 3, "Y")
            @ Matrix.Rotation(math.radians(-pitch_up), 3, "X") @ R_AIM)


R_AIM_POS = Vector((-0.19, -0.50, 1.34))
L_AIM_POS = Vector((-0.08, -0.42, 1.31))
R_IN_POS = Vector((-0.12, -0.34, 1.21))      # arme ramenée devant la poitrine
R_IN = tilt(30, 35)                          # puits de chargeur tourné vers la main gauche

# Images clés : (temps s, poignet droit, main droite, poignet gauche, main gauche, nuque, buste) ; degrés.
KEYS = [
    (0.00, R_AIM_POS, R_AIM, L_AIM_POS, L_SUPPORT, 0, 8),
    (0.25, R_IN_POS, R_IN, Vector((-0.06, -0.30, 1.08)), L_UNDER, 12, 10),     # pouce sur l'arrêtoir, gauche sous le talon
    (0.40, R_IN_POS, R_IN, Vector((0.00, -0.28, 0.99)), L_UNDER, 15, 10),      # chargeur vide retiré, lâché
    (0.65, R_IN_POS, R_IN, Vector((0.17, -0.15, 0.99)), L_POUCH, 18, 12),      # main à la poche de hanche
    (0.80, R_IN_POS, R_IN, Vector((0.17, -0.14, 0.97)), L_POUCH, 18, 12),      # saisit le chargeur neuf
    (1.05, R_IN_POS, R_IN, Vector((-0.07, -0.31, 1.05)), L_UNDER, 15, 10),     # l'engage sous la poignée
    (1.20, R_IN_POS, R_IN, Vector((-0.09, -0.32, 1.12)), L_UNDER, 12, 10),     # le pousse d'un coup de paume
    (1.35, Vector((-0.14, -0.38, 1.24)), tilt(15, 5), Vector((-0.13, -0.39, 1.31)), L_RACK, 8, 9),
    (1.48, Vector((-0.15, -0.40, 1.25)), tilt(12, 0), Vector((-0.13, -0.30, 1.31)), L_RACK, 6, 9),  # glissière tirée
    (READY_TIME, Vector((-0.16, -0.43, 1.28)), tilt(6, 0), Vector((-0.12, -0.36, 1.28)), L_SUPPORT, 4, 8),
    (LENGTH, R_AIM_POS, R_AIM, L_AIM_POS, L_SUPPORT, 0, 8),
]

POLES = {"Right": Vector((-0.60, 0.10, 0.85)), "Left": Vector((0.60, 0.10, 0.85))}


def frame(t):
    return round(t * FPS)


def new_empty(name, location):
    obj = bpy.data.objects.new(name, None)
    obj.location = location
    bpy.context.collection.objects.link(obj)
    return obj


def key_target(obj, f, location, rotation, previous):
    q = rotation.to_quaternion()
    if previous is not None:
        q.make_compatible(previous)
    obj.rotation_mode = "QUATERNION"
    obj.location = location
    obj.rotation_quaternion = q
    obj.keyframe_insert("location", frame=f)
    obj.keyframe_insert("rotation_quaternion", frame=f)
    return q


def key_bone(pb, f, degrees):
    pb.rotation_mode = "QUATERNION"
    pb.rotation_quaternion = Euler((math.radians(degrees), 0, 0)).to_quaternion()  # +X : penché en avant
    pb.keyframe_insert("rotation_quaternion", frame=f)


def setup_ik(rig, side, target, pole):
    lower = rig.pose.bones[f"{side}LowerArm"]
    # Bras tendu en pose en T : l'IK ne sait pas dans quel sens plier ; coude amorcé vers le bas.
    lower.rotation_mode = "XYZ"
    lower.rotation_euler = (0, 0, 0.5 if side == "Right" else -0.5)
    ik = lower.constraints.new("IK")
    ik.target, ik.pole_target, ik.chain_count = target, pole, 2
    hand = rig.pose.bones[f"{side}Hand"]
    copy = hand.constraints.new("COPY_ROTATION")
    copy.target = target
    return ik


def world(rig, bone, tail=False):
    pb = rig.pose.bones[bone]
    return rig.matrix_world @ (pb.tail if tail else pb.head)


def choose_pole_angle(rig, side, ik):
    """Angle de pôle qui amène le coude le plus près de la direction du pôle (mesuré en visée)."""
    best = None
    for deg in range(-180, 180, 5):
        ik.pole_angle = math.radians(deg)
        bpy.context.view_layer.update()
        shoulder, wrist = world(rig, f"{side}UpperArm"), world(rig, f"{side}LowerArm", tail=True)
        elbow = world(rig, f"{side}LowerArm")
        mid = (shoulder + wrist) / 2
        axis = (wrist - shoulder).normalized()
        to_elbow = elbow - mid
        to_pole = ik.pole_target.location - mid
        to_elbow -= axis * to_elbow.dot(axis)
        to_pole -= axis * to_pole.dot(axis)
        if to_elbow.length < 1e-4:
            continue
        angle = to_elbow.angle(to_pole)
        if best is None or angle < best[0]:
            best = (angle, deg)
    ik.pole_angle = math.radians(best[1])
    bpy.context.view_layer.update()
    return best


def build():
    hc.new_scene()
    scene = bpy.context.scene
    scene.render.fps = FPS
    scene.frame_start, scene.frame_end = 0, frame(LENGTH)

    rig = gs.make_rig()
    rig.animation_data_create()
    rig.animation_data.action = bpy.data.actions.new(ACTION)

    targets = {s: new_empty(f"IK_{s}Hand", (0, 0, 0)) for s in ("Right", "Left")}
    poles = {s: new_empty(f"IK_{s}Pole", POLES[s]) for s in ("Right", "Left")}
    prev = {"Right": None, "Left": None}
    for t, r_pos, r_rot, l_pos, l_rot, nod, lean in KEYS:
        f = frame(t)
        prev["Right"] = key_target(targets["Right"], f, r_pos, r_rot, prev["Right"])
        prev["Left"] = key_target(targets["Left"], f, l_pos, l_rot, prev["Left"])
        key_bone(rig.pose.bones["Head"], f, nod * 0.6)
        key_bone(rig.pose.bones["Neck"], f, nod * 0.4)
        key_bone(rig.pose.bones["Spine"], f, lean * 0.5)
        key_bone(rig.pose.bones["Chest"], f, lean * 0.5)

    scene.frame_set(0)
    iks = {s: setup_ik(rig, s, targets[s], poles[s]) for s in ("Right", "Left")}
    for s, ik in iks.items():
        angle, deg = choose_pole_angle(rig, s, ik)
        print(f"GEN_PISTOL_RELOAD: pôle {s} {deg}° (écart {math.degrees(angle):.1f}°)")

    # Positions des cibles relevées avant la cuisson (contrôle d'atteinte).
    expected = {}
    for t, *_ in KEYS:
        scene.frame_set(frame(t))
        expected[frame(t)] = {s: targets[s].matrix_world.translation.copy() for s in targets}

    bpy.context.view_layer.objects.active = rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode="POSE")
    bpy.ops.pose.select_all(action="SELECT")
    bpy.ops.nla.bake(frame_start=scene.frame_start, frame_end=scene.frame_end, step=1, only_selected=False,
                     visual_keying=True, clear_constraints=True, use_current_action=True, bake_types={"POSE"})
    bpy.ops.object.mode_set(mode="OBJECT")
    for obj in list(targets.values()) + list(poles.values()):
        bpy.data.objects.remove(obj, do_unlink=True)
    rig.animation_data.action.name = ACTION
    return rig, expected


def check(rig, expected):
    scene = bpy.context.scene
    errors = []
    for f, sides in expected.items():
        scene.frame_set(f)
        for s, target in sides.items():
            d = (world(rig, f"{s}LowerArm", tail=True) - target).length
            if d > REACH_TOL:
                errors.append(f"image {f} : poignet {s} à {d * 100:.1f} cm de sa cible")
    for f in range(scene.frame_start, scene.frame_end + 1):
        scene.frame_set(f)
        for s in ("Right", "Left"):
            hand = world(rig, f"{s}Hand")
            if hand.z < 0.9:
                errors.append(f"image {f} : poignet {s} sous la ceinture ({hand.z:.2f} m)")
            if hand.y > 0.05:
                errors.append(f"image {f} : main {s} derrière le dos")
    scene.frame_set(0)
    for s in ("Right", "Left"):
        if world(rig, f"{s}LowerArm").z > world(rig, f"{s}UpperArm").z:
            errors.append(f"coude {s} plus haut que l'épaule en visée")
    head0 = world(rig, "Head", tail=True)
    scene.frame_set(frame(0.65))
    if world(rig, "Head", tail=True).y > head0.y - 0.02:
        errors.append("nuque non penchée vers l'avant pendant l'échange")
    poses = []
    for f in (scene.frame_start, scene.frame_end):
        scene.frame_set(f)
        poses.append([world(rig, b.name, tail=True) for b in rig.pose.bones])
    drift = max((a - b).length for a, b in zip(*poses))
    if drift > 1e-3:
        errors.append(f"dernière image différente de la première ({drift * 100:.1f} cm)")
    return errors


def main():
    rig, expected = build()
    errors = check(rig, expected)
    if errors:
        raise AssertionError("gen_anim_pistol_reload : " + " ; ".join(errors[:12]))
    bpy.context.scene.frame_set(0)
    path = hc.export_fbx(OUT_PATH, [rig], animation=True)
    print(f"GEN_PISTOL_RELOAD: OK {path} ({frame(LENGTH) + 1} images, prête à {READY_TIME} s)")


if __name__ == "__main__":
    main()

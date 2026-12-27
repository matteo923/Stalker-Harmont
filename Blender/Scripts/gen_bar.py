"""Intérieur du bar : salle, comptoir, tabourets, 4 tables, étagères de bouteilles, porte vers Harmont.

Règles du kit (gen_kit_walls.py, importé) : mètres, transformations appliquées, origine au sol,
avant -Y Blender (+Z Unity), préfixes SM_ / COL_, UV à 64 px/m pour des textures de 256 px,
ombrage ambiant en couleurs de sommet (attribut "Col", par coin), pas de matériau exporté.

Salle de 10 x 8 m entre axes de murs (grille de 1 m), 3 m sous plafond, mur de 0,2 m. Le mur avant
(-Y) reprend les ouvertures de SM_BarFacade (importé) : porte de 1 m au centre, une vitrine de 1,5 m
de chaque côté. Au fond : comptoir, passage du barman (ouvert côté +X), meuble à bouteilles.

Objets (un par matériau ou par élément mobile). Le décor fixe est enfant de SM_Bar_Interior ; porte,
tables et tabourets sont à la racine du fichier, car l'export FBX (bake_space_transform) ne place
correctement que deux niveaux de hiérarchie :
- SM_Bar_Interior (murs, T_Plaster), SM_Bar_Floor (T_Wood), SM_Bar_Ceiling (T_Plaster, séparé pour
  pouvoir être masqué), SM_Bar_Woodwork (lambris, menuiseries, poutres, T_Wood), SM_Bar_Glass (vitres
  des vitrines, UV 0-1, à éclairer) ;
- SM_Bar_Counter, SM_Bar_Shelves (T_Wood), SM_Bar_Metal (repose-pieds, tireuse, T_RustedMetal),
  SM_Bar_Bottles (teintes en couleurs de sommet, sans texture) ;
- SM_Bar_Door (battant, origine au sol sur la charnière) et son enfant SM_Bar_DoorGlass ;
- SM_Bar_Table_01 à 04, SM_Bar_Stool_01 à 12 (tables), SM_Bar_BarStool_01 à 05 (comptoir) : origine
  au centre de leur base, donc déplaçables ;
- colliders : COL_Bar_Interior (murs, vitres, sol, plafond, comptoir, meuble), un COL_ par table,
  tabouret et pour la porte.

Contrôles (échec = code de sortie 1), avec la taille du joueur lue dans PlayerMotorConfig.asset :
triangles sous MAX_TRIS, transformations et origines, hauteurs du mobilier rapportées au joueur,
passage de la porte, et trajet du joueur (rayon + marge) de la porte à chaque table, au comptoir et
derrière le comptoir.

Sorties :
- Assets/_Project/Art/Models/Hub/Bar_Interior.fbx
- Docs/bar_interior_preview.png : vue à hauteur d'homme et vue plongeante sans plafond, avec SK_Stalker
  comme repère d'échelle.

Exécution :
    blender --background --factory-startup --python-exit-code 1 --python gen_bar.py
"""

import math
import os
import random
import re
import sys
import tempfile
from collections import deque

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import harmont_common as hc  # noqa: E402
import gen_kit_walls as kw  # noqa: E402
import gen_bar_facade as fb  # noqa: E402

ROOT = kw.ROOT
OUT = os.path.join(ROOT, "Assets", "_Project", "Art", "Models", "Hub", "Bar_Interior.fbx")
PREVIEW = os.path.join(ROOT, "Docs", "bar_interior_preview.png")
PLAYER_CONFIG = os.path.join(ROOT, "Assets", "_Project", "ScriptableObjects", "Player",
                             "PlayerMotorConfig.asset")
PLAYER_MODEL = os.path.join(ROOT, "Assets", "_Project", "Art", "Models", "Characters", "SK_Stalker.fbx")

SEED = 1986
UV_SCALE = kw.UV_SCALE
MAX_TRIS = 20000
SEG = 0.5                             # subdivision des grandes faces, pour l'ombrage par sommet

# Salle
WALL_X, WALL_Y = 5.0, 4.0             # axes des murs
HALF_T = kw.HALF_T
IN_X, IN_Y = WALL_X - HALF_T, WALL_Y - HALF_T
HEIGHT = kw.HEIGHT
DOOR_X, DOOR_TOP = fb.DOOR_X, fb.DOOR_TOP
WINDOW_X, WINDOW_Z = fb.WINDOW_X, fb.WINDOW_Z
FRAME = fb.FRAME
WAINSCOT_H = 1.0
BEAM_X = (-3.75, -1.25, 1.25, 3.75)
BEAM_BOTTOM = 2.8

# Comptoir et meuble à bouteilles
COUNTER_H = 1.1
COUNTER_X1 = 2.5                      # passage du barman entre ce bout et le mur +X
COUNTER_BODY_Y = (1.95, 2.4)
COUNTER_TOP_Y = (1.8, 2.5)
CAB_X = (-4.6, 2.2)
CAB_DEPTH, CAB_H = 0.45, 0.9
SHELF_DEPTH = 0.28
SHELF_Z = (1.25, 1.65, 2.05)
SHELF_TOP = 2.45
SHELF_T = 0.03

# Sièges et tables
BAR_SEAT_H = 0.75
BAR_STOOLS_X = (-2.7, -1.9, -1.1, -0.3, 0.5)  # assez serrés pour que le joueur ne se coince pas entre deux
BAR_STOOLS_Y = 1.45
SEAT_H = 0.45
TABLE_H = 0.75
TABLE_SIZE = (1.1, 0.75)
TABLES = ((-3.2, -2.85), (3.2, -2.85), (-3.2, -0.4), (3.2, -0.4))
TABLE_SEATS = ((-0.8, 0.05), (0.8, -0.05), (0.1, 0.63))   # autour de chaque table (dy côté mur ou salle)

rng = random.Random(SEED)


# --- Géométrie : une face = (sommets, uv, teinte, partie) ---------------------

class Faces(list):
    part = 0

    def begin(self):
        self.part += 1
        return self.part


def plank_offset(width):
    """Décalage (u, v) qui garde une pièce de moins de 0,9 m dans une seule planche de T_Wood (1 m)."""
    free = 0.25 - width * UV_SCALE - 0.02
    u = 33 / 256 + 0.25 * rng.randrange(4) + 0.01 + (rng.random() * free if free > 0 else 0.0)
    return u, rng.random()


def block(out, lo, hi, grain=2, sides=None, tint=None, matrix=None, seg=SEG):
    """Boîte aux faces subdivisées ; grain = axe du fil du bois ; sides = faces gardées, ex. ("+z", "-y")."""
    part = out.begin()
    tint = tint or wood_tint()
    cuts = []
    for a in range(3):
        n = max(1, math.ceil((hi[a] - lo[a]) / seg - 1e-6))
        cuts.append([lo[a] + (hi[a] - lo[a]) * i / n for i in range(n + 1)])
    for a in range(3):
        p, q = (a + 1) % 3, (a + 2) % 3
        g, h = (p, q) if (p == grain or q != grain) else (q, p)
        for sign, name in ((-1, "-"), (1, "+")):
            if sides and name + "xyz"[a] not in sides:
                continue
            du, dv = plank_offset(hi[h] - lo[h])
            for i in range(len(cuts[p]) - 1):
                for j in range(len(cuts[q]) - 1):
                    corners = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
                    if sign < 0:
                        corners.reverse()
                    vs, uv = [], []
                    for ci, cj in corners:
                        co = Vector((0, 0, 0))
                        co[a] = hi[a] if sign > 0 else lo[a]
                        co[p], co[q] = cuts[p][ci], cuts[q][cj]
                        uv.append(((co[h] - lo[h]) * UV_SCALE + du, (co[g] - lo[g]) * UV_SCALE + dv))
                        vs.append(matrix @ co if matrix else co)
                    out.append((vs, uv, tint, part))


def wood_tint():
    t = rng.uniform(0.78, 1.0)
    return (t, t, t)


def loft(out, rings, tint=None, caps=(True, True)):
    """Solide passant par des anneaux de même nombre de points (antihoraires vus du dernier) ;
    caps = bouts fermés (premier, dernier)."""
    part = out.begin()
    tint = tint or wood_tint()
    n = len(rings[0])
    du, dv = plank_offset(0.3)
    v = 0.0
    for r0, r1 in zip(rings, rings[1:]):
        h = (sum(r1, Vector()) / n - sum(r0, Vector()) / n).length
        u = 0.0
        for i in range(n):
            j = (i + 1) % n
            w = max((r0[j] - r0[i]).length, (r1[j] - r1[i]).length)
            uv = [(u, v), (u + w, v), (u + w, v + h), (u, v + h)]
            out.append(([r0[i], r0[j], r1[j], r1[i]],
                        [(a * UV_SCALE + du, b * UV_SCALE + dv) for a, b in uv], tint, part))
            u += w
        v += h
    for r, closed in ((list(reversed(rings[0])), caps[0]), (list(rings[-1]), caps[1])):
        if not closed:
            continue
        c = sum(r, Vector()) / n
        t = (r[1] - r[0]).normalized()
        b = (r[1] - r[0]).cross(r[2] - r[1]).normalized().cross(t)
        out.append((r, [((p - c).dot(t) * UV_SCALE + du + 0.04, (p - c).dot(b) * UV_SCALE + dv) for p in r],
                    tint, part))


def circle(center, r, n, axis="z"):
    pts = []
    for i in range(n):
        a = 2 * math.pi * (i + 0.5) / n
        c, s = r * math.cos(a), r * math.sin(a)
        off = {"z": (c, s, 0), "x": (0, c, s), "y": (s, 0, c)}[axis]
        pts.append(Vector(center) + Vector(off))
    return pts


def leg(out, p0, p1, w0, w1):
    """Pied incliné de section carrée horizontale : bas et haut à plat."""
    def square(p, w):
        return [Vector(p) + Vector((sx * w / 2, sy * w / 2, 0))
                for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    loft(out, [square(p0, w0), square(p1, w1)])


# --- Salle -------------------------------------------------------------------

def shell_solid(x, y, z):
    if abs(x) < IN_X and abs(y) < IN_Y:
        return False
    return not (y < -IN_Y and not fb.facade_solid(x, y, z))


def shell_quads():
    xs = [-WALL_X - HALF_T, -IN_X] + [-4.5 + 0.5 * i for i in range(19)] + [IN_X, WALL_X + HALF_T]
    ys = [-WALL_Y - HALF_T, -IN_Y] + [-3.5 + 0.5 * i for i in range(15)] + [IN_Y, WALL_Y + HALF_T]
    return kw.cell_faces(xs, ys, kw.Z_BREAKS, shell_solid)


def floor_faces():
    """Lames de 0,28 m dans la longueur Y ; seuil sous la porte."""
    out = Faces()
    n = 35
    w = 2 * IN_X / n
    for i in range(n):
        x = -IN_X + i * w
        block(out, (x, -IN_Y, -0.05), (x + w, IN_Y, 0.0), grain=1, sides=("+z",))
    block(out, (-DOOR_X, -WALL_Y - HALF_T, -0.05), (DOOR_X, -IN_Y, 0.0), grain=0, sides=("+z",))
    return out


def ceiling_faces():
    out = Faces()
    block(out, (-IN_X, -IN_Y, HEIGHT), (IN_X, IN_Y, HEIGHT + 0.05), sides=("-z",), tint=(1, 1, 1), seg=1.0)
    return out


def wainscot_run(out, axis, a0, a1, wall, inward, height):
    """Lambris de lames verticales le long d'un mur : plinthe, lames, cimaise."""
    def put(b0, b1, z0, z1, depth, grain, sides):
        lo, hi = [0, 0, z0], [0, 0, z1]
        lo[axis], hi[axis] = b0, b1
        other = 1 - axis
        lo[other], hi[other] = sorted((wall, wall + inward * depth))
        block(out, lo, hi, grain=grain, sides=sides)

    along, across = "xy"[axis], "xy"[1 - axis]
    front = ("+" if inward > 0 else "-") + across
    ends = (f"-{along}", f"+{along}")
    n = max(1, round((a1 - a0) / 0.25))
    for i in range(n):
        put(a0 + (a1 - a0) * i / n, a0 + (a1 - a0) * (i + 1) / n, 0.0, height, 0.02, 2,
            (front,) + (ends[:1] if i == 0 else ()) + (ends[1:] if i == n - 1 else ()))
    put(a0, a1, 0.0, 0.12, 0.035, axis, (front, "+z") + ends)
    put(a0, a1, height - 0.05, height, 0.045, axis, (front, "+z", "-z") + ends)


def woodwork_faces():
    out = Faces()
    south = -IN_Y
    wainscot_run(out, 1, -IN_Y, IN_Y, -IN_X, 1, WAINSCOT_H)
    wainscot_run(out, 1, -IN_Y, IN_Y, IN_X, -1, WAINSCOT_H)
    wainscot_run(out, 0, -IN_X, IN_X, IN_Y, -1, WAINSCOT_H)
    for s in (-1, 1):
        for a, b, h in ((DOOR_X + 0.08, WINDOW_X[0], WAINSCOT_H),
                        (WINDOW_X[0], WINDOW_X[1], WINDOW_Z[0] - 0.05), (WINDOW_X[1], IN_X, WAINSCOT_H)):
            a0, a1 = sorted((s * a, s * b))
            wainscot_run(out, 0, a0, a1, south, 1, h)

    # Vitrines (mêmes sections que la façade) et tablettes intérieures.
    y0, y1 = -WALL_Y - fb.FRAME_DEPTH / 2, -WALL_Y + fb.FRAME_DEPTH / 2
    z0, z1 = WINDOW_Z
    for s in (-1, 1):
        a, b = sorted((s * WINDOW_X[0], s * WINDOW_X[1]))
        m = (a + b) / 2
        block(out, (a, y0, z0), (a + FRAME, y1, z1))
        block(out, (b - FRAME, y0, z0), (b, y1, z1))
        block(out, (a + FRAME, y0, z0), (b - FRAME, y1, z0 + FRAME), grain=0)
        block(out, (a + FRAME, y0, z1 - FRAME), (b - FRAME, y1, z1), grain=0)
        block(out, (m - FRAME / 2, y0, z0 + FRAME), (m + FRAME / 2, y1, fb.TRANSOM_Z))
        block(out, (a + FRAME, y0, fb.TRANSOM_Z), (b - FRAME, y1, fb.TRANSOM_Z + FRAME), grain=0)
        block(out, (a - 0.05, south, z0 - 0.05), (b + 0.05, south + 0.14, z0), grain=0)

    # Chambranle de la porte, et son encadrement sur le mur.
    for s in (-1, 1):
        a, b = sorted((s * fb.LEAF_X, s * DOOR_X))
        block(out, (a, y0, 0.0), (b, y1, DOOR_TOP))
        a, b = sorted((s * DOOR_X, s * (DOOR_X + 0.08)))
        block(out, (a, south, 0.0), (b, south + 0.025, DOOR_TOP + 0.08))
    block(out, (-fb.LEAF_X, y0, fb.LEAF_TOP), (fb.LEAF_X, y1, DOOR_TOP), grain=0)
    block(out, (-DOOR_X, south, DOOR_TOP), (DOOR_X, south + 0.025, DOOR_TOP + 0.08), grain=0)

    for x in BEAM_X:
        block(out, (x - 0.09, -IN_Y, BEAM_BOTTOM), (x + 0.09, IN_Y, HEIGHT), grain=1,
              sides=("-x", "+x", "-z"))
    return out


def pane(out, x0, x1, y, z0, z1):
    """Vitre à deux faces, UV 0-1."""
    part = out.begin()
    vs = [Vector(c) for c in ((x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1))]
    uv = [(0, 0), (1, 0), (1, 1), (0, 1)]
    out.append((vs, uv, (1, 1, 1), part))
    back = [v + Vector((0, 0.006, 0)) for v in reversed(vs)]
    out.append((back, [(1 - u, v) for u, v in reversed(uv)], (1, 1, 1), out.begin()))


def glass_faces():
    out = Faces()
    for s in (-1, 1):
        a, b = sorted((s * WINDOW_X[0], s * WINDOW_X[1]))
        pane(out, a, b, -WALL_Y, *WINDOW_Z)
    return out


def door_faces():
    """Battant, repère local : charnière en x = 0, épaisseur centrée en y = 0."""
    out, glass = Faces(), Faces()
    w = 2 * fb.LEAF_X
    gx0, gx1, gz0, gz1 = fb.LEAF_GLASS
    gx0, gx1 = gx0 + fb.LEAF_X, gx1 + fb.LEAF_X
    y0, y1 = -0.03, 0.03
    block(out, (0, y0, 0.0), (w, y1, gz0))
    block(out, (0, y0, gz1), (w, y1, fb.LEAF_TOP), grain=0)
    block(out, (0, y0, gz0), (gx0, y1, gz1))
    block(out, (gx1, y0, gz0), (w, y1, gz1))
    for z in (0.15, 0.95):                                             # traverses côté salle
        block(out, (0.06, y1, z), (w - 0.06, y1 + 0.02, z + 0.12), grain=0)
    for side in (-1, 1):                                               # poignées
        a, b = sorted((side * y1, side * (y1 + 0.06)))
        block(out, (w - 0.2, a, 1.02), (w - 0.06, b, 1.06), grain=0)
    pane(glass, gx0, gx1, 0.0, gz0, gz1)
    return out, glass


# --- Comptoir et bouteilles --------------------------------------------------

def counter_faces():
    out = Faces()
    x0, x1 = -IN_X, COUNTER_X1
    y0, y1 = COUNTER_BODY_Y
    top = COUNTER_H - 0.06
    block(out, (x0, y0 + 0.05, 0.0), (x1 - 0.05, y1, 0.12), grain=0, sides=("-y", "+x", "+y"))  # socle
    n = 24
    for i in range(n):                                                 # lames de façade
        a, b = x0 + (x1 - x0) * i / n, x0 + (x1 - x0) * (i + 1) / n
        block(out, (a, y0, 0.12), (b, y0 + 0.03, top), sides=("-y", "-z"))
    block(out, (x0, y0 + 0.03, 0.12), (x1, y1, top), grain=0, sides=("+x", "+y", "-z"))
    for z, h in ((0.12, 0.1), (top - 0.12, 0.12)):                     # lisses
        block(out, (x0, y0 - 0.02, z), (x1, y0, z + h), grain=0, sides=("-y", "+z", "-z", "+x"))
    for i in range(7):                                                 # montants
        x = x0 + 0.05 + (x1 - x0 - 0.1) * i / 6
        block(out, (x - 0.05, y0 - 0.025, 0.12), (x + 0.05, y0, top), sides=("-y", "-x", "+x"))
    block(out, (x0, COUNTER_TOP_Y[0], top), (x1 + 0.1, COUNTER_TOP_Y[1], COUNTER_H), grain=0)
    return out


def shelves_faces():
    out = Faces()
    x0, x1 = CAB_X
    front = IN_Y - CAB_DEPTH
    shelf_y = IN_Y - SHELF_DEPTH
    block(out, (x0, front + 0.02, 0.0), (x1, IN_Y, CAB_H - 0.04), grain=0, sides=("-y", "-x", "+x"))
    block(out, (x0 - 0.03, front - 0.02, CAB_H - 0.04), (x1 + 0.03, IN_Y, CAB_H), grain=0)
    bays = 8
    for i in range(bays):                                              # portes du meuble bas
        a, b = x0 + (x1 - x0) * i / bays, x0 + (x1 - x0) * (i + 1) / bays
        block(out, (a + 0.02, front, 0.08), (b - 0.02, front + 0.02, CAB_H - 0.08))
        block(out, (b - 0.1, front - 0.02, 0.5), (b - 0.07, front, 0.6))
    for i in range(5):                                                 # montants
        x = x0 + (x1 - x0) * i / 4
        a = min(max(x - 0.02, x0), x1 - 0.04)
        block(out, (a, shelf_y, CAB_H), (a + 0.04, IN_Y, SHELF_TOP))
    for i in range(12):                                                # fond en lames
        a, b = x0 + (x1 - x0) * i / 12, x0 + (x1 - x0) * (i + 1) / 12
        block(out, (a, IN_Y - 0.015, CAB_H), (b, IN_Y, SHELF_TOP), sides=("-y",))
    for z in SHELF_Z:
        block(out, (x0, shelf_y, z - SHELF_T), (x1, IN_Y, z), grain=0, sides=("-y", "+z", "-z", "-x", "+x"))
    block(out, (x0 - 0.05, shelf_y - 0.05, SHELF_TOP), (x1 + 0.05, IN_Y, SHELF_TOP + 0.06), grain=0)
    return out


def metal_faces():
    out = Faces()
    tint = (0.9, 0.9, 0.9)
    y = COUNTER_BODY_Y[0] - 0.13
    loft(out, [circle((x, y, 0.2), 0.022, 8, "x") for x in (-IN_X, COUNTER_X1)], tint)     # repose-pieds
    for i in range(6):
        x = -IN_X + 0.4 + i * (COUNTER_X1 + IN_X - 0.8) / 5
        block(out, (x - 0.015, y, 0.185), (x + 0.015, COUNTER_BODY_Y[0], 0.215), tint=tint)
    # Tireuse : deux colonnes, traverse, trois becs et leviers, bac.
    cx, cy, z = -2.25, 2.2, COUNTER_H
    block(out, (cx - 0.28, cy - 0.17, z), (cx + 0.28, cy + 0.07, z + 0.02), tint=tint)
    for dx in (-0.2, 0.2):
        loft(out, [circle((cx + dx, cy, h), 0.025, 8) for h in (z, z + 0.34)], tint)
    loft(out, [circle((x, cy, z + 0.36), 0.045, 8, "x") for x in (cx - 0.27, cx + 0.27)], tint)
    for dx in (-0.17, 0.0, 0.17):                                      # becs côté barman (+Y)
        block(out, (cx + dx - 0.012, cy + 0.03, z + 0.345), (cx + dx + 0.012, cy + 0.12, z + 0.37), tint=tint)
        block(out, (cx + dx - 0.012, cy + 0.096, z + 0.28), (cx + dx + 0.012, cy + 0.12, z + 0.345), tint=tint)
        block(out, (cx + dx - 0.01, cy + 0.06, z + 0.37), (cx + dx + 0.01, cy + 0.08, z + 0.5), tint=tint)
    return out


BOTTLES = (   # profils (rayon, hauteur)
    ((0.036, 0.0), (0.036, 0.19), (0.014, 0.24), (0.014, 0.30)),       # vodka
    ((0.040, 0.0), (0.040, 0.15), (0.016, 0.22), (0.014, 0.31)),       # vin
    ((0.045, 0.0), (0.045, 0.14), (0.018, 0.18), (0.018, 0.25)),       # cognac
)
BOTTLE_TINTS = ((0.18, 0.34, 0.16), (0.42, 0.22, 0.08), (0.62, 0.72, 0.70), (0.30, 0.10, 0.07),
                (0.55, 0.40, 0.14), (0.12, 0.24, 0.22))
LABEL_TINTS = ((0.85, 0.80, 0.66), (0.72, 0.18, 0.13), (0.78, 0.68, 0.36))


def bottle(out, x, y, z):
    profile, tint = rng.choice(BOTTLES), rng.choice(BOTTLE_TINTS)
    loft(out, [circle((x, y, z + h), r, 6) for r, h in profile], tint, (False, False))
    r, h = profile[0][0] + 0.001, profile[1][1]
    loft(out, [circle((x, y, z + k * h), r, 6) for k in (0.3, 0.75)], rng.choice(LABEL_TINTS), (False, False))
    r, h = profile[-1]
    loft(out, [circle((x, y, z + k), r + 0.003, 4) for k in (h - 0.02, h + 0.008)], (0.25, 0.2, 0.16),
         (False, True))


def bottles_faces():
    out = Faces()
    x0, x1 = CAB_X
    count = 0
    for z in SHELF_Z:
        for bay in range(4):
            a = x0 + (x1 - x0) * bay / 4 + 0.1
            x = a + rng.uniform(0.0, 0.08)
            while x < a + (x1 - x0) / 4 - 0.19:
                if rng.random() > 0.22:                                # places vides
                    bottle(out, x, IN_Y - SHELF_DEPTH / 2 + rng.uniform(-0.04, 0.03), z)
                    count += 1
                x += rng.uniform(0.115, 0.16)
    for x, y in ((-3.3, 2.3), (0.35, 2.28), (0.47, 2.33)):             # posées sur le comptoir
        bottle(out, x, y, COUNTER_H)
        count += 1
    print(f"GEN_BAR: {count} bouteilles")
    return out


# --- Tables et tabourets (repère local, origine au centre de la base) ---------

def table_faces():
    out = Faces()
    hx, hy = TABLE_SIZE[0] / 2, TABLE_SIZE[1] / 2
    for i in range(3):
        a = -hy + 2 * hy * i / 3
        block(out, (-hx, a, TABLE_H - 0.04), (hx, a + 2 * hy / 3, TABLE_H), grain=0)
    for sx in (-1, 1):
        for sy in (-1, 1):
            cx, cy = sx * (hx - 0.09), sy * (hy - 0.09)
            leg(out, (cx, cy, 0.0), (cx, cy, TABLE_H - 0.04), 0.05, 0.075)
    for s in (-1, 1):
        y = s * (hy - 0.09)
        block(out, (-hx + 0.09, y - 0.012, TABLE_H - 0.14), (hx - 0.09, y + 0.012, TABLE_H - 0.04), grain=0)
        x = s * (hx - 0.09)
        block(out, (x - 0.012, -hy + 0.09, TABLE_H - 0.14), (x + 0.012, hy - 0.09, TABLE_H - 0.04), grain=1)
    return out


def stool_faces(seat_h, half, rungs):
    out = Faces()
    loft(out, [circle((0, 0, z), r, 12) for r, z in
               ((half - 0.015, seat_h - 0.045), (half, seat_h - 0.03), (half, seat_h - 0.008),
                (half - 0.012, seat_h))])
    foot, head = half - 0.02, half - 0.07
    top = seat_h - 0.04
    for sx in (-1, 1):
        for sy in (-1, 1):
            leg(out, (sx * foot, sy * foot, 0.0), (sx * head, sy * head, top), 0.034, 0.04)
    for z in rungs:
        r = foot + (head - foot) * z / top
        for s in (-1, 1):
            block(out, (-r, s * r - 0.012, z - 0.014), (r, s * r + 0.012, z + 0.014), grain=0)
            block(out, (s * r - 0.012, -r, z + 0.03), (s * r + 0.012, r, z + 0.058), grain=1)
    return out


# --- Construction ------------------------------------------------------------

def build(name, faces, parent=None, location=(0, 0, 0), angle=0.0):
    """Objet depuis des faces ; la rotation est cuite dans les sommets. Teintes gardées pour l'ombrage."""
    rot = Matrix.Rotation(angle, 3, "Z")
    bm = bmesh.new()
    layer = bm.loops.layers.uv.new("UVMap")
    verts, tints = {}, []
    for vs, uv, tint, part in faces:
        loop_verts = []
        for v in vs:
            key = (part,) + tuple(round(c, 5) for c in v)
            if key not in verts:
                verts[key] = bm.verts.new(rot @ v)
            loop_verts.append(verts[key])
        face = bm.faces.new(loop_verts)
        for loop, coord in zip(face.loops, uv):
            loop[layer].uv = coord
        tints.append(tint)
    bm.normal_update()
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    return link(name, mesh, parent, location), tints


def link(name, mesh, parent=None, location=(0, 0, 0)):
    obj = bpy.data.objects.new(name, mesh)
    obj.location = location
    bpy.context.collection.objects.link(obj)
    obj.parent = parent
    return obj


def collider(name, boxes, parent, location=(0, 0, 0)):
    """Un seul mesh de boîtes ; chaque boîte garde ses propres sommets."""
    faces = Faces()
    for b in boxes:
        block(faces, b[:3], b[3:], tint=(1, 1, 1), seg=1000)
    obj, _ = build(hc.PREFIXES["collider"] + name, faces, parent, location)
    obj.display_type = "WIRE"
    return obj


def static_boxes():
    """Boîtes (min, max) de COL_Bar_Interior."""
    ox, oy = WALL_X + HALF_T, WALL_Y + HALF_T
    return [
        (-ox, -oy, -0.2, ox, oy, 0.0), (-ox, -oy, HEIGHT, ox, oy, HEIGHT + 0.2),
        (-ox, IN_Y, 0.0, ox, oy, HEIGHT), (-ox, -IN_Y, 0.0, -IN_X, IN_Y, HEIGHT),
        (IN_X, -IN_Y, 0.0, ox, IN_Y, HEIGHT),
        (-ox, -oy, 0.0, -DOOR_X, -IN_Y, HEIGHT), (DOOR_X, -oy, 0.0, ox, -IN_Y, HEIGHT),   # vitrines pleines
        (-DOOR_X, -oy, DOOR_TOP, DOOR_X, -IN_Y, HEIGHT),
        (-DOOR_X, -WALL_Y - 0.04, 0.0, -fb.LEAF_X, -WALL_Y + 0.04, DOOR_TOP),              # chambranle
        (fb.LEAF_X, -WALL_Y - 0.04, 0.0, DOOR_X, -WALL_Y + 0.04, DOOR_TOP),
        (-IN_X, COUNTER_BODY_Y[0] - 0.025, 0.0, COUNTER_X1, COUNTER_BODY_Y[1], COUNTER_H - 0.06),
        (-IN_X, COUNTER_TOP_Y[0], COUNTER_H - 0.06, COUNTER_X1 + 0.1, COUNTER_TOP_Y[1], COUNTER_H),
        (CAB_X[0], IN_Y - CAB_DEPTH, 0.0, CAB_X[1], IN_Y, CAB_H),
        (CAB_X[0], IN_Y - SHELF_DEPTH, CAB_H, CAB_X[1], IN_Y, SHELF_TOP + 0.06),
    ]


def make_bar():
    """Renvoie (racine, {nom: (objet, teintes)}, colliders)."""
    name = hc.asset_name("static_mesh", "Bar_Interior")
    root = link(name, kw.build_mesh(name, shell_quads()))
    parts = {name: (root, None)}
    cols = [collider("Bar_Interior", static_boxes(), root)]

    def add(key, faces, location=(0, 0, 0), angle=0.0, parent=root):
        n = hc.asset_name("static_mesh", f"Bar_{key}")
        parts[n] = build(n, faces, parent, location, angle)
        return parts[n][0]

    def add_movable(key, faces, location, angle, half, height):
        obj = add(key, faces, location, angle, parent=None)
        faces = Faces()
        block(faces, (-half[0], -half[1], 0), (half[0], half[1], height), tint=(1, 1, 1), seg=1000)
        col, _ = build(f"{hc.PREFIXES['collider']}Bar_{key}", faces, obj, (0, 0, 0), angle)
        col.display_type = "WIRE"
        cols.append(col)

    add("Floor", floor_faces())
    add("Ceiling", ceiling_faces())
    add("Woodwork", woodwork_faces())
    add("Glass", glass_faces())
    add("Counter", counter_faces())
    add("Shelves", shelves_faces())
    add("Metal", metal_faces())
    add("Bottles", bottles_faces())

    leaf, leaf_glass = door_faces()
    door = add("Door", leaf, (-fb.LEAF_X, -WALL_Y, 0.0), parent=None)
    add("DoorGlass", leaf_glass, parent=door)
    cols.append(collider("Bar_Door", [(0, -0.03, 0, 2 * fb.LEAF_X, 0.03, fb.LEAF_TOP)], door))

    seat = 0
    for i, (tx, ty) in enumerate(TABLES):
        angle = math.radians(rng.uniform(-4, 4))
        add_movable(f"Table_{i + 1:02d}", table_faces(), (tx, ty, 0), angle,
                    (TABLE_SIZE[0] / 2, TABLE_SIZE[1] / 2), TABLE_H)
        for dx, dy in TABLE_SEATS:
            seat += 1
            pos = Vector((dx + rng.uniform(-0.03, 0.03), dy + rng.uniform(-0.03, 0.03), 0))
            add_movable(f"Stool_{seat:02d}", stool_faces(SEAT_H, 0.17, (0.16,)),
                        Vector((tx, ty, 0)) + pos, math.radians(rng.uniform(-25, 25)), (0.16, 0.16), SEAT_H)
    for i, x in enumerate(BAR_STOOLS_X):
        add_movable(f"BarStool_{i + 1:02d}", stool_faces(BAR_SEAT_H, 0.18, (0.24, 0.48)),
                    (x, BAR_STOOLS_Y + rng.uniform(-0.03, 0.03), 0), math.radians(rng.uniform(-20, 20)),
                    (0.17, 0.17), BAR_SEAT_H)
    bpy.context.view_layer.update()
    return root, parts, cols


def bake_ao(parts):
    """Ombrage ambiant par coin contre toute la salle, multiplié par la teinte de la face."""
    bm = bmesh.new()
    for obj, _ in parts.values():
        if "Glass" in obj.name:
            continue
        mesh = obj.data.copy()
        mesh.transform(obj.matrix_world)
        bm.from_mesh(mesh)
        bpy.data.meshes.remove(mesh)
    tree = BVHTree.FromBMesh(bm)
    bm.free()
    base = kw.hemisphere_dirs(12, kw.AO_SEED)
    up = Vector((0, 0, 1))
    for obj, tints in parts.values():
        mesh, world = obj.data, obj.matrix_world
        attr = mesh.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
        cache = {}
        for poly in mesh.polygons:
            n = poly.normal
            rot = up.rotation_difference(n).to_matrix()
            center = world @ poly.center
            tint = tints[poly.index] if tints else (1, 1, 1)
            for li in poly.loop_indices:
                co = world @ mesh.vertices[mesh.loops[li].vertex_index].co
                # Point rentré de 2 cm au plus vers le centre : un coin posé contre une autre pièce
                # ne part pas de l'intérieur de celle-ci.
                d = center - co
                co = co + d * min(0.4, 0.02 / max(d.length, 1e-6)) + n * 2e-3
                key = tuple(round(c, 3) for c in (*co, *n))
                if key not in cache:
                    hits = sum(tree.ray_cast(co, rot @ r, kw.AO_DISTANCE)[0] is not None for r in base)
                    cache[key] = kw.AO_MIN + (1 - kw.AO_MIN) * (1 - hits / len(base))
                a = cache[key]
                attr.data[li].color_srgb = (a * tint[0], a * tint[1], a * tint[2], 1.0)
        mesh.color_attributes.active_color = attr


# --- Contrôles ---------------------------------------------------------------

def player_size():
    with open(PLAYER_CONFIG, encoding="utf-8") as f:
        text = f.read()
    return tuple(float(re.search(rf"^\s*{key}: ([\d.]+)", text, re.M).group(1)) for key in ("height", "radius"))


def world_box(obj):
    cs = [obj.matrix_world @ v.co for v in obj.data.vertices]
    return tuple(f(c[a] for c in cs) for f in (min, max) for a in range(3))


def check_scale(cols, height, radius):
    """Hauteurs rapportées au joueur, puis trajet de sa capsule dans la salle (porte ouverte)."""
    errors = []
    for label, value, lo, hi in (
            ("comptoir / joueur", COUNTER_H / height, 0.58, 0.65),
            ("comptoir - assise haute", COUNTER_H - BAR_SEAT_H, 0.25, 0.40),
            ("table / joueur", TABLE_H / height, 0.39, 0.45),
            ("table - assise", TABLE_H - SEAT_H, 0.25, 0.32),
            ("assise / joueur", SEAT_H / height, 0.23, 0.28),
            ("porte - joueur", fb.LEAF_TOP - height, 0.2, 0.5),
            ("poutres - joueur", BEAM_BOTTOM - height, 0.8, 1.5),
            ("passage de porte - diamètre", 2 * (fb.LEAF_X - radius), 0.15, 0.6)):
        print(f"GEN_BAR: {label} = {value:.2f} (attendu {lo} à {hi})")
        if not lo <= value <= hi:
            errors.append(f"{label} = {value:.2f}, hors de [{lo} ; {hi}]")

    obstacles = [b for b in static_boxes() if b[5] > 0.05 and b[2] < height]
    obstacles += [world_box(c) for c in cols[1:] if c.name != "COL_Bar_Door"]
    margin, step = radius + 0.05, 0.05

    def free(i, j):
        x, y = i * step, j * step
        if abs(x) > WALL_X or abs(y) > WALL_Y + 0.5:
            return False
        for b in obstacles:
            dx, dy = max(b[0] - x, 0, x - b[3]), max(b[1] - y, 0, y - b[4])
            if dx * dx + dy * dy < margin * margin - 1e-9:
                return False
        return True

    stools = sorted(world_box(c) for c in cols if c.name.startswith("COL_Bar_BarStool"))
    gap = max(b[0] - a[3] for a, b in zip(stools, stools[1:]))
    print(f"GEN_BAR: écart entre tabourets du comptoir = {gap:.2f} m (max {2 * radius:.2f})")
    if gap >= 2 * radius:
        errors.append(f"le joueur peut se coincer entre deux tabourets du comptoir ({gap:.2f} m)")

    start = (0, round((-WALL_Y - 0.4) / step))
    seen, queue = {start}, deque([start])
    while queue:
        i, j = queue.popleft()
        for nb in ((i + 1, j), (i - 1, j), (i, j + 1), (i, j - 1)):
            if nb not in seen and free(*nb):
                seen.add(nb)
                queue.append(nb)
    targets = {f"table {i + 1}": (tx, ty, 1.5) for i, (tx, ty) in enumerate(TABLES)}
    targets["comptoir"] = (1.7, COUNTER_TOP_Y[0], 0.45)
    targets["derrière le comptoir"] = (-4.0, (COUNTER_TOP_Y[1] + IN_Y - CAB_DEPTH) / 2, 0.1)
    for label, (x, y, reach) in targets.items():
        near = min(math.hypot(i * step - x, j * step - y) for i, j in seen)
        print(f"GEN_BAR: accès {label} : à {near:.2f} m (max {reach})")
        if near > reach:
            errors.append(f"{label} inaccessible au joueur ({near:.2f} m)")
    return errors


def check(parts, cols):
    errors = []
    total = 0
    for obj, _ in parts.values():
        tris = kw.tri_count(obj.data)
        total += tris
        if not hc.transforms_applied(obj):
            errors.append(f"{obj.name} : transformations non appliquées")
        if any(k in obj.name for k in ("Interior", "Door", "Table", "Stool", "Counter", "Floor", "Shelves")) \
                and "Glass" not in obj.name and not hc.origin_on_ground(obj):
            errors.append(f"{obj.name} : origine hors du sol")
    print("GEN_BAR: " + ", ".join(f"{n[7:]} {kw.tri_count(o.data)}" for n, (o, _) in parts.items()))
    print(f"GEN_BAR: {len(parts)} objets, {total} triangles, {len(cols)} colliders")
    if total >= MAX_TRIS:
        errors.append(f"{total} triangles (max {MAX_TRIS - 1})")
    errors += [f"{o.name} : plus de deux niveaux de hiérarchie, mal placé par l'export FBX"
               for o in [p for p, _ in parts.values()] + cols if o.parent and o.parent.parent]
    height, radius = player_size()
    print(f"GEN_BAR: joueur {height} m, rayon {radius} m")
    return errors + check_scale(cols, height, radius)


# --- Aperçu ------------------------------------------------------------------

def add_player(location, yaw):
    """SK_Stalker, bras baissés, comme repère d'échelle."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=PLAYER_MODEL)
    new = [o for o in bpy.data.objects if o not in before]
    rig = next(o for o in new if o.type == "ARMATURE")
    bpy.context.view_layer.update()
    for side in ("Left", "Right"):
        bone = rig.pose.bones[f"{side}UpperArm"]
        head = rig.matrix_world @ bone.head
        tail = rig.matrix_world @ rig.pose.bones[f"{side}Hand"].head
        turn = (tail - head).rotation_difference(Vector((0.18 * math.copysign(1, tail.x - head.x), 0, -1)))
        world = Matrix.Translation(head) @ turn.to_matrix().to_4x4() @ Matrix.Translation(-head)
        bone.matrix = rig.matrix_world.inverted() @ world @ rig.matrix_world @ bone.matrix
        bpy.context.view_layer.update()
    mat = fb.tex_material("M_Prev_Player", "T_Stalker.png")
    nt = mat.node_tree                                                 # pas de couleurs de sommet
    tex = next(n for n in nt.nodes if n.type == "TEX_IMAGE")
    nt.links.new(tex.outputs["Color"], nt.nodes["Principled BSDF"].inputs["Base Color"])
    holder = bpy.data.objects.new("PlayerRef", None)
    bpy.context.collection.objects.link(holder)
    for o in new:
        if o.parent is None:
            o.parent = holder
        if o.type == "MESH":
            o.data.materials.clear()
            o.data.materials.append(mat)
    bpy.context.view_layer.update()
    zs = [(o.matrix_world @ Vector(c)).z for o in new if o.type == "MESH" for c in o.bound_box]
    print(f"GEN_BAR: repère SK_Stalker {max(zs) - min(zs):.2f} m")
    holder.location = location
    holder.rotation_euler = (0, 0, yaw)


def render_preview(parts, cols):
    scene = bpy.context.scene
    wood = fb.tex_material("M_Prev_Wood", "T_Wood.png")
    plaster = fb.tex_material("M_Prev_Plaster", "T_Plaster.png")
    metal = fb.tex_material("M_Prev_Metal", "T_RustedMetal.png")
    bottles = kw.preview_material("M_Prev_Bottles", False)
    next(n for n in bottles.node_tree.nodes if n.type == "MIX").inputs[6].default_value = (1, 1, 1, 1)
    bottles.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.25
    glass = fb.emissive("M_Prev_Glass", (0.05, 0.08, 0.14), 1.0)
    for name, (obj, _) in parts.items():
        mat = wood
        if "Glass" in name:
            mat = glass
        elif name.endswith(("Interior", "Ceiling")):
            mat = plaster
        elif name.endswith("Metal"):
            mat = metal
        elif name.endswith("Bottles"):
            mat = bottles
        obj.data.materials.append(mat)
    for col in cols:
        col.hide_render = True
    add_player((0.55, 0.2, 0), math.radians(20))

    lamps = [(x, y, 2.3, 55) for x, y in TABLES] + [(x, 1.6, 2.5, 60) for x in (-3.2, -0.6, 2.0)]
    lamps += [(x, 3.0, 2.6, 35) for x in (-3.0, 0.5)] + [(0, -2.6, 2.6, 35)]
    for x, y, z, energy in lamps:
        lamp = bpy.data.objects.new("Lamp", bpy.data.lights.new("Lamp", "POINT"))
        lamp.data.color = (1.0, 0.72, 0.42)
        lamp.data.energy = energy
        lamp.data.shadow_soft_size = 0.12
        lamp.location = (x, y, z)
        bpy.context.collection.objects.link(lamp)
    world = bpy.data.worlds.new("World")
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.30, 0.27, 0.25, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.5
    scene.world = world

    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    bpy.context.collection.objects.link(cam)
    scene.camera = cam
    scene.render.engine = "BLENDER_EEVEE"
    scene.eevee.taa_render_samples = 16
    scene.eevee.shadow_pool_size = "1024"
    scene.render.resolution_x, scene.render.resolution_y = 1600, 900
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "Standard"
    scene.render.image_settings.file_format = "PNG"

    ceiling = parts["SM_Bar_Ceiling"][0]
    woodwork = parts["SM_Bar_Woodwork"][0]
    views = (((4.5, -3.55, 1.75), (-1.2, 1.6, 1.05), 20, False),       # hauteur d'homme, vers le comptoir
             ((-3.9, 1.3, 1.75), (1.2, -3.2, 1.0), 20, False),         # vers la porte et les vitrines
             ((0.0, -5.5, 12.0), (0.0, -0.3, 0.0), 28, True))          # plongeante, sans plafond
    images = []
    with tempfile.TemporaryDirectory() as tmp:
        for i, (pos, target, lens, open_top) in enumerate(views):
            cam.location = pos
            cam.data.lens = lens
            cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()
            ceiling.hide_render = open_top
            if open_top:                                               # poutres retirées de l'aperçu
                bm = bmesh.new()
                bm.from_mesh(woodwork.data)
                bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z > BEAM_BOTTOM - 0.01],
                                 context="VERTS")
                bm.to_mesh(woodwork.data)
                bm.free()
            scene.render.filepath = os.path.join(tmp, f"view_{i}.png")
            bpy.ops.render.render(write_still=True)
            img = bpy.data.images.load(scene.render.filepath)
            px = np.empty(len(img.pixels), dtype=np.float32)
            img.pixels.foreach_get(px)
            images.append(px.reshape(900, 1600, 4))
    sheet = np.concatenate(images[::-1], axis=0)                       # lignes de bas en haut
    out = bpy.data.images.new("T_Preview", 1600, sheet.shape[0])
    out.pixels.foreach_set(sheet.ravel())
    out.filepath_raw = PREVIEW
    out.file_format = "PNG"
    out.save()


# --- Principal ---------------------------------------------------------------

def main():
    hc.new_scene()
    _, parts, cols = make_bar()
    errors = check(parts, cols)
    if errors:
        raise AssertionError("gen_bar : " + " ; ".join(errors))
    bake_ao(parts)
    path = hc.export_fbx(OUT, [o for o, _ in parts.values()] + cols)
    print(f"GEN_BAR: export {path}")
    render_preview(parts, cols)
    print(f"GEN_BAR: OK aperçu {PREVIEW}")


if __name__ == "__main__":
    main()

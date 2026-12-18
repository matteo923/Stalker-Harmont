"""Façade du bar (porte, vitrines éclairées, auvent) et support d'enseigne de toit.

Règles du kit (gen_kit_walls.py, importé) : mètres, transformations appliquées, origine au sol,
avant -Y Blender (+Z Unity), préfixes SM_ / COL_, UV à 64 px/m pour des textures de 256 px,
ombrage ambiant en couleurs de sommet (attribut "Col", par coin), pas de matériau exporté.

Pièces :
- SM_BarFacade : mur de 6 m (3 modules du kit, x de -3 à +3), 3 m de haut, 0,2 m d'épaisseur,
  centré sur la ligne de grille, origine au centre de la base. Même grille de cellules que les murs
  du kit (pas de 0,25 m, mêmes coupures en hauteur) : ses bouts se raccordent sommet à sommet à un
  angle ou à un mur du kit. Porte de 1 m au centre (hauteur 2,2 m), deux vitrines de 1,5 m
  (x de ±1 à ±2,5, appui à 0,5 m, linteau à 2,2 m). Enfants (même repère, rendus séparément pour
  recevoir chacun leur matériau dans Unity) :
  - SM_BarFacade_Joinery : menuiseries bois (cadres, meneaux, traverses, appuis, battant de porte
    vitré, poignée) ;
  - SM_BarFacade_Glass : vitres (une face vers l'avant, UV 0-1 par vitre), à éclairer dans Unity ;
  - SM_BarFacade_Awning : auvent de tôle ondulée de 5,2 m sur 0,9 m (2,5 m au mur, 2,25 m au bord),
    lambrequin et 4 consoles ;
  - COL_BarFacade : une boîte sur tout le mur (porte fermée, vitres pleines).
- SM_Prop_SignBracket : support d'enseigne posé sur le haut du mur (origine au pied, au centre du
  plan du cadre ; à placer à 3 m sur la façade) : cadre en treillis de 5 m sur 1,2 m (5 montants,
  2 lisses, diagonales), panneau de tôle juste derrière (fond sombre et plein pour les lettres, de jour
  comme dans le brouillard), 3 jambes de force vers l'arrière (+Y, sur le toit), platines, boîtier de
  transformateur au pied ; lettres néon montées devant (-Y) par Unity. Collider : boîte du cadre et du panneau.

Contrôles (échec = code de sortie 1) : triangles sous MAX_TRIS_* , transformations appliquées,
origine au sol ; enfants de la façade dans son gabarit (x de -3 à +3, rien derrière y = +0,1) ;
assemblage d'une pièce de 8 x 4 m (4 angles, façade au sud, mur à fenêtre à l'est, 3 murs pleins
au nord, 1 à l'ouest) : 70 faces de contact (10 raccords x 7 tranches), aucune arête ouverte hors
du pied après retrait des faces de contact, écart de teinte aux raccords sous SEAM_COLOR_TOL.

Sorties :
- Assets/_Project/Art/Models/Facades/SM_BarFacade.fbx
- Assets/_Project/Art/Models/Props/SM_Prop_SignBracket.fbx
- Docs/bar_facade_preview.png : la façade assemblée au kit, support et néon de démonstration (le
  texte réel vient de PlaceNameData dans Unity).

Exécution :
    blender --background --factory-startup --python-exit-code 1 --python gen_bar_facade.py
"""

import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import harmont_common as hc  # noqa: E402
import gen_kit_walls as kw  # noqa: E402

ROOT = kw.ROOT
FACADE_DIR = os.path.join(ROOT, "Assets", "_Project", "Art", "Models", "Facades")
PROPS_DIR = os.path.join(ROOT, "Assets", "_Project", "Art", "Models", "Props")
PREVIEW = os.path.join(ROOT, "Docs", "bar_facade_preview.png")
TEXTURE_DIR = os.path.join(ROOT, "Assets", "_Project", "Art", "Textures")

HALF_T = kw.HALF_T
HEIGHT = kw.HEIGHT
FACADE_HALF = 3.0                     # 6 m = 3 modules de 2 m
DOOR_X = 0.5                          # |x| < 0,5
DOOR_TOP = 2.2
WINDOW_X = (1.0, 2.5)                 # vitrines : 1 < |x| < 2,5
WINDOW_Z = (0.5, 2.2)
FACADE_X = [-FACADE_HALF + 0.25 * i for i in range(int(2 * FACADE_HALF / 0.25) + 1)]

FRAME = 0.06                          # section des cadres
FRAME_DEPTH = 0.08
TRANSOM_Z = 1.8
LEAF_X = DOOR_X - FRAME
LEAF_TOP = DOOR_TOP - FRAME
LEAF_GLASS = (-0.3, 0.3, 1.2, 1.9)    # vitre du battant (x0, x1, z0, z1)
GLASS_Y = 0.0
DOOR_GLASS_Y = 0.02

AWNING_X = 2.6
AWNING_BACK = (-HALF_T, 2.5)          # (y, z) au mur
AWNING_FRONT = (-1.0, 2.25)           # (y, z) au bord
AWNING_WAVE = 0.1                     # demi-onde de 0,1 m
AWNING_AMP = 0.025
AWNING_THICK = 0.012
VALANCE = 0.16
BRACKET_X = (-2.75, -0.75, 0.75, 2.75)  # consoles sur les trumeaux pleins

SIGN_HALF = 2.5                       # cadre de 5 m
SIGN_H = 1.2
SIGN_BEAM = 0.05
SIGN_POSTS = (-2.45, -1.225, 0.0, 1.225, 2.45)
SIGN_RAILS = (0.25, 1.15)
SIGN_KICK_Y = 0.9                     # pied des jambes de force, sur le toit
SIGN_PANEL = (0.2, 1.2)               # panneau de tôle derrière les lettres (z)

MAX_TRIS_FACADE = 1500                # 3 modules de mur
MAX_TRIS_TOTAL = 3000                 # façade + enfants
MAX_TRIS_BRACKET = 800
SEAM_COLOR_TOL = kw.SEAM_COLOR_TOL
EPS = kw.EPS


# --- Géométrie ---------------------------------------------------------------

def facade_solid(x, y, z):
    if abs(x) < DOOR_X and z < DOOR_TOP:
        return False
    if WINDOW_X[0] < abs(x) < WINDOW_X[1] and WINDOW_Z[0] < z < WINDOW_Z[1]:
        return False
    return True


def box(x0, y0, z0, x1, y1, z1, bottom=True):
    """Boîte fermée (quads, normale), avec ou sans dessous."""
    quads = kw.cell_faces([x0, x1], [y0, y1], [z0, z1], lambda *_: True)
    if bottom and z0 > EPS:
        quads += [([Vector((x0, y0, z0)), Vector((x0, y1, z0)), Vector((x1, y1, z0)),
                    Vector((x1, y0, z0))], Vector((0, 0, -1)))]
    return quads


def beam(a, b, w, h=None):
    """Poutre de section w x h (h vertical local) entre les points a et b."""
    h = h or w
    a, b = Vector(a), Vector(b)
    d = (b - a).normalized()
    side = d.cross(Vector((0, 0, 1)))
    if side.length < 1e-6:
        side = Vector((1, 0, 0))
    side.normalize()
    up = side.cross(d).normalized()
    corners = []
    for p in (a, b):
        for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            corners.append(p + side * (sx * w / 2) + up * (sz * h / 2))
    quads = []
    idx = [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)]
    center = (a + b) / 2
    for f in idx:
        vs = [corners[i].copy() for i in f]
        n = (vs[1] - vs[0]).cross(vs[2] - vs[1]).normalized()
        if n.dot(sum(vs, Vector()) / 4 - center) < 0:
            vs.reverse()
            n = -n
        quads.append((vs, n))
    return quads


def quad(vs):
    vs = [Vector(v) for v in vs]
    return (vs, (vs[1] - vs[0]).cross(vs[2] - vs[1]).normalized())


def joinery_quads():
    q = []
    y0, y1 = -FRAME_DEPTH / 2, FRAME_DEPTH / 2
    for s in (-1, 1):
        a, b = sorted((s * WINDOW_X[0], s * WINDOW_X[1]))
        z0, z1 = WINDOW_Z
        q += box(a, y0, z0, a + FRAME, y1, z1)                      # montants
        q += box(b - FRAME, y0, z0, b, y1, z1)
        q += box(a + FRAME, y0, z0, b - FRAME, y1, z0 + FRAME)      # bas, haut
        q += box(a + FRAME, y0, z1 - FRAME, b - FRAME, y1, z1)
        m = (a + b) / 2                                             # meneau, traverse
        q += box(m - FRAME / 2, y0, z0 + FRAME, m + FRAME / 2, y1, TRANSOM_Z)
        q += box(a + FRAME, y0, TRANSOM_Z, b - FRAME, y1, TRANSOM_Z + FRAME)
        q += box(a - 0.05, -0.17, z0 - 0.05, b + 0.05, -HALF_T, z0)  # appui saillant
    # Porte : chambranle, battant à vitre haute, poignée.
    q += box(-DOOR_X, y0, 0, -LEAF_X, y1, DOOR_TOP, bottom=False)
    q += box(LEAF_X, y0, 0, DOOR_X, y1, DOOR_TOP, bottom=False)
    q += box(-LEAF_X, y0, LEAF_TOP, LEAF_X, y1, DOOR_TOP)
    gx0, gx1, gz0, gz1 = LEAF_GLASS
    ly0, ly1 = -0.01, 0.05
    q += box(-LEAF_X, ly0, 0, LEAF_X, ly1, gz0, bottom=False)       # panneau bas
    q += box(-LEAF_X, ly0, gz1, LEAF_X, ly1, LEAF_TOP)              # traverse haute
    q += box(-LEAF_X, ly0, gz0, gx0, ly1, gz1)                      # montants du battant
    q += box(gx1, ly0, gz0, LEAF_X, ly1, gz1)
    q += box(0.2, ly0 - 0.06, 1.0, 0.34, ly0, 1.04)                 # poignée
    return q


def glass_quads():
    q = []
    y = GLASS_Y
    for s in (-1, 1):
        a, b = sorted((s * WINDOW_X[0], s * WINDOW_X[1]))
        q.append(quad([(b, y, WINDOW_Z[0]), (a, y, WINDOW_Z[0]), (a, y, WINDOW_Z[1]), (b, y, WINDOW_Z[1])]))
    gx0, gx1, gz0, gz1 = LEAF_GLASS
    y = DOOR_GLASS_Y
    q.append(quad([(gx1, y, gz0), (gx0, y, gz0), (gx0, y, gz1), (gx1, y, gz1)]))
    return q


def awning_quads():
    """Tôle ondulée inclinée (prisme fermé mince), lambrequin, consoles."""
    by, bz = AWNING_BACK
    fy, fz = AWNING_FRONT
    n_waves = int(round(2 * AWNING_X / AWNING_WAVE))
    xs = [-AWNING_X + i * AWNING_WAVE for i in range(n_waves + 1)]
    slope = Vector((0, fy - by, fz - bz)).normalized()
    normal = Vector((1, 0, 0)).cross(slope).normalized()
    if normal.z < 0:
        normal = -normal

    def pt(x, end, top, i):
        base = Vector((x, by, bz)) if end == 0 else Vector((x, fy, fz))
        off = AWNING_AMP if i % 2 else 0.0
        return base + normal * (off + (AWNING_THICK if top else 0.0))

    q = []
    for i in range(n_waves):
        x0, x1 = xs[i], xs[i + 1]
        q.append(quad([pt(x0, 0, True, i), pt(x1, 0, True, i + 1), pt(x1, 1, True, i + 1), pt(x0, 1, True, i)]))
        q.append(quad([pt(x0, 1, False, i), pt(x1, 1, False, i + 1), pt(x1, 0, False, i + 1), pt(x0, 0, False, i)]))
        q.append(quad([pt(x0, 1, True, i), pt(x1, 1, True, i + 1), pt(x1, 1, False, i + 1), pt(x0, 1, False, i)]))
        q.append(quad([pt(x0, 0, False, i), pt(x1, 0, False, i + 1), pt(x1, 0, True, i + 1), pt(x0, 0, True, i)]))
    for x, i, sgn in ((xs[0], 0, -1), (xs[-1], n_waves, 1)):
        vs = [pt(x, 0, False, i), pt(x, 1, False, i), pt(x, 1, True, i), pt(x, 0, True, i)]
        f = quad(vs)
        if f[1].x * sgn < 0:
            vs.reverse()
        q.append(quad(vs))
    # Lambrequin sous le bord avant, consoles du mur au bord.
    q += box(-AWNING_X, fy - 0.02, fz - VALANCE, AWNING_X, fy + 0.0, fz + 0.01)
    for x in BRACKET_X:
        q += beam((x, by, 1.95), (x, fy + 0.08, fz - 0.03), 0.04)
        q += beam((x, by, bz - 0.03), (x, fy + 0.08, fz - 0.03), 0.04)
    return q


def bracket_quads():
    q = []
    w = SIGN_BEAM
    y0, y1 = -w / 2, w / 2
    for x in SIGN_POSTS:
        q += box(x - w / 2, y0, 0, x + w / 2, y1, SIGN_H, bottom=False)
        q += box(x - 0.08, -0.08, 0, x + 0.08, 0.08, 0.015, bottom=False)       # platine
    for z in SIGN_RAILS:
        q += box(-SIGN_HALF, y0 + 0.005, z - w / 2, SIGN_HALF, y1 - 0.005, z + w / 2)
    for i in range(len(SIGN_POSTS) - 1):                                         # diagonales
        xa, xb = SIGN_POSTS[i], SIGN_POSTS[i + 1]
        za, zb = (SIGN_RAILS if i % 2 == 0 else SIGN_RAILS[::-1])
        q += beam((xa, 0.0, za), (xb, 0.0, zb), 0.035)
    for x in (SIGN_POSTS[0], SIGN_POSTS[2], SIGN_POSTS[-1]):                     # jambes de force
        q += beam((x, y1, 1.0), (x, SIGN_KICK_Y, 0.02), 0.04)
        q += box(x - 0.06, SIGN_KICK_Y - 0.06, 0, x + 0.06, SIGN_KICK_Y + 0.06, 0.015, bottom=False)
    q += box(-0.18, y1 + 0.1, 0, 0.18, y1 + 0.26, 0.3, bottom=False)            # transformateur, au pied
    q += box(-SIGN_HALF + 0.05, y1, SIGN_PANEL[0], SIGN_HALF - 0.05, y1 + 0.015, SIGN_PANEL[1])  # panneau de fond
    return q


# --- Ombrage ambiant (plusieurs meshes) ---------------------------------------

def bake_ao_scene(mesh, occluders):
    """Comme kw.bake_ao, mais contre l'ensemble des meshes donnés (et le sol z = 0)."""
    bm = bmesh.new()
    for m in occluders:
        bm.from_mesh(m)
    tree = BVHTree.FromBMesh(bm)
    bm.free()
    base = kw.hemisphere_dirs(kw.AO_SAMPLES, kw.AO_SEED)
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
            if d.z < -1e-6 and -origin.z / d.z < kw.AO_DISTANCE:
                hits += 1
                continue
            if tree.ray_cast(origin, d, kw.AO_DISTANCE)[0] is not None:
                hits += 1
        cache[key] = kw.AO_MIN + (1 - kw.AO_MIN) * (1 - hits / len(base))
        return cache[key]

    attr = mesh.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            a = ao_at(mesh.vertices[mesh.loops[li].vertex_index].co, poly.normal)
            attr.data[li].color_srgb = (a, a, a, 1.0)
    mesh.color_attributes.active_color = attr


def set_pane_uvs(mesh):
    """UV 0-1 sur chaque vitre (pour une texture d'émission éventuelle)."""
    uv = mesh.uv_layers["UVMap"]
    for poly in mesh.polygons:
        cos = [mesh.vertices[i].co for i in poly.vertices]
        xs, zs = [c.x for c in cos], [c.z for c in cos]
        for li, c in zip(poly.loop_indices, cos):
            u = (max(xs) - c.x) / (max(xs) - min(xs))   # vu de l'avant (-Y), u croît vers -X Blender
            v = (c.z - min(zs)) / (max(zs) - min(zs))
            uv.data[li].uv = (u, v)


def new_object(name, quads, parent=None):
    obj = bpy.data.objects.new(name, kw.build_mesh(name, quads))
    bpy.context.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def make_facade():
    name = hc.asset_name("static_mesh", "BarFacade")
    wall = new_object(name, kw.cell_faces(FACADE_X, kw.WALL_Y, kw.Z_BREAKS, facade_solid))
    kw.bake_ao(wall.data)  # mur seul, comme le kit : raccords de même teinte
    parts = {
        "Joinery": new_object(f"{name}_Joinery", joinery_quads(), wall),
        "Glass": new_object(f"{name}_Glass", glass_quads(), wall),
        "Awning": new_object(f"{name}_Awning", awning_quads(), wall),
    }
    set_pane_uvs(parts["Glass"].data)
    occluders = [wall.data] + [p.data for p in parts.values() if p.name.endswith(("Joinery", "Awning"))]
    for p in parts.values():
        bake_ao_scene(p.data, occluders)
    col_name = f"{hc.PREFIXES['collider']}BarFacade"
    col = new_object(col_name, kw.box_quads((-FACADE_HALF, -HALF_T, 0, FACADE_HALF, HALF_T, HEIGHT)), wall)
    col.display_type = "WIRE"
    return wall, parts, col


def make_bracket():
    name = hc.asset_name("static_mesh", "Prop_SignBracket")
    obj = new_object(name, bracket_quads())
    bake_ao_scene(obj.data, [obj.data])
    col_name = f"{hc.PREFIXES['collider']}Prop_SignBracket"
    col = new_object(col_name, kw.box_quads((-SIGN_HALF, -SIGN_BEAM / 2, 0, SIGN_HALF, SIGN_BEAM / 2 + 0.015, SIGN_H)), obj)
    col.display_type = "WIRE"
    return obj, col


# --- Contrôles ---------------------------------------------------------------

def room_layout():
    """Pièce 8 x 4 m : (pièce, nœud/centre, rotation Z) ; la façade au sud, avant vers -Y."""
    return [
        ("Corner", (0, 0), 0), ("Corner", (8, 0), 90), ("Corner", (8, 4), 180), ("Corner", (0, 4), 270),
        ("Facade", (4, 0), 0), ("Window", (8, 2), 90),
        ("Plain", (6, 4), 180), ("Plain", (4, 4), 180), ("Plain", (2, 4), 180), ("Plain", (0, 2), 270),
    ]


def check_assembly(meshes):
    """Même méthode que kw.check_assembly, sur la pièce 8 x 4 m. Renvoie la liste des erreurs."""
    errors, faces, colors = [], [], {}
    for key, pos, rot in room_layout():
        m = kw.placement(pos, rot)
        mesh = meshes[key]
        attr = mesh.color_attributes["Col"]
        nm = m.to_3x3()
        for poly in mesh.polygons:
            vs = [m @ mesh.vertices[i].co for i in poly.vertices]
            n = (nm @ poly.normal).normalized()
            faces.append(vs)
            for li, v in zip(poly.loop_indices, vs):
                k = (tuple(round(c, 3) for c in v), tuple(round(c, 2) for c in n))
                colors.setdefault(k, []).append(attr.data[li].color_srgb[0])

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
    expected = 10 * (len(kw.Z_BREAKS) - 1)
    gaps = [e for e in bm.edges if len(e.link_faces) == 1 and any(abs(v.co.z) > EPS for v in e.verts)]
    if gaps:
        e = gaps[0]
        errors.append(f"assemblage : {len(gaps)} arêtes ouvertes hors du pied, "
                      f"ex. {tuple(e.verts[0].co)} - {tuple(e.verts[1].co)}")
    if joints != expected or any(c > 2 for c in counts.values()):
        errors.append(f"assemblage : {joints} faces de contact, {expected} attendues")
    worst = max((max(c) - min(c) for c in colors.values() if len(c) > 1), default=0.0)
    if worst > SEAM_COLOR_TOL:
        errors.append(f"assemblage : écart de teinte aux raccords {worst:.3f} > {SEAM_COLOR_TOL}")
    bm.free()
    print(f"GEN_BAR_FACADE: assemblage 8 x 4 m, {joints}/{expected} faces de contact, "
          f"{len(gaps)} arête ouverte, écart de teinte max {worst:.3f}")
    return errors


def check_envelope(parts):
    errors = []
    for p in parts.values():
        cos = [v.co for v in p.data.vertices]
        if min(c.x for c in cos) < -FACADE_HALF - EPS or max(c.x for c in cos) > FACADE_HALF + EPS:
            errors.append(f"{p.name} : dépasse les bouts de la façade")
        if max(c.y for c in cos) > HALF_T + EPS:
            errors.append(f"{p.name} : dépasse derrière le mur")
        if min(c.z for c in cos) < -EPS:
            errors.append(f"{p.name} : sous le sol")
    return errors


# --- Planche -----------------------------------------------------------------

def tex_material(name, texture, emission=None):
    mat = kw.preview_material(name, True)
    nt = mat.node_tree
    for node in nt.nodes:
        if node.type == "TEX_IMAGE":
            node.image = bpy.data.images.load(os.path.join(TEXTURE_DIR, texture), check_existing=True)
    if emission:
        bsdf = nt.nodes["Principled BSDF"]
        bsdf.inputs["Emission Color"].default_value = (*emission[0], 1)
        bsdf.inputs["Emission Strength"].default_value = emission[1]
    return mat


def emissive(name, rgb, strength):
    mat = bpy.data.materials.new(name)
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (*rgb, 1)
    bsdf.inputs["Emission Color"].default_value = (*rgb, 1)
    bsdf.inputs["Emission Strength"].default_value = strength
    return mat


def place(mesh, name, matrix, mat):
    if not mesh.materials:
        mesh.materials.append(mat)
    inst = bpy.data.objects.new(name, mesh)
    inst.matrix_world = matrix
    bpy.context.collection.objects.link(inst)
    inst.material_slots[0].link = "OBJECT"
    inst.material_slots[0].material = mat
    return inst


def render_preview(kit, wall, parts, col, bracket, bracket_col):
    scene = bpy.context.scene
    plaster = tex_material("M_Prev_Plaster", "T_Plaster.png")
    concrete = tex_material("M_Prev_Concrete", "T_Concrete.png")
    wood = tex_material("M_Prev_Wood", "T_Wood.png")
    sheet = tex_material("M_Prev_Sheet", "T_CorrugatedSheet.png")
    metal = tex_material("M_Prev_Metal", "T_RustedMetal.png")
    glass = emissive("M_Prev_Glass", (1.0, 0.62, 0.28), 3.0)
    neon = emissive("M_Prev_Neon", (1.0, 0.12, 0.18), 30.0)

    for obj in [wall, *parts.values(), col, bracket, bracket_col, *[o for o, _ in kit.values()],
                *[c for _, c in kit.values()]]:
        obj.hide_render = True
    origin = Matrix.Translation((-4, 0, 0))
    for n, (key, pos, rot) in enumerate(room_layout()):
        m = origin @ kw.placement(pos, rot)
        if key == "Facade":
            place(wall.data, "Prev_Facade", m, plaster)
            place(parts["Joinery"].data, "Prev_Joinery", m, wood)
            place(parts["Glass"].data, "Prev_Glass", m, glass)
            place(parts["Awning"].data, "Prev_Awning", m, sheet)
            place(bracket.data, "Prev_Bracket", m @ Matrix.Translation((0, 0, HEIGHT)), metal)
        else:
            place(kit[key][0].data, f"Prev_{n}", m, concrete)

    # Néon de démonstration : texte posé devant le cadre (Unity le génère depuis PlaceNameData).
    curve = bpy.data.curves.new("Prev_Neon", "FONT")
    curve.body = "BORSCHT"
    curve.size = 0.85
    curve.align_x = "CENTER"
    curve.fill_mode = "NONE"
    curve.bevel_depth = 0.02
    curve.offset = 0
    text = bpy.data.objects.new("Prev_Neon", curve)
    text.location = (0, -0.12, HEIGHT + 0.32)
    text.rotation_euler = (math.radians(90), 0, 0)
    text.data.materials.append(neon)
    bpy.context.collection.objects.link(text)
    for x in (-1.2, 1.2):
        lamp = bpy.data.objects.new("NeonLight", bpy.data.lights.new("NeonLight", "POINT"))
        lamp.data.color = (1.0, 0.15, 0.2)
        lamp.data.energy = 120
        lamp.location = (x, -0.6, HEIGHT + 0.6)
        bpy.context.collection.objects.link(lamp)

    bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 0, 0))
    bpy.context.active_object.data.materials.append(kw.flat_material("M_Ground", (0.05, 0.05, 0.05)))
    moon = bpy.data.objects.new("Moon", bpy.data.lights.new("Moon", "SUN"))
    moon.data.energy = 0.4
    moon.data.color = (0.6, 0.7, 1.0)
    moon.rotation_euler = (math.radians(55), 0, math.radians(-30))
    bpy.context.collection.objects.link(moon)
    world = bpy.data.worlds.new("World")
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.03, 0.035, 0.05, 1)
    scene.world = world

    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    cam.location = (-5.5, -10.5, 3.2)
    cam.data.lens = 32
    bpy.context.collection.objects.link(cam)
    target = Vector((0.0, 0.0, 2.2))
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
    wall, parts, col = make_facade()
    bracket, bracket_col = make_bracket()
    kit = {key: kw.make_piece(key) for key in ("Corner", "Plain", "Window")}

    errors = []
    total = kw.tri_count(wall.data) + sum(kw.tri_count(p.data) for p in parts.values())
    for obj, limit in ((wall, MAX_TRIS_FACADE), (bracket, MAX_TRIS_BRACKET)):
        tris = kw.tri_count(obj.data)
        if tris >= limit:
            errors.append(f"{obj.name} : {tris} triangles (max {limit - 1})")
        if not hc.transforms_applied(obj) or not hc.origin_on_ground(obj):
            errors.append(f"{obj.name} : transformations ou origine non conformes")
    if total >= MAX_TRIS_TOTAL:
        errors.append(f"façade complète : {total} triangles (max {MAX_TRIS_TOTAL - 1})")
    for p in parts.values():
        print(f"GEN_BAR_FACADE: {p.name} {kw.tri_count(p.data)} tris")
    print(f"GEN_BAR_FACADE: {wall.name} {kw.tri_count(wall.data)} tris (total {total}), "
          f"collider {kw.tri_count(col.data)} tris")
    print(f"GEN_BAR_FACADE: {bracket.name} {kw.tri_count(bracket.data)} tris, "
          f"collider {kw.tri_count(bracket_col.data)} tris")
    errors += check_envelope(parts)
    meshes = {key: obj.data for key, (obj, _) in kit.items()}
    meshes["Facade"] = wall.data
    errors += check_assembly(meshes)
    if errors:
        raise AssertionError("gen_bar_facade : " + " ; ".join(errors))

    path = hc.export_fbx(os.path.join(FACADE_DIR, f"{wall.name}.fbx"), [wall, *parts.values(), col])
    print(f"GEN_BAR_FACADE: export {path}")
    path = hc.export_fbx(os.path.join(PROPS_DIR, f"{bracket.name}.fbx"), [bracket, bracket_col])
    print(f"GEN_BAR_FACADE: export {path}")

    render_preview(kit, wall, parts, col, bracket, bracket_col)
    print(f"GEN_BAR_FACADE: OK planche {PREVIEW}")


if __name__ == "__main__":
    main()

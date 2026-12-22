"""Armes : pistolet soviétique générique et fusil d'assaut générique, low-poly réaliste.

Conventions de harmont_common : mètres, transformations appliquées, préfixes SM_ / M_, export FBX
Unity (avant -Y Blender = +Z Unity : le canon pointe vers +Z). Exception voulue à « origine au sol » :
l'origine est à la poignée (centre de la section de la poignée, à mi-hauteur de la main), pour que
l'arme se pose directement dans la main.

Construction (pas de boîtes brutes) : sections loftées à coins chanfreinés (glissière à dessus
arrondi, poignées, crosse tombante, garde-mains, chargeur courbe), profils latéraux extrudés et
chanfreinés (carcasse, chien, guidon, hausse), cylindres à 8 pans (canon, bouche à âme creuse, frein
de bouche). Ombrage lisse avec arêtes vives au-delà d'un angle propre à chaque pièce : les sections
chanfreinées se lisent arrondies, les arêtes usinées restent nettes.

Pièces (moins de MAX_TRIS triangles chacune, sans marquage ni marque réelle) :
- SM_Weapon_Pistol : pistolet compact à culasse non calée des années 50 (glissière à dessus arrondi,
  stries arrière, fenêtre d'éjection à droite, chien à crête ronde, sûreté à gauche, poignée enveloppante
  en bakélite brune, pontet rapporté, détente, talon de chargeur, guidon et hausse). ~16 cm.
- SM_Weapon_AssaultRifle : fusil d'assaut à emprunt de gaz des années 70 (boîte de culasse et couvercle
  arrondi, embase de hausse, garde-mains bois inférieur à frette et supérieur sur le tube d'emprunt,
  bloc d'emprunt, guidon à oreilles, baguette, frein de bouche à fentes latérales, chargeur courbe et
  poignée en bakélite prune, crosse bois tombante à plaque de couche, levier d'armement et grand
  sélecteur à droite). ~1,06 m.

Matière : couleurs de sommet "Col" (par coin, valeurs écrites en sRGB comme les autres assets : la
valeur est celle que reçoit le shader) ; un seul matériau M_Weapon (Harmont/RetroLit à couleur de
sommet côté Unity). Pas d'UV.

Contrôles (échec = code de sortie 1) : moins de MAX_TRIS triangles, transformations appliquées,
chaque partie fermée (toute arête partagée par 2 faces) et orientée vers l'extérieur (volume signé
> 0), origine dans la poignée, longueur dans la plage attendue.

Sorties :
- Assets/_Project/Art/Models/Weapons/SM_Weapon_{Pistol,AssaultRifle}.fbx
- Docs/weapons_preview.png : en haut vue de droite orthographique (triangles, repère de 10 cm),
  en bas vue 3/4 avant droite.

Exécution :
    blender --background --factory-startup --python-exit-code 1 --python gen_weapons.py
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
OUT_DIR = os.path.join(ROOT, "Assets", "_Project", "Art", "Models", "Weapons")
PREVIEW = os.path.join(ROOT, "Docs", "weapons_preview.png")

MAX_TRIS = 600
LENGTH_RANGE = {"Pistol": (0.15, 0.18), "AssaultRifle": (0.95, 1.10)}

# Couleurs (valeur reçue par le shader, écrite en sRGB dans l'attribut, convention du kit).
STEEL, EDGE, BORE, PORT, BAKELITE, WOOD, PLUM = range(7)
PALETTE = {
    STEEL: (0.070, 0.072, 0.078),     # acier bleui
    EDGE: (0.150, 0.150, 0.155),      # acier usé (arêtes, couronne)
    BORE: (0.010, 0.010, 0.010),      # âme du canon
    PORT: (0.025, 0.025, 0.027),      # fenêtres, fentes, stries
    BAKELITE: (0.120, 0.055, 0.032),  # poignée de pistolet brune
    WOOD: (0.240, 0.090, 0.038),      # bois verni
    PLUM: (0.190, 0.070, 0.045),      # bakélite prune
}


def W(p):
    """Repère de conception (u avant, v haut, r droite du tireur) vers Blender (avant -Y)."""
    u, v, r = p
    return Vector((-r, -u, v))


# --- Formes de section (a = largeur selon r, b = autre axe) --------------------

def oct_shape(hw, b0, b1, c0, c1):
    """Rectangle à coins chanfreinés : b de b0 à b1, chanfrein c0 côté b0, c1 côté b1."""
    return [(hw - c0, b0), (hw, b0 + c0), (hw, b1 - c1), (hw - c1, b1),
            (-hw + c1, b1), (-hw, b1 - c1), (-hw, b0 + c0), (-hw + c0, b0)]


def circle_shape(radius, n):
    """Polygone régulier à plat en bas."""
    return [(radius * math.cos(2 * math.pi * (i + 0.5) / n - math.pi / 2),
             radius * math.sin(2 * math.pi * (i + 0.5) / n - math.pi / 2)) for i in range(n)]


def rect_shape(hw, hh):
    return [(hw, -hh), (hw, hh), (-hw, hh), (-hw, -hh)]


def ring_u(u, shape, cv=0.0, cr=0.0):
    """Section perpendiculaire à l'axe avant u : (a, b) -> (u, cv + b, cr + a)."""
    return [Vector((u, cv + b, cr + a)) for a, b in shape]


def ring_v(v, shape, cu=0.0):
    """Section horizontale à la hauteur v : (a, b) -> (cu + b, v, a)."""
    return [Vector((cu + b, v, a)) for a, b in shape]


def path_rings(points, shapes):
    """Sections le long d'un chemin du plan (u, v), perpendiculaires à sa tangente ; b selon la normale."""
    rings = []
    for i, (u, v) in enumerate(points):
        a_pt = points[max(i - 1, 0)]
        b_pt = points[min(i + 1, len(points) - 1)]
        t = Vector((b_pt[0] - a_pt[0], b_pt[1] - a_pt[1])).normalized()
        n = Vector((-t.y, t.x))
        shape = shapes[i] if isinstance(shapes[0], list) else shapes
        rings.append([Vector((u + b * n.x, v + b * n.y, a)) for a, b in shape])
    return rings


# --- Construction --------------------------------------------------------------

class WeaponMesh:
    """bmesh d'une arme : faces colorées (material_index = clé de PALETTE), pièce par face."""

    def __init__(self):
        self.bm = bmesh.new()
        self.part = self.bm.faces.layers.int.new("part")
        self.smooth = []  # angle d'arête vive (degrés) par pièce

    def _begin(self, smooth_deg):
        self.smooth.append(smooth_deg)
        return len(self.smooth) - 1

    def _face(self, verts, color, part):
        f = self.bm.faces.new(verts)
        f.material_index = color
        f[self.part] = part
        return f

    def loft(self, rings, color, cap0=None, cap1=None, smooth=40.0):
        """Anneaux successifs reliés par des quads ; color(segment, côté) ou clé fixe ; bouts fermés."""
        part = self._begin(smooth)
        vs = [[self.bm.verts.new(W(p)) for p in ring] for ring in rings]
        n = len(rings[0])
        fixed = None if callable(color) else color
        for s in range(len(rings) - 1):
            for i in range(n):
                j = (i + 1) % n
                c = fixed if fixed is not None else color(s, i)
                self._face((vs[s][i], vs[s][j], vs[s + 1][j], vs[s + 1][i]), c, part)
        self._face(list(reversed(vs[0])), fixed if cap0 is None else cap0, part)
        self._face(vs[-1], fixed if cap1 is None else cap1, part)

    def profile(self, poly, r0, r1, color, chamfer=0.0, smooth=40.0):
        """Profil latéral (u, v) extrudé de r0 à r1, arêtes du contour chanfreinées si chamfer > 0."""
        part = self._begin(smooth)
        left = [self.bm.verts.new(W((u, v, r0))) for u, v in poly]
        right = [self.bm.verts.new(W((u, v, r1))) for u, v in poly]
        faces = [self._face(list(reversed(left)), color, part), self._face(right, color, part)]
        n = len(poly)
        for i in range(n):
            j = (i + 1) % n
            faces.append(self._face((left[i], left[j], right[j], right[i]), color, part))
        if chamfer > 0.0:
            rim = {e for f in faces[:2] for e in f.edges}
            res = bmesh.ops.bevel(self.bm, geom=list(rim), offset=chamfer, offset_type="OFFSET",
                                  segments=1, profile=0.5, affect="EDGES", clamp_overlap=True)
            for f in res["faces"]:
                f.material_index = color
                f[self.part] = part

    def box(self, u0, u1, v0, v1, r0, r1, color, smooth=40.0):
        self.profile([(u0, v0), (u1, v0), (u1, v1), (u0, v1)], r0, r1, color, smooth=smooth)

    def finish(self, name, origin):
        """Origine déplacée en `origin` (repère de conception), normales, triangles, arêtes vives, mesh."""
        bm = self.bm
        shift = W(origin)
        for v in bm.verts:
            v.co -= shift
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method="BEAUTY", ngon_method="BEAUTY")
        bm.normal_update()
        for f in bm.faces:
            f.smooth = True
        for e in bm.edges:
            if len(e.link_faces) != 2:
                continue
            f0, f1 = e.link_faces
            limit = math.radians(min(self.smooth[f0[self.part]], self.smooth[f1[self.part]]))
            e.smooth = f0.normal.angle(f1.normal, 0.0) <= limit

        mesh = bpy.data.meshes.new(name)
        bm.to_mesh(mesh)
        bm.free()
        attr = mesh.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
        for poly in mesh.polygons:
            rgb = PALETTE[poly.material_index]
            for li in poly.loop_indices:
                attr.data[li].color_srgb = (*rgb, 1.0)
            poly.material_index = 0
        mesh.color_attributes.active_color = attr
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        return obj


# --- Pistolet ------------------------------------------------------------------

PISTOL_GRIP = (-0.015, 0.045, 0.0)  # centre de la section de poignée à mi-main


def build_pistol():
    m = WeaponMesh()
    bottom = 0.094

    # Glissière : dessus arrondi, arrière et avant amincis ; stries arrière, fenêtre d'éjection à droite.
    stations = [(-0.031, 0.0125, 0.0135), (-0.028, 0.0135, 0.015)]
    stations += [(u, 0.0135, 0.015) for u in (-0.024, -0.020, -0.016, -0.012, -0.008, 0.022, 0.048, 0.118)]
    stations.append((0.131, 0.0115, 0.0125))
    rings = [ring_u(u, oct_shape(hw, bottom, bottom + 2 * hh, 0.0015, 0.0065)) for u, hw, hh in stations]

    def slide_color(seg, side):
        if seg in (1, 3, 5) and side in (1, 2, 4, 5):
            return PORT  # stries
        if seg == 7 and side == 1:
            return PORT  # fenêtre d'éjection (droite)
        return STEEL
    m.loft(rings, slide_color, cap0=STEEL, cap1=STEEL, smooth=50.0)

    # Bouche du canon : couronne puis âme creuse.
    bore_v = 0.109
    m.loft([ring_u(0.127, circle_shape(0.0055, 8), bore_v), ring_u(0.1335, circle_shape(0.0055, 8), bore_v),
            ring_u(0.1335, circle_shape(0.0032, 8), bore_v), ring_u(0.129, circle_shape(0.0032, 8), bore_v)],
           lambda s, i: (STEEL, EDGE, BORE)[s], cap0=STEEL, cap1=BORE, smooth=50.0)

    # Carcasse : profil sous la glissière, du chien au nez, chanfreiné.
    frame = [(-0.027, 0.095), (0.123, 0.095), (0.123, 0.085), (0.117, 0.079), (0.034, 0.078),
             (0.028, 0.072), (0.012, 0.067), (-0.008, 0.070), (-0.022, 0.078), (-0.027, 0.086)]
    m.profile(frame, -0.0115, 0.0115, STEEL, chamfer=0.0012)

    # Poignée enveloppante en bakélite (bande avant en acier), inclinée vers l'arrière.
    levels = [(0.080, -0.026, 0.012, 0.0135), (0.060, -0.031, 0.008, 0.0150),
              (0.012, -0.040, -0.004, 0.0150), (0.004, -0.042, -0.006, 0.0145)]
    rings = [ring_v(v, oct_shape(hw, back, front, 0.007, 0.005)) for v, back, front, hw in levels]
    m.loft(rings, lambda s, i: STEEL if i == 3 else BAKELITE, cap0=BAKELITE, cap1=BAKELITE, smooth=50.0)
    # Talon du chargeur.
    m.loft([ring_v(-0.003, oct_shape(0.0125, -0.043, -0.003, 0.004, 0.002)),
            ring_v(0.006, oct_shape(0.0125, -0.043, -0.003, 0.004, 0.002))], STEEL, smooth=35.0)

    # Pontet rapporté et détente.
    guard = [(0.036, 0.081), (0.041, 0.068), (0.038, 0.056), (0.026, 0.050), (0.010, 0.052), (0.002, 0.060)]
    m.loft(path_rings(guard, rect_shape(0.0045, 0.0018)), STEEL, smooth=50.0)
    trigger = [(0.020, 0.076), (0.024, 0.067), (0.022, 0.059), (0.017, 0.055)]
    m.loft(path_rings(trigger, rect_shape(0.0028, 0.0016)), EDGE, smooth=50.0)

    # Chien à crête ronde, sûreté à gauche, hausse à cran, guidon.
    hammer = [(-0.024, 0.098), (-0.031, 0.098), (-0.036, 0.106), (-0.039, 0.115), (-0.035, 0.119),
              (-0.030, 0.113), (-0.026, 0.106)]
    m.profile(hammer, -0.004, 0.004, EDGE, smooth=50.0)
    m.profile([(-0.022, 0.104), (-0.010, 0.105), (-0.010, 0.110), (-0.022, 0.111)], -0.0152, -0.0128, EDGE)
    m.box(-0.026, -0.020, 0.1225, 0.1275, 0.0015, 0.0055, STEEL)
    m.box(-0.026, -0.020, 0.1225, 0.1275, -0.0055, -0.0015, STEEL)
    m.profile([(0.116, 0.1225), (0.127, 0.1225), (0.126, 0.1265), (0.120, 0.1275)], -0.0012, 0.0012, STEEL)

    return m.finish("SM_Weapon_Pistol", PISTOL_GRIP)


# --- Fusil d'assaut ------------------------------------------------------------

RIFLE_GRIP = (0.055, -0.085, 0.0)  # centre de la section de poignée à mi-main (âme du canon en v = 0)


def build_rifle():
    m = WeaponMesh()

    # Boîte de culasse et couvercle à dessus arrondi (léger ressaut entre les deux).
    m.profile([(0.0, -0.040), (0.006, -0.046), (0.200, -0.046), (0.238, -0.030), (0.238, 0.012),
               (0.0, 0.012)], -0.0122, 0.0122, STEEL, chamfer=0.0015)
    m.loft([ring_u(0.004, oct_shape(0.0128, 0.008, 0.030, 0.001, 0.009)),
            ring_u(0.212, oct_shape(0.0128, 0.008, 0.030, 0.001, 0.009))], STEEL, smooth=50.0)
    # Embase de hausse.
    m.profile([(0.205, -0.004), (0.300, -0.004), (0.300, 0.020), (0.284, 0.026), (0.228, 0.034),
               (0.212, 0.032), (0.205, 0.026)], -0.0118, 0.0118, STEEL)

    # Canon.
    m.loft([ring_u(0.29, circle_shape(0.0092, 8)), ring_u(0.70, circle_shape(0.0092, 8))], STEEL, smooth=50.0)

    # Garde-main inférieur bois (frette avant en acier) et supérieur sur le tube d'emprunt.
    lower = oct_shape(0.0205, -0.036, 0.010, 0.011, 0.004)
    m.loft([ring_u(0.300, lower), ring_u(0.505, lower), ring_u(0.515, lower)],
           lambda s, i: (WOOD, STEEL)[s], cap0=WOOD, cap1=STEEL, smooth=50.0)
    upper = oct_shape(0.0135, 0.014, 0.040, 0.004, 0.009)
    m.loft([ring_u(0.318, upper), ring_u(0.480, upper)], WOOD, smooth=50.0)
    m.loft([ring_u(0.475, circle_shape(0.0095, 6), 0.027), ring_u(0.535, circle_shape(0.0095, 6), 0.027)],
           STEEL, smooth=65.0)

    # Bloc d'emprunt, guidon (embase et oreilles), baguette.
    m.profile([(0.522, -0.013), (0.558, -0.013), (0.558, 0.034), (0.548, 0.040), (0.522, 0.040)],
              -0.0105, 0.0105, STEEL)
    m.box(0.640, 0.668, -0.014, 0.012, -0.0095, 0.0095, STEEL)
    m.profile([(0.648, 0.010), (0.664, 0.010), (0.660, 0.045), (0.652, 0.045)], -0.0075, 0.0075, STEEL)
    m.loft([ring_u(0.515, circle_shape(0.0030, 3), -0.016), ring_u(0.668, circle_shape(0.0030, 3), -0.016)],
           EDGE, smooth=50.0)

    # Frein de bouche : fentes latérales à l'arrière, couronne, âme creuse.
    brake = circle_shape(0.0118, 8)
    bore = circle_shape(0.0060, 8)

    def brake_color(seg, side):
        if seg == 0:
            return PORT if side in (1, 2, 5, 6) else STEEL  # fentes sur les flancs
        return (STEEL, STEEL, EDGE, BORE)[seg]
    m.loft([ring_u(0.668, brake), ring_u(0.694, brake), ring_u(0.744, brake),
            ring_u(0.744, bore), ring_u(0.738, bore)], brake_color, cap0=STEEL, cap1=BORE, smooth=50.0)

    # Chargeur courbe en bakélite prune.
    mag_path = [(0.118, -0.035), (0.122, -0.095), (0.141, -0.158), (0.174, -0.211)]
    mag_shapes = [oct_shape(0.0125, -d / 2, d / 2, 0.004, 0.006) for d in (0.062, 0.064, 0.066, 0.068)]
    m.loft(path_rings(mag_path, mag_shapes), PLUM, smooth=40.0)

    # Poignée pistolet inclinée, pontet, détente.
    levels = [(-0.040, 0.050, 0.088, 0.0125), (-0.060, 0.044, 0.082, 0.0135), (-0.135, 0.020, 0.058, 0.0140)]
    m.loft([ring_v(v, oct_shape(hw, back, front, 0.009, 0.007)) for v, back, front, hw in levels],
           PLUM, smooth=50.0)
    guard = [(0.084, -0.040), (0.089, -0.063), (0.104, -0.067), (0.113, -0.040)]
    m.loft(path_rings(guard, rect_shape(0.0055, 0.0016)), STEEL, smooth=50.0)
    trigger = [(0.095, -0.043), (0.098, -0.052), (0.096, -0.060)]
    m.loft(path_rings(trigger, rect_shape(0.0028, 0.0016)), EDGE, smooth=50.0)

    # Crosse bois tombante, plaque de couche en acier.
    stock = [(0.010, 0.012, -0.036, 0.0120), (-0.015, 0.012, -0.042, 0.0150),
             (-0.306, -0.012, -0.140, 0.0200), (-0.316, -0.013, -0.142, 0.0205)]
    m.loft([ring_u(u, oct_shape(hw, bot, top, 0.006, 0.006)) for u, top, bot, hw in stock],
           lambda s, i: (WOOD, WOOD, STEEL)[s], cap0=WOOD, cap1=STEEL, smooth=50.0)

    # Levier d'armement et grand sélecteur, à droite.
    m.box(0.188, 0.200, 0.006, 0.014, 0.012, 0.028, EDGE)
    m.box(0.183, 0.204, 0.004, 0.016, 0.026, 0.034, EDGE)
    m.profile([(0.052, 0.010), (0.182, 0.016), (0.186, 0.010), (0.075, -0.004), (0.060, -0.010),
               (0.052, -0.004)], 0.0122, 0.0136, STEEL)

    return m.finish("SM_Weapon_AssaultRifle", RIFLE_GRIP)


# --- Contrôles -----------------------------------------------------------------

def tri_count(mesh):
    return sum(len(p.vertices) - 2 for p in mesh.polygons)


def islands(mesh):
    """Parties connexes (indices de polygones)."""
    parent = list(range(len(mesh.vertices)))

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i
    for e in mesh.edges:
        a, b = find(e.vertices[0]), find(e.vertices[1])
        if a != b:
            parent[a] = b
    groups = {}
    for p in mesh.polygons:
        groups.setdefault(find(p.vertices[0]), []).append(p.index)
    return list(groups.values())


def check_weapon(obj, kind):
    mesh = obj.data
    errors = []
    tris = tri_count(mesh)
    if tris >= MAX_TRIS:
        errors.append(f"{obj.name} : {tris} triangles (max {MAX_TRIS - 1})")
    if not hc.transforms_applied(obj):
        errors.append(f"{obj.name} : transformations non appliquées")

    edge_faces = {}
    for p in mesh.polygons:
        for key in p.edge_keys:
            edge_faces[key] = edge_faces.get(key, 0) + 1
    open_edges = sum(1 for c in edge_faces.values() if c != 2)
    if open_edges:
        errors.append(f"{obj.name} : {open_edges} arêtes ouvertes ou non manifold")
    for idx, polys in enumerate(islands(mesh)):
        vol = 0.0
        for pi in polys:
            vs = [mesh.vertices[i].co for i in mesh.polygons[pi].vertices]
            vol += vs[0].dot(vs[1].cross(vs[2])) / 6.0
        if vol <= 0.0:
            errors.append(f"{obj.name} : partie {idx} orientée vers l'intérieur (volume {vol:.6f})")

    xs = [v.co.x for v in mesh.vertices]
    ys = [v.co.y for v in mesh.vertices]
    zs = [v.co.z for v in mesh.vertices]
    length = max(ys) - min(ys)
    lo, hi = LENGTH_RANGE[kind]
    if not lo <= length <= hi:
        errors.append(f"{obj.name} : longueur {length:.3f} m hors de [{lo} ; {hi}]")
    if not (min(xs) < 0 < max(xs) and min(ys) < 0 < max(ys) and min(zs) < 0 < max(zs)):
        errors.append(f"{obj.name} : origine hors de l'arme")
    print(f"GEN_WEAPONS: {obj.name} {tris} triangles, {length:.3f} m, {len(islands(mesh))} parties")
    return errors


# --- Aperçu --------------------------------------------------------------------

def vertex_color_material():
    """M_Weapon : couleur de sommet (valeur sRGB reprise telle quelle, comme dans Unity)."""
    mat = bpy.data.materials.new("M_Weapon")
    mat.use_nodes = True
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    bsdf = nodes["Principled BSDF"]
    attr = nodes.new("ShaderNodeVertexColor")
    attr.layer_name = "Col"
    gamma = nodes.new("ShaderNodeGamma")
    gamma.inputs["Gamma"].default_value = 1.0 / 2.2
    links.new(attr.outputs["Color"], gamma.inputs["Color"])
    links.new(gamma.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.45
    return mat


def flat_material(name, rgb, emission=0.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (*rgb, 1)
    bsdf.inputs["Roughness"].default_value = 0.9
    if emission > 0:
        bsdf.inputs["Emission Color"].default_value = (*rgb, 1)
        bsdf.inputs["Emission Strength"].default_value = emission
    return mat


def add_label(text, loc, size, mat, rotation):
    curve = bpy.data.curves.new(f"Label_{text}", "FONT")
    curve.body = text
    curve.size = size
    curve.align_x = "CENTER"
    obj = bpy.data.objects.new(f"Label_{text}", curve)
    obj.location = loc
    obj.rotation_euler = rotation
    obj.data.materials.append(mat)
    bpy.context.collection.objects.link(obj)
    return obj


def render_pass(scene, path):
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


def stack_vertically(top_path, bottom_path, out_path):
    top = bpy.data.images.load(top_path)
    bottom = bpy.data.images.load(bottom_path)
    w, h = top.size
    buf_top = [0.0] * (w * h * 4)
    buf_bot = [0.0] * (w * h * 4)
    top.pixels.foreach_get(buf_top)
    bottom.pixels.foreach_get(buf_bot)
    out = bpy.data.images.new("WeaponsPreview", w, h * 2, alpha=False)
    out.pixels.foreach_set(buf_bot + buf_top)  # rangées de bas en haut
    out.filepath_raw = out_path
    out.file_format = "PNG"
    out.save()
    for img in (top, bottom):
        bpy.data.images.remove(img)
    os.remove(top_path)
    os.remove(bottom_path)


def render_preview(pistol, rifle):
    scene = bpy.context.scene
    label_mat = flat_material("M_Label", (0.9, 0.85, 0.6), emission=0.4)
    side = (math.radians(90), 0, math.radians(-90))  # texte face à -X, lu vers -Y (droite de l'écran)

    rifle.location = (0.0, 0.0, 0.10)
    pistol.location = (0.0, 0.10, -0.17)
    labels = [
        add_label(f"Fusil d'assaut  {tri_count(rifle.data)} tris", (-0.05, 0.0, -0.05), 0.03, label_mat, side),
        add_label(f"Pistolet  {tri_count(pistol.data)} tris", (-0.05, 0.10, -0.29), 0.03, label_mat, side),
        add_label("10 cm", (-0.05, -0.32, -0.29), 0.03, label_mat, side),
    ]
    bar = bpy.data.objects.new("Scale", bpy.data.meshes.new("Scale"))
    bmb = bmesh.new()
    bmesh.ops.create_cube(bmb, size=1.0)
    bmb.to_mesh(bar.data)
    bmb.free()
    bar.scale = (0.005, 0.1, 0.006)
    bar.location = (-0.03, -0.32, -0.25)
    bar.data.materials.append(flat_material("M_Scale", (0.6, 0.15, 0.1)))
    bpy.context.collection.objects.link(bar)
    labels.append(bar)

    key = bpy.data.objects.new("Key", bpy.data.lights.new("Key", "SUN"))
    key.data.energy = 2.5
    key.rotation_euler = (math.radians(55), 0, math.radians(-120))
    fill = bpy.data.objects.new("Fill", bpy.data.lights.new("Fill", "SUN"))
    fill.data.energy = 1.0
    fill.rotation_euler = (math.radians(70), 0, math.radians(60))
    for lamp in (key, fill):
        bpy.context.collection.objects.link(lamp)
    world = bpy.data.worlds.new("World")
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.20, 0.21, 0.23, 1)
    scene.world = world

    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    bpy.context.collection.objects.link(cam)
    scene.camera = cam
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 1600, 800
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "AgX"
    scene.render.image_settings.file_format = "PNG"
    os.makedirs(os.path.dirname(PREVIEW), exist_ok=True)
    side_png = os.path.join(os.path.dirname(PREVIEW), "_weapons_side.png")
    persp_png = os.path.join(os.path.dirname(PREVIEW), "_weapons_persp.png")

    # Vue de droite orthographique (canon vers la droite de l'image).
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = 1.25
    cam.location = (-2.0, -0.17, -0.04)
    cam.rotation_euler = Vector((1, 0, 0)).to_track_quat("-Z", "Y").to_euler()
    render_pass(scene, side_png)

    # Vue 3/4 avant droite, en perspective, sans étiquettes.
    for obj in labels:
        obj.hide_render = True
    pistol.location = (-0.05, 0.10, -0.20)
    cam.data.type = "PERSP"
    cam.data.lens = 45
    cam.location = (-1.30, -1.25, 0.55)
    target = Vector((0.0, -0.17, -0.04))
    cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
    render_pass(scene, persp_png)

    stack_vertically(side_png, persp_png, PREVIEW)


# --- Principal -----------------------------------------------------------------

def main():
    hc.new_scene()
    weapon_mat = vertex_color_material()
    pistol = build_pistol()
    rifle = build_rifle()
    errors = []
    for obj, kind in ((pistol, "Pistol"), (rifle, "AssaultRifle")):
        obj.data.materials.append(weapon_mat)
        errors += check_weapon(obj, kind)
    if errors:
        raise RuntimeError("GEN_WEAPONS : " + " ; ".join(errors))

    for obj, kind in ((pistol, "Pistol"), (rifle, "AssaultRifle")):
        path = os.path.join(OUT_DIR, f"SM_Weapon_{kind}.fbx")
        hc.export_fbx(path, [obj])
        print(f"GEN_WEAPONS: écrit {path}")

    render_preview(pistol, rifle)
    print(f"GEN_WEAPONS: aperçu {PREVIEW}")


if __name__ == "__main__":
    main()

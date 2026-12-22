"""Armes : pistolet PM et fusil d'assaut AK-74, low-poly réalistes, fidèles aux photos de référence.

Conventions de harmont_common : mètres, transformations appliquées, préfixes SM_ / M_, export FBX
Unity (avant -Y Blender = +Z Unity : le canon pointe vers +Z). Exception voulue à « origine au sol » :
l'origine est à la poignée (centre de sa section, à mi-hauteur de la main), pour poser l'arme dans la main.

Silhouettes relevées sur les photos de référence (contours mesurés colonne par colonne) et mises à
l'échelle des armes réelles : PM 161 mm (photo de gauche, 1712 px), AK-74 943 mm (photo de droite,
762 px). Les coordonnées sont écrites en pixels de ces photos (pm(), ak()) puis converties en mètres.

Construction : sections arrondies (rrect : coins en arcs, flancs découpés pour rainures et fenêtres)
loftées le long du canon, de la hauteur ou d'une courbe (chargeur), profils latéraux extrudés et
chanfreinés, cylindres. Ombrage lisse, arêtes vives au-delà d'un angle propre à chaque pièce.

Pièces (sans marquage) :
- SM_Weapon_Pistol (PM) : glissière à dessus arrondi et nez arrondi, 10 stries arrière creusées,
  fenêtre d'éjection à droite, sûreté-palette à gauche, guidon et hausse à cran, chien à crête ronde
  striée, carcasse et nez, pontet ovale, détente courbe, arrêtoir, poignée enveloppante (talon de
  carcasse, creux de la main, dos bombé) en bakélite brune striée en partie basse, talon de chargeur
  et arrêtoir de chargeur.
- SM_Weapon_AssaultRifle (AK-74) : crosse bois à creusures latérales et plaque de couche, boîte de
  culasse emboutie à rivets et bossage, fenêtre d'éjection, couvercle nervuré et bouton, sélecteur à
  levier, levier d'armement, embase et planchette de hausse, garde-mains bois supérieur et inférieur
  rainurés et frettes, tube et bloc d'emprunt, canon, baguette, guidon à oreilles et tenon de
  baïonnette, frein de bouche à fenêtres, poignée et chargeur courbe en bakélite (nervures de bord,
  talon), pontet, détente, arrêtoir de chargeur.
- Chargeur de chaque arme : objet enfant (SM_Weapon_<arme>_Magazine), origine au point tenu par la main gauche, pour
  être retiré et remplacé au rechargement (MagazineSwap) ; puits de chargeur sombre dans l'arme.

Matière : couleurs de sommet "Col" (par coin, valeur reçue par le shader écrite en sRGB, comme les
autres assets) ; un seul matériau M_Weapon (Harmont/RetroLit à couleur de sommet côté Unity). Pas d'UV.

Contrôles (échec = code de sortie 1) : triangles sous MAX_TRIS, transformations appliquées, chaque
partie fermée (toute arête partagée par 2 faces) et orientée vers l'extérieur (volume signé > 0),
origine dans l'arme, longueur réelle.

Sorties :
- Assets/_Project/Art/Models/Weapons/SM_Weapon_{Pistol,AssaultRifle}.fbx
- Docs/weapons_preview.png : AK-74 vu de droite, PM vu de gauche (comme les photos), puis vue 3/4.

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

MAX_TRIS = {"Pistol": 6000, "AssaultRifle": 6000}
LENGTH_RANGE = {"Pistol": (0.155, 0.168), "AssaultRifle": (0.93, 0.96)}

# Couleurs : valeur reçue par le shader (albédo), écrite en sRGB dans l'attribut (convention du kit).
(STEEL, EDGE, BORE, PORT, BAKELITE, BAKELITE_DARK, WOOD, WOOD_DARK, PLUM, PLUM_DARK,
 MAG, MAG_DARK, SAFETY, MAG_STEEL) = range(14)
PALETTE = {
    STEEL: (0.035, 0.037, 0.043),       # acier bronzé
    EDGE: (0.085, 0.085, 0.090),        # acier usé
    BORE: (0.006, 0.006, 0.006),        # âme
    PORT: (0.014, 0.014, 0.015),        # fenêtres, fentes
    BAKELITE: (0.110, 0.024, 0.020),    # plaquette brune du PM (partie lisse)
    BAKELITE_DARK: (0.070, 0.016, 0.013),  # plaquette quadrillée
    WOOD: (0.260, 0.055, 0.012),        # bois verni orangé de l'AK-74
    WOOD_DARK: (0.120, 0.030, 0.010),   # creusures et rainures du bois
    PLUM: (0.170, 0.036, 0.018),        # poignée prune de l'AK-74
    PLUM_DARK: (0.120, 0.026, 0.013),   # rainures de la poignée
    MAG: (0.420, 0.110, 0.030),         # chargeur en bakélite orangée
    MAG_DARK: (0.240, 0.060, 0.018),    # talon du chargeur
    SAFETY: (0.110, 0.050, 0.038),      # sûreté du PM (acier revenu brun)
    MAG_STEEL: (0.230, 0.230, 0.235),   # corps du chargeur du PM (acier nu)
}

# Échelles des photos de référence (mètres par pixel).
S_PM = 0.161 / 1712.0
S_AK = 0.943 / 762.0


def pm(x, y):
    """Pixel de la photo du PM (canon à gauche) vers (u avant depuis l'arrière, v haut depuis le bas)."""
    return ((1862.0 - x) * S_PM, (1462.0 - y) * S_PM)


def ak(x, y):
    """Pixel de la photo de l'AK-74 (canon à droite) vers (u avant depuis la plaque de couche, v depuis l'âme)."""
    return ((x - 20.0) * S_AK, (89.0 - y) * S_AK)


def W(p):
    """Repère de conception (u avant, v haut, r droite du tireur) vers Blender (avant -Y)."""
    u, v, r = p
    return Vector((-r, -u, v))


# --- Sections (a = largeur selon r, b = autre axe) -------------------------------

def rrect(hw, b0, b1, r0, r1, n=2, splits=()):
    """Section à coins arrondis : a dans [-hw, hw], b de b0 à b1, rayon r0 côté b0, r1 côté b1,
    n segments par coin. splits : (b, rentrée) ajoute un point sur chaque flanc (rainure si > 0,
    nervure si < 0) ; le nombre de points ne dépend que de n et de len(splits)."""
    h = b1 - b0
    r0 = max(1e-4, min(r0, hw * 0.98, h * 0.49))
    r1 = max(1e-4, min(r1, hw * 0.98, h * 0.49))
    lo, hi = b0 + r0, b1 - r1
    pts = []

    def arc(ca, cb, rad, a_from, a_to):
        for k in range(n + 1):
            t = math.radians(a_from + (a_to - a_from) * k / n)
            pts.append((ca + rad * math.cos(t), cb + rad * math.sin(t)))

    span = max(hi - lo, 1e-5)
    sp = []
    for k, (b, inset) in enumerate(sorted(splits)):
        eps = span * (k + 1) / (len(splits) + 1) * 1e-3
        sp.append((min(max(b, lo + eps), hi - span * 1e-3 + eps), inset))
    arc(hw - r0, b0 + r0, r0, -90, 0)
    for b, inset in sp:
        pts.append((hw - inset, b))
    arc(hw - r1, b1 - r1, r1, 0, 90)
    arc(-hw + r1, b1 - r1, r1, 90, 180)
    for b, inset in reversed(sp):
        pts.append((-hw + inset, b))
    arc(-hw + r0, b0 + r0, r0, 180, 270)
    return pts


def circle_shape(radius, n):
    return [(radius * math.cos(2 * math.pi * (i + 0.5) / n - math.pi / 2),
             radius * math.sin(2 * math.pi * (i + 0.5) / n - math.pi / 2)) for i in range(n)]


def ring_u(u, shape, cv=0.0, cr=0.0):
    """Section perpendiculaire à l'axe u : (a, b) -> (u, cv + b, cr + a)."""
    return [Vector((u, cv + b, cr + a)) for a, b in shape]


def ring_v(v, shape, cu=0.0):
    """Section horizontale : (a, b) -> (cu + b, v, a)."""
    return [Vector((cu + b, v, a)) for a, b in shape]


def ring_r(r, shape, cu, cv):
    """Section perpendiculaire à r : (a, b) -> (cu + a, cv + b, r)."""
    return [Vector((cu + a, cv + b, r)) for a, b in shape]


def ring_seg(c, e, shape):
    """Section dans le plan (r, e) centrée en c (u, v) : (a, b) -> c + b e + a r."""
    return [Vector((c[0] + b * e[0], c[1] + b * e[1], a)) for a, b in shape]


def path_rings(points, shapes):
    """Sections perpendiculaires à un chemin du plan (u, v) ; b selon la normale."""
    rings = []
    for i, (u, v) in enumerate(points):
        a_pt = points[max(i - 1, 0)]
        b_pt = points[min(i + 1, len(points) - 1)]
        t = Vector((b_pt[0] - a_pt[0], b_pt[1] - a_pt[1])).normalized()
        shape = shapes[i] if isinstance(shapes[0], list) else shapes
        rings.append(ring_seg((u, v), (-t.y, t.x), shape))
    return rings


def smooth_path(points, sub):
    """Catmull-Rom par les points (sub échantillons par segment), extrémités conservées."""
    pts = [Vector(p) for p in points]
    out = []
    for i in range(len(pts) - 1):
        p0, p1, p2 = pts[max(i - 1, 0)], pts[i], pts[i + 1]
        p3 = pts[min(i + 2, len(pts) - 1)]
        for k in range(sub):
            t = k / sub
            t2, t3 = t * t, t * t * t
            q = 0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2
                       + (-p0 + 3 * p1 - 3 * p2 + p3) * t3)
            out.append((q.x, q.y))
    out.append(tuple(pts[-1]))
    return out


def refine_levels(levels, max_gap):
    """Ajoute des niveaux interpolés là où deux niveaux successifs sont écartés de plus de max_gap."""
    out = [levels[0]]
    for a, b in zip(levels, levels[1:]):
        steps = max(1, math.ceil((b[0] - a[0]) / max_gap))
        for k in range(1, steps + 1):
            t = k / steps
            out.append(tuple(x + (y - x) * t for x, y in zip(a, b)))
    return out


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
        """Anneaux reliés par des quads. color : clé fixe ou color(segment, milieu, normale sortante)
        (repère u, v, r). Bouts fermés (cap0/cap1, sinon la couleur fixe ou STEEL)."""
        part = self._begin(smooth)
        vs = [[self.bm.verts.new(W(p)) for p in ring] for ring in rings]
        n = len(rings[0])
        fixed = None if callable(color) else color
        for s in range(len(rings) - 1):
            center = sum(rings[s] + rings[s + 1], Vector()) / (2 * n)
            for i in range(n):
                j = (i + 1) % n
                if fixed is not None:
                    c = fixed
                else:
                    p0, p1, p2, p3 = rings[s][i], rings[s][j], rings[s + 1][j], rings[s + 1][i]
                    mid = (p0 + p1 + p2 + p3) / 4
                    nrm = (p2 - p0).cross(p3 - p1)
                    if nrm.length < 1e-12:
                        nrm = mid - center
                    nrm.normalize()
                    if nrm.dot(mid - center) < 0:
                        nrm = -nrm
                    c = color(s, mid, nrm)
                self._face((vs[s][i], vs[s][j], vs[s + 1][j], vs[s + 1][i]), c, part)
        default = fixed if fixed is not None else STEEL
        self._face(list(reversed(vs[0])), default if cap0 is None else cap0, part)
        self._face(vs[-1], default if cap1 is None else cap1, part)

    def profile(self, poly, r0, r1, color, chamfer=0.0, smooth=40.0):
        """Profil latéral (u, v) extrudé de r0 à r1 (nombres ou fonctions de u), contour chanfreiné."""
        part = self._begin(smooth)
        f0 = r0 if callable(r0) else (lambda u, k=r0: k)
        f1 = r1 if callable(r1) else (lambda u, k=r1: k)
        left = [self.bm.verts.new(W((u, v, f0(u)))) for u, v in poly]
        right = [self.bm.verts.new(W((u, v, f1(u)))) for u, v in poly]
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

    def finish(self, name, origin):
        """Origine en `origin` (u, v), normales, triangles, arêtes vives, mesh et couleurs de sommet."""
        bm = self.bm
        shift = W((origin[0], origin[1], 0.0))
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
            e.smooth = f0.normal.angle(f1.normal, 0.0) <= limit and f0.material_index == f1.material_index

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


def with_magazine(weapon, magazine, weapon_origin, hold):
    """Chargeur en enfant de l'arme, origine au point tenu par la main gauche `hold` (u, v)."""
    obj = magazine.finish(weapon.name + "_Magazine", hold)
    obj.parent = weapon
    obj.location = W((hold[0] - weapon_origin[0], hold[1] - weapon_origin[1], 0.0))
    return weapon


def px_poly(conv, pts):
    return [conv(x, y) for x, y in pts]


# --- Pistolet PM ----------------------------------------------------------------

PM_SLIDE_HW = 0.0118
PM_FRAME_HW = 0.0105
PISTOL_GRIP = pm(1536, 1000)  # centre de la poignée à mi-main


def pm_v(y):
    return pm(0, y)[1]


def pm_u(x):
    return pm(x, 0)[0]


def build_pistol():
    m = WeaponMesh()
    v_groove_lo, v_groove_hi = pm_v(436), pm_v(290)  # bande basse des flancs (stries, fenêtre)

    # Glissière : stations (x, haut, bas, échelle de largeur, rentrée des stries).
    st = [(150, 250, 322, 0.50, 0), (156, 222, 350, 0.66, 0), (164, 200, 375, 0.78, 0),
          (174, 184, 398, 0.87, 0), (186, 172, 420, 0.93, 0), (200, 166, 440, 0.975, 0),
          (215, 164, 447, 1.0, 0), (960, 164, 447, 1.0, 0), (1120, 164, 447, 1.0, 0)]
    grooves = set()
    for k in range(10):
        xc = 1162 + k * 30
        for dx, inset in ((-7, 0), (0, 0.0008), (7, 0)):
            st.append((xc + dx, 164, 447, 1.0, inset))
        grooves.update((len(st) - 3, len(st) - 2))  # segments entrant et sortant de la strie
    st += [(1690, 164, 447, 1.0, 0), (1725, 174, 447, 1.0, 0), (1755, 188, 447, 0.99, 0),
           (1780, 205, 447, 0.97, 0), (1800, 225, 447, 0.95, 0)]
    rings = []
    for x, yt, yb, f, inset in st:
        shape = rrect(PM_SLIDE_HW * f, pm_v(yb), pm_v(yt), 0.0008, 0.0062 * f, 3,
                      [(v_groove_lo, inset), (v_groove_hi, inset)])
        rings.append(ring_u(pm_u(x), shape))
    port_seg = 7  # entre x 960 et 1120

    def slide_color(s, mid, n):
        in_band = v_groove_lo - 0.0003 < mid.y < v_groove_hi + 0.0003 and abs(n.z) > 0.6
        if s in grooves and in_band:
            return EDGE
        if s == port_seg and in_band and mid.z > 0:
            return PORT  # fenêtre d'éjection à droite
        return STEEL
    m.loft(rings, slide_color, smooth=48.0)

    # Bouche : canon affleurant et âme creuse.
    bore_v = pm_v(286)
    u_front = pm_u(150)
    m.loft([ring_u(pm_u(162), circle_shape(0.0048, 12), bore_v),
            ring_u(u_front + 0.0004, circle_shape(0.0048, 12), bore_v),
            ring_u(u_front + 0.0004, circle_shape(0.0026, 12), bore_v),
            ring_u(u_front - 0.004, circle_shape(0.0026, 12), bore_v)],
           lambda s, mid, n: (STEEL, EDGE, BORE)[s], cap0=STEEL, cap1=BORE, smooth=50.0)

    # Carcasse sous la glissière : nez, dessus du pontet, jusque dans la poignée.
    bottom = [(440, 470), (455, 482), (500, 489), (550, 494), (600, 497), (640, 505), (690, 585),
              (700, 582), (750, 544), (800, 535), (850, 530), (900, 536), (950, 548), (1000, 565),
              (1050, 580), (1100, 600), (1140, 640), (1170, 660)]
    rings = []
    for x, yb in bottom:
        hw = PM_FRAME_HW * (0.72 if x == 440 else 0.9 if x == 455 else 1.0)
        rings.append(ring_u(pm_u(x), rrect(hw, pm_v(yb), pm_v(445), 0.003, 0.0005, 2)))
    m.loft(rings, STEEL, smooth=50.0)

    # Pontet ovale et détente courbe.
    guard = [(700, 575), (675, 605), (662, 645), (668, 700), (695, 762), (745, 806), (800, 825),
             (900, 840), (1000, 846), (1065, 836), (1112, 808), (1145, 770)]
    m.loft(path_rings(px_poly(pm, smooth_path(guard, 3)), rrect(0.0045, -0.0014, 0.0014, 0.0008, 0.0008, 2)),
           STEEL, smooth=50.0)
    trigger = smooth_path([(965, 560), (940, 600), (915, 645), (893, 680), (866, 708), (836, 730), (808, 743),
                           (788, 748)], 2)
    shapes = [rrect(0.0028, -t, t, 0.0005, 0.0005, 1)
              for t in (0.0022 - 0.0012 * k / (len(trigger) - 1) for k in range(len(trigger)))]
    m.loft(path_rings(px_poly(pm, trigger), shapes), EDGE, smooth=50.0)

    # Poignée enveloppante : niveaux (y, avant x, arrière x, demi-largeur).
    levels = [(455, 1140, 1800, 0.0105), (497, 1145, 1852, 0.0105), (548, 1148, 1850, 0.0110),
              (560, 1150, 1815, 0.0125), (580, 1150, 1765, 0.0140), (615, 1150, 1725, 0.0148),
              (690, 1152, 1711, 0.0152), (768, 1158, 1725, 0.0152), (823, 1165, 1750, 0.0152),
              (873, 1200, 1773, 0.0152), (932, 1250, 1793, 0.0152), (1000, 1262, 1812, 0.0152),
              (1083, 1275, 1834, 0.0152), (1144, 1282, 1850, 0.0152), (1250, 1300, 1862, 0.0152),
              (1362, 1312, 1860, 0.0150), (1402, 1316, 1850, 0.0150), (1430, 1320, 1812, 0.0148),
              (1450, 1323, 1760, 0.0146), (1460, 1325, 1720, 0.0140)]
    levels = refine_levels(levels, 60)
    rings = []
    for y, front, back, hw in levels:
        b0, b1 = pm_u(back), pm_u(front)
        rings.append(ring_v(pm_v(y), rrect(hw, b0, b1, 0.010, 0.006, 3)))
    v_panel_top, v_checker = pm_v(545), pm_v(790)

    def grip_color(s, mid, n):
        if mid.y > v_panel_top or abs(n.z) < 0.55:
            return STEEL  # carcasse, bande avant et dos métalliques
        return BAKELITE if mid.y > v_checker else BAKELITE_DARK  # appui-pouce lisse, partie basse quadrillée
    m.loft(rings, grip_color, cap0=STEEL, cap1=STEEL, smooth=50.0)

    # Puits de chargeur (visible chargeur retiré), arrêtoir, puis chargeur : corps dans la poignée et talon.
    well = rrect(0.0095, pm_u(1705), pm_u(1345), 0.002, 0.002, 1)
    m.loft([ring_v(pm_v(1461.5), well), ring_v(pm_v(1450), well)], BORE, smooth=40.0)
    mag = WeaponMesh()
    mag.loft([ring_v(pm_v(y), rrect(0.0090, pm_u(back), pm_u(front), 0.002, 0.002, 1))
              for y, front, back in ((1464, 1348, 1700), (1400, 1338, 1690), (700, 1205, 1555), (620, 1190, 1540))],
             MAG_STEEL, cap0=STEEL, cap1=BORE, smooth=40.0)
    base = rrect(0.0118, pm_u(1500), pm_u(1292), 0.002, 0.003, 1)
    mag.loft([ring_v(pm_v(1462), base), ring_v(pm_v(1430), base)], STEEL, smooth=40.0)
    m.profile(px_poly(pm, [(1795, 1440), (1850, 1430), (1855, 1455), (1800, 1462)]), -0.006, 0.006, EDGE)

    # Chien : crête ronde striée et corps.
    hub = pm(1830, 292)
    disc = circle_shape(0.0031, 14)

    def knurl(s, mid, n):
        ang = math.atan2(mid.y - hub[1], mid.x - hub[0])
        return EDGE if int((ang + math.pi) / (2 * math.pi / 14)) % 2 else STEEL
    m.loft([ring_r(-0.0034, disc, *hub), ring_r(0.0034, disc, *hub)], knurl, cap0=STEEL, cap1=STEEL,
           smooth=40.0)
    m.profile(px_poly(pm, [(1800, 300), (1838, 290), (1856, 400), (1856, 450), (1810, 452), (1800, 380)]),
              -0.0032, 0.0032, STEEL, chamfer=0.0006)

    # Organes à gauche : sûreté-palette sur la glissière, arrêtoir de culasse sur la carcasse.
    safety = [(1462, 306), (1495, 286), (1560, 276), (1640, 276), (1688, 292), (1692, 318), (1660, 336),
              (1560, 338), (1495, 328)]
    m.profile(px_poly(pm, safety), -PM_SLIDE_HW - 0.0016, -PM_SLIDE_HW + 0.0004, SAFETY, chamfer=0.0005)
    stop = [(1132, 458), (1272, 458), (1275, 505), (1260, 548), (1138, 552)]
    m.profile(px_poly(pm, stop), -PM_FRAME_HW - 0.0014, -PM_FRAME_HW + 0.0004, EDGE, chamfer=0.0004)

    # Guidon et hausse à cran.
    m.profile(px_poly(pm, [(198, 166), (258, 166), (252, 152), (236, 143), (214, 146)]), -0.0011, 0.0011,
              STEEL, chamfer=0.0003)
    post = px_poly(pm, [(1590, 166), (1656, 166), (1652, 130), (1598, 125)])
    m.profile(post, 0.0015, 0.0058, STEEL, chamfer=0.0003)
    m.profile(post, -0.0058, -0.0015, STEEL, chamfer=0.0003)
    m.profile(px_poly(pm, [(1590, 166), (1656, 166), (1654, 152), (1592, 152)]), -0.0016, 0.0016, STEEL)

    return with_magazine(m.finish("SM_Weapon_Pistol", PISTOL_GRIP), mag, PISTOL_GRIP, pm(1525, 1462))


# --- Fusil d'assaut AK-74 -------------------------------------------------------

RIFLE_GRIP = ak(258.5, 170)  # centre de la poignée à mi-main (âme du canon en v = 0)


def ak_v(y):
    return ak(0, y)[1]


def ak_u(x):
    return ak(x, 0)[0]


def ak_tube(x0, x1, yc, radius, sides, color, smooth=50.0):
    return [ring_u(ak_u(x0), circle_shape(radius, sides), ak_v(yc)),
            ring_u(ak_u(x1), circle_shape(radius, sides), ak_v(yc))]


def build_rifle():
    m = WeaponMesh()

    # Crosse bois : contour relevé (x, haut, bas), largeur croissante vers la plaque de couche.
    stock = [(22, 96, 181), (30, 93, 182), (45, 93, 179), (60, 93, 175), (80, 93, 169), (100, 93, 164),
             (120, 94, 158), (140, 93, 152), (150, 94, 149), (158, 98, 147), (165, 101, 145),
             (172, 101, 143), (180, 99, 141), (190, 96, 139), (200, 94, 136), (210, 92, 133),
             (220, 90, 130), (234, 88, 127)]

    def stock_hw(x):
        return 0.021 + (x - 22) * (0.0135 - 0.021) / (234 - 22)
    m.loft([ring_u(ak_u(x), rrect(stock_hw(x), ak_v(yb), ak_v(yt), 0.008, 0.010, 2)) for x, yt, yb in stock],
           WOOD, smooth=50.0)
    plate = rrect(stock_hw(22) + 0.0004, ak_v(182), ak_v(95), 0.008, 0.010, 2)
    m.loft([ring_u(ak_u(15), plate), ring_u(ak_u(22.5), plate)], STEEL, smooth=50.0)
    # Creusures latérales de la crosse.
    slot = px_poly(ak, [(50, 133), (66, 122), (156, 99), (171, 102), (162, 111), (68, 139)])
    for side in (1, -1):
        def outer(u, s=side, d=0.0002):
            return s * (stock_hw(20 + u / S_AK) + d)

        def inner(u, s=side):
            return s * (stock_hw(20 + u / S_AK) - 0.0008)
        m.profile(slot, inner, outer, WOOD_DARK)

    # Boîte de culasse emboutie (fenêtre d'éjection à droite, sous le couvercle).
    rec = [(228, 90, 128), (236, 82, 127), (245, 80, 126), (290, 80, 125), (300, 80, 124), (330, 80, 122),
           (345, 80, 121), (352, 80, 118), (357, 80, 117), (418, 80, 117), (452, 80, 116)]
    v_port = ak_v(92)
    rings = [ring_u(ak_u(x), rrect(0.0122, ak_v(yb), ak_v(yt), 0.0015, 0.0010, 1, [(v_port, 0.0)]))
             for x, yt, yb in rec]

    def rec_color(s, mid, n):
        if s == 7 and mid.z > 0 and n.z > 0.6 and mid.y > v_port:
            return PORT  # fenêtre d'éjection
        return STEEL
    m.loft(rings, rec_color, smooth=50.0)
    # Couvercle de culasse arrondi, nervures transversales, bouton arrière.
    cover = [(248, 72, 0.0), (252, 66, 0.0), (258, 63, 0.0)]
    for xc in (300, 340, 380):
        cover += [(xc - 4, 63, 0.0), (xc, 62.4, 0.0007), (xc + 4, 63, 0.0)]
    cover.append((425, 63, 0.0))
    m.loft([ring_u(ak_u(x), rrect(0.0128 + bump, ak_v(80), ak_v(yt), 0.0004, 0.0085, 3))
            for x, yt, bump in cover], STEEL, smooth=50.0)
    button = rrect(0.006, ak_v(76), ak_v(66), 0.003, 0.003, 2)
    m.loft([ring_u(ak_u(232), button), ring_u(ak_u(249), button)], EDGE, smooth=50.0)
    # Bossage au-dessus du chargeur et rivets des boîtiers.
    for side in (1, -1):
        m.profile(px_poly(ak, [(362, 96), (378, 96), (378, 104), (362, 104)]),
                  side * 0.0118, side * 0.0130, STEEL, chamfer=0.0003)
        for x, y in ((405, 97), (414, 106), (398, 108), (242, 103), (242, 116), (305, 110), (320, 110)):
            u, v = ak(x, y)
            c = circle_shape(0.0017, 6)
            m.loft([ring_r(side * 0.0118, c, u, v), ring_r(side * 0.0129, c, u, v)], EDGE, smooth=60.0)

    # Embase de hausse, planchette, curseur et cran.
    sight = [(420, 63, 0.0122), (428, 56, 0.0122), (440, 55, 0.0118), (480, 55, 0.0105),
             (490, 56, 0.0100), (497, 58, 0.0095)]
    m.loft([ring_u(ak_u(x), rrect(hw, ak_v(92), ak_v(yt), 0.002, 0.004, 2)) for x, yt, hw in sight],
           STEEL, smooth=50.0)
    m.profile(px_poly(ak, [(436, 55), (480, 55), (478, 51), (440, 49)]), -0.0075, 0.0075, STEEL, chamfer=0.0003)
    m.profile(px_poly(ak, [(452, 55), (462, 55), (462, 47), (452, 47)]), -0.0092, 0.0092, EDGE, chamfer=0.0003)
    notch = px_poly(ak, [(436, 55), (443, 55), (443, 47), (436, 46)])
    m.profile(notch, 0.0018, 0.0060, STEEL)
    m.profile(notch, -0.0060, -0.0018, STEEL)

    # Levier d'armement (tige et bouton arrondi) et sélecteur à levier, à droite.
    m.profile(px_poly(ak, [(433, 86), (446, 86), (446, 92), (433, 92)]), 0.0125, 0.030, EDGE)
    cu, cv = ak(440, 89)
    knob = [(0.026, 0.85), (0.028, 1.0), (0.034, 1.0), (0.036, 0.75)]
    m.loft([ring_r(r, [(a * f, b * f) for a, b in rrect(0.0072, -0.0065, 0.0065, 0.005, 0.005, 2)], cu, cv)
            for r, f in knob], EDGE, smooth=50.0)
    selector = [(266, 98), (272, 90), (286, 86), (352, 79), (360, 80), (360, 86), (354, 88), (300, 95),
                (292, 106), (281, 109), (270, 106)]
    m.profile(px_poly(ak, selector), 0.0122, 0.0136, STEEL, chamfer=0.0003)
    pu, pv = ak(272, 98)
    pivot = circle_shape(0.004, 10)
    m.loft([ring_r(0.0122, pivot, pu, pv), ring_r(0.0142, pivot, pu, pv)], EDGE, smooth=50.0)

    # Poignée prune à deux rainures verticales par flanc : niveaux (y, arrière x, avant x, demi-largeur).
    grip = [(122, 249, 293, 0.0125), (128, 249, 292, 0.0130), (138, 246, 290, 0.0135), (150, 244, 283, 0.0140),
            (160, 242, 280, 0.0143), (168, 240, 278, 0.0145), (174, 239, 275, 0.0145), (184, 235, 272, 0.0145),
            (191, 234, 270, 0.0145), (202, 231, 268, 0.0143), (210, 231, 266, 0.0140), (214, 236, 264, 0.0136)]
    grip_hw = []
    rings = []
    for y, back, front, hw in grip:
        b0, b1 = ak_u(back), ak_u(front)
        d = b1 - b0
        splits = [(b0 + d * f, ins) for f, ins in ((0.30, 0.0), (0.36, 0.0005), (0.46, 0.0005), (0.52, 0.0),
                                                   (0.58, 0.0005), (0.68, 0.0005), (0.74, 0.0))]
        rings.append(ring_v(ak_v(y), rrect(hw, b0, b1, 0.010, 0.007, 3, splits)))
        grip_hw.append(hw)

    def grip_color(s, mid, n):
        hw = min(grip_hw[s], grip_hw[s + 1])
        return PLUM_DARK if abs(n.z) > 0.9 and abs(mid.z) < hw - 0.0004 else PLUM
    m.loft(rings, grip_color, cap0=PLUM, cap1=PLUM, smooth=50.0)

    # Pontet, détente, arrêtoir de chargeur.
    guard = [(290, 126), (296, 138), (306, 145), (320, 149), (336, 151), (348, 149), (354, 140), (356, 124),
             (356, 116)]
    m.loft(path_rings(px_poly(ak, smooth_path(guard, 3)), rrect(0.0055, -0.0012, 0.0012, 0.0005, 0.0005, 1)),
           STEEL, smooth=50.0)
    trig = smooth_path([(318, 116), (321, 126), (322, 134), (319, 142)], 2)
    m.loft(path_rings(px_poly(ak, trig), [rrect(0.0028, -t, t, 0.0005, 0.0005, 1)
                                          for t in (0.0018 - 0.0007 * k / (len(trig) - 1) for k in range(len(trig)))]),
           EDGE, smooth=50.0)
    m.profile(px_poly(ak, [(356, 117), (362, 117), (363, 151), (357, 152)]), -0.0065, 0.0065, STEEL,
              chamfer=0.0004)

    # Chargeur courbe : sections entre le bord arrière R et le bord avant F relevés, nervures de bord, talon.
    pairs = [((357, 117), (415, 117)), ((361, 145), (418, 135)), ((368, 168), (424, 160)),
             ((377, 193), (433, 186)), ((388, 217), (443, 207)), ((401, 242), (453, 224)),
             ((414, 265), (462, 236))]
    rings = []
    mids = []
    for rpt, fpt in pairs:
        r_uv, f_uv = Vector(ak(*rpt)), Vector(ak(*fpt))
        c, e = (r_uv + f_uv) / 2, (f_uv - r_uv).normalized()
        half = (f_uv - r_uv).length / 2
        splits = [(-half + 0.0045, -0.0007), (-half + 0.0090, -0.0007),
                  (half - 0.0090, -0.0007), (half - 0.0045, -0.0007)]
        rings.append(ring_seg(c, e, rrect(0.0128, -half, half, 0.004, 0.006, 2, splits)))
        mids.append((c, e, half, splits))
    c5, c6 = mids[-2][0], mids[-1][0]
    down = (c6 - c5).normalized()
    c, e, half, splits = mids[-1]
    rings.append(ring_seg(c, e, rrect(0.0134, -half - 0.002, half + 0.002, 0.004, 0.006, 2, splits)))
    rings.append(ring_seg(c + down * 0.006, e, rrect(0.0134, -half - 0.002, half + 0.002, 0.004, 0.006, 2,
                                                     splits)))
    last = len(rings) - 2
    mag = WeaponMesh()
    mag.loft(rings, lambda s, mid, n: MAG_DARK if s >= last - 1 else MAG, cap0=MAG, cap1=MAG_DARK, smooth=45.0)
    # Puits de chargeur, visible chargeur retiré.
    m.profile(px_poly(ak, [(360, 112), (412, 112), (412, 117.8), (360, 117.8)]), -0.0105, 0.0105, BORE)
    m.profile(px_poly(ak, [(414, 110), (422, 110), (422, 121), (414, 121)]), -0.006, 0.006, STEEL)

    # Garde-main inférieur bois (rainure longitudinale) et frettes.
    lower = [(455, 77, 120, 0.0), (460, 77, 120, 0.0), (493, 77, 119, 0.0), (500, 80, 112, 0.003),
             (575, 80, 110, 0.003), (581, 81, 109, 0.0)]
    rings = [ring_u(ak_u(x), rrect(0.0215, ak_v(yb), ak_v(yt), 0.012, 0.003, 3,
                                   [(ak_v(89), ins), (ak_v(85), ins)])) for x, yt, yb, ins in lower]
    v_g0, v_g1 = ak_v(89), ak_v(85)
    m.loft(rings, lambda s, mid, n: WOOD_DARK if v_g0 - 0.0003 < mid.y < v_g1 + 0.0003 and abs(n.z) > 0.8
           and s in (3,) else WOOD, smooth=50.0)
    band = rrect(0.0225, ak_v(108), ak_v(78), 0.012, 0.004, 3)
    m.loft([ring_u(ak_u(579), band), ring_u(ak_u(590), band)], STEEL, smooth=50.0)
    band = rrect(0.0225, ak_v(121), ak_v(76), 0.012, 0.004, 3)
    m.loft([ring_u(ak_u(451), band), ring_u(ak_u(457), band)], STEEL, smooth=50.0)

    # Garde-main supérieur bois rainuré, tube d'emprunt, bloc d'emprunt.
    upper = [(497, 59, 77, 0.85, 0.0), (502, 57, 77, 1.0, 0.0015), (577, 57, 77, 1.0, 0.0015),
             (582, 59, 76, 0.9, 0.0)]
    rings = [ring_u(ak_u(x), rrect(0.0145 * f, ak_v(yb), ak_v(yt), 0.002, 0.009 * f, 3,
                                   [(ak_v(67), ins), (ak_v(64), ins)])) for x, yt, yb, f, ins in upper]
    v_u0, v_u1 = ak_v(67), ak_v(64)
    m.loft(rings, lambda s, mid, n: WOOD_DARK if s == 1 and v_u0 - 0.0003 < mid.y < v_u1 + 0.0003
           and abs(n.z) > 0.8 else WOOD, smooth=50.0)
    m.loft(ak_tube(578, 636, 70.5, 0.0085, 12, STEEL), STEEL, smooth=50.0)
    gas = [(630, 64, 104), (645, 64, 104), (653, 76, 104), (657, 84, 102)]
    m.loft([ring_u(ak_u(x), rrect(0.0105, ak_v(yb), ak_v(yt), 0.003, 0.004, 2)) for x, yt, yb in gas],
           STEEL, smooth=50.0)

    # Canon, baguette.
    m.loft(ak_tube(450, 736, 89, 0.0083, 12, STEEL), STEEL, smooth=50.0)
    m.loft(ak_tube(585, 715, 98.5, 0.0028, 6, EDGE), EDGE, smooth=60.0)
    m.loft(ak_tube(700, 713, 98.5, 0.0036, 8, EDGE), EDGE, smooth=50.0)

    # Guidon : embase, tour, oreilles, guidon, tenon de baïonnette.
    base = rrect(0.0105, ak_v(104), ak_v(83), 0.004, 0.004, 2)
    m.loft([ring_u(ak_u(705), base), ring_u(ak_u(728), base)], STEEL, smooth=50.0)
    m.profile(px_poly(ak, [(709, 84), (726, 84), (726, 66), (709, 66)]), -0.009, 0.009, STEEL, chamfer=0.0005)
    ear = px_poly(ak, [(711, 68), (725, 68), (725, 52), (721, 48), (715, 48), (711, 52)])
    m.profile(ear, 0.0055, 0.0085, STEEL, chamfer=0.0003)
    m.profile(ear, -0.0085, -0.0055, STEEL, chamfer=0.0003)
    m.profile(px_poly(ak, [(716, 68), (720, 68), (720, 53), (716, 53)]), -0.0012, 0.0012, EDGE)
    m.profile(px_poly(ak, [(716, 103), (728, 103), (728, 116), (718, 116)]), -0.004, 0.004, STEEL,
              chamfer=0.0004)

    # Frein de bouche : collet, corps à évents supérieurs et grandes fenêtres latérales, âme.
    brake = [(728, 0.0094), (735, 0.0094), (736, 0.0112), (748, 0.0112), (752, 0.0112), (758, 0.0112),
             (770, 0.0112), (776, 0.0112), (782, 0.0090)]
    rings = [ring_u(ak_u(x), circle_shape(r, 16), ak_v(89)) for x, r in brake]
    rings += [ring_u(ak_u(782), circle_shape(0.0032, 16), ak_v(89)),
              ring_u(ak_u(777), circle_shape(0.0032, 16), ak_v(89))]

    def brake_color(s, mid, n):
        if s == 4 and n.y > 0.6:
            return PORT  # évents supérieurs
        if s == 5 and abs(n.z) > 0.55:
            return PORT  # fenêtres latérales
        if s == 8:
            return EDGE  # couronne
        if s == 9:
            return BORE
        return STEEL
    m.loft(rings, brake_color, cap0=STEEL, cap1=BORE, smooth=50.0)

    return with_magazine(m.finish("SM_Weapon_AssaultRifle", RIFLE_GRIP), mag, RIFLE_GRIP, ak(412, 212))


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


def check_mesh(obj):
    """Transformations appliquées, parties fermées et orientées vers l'extérieur."""
    mesh = obj.data
    errors = []
    if not hc.transforms_applied(obj):
        errors.append(f"{obj.name} : transformations non appliquées")

    edge_faces = {}
    for p in mesh.polygons:
        for key in p.edge_keys:
            edge_faces[key] = edge_faces.get(key, 0) + 1
    open_edges = sum(1 for c in edge_faces.values() if c != 2)
    if open_edges:
        errors.append(f"{obj.name} : {open_edges} arêtes ouvertes ou non manifold")
    parts = islands(mesh)
    for idx, polys in enumerate(parts):
        vol = 0.0
        for pi in polys:
            vs = [mesh.vertices[i].co for i in mesh.polygons[pi].vertices]
            vol += vs[0].dot(vs[1].cross(vs[2])) / 6.0
        if vol <= 0.0:
            errors.append(f"{obj.name} : partie {idx} orientée vers l'intérieur (volume {vol:.8f})")

    return errors


def check_weapon(obj, kind):
    mesh = obj.data
    magazine = obj.children[0]
    errors = check_mesh(obj) + check_mesh(magazine)
    tris = tri_count(mesh) + tri_count(magazine.data)
    if tris >= MAX_TRIS[kind]:
        errors.append(f"{obj.name} : {tris} triangles (max {MAX_TRIS[kind] - 1})")

    xs = [v.co.x for v in mesh.vertices]
    ys = [v.co.y for v in mesh.vertices]
    zs = [v.co.z for v in mesh.vertices]
    length = max(ys) - min(ys)
    lo, hi = LENGTH_RANGE[kind]
    if not lo <= length <= hi:
        errors.append(f"{obj.name} : longueur {length:.3f} m hors de [{lo} ; {hi}]")
    if not (min(xs) < 0 < max(xs) and min(ys) < 0 < max(ys) and min(zs) < 0 < max(zs)):
        errors.append(f"{obj.name} : origine hors de l'arme")
    print(f"GEN_WEAPONS: {obj.name} {tris} triangles, {length:.3f} m, {len(islands(mesh))} parties, chargeur compris")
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
    bsdf.inputs["Roughness"].default_value = 0.4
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


def stack_vertically(paths, out_path):
    """Empile des images de même largeur (la première en haut)."""
    imgs = [bpy.data.images.load(p) for p in paths]
    w = imgs[0].size[0]
    rows = []
    for img in reversed(imgs):  # rangées de bas en haut
        buf = [0.0] * (img.size[0] * img.size[1] * 4)
        img.pixels.foreach_get(buf)
        rows += buf
    out = bpy.data.images.new("WeaponsPreview", w, sum(i.size[1] for i in imgs), alpha=False)
    out.pixels.foreach_set(rows)
    out.filepath_raw = out_path
    out.file_format = "PNG"
    out.save()
    for img, p in zip(imgs, paths):
        bpy.data.images.remove(img)
        os.remove(p)


def show(weapon, visible):
    for obj in (weapon, *weapon.children):
        obj.hide_render = not visible


def render_preview(pistol, rifle):
    scene = bpy.context.scene
    label_mat = flat_material("M_Label", (0.9, 0.85, 0.6), emission=0.4)
    face_right = (math.radians(90), 0, math.radians(-90))  # lisible depuis -X
    face_left = (math.radians(90), 0, math.radians(90))    # lisible depuis +X

    key = bpy.data.objects.new("Key", bpy.data.lights.new("Key", "SUN"))
    key.data.energy = 3.0
    key.rotation_euler = (math.radians(50), 0, math.radians(-110))
    back = bpy.data.objects.new("Back", bpy.data.lights.new("Back", "SUN"))
    back.data.energy = 2.0
    back.rotation_euler = (math.radians(50), 0, math.radians(110))
    for lamp in (key, back):
        bpy.context.collection.objects.link(lamp)
    world = bpy.data.worlds.new("World")
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.55, 0.56, 0.58, 1)
    scene.world = world

    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    bpy.context.collection.objects.link(cam)
    scene.camera = cam
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 1600, 640
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "AgX"
    scene.render.image_settings.file_format = "PNG"
    os.makedirs(os.path.dirname(PREVIEW), exist_ok=True)
    folder = os.path.dirname(PREVIEW)
    paths = [os.path.join(folder, f"_weapons_{k}.png") for k in ("rifle", "pistol", "persp")]

    # AK-74 vu de droite (canon à droite), comme la photo.
    show(pistol, False)
    rifle.location = (0, 0, 0)
    label = add_label(f"AK-74  {tri_count(rifle.data) + tri_count(rifle.children[0].data)} tris", (-0.05, -0.35, -0.17), 0.03, label_mat, face_right)
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = 1.05
    cam.location = (-2.0, -0.17, 0.0)
    cam.rotation_euler = Vector((1, 0, 0)).to_track_quat("-Z", "Y").to_euler()
    render_pass(scene, paths[0])
    label.hide_render = True

    # PM vu de gauche (canon à gauche), comme la photo.
    show(pistol, True)
    show(rifle, False)
    label = add_label(f"PM  {tri_count(pistol.data) + tri_count(pistol.children[0].data)} tris", (0.05, 0.09, 0.0), 0.009, label_mat, face_left)
    cam.data.ortho_scale = 0.40
    cam.location = (2.0, -0.05, 0.012)
    cam.rotation_euler = Vector((-1, 0, 0)).to_track_quat("-Z", "Y").to_euler()
    render_pass(scene, paths[1])
    label.hide_render = True

    # Vue 3/4 avant droite des deux armes.
    show(rifle, True)
    pistol.location = (-0.05, 0.10, -0.24)
    cam.data.type = "PERSP"
    cam.data.lens = 45
    cam.location = (-1.30, -1.25, 0.55)
    target = Vector((0.0, -0.17, -0.06))
    cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
    render_pass(scene, paths[2])

    stack_vertically(paths, PREVIEW)


# --- Principal -----------------------------------------------------------------

def main():
    hc.new_scene()
    weapon_mat = vertex_color_material()
    pistol = build_pistol()
    rifle = build_rifle()
    errors = []
    for obj, kind in ((pistol, "Pistol"), (rifle, "AssaultRifle")):
        for part in (obj, *obj.children):
            part.data.materials.append(weapon_mat)
        errors += check_weapon(obj, kind)
    if errors:
        raise RuntimeError("GEN_WEAPONS : " + " ; ".join(errors))

    for obj, kind in ((pistol, "Pistol"), (rifle, "AssaultRifle")):
        path = os.path.join(OUT_DIR, f"SM_Weapon_{kind}.fbx")
        hc.export_fbx(path, [obj, *obj.children])
        print(f"GEN_WEAPONS: écrit {path}")

    render_preview(pistol, rifle)
    print(f"GEN_WEAPONS: aperçu {PREVIEW}")


if __name__ == "__main__":
    main()

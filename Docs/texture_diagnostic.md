# Diagnostic des textures (S06B-T01)

Banc : `Scenes/Dev_TextureLab.unity`, panneau F4, M_Brick (256 px), _AffineAmount 0,3, _SnapResolution 0, échelle 0,66.

## Étirement
Cause : les UV 0-1 du cube, une seule texture par face ; le mur de 20 × 4 m reçoit 12,8 × 64 texels/m (briques 5 fois trop larges), celui de 2 × 2 m 128 × 128.
Vérifié : « UV en mètres » rend les deux murs identiques ; _AffineAmount à 0 laisse l'étirement intact.

## Glissement quand la caméra bouge
Cause : _AffineAmount à 0,3 sur de grands triangles ; l'erreur d'UV dépend de la profondeur des sommets, donc change quand on avance ou tourne (pas en travelling latéral).
Vérifié : sur le sol, dérive moyenne de 1,17 m pour 1 m d'avance à 0,3, 0,58 m à 0,15 et 0,02 m (bruit de mesure) à 0 ; l'échelle de rendu n'y change rien.

## Scintillement au loin
Cause : des mips trop fins pour un filtre Point ; URP ajoute en plus un biais de −0,6 à l'échelle 0,66 (−1 à 0,5), que l'agrandissement au plus proche voisin ne compense pas.
Vérifié (UV en mètres, affine 0, variation moyenne entre images, × 1000) : biais −1 → 1,72 ; 0 → 0,72 ; +0,6 → 0,47 ; +1 → 0,34 ; +2 → 0,07 ; l'affine à 0,3 l'aggrave (1,08).

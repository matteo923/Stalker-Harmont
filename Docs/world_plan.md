# Plan du monde

Référence de placement des zones et des quêtes. Code : `Scripts/World/WorldGrid.cs`.

## Grille
- Monde de 8 km × 8 km (64 km²) : 32 × 32 cellules de 250 m, coordonnées 0 à 31.
- Origine (0, 0, 0) au coin sud-ouest de la cellule (0, 0). Cellule x vers l'est (+X), cellule y vers le nord (+Z).
- Une cellule contient ses bords sud et ouest : la cellule (3, 2) va de X 750 à 1000 et de Z 500 à 750, bornes hautes exclues.
- Une scène par cellule, nommée `Cell_X_Y` : `Cell_3_2`.
- Les positions de ce plan sont en mètres monde (X, Z). Ce sont des cibles : la hauteur et l'ajustement au terrain viennent à la construction.

## Acte I : cellules 0 à 7
Bloc de 2 km × 2 km au coin sud-ouest (X et Z de 0 à 2000). Le reste du monde (cellules 8 à 31) n'est pas encore attribué.

Nord en haut, un caractère par cellule :

```
 y
 7   .  .  .  .  .  .  .  .
 6   .  .  .  .  .  .  .  .
 5   .  .  .  .  .  .  .  .
 4   .  F  F  V  V  V  I  D
 3   H  F  F  C  x  J  I  D
 2   .  F  F  M  M  M  I  .
 1   .  .  .  M  M  M  I  .
 0   .  .  .  .  .  .  .  .
     0  1  2  3  4  5  6  7   x
```

| Repère | Zone | Cellules | Point de référence (X, Z) |
|---|---|---|---|
| H | Rue Harmont | (0, 3) | (125, 875) |
| F | Friche aux pylônes | (1 à 2, 2 à 4) | route à Z 875 |
| C | Camp du Carrefour | (3, 3) | centre (875, 875), sortie sud (875, 800), sortie nord (875, 950) |
| M | Marais | (3 à 5, 1 à 2) | bord nord-ouest (875, 650) |
| V | Voie ferrée | (3 à 5, 4) | rails à Z 1125 |
| x | Infranchissable | (4, 3) | force le choix entre marais et voie ferrée |
| J | Jonction | (5, 3) | (1375, 875) |
| I | Cordon de l'Institut | (6, 1 à 4) | grillage à X 1600, passage à (1600, 875) |
| D | Décharge | (7, 3 à 4) | entrée (1760, 875), campement (1900, 900) |
| . | Bordure, sans contenu prévu | les autres | |

## Lieux posés (Build World Attach)
Tournés d'un quart de tour : le nord de leur scène d'origine regarde l'est.
- Rue Harmont : centre (125, 875), porte de sortie (159, 875).
- Décharge : arrivée (1760, 875), emprise de X 1757 à 1818 et de Z 846 à 906 ; son campement tombe vers (1808, 891), et non sur la cible (1900, 900).

## Trajet de l'Acte I
1. Rue Harmont → friche → Camp du Carrefour, par la route, d'ouest en est : 750 m.
2. Du Camp à la jonction, au choix :
   - **Marais** (sud), 960 m : (875, 875) → (875, 650) → (1125, 600) → (1375, 650) → (1375, 875), cellules (3, 3), (3, 2), (4, 2), (5, 2), (5, 3).
   - **Voie ferrée** (nord), 1000 m : (875, 875) → (875, 1125) → (1375, 1125) → (1375, 875), cellules (3, 3), (3, 4), (4, 4), (5, 4), (5, 3).
3. Jonction → passage du cordon → entrée de la décharge : 385 m.

Total : environ 2,1 km par l'un ou l'autre itinéraire. Le cordon barre toute la largeur jouable ; son seul passage est en (6, 3).

## Quêtes

| Quête | Élément | Lieu | Position (X, Z) | Cellule |
|---|---|---|---|---|
| Q01 Le prix du lait | Médicament | Friche, au bord de la route | (420, 860) | (1, 3) |
| Q02 La Dernière Fréquence | PDA de Marek | Cordon, au pied du grillage | (1595, 860) | (6, 3) |
| Q02 La Dernière Fréquence | Dernier signal | Décharge, sous un transformateur | (1850, 1050) | (7, 4) |
| Q04 L'Homme dans la Boue | Youri | Bord du marais, au bout d'un sentier de 150 m depuis la sortie sud du Camp | (875, 650) | (3, 2) |
| Q09 La Photo Déchirée | Première moitié | Jonction, dans un wagon | (1400, 920) | (5, 3) |
| Q09 La Photo Déchirée | Seconde moitié | Campement de la décharge | (1900, 900) | (7, 3) |
| Q13 La Cachette du Pendu | Clé rouillée | Friche, cour de ferme | (600, 1100) | (2, 4) |
| Q13 La Cachette du Pendu | Casier | Friche, sous un pylône effondré | (440, 640) | (1, 2) |

- Q09 : les deux moitiés se ramassent dans n'importe quel ordre. « Campement » désigne celui de la décharge, où la moitié se trouve déjà, et non le Camp du Carrefour.
- Q13 : la ferme est au nord de la route, le pylône au sud, à environ 490 m l'un de l'autre.
- Aujourd'hui, ces éléments sont tous dans `S1_IndustrialDump`, donc dans la décharge de `Cell_7_3` ; ce plan fixe leur destination, pas leur déplacement.

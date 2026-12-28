# Performances du monde ouvert (S17B)

## Verdict : GO

Moyenne la plus basse des trois traversées : **435 images par seconde**, pour un seuil de 60. Le bloc de 8 × 8 cellules (4 km²) est gardé ; le repli sur 6 × 6 cellules (2,25 km²) n'est pas nécessaire.

**Portée du verdict :** il valide le chargement par cellules, le terrain, le brouillard et la distance de vue. Il ne valide pas un monde rempli : seules la rue Harmont (0, 3) et la décharge (7, 3) ont un décor, les 62 autres cellules n'ont que leur terrain. À remesurer quand le Camp du Carrefour, le marais et la voie ferrée seront construits.

## Mesures

| Traversée | Durée | Images/s, moyenne | Images/s, 1 % bas | Pire image | Mémoire maximale | Chargements | Chargement le plus long |
|---|---|---|---|---|---|---|---|
| 1, rue → décharge | 704 s | 447 | 191 | 169 ms | 578 Mo | 25 | 79 ms |
| 2, décharge → rue | 706 s | 435 | 257 | 155 ms | 299 Mo | 20 | 10 ms |
| 3, rue → décharge | 707 s | 458 | 256 | 130 ms | 241 Mo | 20 | 26 ms |

- **1 % bas** : moyenne du centième d'images le plus lent.
- **À surveiller** : chaque traversée a au moins une image de 130 à 170 ms, un à-coup visible. Sa cause n'a pas été cherchée.
- **Mémoire** : mémoire physique occupée par le jeu, relevée à chaque image. Sa baisse d'une traversée à l'autre peut venir de Windows, qui reprend la mémoire inactive : elle ne prouve pas à elle seule l'absence de fuite. La mémoire réservée (octets privés) était d'environ 1,1 Go lors d'un relevé à part, en début de partie.

## Conditions
- 28 décembre 2026, build Windows normal (pas de développement) de `Test_World`, éditeur Unity fermé.
- AMD Ryzen 7 260, NVIDIA GeForce RTX 5050 Laptop, 16 Go, sur secteur, Direct3D 12.
- Fenêtre de 1920 × 1080, préréglage High (rendu 3D à 0,66), sans synchronisation verticale.
- Trois traversées complètes à la suite, dans une même partie : aller, retour, aller, de la cellule (0, 3) à la cellule (7, 3), environ 1,6 km chacune.
- Vrai déplacement du joueur, touche de course tenue (l'endurance ramène la moyenne à 2,3 m/s), regard dans l'axe de la route. Un PNJ fait le même trajet, l'horloge du monde tourne.
- Non mesurés : combat, marais et voie ferrée comme itinéraires, machine moins puissante.

## Refaire la mesure
1. Tools/Harmont/Build World Test, puis un build avec `Test_World` en tête : `BuildScript.Build("S17B", false, "Test_World")`, ou en ligne de commande `-sprint S17B -startScene Test_World`. Ne pas prendre le menu (Dev), plus lent.
2. Fermer l'éditeur, puis lancer (environ 36 minutes) :

```
Builds\Harmont_S17B_Test_World\Harmont.exe -worldbench 3 -benchout bench.txt -quality High -screen-width 1920 -screen-height 1080 -screen-fullscreen 0
```

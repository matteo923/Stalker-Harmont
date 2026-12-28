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
- **Pire image** : un seul véritable à-coup, celui de la traversée 1, à l'arrivée de la décharge. Ceux des traversées 2 et 3 viennent du banc d'essai (voir « À-coups »).
- **Mémoire** : mémoire physique occupée par le jeu, relevée à chaque image. Sa baisse d'une traversée à l'autre peut venir de Windows, qui reprend la mémoire inactive : elle ne prouve pas à elle seule l'absence de fuite. La mémoire réservée (octets privés) était d'environ 1,1 Go lors d'un relevé à part, en début de partie.

## À-coups
Cherchés après coup, en temps accéléré (× 12) dans le même build, avec le profileur sur l'arrivée de la décharge.

**1. Arrivée de la décharge : 162 ms, une fois par partie.** Toute la cellule (7, 3) s'éveille sur une seule image, quand le joueur est vers X 1250, à 500 m. L'à-coup ne revient pas quand elle se recharge : ce sont surtout des coûts de première utilisation (code compilé à la volée par Mono, premiers chargements). Répartition au profileur, sur une image de 175 ms en build de développement :

| Part | Durée | Origine |
|---|---|---|
| Première image `OnGUI` | 59 ms | un script de la décharge a un `OnGUI` (`AngelHairAnomaly`, `LevelExit`) : Unity prépare toute son ancienne interface, même sans rien à dessiner |
| Éveil des objets | 48 ms | décalcomanies (14), `RadioSignal` et ses sons provisoires (12), `WitchJellyAnomaly` (7), `GravityAnomaly` (6) |
| Premiers `Start` | 44 ms | `ArtifactSpawner` (29), `AngelHairAnomaly` (12) |

**Corrigé : 28 ms au lieu de 162** (une traversée accélérée par étape, build de release) :

| Étape | Image d'arrivée |
|---|---|
| Avant | 162 ms |
| `FirstUseWarmup` : au démarrage, par tranches d'environ 2 ms, compile le code du jeu et prépare `OnGUI` et les sons provisoires | 56 ms |
| `ArtifactSpawner` pose une anomalie par image ; décalcomanies préparées au démarrage | 28 ms |

Le préchauffage dure 3 à 4 s après le lancement. Le tableau des résultats, en haut, date d'avant cette correction : les trois traversées à vitesse réelle n'ont pas été refaites.

**2. Début des traversées 2 et 3 : défaut de la mesure.** Le banc triait les durées du rapport précédent pendant la première image de la traversée suivante. Corrigé dans `WorldCrossing` : la traversée 3 n'a plus d'image au-dessus de 19 ms. Les moyennes et le 1 % bas du tableau n'en sont pas changés de façon notable (une image sur 300 000).

**3. Départ de la décharge, au retour : 34 à 40 ms** avant la correction, une image, vers X 1000. Cause non cherchée. Après la correction, un contrôle de deux traversées accélérées n'a plus aucune image au-dessus de 30 ms (pires : 27,0 et 26,4 ms).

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

Ajouter `-benchspeed 12` pour chercher un à-coup en trois minutes (les moyennes ne valent alors plus rien) ; chaque image de plus de 30 ms est notée avec sa position et la dernière cellule arrivée ou partie.

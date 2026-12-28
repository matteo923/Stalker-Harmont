using System;
using System.Collections.Generic;
using UnityEngine;

namespace Harmont.World
{
    /// <summary>
    /// Grille du monde : 32 × 32 cellules de 250 m, soit 8 km de côté (Docs/world_plan.md).
    /// L'origine du monde est le coin sud-ouest de la cellule (0, 0) ; x de cellule suit +X (est), y suit +Z (nord).
    /// Une cellule contient ses bords sud et ouest, pas ses bords nord et est. La hauteur est ignorée.
    /// </summary>
    public static class WorldGrid
    {
        /// <summary>Côté d'une cellule, en mètres.</summary>
        public const float CellSize = 250f;

        /// <summary>Nombre de cellules par côté : coordonnées 0 à 31.</summary>
        public const int CellsPerSide = 32;

        /// <summary>Côté du monde, en mètres.</summary>
        public const float WorldSize = CellSize * CellsPerSide;

        public static bool Contains(Vector2Int cell) =>
            cell.x >= 0 && cell.x < CellsPerSide && cell.y >= 0 && cell.y < CellsPerSide;

        /// <summary>Cellule sous la position ; hors du monde, une cellule que <see cref="Contains"/> refuse.</summary>
        public static Vector2Int CellAt(Vector3 position) =>
            new(Mathf.FloorToInt(position.x / CellSize), Mathf.FloorToInt(position.z / CellSize));

        /// <summary>Coin sud-ouest de la cellule, à hauteur 0.</summary>
        public static Vector3 OriginOf(Vector2Int cell) => new(cell.x * CellSize, 0f, cell.y * CellSize);

        /// <summary>Centre de la cellule, à hauteur 0.</summary>
        public static Vector3 CenterOf(Vector2Int cell) =>
            new((cell.x + 0.5f) * CellSize, 0f, (cell.y + 0.5f) * CellSize);

        /// <summary>
        /// Remplace le contenu de la liste par les voisines dans le monde, diagonales comprises (8 au plus), du
        /// sud-ouest au nord-est. La cellule elle-même n'y est pas.
        /// </summary>
        public static void GetNeighbours(Vector2Int cell, List<Vector2Int> results)
        {
            results.Clear();
            for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                {
                    if (x == 0 && y == 0) continue;
                    var neighbour = new Vector2Int(cell.x + x, cell.y + y);
                    if (Contains(neighbour)) results.Add(neighbour);
                }
        }

        /// <summary>Nom de la scène de la cellule : Cell_X_Y, sans zéros de tête.</summary>
        public static string SceneNameOf(Vector2Int cell)
        {
            if (!Contains(cell)) throw new ArgumentOutOfRangeException(nameof(cell), cell, "Cellule hors du monde.");
            return $"Cell_{cell.x}_{cell.y}";
        }
    }
}

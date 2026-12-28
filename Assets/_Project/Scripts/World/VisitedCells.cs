using System;
using System.Collections.Generic;
using Harmont.Save;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Harmont.World
{
    /// <summary>
    /// Cellules de <see cref="WorldGrid"/> où le joueur est déjà entré, conservées entre les scènes et vidées au lancement
    /// du jeu. Le point de contrôle les enregistre avec les notes : une cellule découverte après lui est à redécouvrir.
    /// </summary>
    [NoAutoStaticsCleanup] // vidé à la main par ResetOnLoad
    public static class VisitedCells
    {
        static readonly bool[] s_visited = new bool[WorldGrid.CellsPerSide * WorldGrid.CellsPerSide];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnLoad() => Clear();

        /// <summary>Nombre de cellules visitées.</summary>
        public static int Count { get; private set; }

        /// <summary>Faux hors du monde.</summary>
        public static bool Contains(Vector2Int cell) => WorldGrid.Contains(cell) && s_visited[IndexOf(cell)];

        /// <summary>Marque la cellule ; faux si elle l'était déjà ou si elle est hors du monde.</summary>
        public static bool Add(Vector2Int cell)
        {
            if (!WorldGrid.Contains(cell) || s_visited[IndexOf(cell)]) return false;
            s_visited[IndexOf(cell)] = true;
            Count++;
            return true;
        }

        public static void Clear()
        {
            Array.Clear(s_visited, 0, s_visited.Length);
            Count = 0;
        }

        /// <summary>Copie des cellules visitées, du sud-ouest au nord-est.</summary>
        public static Vector2Int[] CaptureSnapshot()
        {
            var cells = new List<Vector2Int>(Count);
            for (int i = 0; i < s_visited.Length; i++)
                if (s_visited[i]) cells.Add(new Vector2Int(i % WorldGrid.CellsPerSide, i / WorldGrid.CellsPerSide));
            return cells.ToArray();
        }

        /// <summary>Accès de la sauvegarde aux cellules visitées.</summary>
        public static ISaveable Saveable { get; } = new Adapter();

        static int IndexOf(Vector2Int cell) => cell.y * WorldGrid.CellsPerSide + cell.x;

        sealed class Adapter : ISaveable
        {
            public void SaveTo(SaveData data) => data.visited = CaptureSnapshot();

            public void LoadFrom(SaveData data, ISaveAssets assets)
            {
                Clear();
                foreach (Vector2Int cell in data.visited) Add(cell);
            }
        }
    }
}

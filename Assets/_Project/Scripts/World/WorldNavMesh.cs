using System.Collections.Generic;
using Unity.AI.Navigation;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.AI;

namespace Harmont.World
{
    /// <summary>Bord d'une cellule.</summary>
    public enum CellSide
    {
        South,
        West,
        North,
        East,
    }

    /// <summary>
    /// NavMesh d'une cellule, posé par Build World à côté de sa NavMeshSurface. Deux NavMesh qui se touchent ne
    /// communiquent pas : des liaisons franchissent le bord, une par tronçon de <see cref="SegmentLength"/> praticable des
    /// deux côtés, et couvrent ensemble tout le bord. Elles n'existent que tant que les deux cellules sont chargées, et
    /// la NavMesh part avec la scène : un PNJ ne peut donc planifier que dans les cellules chargées.
    /// </summary>
    [NoAutoStaticsCleanup] // réinitialisé à la main par ResetStatics
    [RequireComponent(typeof(NavMeshSurface))]
    public sealed class WorldNavMesh : MonoBehaviour
    {
        /// <summary>Longueur de bord couverte par une liaison, en mètres : le pas du terrain, droit entre deux sommets.</summary>
        public const float SegmentLength = 5f;

        /// <summary>Liaisons par bord.</summary>
        public const int SegmentsPerSide = (int)(WorldGrid.CellSize / SegmentLength);

        /// <summary>Distance du bord aux extrémités des liaisons, en mètres. NPCLocomotion franchit la liaison à son allure.</summary>
        public const float Inset = 0.02f;

        /// <summary>Hauteur d'un tronçon fermé (obstacle).</summary>
        public const float Closed = -1000f;

        static readonly Dictionary<Vector2Int, WorldNavMesh> s_cells = new();

        [SerializeField] Vector2Int cell;
        [Tooltip("Hauteur de la NavMesh au milieu de chaque tronçon : sud, ouest, nord puis est. Écrites par Build World.")]
        [SerializeField] float[] borderHeights = System.Array.Empty<float>();

        // Les liaisons appartiennent à la cellule au sud ou à l'ouest du bord.
        readonly List<NavMeshLinkInstance> _north = new(), _east = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_cells.Clear();

        /// <summary>Milieu d'un tronçon à la hauteur 0, en retrait du bord, en coordonnées du monde.</summary>
        public static Vector3 BorderPoint(Vector2Int cell, CellSide side, int segment)
        {
            float along = (segment + 0.5f) * SegmentLength;
            const float Far = WorldGrid.CellSize - Inset;
            return WorldGrid.OriginOf(cell) + side switch
            {
                CellSide.South => new Vector3(along, 0f, Inset),
                CellSide.West => new Vector3(Inset, 0f, along),
                CellSide.North => new Vector3(along, 0f, Far),
                _ => new Vector3(Far, 0f, along),
            };
        }

#if UNITY_EDITOR
        /// <summary>Écrit par Build World : hauteurs par bord dans l'ordre de <see cref="CellSide"/>, <see cref="Closed"/> si impraticable.</summary>
        public void SetBorders(Vector2Int ownCell, float[] heights)
        {
            cell = ownCell;
            borderHeights = heights;
        }
#endif

        void OnEnable()
        {
            if (borderHeights.Length != 4 * SegmentsPerSide)
            {
                Debug.LogError("[WorldNavMesh] Bords manquants (Tools/Harmont/Build World).", this);
                return;
            }
            s_cells[cell] = this;
            LinkNorth();
            LinkEast();
            if (s_cells.TryGetValue(cell + Vector2Int.down, out WorldNavMesh south)) south.LinkNorth();
            if (s_cells.TryGetValue(cell + Vector2Int.left, out WorldNavMesh west)) west.LinkEast();
        }

        void OnDisable()
        {
            if (!s_cells.TryGetValue(cell, out WorldNavMesh current) || current != this) return;
            s_cells.Remove(cell);
            Unlink(_north);
            Unlink(_east);
            if (s_cells.TryGetValue(cell + Vector2Int.down, out WorldNavMesh south)) Unlink(south._north);
            if (s_cells.TryGetValue(cell + Vector2Int.left, out WorldNavMesh west)) Unlink(west._east);
        }

        void LinkNorth() => Link(_north, cell + Vector2Int.up, CellSide.North, CellSide.South);

        void LinkEast() => Link(_east, cell + Vector2Int.right, CellSide.East, CellSide.West);

        void Link(List<NavMeshLinkInstance> links, Vector2Int neighbourCell, CellSide side, CellSide opposite)
        {
            Unlink(links);
            if (!s_cells.TryGetValue(neighbourCell, out WorldNavMesh neighbour)) return;
            int agentType = GetComponent<NavMeshSurface>().agentTypeID;
            for (int i = 0; i < SegmentsPerSide; i++)
            {
                if (!TryGetPoint(side, i, out Vector3 start) || !neighbour.TryGetPoint(opposite, i, out Vector3 end)) continue;
                NavMeshLinkInstance link = NavMesh.AddLink(new NavMeshLinkData
                {
                    startPosition = start,
                    endPosition = end,
                    width = SegmentLength,
                    costModifier = -1f, // coût de la zone, comme le sol
                    bidirectional = true,
                    area = 0,
                    agentTypeID = agentType,
                });
                if (NavMesh.IsLinkValid(link)) links.Add(link);
            }
        }

        bool TryGetPoint(CellSide side, int segment, out Vector3 point)
        {
            point = BorderPoint(cell, side, segment);
            point.y = borderHeights[(int)side * SegmentsPerSide + segment];
            return point.y > Closed;
        }

        static void Unlink(List<NavMeshLinkInstance> links)
        {
            foreach (NavMeshLinkInstance link in links) NavMesh.RemoveLink(link);
            links.Clear();
        }
    }
}

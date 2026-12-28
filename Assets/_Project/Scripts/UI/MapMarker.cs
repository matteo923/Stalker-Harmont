using System;
using System.Collections.Generic;
using Harmont.Save;
using Harmont.World;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Harmont.UI
{
    /// <summary>
    /// Repère de la carte du PDA. Un système en pose un par <see cref="Place"/>, sur la <see cref="MapLayer"/> de son choix,
    /// le déplace par <see cref="Position"/> et l'enlève par <see cref="Remove"/> ; la carte suit d'elle-même.
    /// Les repères des systèmes survivent aux changements de scène et ne sont pas sauvegardés : chacun enlève les siens
    /// (OnDisable) et les repose selon son propre état. Seul celui du joueur (<see cref="PlayerPosition"/>) est sauvegardé.
    /// </summary>
    [NoAutoStaticsCleanup] // vidé à la main par ResetOnLoad
    public sealed class MapMarker
    {
        static readonly List<MapMarker> s_all = new();
        static Vector3? s_playerPosition;

        MapMarker(MapLayer layer, Vector3 position)
        {
            Layer = layer;
            Position = position;
        }

        public MapLayer Layer { get; }
        /// <summary>Position dans le monde ; la hauteur est ignorée.</summary>
        public Vector3 Position { get; set; }

        /// <summary>Vrai si la carte le montre : couche affichée, position dans le monde et, si la couche l'exige, découverte.</summary>
        public bool IsVisible
        {
            get
            {
                Vector2Int cell = WorldGrid.CellAt(Position);
                return Layer.IsShown && WorldGrid.Contains(cell) && (!Layer.DiscoveredOnly || VisitedCells.Contains(cell));
            }
        }

        /// <summary>Repères posés par les systèmes, visibles ou non.</summary>
        public static IReadOnlyList<MapMarker> All => s_all;

        /// <summary>Repère placé par le joueur, sur aucune couche ; null s'il n'y en a pas. Hors du monde, il est refusé.</summary>
        public static Vector3? PlayerPosition
        {
            get => s_playerPosition;
            set
            {
                if (value is { } position && !WorldGrid.Contains(WorldGrid.CellAt(position))) return;
                s_playerPosition = value;
            }
        }

        public static MapMarker Place(MapLayer layer, Vector3 position)
        {
            if (layer == null) throw new ArgumentNullException(nameof(layer));
            var marker = new MapMarker(layer, position);
            s_all.Add(marker);
            return marker;
        }

        /// <summary>Sans effet s'il est déjà enlevé.</summary>
        public void Remove() => s_all.Remove(this);

        /// <summary>Enlève tous les repères, celui du joueur compris.</summary>
        public static void Clear()
        {
            s_all.Clear();
            s_playerPosition = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnLoad() => Clear();

        /// <summary>Accès de la sauvegarde au repère du joueur.</summary>
        public static ISaveable Saveable { get; } = new Adapter();

        sealed class Adapter : ISaveable
        {
            public void SaveTo(SaveData data)
            {
                data.hasMapMarker = s_playerPosition.HasValue;
                data.mapMarker = s_playerPosition.GetValueOrDefault();
            }

            public void LoadFrom(SaveData data, ISaveAssets assets)
            {
                s_playerPosition = null;
                if (data.hasMapMarker) PlayerPosition = data.mapMarker;
            }
        }
    }
}

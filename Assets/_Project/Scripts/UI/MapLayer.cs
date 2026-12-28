using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Harmont.UI
{
    /// <summary>
    /// Couche de la carte du PDA : un nom, une couleur et des <see cref="MapMarker"/> que le joueur affiche ou masque
    /// ensemble. Le choix du joueur vaut jusqu'à la fermeture du jeu ; il n'est pas sauvegardé.
    /// </summary>
    [CreateAssetMenu(menuName = "Harmont/UI/Map Layer", fileName = "MapLayer")]
    [NoAutoStaticsCleanup] // vidé à la main par ResetOnLoad
    public sealed class MapLayer : ScriptableObject
    {
        static readonly HashSet<MapLayer> s_hidden = new();

        [Tooltip("Nom affiché au joueur, en français.")]
        [SerializeField] string label;
        [SerializeField] Color color = Color.white;
        [Tooltip("Un repère n'apparaît qu'une fois sa cellule visitée.")]
        [SerializeField] bool discoveredOnly;

        public string Label => label;
        public Color Color => color;
        /// <summary>Vrai si un repère n'apparaît qu'une fois sa cellule visitée (sites).</summary>
        public bool DiscoveredOnly => discoveredOnly;

        /// <summary>Affichée au départ.</summary>
        public bool IsShown
        {
            get => !s_hidden.Contains(this);
            set
            {
                if (value) s_hidden.Remove(this);
                else s_hidden.Add(this);
            }
        }

        /// <summary>Affiche de nouveau toutes les couches.</summary>
        public static void ShowAll() => s_hidden.Clear();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnLoad() => ShowAll();
    }
}

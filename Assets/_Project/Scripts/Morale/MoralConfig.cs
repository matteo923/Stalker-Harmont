using UnityEngine;

namespace Harmont.Morale
{
    /// <summary>État de morale déduit de la valeur et des seuils de MoralConfig.</summary>
    public enum MoralState
    {
        High,
        Medium,
        Low
    }

    /// <summary>Réglages de morale : valeur de départ, seuils haut, bas et d'instabilité, bornes.</summary>
    [CreateAssetMenu(fileName = "MoralConfig", menuName = "Harmont/Morale/Moral Config")]
    public sealed class MoralConfig : ScriptableObject
    {
        [Tooltip("Borne basse de la morale.")]
        public float min = 0f;
        [Tooltip("Borne haute de la morale.")]
        public float max = 100f;
        [Tooltip("Morale au début de la partie.")]
        public float start = 60f;
        [Tooltip("Au-dessus ou à ce seuil : morale haute.")]
        public float highThreshold = 70f;
        [Tooltip("En dessous de ce seuil : morale basse.")]
        public float lowThreshold = 35f;
        [Tooltip("En dessous de ce seuil : morale instable.")]
        public float instabilityThreshold = 45f;
        [Tooltip("Morale perdue en tuant un Neutre ou un Amical qui n'a pas attaqué le premier.")]
        [Min(0f)] public float innocentKillLoss = 20f;
        [Tooltip("Raison de ce malus, notée dans l'historique de la morale.")]
        public string innocentKillReason = "Killed innocent";

        void OnValidate()
        {
            max = Mathf.Max(min, max);
            start = Mathf.Clamp(start, min, max);
            highThreshold = Mathf.Clamp(highThreshold, min, max);
            lowThreshold = Mathf.Clamp(lowThreshold, min, highThreshold);
            instabilityThreshold = Mathf.Clamp(instabilityThreshold, min, max);
        }

#if UNITY_EDITOR
        const string AssetFolder = "Assets/_Project/ScriptableObjects/Morale";
        const string AssetPath = AssetFolder + "/MoralConfig.asset";

        /// <summary>Crée ScriptableObjects/Morale/MoralConfig.asset s'il est absent (réexécutable).</summary>
        [UnityEditor.MenuItem("Tools/Harmont/Create Moral Config")]
        public static MoralConfig CreateAsset()
        {
            var existing = UnityEditor.AssetDatabase.LoadAssetAtPath<MoralConfig>(AssetPath);
            if (existing != null)
                return existing;

            if (!UnityEditor.AssetDatabase.IsValidFolder(AssetFolder))
                UnityEditor.AssetDatabase.CreateFolder("Assets/_Project/ScriptableObjects", "Morale");

            var config = CreateInstance<MoralConfig>();
            UnityEditor.AssetDatabase.CreateAsset(config, AssetPath);
            UnityEditor.AssetDatabase.SaveAssets();
            return config;
        }
#endif
    }
}

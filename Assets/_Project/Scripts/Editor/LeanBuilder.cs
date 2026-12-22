using Harmont.Combat;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Ajoute <see cref="BodyLean"/> et sa capsule de tir à un personnage, à l'origine. Appelé par Build Player et Build NPC
    /// Stalker ; crée LeanConfig s'il manque.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class LeanBuilder
    {
        const string ConfigPath = "Assets/_Project/ScriptableObjects/Combat/LeanConfig.asset";
        static readonly string[] ObstacleLayers = { "Default", "Environment", "Interactable" };
        const float HitboxRadius = 0.2f;

        /// <param name="top">Hauteur (m) du haut de la capsule, debout : sommet du crâne, ou épaules si la tête a son collider.</param>
        public static BodyLean Add(GameObject root, float top)
        {
            var config = AssetDatabase.LoadAssetAtPath<LeanConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<LeanConfig>();
                config.obstacles = LayerMask.GetMask(ObstacleLayers);
                AssetDatabase.CreateAsset(config, ConfigPath);
            }

            var go = new GameObject("LeanHitbox") { layer = root.layer };
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = Vector3.up * config.pivotHeight;
            var hitbox = go.AddComponent<CapsuleCollider>();
            hitbox.height = top - config.pivotHeight;
            hitbox.center = Vector3.up * (hitbox.height * 0.5f);
            hitbox.radius = HitboxRadius;
            hitbox.enabled = false; // active seulement penché

            var lean = root.AddComponent<BodyLean>();
            var so = new SerializedObject(lean);
            so.FindProperty("config").objectReferenceValue = config;
            so.FindProperty("hitbox").objectReferenceValue = hitbox;
            so.ApplyModifiedPropertiesWithoutUndo();
            return lean;
        }
    }
}

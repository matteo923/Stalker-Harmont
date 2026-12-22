using Harmont.AI;
using Harmont.Core;
using Harmont.Items;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Prefabs/NPC_Stalker_Friendly.prefab, variante de NPC_Stalker : Amical et affaibli, sans
    /// HostileStalkerAI ni NPCPerception, FriendlyStalkerAI qui demande de l'aide, butin d'un civil ; crée les réglages
    /// ScriptableObjects/AI/FriendlyStalkerConfig et NPCHealthConfig_Wounded s'ils sont absents.
    /// Réexécutable : écrase le prefab, garde les réglages.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class FriendlyStalkerBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Friendly Stalker";
        public const string PrefabPath = "Assets/_Project/Prefabs/NPC_Stalker_Friendly.prefab";
        const string ConfigFolder = "Assets/_Project/ScriptableObjects/AI";
        const string ConfigPath = ConfigFolder + "/FriendlyStalkerConfig.asset";
        const string HealthConfigPath = ConfigFolder + "/NPCHealthConfig_Wounded.asset";
        const string ItemsFolder = "Assets/_Project/ScriptableObjects/Items";
        const string LootTablePath = ItemsFolder + "/Loot/LootTable_Civil.asset";
        const string CorpseName = "Stalker"; // « Fouiller Stalker »
        const float WoundedHealth = 40f;

        [MenuItem(MenuPath)]
        public static void Run()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(NPCStalkerBuilder.PrefabPath);
            var table = AssetDatabase.LoadAssetAtPath<LootTable>(LootTablePath);
            ItemData conserve = LoadItem("Item_Conserve"), medkit = LoadItem("Item_Medkit"), bandage = LoadItem("Item_Bandage");
            if (source == null || table == null || conserve == null || medkit == null || bandage == null)
            {
                Debug.LogError($"[Harmont] Build Friendly Stalker : {NPCStalkerBuilder.PrefabPath} (Build NPC Stalker), "
                    + $"{LootTablePath} (Build Loot Tables) ou Item_Conserve, Item_Medkit, Item_Bandage (Build Items) manquant.");
                return;
            }

            var config = AssetDatabase.LoadAssetAtPath<FriendlyStalkerConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<FriendlyStalkerConfig>();
                config.acceptedItems = new[] { conserve, medkit }; // la moins précieuse d'abord
                config.gift = new LootEntry(bandage, 1);
                AssetDatabase.CreateAsset(config, ConfigPath);
            }
            var healthConfig = AssetDatabase.LoadAssetAtPath<NPCHealthConfig>(HealthConfigPath);
            if (healthConfig == null)
            {
                healthConfig = ScriptableObject.CreateInstance<NPCHealthConfig>();
                healthConfig.maxHealth = WoundedHealth;
                AssetDatabase.CreateAsset(healthConfig, HealthConfigPath);
            }

            var root = (GameObject)PrefabUtility.InstantiatePrefab(source);
            try
            {
                root.name = "NPC_Stalker_Friendly";
                Object.DestroyImmediate(root.GetComponent<HostileStalkerAI>()); // avant NPCPerception, qu'elle exige
                Object.DestroyImmediate(root.GetComponent<NPCPerception>());

                var health = root.GetComponent<NPCHealth>();
                health.Config = healthConfig;
                health.Faction = Faction.Friendly;
                Set(root.GetComponent<LootContainer>(), "displayName", p => p.stringValue = CorpseName);
                Set(root.GetComponent<LootableCorpse>(), "table", p => p.objectReferenceValue = table);
                Set(root.AddComponent<FriendlyStalkerAI>(), "config", p => p.objectReferenceValue = config);

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool success);
                if (success) Debug.Log($"[Harmont] Build Friendly Stalker : {PrefabPath} généré.");
                else Debug.LogError($"[Harmont] Build Friendly Stalker : échec de l'enregistrement de {PrefabPath}.");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
            AssetDatabase.SaveAssets();
        }

        static ItemData LoadItem(string asset) => AssetDatabase.LoadAssetAtPath<ItemData>($"{ItemsFolder}/{asset}.asset");

        static void Set(Object target, string property, System.Action<SerializedProperty> write)
        {
            var so = new SerializedObject(target);
            write(so.FindProperty(property));
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}

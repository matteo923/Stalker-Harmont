using Harmont.AI;
using Harmont.Core;
using Harmont.Items;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Construit deux variantes de NPC_Stalker, au butin d'un civil et dirigées par FriendlyStalkerAI :
    /// Prefabs/NPC_Stalker_Friendly.prefab, Amical et affaibli, sans HostileStalkerAI ni NPCPerception, qui demande de
    /// l'aide ; Prefabs/NPC_Stalker_Desperate.prefab, Neutre, qui braque le joueur, HostileStalkerAI inactive jusqu'au
    /// refus. Crée les réglages ScriptableObjects/AI/FriendlyStalkerConfig, DesperateStalkerConfig et
    /// NPCHealthConfig_Wounded s'ils sont absents. Réexécutable : écrase les prefabs, garde les réglages.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class FriendlyStalkerBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Friendly Stalker";
        public const string PrefabPath = "Assets/_Project/Prefabs/NPC_Stalker_Friendly.prefab";
        public const string DesperatePrefabPath = "Assets/_Project/Prefabs/NPC_Stalker_Desperate.prefab";
        const string ConfigFolder = "Assets/_Project/ScriptableObjects/AI";
        const string ConfigPath = ConfigFolder + "/FriendlyStalkerConfig.asset";
        const string DesperateConfigPath = ConfigFolder + "/DesperateStalkerConfig.asset";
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
            var desperateConfig = AssetDatabase.LoadAssetAtPath<FriendlyStalkerConfig>(DesperateConfigPath);
            if (desperateConfig == null)
            {
                desperateConfig = ScriptableObject.CreateInstance<FriendlyStalkerConfig>();
                desperateConfig.desperate = true;
                desperateConfig.acceptedItems = new[] { conserve };
                desperateConfig.moralGain = 5f;
                desperateConfig.moralReason = "Fed desperate stalker";
                desperateConfig.woundMoralReason = "Wounded desperate stalker";
                desperateConfig.requestText = "« Bouge pas ! J'ai rien mangé depuis des jours… Une conserve, ou je tire ! »";
                desperateConfig.giveFormat = "« Une conserve, ou je tire ! » Donner : {0}";
                desperateConfig.thanksFormat = "« … Désolé. J'avais plus le choix. Merci. »";
                AssetDatabase.CreateAsset(desperateConfig, DesperateConfigPath);
            }
            var healthConfig = AssetDatabase.LoadAssetAtPath<NPCHealthConfig>(HealthConfigPath);
            if (healthConfig == null)
            {
                healthConfig = ScriptableObject.CreateInstance<NPCHealthConfig>();
                healthConfig.maxHealth = WoundedHealth;
                AssetDatabase.CreateAsset(healthConfig, HealthConfigPath);
            }

            NPCBarkSet barks = BarksBuilder.LoadOrCreateStalker();

            Build(source, PrefabPath, table, config, barks, root =>
            {
                Object.DestroyImmediate(root.GetComponent<HostileStalkerAI>()); // avant NPCPerception, qu'elle exige
                Object.DestroyImmediate(root.GetComponent<NPCPerception>());

                var health = root.GetComponent<NPCHealth>();
                health.Config = healthConfig;
                health.Faction = Faction.Friendly;
            });
            Build(source, DesperatePrefabPath, table, desperateConfig, barks, root =>
            {
                var hostile = root.GetComponent<HostileStalkerAI>();
                hostile.enabled = false; // FriendlyStalkerAI l'active au refus
                Object voice = new SerializedObject(hostile).FindProperty("voice").objectReferenceValue;
                Set(root.GetComponent<FriendlyStalkerAI>(), "voice", p => p.objectReferenceValue = voice);
                root.GetComponent<NPCHealth>().Faction = Faction.Neutral;
            });
            AssetDatabase.SaveAssets();
        }

        /// <summary>Enregistre une variante de <paramref name="source"/> ; <paramref name="customize"/> règle ce qui lui est propre.</summary>
        static void Build(GameObject source, string path, LootTable table, FriendlyStalkerConfig config,
            NPCBarkSet barks, System.Action<GameObject> customize)
        {
            var root = (GameObject)PrefabUtility.InstantiatePrefab(source);
            try
            {
                root.name = System.IO.Path.GetFileNameWithoutExtension(path);
                Set(root.GetComponent<LootContainer>(), "displayName", p => p.stringValue = CorpseName);
                Set(root.GetComponent<LootableCorpse>(), "table", p => p.objectReferenceValue = table);
                Set(root.GetComponent<NPCBarks>(), "set", p => p.objectReferenceValue = barks);
                Set(root.AddComponent<FriendlyStalkerAI>(), "config", p => p.objectReferenceValue = config);
                customize(root);

                PrefabUtility.SaveAsPrefabAsset(root, path, out bool success);
                if (success) Debug.Log($"[Harmont] Build Friendly Stalker : {path} généré.");
                else Debug.LogError($"[Harmont] Build Friendly Stalker : échec de l'enregistrement de {path}.");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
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

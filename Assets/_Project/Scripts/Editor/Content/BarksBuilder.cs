using Harmont.AI;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Tools/Harmont/Build Barks (appelé aussi par Build NPC Stalker et Build Friendly Stalker) : crée les répliques
    /// NPCBarks_Vautour et NPCBarks_Stalker dans ScriptableObjects/AI si elles sont absentes. Les retouches sont gardées.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class BarksBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Barks";
        const string Folder = "Assets/_Project/ScriptableObjects/AI";
        public const string VulturePath = Folder + "/NPCBarks_Vautour.asset";
        public const string StalkerPath = Folder + "/NPCBarks_Stalker.asset";

        [MenuItem(MenuPath)]
        public static void Run()
        {
            LoadOrCreateVulture();
            LoadOrCreateStalker();
            AssetDatabase.SaveAssets();
            Debug.Log("[Harmont] Build Barks : répliques prêtes.");
        }

        /// <summary>Pillard : il ne supplie jamais.</summary>
        public static NPCBarkSet LoadOrCreateVulture() => LoadOrCreate(VulturePath, set =>
        {
            set.speakerName = "Vautour";
            set.alert = new[]
            {
                "C'était quoi, ça ?", "Y a quelqu'un. J'en suis sûr.", "Restez sur vos gardes, je vais voir.", "J'ai entendu bouger par là.",
            };
            set.combat = new[]
            {
                "Contact ! Il est là !", "Descendez-le !", "Ton sac est à moi !", "T'aurais dû rester chez toi !",
            };
            set.flee = new[]
            {
                "Je suis touché ! Je me tire !", "C'est bon, garde tout !", "Je vais pas crever ici !",
            };
        });

        /// <summary>Stalker ordinaire : amical blessé, ou désespéré.</summary>
        public static NPCBarkSet LoadOrCreateStalker() => LoadOrCreate(StalkerPath, set =>
        {
            set.speakerName = "Stalker";
            set.alert = new[]
            {
                "Qui est là ?", "Montre-toi !", "Je t'ai entendu…",
            };
            set.combat = new[]
            {
                "Tu l'auras voulu !", "Je t'avais prévenu !", "C'est toi ou moi !",
            };
            set.flee = new[]
            {
                "Non ! Laisse-moi !", "T'es malade ! À l'aide !", "Me suis pas !",
            };
            set.plea = new[]
            {
                "Tire pas ! Pitié !", "Baisse ton arme, je t'en supplie…", "J'ai rien fait ! J'ai rien !", "Attends… On peut parler, non ?",
            };
        });

        static NPCBarkSet LoadOrCreate(string path, System.Action<NPCBarkSet> init)
        {
            var set = AssetDatabase.LoadAssetAtPath<NPCBarkSet>(path);
            if (set != null) return set;
            set = ScriptableObject.CreateInstance<NPCBarkSet>();
            init(set);
            AssetDatabase.CreateAsset(set, path);
            Debug.Log($"[Harmont] Build Barks : {path} créé.");
            return set;
        }
    }
}

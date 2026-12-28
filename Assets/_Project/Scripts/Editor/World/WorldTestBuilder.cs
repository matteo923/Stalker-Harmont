using System.Collections.Generic;
using System.Linq;
using Harmont.AI;
using Harmont.Diagnostics;
using Harmont.Items;
using Harmont.Player;
using Harmont.World;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Scenes/Test_World.unity, banc d'essai du monde ouvert : copie de Harmont_Street (joueur au départ de la rue,
    /// CellStreamer et réglages de vue du jeu), qui charge les 64 cellules à mesure ; s'y ajoutent l'horloge du monde, un
    /// PNJ qui va de la rue à la décharge et retour, et <see cref="WorldCrossing"/> pour mesurer les traversées. La porte de
    /// la rue s'y ouvre sans contrat.
    /// Réexécutable : écrase la scène. À relancer après Build Harmont Street ou Build World Attach.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class WorldTestBuilder
    {
        const string MenuPath = "Tools/Harmont/Build World Test";
        const string LogPrefix = "[Harmont] Build World Test : ";
        public const string SceneName = "Test_World";
        public const string ScenePath = "Assets/_Project/Scenes/" + SceneName + ".unity";
        const string NpcPrefabPath = "Assets/_Project/Prefabs/NPC_Stalker.prefab";
        const string TravelerName = "Traveler";

        const float RoadZ = 875f;
        /// <summary>Fin de la course, 3 m après l'arrivée de la décharge.</summary>
        const float EastX = 1763f;
        // À côté de l'axe du joueur, entre la sortie de la rue et le mur de la décharge.
        static readonly Vector3 TravelerWest = new(175f, 0f, RoadZ + 4f), TravelerEast = new(1740f, 0f, RoadZ + 4f);

        [MenuItem(MenuPath)]
        public static void Run()
        {
            var clock = AssetDatabase.LoadAssetAtPath<WorldClockConfig>(WorldViewBuilder.ClockConfigPath);
            var npc = AssetDatabase.LoadAssetAtPath<GameObject>(NpcPrefabPath);
            if (clock == null || npc == null)
            {
                Debug.LogError(LogPrefix + $"{WorldViewBuilder.ClockConfigPath} (Build World View) ou {NpcPrefabPath} (Build NPC Stalker) introuvable.");
                return;
            }
            string missing = WorldTerrainBuilder.CellScenePaths().Append(HarmontStreetBuilder.ScenePath)
                .FirstOrDefault(path => AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null);
            if (missing != null)
            {
                Debug.LogError(LogPrefix + $"{missing} introuvable (Build World ou Build Harmont Street).");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Scene scene = EditorSceneManager.OpenScene(HarmontStreetBuilder.ScenePath, OpenSceneMode.Single);
            // Enregistrée ailleurs, la scène ouverte devient Test_World : Harmont_Street n'est pas touchée.
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                Debug.LogError(LogPrefix + $"échec de l'enregistrement de {ScenePath}.");
                return;
            }

            var streamer = Object.FindAnyObjectByType<CellStreamer>();
            var player = Object.FindAnyObjectByType<PlayerHealth>();
            GameObject gateObject = GameObject.Find(HarmontStreetBuilder.GateName);
            if (streamer == null || player == null || gateObject == null)
            {
                Debug.LogError(LogPrefix + $"{HarmontStreetBuilder.ScenePath} incomplète (Tools/Harmont/Build Harmont Street).");
                return;
            }
            var gate = gateObject.GetComponent<Door>();
            Set(gate, so => so.FindProperty("requiredQuest").objectReferenceValue = null);
            Set(streamer.gameObject.AddComponent<WorldClock>(), so => so.FindProperty("config").objectReferenceValue = clock);
            Set(streamer.gameObject.AddComponent<WorldCrossing>(), so =>
            {
                so.FindProperty("westX").floatValue = player.transform.position.x;
                so.FindProperty("eastX").floatValue = EastX;
                so.FindProperty("roadZ").floatValue = RoadZ;
                so.FindProperty("gate").objectReferenceValue = gate;
            });
            BuildTraveler(npc, scene);

            if (!EditorSceneManager.SaveScene(scene))
            {
                Debug.LogError(LogPrefix + $"échec de l'enregistrement de {ScenePath}.");
                return;
            }
            AddToBuildSettings();
            AssetDatabase.SaveAssets();
            Debug.Log(LogPrefix + $"{ScenePath} généré.");
        }

        /// <summary>Stalker du jeu, IA de combat coupée : il ne fait que voyager. Sans sol au départ, son agent attend sa cellule.</summary>
        static void BuildTraveler(GameObject prefab, Scene scene)
        {
            var npc = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            npc.name = TravelerName;
            npc.transform.SetPositionAndRotation(TravelerWest, Quaternion.LookRotation(TravelerEast - TravelerWest));
            npc.GetComponent<HostileStalkerAI>().enabled = false;
            npc.GetComponent<NPCLocomotion>().enabled = false;
            npc.GetComponent<NavMeshAgent>().enabled = false;
            Set(npc.AddComponent<WorldTraveler>(), so =>
            {
                so.FindProperty("from").vector3Value = TravelerWest;
                so.FindProperty("to").vector3Value = TravelerEast;
            });
        }

        static void Set(Component component, System.Action<SerializedObject> write)
        {
            var so = new SerializedObject(component);
            write(so);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void AddToBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (scenes.Exists(s => s.path == ScenePath)) return;
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}

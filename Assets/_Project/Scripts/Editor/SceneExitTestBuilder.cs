using System.Collections.Generic;
using Harmont.AI;
using Harmont.Core;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Harmont.Editor
{
    /// <summary>
    /// Construit deux scènes de test reliées par des <see cref="SceneExit"/> : SceneExit_A (zone de sortie au nord)
    /// et SceneExit_B (porte au nord), chacune avec sol, Player, GameState + HUD, BoltPool.
    /// SceneExit_A porte aussi de quoi vérifier la mémoire du monde (WorldState) : objet au sol, caisse, porte et PNJ inerte.
    /// Chaque sortie vise le SpawnPoint placé devant l'autre. Ajoute les deux scènes à la liste des scènes du build
    /// (chargement par SceneManager). Réexécutable : écrase les scènes.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class SceneExitTestBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Scene Exit Test";
        const string SceneFolder = "Assets/_Project/Scenes";
        public const string SceneAPath = SceneFolder + "/SceneExit_A.unity";
        public const string SceneBPath = SceneFolder + "/SceneExit_B.unity";
        public const string SpawnAId = "A_North";
        public const string SpawnBId = "B_North";
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string EnvironmentLayer = "Environment";
        const string InteractableLayer = "Interactable";
        const int IgnoreRaycastLayer = 2;

        const float FloorSize = 20f;
        static readonly Vector3 PlayerSpawn = Vector3.zero;
        static readonly Vector3 ExitPosition = new(0f, 0f, 8f);
        static readonly Vector3 ZoneSize = new(3f, 2.5f, 2f);
        static readonly Vector3 DoorSize = new(1.2f, 2.2f, 0.2f);
        // Arrivée hors du collider, dos à la sortie (sud).
        static readonly Vector3 ArrivalOffset = new(0f, 0f, -2.5f);
        const float MarkHeight = 0.02f;
        const string DoorPrompt = "Ouvrir la porte";

        const string StalkerPrefabPath = "Assets/_Project/Prefabs/NPC_Stalker.prefab";
        const string NavMeshFolder = SceneFolder + "/SceneExit_A";
        const string NavMeshPath = NavMeshFolder + "/NavMesh-SceneExit_A.asset";
        static readonly (string asset, int amount, Vector3 position)[] WorldItems =
        {
            ("Item_Bandage", 1, new Vector3(-4f, 0f, 0f)),
            ("Item_Bandage", 1, new Vector3(-4f, 0f, 1.5f)), // laissé sur place
        };
        static readonly Vector3 CratePosition = new(-4f, 0f, -4f);
        static readonly (string asset, int amount)[] CrateContents = { ("Item_Medkit", 1), ("Item_Bandage", 2) };
        static readonly Vector3 DoorHinge = new(4f, 0f, -4f);
        static readonly Vector3 StalkerPosition = new(5f, 0f, 2f);

        const string MaterialFolder = "Assets/_Project/Art/Materials";
        const string ExitMaterialPath = MaterialFolder + "/Exit.mat";
        static readonly Color ExitColor = new(0.1f, 0.7f, 0.25f);

        [MenuItem(MenuPath)]
        public static void Run()
        {
            int environmentLayer = LayerMask.NameToLayer(EnvironmentLayer);
            if (environmentLayer < 0)
            {
                Debug.LogError("[Harmont] Build Scene Exit Test : layer Environment manquant (Tools/Harmont/Setup Project).");
                return;
            }

            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (playerPrefab == null)
            {
                Debug.LogError($"[Harmont] Build Scene Exit Test : {PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            TestRoomBuilder.EnsureFolder(SceneFolder);

            if (!BuildScene(SceneAPath, playerPrefab, environmentLayer, SceneExitMode.Zone, SpawnAId, SceneBPath, SpawnBId)) return;
            if (!BuildScene(SceneBPath, playerPrefab, environmentLayer, SceneExitMode.Door, SpawnBId, SceneAPath, SpawnAId)) return;
            AddToBuildScenes(SceneAPath, SceneBPath);

            AssetDatabase.SaveAssets();
            Debug.Log($"[Harmont] Build Scene Exit Test : {SceneAPath} et {SceneBPath} générés.");
        }

        static bool BuildScene(string path, GameObject playerPrefab, int environmentLayer, SceneExitMode mode,
            string spawnId, string targetScene, string targetSpawnId)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            TestRoomBuilder.SetupLighting();

            var environment = new GameObject("Environment") { layer = environmentLayer };
            TestRoomBuilder.CreateBlock("Floor", environment.transform, environmentLayer,
                new Vector3(0f, -0.1f, 0f), new Vector3(FloorSize, 0.2f, FloorSize));

            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab, scene);
            player.transform.position = PlayerSpawn;

            TestRoomBuilder.BuildPersistentRoot(player);
            TestRoomBuilder.BuildBoltPool();
            BuildExit(mode, spawnId, targetScene, targetSpawnId);
            if (path == SceneAPath && !BuildMemoryObjects(scene, environment, environmentLayer)) return false;

            TestRoomBuilder.AssignUniqueIds(scene);
            if (EditorSceneManager.SaveScene(scene, path)) return true;
            Debug.LogError($"[Harmont] Build Scene Exit Test : échec de l'enregistrement de {path}.");
            return false;
        }

        /// <summary>Objets dont la scène doit se souvenir ; le PNJ, IA coupée, ne bouge ni ne tire.</summary>
        static bool BuildMemoryObjects(Scene scene, GameObject environment, int environmentLayer)
        {
            var stalkerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StalkerPrefabPath);
            if (stalkerPrefab == null)
            {
                Debug.LogError($"[Harmont] Build Scene Exit Test : {StalkerPrefabPath} introuvable (Tools/Harmont/Build NPC Stalker).");
                return false;
            }
            TestRoomBuilder.EnsureFolder(NavMeshFolder);
            StalkerTestBuilder.BakeNavMesh(environment, environmentLayer, NavMeshPath);

            TestRoomBuilder.BuildWorldItems("WorldItems", WorldItems);
            TestRoomBuilder.BuildLootCrate("LootCrate", CratePosition, 0f, CrateContents);
            TestRoomBuilder.BuildDoor(DoorHinge);
            var stalker = (GameObject)PrefabUtility.InstantiatePrefab(stalkerPrefab, scene);
            stalker.name = "Stalker";
            stalker.transform.position = StalkerPosition;
            stalker.GetComponent<HostileStalkerAI>().enabled = false;
            return true;
        }

        /// <summary>Zone : trigger (Ignore Raycast) marqué d'une dalle verte. Porte : panneau vert solide (Interactable).</summary>
        static void BuildExit(SceneExitMode mode, string spawnId, string targetScene, string targetSpawnId)
        {
            Material material = TestRoomBuilder.LoadOrCreateMaterial(ExitMaterialPath, ExitColor, emissive: true);
            GameObject go;
            if (mode == SceneExitMode.Zone)
            {
                go = new GameObject("SceneExit_Zone") { layer = IgnoreRaycastLayer };
                var box = go.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = ZoneSize;
                box.center = Vector3.up * (ZoneSize.y * 0.5f);

                var mark = GameObject.CreatePrimitive(PrimitiveType.Cube);
                mark.name = "Mark";
                mark.layer = IgnoreRaycastLayer;
                Object.DestroyImmediate(mark.GetComponent<BoxCollider>());
                mark.transform.SetParent(go.transform, false);
                mark.transform.localPosition = Vector3.up * (MarkHeight * 0.5f);
                mark.transform.localScale = new Vector3(ZoneSize.x, MarkHeight, ZoneSize.z);
                mark.GetComponent<MeshRenderer>().sharedMaterial = material;
            }
            else
            {
                go = new GameObject("SceneExit_Door");
                int layer = LayerMask.NameToLayer(InteractableLayer);
                if (layer >= 0) go.layer = layer;
                var box = go.AddComponent<BoxCollider>();
                box.size = DoorSize;
                box.center = Vector3.up * (DoorSize.y * 0.5f);

                var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
                panel.name = "Panel";
                Object.DestroyImmediate(panel.GetComponent<BoxCollider>());
                panel.transform.SetParent(go.transform, false);
                panel.transform.localPosition = Vector3.up * (DoorSize.y * 0.5f);
                panel.transform.localScale = DoorSize;
                panel.GetComponent<MeshRenderer>().sharedMaterial = material;
            }
            go.transform.position = ExitPosition;

            var arrival = new GameObject("Arrival");
            arrival.transform.SetParent(go.transform, false);
            arrival.transform.localPosition = ArrivalOffset;
            arrival.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var spawn = new SerializedObject(arrival.AddComponent<SpawnPoint>());
            spawn.FindProperty("id").stringValue = spawnId;
            spawn.ApplyModifiedPropertiesWithoutUndo();

            var exit = go.AddComponent<SceneExit>();
            var so = new SerializedObject(exit);
            so.FindProperty("targetScene").stringValue = targetScene;
            so.FindProperty("targetSpawnId").stringValue = targetSpawnId;
            so.FindProperty("mode").enumValueIndex = (int)mode;
            if (mode == SceneExitMode.Door) so.FindProperty("prompt").stringValue = DoorPrompt;
            so.FindProperty("spawnPoint").objectReferenceValue = arrival.transform;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Ajoute les scènes absentes à la liste des scènes du build (sans toucher aux autres).</summary>
        static void AddToBuildScenes(params string[] paths)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            bool changed = false;
            foreach (string path in paths)
            {
                if (scenes.Exists(s => s.path == path)) continue;
                scenes.Add(new EditorBuildSettingsScene(path, true));
                changed = true;
            }
            if (changed) EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}

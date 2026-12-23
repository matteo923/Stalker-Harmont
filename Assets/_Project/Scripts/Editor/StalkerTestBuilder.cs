using Harmont.AI;
using Harmont.Core;
using Harmont.Items;
using Unity.AI.Navigation;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Scenes/Test_Stalkers.unity, arène de combat contre les Stalkers hostiles : cour fermée de 40 × 40 m
    /// (murs de 3 m), NavMeshSurface cuite, murets à hauteur d'homme portant chacun un CoverPoint par face, 2 lampadaires,
    /// 2 NPC_Stalker hostiles en ronde (une boucle à l'ouest, une à l'est) réunis en Squad, joueur caché derrière un mur
    /// au sud, avec munitions, soins et conserve (StartingLoadout), un NPC_Stalker_Friendly blessé près de lui, un
    /// NPC_Stalker_Desperate dans l'angle sud-ouest, GameState + HUD, BoltPool, MoralManager.
    /// Construit aussi Scenes/Test_Combat.unity (Build Combat Test), scène de combat dans la même cour : les 2 Vautours
    /// en ronde, le Stalker blessé, et à la place du Désespéré un Visiteur en guet (morale moyenne au départ) et son
    /// VisitorDirector, qui l'envoie observer les coups de feu.
    /// Réexécutable : écrase la scène et la NavMesh.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class StalkerTestBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Stalker Test";
        const string SceneFolder = "Assets/_Project/Scenes";
        const string SceneName = "Test_Stalkers";
        public const string ScenePath = SceneFolder + "/" + SceneName + ".unity";
        const string CombatMenuPath = "Tools/Harmont/Build Combat Test";
        const string CombatSceneName = "Test_Combat";
        public const string CombatScenePath = SceneFolder + "/" + CombatSceneName + ".unity";
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string ItemsFolder = "Assets/_Project/ScriptableObjects/Items";
        const string EnvironmentLayer = "Environment";

        const float YardSize = 40f; // intérieur
        const float WallHeight = 3f;
        const float WallThickness = 0.2f;

        static readonly Vector3 PlayerSpawn = new(0f, 0f, -17f);
        // Mur de départ : le joueur n'est vu d'aucune ronde tant qu'il reste derrière.
        static readonly Vector3 StartWallPosition = new(0f, 0f, -14f);
        const float StartWallWidth = 6f;
        // À l'abri du même mur, tourné vers le joueur.
        static readonly Vector3 WoundedPosition = new(2f, 0f, -15.5f);

        // Angle sud-ouest, tourné vers la cour : il ne braque que qui s'approche.
        static readonly Vector3 DesperatePosition = new(-15f, 0f, -15f);

        // Scène de combat : au fond de la cour, face au joueur ; en guet, il choisit lui-même son point d'observation.
        static readonly Vector3 VisitorPosition = new(0f, 0f, 17f);

        // Murets : plus hauts qu'un PNJ debout, assez étroits pour qu'un pas de côté (CoverPoint) le découvre.
        const float CoverWidth = 2.2f;
        const float CoverHeight = 2.2f;
        const float CoverThickness = 0.5f;
        /// <summary>Distance (m) entre la face du muret et le point d'abri : au-delà du retrait de la NavMesh.</summary>
        const float CoverGap = 0.7f;
        static readonly (Vector2 position, float yaw)[] Covers =
        {
            (new Vector2(-7f, -7f), 0f), (new Vector2(7f, -7f), 0f),
            (new Vector2(0f, -4f), 0f),
            (new Vector2(-9f, 3f), 0f), (new Vector2(9f, 3f), 0f),
            (new Vector2(0f, 5f), 90f),
            (new Vector2(-6f, 11f), 0f), (new Vector2(6f, 11f), 0f),
        };

        static readonly (Vector3 position, float yaw)[] Lamps =
        {
            (new Vector3(-18f, 0f, 6f), 90f),
            (new Vector3(18f, 0f, 6f), -90f),
        };

        const float PatrolPause = 2f;
        static readonly Vector2[][] Patrols =
        {
            new Vector2[] { new(-3f, 14f), new(-13f, 14f), new(-13f, 0f), new(-3f, 0f) },
            new Vector2[] { new(13f, 0f), new(3f, 0f), new(3f, 14f), new(13f, 14f) },
        };

        static readonly (string asset, int amount)[] Loadout =
        {
            ("Item_RifleAmmo", 90),
            ("Item_PistolAmmo", 40),
            ("Item_Medkit", 1),
            ("Item_Bandage", 2),
            ("Item_Conserve", 1),
        };

        [MenuItem(MenuPath)]
        public static void Run() => Build(SceneName, false);

        [MenuItem(CombatMenuPath)]
        public static void RunCombat() => Build(CombatSceneName, true);

        /// <summary>Écrit la scène ; <paramref name="combat"/> : Visiteur et VisitorDirector au lieu du Désespéré.</summary>
        static void Build(string sceneName, bool combat)
        {
            string scenePath = $"{SceneFolder}/{sceneName}.unity";
            string navMeshFolder = $"{SceneFolder}/{sceneName}";
            string log = combat ? "[Harmont] Build Combat Test" : "[Harmont] Build Stalker Test";
            int environmentLayer = LayerMask.NameToLayer(EnvironmentLayer);
            if (environmentLayer < 0)
            {
                Debug.LogError($"{log} : layer Environment manquant (Tools/Harmont/Setup Project).");
                return;
            }
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (playerPrefab == null)
            {
                Debug.LogError($"{log} : {PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
                return;
            }
            foreach (var (asset, _) in Loadout)
            {
                if (LoadItem(asset) != null) continue;
                Debug.LogError($"{log} : {asset} introuvable (Tools/Harmont/Build Items).");
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<GameObject>(StreetLampBuilder.PrefabPath) == null) StreetLampBuilder.Run();
            var lampPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StreetLampBuilder.PrefabPath);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(NPCStalkerBuilder.PrefabPath) == null) NPCStalkerBuilder.Run();
            var stalkerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(NPCStalkerBuilder.PrefabPath);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(FriendlyStalkerBuilder.PrefabPath) == null) FriendlyStalkerBuilder.Run();
            var woundedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FriendlyStalkerBuilder.PrefabPath);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(FriendlyStalkerBuilder.DesperatePrefabPath) == null) FriendlyStalkerBuilder.Run();
            var desperatePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FriendlyStalkerBuilder.DesperatePrefabPath);
            if (combat && AssetDatabase.LoadAssetAtPath<GameObject>(VisitorEntityBuilder.PrefabPath) == null) VisitorEntityBuilder.Run();
            var visitorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(VisitorEntityBuilder.PrefabPath);
            if (combat && visitorPrefab == null)
            {
                Debug.LogError($"{log} : prefab Visitor_Entity introuvable (Tools/Harmont/Build Visitor Entity).");
                return;
            }
            if (lampPrefab == null || stalkerPrefab == null || woundedPrefab == null || desperatePrefab == null)
            {
                Debug.LogError($"{log} : prefab StreetLamp, NPC_Stalker, NPC_Stalker_Friendly ou NPC_Stalker_Desperate introuvable.");
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            TestRoomBuilder.EnsureFolder(SceneFolder);
            TestRoomBuilder.EnsureFolder(navMeshFolder);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            TestRoomBuilder.SetupLighting();

            var environment = new GameObject("Environment") { layer = environmentLayer };
            BuildYard(environment.transform, environmentLayer);
            BuildLamps(lampPrefab, environment.transform);
            BuildCovers(environment.transform, environmentLayer);
            BakeNavMesh(environment, environmentLayer, $"{navMeshFolder}/NavMesh-{sceneName}.asset");

            VisitorTestBuilder.BuildMorale();

            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab, scene);
            player.transform.position = PlayerSpawn;
            TestRoomBuilder.AddInventory(player);
            AddLoadout(player);

            CheckpointSystem checkpoints = TestRoomBuilder.BuildGameState(player);
            TestRoomBuilder.BuildCheckpoint(checkpoints, "Checkpoint_Start", PlayerSpawn);
            TestRoomBuilder.BuildBoltPool();

            BuildStalkers(stalkerPrefab, scene);
            var wounded = (GameObject)PrefabUtility.InstantiatePrefab(woundedPrefab, scene);
            wounded.transform.SetPositionAndRotation(WoundedPosition, Quaternion.LookRotation(PlayerSpawn - WoundedPosition));
            if (combat)
            {
                VisitorTestBuilder.BuildVisitor(visitorPrefab, scene, player.transform, VisitorPosition);
                VisitorTestBuilder.BuildDirector(visitorPrefab, YardSize);
            }
            else
            {
                var desperate = (GameObject)PrefabUtility.InstantiatePrefab(desperatePrefab, scene);
                desperate.transform.SetPositionAndRotation(DesperatePosition, Quaternion.LookRotation(-DesperatePosition));
            }

            if (!EditorSceneManager.SaveScene(scene, scenePath))
            {
                Debug.LogError($"{log} : échec de l'enregistrement de {scenePath}.");
                return;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"{log} : {scenePath} généré.");
        }

        static void BuildYard(Transform parent, int layer)
        {
            float outer = YardSize + WallThickness * 2f;
            TestRoomBuilder.CreateBlock("Floor", parent, layer, new Vector3(0f, -0.1f, 0f), new Vector3(outer, 0.2f, outer));

            float half = (YardSize + WallThickness) * 0.5f, y = WallHeight * 0.5f;
            var alongX = new Vector3(outer, WallHeight, WallThickness);
            var alongZ = new Vector3(WallThickness, WallHeight, YardSize);
            TestRoomBuilder.CreateBlock("Wall_North", parent, layer, new Vector3(0f, y, half), alongX);
            TestRoomBuilder.CreateBlock("Wall_South", parent, layer, new Vector3(0f, y, -half), alongX);
            TestRoomBuilder.CreateBlock("Wall_West", parent, layer, new Vector3(-half, y, 0f), alongZ);
            TestRoomBuilder.CreateBlock("Wall_East", parent, layer, new Vector3(half, y, 0f), alongZ);
            TestRoomBuilder.CreateBlock("Wall_Start", parent, layer, StartWallPosition + Vector3.up * y,
                new Vector3(StartWallWidth, WallHeight, WallThickness));
        }

        static void BuildLamps(GameObject prefab, Transform parent)
        {
            for (int i = 0; i < Lamps.Length; i++)
            {
                var lamp = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                lamp.name = $"StreetLamp_{i + 1}";
                lamp.transform.SetPositionAndRotation(Lamps[i].position, Quaternion.Euler(0f, Lamps[i].yaw, 0f));
            }
        }

        /// <summary>Murets et leurs CoverPoint, un par face : l'arène sert dans les deux sens.</summary>
        static void BuildCovers(Transform environment, int layer)
        {
            var points = new GameObject("CoverPoints").transform;
            for (int i = 0; i < Covers.Length; i++)
            {
                var (position, yaw) = Covers[i];
                Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
                Vector3 ground = Ground(position);
                GameObject wall = TestRoomBuilder.CreateBlock($"Cover_{i + 1}", environment, layer,
                    ground + Vector3.up * (CoverHeight * 0.5f), new Vector3(CoverWidth, CoverHeight, CoverThickness));
                wall.transform.rotation = rotation;

                Vector3 offset = rotation * Vector3.forward * (CoverThickness * 0.5f + CoverGap);
                BuildCoverPoint($"CoverPoint_{i + 1}A", points, ground + offset);
                BuildCoverPoint($"CoverPoint_{i + 1}B", points, ground - offset);
            }
        }

        static void BuildCoverPoint(string name, Transform parent, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.AddComponent<CoverPoint>();
        }

        static void AddLoadout(GameObject player)
        {
            var so = new SerializedObject(player.AddComponent<StartingLoadout>());
            SerializedProperty items = so.FindProperty("items");
            items.arraySize = Loadout.Length;
            for (int i = 0; i < Loadout.Length; i++)
            {
                SerializedProperty entry = items.GetArrayElementAtIndex(i);
                // Rechargé : NewScene a déchargé les assets sans référence.
                entry.FindPropertyRelative("item").objectReferenceValue = LoadItem(Loadout[i].asset);
                entry.FindPropertyRelative("amount").intValue = Loadout[i].amount;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static ItemData LoadItem(string asset) => AssetDatabase.LoadAssetAtPath<ItemData>($"{ItemsFolder}/{asset}.asset");

        /// <summary>Stalkers hostiles, chacun au premier point de sa ronde et tourné vers le suivant, réunis en escouade.</summary>
        static void BuildStalkers(GameObject prefab, Scene scene)
        {
            var squad = new GameObject("Squad").AddComponent<Squad>();
            var squadSo = new SerializedObject(squad);
            SerializedProperty members = squadSo.FindProperty("members");
            members.arraySize = Patrols.Length;
            for (int i = 0; i < Patrols.Length; i++)
            {
                Vector2[] route = Patrols[i];
                var stalker = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                stalker.name = $"Stalker_{i + 1}";
                Vector3 start = Ground(route[0]);
                stalker.transform.SetPositionAndRotation(start, Quaternion.LookRotation(Ground(route[1]) - start));

                var healthSo = new SerializedObject(stalker.GetComponent<NPCHealth>());
                healthSo.FindProperty("faction").enumValueIndex = (int)Faction.Hostile;
                healthSo.ApplyModifiedPropertiesWithoutUndo();

                var ai = stalker.GetComponent<HostileStalkerAI>();
                var aiSo = new SerializedObject(ai);
                SerializedProperty points = aiSo.FindProperty("patrolPoints");
                points.arraySize = route.Length;
                var patrol = new GameObject($"Patrol_{i + 1}").transform;
                for (int p = 0; p < route.Length; p++)
                {
                    var point = new GameObject($"Point_{p + 1}").transform;
                    point.SetParent(patrol, false);
                    point.position = Ground(route[p]);
                    SerializedProperty entry = points.GetArrayElementAtIndex(p);
                    entry.FindPropertyRelative("point").objectReferenceValue = point;
                    entry.FindPropertyRelative("pause").floatValue = PatrolPause;
                }
                aiSo.ApplyModifiedPropertiesWithoutUndo();
                members.GetArrayElementAtIndex(i).objectReferenceValue = ai;
            }
            squadSo.ApplyModifiedPropertiesWithoutUndo();
        }

        static Vector3 Ground(Vector2 position) => new(position.x, 0f, position.y);

        internal static void BakeNavMesh(GameObject environment, int layer, string path)
        {
            var surface = environment.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = 1 << layer;
            surface.BuildNavMesh();

            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(surface.navMeshData, path);
            surface.navMeshData = AssetDatabase.LoadAssetAtPath<NavMeshData>(path);
        }
    }
}

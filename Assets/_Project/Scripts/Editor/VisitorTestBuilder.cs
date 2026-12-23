using Harmont.Core;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Visitors;
using Unity.AI.Navigation;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Scenes/Test_Visitor.unity, cour de test du Visiteur : cour fermée de 48 × 48 m (murs de 3 m),
    /// NavMeshSurface cuite, 2 portes battantes (murs nord et ouest, chacune ouvrant sur un réduit clos),
    /// 2 lampadaires encadrant le Visiteur, lumière faible, Player muni de l'Éclat (StartingLoadout),
    /// GameState + HUD (overlay F1 et son curseur de morale), BoltPool, MoralManager relié à MoralConfig.
    /// Le Visiteur est posé à 14 m devant le joueur, VisitorAI actif : son aspect et son
    /// comportement suivent la morale (curseur de l'overlay F1, souris libre en pause) ; morale moyenne : guet
    /// caché, apparition au loin sur un bruit ; haute ou basse : traversée passive.
    /// VisitorDirector : zone « Yard » couvrant la cour et 8 points d'apparition le long des murs. Réexécutable : écrase la scène et la NavMesh.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class VisitorTestBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Visitor Test";
        const string SceneFolder = "Assets/_Project/Scenes";
        public const string ScenePath = SceneFolder + "/Test_Visitor.unity";
        const string NavMeshFolder = SceneFolder + "/Test_Visitor";
        const string NavMeshPath = NavMeshFolder + "/NavMesh-Test_Visitor.asset";
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string EclatPath = "Assets/_Project/ScriptableObjects/Items/Artifact_Eclat.asset";
        const string EnvironmentLayer = "Environment";
        const string InteractableLayer = "Interactable";

        const float YardSize = 48f;          // intérieur
        const float WallHeight = 3f;
        const float WallThickness = 0.2f;
        const float FloorMargin = 4f;        // le sol couvre aussi les réduits derrière les portes

        const float DoorWidth = 1f;
        const float DoorHeight = 2.1f;
        const float DoorGap = 0.02f;
        const float DoorLeafThickness = 0.05f;
        const float ClosetDepth = 1.6f;
        const float ClosetWidth = 2f;

        // Portes : position le long du mur (m, depuis son milieu).
        const float NorthDoorOffset = 6f;
        const float WestDoorOffset = -4f;

        static readonly Vector3 PlayerSpawn = new Vector3(0f, 0f, -20f);
        static readonly Vector3 VisitorPosition = new Vector3(0f, 0f, -6f);
        // Points d'apparition du directeur : coins et milieux des murs, en retrait de SpawnInset.
        const float SpawnInset = 3f;
        static readonly Vector2[] SpawnPointDirections =
        {
            new(-1f, -1f), new(0f, -1f), new(1f, -1f), new(1f, 0f),
            new(1f, 1f), new(0f, 1f), new(-1f, 1f), new(-1f, 0f),
        };

        static readonly (Vector3 position, float yaw)[] Lamps =
        {
            (new Vector3(-3f, 0f, -6f), 90f),
            (new Vector3(3f, 0f, -6f), -90f),
        };

        [MenuItem(MenuPath)]
        public static void Run()
        {
            int environmentLayer = LayerMask.NameToLayer(EnvironmentLayer);
            if (environmentLayer < 0)
            {
                Debug.LogError("[Harmont] Build Visitor Test : layer Environment manquant (Tools/Harmont/Setup Project).");
                return;
            }

            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (playerPrefab == null)
            {
                Debug.LogError($"[Harmont] Build Visitor Test : {PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<ArtifactData>(EclatPath) == null)
            {
                Debug.LogError($"[Harmont] Build Visitor Test : {EclatPath} introuvable (Tools/Harmont/Build Items).");
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<GameObject>(StreetLampBuilder.PrefabPath) == null) StreetLampBuilder.Run();
            var lampPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StreetLampBuilder.PrefabPath);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(VisitorEntityBuilder.PrefabPath) == null) VisitorEntityBuilder.Run();
            var visitorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(VisitorEntityBuilder.PrefabPath);
            if (lampPrefab == null || visitorPrefab == null)
            {
                Debug.LogError("[Harmont] Build Visitor Test : prefab StreetLamp ou Visitor_Entity introuvable.");
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            TestRoomBuilder.EnsureFolder(SceneFolder);
            TestRoomBuilder.EnsureFolder(NavMeshFolder);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            TestRoomBuilder.SetupLighting();

            var environment = new GameObject("Environment") { layer = environmentLayer };
            TestRoomBuilder.CreateBlock("Floor", environment.transform, environmentLayer,
                new Vector3(0f, -0.1f, 0f), new Vector3(YardSize + FloorMargin * 2f, 0.2f, YardSize + FloorMargin * 2f));

            float half = YardSize * 0.5f + WallThickness * 0.5f;
            Transform north = BuildWall("Wall_North", environment.transform, environmentLayer,
                new Vector3(0f, 0f, half), 0f, NorthDoorOffset);
            Transform west = BuildWall("Wall_West", environment.transform, environmentLayer,
                new Vector3(-half, 0f, 0f), -90f, WestDoorOffset);
            BuildWall("Wall_South", environment.transform, environmentLayer, new Vector3(0f, 0f, -half), 180f, null);
            BuildWall("Wall_East", environment.transform, environmentLayer, new Vector3(half, 0f, 0f), 90f, null);

            BakeNavMesh(environment, environmentLayer);

            BuildDoor("Door_North", north, NorthDoorOffset);
            BuildDoor("Door_West", west, WestDoorOffset);

            var lamps = new GameObject("StreetLamps") { layer = environmentLayer };
            for (int i = 0; i < Lamps.Length; i++)
            {
                var lamp = (GameObject)PrefabUtility.InstantiatePrefab(lampPrefab, lamps.transform);
                lamp.name = $"StreetLamp_{i + 1}";
                lamp.transform.SetPositionAndRotation(Lamps[i].position, Quaternion.Euler(0f, Lamps[i].yaw, 0f));
            }

            BuildMorale();

            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab, scene);
            player.transform.position = PlayerSpawn;
            TestRoomBuilder.AddInventory(player);
            var loadout = player.AddComponent<StartingLoadout>();
            var loadoutSo = new SerializedObject(loadout);
            // Rechargé : NewScene a déchargé les assets sans référence.
            loadoutSo.FindProperty("wornArtifact").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ArtifactData>(EclatPath);
            loadoutSo.ApplyModifiedPropertiesWithoutUndo();

            CheckpointSystem checkpoints = TestRoomBuilder.BuildGameState(player);
            TestRoomBuilder.BuildCheckpoint(checkpoints, "Checkpoint_Start", PlayerSpawn);
            TestRoomBuilder.BuildBoltPool();

            BuildVisitor(visitorPrefab, scene, player.transform, VisitorPosition);
            BuildDirector(visitorPrefab, YardSize);

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                Debug.LogError($"[Harmont] Build Visitor Test : échec de l'enregistrement de {ScenePath}.");
                return;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Harmont] Build Visitor Test : {ScenePath} généré.");
        }

        /// <summary>
        /// Mur de la cour, dans un repère local où il court selon X et où l'extérieur est +Z. Avec une porte,
        /// ouverture de DoorWidth (deux segments + linteau) et réduit clos derrière.
        /// </summary>
        static Transform BuildWall(string name, Transform parent, int layer, Vector3 center, float yaw, float? doorOffset)
        {
            var group = new GameObject(name) { layer = layer };
            group.transform.SetParent(parent, false);
            group.transform.SetPositionAndRotation(center, Quaternion.Euler(0f, yaw, 0f));
            Transform t = group.transform;

            float length = YardSize + WallThickness * 2f;
            float wallY = WallHeight * 0.5f;
            if (doorOffset == null)
            {
                Block("Wall", t, layer, new Vector3(0f, wallY, 0f), new Vector3(length, WallHeight, WallThickness));
                return t;
            }

            float door = doorOffset.Value;
            float leftEnd = -length * 0.5f, rightEnd = length * 0.5f;
            float doorL = door - DoorWidth * 0.5f, doorR = door + DoorWidth * 0.5f;
            Block("Wall_L", t, layer, new Vector3((leftEnd + doorL) * 0.5f, wallY, 0f),
                new Vector3(doorL - leftEnd, WallHeight, WallThickness));
            Block("Wall_R", t, layer, new Vector3((doorR + rightEnd) * 0.5f, wallY, 0f),
                new Vector3(rightEnd - doorR, WallHeight, WallThickness));
            float lintel = WallHeight - DoorHeight;
            Block("Lintel", t, layer, new Vector3(door, DoorHeight + lintel * 0.5f, 0f),
                new Vector3(DoorWidth, lintel, WallThickness));

            // Réduit derrière la porte : deux joues et un fond, la cour reste fermée.
            float back = WallThickness * 0.5f + ClosetDepth;
            float sideX = ClosetWidth * 0.5f + WallThickness * 0.5f;
            Block("Closet_L", t, layer, new Vector3(door - sideX, wallY, WallThickness * 0.5f + ClosetDepth * 0.5f),
                new Vector3(WallThickness, WallHeight, ClosetDepth));
            Block("Closet_R", t, layer, new Vector3(door + sideX, wallY, WallThickness * 0.5f + ClosetDepth * 0.5f),
                new Vector3(WallThickness, WallHeight, ClosetDepth));
            Block("Closet_Back", t, layer, new Vector3(door, wallY, back + WallThickness * 0.5f),
                new Vector3(ClosetWidth + WallThickness * 2f, WallHeight, WallThickness));
            return t;
        }

        static void Block(string name, Transform parent, int layer, Vector3 local, Vector3 size) =>
            TestRoomBuilder.CreateBlock(name, parent, layer, parent.TransformPoint(local), size);

        /// <summary>Porte battante (Door) dans l'ouverture du mur, charnière à gauche vue de la cour.</summary>
        static void BuildDoor(string name, Transform wall, float doorOffset)
        {
            var root = new GameObject(name);
            root.transform.SetParent(wall, false);
            root.transform.localPosition = new Vector3(doorOffset - DoorWidth * 0.5f + DoorGap, 0f, 0f);

            var hinge = new GameObject("Hinge");
            hinge.transform.SetParent(root.transform, false);
            var body = hinge.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            float width = DoorWidth - DoorGap * 2f;
            float height = DoorHeight - DoorGap * 2f;
            var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leaf.name = "Leaf";
            int layer = LayerMask.NameToLayer(InteractableLayer);
            if (layer >= 0) leaf.layer = layer;
            leaf.transform.SetParent(hinge.transform, false);
            leaf.transform.localPosition = new Vector3(width * 0.5f, DoorGap + height * 0.5f, 0f);
            leaf.transform.localScale = new Vector3(width, height, DoorLeafThickness);

            var door = root.AddComponent<Door>();
            var so = new SerializedObject(door);
            so.FindProperty("hinge").objectReferenceValue = hinge.transform;
            so.FindProperty("leaf").objectReferenceValue = leaf.GetComponent<BoxCollider>();
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>MoralManager de la scène, relié à MoralConfig (créé si absent).</summary>
        internal static MoralManager BuildMorale()
        {
            var manager = new GameObject("MoralManager").AddComponent<MoralManager>();
            var so = new SerializedObject(manager);
            so.FindProperty("config").objectReferenceValue = MoralConfig.CreateAsset();
            so.ApplyModifiedPropertiesWithoutUndo();
            return manager;
        }

        /// <summary>Visiteur posé face au joueur ; VisitorAI actif (observateur : caméra principale).</summary>
        internal static void BuildVisitor(GameObject prefab, Scene scene, Transform player, Vector3 position)
        {
            var visitor = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            visitor.name = "Visitor";
            Vector3 toPlayer = player.position - position;
            toPlayer.y = 0f;
            visitor.transform.SetPositionAndRotation(position, Quaternion.LookRotation(toPlayer, Vector3.up));
            var ai = visitor.GetComponent<VisitorAI>();
            if (ai != null) ai.enabled = true; // observateur : caméra principale (regard du joueur)
        }

        /// <summary>
        /// VisitorDirector : une zone « Yard » couvrant la cour carrée centrée à l'origine et ses 8 points d'apparition (enfants). Il reste muet
        /// tant que le Visiteur posé à la main occupe la cour, puis suit repos, délai de départ et tirages.
        /// </summary>
        internal static void BuildDirector(GameObject prefab, float yardSize)
        {
            var go = new GameObject("VisitorDirector");
            var director = go.AddComponent<VisitorDirector>();
            float reach = yardSize * 0.5f - SpawnInset;
            var points = new Transform[SpawnPointDirections.Length];
            for (int i = 0; i < points.Length; i++)
            {
                var point = new GameObject($"SpawnPoint_{i + 1}").transform;
                point.SetParent(go.transform, false);
                point.localPosition = new Vector3(SpawnPointDirections[i].x * reach, 0f, SpawnPointDirections[i].y * reach);
                points[i] = point;
            }
            var zone = new VisitorDirector.Zone
            {
                name = "Yard",
                area = new Bounds(Vector3.up * WallHeight * 0.5f, new Vector3(yardSize, WallHeight, yardSize)),
                spawnPoints = points,
            };
            // Rechargé : NewScene a déchargé les assets sans référence.
            var config = AssetDatabase.LoadAssetAtPath<VisitorConfig>(VisitorEntityBuilder.ConfigPath);
            director.Configure(config, prefab, new[] { zone });
            EditorUtility.SetDirty(director);
        }

        static void BakeNavMesh(GameObject environment, int layer)
        {
            var surface = environment.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = 1 << layer;
            surface.BuildNavMesh();

            AssetDatabase.DeleteAsset(NavMeshPath);
            AssetDatabase.CreateAsset(surface.navMeshData, NavMeshPath);
            surface.navMeshData = AssetDatabase.LoadAssetAtPath<UnityEngine.AI.NavMeshData>(NavMeshPath);
        }
    }
}

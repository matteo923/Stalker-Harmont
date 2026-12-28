using System.Collections.Generic;
using Harmont.AI;
using Harmont.Anomalies;
using Harmont.Combat;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Player;
using Harmont.Quests;
using Harmont.Visitors;
using Unity.AI.Navigation;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Harmont.UI;

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Scenes/TestRoom.unity : sol 30 × 30 m, pièce avec ouverture de porte, couloir de 1,2 m,
    /// escalier + palier + rampe à 30°, NavMeshSurface cuite, lumière faible, prefab Player
    /// porte battante (Door) dans l'ouverture de la pièce, note lisible sur son mur nord, point de contrôle,
    /// zone de dégâts rouge (20 PV/s) précédée de son propre point de contrôle,
    /// couloir de lancer de 20 m (x = 12) avec cibles à 5, 10 et 15 m,
    /// stand de tir de 25 m (x = -13) : cibles qui tombent à 5, 10 et 20 m, munitions derrière la ligne.
    /// quête témoin : un PNJ à gauche devant le spawn demande la conserve d'une caisse de la pièce, à rendre ou à garder.
    /// Géométrie sur la layer Environment. Réexécutable : écrase la scène et la NavMesh.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class TestRoomBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Test Room";
        const string SceneFolder = "Assets/_Project/Scenes";
        const string ScenePath = SceneFolder + "/TestRoom.unity";
        const string NavMeshFolder = SceneFolder + "/TestRoom";
        const string NavMeshPath = NavMeshFolder + "/NavMesh-TestRoom.asset";
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string EnvironmentLayer = "Environment";

        const float FloorSize = 30f;
        const float WallHeight = 3f;
        const float WallThickness = 0.2f;

        // Pièce (intérieur), ouverture de porte au sud.
        static readonly Vector3 RoomCenter = new Vector3(-8f, 0f, 6f);
        const float RoomSize = 6f;
        const float DoorWidth = 1f;
        const float DoorHeight = 2.1f;

        // Couloir (largeur intérieure), orienté selon Z.
        static readonly Vector3 CorridorCenter = new Vector3(0f, 0f, 4f);
        const float CorridorWidth = 1.2f;
        const float CorridorLength = 8f;

        // Escalier montant selon +Z, palier, puis rampe descendante à 30°.
        static readonly Vector3 StairsStart = new Vector3(8f, 0f, -6f);
        const float StairsWidth = 2f;
        const int StepCount = 10;
        const float StepHeight = 0.18f; // < stepOffset du CharacterController (0,3)
        const float StepDepth = 0.3f;
        const float LandingDepth = 3f;
        const float RampAngle = 30f;

        static readonly Vector3 PlayerSpawn = new Vector3(0f, 0f, -10f);

        // Point de contrôle (trigger au sol), sur le chemin du spawn vers le couloir.
        static readonly Vector3 CheckpointPosition = new Vector3(0f, 0f, -4f);
        static readonly Vector3 CheckpointSize = new Vector3(3f, 2.5f, 1f);
        const int IgnoreRaycastLayer = 2;

        // Zone de dégâts de test (rouge, 20 PV/s) à l'ouest du spawn, précédée de son point de contrôle.
        static readonly Vector3 DamageCheckpointPosition = new Vector3(-6f, 0f, -6f);
        static readonly Vector3 DamageZonePosition = new Vector3(-6f, 0f, -3f);
        static readonly Vector3 DamageZoneSize = new Vector3(3f, 2.5f, 3f);
        const float DamageZoneDps = 20f;
        const float DamageZoneMarkHeight = 0.02f;
        const string MaterialFolder = "Assets/_Project/Art/Materials";
        const string DamageZoneMaterialPath = MaterialFolder + "/DamageZone.mat";
        static readonly Color DamageZoneColor = new Color(0.8f, 0.05f, 0.05f);

        // Couloir de lancer (20 m selon +Z, ouvert au sud), cibles debout à 5, 10 et 15 m de la ligne de départ.
        static readonly Vector3 ThrowingLaneStart = new Vector3(12f, 0f, -9f);
        const float ThrowingLaneLength = 20f;
        const float ThrowingLaneWidth = 3f;
        static readonly float[] ThrowingTargetDistances = { 5f, 10f, 15f };
        static readonly float[] ThrowingTargetOffsetsX = { -0.8f, 0f, 0.8f }; // décalées : chacune reste visible
        static readonly Vector3 ThrowingTargetSize = new Vector3(0.8f, 0.8f, 0.1f);
        const float ThrowingTargetHeight = 1.2f;
        const float ThrowingTargetPostWidth = 0.08f;
        const float ThrowingLineDepth = 0.1f;
        const string ThrowingTargetMaterialPath = MaterialFolder + "/ThrowingTarget.mat";
        const string ThrowingLineMaterialPath = MaterialFolder + "/ThrowingLine.mat";
        static readonly Color ThrowingTargetColor = new Color(0.85f, 0.65f, 0.1f);
        static readonly Color ThrowingLineColor = new Color(0.8f, 0.8f, 0.8f);

        // Stand de tir (25 m selon +Z, le long du bord ouest), cibles à 5, 10 et 20 m, munitions derrière la ligne.
        static readonly Vector3 ShootingRangeStart = new Vector3(-13f, 0f, -11f);
        const float ShootingRangeLength = 25f;
        const float ShootingRangeWidth = 3f;
        static readonly float[] ShootingTargetDistances = { 5f, 10f, 20f };
        static readonly float[] ShootingTargetOffsetsX = { -0.9f, 0f, 0.9f }; // décalées : chacune reste visible
        static readonly Vector3 ShootingTargetBodySize = new Vector3(0.6f, 0.9f, 0.06f);
        const float ShootingTargetBodyHeight = 1.2f;
        static readonly Vector3 ShootingTargetHeadSize = new Vector3(0.25f, 0.25f, 0.06f);
        const string ShootingTargetConfigFolder = "Assets/_Project/ScriptableObjects/Combat";
        const string ShootingTargetConfigPath = ShootingTargetConfigFolder + "/ShootingTargetConfig.asset";
        static readonly (string asset, int amount, Vector3 position)[] ShootingRangeAmmo =
        {
            ("Item_PistolAmmo", 40, new Vector3(-13.6f, 0f, -12.2f)),
            ("Item_RifleAmmo", 90, new Vector3(-12.4f, 0f, -12.2f)),
        };

        // Cube interactif de test, à hauteur d'épaule devant le spawn.
        const string InteractableLayer = "Interactable";
        static readonly Vector3 TestCubePosition = new Vector3(0f, 1.4f, -8f);
        const float TestCubeSize = 0.4f;
        const string TestCubePrompt = "Tester le cube";

        // Porte battante dans l'ouverture sud de la pièce, charnière côté ouest.
        const float DoorGap = 0.02f;
        const float DoorLeafThickness = 0.05f;

        // Note lisible (format A4) sur le mur nord de la pièce, à hauteur d'yeux.
        const string NoteFolder = "Assets/_Project/ScriptableObjects/Items/Notes";
        const string NoteDataPath = NoteFolder + "/Note_TestRoom.asset";

        // Pool de boulons et ses réglages (créés si absents).
        const string ItemsConfigFolder = "Assets/_Project/ScriptableObjects/Items";
        const string BoltConfigPath = ItemsConfigFolder + "/BoltConfig.asset";
        static readonly Vector3 NoteSize = new Vector3(0.21f, 0.297f, 0.01f);
        const float NoteHeight = 1.4f;
        const string AudioLogPath = NoteFolder + "/AudioLog_TestRoom.asset";
        const string TestLogSpeaker = "Voix de test";
        static readonly string[] TestLogLines =
        {
            "Un, deux... Essai d'enregistrement.",
            "Si tu entends le souffle, la bande tourne.",
            "Fin de l'essai.",
        };
        const string TestNoteTitle = "Note de test";
        const string TestNoteText = "Si tu lis ceci, la lecture fonctionne.\n\nLe jeu est figé tant que la note est ouverte.\nE ou Échap pour la refermer.";

        // Inventaire du joueur et objets au sol devant le spawn (le tas de ferraille dépasse 25 kg : refus « Trop lourd »).
        const string InventoryConfigPath = ItemsConfigFolder + "/InventoryConfig.asset";
        const string WorldItemMaterialPath = MaterialFolder + "/WorldItem.mat";
        static readonly Color WorldItemColor = new Color(0.35f, 0.55f, 0.3f);
        const float WorldItemSize = 0.3f;
        static readonly (string asset, int amount, Vector3 position)[] WorldItems =
        {
            ("Item_Medkit", 1, new Vector3(-3f, 0f, -8f)),
            ("Item_Bandage", 3, new Vector3(-1.8f, 0f, -8f)),
            ("Item_PistolAmmo", 20, new Vector3(1.8f, 0f, -8f)),
            ("Item_ShotgunShells", 10, new Vector3(3f, 0f, -8f)),
            ("Item_Scrap", 30, new Vector3(4.5f, 0f, -8f)),
        };

        // Caisse fouillable (LootContainer) derrière le spawn, à gauche : se vide par « Tout prendre » et reste vide.
        const string CrateConfigPath = ItemsConfigFolder + "/InventoryConfig_Crate.asset";
        const string CrateModelPath = "Assets/_Project/Art/Models/Props/SM_Prop_Crate.fbx";
        const string CrateMaterialPath = MaterialFolder + "/M_Wood.mat";
        const string CrateName = "LootCrate_Test";
        const string CrateDisplayName = "Caisse";
        static readonly Vector3 CratePosition = new Vector3(-2.5f, 0f, -11.5f);
        const float CrateYaw = 20f;
        const float CrateFallbackSize = 0.6f;
        const int CrateSlots = 12;
        const int CrateSlotsPerRow = 6;
        const float CrateMaxWeightKg = 100f;
        static readonly (string asset, int amount)[] CrateContents =
        {
            ("Item_Medkit", 1),
            ("Item_Bandage", 2),
            ("Item_PistolAmmo", 15),
        };

        // Quête témoin : parler au PNJ, entrer dans la pièce, prendre la conserve de la caisse, puis la rendre ou la garder.
        // Une caisse et non un objet au sol : « Reprendre » lui rend son contenu, la quête reste faisable.
        const string TestQuestPath = QuestBuilderUtil.QuestFolder + "/Quest_TestRoom.asset";
        const string TestDialoguePrefix = QuestBuilderUtil.DialogueFolder + "/Dialogue_TestRoom_";
        const string TestQuestNpcName = "QuestNPC_Test";
        const string TestQuestNpcSpeaker = "Contact de test";
        static readonly Vector3 TestQuestNpcPosition = new Vector3(-4.5f, 0f, -9f);
        static readonly Vector3 TestQuestNpcSize = new Vector3(0.7f, 0.9f, 0.7f); // capsule de 1,8 m
        const string TestQuestZoneName = "QuestZone_Test";
        const string TestQuestZoneId = "piece";
        const float TestQuestZoneMargin = 0.5f; // le seuil ne compte pas
        const string TestQuestCrateName = "LootCrate_Quest";
        static readonly Vector3 TestQuestCratePosition = new Vector3(-9.8f, 0f, 7.8f);
        const string TestQuestItem = "Item_Conserve";
        const string TestQuestRewardItem = "Item_Bandage";
        const int TestQuestRewardAmount = 2;
        const float TestQuestMoral = 5f;

        [MenuItem(MenuPath)]
        public static void Run()
        {
            int environmentLayer = LayerMask.NameToLayer(EnvironmentLayer);
            if (environmentLayer < 0)
            {
                Debug.LogError("[Harmont] Build Test Room : layer Environment manquant (Tools/Harmont/Setup Project).");
                return;
            }

            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (playerPrefab == null)
            {
                Debug.LogError($"[Harmont] Build Test Room : {PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            EnsureFolder(SceneFolder);
            EnsureFolder(NavMeshFolder);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            SetupLighting();

            var environment = new GameObject("Environment") { layer = environmentLayer };
            BuildFloor(environment.transform, environmentLayer);
            BuildRoom(environment.transform, environmentLayer);
            BuildCorridor(environment.transform, environmentLayer);
            BuildStairsAndRamp(environment.transform, environmentLayer);
            BuildLane("ThrowingLane", ThrowingLaneStart, ThrowingLaneLength, ThrowingLaneWidth, environment.transform, environmentLayer);
            BuildLane("ShootingLane", ShootingRangeStart, ShootingRangeLength, ShootingRangeWidth, environment.transform, environmentLayer);

            BakeNavMesh(environment, environmentLayer);

            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab, scene);
            player.transform.position = PlayerSpawn;

            AddInventory(player);
            CheckpointSystem checkpoints = BuildGameState(player);
            BuildTestInteractable();
            BuildDoor(new Vector3(RoomCenter.x - DoorWidth * 0.5f + DoorGap, 0f,
                RoomCenter.z - (RoomSize * 0.5f + WallThickness * 0.5f)));
            BuildNote();
            BuildBoltPool();
            BuildCheckpoint(checkpoints, "Checkpoint", CheckpointPosition);
            BuildCheckpoint(checkpoints, "Checkpoint_DamageZone", DamageCheckpointPosition);
            BuildDamageZone();
            BuildThrowingTargets();
            BuildShootingRange();
            BuildWorldItems("WorldItems", WorldItems);
            BuildLootCrate(CrateName, CratePosition, CrateYaw, CrateContents);
            VisitorTestBuilder.BuildMorale();
            BuildTestQuest();

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                Debug.LogError($"[Harmont] Build Test Room : échec de l'enregistrement de {ScenePath}.");
                return;
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[Harmont] Build Test Room : {ScenePath} généré.");
        }

        /// <summary>GameStateController + CheckpointSystem + prefab HUD (texte « Pause » masqué hors pause, réticule relié au joueur).</summary>
        internal static CheckpointSystem BuildGameState(GameObject player)
        {
            var root = new GameObject("GameState");

            var hudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HudBuilder.PrefabPath);
            if (hudPrefab == null) HudBuilder.Run();
            hudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HudBuilder.PrefabPath);
            var hud = (GameObject)PrefabUtility.InstantiatePrefab(hudPrefab, root.transform);
            GameObject labelGo = hud.transform.Find(HudBuilder.PauseLabelName).gameObject;

            var crosshair = hud.GetComponentInChildren<Crosshair>(true);
            var crosshairSo = new SerializedObject(crosshair);
            crosshairSo.FindProperty("input").objectReferenceValue = player.GetComponent<PlayerInputReader>();
            crosshairSo.ApplyModifiedPropertiesWithoutUndo();

            var prompt = hud.GetComponentInChildren<InteractionPrompt>(true);
            var promptSo = new SerializedObject(prompt);
            promptSo.FindProperty("interactor").objectReferenceValue = player.GetComponent<PlayerInteractor>();
            promptSo.ApplyModifiedPropertiesWithoutUndo();

            var controller = root.AddComponent<GameStateController>();
            var so = new SerializedObject(controller);
            so.FindProperty("input").objectReferenceValue = player.GetComponent<PlayerInputReader>();
            so.FindProperty("pauseLabel").objectReferenceValue = labelGo;
            so.ApplyModifiedPropertiesWithoutUndo();

            var notePanel = hud.GetComponentInChildren<NotePanel>(true);
            var panelSo = new SerializedObject(notePanel);
            panelSo.FindProperty("input").objectReferenceValue = player.GetComponent<PlayerInputReader>();
            panelSo.FindProperty("gameState").objectReferenceValue = controller;
            panelSo.ApplyModifiedPropertiesWithoutUndo();

            var checkpoints = root.AddComponent<CheckpointSystem>();
            var checkpointsSo = new SerializedObject(checkpoints);
            checkpointsSo.FindProperty("health").objectReferenceValue = player.GetComponent<PlayerHealth>();
            checkpointsSo.FindProperty("gameState").objectReferenceValue = controller;
            checkpointsSo.ApplyModifiedPropertiesWithoutUndo();
            return checkpoints;
        }

        /// <summary>
        /// Scène reliée à d'autres : inventaire, GameState + HUD et morale, conservés avec le joueur au changement de scène
        /// (<see cref="PersistentRoot"/>).
        /// </summary>
        internal static CheckpointSystem BuildPersistentRoot(GameObject player)
        {
            AddInventory(player);
            CheckpointSystem checkpoints = BuildGameState(player);
            GameObject[] kept = { player, checkpoints.gameObject, VisitorTestBuilder.BuildMorale().gameObject };

            var so = new SerializedObject(new GameObject("PersistentRoot").AddComponent<PersistentRoot>());
            SerializedProperty objects = so.FindProperty("objects");
            objects.arraySize = kept.Length;
            for (int i = 0; i < kept.Length; i++) objects.GetArrayElementAtIndex(i).objectReferenceValue = kept[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            return checkpoints;
        }

        /// <summary>
        /// Scène reliée à d'autres : donne un <see cref="UniqueId"/> à chaque objet dont <see cref="WorldState"/> garde
        /// l'état. À appeler juste avant l'enregistrement. L'identifiant est le chemin de l'objet dans la hiérarchie :
        /// il ne change pas quand la scène est reconstruite.
        /// </summary>
        internal static void AssignUniqueIds(Scene scene)
        {
            var used = new HashSet<string>();
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (behaviour is not (WorldItem or LootContainer or Door or NPCHealth or ArtifactSpawner or ShopManager
                        or VisitorScriptedEncounter)) continue;
                    GameObject go = behaviour.gameObject;
                    if (go.TryGetComponent(out UniqueId _)) continue; // PNJ : aussi un conteneur

                    string path = go.name;
                    for (Transform t = go.transform.parent; t != null; t = t.parent) path = $"{t.name}/{path}";
                    string id = path;
                    for (int n = 2; !used.Add(id); n++) id = $"{path}#{n}";

                    var so = new SerializedObject(go.AddComponent<UniqueId>());
                    so.FindProperty("id").stringValue = id;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
        }

        /// <summary>Zone de dégâts (trigger, layer Ignore Raycast) marquée au sol par une dalle rouge sans collider.</summary>
        static void BuildDamageZone()
        {
            var go = new GameObject("DamageZone") { layer = IgnoreRaycastLayer };
            go.transform.position = DamageZonePosition;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = DamageZoneSize;
            box.center = Vector3.up * (DamageZoneSize.y * 0.5f);
            var zone = go.AddComponent<DamageZone>();
            var so = new SerializedObject(zone);
            so.FindProperty("damagePerSecond").floatValue = DamageZoneDps;
            so.ApplyModifiedPropertiesWithoutUndo();

            var mark = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mark.name = "Mark";
            mark.layer = IgnoreRaycastLayer;
            Object.DestroyImmediate(mark.GetComponent<BoxCollider>());
            mark.transform.SetParent(go.transform, false);
            mark.transform.localPosition = Vector3.up * (DamageZoneMarkHeight * 0.5f);
            mark.transform.localScale = new Vector3(DamageZoneSize.x, DamageZoneMarkHeight, DamageZoneSize.z);
            mark.GetComponent<MeshRenderer>().sharedMaterial = LoadOrCreateDamageZoneMaterial();
        }

        /// <summary>Matériau URP Lit rouge légèrement émissif, créé si absent.</summary>
        static Material LoadOrCreateDamageZoneMaterial() =>
            LoadOrCreateMaterial(DamageZoneMaterialPath, DamageZoneColor, emissive: true);

        /// <summary>Matériau URP Lit de couleur unie (émission à 50 % si demandée), créé si absent.</summary>
        internal static Material LoadOrCreateMaterial(string path, Color color, bool emissive)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            EnsureFolder(MaterialFolder);
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", color);
            if (emissive)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * 0.5f);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>
        /// Ligne de départ (sans collider) et cibles sur poteau à 5, 10 et 15 m. Posées après la cuisson
        /// (hors NavMesh), layer Default, colliders pleins pour arrêter les boulons.
        /// </summary>
        static void BuildThrowingTargets()
        {
            var root = new GameObject("ThrowingTargets");
            Material targetMaterial = LoadOrCreateMaterial(ThrowingTargetMaterialPath, ThrowingTargetColor, emissive: true);

            BuildStartLine(root.transform, ThrowingLaneStart, ThrowingLaneWidth);

            for (int i = 0; i < ThrowingTargetDistances.Length; i++)
            {
                float distance = ThrowingTargetDistances[i];
                var target = new GameObject($"Target_{distance:0}m");
                target.transform.SetParent(root.transform, false);
                target.transform.position = ThrowingLaneStart + new Vector3(ThrowingTargetOffsetsX[i], 0f, distance);

                float postHeight = ThrowingTargetHeight - ThrowingTargetSize.y * 0.5f;
                var post = GameObject.CreatePrimitive(PrimitiveType.Cube);
                post.name = "Post";
                post.transform.SetParent(target.transform, false);
                post.transform.localPosition = Vector3.up * (postHeight * 0.5f);
                post.transform.localScale = new Vector3(ThrowingTargetPostWidth, postHeight, ThrowingTargetPostWidth);

                var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
                plate.name = "Plate";
                plate.transform.SetParent(target.transform, false);
                plate.transform.localPosition = Vector3.up * ThrowingTargetHeight;
                plate.transform.localScale = ThrowingTargetSize;
                plate.GetComponent<MeshRenderer>().sharedMaterial = targetMaterial;
            }
        }

        /// <summary>Ligne de départ au sol, sans collider.</summary>
        static void BuildStartLine(Transform parent, Vector3 start, float width)
        {
            var line = GameObject.CreatePrimitive(PrimitiveType.Cube);
            line.name = "StartLine";
            line.layer = IgnoreRaycastLayer;
            Object.DestroyImmediate(line.GetComponent<BoxCollider>());
            line.transform.SetParent(parent, false);
            line.transform.position = start + Vector3.up * (DamageZoneMarkHeight * 0.5f);
            line.transform.localScale = new Vector3(width, DamageZoneMarkHeight, ThrowingLineDepth);
            line.GetComponent<MeshRenderer>().sharedMaterial =
                LoadOrCreateMaterial(ThrowingLineMaterialPath, ThrowingLineColor, emissive: false);
        }

        /// <summary>
        /// Stand de tir : ligne de tir, cibles <see cref="ShootingTarget"/> (poteau, buste et tête sur un pivot au sol)
        /// et munitions des deux armes derrière la ligne. Posé après la cuisson (hors NavMesh), layer Default.
        /// </summary>
        static void BuildShootingRange()
        {
            var config = AssetDatabase.LoadAssetAtPath<ShootingTargetConfig>(ShootingTargetConfigPath);
            if (config == null)
            {
                EnsureFolder(ShootingTargetConfigFolder);
                config = ScriptableObject.CreateInstance<ShootingTargetConfig>();
                AssetDatabase.CreateAsset(config, ShootingTargetConfigPath);
            }

            var root = new GameObject("ShootingRange");
            Material material = LoadOrCreateMaterial(ThrowingTargetMaterialPath, ThrowingTargetColor, emissive: true);
            BuildStartLine(root.transform, ShootingRangeStart, ShootingRangeWidth);

            float postHeight = ShootingTargetBodyHeight - ShootingTargetBodySize.y * 0.5f;
            float headHeight = ShootingTargetBodyHeight + (ShootingTargetBodySize.y + ShootingTargetHeadSize.y) * 0.5f;
            for (int i = 0; i < ShootingTargetDistances.Length; i++)
            {
                float distance = ShootingTargetDistances[i];
                var target = new GameObject($"Target_{distance:0}m");
                target.transform.SetParent(root.transform, false);
                target.transform.position = ShootingRangeStart + new Vector3(ShootingTargetOffsetsX[i], 0f, distance);

                var hinge = new GameObject("Hinge").transform;
                hinge.SetParent(target.transform, false);
                CreateTargetPart("Post", hinge, postHeight * 0.5f,
                    new Vector3(ThrowingTargetPostWidth, postHeight, ThrowingTargetPostWidth), null);
                CreateTargetPart("Body", hinge, ShootingTargetBodyHeight, ShootingTargetBodySize, material);
                CreateTargetPart("Head", hinge, headHeight, ShootingTargetHeadSize, material);

                var so = new SerializedObject(target.AddComponent<ShootingTarget>());
                so.FindProperty("config").objectReferenceValue = config;
                so.FindProperty("hinge").objectReferenceValue = hinge;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            BuildWorldItems("ShootingRangeAmmo", ShootingRangeAmmo);
        }

        static void CreateTargetPart(string name, Transform parent, float height, Vector3 size, Material material)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = Vector3.up * height;
            part.transform.localScale = size;
            if (material != null) part.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        /// <summary>Murs latéraux et mur du fond d'un couloir selon +Z (ouvert au sud, côté ligne de départ).</summary>
        static void BuildLane(string name, Vector3 start, float length, float width, Transform parent, int layer)
        {
            var lane = CreateGroup(name, parent, layer);
            float offset = width * 0.5f + WallThickness * 0.5f;
            Vector3 middle = start + new Vector3(0f, WallHeight * 0.5f, length * 0.5f);
            var side = new Vector3(WallThickness, WallHeight, length);
            CreateBlock("Wall_L", lane, layer, middle + new Vector3(-offset, 0f, 0f), side);
            CreateBlock("Wall_R", lane, layer, middle + new Vector3(offset, 0f, 0f), side);
            CreateBlock("Wall_End", lane, layer,
                start + new Vector3(0f, WallHeight * 0.5f, length + WallThickness * 0.5f),
                new Vector3(width + WallThickness * 2f, WallHeight, WallThickness));
        }

        /// <summary>Point de contrôle (trigger au sol, layer Ignore Raycast), face au nord.</summary>
        internal static void BuildCheckpoint(CheckpointSystem system, string name, Vector3 position)
        {
            var go = new GameObject(name) { layer = IgnoreRaycastLayer };
            go.transform.position = position;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = CheckpointSize;
            box.center = Vector3.up * (CheckpointSize.y * 0.5f);
            var checkpoint = go.AddComponent<Checkpoint>();
            var so = new SerializedObject(checkpoint);
            so.FindProperty("system").objectReferenceValue = system;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Feuille (ReadableNote) punaisée sur la face intérieure du mur nord de la pièce ; NoteData créé si absent.</summary>
        static void BuildNote()
        {
            EnsureFolder(NoteFolder);
            var data = AssetDatabase.LoadAssetAtPath<NoteData>(NoteDataPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<NoteData>();
                var dataSo = new SerializedObject(data);
                dataSo.FindProperty("title").stringValue = TestNoteTitle;
                dataSo.FindProperty("text").stringValue = TestNoteText;
                dataSo.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.CreateAsset(data, NoteDataPath);
            }
            LinkTestRecording(data);

            var sheet = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sheet.name = "Note";
            int layer = LayerMask.NameToLayer(InteractableLayer);
            if (layer >= 0) sheet.layer = layer;
            float wallInnerZ = RoomCenter.z + RoomSize * 0.5f;
            sheet.transform.position = new Vector3(RoomCenter.x, NoteHeight, wallInnerZ - NoteSize.z * 0.5f);
            sheet.transform.localScale = NoteSize;

            var note = sheet.AddComponent<ReadableNote>();
            var so = new SerializedObject(note);
            so.FindProperty("note").objectReferenceValue = data;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Joint à la note de test un enregistrement sans fichier audio, créé si absent ; un autre déjà joint est conservé.</summary>
        static void LinkTestRecording(NoteData data)
        {
            if (data.Recording != null) return;
            var log = AssetDatabase.LoadAssetAtPath<AudioLog>(AudioLogPath);
            if (log == null)
            {
                log = ScriptableObject.CreateInstance<AudioLog>();
                log.speakerName = TestLogSpeaker;
                log.lines = System.Array.ConvertAll(TestLogLines, line => new AudioLogLine { text = line });
                AssetDatabase.CreateAsset(log, AudioLogPath);
            }
            var so = new SerializedObject(data);
            so.FindProperty("recording").objectReferenceValue = log;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(data);
        }

        /// <summary>Pool de boulons (BoltPool) relié à BoltConfig, créé si absent.</summary>
        internal static void BuildBoltPool()
        {
            EnsureFolder(ItemsConfigFolder);
            var config = AssetDatabase.LoadAssetAtPath<BoltConfig>(BoltConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<BoltConfig>();
                AssetDatabase.CreateAsset(config, BoltConfigPath);
            }

            var pool = new GameObject("BoltPool").AddComponent<BoltPool>();
            var so = new SerializedObject(pool);
            so.FindProperty("config").objectReferenceValue = config;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>InventoryManager sur l'instance du joueur, relié à InventoryConfig (créé si absent).</summary>
        internal static void AddInventory(GameObject player)
        {
            EnsureFolder(ItemsConfigFolder);
            var config = AssetDatabase.LoadAssetAtPath<InventoryConfig>(InventoryConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<InventoryConfig>();
                AssetDatabase.CreateAsset(config, InventoryConfigPath);
            }

            var inventory = player.GetComponent<InventoryManager>();
            if (inventory == null) inventory = player.AddComponent<InventoryManager>();
            var so = new SerializedObject(inventory);
            so.FindProperty("config").objectReferenceValue = config;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Objets au sol (WorldItem, layer Interactable) : caisse dont la largeur suit la taille en cases.</summary>
        internal static void BuildWorldItems(string rootName, (string asset, int amount, Vector3 position)[] items)
        {
            var root = new GameObject(rootName);
            int layer = LayerMask.NameToLayer(InteractableLayer);
            Material material = LoadOrCreateMaterial(WorldItemMaterialPath, WorldItemColor, emissive: false);

            foreach (var (asset, amount, position) in items)
            {
                string path = $"{ItemsConfigFolder}/{asset}.asset";
                var data = AssetDatabase.LoadAssetAtPath<ItemData>(path);
                if (data == null)
                {
                    Debug.LogWarning($"[Harmont] Build Test Room : {path} introuvable (Tools/Harmont/Build Items).");
                    continue;
                }

                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = $"WorldItem_{data.Id}";
                if (layer >= 0) go.layer = layer;
                go.transform.SetParent(root.transform, false);
                go.transform.position = position + Vector3.up * (WorldItemSize * 0.5f);
                go.transform.localScale = new Vector3(WorldItemSize * Mathf.Max(1, data.Size), WorldItemSize, WorldItemSize);
                go.GetComponent<MeshRenderer>().sharedMaterial = material;
                var worldItem = go.AddComponent<WorldItem>();
                var so = new SerializedObject(worldItem);
                so.FindProperty("item").objectReferenceValue = data;
                so.FindProperty("amount").intValue = amount;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        /// <summary>
        /// Caisse : modèle SM_Prop_Crate en M_Wood (cube de secours s'il manque), layer Interactable,
        /// InventoryManager relié à InventoryConfig_Crate (créé si absent) et LootContainer rempli de <paramref name="items"/>.
        /// </summary>
        internal static LootContainer BuildLootCrate(string name, Vector3 position, float yaw, (string asset, int amount)[] items,
            string displayName = CrateDisplayName)
        {
            GameObject crate;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(CrateModelPath);
            if (model != null)
            {
                crate = (GameObject)PrefabUtility.InstantiatePrefab(model);
                var wood = AssetDatabase.LoadAssetAtPath<Material>(CrateMaterialPath);
                if (wood != null)
                    foreach (var renderer in crate.GetComponentsInChildren<MeshRenderer>(true)) renderer.sharedMaterial = wood;
                if (crate.GetComponentInChildren<Collider>(true) == null) crate.AddComponent<BoxCollider>();
            }
            else
            {
                Debug.LogWarning($"[Harmont] Build Test Room : {CrateModelPath} introuvable, cube de secours (Blender/Scripts/gen_props_street.py).");
                crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
                crate.transform.localScale = Vector3.one * CrateFallbackSize;
            }
            crate.name = name;
            crate.transform.SetPositionAndRotation(model != null ? position : position + Vector3.up * (CrateFallbackSize * 0.5f),
                Quaternion.Euler(0f, yaw, 0f));
            int layer = LayerMask.NameToLayer(InteractableLayer);
            if (layer >= 0)
                foreach (Transform t in crate.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;

            return AddLootContainer(crate, items, displayName);
        }

        /// <summary>Rend <paramref name="crate"/> fouillable : InventoryManager relié à InventoryConfig_Crate et LootContainer rempli de <paramref name="items"/>.</summary>
        internal static LootContainer AddLootContainer(GameObject crate, (string asset, int amount)[] items, string displayName)
        {
            EnsureFolder(ItemsConfigFolder);
            var config = AssetDatabase.LoadAssetAtPath<InventoryConfig>(CrateConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<InventoryConfig>();
                config.slotCount = CrateSlots;
                config.slotsPerRow = CrateSlotsPerRow;
                config.maxWeightKg = CrateMaxWeightKg;
                AssetDatabase.CreateAsset(config, CrateConfigPath);
            }

            var inventory = crate.AddComponent<InventoryManager>();
            var inventorySo = new SerializedObject(inventory);
            inventorySo.FindProperty("config").objectReferenceValue = config;
            inventorySo.ApplyModifiedPropertiesWithoutUndo();

            var container = crate.AddComponent<LootContainer>();
            var so = new SerializedObject(container);
            so.FindProperty("displayName").stringValue = displayName;
            var contents = so.FindProperty("contents");
            contents.ClearArray();
            foreach (var (asset, amount) in items)
            {
                string path = $"{ItemsConfigFolder}/{asset}.asset";
                var data = AssetDatabase.LoadAssetAtPath<ItemData>(path);
                if (data == null)
                {
                    Debug.LogWarning($"[Harmont] Build Test Room : {path} introuvable (Tools/Harmont/Build Items).");
                    continue;
                }
                int index = contents.arraySize;
                contents.InsertArrayElementAtIndex(index);
                SerializedProperty entry = contents.GetArrayElementAtIndex(index);
                entry.FindPropertyRelative("item").objectReferenceValue = data;
                entry.FindPropertyRelative("amount").intValue = amount;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            return container;
        }

        /// <summary>
        /// Quête témoin : données (créées ou mises à jour), PNJ, zone de la pièce, caisse à la conserve et déclencheurs.
        /// Elle se termine en rendant la conserve (morale +, bandages) ou en la gardant (morale -).
        /// </summary>
        static void BuildTestQuest()
        {
            var item = AssetDatabase.LoadAssetAtPath<ItemData>($"{ItemsConfigFolder}/{TestQuestItem}.asset");
            var reward = AssetDatabase.LoadAssetAtPath<ItemData>($"{ItemsConfigFolder}/{TestQuestRewardItem}.asset");
            if (item == null || reward == null)
            {
                Debug.LogError("[Harmont] Build Test Room : objets de la quête témoin introuvables (Tools/Harmont/Build Items).");
                return;
            }

            const string giveBack = "rendre", keep = "garder";
            QuestData quest = QuestBuilderUtil.SaveQuest(TestQuestPath, q =>
            {
                q.id = "test_room";
                q.title = "Quête témoin";
                q.summary = "Une conserve est restée dans la caisse de la pièce. Le contact de test la réclame.";
                q.steps = new[]
                {
                    QuestBuilderUtil.Reach("entrer", "Entrer dans la pièce.", TestQuestZoneId),
                    QuestBuilderUtil.Collect("prendre", "Prendre la conserve dans la caisse.", item),
                };
                q.endings = new[]
                {
                    QuestBuilderUtil.Ending(giveBack, "Rendre la conserve.", TestQuestMoral, "Test quest: returned",
                        QuestBuilderUtil.Reward(reward, TestQuestRewardAmount)),
                    QuestBuilderUtil.Ending(keep, "Garder la conserve.", -TestQuestMoral, "Test quest: kept"),
                };
            });
            if (quest == null) return;

            DialogueData offer = TestDialogue("Offre",
                QuestBuilderUtil.Line("debut", "Il reste une conserve dans la caisse de la pièce. Tu me la rapportes ?",
                    QuestBuilderUtil.Choice("J'y vais.", null, QuestBuilderUtil.StartQuest(quest)),
                    QuestBuilderUtil.Choice("Pas maintenant.", null)));
            DialogueData waiting = TestDialogue("Attente",
                QuestBuilderUtil.Line("debut", "La pièce est au nord, derrière la porte. La caisse est au fond."));
            DialogueData back = TestDialogue("Retour",
                QuestBuilderUtil.Line("debut", "Alors, cette conserve ?",
                    QuestBuilderUtil.Choice("La voici.", "merci", QuestBuilderUtil.RemoveItem(item), QuestBuilderUtil.ResolveQuest(quest, giveBack)),
                    QuestBuilderUtil.Choice("Je la garde.", "tant_pis", QuestBuilderUtil.ResolveQuest(quest, keep))),
                QuestBuilderUtil.Line("merci", "Merci. Prends ces bandages."),
                QuestBuilderUtil.Line("tant_pis", "Je m'en souviendrai."));
            DialogueData done = TestDialogue("Fin", QuestBuilderUtil.Line("debut", "Le test est terminé."));

            GameObject npc = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            npc.name = TestQuestNpcName;
            int layer = LayerMask.NameToLayer(InteractableLayer);
            if (layer >= 0) npc.layer = layer;
            npc.transform.position = TestQuestNpcPosition + Vector3.up * TestQuestNpcSize.y;
            npc.transform.localScale = TestQuestNpcSize;
            npc.AddComponent<DialogueNPC>().Setup(
                QuestBuilderUtil.Option(offer, 0, QuestBuilderUtil.QuestIs(quest, DialogueQuestState.NotStarted)),
                QuestBuilderUtil.Option(waiting, 0, QuestBuilderUtil.QuestIs(quest, DialogueQuestState.InProgress)),
                QuestBuilderUtil.Option(back, 0, QuestBuilderUtil.QuestIs(quest, DialogueQuestState.AwaitingEnding)),
                QuestBuilderUtil.Option(done, 0, QuestBuilderUtil.QuestIs(quest, DialogueQuestState.Completed)));

            var zone = new GameObject(TestQuestZoneName) { layer = IgnoreRaycastLayer };
            zone.transform.position = RoomCenter;
            var box = zone.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(RoomSize - TestQuestZoneMargin * 2f, WallHeight, RoomSize - TestQuestZoneMargin * 2f);
            box.center = Vector3.up * (WallHeight * 0.5f);
            zone.AddComponent<QuestTrigger>().Setup(quest, QuestStepType.Reach, TestQuestZoneId);
            zone.AddComponent<QuestTrigger>().Setup(quest, QuestStepType.Collect);

            BuildLootCrate(TestQuestCrateName, TestQuestCratePosition, -CrateYaw, new[] { (TestQuestItem, 1) });
        }

        static DialogueData TestDialogue(string name, params DialogueLine[] lines) =>
            QuestBuilderUtil.SaveDialogue($"{TestDialoguePrefix}{name}.asset", dialogue =>
            {
                dialogue.speakerName = TestQuestNpcSpeaker;
                dialogue.lines = lines;
            });

        /// <summary>Cube de test (layer Interactable) qui affiche un prompt et réagit à Interact.</summary>
        static void BuildTestInteractable()
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "TestInteractable";
            int layer = LayerMask.NameToLayer(InteractableLayer);
            if (layer >= 0) cube.layer = layer;
            cube.transform.position = TestCubePosition;
            cube.transform.localScale = Vector3.one * TestCubeSize;
            var interactable = cube.AddComponent<DebugInteractable>();
            var so = new SerializedObject(interactable);
            so.FindProperty("prompt").stringValue = TestCubePrompt;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Porte : racine sur la charnière (Door), Hinge qui tourne (Rigidbody cinématique), Leaf interactif.</summary>
        internal static void BuildDoor(Vector3 hingePosition)
        {
            var root = new GameObject("Door");
            root.transform.position = hingePosition;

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

        internal static void SetupLighting()
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.08f, 0.09f, 0.1f);
            RenderSettings.skybox = null;

            var lightGo = new GameObject("Dim Light");
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(0.75f, 0.8f, 0.9f);
            light.intensity = 0.3f;
            light.shadows = LightShadows.Soft;
        }

        static void BuildFloor(Transform parent, int layer)
        {
            CreateBlock("Floor", parent, layer,
                new Vector3(0f, -0.1f, 0f), new Vector3(FloorSize, 0.2f, FloorSize));
        }

        static void BuildRoom(Transform parent, int layer)
        {
            var room = CreateGroup("Room", parent, layer);
            float half = RoomSize * 0.5f + WallThickness * 0.5f;
            float outer = RoomSize + WallThickness * 2f;
            float wallY = WallHeight * 0.5f;

            CreateBlock("Wall_North", room, layer, RoomCenter + new Vector3(0f, wallY, half),
                new Vector3(outer, WallHeight, WallThickness));
            CreateBlock("Wall_West", room, layer, RoomCenter + new Vector3(-half, wallY, 0f),
                new Vector3(WallThickness, WallHeight, RoomSize));
            CreateBlock("Wall_East", room, layer, RoomCenter + new Vector3(half, wallY, 0f),
                new Vector3(WallThickness, WallHeight, RoomSize));

            // Mur sud : deux segments de part et d'autre de la porte + linteau.
            float sideWidth = (outer - DoorWidth) * 0.5f;
            float sideOffset = DoorWidth * 0.5f + sideWidth * 0.5f;
            CreateBlock("Wall_South_L", room, layer, RoomCenter + new Vector3(-sideOffset, wallY, -half),
                new Vector3(sideWidth, WallHeight, WallThickness));
            CreateBlock("Wall_South_R", room, layer, RoomCenter + new Vector3(sideOffset, wallY, -half),
                new Vector3(sideWidth, WallHeight, WallThickness));
            float lintelHeight = WallHeight - DoorHeight;
            CreateBlock("Wall_South_Lintel", room, layer,
                RoomCenter + new Vector3(0f, DoorHeight + lintelHeight * 0.5f, -half),
                new Vector3(DoorWidth, lintelHeight, WallThickness));
        }

        static void BuildCorridor(Transform parent, int layer)
        {
            var corridor = CreateGroup("Corridor", parent, layer);
            float offset = CorridorWidth * 0.5f + WallThickness * 0.5f;
            var size = new Vector3(WallThickness, WallHeight, CorridorLength);
            CreateBlock("Wall_L", corridor, layer, CorridorCenter + new Vector3(-offset, WallHeight * 0.5f, 0f), size);
            CreateBlock("Wall_R", corridor, layer, CorridorCenter + new Vector3(offset, WallHeight * 0.5f, 0f), size);
        }

        static void BuildStairsAndRamp(Transform parent, int layer)
        {
            var group = CreateGroup("StairsAndRamp", parent, layer);

            // Marches pleines depuis le sol (pas de vide sous l'escalier).
            for (int i = 0; i < StepCount; i++)
            {
                float height = StepHeight * (i + 1);
                CreateBlock($"Step_{i + 1:00}", group, layer,
                    StairsStart + new Vector3(0f, height * 0.5f, StepDepth * (i + 0.5f)),
                    new Vector3(StairsWidth, height, StepDepth));
            }

            float topHeight = StepHeight * StepCount;
            float landingStartZ = StepDepth * StepCount;
            CreateBlock("Landing", group, layer,
                StairsStart + new Vector3(0f, topHeight * 0.5f, landingStartZ + LandingDepth * 0.5f),
                new Vector3(StairsWidth, topHeight, LandingDepth));

            // Rampe : dalle inclinée de RampAngle, surface supérieure du bord du palier jusqu'au sol.
            float rad = RampAngle * Mathf.Deg2Rad;
            float run = topHeight / Mathf.Tan(rad);
            float slopeLength = topHeight / Mathf.Sin(rad);
            const float slabThickness = 0.2f;
            Quaternion rotation = Quaternion.Euler(RampAngle, 0f, 0f);
            Vector3 topMid = StairsStart + new Vector3(0f, topHeight * 0.5f, landingStartZ + LandingDepth + run * 0.5f);
            Vector3 center = topMid - rotation * Vector3.up * (slabThickness * 0.5f);
            GameObject ramp = CreateBlock("Ramp_30", group, layer, center,
                new Vector3(StairsWidth, slabThickness, slopeLength));
            ramp.transform.rotation = rotation;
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

        static Transform CreateGroup(string name, Transform parent, int layer)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        internal static GameObject CreateBlock(string name, Transform parent, int layer, Vector3 position, Vector3 size)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.layer = layer;
            go.isStatic = true;
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.localScale = size;
            return go;
        }

        internal static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            string parent = path.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
        }
    }
}

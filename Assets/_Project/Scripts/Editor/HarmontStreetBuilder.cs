using System.Collections.Generic;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Quests;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
#if HARMONT_URP
using Harmont.Core.Rendering;
using UnityEngine.Rendering;
#endif

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Scenes/Harmont_Street.unity : rue de nuit de 60 m (axe +Z, de z = -30 à +30) au kit de sol
    /// (trottoirs, bordures, caniveaux, chaussée de 4 m), façades de deux niveaux au kit de murs (portes
    /// condamnées avec marche), façade du bar, mobilier, épave, lampadaires, flaques, brouillard volumétrique
    /// plus dense, fond aveugle derrière les façades ; impasse au sud, passage au nord fermé par une porte
    /// (Gate_World, verrouillée tant que Q_Main_Act1 n'a pas commencé) qui donne sur la friche ; bâtie autour de l'origine, la rue
    /// est posée dans le monde à la fin (WorldAttachBuilder.PlaceStreet), avec le CellStreamer ; la porte du bar est une SceneExit vers Hub_BarBorscht. Contrôle à la construction : sol sans trou sur toute la rue et trajet
    /// dégagé du départ à la sortie (marches franchissables, capsule du joueur libre), porte du bar
    /// accessible depuis son point d'arrivée. Anya (Q09_TornPhoto) se tient sur la marche de la porte est ; on l'atteint du trottoir. Réexécutable.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class HarmontStreetBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Harmont Street";
        const string SceneFolder = "Assets/_Project/Scenes";
        public const string SceneName = "Harmont_Street";
        internal const string ScenePath = SceneFolder + "/" + SceneName + ".unity";
        /// <summary>Champ de test : plus relié à la rue, mais il y ramène et les tests le chargent par la liste de l'éditeur.</summary>
        const string FieldScenePath = SceneFolder + "/AnomalyField.unity";
        public const string ArrivalSpawnId = "Street_North";
        public const string BarSpawnId = "Street_Bar";
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string KitFolder = "Assets/_Project/Art/Models/Kit";
        const string PropsFolder = "Assets/_Project/Art/Models/Props";
        const string MaterialsFolder = "Assets/_Project/Art/Materials";
        const string PuddleMaterialPath = MaterialsFolder + "/Puddle.mat";
        const string NightProfilePath = "Assets/_Project/Settings/Volume_Harmont_Night.asset";
        const string FogProfilePath = "Assets/_Project/Settings/Volume_Harmont_StreetFog.asset";
        const string LitShader = "Universal Render Pipeline/Lit";
        const string EnvironmentLayer = "Environment";
        const string InteractableLayer = "Interactable";
        const int IgnoreRaycastLayer = 2;

        // Rue : pièces de 2 m le long de Z, centres impairs de -29 à 29.
        const float HalfLength = 30f;
        const float Module = 2f;
        const int Columns = (int)(HalfLength * 2f / Module);
        const float WallLine = 6f;          // axe des façades (x = ±6)
        const float WallBase = 0.25f;       // façades posées sur le trottoir
        const float StoreyHeight = 3f;
        const float RoadTop = 0.10f;
        const float SidewalkTop = 0.25f;

        /// <summary>Rangées de sol d'ouest en est : (pièce, x du centre) ; l'avant des pièces regarde la chaussée.</summary>
        static readonly (string piece, float x)[] GroundRows =
        {
            ("Sidewalk", -5f), ("Curb", -3.5f), ("Gutter", -2.5f), ("Road", -1f),
            ("Road", 1f), ("Gutter", 2.5f), ("Curb", 3.5f), ("Sidewalk", 5f),
        };

        static readonly string[] BuildingMaterials = { "Brick", "Plaster", "Concrete", "Plaster" };
        const int BuildingModules = 4;      // immeubles de 8 m
        const int WestDoorColumn = 6;       // porte condamnée côté ouest (z = -17)
        const int EastDoorColumn = 24;      // porte condamnée côté est (z = 19)
        const float DoorOpening = 1f;
        const float DoorTop = 2.2f;
        const float StepTop = 0.40f;

        // Q09 : Anya devant la porte est, à côté d'un lampadaire ; sa zone couvre le trottoir, pas le milieu de la chaussée.
        const string AnyaName = "Anya";
        const string AnyaModelPath = "Assets/_Project/Art/Models/Characters/SK_Civil_Client3.fbx"; // provisoire : pas encore de modèle à elle
        const float AnyaDoorDistance = 0.5f;
        const float AnyaZoneRadius = 2.5f;
        const float AnyaTalkDistance = 1.5f;

        // Bar : côté est, z de 2 à 8 (colonnes 16 à 18), un seul niveau (enseigne sur le toit).
        const int BarFirstColumn = 16;
        const int BarColumns = 3;
        const string BarDoorPrompt = "Entrer";
        const float BarDoorDepth = 0.1f;
        const float BarDoorRelief = 0.03f;  // dépasse du collider plein de la façade, pour être visée
        const float BarArrivalDistance = 1.2f;

        // Passage au nord : 4 m de large (chaussée), jusqu'à la porte du monde en z = 34.
        const float PassageHalfWidth = 2f;
        const float PassageEnd = 34f;
        const float PassageWallHeight = 4f;
        const float BackdropOffset = 3f;    // fond aveugle 3 m derrière les façades
        const float BackdropHeight = 7f;
        const float Thickness = 0.2f;

        /// <summary>Emprise au sol autour de l'origine : façades et fond aveugle, passage au nord.</summary>
        internal static readonly Rect Footprint = Rect.MinMaxRect(-WallLine - BackdropOffset, -HalfLength, WallLine + BackdropOffset, PassageEnd + Thickness);

        // Porte du monde, au fond du passage : ouverture au milieu du mur, battant plein, verrou du contrat.
        public const string GateName = "Gate_World";
        const string GateLockedPrompt = "Verrouillée : aucun contrat";
        const float GateHalfWidth = 0.75f;
        const float GateTop = 2.4f;
        const float GateGap = 0.05f;
        const float GateThickness = 0.06f;
        const int GateSeed = 18;
        static readonly Vector3 PassageGoal = new Vector3(0f, 0f, 32.5f);
        static readonly Vector3 ExitArrival = new Vector3(0.8f, RoadTop, 27.5f);

        static readonly Vector3 PlayerSpawn = new Vector3(0.8f, RoadTop, -27f);

        // Lampadaires : (côté -1 ouest / +1 est, z) ; mât au bord du trottoir, tête au-dessus du caniveau.
        static readonly (int side, float z)[] Lamps = { (-1, -22f), (1, -10f), (-1, 2f), (1, 15f), (-1, 26f) };
        const float LampX = 4.4f;

        // Épave le long du caniveau ouest, légèrement de travers.
        static readonly Vector3 WreckPosition = new Vector3(-2f, RoadTop, 9f);
        const float WreckYaw = 174f;

        /// <summary>Mobilier : (pièce, position au sol, cap en degrés).</summary>
        static readonly (string piece, Vector3 position, float yaw)[] Props =
        {
            ("Bench", new Vector3(-5.3f, SidewalkTop, -12f), 90f),
            ("Bin", new Vector3(-4.7f, SidewalkTop, -9.6f), 0f),
            ("Crate", new Vector3(5.4f, SidewalkTop, -20.5f), 12f),
            ("Crate", new Vector3(5.45f, SidewalkTop, -19.6f), -8f),
            ("Barrel", new Vector3(4.8f, SidewalkTop, -18.9f), 0f),
            ("Pipe", new Vector3(5.2f, SidewalkTop, -4f), -90f),
            ("Bin", new Vector3(4.7f, SidewalkTop, 9.4f), 0f),
            ("Barrel", new Vector3(-5.2f, SidewalkTop, 14f), 0f),
            ("Barrel", new Vector3(-5.35f, SidewalkTop, 14.7f), 0f),
            ("Crate", new Vector3(-5.3f, SidewalkTop, 20.8f), 30f),
            ("Bench", new Vector3(5.3f, SidewalkTop, 23f), -90f),
        };

        /// <summary>Flaques : (centre, demi-axes, cap, graine) ; posées sur la chaussée ou le trottoir.</summary>
        static readonly (Vector3 center, Vector2 radii, float yaw, int seed)[] Puddles =
        {
            (new Vector3(-0.6f, RoadTop, -24f), new Vector2(1.1f, 0.7f), 20f, 1),
            (new Vector3(1.3f, RoadTop, -15.5f), new Vector2(0.8f, 0.5f), -35f, 2),
            (new Vector3(-1.2f, RoadTop, -6f), new Vector2(1.4f, 0.9f), 75f, 3),
            (new Vector3(0.9f, RoadTop, 1.5f), new Vector2(0.9f, 0.6f), 10f, 4),
            (new Vector3(1.4f, RoadTop, 6.5f), new Vector2(1.2f, 0.6f), -60f, 5),
            (new Vector3(-0.5f, RoadTop, 13f), new Vector2(1f, 0.75f), 40f, 6),
            (new Vector3(0.6f, RoadTop, 21f), new Vector2(1.5f, 0.8f), -15f, 7),
            (new Vector3(-4.6f, SidewalkTop, -2f), new Vector2(0.6f, 0.4f), 0f, 8),
            (new Vector3(4.9f, SidewalkTop, 12f), new Vector2(0.7f, 0.45f), 50f, 9),
        };
        const int PuddleSegments = 20;
        const float PuddleLift = 0.004f;
        static readonly Color PuddleColor = new Color(0.025f, 0.028f, 0.032f);
        const float PuddleSmoothness = 0.96f;

        // Brouillard de la rue : plus dense et plus bas que les valeurs par défaut.
        const float FogDensity = 0.05f;
        const float FogBaseHeight = 0.5f;
        const float FogHeightFalloff = 0.3f;
        const float FogVolumePriority = 10f;

        // Contrôle du trajet : capsule du joueur, marche du CharacterController.
        const float PlayerRadius = 0.3f;
        const float PlayerHeight = 1.8f;
        const float MaxStep = 0.3f;
        const float PathSampleStep = 0.2f;
        const float GroundSampleStep = 0.5f;

        [MenuItem(MenuPath)]
        public static void Run()
        {
            int environmentLayer = LayerMask.NameToLayer(EnvironmentLayer);
            if (environmentLayer < 0)
            {
                Debug.LogError("[Harmont] Build Harmont Street : layer Environment manquant (Tools/Harmont/Setup Project).");
                return;
            }

            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (playerPrefab == null)
            {
                Debug.LogError($"[Harmont] Build Harmont Street : {PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Sector1Builder.ScenePath) == null)
            {
                Debug.LogError($"[Harmont] Build Harmont Street : {Sector1Builder.ScenePath} introuvable (Tools/Harmont/Build Sector 1).");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(HubBuilder.ScenePath) == null)
            {
                Debug.LogError($"[Harmont] Build Harmont Street : {HubBuilder.ScenePath} introuvable (Tools/Harmont/Build Hub).");
                return;
            }
            if (!CheckModels()) return;

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            // Prefabs écrits avant d'ouvrir la nouvelle scène.
            if (AssetDatabase.LoadAssetAtPath<GameObject>(StreetLampBuilder.PrefabPath) == null) StreetLampBuilder.Run();
            if (AssetDatabase.LoadAssetAtPath<GameObject>(BarFacadeBuilder.PrefabPath) == null) BarFacadeBuilder.Run();
            var lampPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StreetLampBuilder.PrefabPath);
            var barPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BarFacadeBuilder.PrefabPath);
            if (lampPrefab == null || barPrefab == null)
            {
                Debug.LogError("[Harmont] Build Harmont Street : prefabs StreetLamp ou BarFacade introuvables.");
                return;
            }

            TestRoomBuilder.EnsureFolder(SceneFolder);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            TestRoomBuilder.SetupLighting();

            var environment = new GameObject("Environment") { layer = environmentLayer }.transform;
            BuildGround(environment, environmentLayer);
            GameObject bar = BuildFacades(environment, environmentLayer, barPrefab);
            BuildEnds(environment, environmentLayer);
            BuildLamps(environment, environmentLayer, lampPrefab);
            BuildProps(environment, environmentLayer);
            BuildPuddles(environment, environmentLayer);
            BuildArrival();
            QuestData contract = MainQuestBuilder.SaveAct1();
            if (contract == null) return; // erreur déjà signalée
            BuildGate(contract);
            SceneExit barDoor = BuildBarDoor(bar);

            GameObject anya = BuildAnya();
            if (anya == null) return; // erreur déjà signalée

            if (!BuildVolumes()) return;

            bool walkable = CheckWalkable() & CheckBarDoor(barDoor) & CheckAnya(anya);

            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab, scene);
            player.transform.SetPositionAndRotation(PlayerSpawn, Quaternion.identity);
            TestRoomBuilder.BuildPersistentRoot(player);
            TestRoomBuilder.BuildBoltPool();

            TestRoomBuilder.AssignUniqueIds(scene); // avant la pose : les identifiants ne dépendent pas du monde
            if (!WorldAttachBuilder.PlaceStreet(scene)) return;
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                Debug.LogError($"[Harmont] Build Harmont Street : échec de l'enregistrement de {ScenePath}.");
                return;
            }

            AddToBuildScenes(ScenePath, FieldScenePath, HubBuilder.ScenePath, Sector1Builder.ScenePath);
            AssetDatabase.SaveAssets();
            if (walkable) Debug.Log($"[Harmont] Build Harmont Street : {ScenePath} généré, trajet vers la sortie dégagé, porte du bar et Anya accessibles.");
        }

        // --- Modèles ------------------------------------------------------------------------------

        static string KitPath(string kind, string piece) => $"{KitFolder}/SM_Kit{kind}_{piece}.fbx";
        static string PropPath(string piece) => $"{PropsFolder}/SM_Prop_{piece}.fbx";

        static bool CheckModels()
        {
            var paths = new List<string> { PropPath("CarWreck") };
            foreach (string p in new[] { "Road", "Sidewalk", "Curb", "Gutter", "Step" }) paths.Add(KitPath("Ground", p));
            foreach (string p in new[] { "Plain", "Window", "Door" }) paths.Add(KitPath("Wall", p));
            foreach (var prop in Props) paths.Add(PropPath(prop.piece));
            foreach (string path in paths)
            {
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) continue;
                Debug.LogError($"[Harmont] Build Harmont Street : {path} introuvable (scripts Blender/Scripts/gen_*.py).");
                return false;
            }
            return true;
        }

        static Material Surface(string name) =>
            AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/M_{name}.mat");

        /// <summary>Instance d'un modèle (colliders COL_ compris), matériau unique, statique, sur le layer donné.</summary>
        static GameObject Place(string path, Transform parent, int layer, Material material, Vector3 position, float yaw, string name = null)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
            if (name != null) go.name = name;
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = layer;
                t.gameObject.isStatic = true;
            }
            if (material != null)
                foreach (var renderer in go.GetComponentsInChildren<MeshRenderer>(true)) renderer.sharedMaterial = material;
            return go;
        }

        static Transform Group(string name, Transform parent, int layer)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        static GameObject Block(string name, Transform parent, int layer, Material material, Vector3 position, Vector3 size)
        {
            GameObject go = TestRoomBuilder.CreateBlock(name, parent, layer, position, size);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        static float ColumnZ(int column) => -HalfLength + (column + 0.5f) * Module;

        /// <summary>Cap d'une pièce dont l'avant (+Z local) regarde la chaussée depuis le côté donné.</summary>
        static float FacingStreet(float x) => x < 0f ? 90f : -90f;

        // --- Construction -------------------------------------------------------------------------

        /// <summary>Huit rangées de sol sur toute la longueur, plus la chaussée du passage nord.</summary>
        static void BuildGround(Transform parent, int layer)
        {
            var group = Group("Ground", parent, layer);
            Material asphalt = Surface("Asphalt");
            Material concrete = Surface("Concrete");
            for (int c = 0; c < Columns; c++)
            {
                float z = ColumnZ(c);
                foreach (var (piece, x) in GroundRows)
                {
                    Material material = piece is "Road" or "Gutter" ? asphalt : concrete;
                    Place(KitPath("Ground", piece), group, layer, material, new Vector3(x, 0f, z), FacingStreet(x), $"{piece}_{c}_{x:0.#}");
                }
            }

            for (float z = HalfLength + Module * 0.5f; z < PassageEnd; z += Module)
                foreach (float x in new[] { -1f, 1f })
                    Place(KitPath("Ground", "Road"), group, layer, asphalt, new Vector3(x, 0f, z), 90f, $"Road_Passage_{z:0}_{x:0}");
        }

        /// <summary>Façades de deux niveaux de part et d'autre, bar côté est, portes condamnées, fond aveugle.</summary>
        static GameObject BuildFacades(Transform parent, int layer, GameObject barPrefab)
        {
            Material wood = Surface("Wood");
            Material concrete = Surface("Concrete");
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * WallLine;
                float yaw = FacingStreet(x);
                var group = Group(side < 0 ? "Facades_West" : "Facades_East", parent, layer);
                int doorColumn = side < 0 ? WestDoorColumn : EastDoorColumn;

                for (int c = 0; c < Columns; c++)
                {
                    float z = ColumnZ(c);
                    Material material = Surface(BuildingMaterials[(c / BuildingModules + (side > 0 ? 1 : 0)) % BuildingMaterials.Length]);
                    bool bar = side > 0 && c >= BarFirstColumn && c < BarFirstColumn + BarColumns;
                    if (!bar)
                    {
                        string ground = c == doorColumn ? "Door" : (c % BuildingModules is 1 or 2 ? "Window" : "Plain");
                        Place(KitPath("Wall", ground), group, layer, material, new Vector3(x, WallBase, z), yaw, $"Wall_{c}_0");
                        string upper = c % BuildingModules == 0 ? "Plain" : "Window";
                        Place(KitPath("Wall", upper), group, layer, material, new Vector3(x, WallBase + StoreyHeight, z), yaw, $"Wall_{c}_1");
                    }

                    if (c == doorColumn)
                    {
                        // Battant condamné au milieu du mur, marche sur la rangée de trottoir devant.
                        float panelHeight = WallBase + DoorTop - StepTop;
                        Block("DoorPanel", group, layer, wood, new Vector3(x, StepTop + panelHeight * 0.5f, z),
                            new Vector3(0.06f, panelHeight, DoorOpening));
                        Place(KitPath("Ground", "Step"), group, layer, concrete, new Vector3(x - side * 0.5f, 0f, z), yaw, "Step");
                    }
                }

                Block("Backdrop", group, layer, concrete,
                    new Vector3(side * (WallLine + BackdropOffset), BackdropHeight * 0.5f, 0f),
                    new Vector3(Thickness, BackdropHeight, HalfLength * 2f));
            }

            var barInstance = (GameObject)PrefabUtility.InstantiatePrefab(barPrefab, parent);
            float barZ = ColumnZ(BarFirstColumn + BarColumns / 2);
            barInstance.transform.SetPositionAndRotation(new Vector3(WallLine, WallBase, barZ), Quaternion.Euler(0f, FacingStreet(WallLine), 0f));
            return barInstance;
        }

        /// <summary>Mur du sud (impasse), mur du nord percé du passage, passage clos jusqu'à z = 34.</summary>
        static void BuildEnds(Transform parent, int layer)
        {
            var group = Group("Ends", parent, layer);
            Material concrete = Surface("Concrete");
            Material brick = Surface("Brick");
            for (float x = -WallLine + Module * 0.5f; x < WallLine; x += Module)
            {
                for (int storey = 0; storey < 2; storey++)
                {
                    float y = storey * StoreyHeight;
                    Place(KitPath("Wall", storey == 1 ? "Window" : "Plain"), group, layer, brick,
                        new Vector3(x, y, -HalfLength), 0f, $"WallSouth_{x:0}_{storey}");
                    if (Mathf.Abs(x) > PassageHalfWidth || storey == 1)
                        Place(KitPath("Wall", "Plain"), group, layer, brick, new Vector3(x, y, HalfLength), 180f, $"WallNorth_{x:0}_{storey}");
                }
            }

            float length = PassageEnd - HalfLength;
            float midZ = (HalfLength + PassageEnd) * 0.5f;
            foreach (int side in new[] { -1, 1 })
                Block(side < 0 ? "Passage_West" : "Passage_East", group, layer, concrete,
                    new Vector3(side * (PassageHalfWidth + Thickness * 0.5f), PassageWallHeight * 0.5f, midZ),
                    new Vector3(Thickness, PassageWallHeight, length));
            // Fond du passage, ouvert au milieu pour la porte du monde.
            const float gateZ = PassageEnd + Thickness * 0.5f;
            const float cheek = PassageHalfWidth + Thickness - GateHalfWidth;
            foreach (int s in new[] { -1, 1 })
            {
                Block(s < 0 ? "Passage_End_West" : "Passage_End_East", group, layer, concrete,
                    new Vector3(s * (GateHalfWidth + cheek * 0.5f), PassageWallHeight * 0.5f, gateZ), new Vector3(cheek, PassageWallHeight, Thickness));
                // Vide entre façades et fond aveugle : visible et accessible depuis la friche.
                foreach (int end in new[] { -1, 1 })
                    Block($"Backdrop_End_{s}_{end}", group, layer, concrete,
                        new Vector3(s * (WallLine + BackdropOffset * 0.5f), BackdropHeight * 0.5f, end * HalfLength),
                        new Vector3(BackdropOffset, BackdropHeight, Thickness));
            }
            Block("Passage_End_Top", group, layer, concrete, new Vector3(0f, (GateTop + PassageWallHeight) * 0.5f, gateZ),
                new Vector3(GateHalfWidth * 2f, PassageWallHeight - GateTop, Thickness));
        }

        static void BuildLamps(Transform parent, int layer, GameObject lampPrefab)
        {
            var group = Group("StreetLamps", parent, layer);
            for (int i = 0; i < Lamps.Length; i++)
            {
                var (side, z) = Lamps[i];
                var lamp = (GameObject)PrefabUtility.InstantiatePrefab(lampPrefab, group);
                lamp.name = $"StreetLamp_{i + 1}";
                lamp.transform.SetPositionAndRotation(new Vector3(side * LampX, SidewalkTop, z),
                    Quaternion.Euler(0f, FacingStreet(side), 0f));
            }
        }

        static void BuildProps(Transform parent, int layer)
        {
            var group = Group("Props", parent, layer);
            Place(PropPath("CarWreck"), group, layer, Surface("RustedMetal"), WreckPosition, WreckYaw, "CarWreck");
            for (int i = 0; i < Props.Length; i++)
            {
                var (piece, position, yaw) = Props[i];
                string material = piece is "Crate" or "Bench" ? "Wood" : "RustedMetal";
                Place(PropPath(piece), group, layer, Surface(material), position, yaw, $"{piece}_{i + 1}");
            }
        }

        /// <summary>Flaques : disques irréguliers à graine, matériau sombre très lisse, sans collider ni ombre.</summary>
        static void BuildPuddles(Transform parent, int layer)
        {
            var group = Group("Puddles", parent, layer);
            Material material = LoadOrCreatePuddleMaterial();
            for (int i = 0; i < Puddles.Length; i++)
            {
                var (center, radii, yaw, seed) = Puddles[i];
                var go = new GameObject($"Puddle_{i + 1}") { layer = layer, isStatic = true };
                go.transform.SetParent(group, false);
                go.transform.SetPositionAndRotation(center + Vector3.up * PuddleLift, Quaternion.Euler(0f, yaw, 0f));
                go.AddComponent<MeshFilter>().sharedMesh = PuddleMesh($"Puddle_{i + 1}", radii, seed);
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        static Mesh PuddleMesh(string name, Vector2 radii, int seed)
        {
            var random = new System.Random(seed);
            var vertices = new Vector3[PuddleSegments + 1];
            var uvs = new Vector2[PuddleSegments + 1];
            var triangles = new int[PuddleSegments * 3];
            vertices[0] = Vector3.zero;
            uvs[0] = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < PuddleSegments; i++)
            {
                float angle = i * Mathf.PI * 2f / PuddleSegments;
                float wobble = 0.75f + 0.25f * (float)random.NextDouble();
                var p = new Vector2(Mathf.Cos(angle) * radii.x, Mathf.Sin(angle) * radii.y) * wobble;
                vertices[i + 1] = new Vector3(p.x, 0f, p.y);
                uvs[i + 1] = new Vector2(0.5f + p.x * 0.5f, 0.5f + p.y * 0.5f);
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = (i + 1) % PuddleSegments + 1;
                triangles[i * 3 + 2] = i + 1;
            }
            var mesh = new Mesh { name = name, vertices = vertices, uv = uvs, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Material LoadOrCreatePuddleMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(PuddleMaterialPath);
            if (material != null) return material;
            material = new Material(Shader.Find(LitShader)) { name = "Puddle" };
            material.SetColor("_BaseColor", PuddleColor);
            material.SetFloat("_Smoothness", PuddleSmoothness);
            material.SetFloat("_Metallic", 0f);
            AssetDatabase.CreateAsset(material, PuddleMaterialPath);
            return material;
        }

        /// <summary>Arrivée du champ d'anomalies, dos au passage nord.</summary>
        static void BuildArrival()
        {
            var arrival = new GameObject("Arrival_North");
            arrival.transform.SetPositionAndRotation(ExitArrival, Quaternion.Euler(0f, 180f, 0f));
            var spawn = new SerializedObject(arrival.AddComponent<SpawnPoint>());
            spawn.FindProperty("id").stringValue = ArrivalSpawnId;
            spawn.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Porte du monde au fond du passage : hors du décor, pour rester absente de la NavMesh cuite, qu'elle découpe elle-même.
        /// Fermée tant que le contrat n'est pas pris.
        /// </summary>
        static void BuildGate(QuestData contract)
        {
            const float width = (GateHalfWidth - GateGap) * 2f;
            const float height = GateTop - RoadTop - GateGap * 2f;
            var root = new GameObject(GateName);
            root.transform.position = new Vector3(-GateHalfWidth + GateGap, RoadTop, PassageEnd + Thickness * 0.5f);
            Transform hinge = new GameObject("Hinge").transform;
            hinge.SetParent(root.transform, false);
            var body = hinge.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            GameObject leaf = SurfaceMeshFactory.Create("Leaf", hinge, LayerMask.NameToLayer(InteractableLayer), Surface("CorrugatedSheet"),
                hinge.TransformPoint(new Vector3(width * 0.5f, GateGap + height * 0.5f, 0f)), new Vector3(width, height, GateThickness),
                SurfaceTurns.Half, GateSeed);
            leaf.isStatic = false;
            var obstacle = leaf.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.size = new Vector3(width, height, GateThickness);
            obstacle.carving = true;

            var so = new SerializedObject(root.AddComponent<Door>());
            so.FindProperty("hinge").objectReferenceValue = hinge;
            so.FindProperty("leaf").objectReferenceValue = leaf.GetComponent<BoxCollider>();
            so.FindProperty("requiredQuest").objectReferenceValue = contract;
            so.FindProperty("lockedPrompt").stringValue = GateLockedPrompt;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Porte au milieu de la façade du bar, vers l'entrée du bar ; arrivée sur le trottoir, dos à la porte.</summary>
        static SceneExit BuildBarDoor(GameObject bar)
        {
            Physics.SyncTransforms();
            Vector3 foot = bar.transform.position;
            float wallFace = WallLine;
            foreach (Collider wall in bar.GetComponentsInChildren<Collider>())
                if (!wall.isTrigger) wallFace = Mathf.Min(wallFace, wall.bounds.min.x);

            var go = new GameObject("SceneExit_Bar");
            int layer = LayerMask.NameToLayer(InteractableLayer);
            if (layer >= 0) go.layer = layer;
            // +Z local vers la chaussée.
            go.transform.SetPositionAndRotation(new Vector3(wallFace, foot.y, foot.z),
                Quaternion.Euler(0f, FacingStreet(WallLine), 0f));
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(DoorOpening, DoorTop, BarDoorDepth);
            box.center = new Vector3(0f, DoorTop * 0.5f, BarDoorRelief - BarDoorDepth * 0.5f);

            var arrival = new GameObject("Arrival");
            arrival.transform.SetParent(go.transform, false);
            arrival.transform.localPosition = Vector3.forward * BarArrivalDistance;
            var spawn = new SerializedObject(arrival.AddComponent<SpawnPoint>());
            spawn.FindProperty("id").stringValue = BarSpawnId;
            spawn.ApplyModifiedPropertiesWithoutUndo();

            var exit = go.AddComponent<SceneExit>();
            var so = new SerializedObject(exit);
            so.FindProperty("targetScene").stringValue = HubBuilder.SceneName;
            so.FindProperty("targetSpawnId").stringValue = HubBuilder.PlayerSpawnId;
            so.FindProperty("mode").enumValueIndex = (int)SceneExitMode.Door;
            so.FindProperty("prompt").stringValue = BarDoorPrompt;
            so.FindProperty("spawnPoint").objectReferenceValue = arrival.transform;
            so.ApplyModifiedPropertiesWithoutUndo();
            return exit;
        }

        /// <summary>Anya sur la marche de la porte est, face à la rue : dialogues de Q09 et zone de l'étape « anya ». Null s'il manque un prérequis.</summary>
        static GameObject BuildAnya()
        {
            QuestData photo = TornPhotoBuilder.Save();
            DialogueOption[] dialogues = photo != null ? TornPhotoBuilder.SaveAnya(photo) : null;
            if (dialogues == null) return null;

            // La pose sert de repère à BuildPatron ; elle ne reste pas dans la scène.
            var pose = new GameObject("Anya_Pose").transform;
            pose.SetPositionAndRotation(new Vector3(WallLine - AnyaDoorDistance, StepTop, ColumnZ(EastDoorColumn)),
                Quaternion.Euler(0f, FacingStreet(WallLine), 0f));
            GameObject anya = HubBuilder.BuildPatron(AnyaName, AnyaModelPath, pose, dialogues[0].dialogue);
            Object.DestroyImmediate(pose.gameObject);
            if (anya == null) return null;
            anya.GetComponent<DialogueNPC>().Setup(dialogues);

            var zone = new GameObject("QuestZone_Anya") { layer = IgnoreRaycastLayer };
            zone.transform.position = anya.transform.position + Vector3.up * (PlayerHeight * 0.5f);
            var door = zone.AddComponent<SphereCollider>();
            door.isTrigger = true;
            door.radius = AnyaZoneRadius;
            zone.AddComponent<QuestTrigger>().Setup(photo, QuestStepType.Reach, TornPhotoBuilder.AnyaPlaceTarget);
            return anya;
        }

        /// <summary>Volume global de nuit et volume de brouillard de la rue (profil créé si absent).</summary>
        static bool BuildVolumes()
        {
#if HARMONT_URP
            var night = AssetDatabase.LoadAssetAtPath<VolumeProfile>(NightProfilePath);
            if (night == null)
            {
                NightVolumeBuilder.Run();
                night = AssetDatabase.LoadAssetAtPath<VolumeProfile>(NightProfilePath);
            }
            if (night == null)
            {
                Debug.LogError($"[Harmont] Build Harmont Street : {NightProfilePath} introuvable.");
                return false;
            }
            var nightVolume = new GameObject("NightVolume").AddComponent<Volume>();
            nightVolume.isGlobal = true;
            nightVolume.sharedProfile = night;

            var fogVolume = new GameObject("StreetFogVolume").AddComponent<Volume>();
            fogVolume.isGlobal = true;
            fogVolume.priority = FogVolumePriority;
            fogVolume.sharedProfile = LoadOrCreateFogProfile();
            return true;
#else
            Debug.LogError("[Harmont] Build Harmont Street : le package com.unity.render-pipelines.universal est absent. Arrêt.");
            return false;
#endif
        }

#if HARMONT_URP
        static VolumeProfile LoadOrCreateFogProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(FogProfilePath);
            if (profile != null) return profile;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, FogProfilePath);
            var fog = profile.Add<VolumetricFogVolume>(true);
            fog.name = nameof(VolumetricFogVolume);
            fog.density.Override(FogDensity);
            fog.baseHeight.Override(FogBaseHeight);
            fog.heightFalloff.Override(FogHeightFalloff);
            AssetDatabase.AddObjectToAsset(fog, profile);
            EditorUtility.SetDirty(profile);
            return profile;
        }
#endif

        // --- Contrôles ----------------------------------------------------------------------------

        /// <summary>
        /// Sol sans trou entre les façades sur toute la longueur, puis trajet du départ à la sortie :
        /// marches sous la hauteur franchissable et capsule du joueur libre à chaque pas.
        /// </summary>
        static bool CheckWalkable()
        {
            Physics.SyncTransforms();
            const QueryTriggerInteraction ignore = QueryTriggerInteraction.Ignore;
            bool ok = true;

            float inner = WallLine - Thickness * 0.5f - PlayerRadius;
            for (float z = -HalfLength + PlayerRadius; z <= HalfLength - PlayerRadius; z += GroundSampleStep)
            {
                for (float x = -inner; x <= inner; x += GroundSampleStep)
                {
                    if (Physics.Raycast(new Vector3(x, 10f, z), Vector3.down, out RaycastHit hit, 20f, ~0, ignore) && hit.point.y > -0.01f)
                        continue;
                    Debug.LogError($"[Harmont] Build Harmont Street : trou dans le sol en ({x:0.0}, {z:0.0}).");
                    ok = false;
                }
            }

            Vector3 goal = PassageGoal;
            Vector3 start = PlayerSpawn;
            float distance = Vector2.Distance(new Vector2(start.x, start.z), new Vector2(goal.x, goal.z));
            float previous = float.NaN;
            for (float d = 0f; d <= distance; d += PathSampleStep)
            {
                Vector3 p = Vector3.Lerp(new Vector3(start.x, 0f, start.z), new Vector3(goal.x, 0f, goal.z), d / distance);
                if (!Physics.Raycast(p + Vector3.up * (MaxStep + 0.5f), Vector3.down, out RaycastHit ground, 2f, ~0, ignore))
                {
                    Debug.LogError($"[Harmont] Build Harmont Street : pas de sol sur le trajet en z = {p.z:0.0}.");
                    return false;
                }
                float y = ground.point.y;
                if (!float.IsNaN(previous) && Mathf.Abs(y - previous) > MaxStep)
                {
                    Debug.LogError($"[Harmont] Build Harmont Street : marche de {Mathf.Abs(y - previous):0.00} m sur le trajet en z = {p.z:0.0}.");
                    ok = false;
                }
                previous = y;

                Vector3 bottom = new Vector3(p.x, y + MaxStep + PlayerRadius + 0.02f, p.z);
                Vector3 top = new Vector3(p.x, y + PlayerHeight - PlayerRadius, p.z);
                if (Physics.CheckCapsule(bottom, top, PlayerRadius, ~0, ignore))
                {
                    Debug.LogError($"[Harmont] Build Harmont Street : trajet bloqué en z = {p.z:0.0}.");
                    ok = false;
                }
            }
            return ok;
        }

        /// <summary>Arrivée du bar : posée au sol, capsule du joueur libre, rien entre elle et la porte.</summary>
        static bool CheckBarDoor(SceneExit door)
        {
            Physics.SyncTransforms();
            const QueryTriggerInteraction ignore = QueryTriggerInteraction.Ignore;
            const float skin = 0.02f;
            Vector3 p = door.SpawnPosition;
            bool ok = true;
            if (!Physics.Raycast(p + Vector3.up, Vector3.down, out RaycastHit ground, 2f, ~0, ignore)
                || Mathf.Abs(ground.point.y - p.y) > skin)
            {
                Debug.LogError("[Harmont] Build Harmont Street : arrivée du bar hors du sol.");
                ok = false;
            }
            if (Physics.CheckCapsule(p + Vector3.up * (PlayerRadius + skin), p + Vector3.up * (PlayerHeight - PlayerRadius),
                    PlayerRadius, ~0, ignore))
            {
                Debug.LogError("[Harmont] Build Harmont Street : arrivée du bar obstruée.");
                ok = false;
            }
            if (!Physics.Raycast(p + Vector3.up * (PlayerHeight * 0.5f), -door.transform.forward, out RaycastHit hit,
                    BarArrivalDistance + 1f, ~0, ignore) || hit.collider.gameObject != door.gameObject)
            {
                Debug.LogError("[Harmont] Build Harmont Street : porte du bar masquée depuis son arrivée.");
                ok = false;
            }
            return ok;
        }

        /// <summary>Devant Anya : capsule du joueur libre sur le trottoir, rien entre elle et lui.</summary>
        static bool CheckAnya(GameObject anya)
        {
            Physics.SyncTransforms();
            const QueryTriggerInteraction ignore = QueryTriggerInteraction.Ignore;
            const float skin = 0.02f;
            Vector3 p = anya.transform.position + anya.transform.forward * AnyaTalkDistance;
            p.y = SidewalkTop;
            bool free = !Physics.CheckCapsule(p + Vector3.up * (PlayerRadius + skin), p + Vector3.up * (PlayerHeight - PlayerRadius),
                PlayerRadius, ~0, ignore);
            bool seen = Physics.Raycast(p + Vector3.up * (PlayerHeight * 0.5f), -anya.transform.forward, out RaycastHit hit,
                AnyaTalkDistance, ~0, ignore) && hit.collider.gameObject == anya;
            if (free && seen) return true;
            Debug.LogError("[Harmont] Build Harmont Street : Anya inaccessible depuis le trottoir.");
            return false;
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

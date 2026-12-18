using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
#if HARMONT_URP
using UnityEngine.Rendering;
#endif

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Scenes/Dev_Look.unity, scène de rendu : cour de 32 × 12 m en 8 travées de 4 m,
    /// une par matériau M_* (sol, mur nord et mur sud), murs est/ouest en béton, dalles de 2 × 2 m
    /// (≈ 128 texels/m), deux lampadaires au sodium ombrés, lumière de lune, joueur, GameState + HUD,
    /// BoltPool, Volume global du profil de nuit ; le brouillard volumétrique vient de la feature du
    /// Renderer (valeurs par défaut de VolumetricFogVolume). Réexécutable : écrase la scène.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class DevLookBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Dev Look";
        const string SceneFolder = "Assets/_Project/Scenes";
        const string ScenePath = SceneFolder + "/Dev_Look.unity";
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string MaterialsFolder = "Assets/_Project/Art/Materials";
        const string NightProfilePath = "Assets/_Project/Settings/Volume_Harmont_Night.asset";
        const string EnvironmentLayer = "Environment";

        /// <summary>Ordre des travées d'ouest en est (suffixes des matériaux M_).</summary>
        static readonly string[] MaterialNames =
        {
            "Concrete", "Brick", "Plaster", "Wood", "CorrugatedSheet", "RustedMetal", "Asphalt", "Earth",
        };
        const string SideWallMaterial = "Concrete";
        const string LampMaterial = "RustedMetal";

        const float Tile = 2f;          // dalle carrée : 256 px sur 2 m
        const int BayTiles = 2;         // travée de 4 m
        const int DepthTiles = 6;       // cour de 12 m
        const int WallRows = 2;         // murs de 4 m
        const float FloorThickness = 0.2f;
        const float WallThickness = 0.2f;

        static readonly Vector3 PlayerSpawn = new Vector3(0f, 0f, -3f);

        // Lampadaires : mât, potence vers le nord, tête émissive, spot vers le bas.
        static readonly Vector3[] LampPositions = { new Vector3(-6f, 0f, -1f), new Vector3(6f, 0f, -1f) };
        const float LampHeight = 4.5f;
        const float LampPoleWidth = 0.12f;
        const float LampArmLength = 1f;
        static readonly Vector3 LampHeadSize = new Vector3(0.35f, 0.12f, 0.5f);
        const string LampBulbMaterialPath = MaterialsFolder + "/StreetLampBulb.mat";
        static readonly Color LampColor = new Color(1f, 0.72f, 0.42f);
        const float LampIntensity = 20f;
        const float LampRange = 12f;
        const float LampSpotAngle = 110f;
        const float LampInnerSpotAngle = 70f;

        [MenuItem(MenuPath)]
        public static void Run()
        {
            int environmentLayer = LayerMask.NameToLayer(EnvironmentLayer);
            if (environmentLayer < 0)
            {
                Debug.LogError("[Harmont] Build Dev Look : layer Environment manquant (Tools/Harmont/Setup Project).");
                return;
            }

            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (playerPrefab == null)
            {
                Debug.LogError($"[Harmont] Build Dev Look : {PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
                return;
            }

            var materials = new Material[MaterialNames.Length];
            for (int i = 0; i < MaterialNames.Length; i++)
            {
                materials[i] = LoadSurfaceMaterial(MaterialNames[i]);
                if (materials[i] == null)
                {
                    Debug.LogError($"[Harmont] Build Dev Look : M_{MaterialNames[i]}.mat introuvable (Tools/Harmont/Build Materials).");
                    return;
                }
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            TestRoomBuilder.EnsureFolder(SceneFolder);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            TestRoomBuilder.SetupLighting();

            var environment = new GameObject("Environment") { layer = environmentLayer };
            BuildBays(environment.transform, environmentLayer, materials);
            BuildSideWalls(environment.transform, environmentLayer, LoadSurfaceMaterial(SideWallMaterial));
            BuildStreetLamps(environment.transform, environmentLayer, LoadSurfaceMaterial(LampMaterial));

            if (!BuildNightVolume()) return;

            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab, scene);
            player.transform.position = PlayerSpawn;
            TestRoomBuilder.BuildGameState(player);
            TestRoomBuilder.BuildBoltPool();

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                Debug.LogError($"[Harmont] Build Dev Look : échec de l'enregistrement de {ScenePath}.");
                return;
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[Harmont] Build Dev Look : {ScenePath} généré.");
        }

        static Material LoadSurfaceMaterial(string name) =>
            AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/M_{name}.mat");

        static float HalfWidth => MaterialNames.Length * BayTiles * Tile * 0.5f;
        static float HalfDepth => DepthTiles * Tile * 0.5f;

        /// <summary>Une travée par matériau : dalles de sol sur toute la profondeur, mur nord et mur sud.</summary>
        static void BuildBays(Transform parent, int layer, Material[] materials)
        {
            float wallZ = HalfDepth + WallThickness * 0.5f;
            for (int i = 0; i < materials.Length; i++)
            {
                var bay = CreateGroup($"Bay_{i + 1}_{MaterialNames[i]}", parent, layer);
                float bayMinX = -HalfWidth + i * BayTiles * Tile;
                for (int x = 0; x < BayTiles; x++)
                {
                    float cx = bayMinX + (x + 0.5f) * Tile;
                    for (int z = 0; z < DepthTiles; z++)
                    {
                        float cz = -HalfDepth + (z + 0.5f) * Tile;
                        Block($"Floor_{x}_{z}", bay, layer, materials[i],
                            new Vector3(cx, -FloorThickness * 0.5f, cz), new Vector3(Tile, FloorThickness, Tile));
                    }

                    for (int y = 0; y < WallRows; y++)
                    {
                        float cy = (y + 0.5f) * Tile;
                        var size = new Vector3(Tile, Tile, WallThickness);
                        Block($"WallN_{x}_{y}", bay, layer, materials[i], new Vector3(cx, cy, wallZ), size);
                        Block($"WallS_{x}_{y}", bay, layer, materials[i], new Vector3(cx, cy, -wallZ), size);
                    }
                }
            }
        }

        /// <summary>Murs est et ouest fermant la cour.</summary>
        static void BuildSideWalls(Transform parent, int layer, Material material)
        {
            var group = CreateGroup("SideWalls", parent, layer);
            float wallX = HalfWidth + WallThickness * 0.5f;
            var size = new Vector3(WallThickness, Tile, Tile);
            for (int z = 0; z < DepthTiles; z++)
            {
                float cz = -HalfDepth + (z + 0.5f) * Tile;
                for (int y = 0; y < WallRows; y++)
                {
                    float cy = (y + 0.5f) * Tile;
                    Block($"WallW_{z}_{y}", group, layer, material, new Vector3(-wallX, cy, cz), size);
                    Block($"WallE_{z}_{y}", group, layer, material, new Vector3(wallX, cy, cz), size);
                }
            }
        }

        /// <summary>Lampadaires : mât et potence métalliques, tête émissive sans ombre portée, spot ombré vers le sol.</summary>
        static void BuildStreetLamps(Transform parent, int layer, Material metal)
        {
            var group = CreateGroup("StreetLamps", parent, layer);
            Material bulb = TestRoomBuilder.LoadOrCreateMaterial(LampBulbMaterialPath, LampColor, emissive: true);

            for (int i = 0; i < LampPositions.Length; i++)
            {
                var lamp = CreateGroup($"StreetLamp_{i + 1}", group, layer);
                lamp.position = LampPositions[i];

                Block("Pole", lamp, layer, metal, new Vector3(0f, LampHeight * 0.5f, 0f),
                    new Vector3(LampPoleWidth, LampHeight, LampPoleWidth));
                Block("Arm", lamp, layer, metal, new Vector3(0f, LampHeight - LampPoleWidth * 0.5f, LampArmLength * 0.5f),
                    new Vector3(LampPoleWidth * 0.6f, LampPoleWidth * 0.6f, LampArmLength));

                var headPosition = new Vector3(0f, LampHeight - LampPoleWidth - LampHeadSize.y * 0.5f, LampArmLength);
                GameObject head = Block("Head", lamp, layer, bulb, headPosition, LampHeadSize);
                Object.DestroyImmediate(head.GetComponent<BoxCollider>());
                head.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                var lightGo = new GameObject("Light");
                lightGo.transform.SetParent(lamp, false);
                lightGo.transform.localPosition = headPosition - Vector3.up * (LampHeadSize.y * 0.5f + 0.02f);
                lightGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Spot;
                light.color = LampColor;
                light.intensity = LampIntensity;
                light.range = LampRange;
                light.spotAngle = LampSpotAngle;
                light.innerSpotAngle = LampInnerSpotAngle;
                light.shadows = LightShadows.Soft;
            }
        }

        /// <summary>Volume global du profil de nuit (créé par Build Night Volume si absent).</summary>
        static bool BuildNightVolume()
        {
#if HARMONT_URP
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(NightProfilePath);
            if (profile == null)
            {
                NightVolumeBuilder.Run();
                profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(NightProfilePath);
            }
            if (profile == null)
            {
                Debug.LogError($"[Harmont] Build Dev Look : {NightProfilePath} introuvable.");
                return false;
            }

            var volume = new GameObject("NightVolume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
            return true;
#else
            Debug.LogError("[Harmont] Build Dev Look : le package com.unity.render-pipelines.universal est absent. Arrêt.");
            return false;
#endif
        }

        static GameObject Block(string name, Transform parent, int layer, Material material, Vector3 position, Vector3 size)
        {
            GameObject go = TestRoomBuilder.CreateBlock(name, parent, layer, parent.TransformPoint(position), size);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        static Transform CreateGroup(string name, Transform parent, int layer)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(parent, false);
            return go.transform;
        }
    }
}

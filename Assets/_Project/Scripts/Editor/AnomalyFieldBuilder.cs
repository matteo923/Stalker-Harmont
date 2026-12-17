using Harmont.Anomalies;
using Harmont.Core;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Scenes/AnomalyField.unity : champ de 40 × 40 m clos, coupé par trois murets dont chaque brèche
    /// est gardée par des anomalies (4 gravités, 3 gelées, 3 cheveux d'ange). Un chemin sûr (SafePath) de 1,5 m
    /// en zigzag relie le point de contrôle du départ à la sortie (LevelExit : temps, boulons utilisés, PV) ;
    /// il est vérifié au lancement avec AnomalyRegistry.IsDangerous. Réutilise les briques de TestRoomBuilder.
    /// Réexécutable : écrase la scène ; configs et matériaux créés si absents.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class AnomalyFieldBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Field";
        const string SceneFolder = "Assets/_Project/Scenes";
        const string ScenePath = SceneFolder + "/AnomalyField.unity";
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string EnvironmentLayer = "Environment";
        const int IgnoreRaycastLayer = 2;

        const string ConfigFolder = "Assets/_Project/ScriptableObjects/Anomalies";
        const string GravityConfigPath = ConfigFolder + "/AnomalyConfig_Gravity.asset";
        const string JellyConfigPath = ConfigFolder + "/AnomalyConfig_WitchJelly.asset";
        const string AngelHairConfigPath = ConfigFolder + "/AnomalyConfig_AngelHair.asset";

        const string MaterialFolder = "Assets/_Project/Art/Materials";
        const string JellyMaterialPath = MaterialFolder + "/WitchJelly.mat";
        const string JellyShaderName = "Harmont/Anomalies/WitchJelly";
        // Matériau asset : sans référence dans la scène, le shader de particules URP serait retiré du build.
        const string SmokeMaterialPath = MaterialFolder + "/WitchJellySmoke.mat";
        const string SmokeShaderName = "Universal Render Pipeline/Particles/Unlit";
        const string SmokeTextureName = "Default-Particle.psd";
        const string ExitMaterialPath = MaterialFolder + "/Exit.mat";
        static readonly Color ExitColor = new(0.1f, 0.7f, 0.25f);

        const float FieldSize = 40f;
        const float WallHeight = 3f;
        const float WallThickness = 0.2f;
        const float BarrierHeight = 2.5f;
        const float BarrierThickness = 0.4f;

        // Murets est-ouest (z) et leur brèche (x min, x max).
        static readonly Vector3[] Barriers =
        {
            new(-8f, -10.5f, -3.5f),
            new(1f, 1.5f, 8.5f),
            new(10f, 8f, 15f)
        };

        // Volumes (taille, centre local) par type.
        const float GravityDiameter = 3f;
        static readonly Vector3 GravityVolume = new(3f, 2.5f, 3f);
        const float JellyDiameter = 2.5f;
        static readonly Vector3 JellyVolume = new(2.5f, 1.5f, 2.5f);
        static readonly Vector3 AngelHairVolume = new(2.5f, 2.5f, 2.5f);
        const float PuddleHeight = 0.01f;

        // Positions au sol (x, z) ; chaque brèche est fermée par deux anomalies de part et d'autre du chemin.
        static readonly Vector2[] Gravities = { new(-1.5f, -9f), new(-6.5f, -14f), new(1.6f, 1f), new(14.5f, 10f) };
        static readonly Vector2[] Jellies = { new(-3.9f, -8f), new(7f, 1f), new(-5f, -2f) };
        static readonly Vector2[] AngelHairs = { new(-9.25f, -8f), new(-1f, -6.5f), new(9f, 10f) };

        // Chemin sûr, du point de contrôle de départ à la sortie.
        const float SafePathWidth = 1.5f;
        static readonly Vector3[] SafePathPoints =
        {
            new(0f, 0f, -16f), new(-3f, 0f, -12f), new(-7f, 0f, -9.5f), new(-6.5f, 0f, -6f),
            new(-1f, 0f, -3f), new(5f, 0f, -1f), new(4.5f, 0f, 3.5f), new(10f, 0f, 6.5f),
            new(12f, 0f, 10f), new(12f, 0f, 14f), new(12f, 0f, 17f)
        };

        static readonly Vector3 PlayerSpawn = new(0f, 0f, -18f);
        static readonly Vector3 StartCheckpointPosition = new(0f, 0f, -16f);
        static readonly Vector3 ExitPosition = new(12f, 0f, 17.5f);
        static readonly Vector3 ExitSize = new(3f, 2.5f, 2f);
        const float ExitMarkHeight = 0.02f;
        const float ExitPostWidth = 0.15f;

        [MenuItem(MenuPath)]
        public static void Run()
        {
            int environmentLayer = LayerMask.NameToLayer(EnvironmentLayer);
            if (environmentLayer < 0)
            {
                Debug.LogError("[Harmont] Build Field : layer Environment manquant (Tools/Harmont/Setup Project).");
                return;
            }

            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (playerPrefab == null)
            {
                Debug.LogError($"[Harmont] Build Field : {PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
                return;
            }

            var jellyShader = Shader.Find(JellyShaderName);
            if (jellyShader == null)
            {
                Debug.LogError($"[Harmont] Build Field : shader {JellyShaderName} introuvable.");
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            TestRoomBuilder.EnsureFolder(SceneFolder);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            TestRoomBuilder.SetupLighting();

            var environment = new GameObject("Environment") { layer = environmentLayer };
            BuildGround(environment.transform, environmentLayer);
            BuildBarriers(environment.transform, environmentLayer);

            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab, scene);
            player.transform.position = PlayerSpawn;

            CheckpointSystem checkpoints = TestRoomBuilder.BuildGameState(player);
            TestRoomBuilder.BuildBoltPool();
            TestRoomBuilder.BuildCheckpoint(checkpoints, "Checkpoint_Start", StartCheckpointPosition);

            BuildAnomalies(jellyShader);
            BuildSafePath();
            BuildExit();

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                Debug.LogError($"[Harmont] Build Field : échec de l'enregistrement de {ScenePath}.");
                return;
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[Harmont] Build Field : {ScenePath} généré.");
        }

        /// <summary>Sol de 40 × 40 m et murs d'enceinte.</summary>
        static void BuildGround(Transform parent, int layer)
        {
            TestRoomBuilder.CreateBlock("Floor", parent, layer, new Vector3(0f, -0.1f, 0f),
                new Vector3(FieldSize, 0.2f, FieldSize));

            var walls = CreateGroup("Enclosure", parent, layer);
            float half = FieldSize * 0.5f + WallThickness * 0.5f;
            float outer = FieldSize + WallThickness * 2f;
            float y = WallHeight * 0.5f;
            TestRoomBuilder.CreateBlock("Wall_North", walls, layer, new Vector3(0f, y, half), new Vector3(outer, WallHeight, WallThickness));
            TestRoomBuilder.CreateBlock("Wall_South", walls, layer, new Vector3(0f, y, -half), new Vector3(outer, WallHeight, WallThickness));
            TestRoomBuilder.CreateBlock("Wall_East", walls, layer, new Vector3(half, y, 0f), new Vector3(WallThickness, WallHeight, FieldSize));
            TestRoomBuilder.CreateBlock("Wall_West", walls, layer, new Vector3(-half, y, 0f), new Vector3(WallThickness, WallHeight, FieldSize));
        }

        /// <summary>Murets d'un mur d'enceinte à l'autre, interrompus par leur brèche.</summary>
        static void BuildBarriers(Transform parent, int layer)
        {
            var group = CreateGroup("Barriers", parent, layer);
            float edge = FieldSize * 0.5f;
            for (int i = 0; i < Barriers.Length; i++)
            {
                Vector3 b = Barriers[i];
                float z = b.x, gapMin = b.y, gapMax = b.z;
                CreateBarrierSegment($"Barrier_{i + 1}_W", group, layer, z, -edge, gapMin);
                CreateBarrierSegment($"Barrier_{i + 1}_E", group, layer, z, gapMax, edge);
            }
        }

        static void CreateBarrierSegment(string name, Transform parent, int layer, float z, float xMin, float xMax)
        {
            TestRoomBuilder.CreateBlock(name, parent, layer,
                new Vector3((xMin + xMax) * 0.5f, BarrierHeight * 0.5f, z),
                new Vector3(xMax - xMin, BarrierHeight, BarrierThickness));
        }

        static void BuildAnomalies(Shader jellyShader)
        {
            var root = new GameObject("Anomalies");
            AnomalyConfig gravityConfig = LoadOrCreateConfig(GravityConfigPath, GravityVolume);
            AnomalyConfig jellyConfig = LoadOrCreateConfig(JellyConfigPath, JellyVolume);
            AnomalyConfig angelConfig = LoadOrCreateConfig(AngelHairConfigPath, AngelHairVolume);
            Material puddle = LoadOrCreateJellyMaterial(jellyShader);
            Material smoke = LoadOrCreateSmokeMaterial();

            for (int i = 0; i < Gravities.Length; i++)
            {
                var gravity = CreateAnomaly<GravityAnomaly>($"Gravity_{i + 1}", root.transform, Gravities[i], gravityConfig);
                SetFloat(gravity, "diameter", GravityDiameter);
            }

            for (int i = 0; i < Jellies.Length; i++)
            {
                var jelly = CreateAnomaly<WitchJellyAnomaly>($"WitchJelly_{i + 1}", root.transform, Jellies[i], jellyConfig);
                SetFloat(jelly, "diameter", JellyDiameter);
                if (smoke != null)
                {
                    var jellySo = new SerializedObject(jelly);
                    jellySo.FindProperty("smokeMaterial").objectReferenceValue = smoke;
                    jellySo.ApplyModifiedPropertiesWithoutUndo();
                }

                var plane = GameObject.CreatePrimitive(PrimitiveType.Plane); // 10 × 10 m, UV 0..1
                plane.name = "Puddle";
                plane.layer = IgnoreRaycastLayer;
                Object.DestroyImmediate(plane.GetComponent<MeshCollider>());
                plane.transform.SetParent(jelly.transform, false);
                plane.transform.localPosition = Vector3.up * PuddleHeight;
                plane.transform.localScale = Vector3.one * (JellyDiameter / 10f);
                var renderer = plane.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = puddle;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            for (int i = 0; i < AngelHairs.Length; i++)
                CreateAnomaly<AngelHairAnomaly>($"AngelHair_{i + 1}", root.transform, AngelHairs[i], angelConfig);
        }

        static T CreateAnomaly<T>(string name, Transform parent, Vector2 position, AnomalyConfig config) where T : AnomalyBase
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(position.x, 0f, position.y);
            go.AddComponent<BoxCollider>();
            var anomaly = go.AddComponent<T>();
            var so = new SerializedObject(anomaly);
            so.FindProperty("config").objectReferenceValue = config;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Volume appliqué dès l'édition (Awake ne tourne qu'en jeu).
            int layer = LayerMask.NameToLayer(config.layerName);
            if (layer >= 0) go.layer = layer;
            var box = go.GetComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = config.ClampedTriggerSize;
            box.center = config.triggerCenter;
            return anomaly;
        }

        static void SetFloat(Object target, string property, float value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(property).floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Config d'anomalie au volume posé au sol (centre à mi-hauteur), créée si absente.</summary>
        static AnomalyConfig LoadOrCreateConfig(string path, Vector3 size)
        {
            var config = AssetDatabase.LoadAssetAtPath<AnomalyConfig>(path);
            if (config != null) return config;
            TestRoomBuilder.EnsureFolder(ConfigFolder);
            config = ScriptableObject.CreateInstance<AnomalyConfig>();
            config.triggerSize = size;
            config.triggerCenter = Vector3.up * (size.y * 0.5f);
            AssetDatabase.CreateAsset(config, path);
            return config;
        }

        static Material LoadOrCreateJellyMaterial(Shader shader)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(JellyMaterialPath);
            if (material != null) return material;
            TestRoomBuilder.EnsureFolder(MaterialFolder);
            material = new Material(shader) { name = "WitchJelly" };
            AssetDatabase.CreateAsset(material, JellyMaterialPath);
            return material;
        }

        /// <summary>Fumée de dissolution : URP Particles/Unlit transparent (mélange alpha), disque doux intégré.</summary>
        static Material LoadOrCreateSmokeMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(SmokeMaterialPath);
            if (material != null) return material;
            var shader = Shader.Find(SmokeShaderName);
            if (shader == null)
            {
                Debug.LogWarning($"[Harmont] Build Field : shader {SmokeShaderName} introuvable, fumée générée au lancement.");
                return null;
            }

            TestRoomBuilder.EnsureFolder(MaterialFolder);
            material = new Material(shader) { name = "WitchJellySmoke" };
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            material.SetTexture("_BaseMap", AssetDatabase.GetBuiltinExtraResource<Texture2D>(SmokeTextureName));
            material.SetColor("_BaseColor", Color.white);
            AssetDatabase.CreateAsset(material, SmokeMaterialPath);
            return material;
        }

        static void BuildSafePath()
        {
            var path = new GameObject("SafePath").AddComponent<SafePath>();
            var so = new SerializedObject(path);
            so.FindProperty("width").floatValue = SafePathWidth;
            var points = so.FindProperty("points");
            points.arraySize = SafePathPoints.Length;
            for (int i = 0; i < SafePathPoints.Length; i++)
                points.GetArrayElementAtIndex(i).vector3Value = SafePathPoints[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Sortie : trigger LevelExit, dalle verte au sol et deux poteaux.</summary>
        static void BuildExit()
        {
            var go = new GameObject("Exit") { layer = IgnoreRaycastLayer };
            go.transform.position = ExitPosition;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = ExitSize;
            box.center = Vector3.up * (ExitSize.y * 0.5f);
            go.AddComponent<LevelExit>();

            Material material = TestRoomBuilder.LoadOrCreateMaterial(ExitMaterialPath, ExitColor, emissive: true);
            CreateVisual("Mark", go.transform, new Vector3(0f, ExitMarkHeight * 0.5f, 0f),
                new Vector3(ExitSize.x, ExitMarkHeight, ExitSize.z), material, keepCollider: false);
            float postX = ExitSize.x * 0.5f + ExitPostWidth;
            var post = new Vector3(ExitPostWidth, ExitSize.y, ExitPostWidth);
            CreateVisual("Post_W", go.transform, new Vector3(-postX, ExitSize.y * 0.5f, 0f), post, material, keepCollider: true);
            CreateVisual("Post_E", go.transform, new Vector3(postX, ExitSize.y * 0.5f, 0f), post, material, keepCollider: true);
        }

        static void CreateVisual(string name, Transform parent, Vector3 localPosition, Vector3 size, Material material, bool keepCollider)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            if (!keepCollider)
            {
                cube.layer = IgnoreRaycastLayer;
                Object.DestroyImmediate(cube.GetComponent<BoxCollider>());
            }
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = localPosition;
            cube.transform.localScale = size;
            cube.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        static Transform CreateGroup(string name, Transform parent, int layer)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(parent, false);
            return go.transform;
        }
    }
}

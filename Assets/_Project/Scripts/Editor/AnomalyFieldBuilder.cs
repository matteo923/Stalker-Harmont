using System.Collections.Generic;
using Harmont.Anomalies;
using Harmont.Core;
using Harmont.Items;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
#if HARMONT_URP
using Harmont.Core.Rendering;
using UnityEngine.Rendering;
#endif

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Scenes/AnomalyField.unity : champ de 40 × 40 m clos, coupé par trois murets dont chaque brèche
    /// est gardée par des anomalies (4 gravités, 3 gelées, 3 cheveux d'ange). Un chemin sûr (SafePath) de 1,5 m
    /// en zigzag relie le point de contrôle du départ à la sortie (LevelExit : temps, boulons utilisés, PV) ;
    /// il est vérifié au lancement avec AnomalyRegistry.IsDangerous. Près du départ, zone de retour de test vers
    /// Harmont_Street (SceneExit). Réutilise les briques de TestRoomBuilder.
    /// Habillage : matériaux rétro M_* (terre, tôle, brique) aux UV en mètres (SurfaceMeshFactory), Volume de nuit, brouillard léger
    /// (Volume_Harmont_FieldFog) qui laisse lire les indices, quelques objets et deux lampadaires ; un contrôle
    /// refuse tout objet sur le chemin, sur la sortie, sur le retour ou près d'une anomalie (indice masqué).
    /// Réexécutable : écrase la scène ; configs, matériaux et profil créés si absents.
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
        internal const string JellyShaderName = "Harmont/Anomalies/WitchJelly";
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
        // Retour de test vers la rue : contre le mur sud, à l'écart de l'arrivée du joueur et des anomalies.
        static readonly Vector3 StreetReturnPosition = new(6f, 0f, -18.75f);
        static readonly Vector3 StreetReturnSize = new(3f, 2.5f, 1.5f);
        const float ExitMarkHeight = 0.02f;
        const float ExitPostWidth = 0.15f;

        // Habillage : matériaux M_* de MaterialBuilder ; graine du décalage et de la rotation des textures.
        const string PropsFolder = "Assets/_Project/Art/Models/Props";
        const string FloorSurface = "Earth";
        const string EnclosureSurface = "CorrugatedSheet";
        const string BarrierSurface = "Brick";
        const int SurfaceSeed = 6;
        /// <summary>Budget de triangles des sols et murs du champ, tous ensemble.</summary>
        public const int MaxSurfaceTriangles = 3000;
        const string NightProfilePath = "Assets/_Project/Settings/Volume_Harmont_Night.asset";
        const string FogProfilePath = "Assets/_Project/Settings/Volume_Harmont_FieldFog.asset";
        // Brouillard plus léger que celui de la rue (0,05) : filaments, flaques et distorsions restent lisibles.
        const float FogDensity = 0.015f;
        const float FogBaseHeight = 0f;
        const float FogHeightFalloff = 0.25f;
        const float FogNoiseStrength = 0.4f;
        const float FogVolumePriority = 10f;

        /// <summary>Objets : (pièce, matériau, position au sol, cap en degrés), loin du chemin et des anomalies.</summary>
        static readonly (string piece, string surface, Vector3 position, float yaw)[] Props =
        {
            ("CarWreck", "RustedMetal", new Vector3(-14f, 0f, -15f), 30f),
            ("Crate", "Wood", new Vector3(10f, 0f, -15f), 15f),
            ("Crate", "Wood", new Vector3(10.9f, 0f, -14.3f), -10f),
            ("Barrel", "RustedMetal", new Vector3(9.3f, 0f, -13.7f), 0f),
            ("Barrel", "RustedMetal", new Vector3(-15f, 0f, -3f), 0f),
            ("Barrel", "RustedMetal", new Vector3(-15.6f, 0f, -2.3f), 0f),
            ("Pipe", "RustedMetal", new Vector3(16f, 0f, -5f), 90f),
            ("Bin", "RustedMetal", new Vector3(-12f, 0f, 6f), 0f),
            ("Crate", "Wood", new Vector3(-6f, 0f, 15f), 20f),
            ("Bench", "Wood", new Vector3(-14f, 0f, 16f), 0f),
            ("Barrel", "RustedMetal", new Vector3(17f, 0f, 4f), 0f),
        };

        /// <summary>Lampadaires (pied, cap) au départ et à la sortie ; cap -90° = tête vers -X.</summary>
        static readonly (Vector3 position, float yaw)[] Lamps =
        {
            (new Vector3(2.5f, 0f, -17.5f), -90f),
            (new Vector3(15.5f, 0f, 16f), -90f),
        };

        // Artefacts au bord des anomalies (ArtifactSpawner) : chance par anomalie et graine fixe.
        const float ArtifactChance = 0.5f;
        const int ArtifactSeed = 8;

        // Contrôle : dégagement autour du chemin (en plus de sa demi-largeur) et des volumes d'anomalies.
        const float PathClearance = 0.5f;
        const float AnomalyClearance = 1f;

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

            if (!CheckDressing()) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<GameObject>(StreetLampBuilder.PrefabPath) == null) StreetLampBuilder.Run();
            var lampPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StreetLampBuilder.PrefabPath);
            if (lampPrefab == null)
            {
                Debug.LogError($"[Harmont] Build Field : {StreetLampBuilder.PrefabPath} introuvable.");
                return;
            }
            TestRoomBuilder.EnsureFolder(SceneFolder);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            TestRoomBuilder.SetupLighting();

            var environment = new GameObject("Environment") { layer = environmentLayer };
            BuildGround(environment.transform, environmentLayer);
            BuildBarriers(environment.transform, environmentLayer);
            if (!CheckSurfaceTriangles(environment.transform)) return;

            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab, scene);
            player.transform.position = PlayerSpawn;

            // Inventaire compris : sans lui, les artefacts du champ ne peuvent pas être ramassés.
            CheckpointSystem checkpoints = TestRoomBuilder.BuildPersistentRoot(player);
            TestRoomBuilder.BuildBoltPool();
            TestRoomBuilder.BuildCheckpoint(checkpoints, "Checkpoint_Start", StartCheckpointPosition);

            BuildAnomalies(jellyShader, Gravities, Jellies, AngelHairs);
            BuildSafePath(SafePathPoints);
            BuildExit();
            BuildStreetReturn();
            if (!BuildArtifactSpawner(environmentLayer, ArtifactChance, ArtifactSeed)) return;
            BuildDressing(environment.transform, environmentLayer, lampPrefab);
            if (!BuildVolumes()) return;
            if (!CheckClearance(environment.transform)) return;

            TestRoomBuilder.AssignUniqueIds(scene);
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
            SurfaceMeshFactory.Create("Floor", parent, layer, Surface(FloorSurface), new Vector3(0f, -0.1f, 0f),
                new Vector3(FieldSize, 0.2f, FieldSize), SurfaceTurns.Quarter, SurfaceSeed);

            var walls = CreateGroup("Enclosure", parent, layer);
            Material sheet = Surface(EnclosureSurface);
            float half = FieldSize * 0.5f + WallThickness * 0.5f;
            float outer = FieldSize + WallThickness * 2f;
            float y = WallHeight * 0.5f;
            CreateWall("Wall_North", walls, layer, sheet, new Vector3(0f, y, half), new Vector3(outer, WallHeight, WallThickness));
            CreateWall("Wall_South", walls, layer, sheet, new Vector3(0f, y, -half), new Vector3(outer, WallHeight, WallThickness));
            CreateWall("Wall_East", walls, layer, sheet, new Vector3(half, y, 0f), new Vector3(WallThickness, WallHeight, FieldSize));
            CreateWall("Wall_West", walls, layer, sheet, new Vector3(-half, y, 0f), new Vector3(WallThickness, WallHeight, FieldSize));
        }

        /// <summary>Refuse un découpage trop fin (_MaxCellSize) ; à appeler avant l'habillage : l'environnement n'a que sols et murs.</summary>
        static bool CheckSurfaceTriangles(Transform environment)
        {
            int triangles = 0;
            foreach (MeshFilter filter in environment.GetComponentsInChildren<MeshFilter>())
                triangles += (int)filter.sharedMesh.GetIndexCount(0) / 3;
            if (triangles <= MaxSurfaceTriangles)
            {
                Debug.Log($"[Harmont] Build Field : {triangles} triangles pour les sols et murs (maximum {MaxSurfaceTriangles}).");
                return true;
            }
            Debug.LogError($"[Harmont] Build Field : {triangles} triangles pour les sols et murs, maximum {MaxSurfaceTriangles} (augmenter _MaxCellSize).");
            return false;
        }

        static void CreateWall(string name, Transform parent, int layer, Material material, Vector3 position, Vector3 size)
        {
            SurfaceMeshFactory.Create(name, parent, layer, material, position, size, SurfaceTurns.Half, SurfaceSeed);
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
            CreateWall(name, parent, layer, Surface(BarrierSurface),
                new Vector3((xMin + xMax) * 0.5f, BarrierHeight * 0.5f, z),
                new Vector3(xMax - xMin, BarrierHeight, BarrierThickness));
        }

        /// <summary>Groupe Anomalies : les trois types, posés au sol en (x, z), avec les configs du champ.</summary>
        internal static void BuildAnomalies(Shader jellyShader, Vector2[] gravities, Vector2[] jellies, Vector2[] angelHairs)
        {
            var root = new GameObject("Anomalies");
            AnomalyConfig gravityConfig = LoadOrCreateConfig(GravityConfigPath, GravityVolume);
            AnomalyConfig jellyConfig = LoadOrCreateConfig(JellyConfigPath, JellyVolume);
            AnomalyConfig angelConfig = LoadOrCreateConfig(AngelHairConfigPath, AngelHairVolume);
            Material puddle = LoadOrCreateJellyMaterial(jellyShader);
            Material smoke = LoadOrCreateSmokeMaterial();

            for (int i = 0; i < gravities.Length; i++)
            {
                var gravity = CreateAnomaly<GravityAnomaly>($"Gravity_{i + 1}", root.transform, gravities[i], gravityConfig);
                SetFloat(gravity, "diameter", GravityDiameter);
            }

            for (int i = 0; i < jellies.Length; i++)
            {
                var jelly = CreateAnomaly<WitchJellyAnomaly>($"WitchJelly_{i + 1}", root.transform, jellies[i], jellyConfig);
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

            for (int i = 0; i < angelHairs.Length; i++)
                CreateAnomaly<AngelHairAnomaly>($"AngelHair_{i + 1}", root.transform, angelHairs[i], angelConfig);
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

        internal static void BuildSafePath(Vector3[] route)
        {
            var path = new GameObject("SafePath").AddComponent<SafePath>();
            var so = new SerializedObject(path);
            so.FindProperty("width").floatValue = SafePathWidth;
            var points = so.FindProperty("points");
            points.arraySize = route.Length;
            for (int i = 0; i < route.Length; i++)
                points.GetArrayElementAtIndex(i).vector3Value = route[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// ArtifactSpawner : chaque config d'anomalie reçoit le prefab d'artefact de même origine
        /// (Prefabs/Artifacts, construits par Build Artifact Prefabs s'ils manquent).
        /// </summary>
        internal static bool BuildArtifactSpawner(int environmentLayer, float chance, int seed)
        {
            var byOrigin = LoadArtifactPrefabs();
            if (byOrigin.Count == 0)
            {
                ArtifactPrefabBuilder.Run();
                byOrigin = LoadArtifactPrefabs();
            }

            var configs = new (string path, ArtifactOrigin origin)[]
            {
                (GravityConfigPath, ArtifactOrigin.Gravite),
                (JellyConfigPath, ArtifactOrigin.Gelee),
                (AngelHairConfigPath, ArtifactOrigin.CheveuxDAnge),
            };
            foreach (var (_, origin) in configs)
            {
                if (byOrigin.ContainsKey(origin)) continue;
                Debug.LogError($"[Harmont] Build Field : aucun prefab d'artefact d'origine {origin} dans {ArtifactPrefabBuilder.PrefabFolder}.");
                return false;
            }

            var spawner = new GameObject("ArtifactSpawner").AddComponent<ArtifactSpawner>();
            var so = new SerializedObject(spawner);
            var entries = so.FindProperty("entries");
            entries.arraySize = configs.Length;
            for (int i = 0; i < configs.Length; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("anomalyConfig").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<AnomalyConfig>(configs[i].path);
                entry.FindPropertyRelative("prefab").objectReferenceValue = byOrigin[configs[i].origin];
            }
            so.FindProperty("chance").floatValue = chance;
            so.FindProperty("seed").intValue = seed;
            so.FindProperty("obstacleMask").intValue = 1 << environmentLayer;
            so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        static Dictionary<ArtifactOrigin, ArtifactPickup> LoadArtifactPrefabs()
        {
            var result = new Dictionary<ArtifactOrigin, ArtifactPickup>();
            if (!AssetDatabase.IsValidFolder(ArtifactPrefabBuilder.PrefabFolder)) return result;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { ArtifactPrefabBuilder.PrefabFolder }))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (go == null || !go.TryGetComponent(out ArtifactPickup pickup)) continue;
                if (go.TryGetComponent(out WorldItem item) && item.Item is ArtifactData data)
                    result.TryAdd(data.Origin, pickup);
            }
            return result;
        }

        /// <summary>Sortie du champ : LevelExit.</summary>
        static void BuildExit()
        {
            CreateExitZone("Exit", ExitPosition, ExitSize).AddComponent<LevelExit>();
        }

        /// <summary>Retour de test : zone SceneExit vers le passage nord de Harmont_Street, marquée comme la sortie.</summary>
        static void BuildStreetReturn()
        {
            var exit = CreateExitZone("SceneExit_Street", StreetReturnPosition, StreetReturnSize).AddComponent<SceneExit>();
            var so = new SerializedObject(exit);
            so.FindProperty("targetScene").stringValue = HarmontStreetBuilder.SceneName;
            so.FindProperty("targetSpawnId").stringValue = HarmontStreetBuilder.ArrivalSpawnId;
            so.FindProperty("mode").enumValueIndex = (int)SceneExitMode.Zone;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Zone trigger posée au sol, avec sa dalle verte et ses deux poteaux.</summary>
        internal static GameObject CreateExitZone(string name, Vector3 position, Vector3 size)
        {
            var go = new GameObject(name) { layer = IgnoreRaycastLayer };
            go.transform.position = position;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;
            box.center = Vector3.up * (size.y * 0.5f);

            Material material = TestRoomBuilder.LoadOrCreateMaterial(ExitMaterialPath, ExitColor, emissive: true);
            CreateVisual("Mark", go.transform, new Vector3(0f, ExitMarkHeight * 0.5f, 0f),
                new Vector3(size.x, ExitMarkHeight, size.z), material, keepCollider: false);
            float postX = size.x * 0.5f + ExitPostWidth;
            var post = new Vector3(ExitPostWidth, size.y, ExitPostWidth);
            CreateVisual("Post_W", go.transform, new Vector3(-postX, size.y * 0.5f, 0f), post, material, keepCollider: true);
            CreateVisual("Post_E", go.transform, new Vector3(postX, size.y * 0.5f, 0f), post, material, keepCollider: true);
            return go;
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

        // --- Habillage -----------------------------------------------------------------------------

        static Material Surface(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/M_{name}.mat");
        static string PropPath(string piece) => $"{PropsFolder}/SM_Prop_{piece}.fbx";

        /// <summary>Matériaux M_* (Tools/Harmont/Build Materials) et modèles des objets présents.</summary>
        static bool CheckDressing()
        {
            var surfaces = new List<string> { FloorSurface, EnclosureSurface, BarrierSurface };
            foreach (var prop in Props) surfaces.Add(prop.surface);
            foreach (string surface in surfaces)
            {
                if (Surface(surface) != null) continue;
                Debug.LogError($"[Harmont] Build Field : {MaterialFolder}/M_{surface}.mat introuvable (Tools/Harmont/Build Materials).");
                return false;
            }
            foreach (var prop in Props)
            {
                if (AssetDatabase.LoadAssetAtPath<GameObject>(PropPath(prop.piece)) != null) continue;
                Debug.LogError($"[Harmont] Build Field : {PropPath(prop.piece)} introuvable (scripts Blender/Scripts/gen_*.py).");
                return false;
            }
            return true;
        }

        /// <summary>Objets épars et lampadaires du départ et de la sortie.</summary>
        static void BuildDressing(Transform parent, int layer, GameObject lampPrefab)
        {
            var props = CreateGroup("Props", parent, layer);
            for (int i = 0; i < Props.Length; i++)
            {
                var (piece, surface, position, yaw) = Props[i];
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(PropPath(piece));
                var go = (GameObject)PrefabUtility.InstantiatePrefab(model, props);
                go.name = $"{piece}_{i + 1}";
                go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
                foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
                {
                    t.gameObject.layer = layer;
                    t.gameObject.isStatic = true;
                }
                Material material = Surface(surface);
                foreach (var renderer in go.GetComponentsInChildren<MeshRenderer>(true)) renderer.sharedMaterial = material;
            }

            var lamps = CreateGroup("StreetLamps", parent, layer);
            for (int i = 0; i < Lamps.Length; i++)
            {
                var lamp = (GameObject)PrefabUtility.InstantiatePrefab(lampPrefab, lamps);
                lamp.name = $"StreetLamp_{i + 1}";
                lamp.transform.SetPositionAndRotation(Lamps[i].position, Quaternion.Euler(0f, Lamps[i].yaw, 0f));
            }
        }

        /// <summary>
        /// Aucun objet ne gêne le chemin sûr, la sortie ni le retour vers la rue (colliders), ni ne masque un indice d'anomalie
        /// (rendu à moins de AnomalyClearance d'un volume d'anomalie).
        /// </summary>
        static bool CheckClearance(Transform environment)
        {
            Physics.SyncTransforms();
            bool ok = true;
            float pathRadius = SafePathWidth * 0.5f + PathClearance;
            var exit = new Bounds(ExitPosition + Vector3.up * (ExitSize.y * 0.5f), ExitSize);
            var streetReturn = new Bounds(StreetReturnPosition + Vector3.up * (StreetReturnSize.y * 0.5f), StreetReturnSize);
            var anomalies = new List<Bounds>();
            foreach (var anomaly in Object.FindObjectsByType<AnomalyBase>())
            {
                Bounds b = anomaly.GetComponent<BoxCollider>().bounds;
                b.Expand(AnomalyClearance * 2f);
                anomalies.Add(b);
            }

            foreach (string group in new[] { "Props", "StreetLamps" })
            {
                foreach (Transform item in environment.Find(group))
                {
                    foreach (var collider in item.GetComponentsInChildren<Collider>(true))
                    {
                        if (collider.isTrigger) continue;
                        Bounds b = collider.bounds;
                        if (!b.Intersects(exit) && !b.Intersects(streetReturn) && DistanceToPath(b) >= pathRadius) continue;
                        Debug.LogError($"[Harmont] Build Field : {item.name} gêne le chemin sûr, la sortie ou le retour vers la rue.");
                        ok = false;
                        break;
                    }
                    foreach (var renderer in item.GetComponentsInChildren<Renderer>(true))
                    {
                        Bounds r = renderer.bounds;
                        if (!anomalies.Exists(a => a.Intersects(r))) continue;
                        Debug.LogError($"[Harmont] Build Field : {item.name} masque une anomalie.");
                        ok = false;
                        break;
                    }
                }
            }
            return ok;
        }

        /// <summary>Distance horizontale entre une boîte et la ligne brisée du chemin sûr (échantillonnée tous les 10 cm).</summary>
        static float DistanceToPath(Bounds b)
        {
            float best = float.MaxValue;
            for (int i = 0; i + 1 < SafePathPoints.Length; i++)
            {
                Vector2 a = new(SafePathPoints[i].x, SafePathPoints[i].z);
                Vector2 c = new(SafePathPoints[i + 1].x, SafePathPoints[i + 1].z);
                int steps = Mathf.CeilToInt(Vector2.Distance(a, c) / 0.1f);
                for (int s = 0; s <= steps; s++)
                {
                    Vector2 p = Vector2.Lerp(a, c, s / (float)steps);
                    float dx = Mathf.Max(b.min.x - p.x, 0f, p.x - b.max.x);
                    float dz = Mathf.Max(b.min.z - p.y, 0f, p.y - b.max.z);
                    best = Mathf.Min(best, Mathf.Sqrt(dx * dx + dz * dz));
                }
            }
            return best;
        }

        /// <summary>Volume global de nuit et brouillard léger du champ (profils créés si absents).</summary>
        internal static bool BuildVolumes()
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
                Debug.LogError($"[Harmont] Build Field : {NightProfilePath} introuvable.");
                return false;
            }
            var nightVolume = new GameObject("NightVolume").AddComponent<Volume>();
            nightVolume.isGlobal = true;
            nightVolume.sharedProfile = night;

            var fogVolume = new GameObject("FieldFogVolume").AddComponent<Volume>();
            fogVolume.isGlobal = true;
            fogVolume.priority = FogVolumePriority;
            fogVolume.sharedProfile = LoadOrCreateFogProfile();
            return true;
#else
            Debug.LogError("[Harmont] Build Field : le package com.unity.render-pipelines.universal est absent. Arrêt.");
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
            fog.noiseStrength.Override(FogNoiseStrength);
            AssetDatabase.AddObjectToAsset(fog, profile);
            EditorUtility.SetDirty(profile);
            return profile;
        }
#endif

        static Transform CreateGroup(string name, Transform parent, int layer)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(parent, false);
            return go.transform;
        }
    }
}

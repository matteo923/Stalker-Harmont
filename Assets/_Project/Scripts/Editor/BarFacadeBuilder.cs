using Harmont.Places;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Prefabs/BarFacade.prefab : façade du bar (SM_BarFacade, 6 m, se pose sur la grille du
    /// kit de murs), menuiseries, vitres éclairées réfléchissantes, auvent, support d'enseigne de toit
    /// (SM_Prop_SignBracket) et enseigne néon NeonSign dont le texte vient de PlaceName_Bar
    /// (« Borscht », créé si absent ; le changer dans l'asset change l'enseigne). Lumières : 2 néons
    /// projetés, 2 lueurs de vitrine ; sonde de réflexion temps réel (vitres). Matériaux NeonTube,
    /// NeonGlow et BarWindowGlass créés si absents. Réexécutable : écrase le prefab.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class BarFacadeBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Bar Facade";
        const string PrefabFolder = "Assets/_Project/Prefabs";
        public const string PrefabPath = PrefabFolder + "/BarFacade.prefab";
        const string FacadeModelPath = "Assets/_Project/Art/Models/Facades/SM_BarFacade.fbx";
        const string BracketModelPath = "Assets/_Project/Art/Models/Props/SM_Prop_SignBracket.fbx";
        const string MaterialsFolder = "Assets/_Project/Art/Materials";
        const string PlacesFolder = "Assets/_Project/ScriptableObjects/Places";
        public const string PlaceNamePath = PlacesFolder + "/PlaceName_Bar.asset";
        public const string NeonConfigPath = PlacesFolder + "/NeonSignConfig_Bar.asset";
        const string DefaultPlaceName = "Borscht";
        const string DumpPlaceNamePath = PlacesFolder + "/PlaceName_Dump.asset";
        const string DefaultDumpPlaceName = "La décharge";
        const string EnvironmentLayer = "Environment";

        const string NeonTubeMaterialPath = MaterialsFolder + "/NeonTube.mat";
        const string NeonGlowMaterialPath = MaterialsFolder + "/NeonGlow.mat";
        const string WindowGlassMaterialPath = MaterialsFolder + "/BarWindowGlass.mat";
        const string RetroLitShader = "Harmont/RetroLit";
        const string NeonGlowShader = "Harmont/NeonGlow";
        const string LitShader = "Universal Render Pipeline/Lit";

        // Matériaux des parties de la façade (suffixe du nom d'objet → M_<nom>).
        const string WallMaterial = "Plaster";
        const string JoineryMaterial = "Wood";
        const string AwningMaterial = "CorrugatedSheet";
        const string BracketMaterial = "RustedMetal";

        const float WallHeight = 3f;
        static readonly Vector3 SignOffset = new Vector3(0f, 0.7f, 0.1f);   // devant le cadre, au milieu
        const int NeonLightCount = 2;

        // Vitres : verre lisse sur un intérieur chaud éclairé ; lumières de vitrine dans la salle (sans ombre,
        // elles éclairent le trottoir à travers le mur sans montrer leur foyer dans le brouillard).
        static readonly Color GlassBase = new Color(0.18f, 0.13f, 0.09f);
        static readonly Color GlassEmission = new Color(1f, 0.62f, 0.3f) * 1.4f;
        const float GlassSmoothness = 0.92f;
        static readonly Vector3[] WindowLightPositions = { new Vector3(-1.75f, 1.6f, -0.35f), new Vector3(1.75f, 1.6f, -0.35f) };
        static readonly Color WindowLightColor = new Color(1f, 0.68f, 0.38f);
        const float WindowLightIntensity = 1.2f;
        const float WindowLightRange = 4f;

        static readonly Vector3 ProbePosition = new Vector3(0f, 1.6f, 3f);
        static readonly Vector3 ProbeSize = new Vector3(12f, 7f, 8f);

        [MenuItem(MenuPath)]
        public static void Run()
        {
            int layer = LayerMask.NameToLayer(EnvironmentLayer);
            if (layer < 0)
            {
                Debug.LogError("[Harmont] Build Bar Facade : layer Environment manquant (Tools/Harmont/Setup Project).");
                return;
            }

            var facadeModel = AssetDatabase.LoadAssetAtPath<GameObject>(FacadeModelPath);
            var bracketModel = AssetDatabase.LoadAssetAtPath<GameObject>(BracketModelPath);
            if (facadeModel == null || bracketModel == null)
            {
                Debug.LogError("[Harmont] Build Bar Facade : modèles introuvables (Blender/Scripts/gen_bar_facade.py).");
                return;
            }

            Material wall = LoadSurfaceMaterial(WallMaterial);
            Material joinery = LoadSurfaceMaterial(JoineryMaterial);
            Material awning = LoadSurfaceMaterial(AwningMaterial);
            Material metal = LoadSurfaceMaterial(BracketMaterial);
            if (wall == null || joinery == null || awning == null || metal == null)
            {
                Debug.LogError("[Harmont] Build Bar Facade : matériaux M_* manquants (Tools/Harmont/Build Materials).");
                return;
            }

            Material tube = LoadOrCreate(NeonTubeMaterialPath, RetroLitShader, m =>
            {
                m.SetColor("_BaseColor", Color.white);
                m.SetColor("_EmissionColor", Color.white);
            });
            Material glow = LoadOrCreate(NeonGlowMaterialPath, NeonGlowShader, null);
            Material glass = LoadOrCreate(WindowGlassMaterialPath, LitShader, m =>
            {
                m.SetColor("_BaseColor", GlassBase);
                m.SetFloat("_Smoothness", GlassSmoothness);
                m.SetFloat("_Metallic", 0f);
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", GlassEmission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            });
            if (tube == null || glow == null || glass == null)
                return;

            PlaceNameData placeName = LoadOrCreatePlaceName();
            NeonSignConfig neonConfig = LoadOrCreateAsset<NeonSignConfig>(NeonConfigPath);

            TestRoomBuilder.EnsureFolder(PrefabFolder);
            var root = new GameObject("BarFacade") { layer = layer };
            try
            {
                var facade = (GameObject)PrefabUtility.InstantiatePrefab(facadeModel);
                facade.transform.SetParent(root.transform, false);
                AssignMaterial(facade.transform, "SM_BarFacade", wall);
                AssignMaterial(facade.transform, "SM_BarFacade_Joinery", joinery);
                AssignMaterial(facade.transform, "SM_BarFacade_Awning", awning);
                MeshRenderer glassRenderer = AssignMaterial(facade.transform, "SM_BarFacade_Glass", glass);
                if (glassRenderer != null) glassRenderer.shadowCastingMode = ShadowCastingMode.Off;

                var bracket = (GameObject)PrefabUtility.InstantiatePrefab(bracketModel);
                bracket.transform.SetParent(root.transform, false);
                bracket.transform.localPosition = new Vector3(0f, WallHeight, 0f);
                AssignMaterial(bracket.transform, "SM_Prop_SignBracket", metal);

                BuildNeonSign(root.transform, bracket.transform.localPosition + SignOffset, placeName, neonConfig, tube, glow);
                BuildWindowLights(root.transform);
                BuildReflectionProbe(root.transform);
                SetLayerRecursively(root, layer);

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool success);
                if (!success)
                {
                    Debug.LogError($"[Harmont] Build Bar Facade : échec de l'enregistrement de {PrefabPath}.");
                    return;
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[Harmont] Build Bar Facade : {PrefabPath} généré (enseigne « {placeName.DisplayName} »).");
        }

        static void BuildNeonSign(Transform parent, Vector3 position, PlaceNameData placeName, NeonSignConfig config,
            Material tube, Material glow)
        {
            var sign = new GameObject("NeonSign");
            sign.transform.SetParent(parent, false);
            sign.transform.localPosition = position;
            sign.AddComponent<MeshFilter>();
            var tubeRenderer = sign.AddComponent<MeshRenderer>();
            tubeRenderer.sharedMaterial = tube;
            tubeRenderer.shadowCastingMode = ShadowCastingMode.Off;

            var glowGo = new GameObject("Glow");
            glowGo.transform.SetParent(sign.transform, false);
            glowGo.AddComponent<MeshFilter>();
            var glowRenderer = glowGo.AddComponent<MeshRenderer>();
            glowRenderer.sharedMaterial = glow;
            glowRenderer.shadowCastingMode = ShadowCastingMode.Off;
            glowRenderer.receiveShadows = false;

            NeonSign.LayoutStrokes(placeName.DisplayName, config, out float width, out _);
            var lights = new Light[NeonLightCount];
            for (int i = 0; i < lights.Length; i++)
            {
                var lightGo = new GameObject($"NeonLight_{i + 1}");
                lightGo.transform.SetParent(sign.transform, false);
                lightGo.transform.localPosition = NeonSign.LightLocalPosition(i, NeonLightCount, width, config);
                lights[i] = lightGo.AddComponent<Light>();
                lights[i].type = LightType.Point;
                lights[i].shadows = LightShadows.None;
            }

            // Champs posés sans reconstruire : le mesh généré n'est pas enregistré dans le prefab.
            var neon = sign.AddComponent<NeonSign>();
            var so = new SerializedObject(neon);
            so.FindProperty("placeName").objectReferenceValue = placeName;
            so.FindProperty("config").objectReferenceValue = config;
            so.FindProperty("glowRenderer").objectReferenceValue = glowRenderer;
            SerializedProperty lightsProp = so.FindProperty("spillLights");
            lightsProp.arraySize = lights.Length;
            for (int i = 0; i < lights.Length; i++)
                lightsProp.GetArrayElementAtIndex(i).objectReferenceValue = lights[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void BuildWindowLights(Transform parent)
        {
            for (int i = 0; i < WindowLightPositions.Length; i++)
            {
                var go = new GameObject($"WindowLight_{i + 1}");
                go.transform.SetParent(parent, false);
                go.transform.localPosition = WindowLightPositions[i];
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = WindowLightColor;
                light.intensity = WindowLightIntensity;
                light.range = WindowLightRange;
                light.shadows = LightShadows.None;
            }
        }

        /// <summary>Sonde temps réel capturée au réveil : les vitres reflètent la rue teintée par le néon.</summary>
        static void BuildReflectionProbe(Transform parent)
        {
            var go = new GameObject("ReflectionProbe");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = ProbePosition;
            var probe = go.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
            probe.size = ProbeSize;
            probe.boxProjection = true;
            probe.resolution = 128;
            probe.hdr = true;
        }

        static MeshRenderer AssignMaterial(Transform root, string objectName, Material material)
        {
            Transform t = root.name == objectName ? root : FindDeep(root, objectName);
            var renderer = t != null ? t.GetComponent<MeshRenderer>() : null;
            if (renderer == null)
            {
                Debug.LogError($"[Harmont] Build Bar Facade : objet {objectName} introuvable dans le modèle.");
                return null;
            }
            renderer.sharedMaterial = material;
            return renderer;
        }

        static Transform FindDeep(Transform root, string objectName)
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                if (child.name == objectName) return child;
            return null;
        }

        static void SetLayerRecursively(GameObject go, int layer)
        {
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = layer;
        }

        static Material LoadSurfaceMaterial(string name) =>
            AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/M_{name}.mat");

        static Material LoadOrCreate(string path, string shaderName, System.Action<Material> setup)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogError($"[Harmont] Build Bar Facade : shader {shaderName} introuvable.");
                return null;
            }
            TestRoomBuilder.EnsureFolder(MaterialsFolder);
            material = new Material(shader);
            setup?.Invoke(material);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        internal static PlaceNameData LoadOrCreatePlaceName() => LoadOrCreatePlaceName(PlaceNamePath, DefaultPlaceName);

        /// <summary>Nom de la décharge (S1_IndustrialDump), affiché par les sauvegardes.</summary>
        internal static PlaceNameData LoadOrCreateDumpPlaceName() => LoadOrCreatePlaceName(DumpPlaceNamePath, DefaultDumpPlaceName);

        static PlaceNameData LoadOrCreatePlaceName(string path, string defaultName)
        {
            var data = AssetDatabase.LoadAssetAtPath<PlaceNameData>(path);
            if (data != null) return data;
            data = LoadOrCreateAsset<PlaceNameData>(path);
            var so = new SerializedObject(data);
            so.FindProperty("displayName").stringValue = defaultName;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(data);
            return data;
        }

        static T LoadOrCreateAsset<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            TestRoomBuilder.EnsureFolder(PlacesFolder);
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}

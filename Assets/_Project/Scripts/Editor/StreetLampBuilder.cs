using Harmont.Core;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Prefabs/StreetLamp.prefab : modèle SM_Prop_StreetLamp (M_RustedMetal, colliders COL_ du
    /// modèle), ampoule émissive sous la tête (StreetLampBulb.mat, sans ombre ni collider), spot sodium
    /// ombré vers le sol et LightFlicker relié à LightFlickerConfig_StreetLamp (créé si absent).
    /// Réexécutable : écrase le prefab.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class StreetLampBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Street Lamp";
        const string PrefabFolder = "Assets/_Project/Prefabs";
        public const string PrefabPath = PrefabFolder + "/StreetLamp.prefab";
        const string ModelPath = "Assets/_Project/Art/Models/Props/SM_Prop_StreetLamp.fbx";
        const string MaterialsFolder = "Assets/_Project/Art/Materials";
        const string BulbMaterialPath = MaterialsFolder + "/StreetLampBulb.mat";
        const string ConfigFolder = "Assets/_Project/ScriptableObjects/Core";
        public const string ConfigPath = ConfigFolder + "/LightFlickerConfig_StreetLamp.asset";
        const string MetalMaterial = "RustedMetal";
        const string EnvironmentLayer = "Environment";

        // Tête du modèle (gen_props_street.py) : dessous à 4,74 m, centre à 1,3 m devant le mât.
        static readonly Vector3 HeadUnderside = new Vector3(0f, 4.74f, 1.3f);
        static readonly Vector3 BulbSize = new Vector3(0.2f, 0.02f, 0.36f);

        static readonly Color LampColor = new Color(1f, 0.72f, 0.42f);
        const float LampIntensity = 20f;
        const float LampRange = 12f;
        const float LampSpotAngle = 110f;
        const float LampInnerSpotAngle = 70f;

        [MenuItem(MenuPath)]
        public static void Run()
        {
            int layer = LayerMask.NameToLayer(EnvironmentLayer);
            if (layer < 0)
            {
                Debug.LogError("[Harmont] Build Street Lamp : layer Environment manquant (Tools/Harmont/Setup Project).");
                return;
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null)
            {
                Debug.LogError("[Harmont] Build Street Lamp : modèle introuvable (Blender/Scripts/gen_props_street.py).");
                return;
            }
            var metal = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/M_{MetalMaterial}.mat");
            if (metal == null)
            {
                Debug.LogError("[Harmont] Build Street Lamp : M_RustedMetal manquant (Tools/Harmont/Build Materials).");
                return;
            }
            Material bulbMaterial = TestRoomBuilder.LoadOrCreateMaterial(BulbMaterialPath, LampColor, emissive: true);
            LightFlickerConfig config = LoadOrCreateConfig();

            TestRoomBuilder.EnsureFolder(PrefabFolder);
            var root = new GameObject("StreetLamp");
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
                instance.transform.SetParent(root.transform, false);
                foreach (var renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
                    renderer.sharedMaterial = metal;

                var bulb = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bulb.name = "Bulb";
                Object.DestroyImmediate(bulb.GetComponent<BoxCollider>());
                bulb.transform.SetParent(root.transform, false);
                bulb.transform.localPosition = HeadUnderside - Vector3.up * (BulbSize.y * 0.5f);
                bulb.transform.localScale = BulbSize;
                var bulbRenderer = bulb.GetComponent<MeshRenderer>();
                bulbRenderer.sharedMaterial = bulbMaterial;
                bulbRenderer.shadowCastingMode = ShadowCastingMode.Off;

                var lightGo = new GameObject("Spot");
                lightGo.transform.SetParent(root.transform, false);
                lightGo.transform.localPosition = HeadUnderside - Vector3.up * (BulbSize.y + 0.02f);
                lightGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Spot;
                light.color = LampColor;
                light.intensity = LampIntensity;
                light.range = LampRange;
                light.spotAngle = LampSpotAngle;
                light.innerSpotAngle = LampInnerSpotAngle;
                light.shadows = LightShadows.Soft;

                var flicker = root.AddComponent<LightFlicker>();
                var so = new SerializedObject(flicker);
                so.FindProperty("config").objectReferenceValue = config;
                SerializedProperty lights = so.FindProperty("lights");
                lights.arraySize = 1;
                lights.GetArrayElementAtIndex(0).objectReferenceValue = light;
                so.FindProperty("bulb").objectReferenceValue = bulbRenderer;
                so.ApplyModifiedPropertiesWithoutUndo();

                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    t.gameObject.layer = layer;

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool success);
                if (!success)
                {
                    Debug.LogError($"[Harmont] Build Street Lamp : échec de l'enregistrement de {PrefabPath}.");
                    return;
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[Harmont] Build Street Lamp : {PrefabPath} généré.");
        }

        static LightFlickerConfig LoadOrCreateConfig()
        {
            var config = AssetDatabase.LoadAssetAtPath<LightFlickerConfig>(ConfigPath);
            if (config != null) return config;
            TestRoomBuilder.EnsureFolder(ConfigFolder);
            config = ScriptableObject.CreateInstance<LightFlickerConfig>();
            AssetDatabase.CreateAsset(config, ConfigPath);
            return config;
        }
    }
}

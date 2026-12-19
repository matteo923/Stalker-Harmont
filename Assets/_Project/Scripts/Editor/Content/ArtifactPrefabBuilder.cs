using Harmont.Items;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Harmont.Editor
{
    /// <summary>
    /// Tools/Harmont/Build Artifact Prefabs : (ré)écrit Prefabs/Artifacts/Artifact_{Goutte,Braise,Noeud}.prefab.
    /// Racine sur le layer Interactable : WorldItem relié à l'ArtifactData, SphereCollider englobant le modèle,
    /// ArtifactPickup (lueur pulsante, bourdonnement) et AudioSource ; enfants Model (SM_Artifact_* en
    /// M_Artifact_*, Harmont/RetroLit émissif, créé si absent) et Glow (lumière ponctuelle sans ombre au centre).
    /// Réexécutable : écrase les prefabs, les matériaux existants gardent leur GUID.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class ArtifactPrefabBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Artifact Prefabs";
        public const string PrefabFolder = "Assets/_Project/Prefabs/Artifacts";
        const string ModelsFolder = "Assets/_Project/Art/Models/Artifacts";
        const string ItemsFolder = "Assets/_Project/ScriptableObjects/Items";
        const string MaterialsFolder = "Assets/_Project/Art/Materials";
        const string ShaderName = "Harmont/RetroLit";
        const string InteractableLayer = "Interactable";
        const float BaseColorFactor = 0.35f;
        const float ColliderPadding = 1.1f;

        /// <summary>Nom commun aux assets (SM_Artifact_X, M_Artifact_X, Artifact_X) et hauteur du bourdonnement.</summary>
        static readonly (string name, float humPitch)[] Artifacts =
        {
            ("Goutte", 0.7f),
            ("Braise", 1.3f),
            ("Noeud", 1.8f),
        };

        public static string PrefabPath(string name) => $"{PrefabFolder}/Artifact_{name}.prefab";

        [MenuItem(MenuPath)]
        public static void Run()
        {
            int layer = LayerMask.NameToLayer(InteractableLayer);
            if (layer < 0)
            {
                Debug.LogError("[Harmont] Build Artifact Prefabs : layer Interactable manquant (Tools/Harmont/Setup Project).");
                return;
            }
            Shader shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                Debug.LogError($"[Harmont] Build Artifact Prefabs : shader {ShaderName} introuvable.");
                return;
            }

            TestRoomBuilder.EnsureFolder(PrefabFolder);
            int built = 0;
            foreach (var (name, humPitch) in Artifacts)
                if (Build(name, humPitch, layer, shader)) built++;

            AssetDatabase.SaveAssets();
            Debug.Log($"[Harmont] Build Artifact Prefabs : {built}/{Artifacts.Length} prefabs générés dans {PrefabFolder}.");
        }

        static bool Build(string name, float humPitch, int layer, Shader shader)
        {
            var data = AssetDatabase.LoadAssetAtPath<ArtifactData>($"{ItemsFolder}/Artifact_{name}.asset");
            if (data == null)
            {
                Debug.LogError($"[Harmont] Build Artifact Prefabs : Artifact_{name} introuvable (Tools/Harmont/Build Items).");
                return false;
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsFolder}/SM_Artifact_{name}.fbx");
            if (model == null)
            {
                Debug.LogError($"[Harmont] Build Artifact Prefabs : SM_Artifact_{name}.fbx introuvable (Blender/Scripts/gen_artifacts.py).");
                return false;
            }
            Material material = LoadOrUpdateMaterial($"{MaterialsFolder}/M_Artifact_{name}.mat", data.GlowColor, shader);

            var root = new GameObject($"Artifact_{name}");
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
                instance.name = "Model";
                instance.transform.SetParent(root.transform, false);
                var renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
                var bounds = new Bounds(Vector3.zero, Vector3.zero);
                bool hasBounds = false;
                foreach (var renderer in renderers)
                {
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    if (hasBounds) bounds.Encapsulate(renderer.bounds);
                    else { bounds = renderer.bounds; hasBounds = true; }
                }

                var collider = root.AddComponent<SphereCollider>();
                collider.center = bounds.center;
                collider.radius = Mathf.Max(0.05f, bounds.extents.magnitude * ColliderPadding);

                var lightGo = new GameObject("Glow");
                lightGo.transform.SetParent(root.transform, false);
                lightGo.transform.localPosition = bounds.center;
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Point;
                light.shadows = LightShadows.None;
                light.range = data.GlowRange;

                var worldItem = root.AddComponent<WorldItem>();
                var itemSo = new SerializedObject(worldItem);
                itemSo.FindProperty("item").objectReferenceValue = data;
                itemSo.FindProperty("amount").intValue = 1;
                itemSo.ApplyModifiedPropertiesWithoutUndo();

                var audio = root.AddComponent<AudioSource>();
                audio.playOnAwake = false;
                audio.loop = true;
                audio.spatialBlend = 1f;

                var pickup = root.AddComponent<ArtifactPickup>();
                var so = new SerializedObject(pickup);
                so.FindProperty("glowLight").objectReferenceValue = light;
                SerializedProperty glowRenderers = so.FindProperty("glowRenderers");
                glowRenderers.arraySize = renderers.Length;
                for (int i = 0; i < renderers.Length; i++)
                    glowRenderers.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
                so.FindProperty("humSource").objectReferenceValue = audio;
                so.FindProperty("humPitch").floatValue = humPitch;
                so.ApplyModifiedPropertiesWithoutUndo();

                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    t.gameObject.layer = layer;

                string path = PrefabPath(name);
                PrefabUtility.SaveAsPrefabAsset(root, path, out bool success);
                if (!success)
                {
                    Debug.LogError($"[Harmont] Build Artifact Prefabs : échec de l'enregistrement de {path}.");
                    return false;
                }
                return true;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>Matériau RetroLit : base sombre de la teinte, émission HDR de l'artefact (pulsée à l'exécution).</summary>
        static Material LoadOrUpdateMaterial(string path, Color glow, Shader shader)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = material == null;
            if (created) material = new Material(shader);
            else material.shader = shader;

            float max = Mathf.Max(glow.r, Mathf.Max(glow.g, glow.b));
            Color tint = max > 1e-4f ? glow / max : Color.white;
            material.SetColor("_BaseColor", new Color(tint.r * BaseColorFactor, tint.g * BaseColorFactor, tint.b * BaseColorFactor, 1f));
            material.SetColor("_EmissionColor", glow);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;

            if (created)
            {
                TestRoomBuilder.EnsureFolder(MaterialsFolder);
                AssetDatabase.CreateAsset(material, path);
            }
            else EditorUtility.SetDirty(material);
            return material;
        }
    }
}

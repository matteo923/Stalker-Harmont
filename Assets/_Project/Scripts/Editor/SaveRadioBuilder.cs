using Harmont.Save;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Prefabs/SaveRadio.prefab : vieux poste radio de sauvegarde (SaveTerminalInteractable) en volumes
    /// simples, layer Interactable, origine sous le poste, façade vers +Z. Coffre M_Wood, cadran ambré émissif,
    /// toile de haut-parleur, boutons, poignée et antenne M_RustedMetal ; un seul BoxCollider sur le coffre.
    /// Réexécutable : écrase le prefab.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class SaveRadioBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Save Radio";
        const string LogPrefix = "[Harmont] Build Save Radio : ";
        const string PrefabFolder = "Assets/_Project/Prefabs";
        public const string PrefabPath = PrefabFolder + "/SaveRadio.prefab";
        const string MaterialsFolder = "Assets/_Project/Art/Materials";
        const string RetroLitShader = "Harmont/RetroLit";
        const string InteractableLayer = "Interactable";

        static readonly Vector3 CaseSize = new Vector3(0.42f, 0.25f, 0.18f);
        const float FootHeight = 0.015f;
        static readonly Color DialColor = new Color(1f, 0.62f, 0.25f);
        static readonly Color ClothColor = new Color(0.09f, 0.07f, 0.05f);
        const float DialEmission = 1.5f;
        const float SoundRange = 8f;

        [MenuItem(MenuPath)]
        public static void Run() => Build();

        /// <summary>(Ré)écrit le prefab ; null, erreur signalée, s'il manque un prérequis.</summary>
        public static GameObject Build()
        {
            int layer = LayerMask.NameToLayer(InteractableLayer);
            var wood = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/M_Wood.mat");
            var metal = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/M_RustedMetal.mat");
            if (layer < 0 || wood == null || metal == null)
            {
                Debug.LogError(LogPrefix + "layer Interactable (Setup Project), M_Wood ou M_RustedMetal (Build Materials) manquant.");
                return null;
            }
            Material dial = LoadOrCreate("SaveRadioDial", DialColor, DialEmission);
            Material cloth = LoadOrCreate("SaveRadioCloth", ClothColor, 0f);

            TestRoomBuilder.EnsureFolder(PrefabFolder);
            var root = new GameObject("SaveRadio");
            try
            {
                float middle = FootHeight + CaseSize.y * 0.5f;
                float front = CaseSize.z * 0.5f;
                float top = FootHeight + CaseSize.y;
                Transform Part(string name, PrimitiveType type, Material material, Vector3 position, Vector3 scale)
                {
                    GameObject go = GameObject.CreatePrimitive(type);
                    Object.DestroyImmediate(go.GetComponent<Collider>());
                    go.name = name;
                    go.transform.SetParent(root.transform, false);
                    go.transform.localPosition = position;
                    go.transform.localScale = scale;
                    var renderer = go.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    if (material == dial) renderer.shadowCastingMode = ShadowCastingMode.Off;
                    return go.transform;
                }

                Part("Case", PrimitiveType.Cube, wood, Vector3.up * middle, CaseSize);
                Part("Feet", PrimitiveType.Cube, metal, Vector3.up * (FootHeight * 0.5f),
                    new Vector3(CaseSize.x - 0.06f, FootHeight, CaseSize.z - 0.05f));
                // Vu de face, +X est à gauche : haut-parleur à gauche, cadran et boutons à droite.
                Part("Speaker", PrimitiveType.Cube, cloth, new Vector3(0.095f, middle, front), new Vector3(0.18f, 0.19f, 0.008f));
                for (int i = 0; i < 5; i++)
                    Part($"Slat_{i + 1}", PrimitiveType.Cube, wood, new Vector3(0.095f, middle + (i - 2) * 0.036f, front + 0.005f),
                        new Vector3(0.18f, 0.008f, 0.01f));
                Part("DialFrame", PrimitiveType.Cube, metal, new Vector3(-0.1f, middle + 0.045f, front), new Vector3(0.17f, 0.09f, 0.01f));
                Part("Dial", PrimitiveType.Cube, dial, new Vector3(-0.1f, middle + 0.045f, front + 0.003f), new Vector3(0.15f, 0.07f, 0.01f));
                Part("Needle", PrimitiveType.Cube, cloth, new Vector3(-0.075f, middle + 0.045f, front + 0.008f), new Vector3(0.004f, 0.06f, 0.004f));
                foreach (float x in new[] { -0.05f, -0.15f })
                    // Le cylindre de Unity fait 2 m de haut : échelle Y = demi-hauteur.
                    Part(x > -0.1f ? "Knob_Volume" : "Knob_Tuning", PrimitiveType.Cylinder, metal,
                        new Vector3(x, middle - 0.055f, front + 0.012f), new Vector3(0.045f, 0.012f, 0.045f))
                        .localRotation = Quaternion.Euler(90f, 0f, 0f);
                foreach (int side in new[] { -1, 1 })
                    Part(side < 0 ? "HandlePost_R" : "HandlePost_L", PrimitiveType.Cube, metal,
                        new Vector3(side * 0.12f, top + 0.015f, 0f), new Vector3(0.012f, 0.03f, 0.02f));
                Part("Handle", PrimitiveType.Cube, metal, Vector3.up * (top + 0.034f), new Vector3(0.252f, 0.01f, 0.024f));
                Quaternion tilt = Quaternion.Euler(0f, 0f, 20f);
                const float antennaHalf = 0.17f;
                Part("Antenna", PrimitiveType.Cylinder, metal,
                    new Vector3(0.18f, top, -0.06f) + tilt * Vector3.up * antennaHalf,
                    new Vector3(0.006f, antennaHalf, 0.006f)).localRotation = tilt;

                var body = root.AddComponent<BoxCollider>();
                body.center = Vector3.up * (top * 0.5f);
                body.size = new Vector3(CaseSize.x, top, CaseSize.z);

                var audio = root.AddComponent<AudioSource>();
                audio.playOnAwake = false;
                audio.spatialBlend = 1f;
                audio.maxDistance = SoundRange;

                var so = new SerializedObject(root.AddComponent<SaveTerminalInteractable>());
                so.FindProperty("source").objectReferenceValue = audio;
                so.ApplyModifiedPropertiesWithoutUndo();

                foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;

                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool success);
                if (!success)
                {
                    Debug.LogError(LogPrefix + $"échec de l'enregistrement de {PrefabPath}.");
                    return null;
                }
                Debug.Log(LogPrefix + $"{PrefabPath} généré.");
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static Material LoadOrCreate(string name, Color color, float emission)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find(RetroLitShader));
            material.SetColor("_BaseColor", color);
            material.SetColor("_EmissionColor", color * emission);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}

using Harmont.Combat;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Harmont.Editor
{
    /// <summary>
    /// Tools/Harmont/Build Shot Effects : crée ou met à jour les matériaux des effets de tir (Art/Materials :
    /// M_MuzzleFlash et M_ImpactSpark en Particles/Unlit additif, M_BulletHole en Unlit transparent à texture de
    /// trou dessinée par code, en sous-asset) et ScriptableObjects/Combat/ShotEffectsConfig (créé si absent,
    /// réglages conservés, matériaux réassignés). Réexécutable : les GUID sont conservés.
    /// </summary>
    public static class ShotEffectsBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Shot Effects";
        const string MaterialsFolder = "Assets/_Project/Art/Materials";
        const string ConfigFolder = "Assets/_Project/ScriptableObjects/Combat";
        public const string ConfigPath = ConfigFolder + "/ShotEffectsConfig.asset";
        const string ParticleShaderName = "Universal Render Pipeline/Particles/Unlit";
        const string UnlitShaderName = "Universal Render Pipeline/Unlit";
        const string ParticleTextureName = "Default-Particle.psd";
        const int HoleTextureSize = 64;
        const int DecalQueueOffset = -50;

        [MenuItem(MenuPath)]
        public static void Run()
        {
            var config = Build();
            if (config != null) Debug.Log($"[Harmont] Build Shot Effects : {ConfigPath} et matériaux à jour.");
        }

        /// <summary>Crée ou met à jour matériaux et config ; renvoie la config (null si un shader manque).</summary>
        public static ShotEffectsConfig Build()
        {
            var particleShader = Shader.Find(ParticleShaderName);
            var unlitShader = Shader.Find(UnlitShaderName);
            if (particleShader == null || unlitShader == null)
            {
                Debug.LogError($"[Harmont] Build Shot Effects : shader {ParticleShaderName} ou {UnlitShaderName} introuvable.");
                return null;
            }

            TestRoomBuilder.EnsureFolder(MaterialsFolder);
            TestRoomBuilder.EnsureFolder(ConfigFolder);
            var particleTexture = AssetDatabase.GetBuiltinExtraResource<Texture2D>(ParticleTextureName);

            var flash = LoadOrCreateMaterial("M_MuzzleFlash", particleShader);
            SetAdditive(flash, particleTexture);
            var spark = LoadOrCreateMaterial("M_ImpactSpark", particleShader);
            SetAdditive(spark, particleTexture);
            var hole = LoadOrCreateMaterial("M_BulletHole", unlitShader);
            SetAlphaBlend(hole, BuildHoleTexture(hole));

            var casing = LoadOrCreateMaterial("M_Casing", Shader.Find("Universal Render Pipeline/Lit"));
            casing.SetColor("_BaseColor", new Color(0.86f, 0.62f, 0.26f));
            casing.SetFloat("_Metallic", 0.6f);
            casing.SetFloat("_Smoothness", 0.6f);

            var config = AssetDatabase.LoadAssetAtPath<ShotEffectsConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<ShotEffectsConfig>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }
            config.flashMaterial = flash;
            config.sparkMaterial = spark;
            config.decalMaterial = hole;
            if (config.casingMaterial == null)
                config.casingSurfaces = LayerMask.GetMask("Default", "Environment", "Interactable");
            config.casingMaterial = casing;
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            return config;
        }

        static Material LoadOrCreateMaterial(string name, Shader shader)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
            }
            return material;
        }

        /// <summary>Transparent additif, teinte blanche (la couleur vient des particules).</summary>
        static void SetAdditive(Material material, Texture texture)
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 2f); // Additive
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.One);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(material);
        }

        /// <summary>Transparent en mélange alpha, rendu juste après l'opaque (avant les autres transparents).</summary>
        static void SetAlphaBlend(Material material, Texture texture)
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f); // Alpha
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            // URP recalcule la file à l'import (Transparent + _QueueOffset) : sans lui, elle revient à 3000.
            material.SetFloat("_QueueOffset", DecalQueueOffset);
            material.renderQueue = (int)RenderQueue.Transparent + DecalQueueOffset;
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(material);
        }

        /// <summary>Trou de balle : cœur noir, collerette sombre irrégulière, bord fondu ; sous-asset du matériau.</summary>
        static Texture2D BuildHoleTexture(Material owner)
        {
            string path = AssetDatabase.GetAssetPath(owner);
            Texture2D texture = null;
            foreach (var sub in AssetDatabase.LoadAllAssetRepresentationsAtPath(path))
                if (sub is Texture2D t) { texture = t; break; }
            if (texture == null)
            {
                texture = new Texture2D(HoleTextureSize, HoleTextureSize, TextureFormat.RGBA32, false);
                AssetDatabase.AddObjectToAsset(texture, path);
            }
            else if (texture.width != HoleTextureSize || texture.height != HoleTextureSize)
            {
                texture.Reinitialize(HoleTextureSize, HoleTextureSize, TextureFormat.RGBA32, false);
            }
            texture.name = "T_BulletHole";
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;

            var pixels = new Color32[HoleTextureSize * HoleTextureSize];
            float half = HoleTextureSize * 0.5f;
            for (int y = 0; y < HoleTextureSize; y++)
            for (int x = 0; x < HoleTextureSize; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float angle = Mathf.Atan2(dy, dx);
                // Collerette irrégulière : rayon modulé par quelques harmoniques fixes.
                float rim = 0.75f + 0.12f * Mathf.Sin(angle * 5f) + 0.08f * Mathf.Sin(angle * 11f + 1.3f);
                float alpha;
                byte shade;
                if (r < 0.28f) { alpha = 1f; shade = 8; }
                else if (r < rim) { alpha = Mathf.Lerp(0.9f, 0.35f, (r - 0.28f) / (rim - 0.28f)); shade = 34; }
                else { alpha = Mathf.Clamp01(0.35f * (1f - (r - rim) / 0.15f)); shade = 40; }
                pixels[y * HoleTextureSize + x] = new Color32(shade, (byte)(shade * 0.95f), (byte)(shade * 0.9f),
                    (byte)Mathf.RoundToInt(alpha * 255f));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            EditorUtility.SetDirty(texture);
            return texture;
        }
    }
}

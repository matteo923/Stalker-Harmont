using System.IO;
using Harmont.Combat;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Harmont.Editor
{
    /// <summary>
    /// Tools/Harmont/Build Blood (appelé aussi par Build Player et Build NPC Stalker) : dessine par code les textures du
    /// sang (Art/Textures/T_Blood*), crée ou met à jour leurs matériaux (décalques URP et gouttes éclairées) et
    /// ScriptableObjects/Combat/BloodConfig (réglages conservés). Les décalques demandent la feature Decal du Renderer
    /// (Setup URP). Réexécutable : les GUID sont conservés.
    /// </summary>
    public static class BloodBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Blood";
        const string TexturesFolder = "Assets/_Project/Art/Textures";
        const string MaterialsFolder = "Assets/_Project/Art/Materials";
        const string ConfigFolder = "Assets/_Project/ScriptableObjects/Combat";
        public const string ConfigPath = ConfigFolder + "/BloodConfig.asset";
        const string DecalShaderPath = "Packages/com.unity.render-pipelines.universal/Shaders/Decal.shadergraph";
        const string ParticleShaderName = "Universal Render Pipeline/Particles/Simple Lit";
        const int Size = 256;
        const int SplatVariants = 4;

        static Color32 Fresh => new(92, 6, 6, 255);
        static Color32 Dark => new(38, 3, 4, 255);

        [MenuItem(MenuPath)]
        public static void Run()
        {
            if (Build() != null) Debug.Log($"[Harmont] Build Blood : {ConfigPath}, textures et matériaux à jour.");
        }

        /// <summary>Crée ou met à jour textures, matériaux et réglages ; null si un shader manque.</summary>
        public static BloodConfig Build()
        {
            var decalShader = AssetDatabase.LoadAssetAtPath<Shader>(DecalShaderPath);
            Shader particleShader = Shader.Find(ParticleShaderName);
            if (decalShader == null || particleShader == null)
            {
                Debug.LogError($"[Harmont] Build Blood : shader {DecalShaderPath} ou {ParticleShaderName} introuvable.");
                return null;
            }
            TestRoomBuilder.EnsureFolder(TexturesFolder);
            TestRoomBuilder.EnsureFolder(MaterialsFolder);
            TestRoomBuilder.EnsureFolder(ConfigFolder);

            var splats = new Material[SplatVariants];
            for (int i = 0; i < SplatVariants; i++)
                splats[i] = Decal($"M_BloodSplat_{i}", decalShader, Draw($"T_BloodSplat_{i}", SplatField(100 + i)));
            Material stain = Decal("M_BloodStain", decalShader, Draw("T_BloodStain", BlotField(7, 0.45f, 0.5f)));
            Material pool = Decal("M_BloodPool", decalShader, Draw("T_BloodPool", BlotField(21, 0.3f, 0.12f)));

            Material spray = LoadOrCreate("M_BloodSpray", particleShader);
            spray.SetColor("_BaseColor", new Color(0.32f, 0.008f, 0.008f));
            // Goutte ronde, en mélange alpha.
            spray.SetTexture("_BaseMap", AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd"));
            spray.SetFloat("_Surface", 1f);
            spray.SetFloat("_Blend", 0f);
            spray.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            spray.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            spray.SetFloat("_ZWrite", 0f);
            spray.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            spray.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(spray);

            var config = AssetDatabase.LoadAssetAtPath<BloodConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<BloodConfig>();
                config.surfaces = LayerMask.GetMask("Default", "Environment", "Interactable");
                AssetDatabase.CreateAsset(config, ConfigPath);
            }
            config.splatMaterials = splats;
            config.stainMaterial = stain;
            config.poolMaterial = pool;
            config.sprayMaterial = spray;
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            return config;
        }

        static Material LoadOrCreate(string name, Shader shader)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader) material.shader = shader;
            return material;
        }

        static Material Decal(string name, Shader shader, Texture2D texture)
        {
            Material material = LoadOrCreate(name, shader);
            material.SetTexture("Base_Map", texture);
            material.SetFloat("Normal_Blend", 0f);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>PNG tiré d'une densité (0 : rien, 1 : épais) ; réécrit seulement s'il change.</summary>
        static Texture2D Draw(string name, float[] density)
        {
            string path = $"{TexturesFolder}/{name}.png";
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            var pixels = new Color32[Size * Size];
            for (int i = 0; i < pixels.Length; i++)
            {
                float d = Mathf.Clamp01(density[i]);
                Color32 color = Color32.Lerp(Fresh, Dark, d); // épais : plus sombre
                color.a = (byte)Mathf.RoundToInt(Mathf.Clamp01(d * 2.2f) * 242f);
                pixels[i] = color;
            }
            texture.SetPixels32(pixels);
            byte[] png = texture.EncodeToPNG();
            Object.DestroyImmediate(texture);
            if (!File.Exists(path) || !System.MemoryExtensions.SequenceEqual<byte>(File.ReadAllBytes(path), png))
            {
                File.WriteAllBytes(path, png);
                AssetDatabase.ImportAsset(path);
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Éclaboussure : amas de taches au centre, gouttelettes étirées projetées autour.</summary>
        static float[] SplatField(int seed)
        {
            var random = new System.Random(seed);
            float Next(float min, float max) => min + (float)random.NextDouble() * (max - min);
            var field = new float[Size * Size];
            for (int i = 0; i < 9; i++) // amas
                Drop(field, new Vector2(Next(-0.2f, 0.2f), Next(-0.2f, 0.2f)), Next(0.06f, 0.17f), Next(0f, 6.28f), Next(1f, 1.5f));
            for (int i = 0; i < 70; i++) // projections, plus fines en s'éloignant
            {
                float angle = Next(0f, 6.28f), distance = Mathf.Lerp(0.2f, 0.85f, Mathf.Pow(Next(0f, 1f), 1.3f));
                Drop(field, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance,
                    Next(0.012f, 0.05f) * (1.25f - distance), angle, Next(1f, 3f));
            }
            return field;
        }

        /// <summary>Goutte elliptique au bord irrégulier ; coordonnées de -1 à 1.</summary>
        static void Drop(float[] field, Vector2 center, float radius, float angle, float stretch)
        {
            float cos = Mathf.Cos(angle), sin = Mathf.Sin(angle), reach = radius * stretch * 1.5f + 0.02f;
            int fromX = ToPixel(center.x - reach), toX = ToPixel(center.x + reach);
            int fromY = ToPixel(center.y - reach), toY = ToPixel(center.y + reach);
            for (int y = fromY; y <= toY; y++)
                for (int x = fromX; x <= toX; x++)
                {
                    var p = new Vector2((x + 0.5f) / Size * 2f - 1f, (y + 0.5f) / Size * 2f - 1f);
                    float noise = Mathf.PerlinNoise(p.x * 9f + 40f, p.y * 9f + 40f) - 0.5f;
                    p -= center;
                    float along = (p.x * cos + p.y * sin) / stretch, across = -p.x * sin + p.y * cos;
                    float inside = 1f - Mathf.Sqrt(along * along + across * across) / radius + noise * 0.7f;
                    int index = y * Size + x;
                    field[index] = Mathf.Max(field[index], Mathf.Clamp01(inside * 2.5f) * 0.9f);
                }
        }

        static int ToPixel(float value) => Mathf.Clamp(Mathf.FloorToInt((value + 1f) * 0.5f * Size), 1, Size - 2);

        /// <summary>Tache pleine au contour lobé ; <paramref name="soft"/> : largeur du bord, net (flaque) ou diffus (tissu).</summary>
        static float[] BlotField(int seed, float lobes, float soft)
        {
            var field = new float[Size * Size];
            for (int y = 1; y < Size - 1; y++)
                for (int x = 1; x < Size - 1; x++)
                {
                    var p = new Vector2((x + 0.5f) / Size * 2f - 1f, (y + 0.5f) / Size * 2f - 1f);
                    float wide = Mathf.PerlinNoise(p.x * 1.8f + seed, p.y * 1.8f + seed) - 0.5f;
                    float fine = Mathf.PerlinNoise(p.x * 7f + seed * 2f, p.y * 7f + seed * 2f) - 0.5f;
                    float inside = 0.72f + wide * lobes * 1.6f + fine * lobes * 0.5f - p.magnitude;
                    float border = Mathf.Clamp01((1f - p.magnitude) * 12f);
                    field[y * Size + x] = Mathf.Clamp01(inside / soft) * border * 0.9f;
                }
            return field;
        }
    }
}

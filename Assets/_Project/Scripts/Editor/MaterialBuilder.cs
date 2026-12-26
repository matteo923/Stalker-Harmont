// Valeurs des deux familles, choisies d'après Docs/texture_diagnostic.md :
//                    Décor (sols, murs)   Objets
//   _AffineAmount    0,1                  0,3   le glissement est proportionnel à cette valeur ; 0,3 faisait glisser le sol
//   _SnapResolution  2 × Objets (0)       0     lignes écran ; 0 = désactivé, valeur actuelle des objets
//   _MipBias         +1                   0     divise le scintillement par deux (0,72 → 0,34) ; +2 (0,07) est trop flou

using System.IO;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Crée (ou met à jour) dans Art/Materials un matériau M_ en Harmont/RetroLit pour chaque surface de deux
    /// familles : Décor (sols et murs, effets discrets) et Objets (effets rétro francs). Un matériau existant garde
    /// son GUID : shader, texture de base et effets de la famille sont réassignés, le reste est conservé.
    /// Les autres textures T_ (personnages, sang, logo) ont leurs propres builders. Réexécutable.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class MaterialBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Materials";
        const string TexturesFolder = "Assets/_Project/Art/Textures";
        const string MaterialsFolder = "Assets/_Project/Art/Materials";
        const string ShaderName = "Harmont/RetroLit";
        const string TexturePrefix = "T_";
        const string MaterialPrefix = "M_";

        /// <summary>Effets rétro communs à une famille de matériaux.</summary>
        readonly struct Family
        {
            public readonly string Name;
            public readonly float Affine, Snap, MipBias;
            public readonly string[] Surfaces;

            public Family(string name, float affine, float snap, float mipBias, string[] surfaces)
            {
                Name = name;
                Affine = affine;
                Snap = snap;
                MipBias = mipBias;
                Surfaces = surfaces;
            }
        }

        const float ObjectSnap = 0f;
        const float DecorSnap = ObjectSnap * 2f; // deux fois plus de lignes : accrochage deux fois plus fin

        static readonly Family Decor = new("Décor", 0.1f, DecorSnap, 1f,
            new[] { "Asphalt", "Brick", "Concrete", "CorrugatedSheet", "Earth", "Plaster" });
        static readonly Family Objects = new("Objets", 0.3f, ObjectSnap, 0f,
            new[] { "RustedMetal", "Wood" });

        /// <summary>Copies de matériaux du décor faites par d'autres builders (HubBuilder) : effets seuls, si elles existent.</summary>
        static readonly string[] DecorCopies = { "BarPlaster" };

        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        static readonly int AffineId = Shader.PropertyToID("_AffineAmount");
        static readonly int SnapId = Shader.PropertyToID("_SnapResolution");
        static readonly int MipBiasId = Shader.PropertyToID("_MipBias");

        [MenuItem(MenuPath)]
        public static void Run()
        {
            Shader shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                Debug.LogError($"[Harmont] Build Materials : shader {ShaderName} introuvable.");
                return;
            }

            if (!AssetDatabase.IsValidFolder(MaterialsFolder))
            {
                AssetDatabase.CreateFolder(Path.GetDirectoryName(MaterialsFolder).Replace('\\', '/'),
                    Path.GetFileName(MaterialsFolder));
            }

            int created = 0, updated = 0;
            foreach (Family family in new[] { Decor, Objects })
            {
                foreach (string surface in family.Surfaces)
                {
                    string texturePath = $"{TexturesFolder}/{TexturePrefix}{surface}.png";
                    var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
                    if (texture == null)
                    {
                        Debug.LogError($"[Harmont] Build Materials : {texturePath} introuvable (famille {family.Name}).");
                        continue;
                    }

                    string materialPath = $"{MaterialsFolder}/{MaterialPrefix}{surface}.mat";
                    var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                    bool isNew = material == null;
                    if (isNew) material = new Material(shader);
                    else if (material.shader != shader) material.shader = shader;

                    material.SetTexture(BaseMapId, texture);
                    ApplyEffects(material, family);

                    if (isNew)
                    {
                        AssetDatabase.CreateAsset(material, materialPath);
                        created++;
                    }
                    else
                    {
                        EditorUtility.SetDirty(material);
                        updated++;
                    }
                }
            }

            foreach (string copy in DecorCopies)
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/{copy}.mat");
                if (material == null) continue; // créée plus tard par son builder, à partir du matériau déjà réglé
                ApplyEffects(material, Decor);
                EditorUtility.SetDirty(material);
                updated++;
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[Harmont] Build Materials : {created} créé(s), {updated} mis à jour dans {MaterialsFolder}.");
        }

        static void ApplyEffects(Material material, Family family)
        {
            material.SetFloat(AffineId, family.Affine);
            material.SetFloat(SnapId, family.Snap);
            material.SetFloat(MipBiasId, family.MipBias);
        }
    }
}

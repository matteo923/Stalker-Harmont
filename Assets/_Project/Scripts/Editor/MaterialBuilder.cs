using System.IO;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Crée (ou met à jour) un matériau M_ en Harmont/RetroLit pour chaque texture T_ de
    /// Art/Textures, dans Art/Materials. Un matériau existant garde son GUID : seuls le shader
    /// et la texture de base sont réassignés. Réexécutable.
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
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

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
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TexturesFolder }))
            {
                string texturePath = AssetDatabase.GUIDToAssetPath(guid);
                string textureName = Path.GetFileNameWithoutExtension(texturePath);
                if (Path.GetDirectoryName(texturePath).Replace('\\', '/') != TexturesFolder
                    || !textureName.StartsWith(TexturePrefix))
                {
                    continue;
                }

                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
                string materialPath = $"{MaterialsFolder}/{MaterialPrefix}{textureName.Substring(TexturePrefix.Length)}.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                if (material == null)
                {
                    material = new Material(shader);
                    material.SetTexture(BaseMapId, texture);
                    AssetDatabase.CreateAsset(material, materialPath);
                    created++;
                }
                else
                {
                    if (material.shader != shader)
                    {
                        material.shader = shader;
                    }
                    material.SetTexture(BaseMapId, texture);
                    EditorUtility.SetDirty(material);
                    updated++;
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[Harmont] Build Materials : {created} créé(s), {updated} mis à jour dans {MaterialsFolder}.");
        }
    }
}

using System.IO;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Réglages d'import imposés aux assets du projet.
    /// Textures de Art/Textures : filtre Point, mipmaps, aniso 1, sans compression,
    /// 512 max (256 si le nom finit par _256), Repeat.
    /// Modèles de Art/Models : SM_ sans animation ni matériaux importés ; SK_ en Humanoid ;
    /// objets COL_ convertis en MeshCollider (rendu retiré) ; clips de locomotion bouclés, root motion figé.
    /// </summary>
    public class HarmontAssetPostprocessor : AssetPostprocessor
    {
        public const string TexturesFolder = "Assets/_Project/Art/Textures/";
        public const string SmallSuffix = "_256";
        public const int DefaultMaxSize = 512;
        public const int SmallMaxSize = 256;

        public const string ModelsFolder = "Assets/_Project/Art/Models/";
        public const string StaticMeshPrefix = "SM_";
        public const string SkinnedMeshPrefix = "SK_";
        public const string ColliderPrefix = "COL_";

        /// <summary>Mots repérant un clip de locomotion (bouclé, root motion figé).</summary>
        public static readonly string[] LocomotionKeywords =
            { "Idle", "Walk", "Run", "Sprint", "Jog", "Strafe", "Crouch", "Locomotion" };

        /// <summary>À incrémenter quand les règles changent : Unity réimporte les assets concernés.</summary>
        public override uint GetVersion() => 1;

        public static bool IsProjectTexture(string assetPath) =>
            assetPath.Replace('\\', '/').StartsWith(TexturesFolder, System.StringComparison.OrdinalIgnoreCase);

        public static int MaxSizeFor(string assetPath) =>
            Path.GetFileNameWithoutExtension(assetPath).EndsWith(SmallSuffix, System.StringComparison.OrdinalIgnoreCase)
                ? SmallMaxSize
                : DefaultMaxSize;

        private void OnPreprocessTexture()
        {
            if (!IsProjectTexture(assetPath))
                return;

            var importer = (TextureImporter)assetImporter;
            int maxSize = MaxSizeFor(assetPath);

            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 1;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.maxTextureSize = maxSize;
            importer.textureCompression = TextureImporterCompression.Uncompressed;

            var platform = importer.GetDefaultPlatformTextureSettings();
            platform.maxTextureSize = maxSize;
            platform.textureCompression = TextureImporterCompression.Uncompressed;
            platform.crunchedCompression = false;
            importer.SetPlatformTextureSettings(platform);
        }

        // ---------- Modèles (Art/Models) ----------

        private void OnPreprocessModel()
        {
            if (!IsProjectModel(assetPath))
                return;

            var importer = (ModelImporter)assetImporter;
            if (IsStaticMesh(assetPath))
            {
                importer.importAnimation = false;
                importer.animationType = ModelImporterAnimationType.None;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
            }
            else if (IsSkinnedMesh(assetPath))
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            }
        }

        private void OnPreprocessAnimation()
        {
            if (!IsProjectModel(assetPath) || IsStaticMesh(assetPath))
                return;

            var importer = (ModelImporter)assetImporter;
            var clips = importer.clipAnimations;
            if (clips.Length == 0)
                clips = importer.defaultClipAnimations;

            bool changed = false;
            foreach (var clip in clips)
            {
                if (!IsLocomotionClip(clip.name) && !IsLocomotionClip(clip.takeName))
                    continue;
                clip.loopTime = true;
                clip.lockRootRotation = true;
                clip.lockRootHeightY = true;
                clip.lockRootPositionXZ = true;
                changed = true;
            }

            if (changed)
                importer.clipAnimations = clips;
        }

        private void OnPostprocessModel(GameObject root)
        {
            if (!IsProjectModel(assetPath))
                return;

            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!IsColliderObject(t.name))
                    continue;

                var filter = t.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null)
                    continue;

                var collider = t.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = filter.sharedMesh;

                var renderer = t.GetComponent<MeshRenderer>();
                if (renderer != null)
                    Object.DestroyImmediate(renderer, true);
                Object.DestroyImmediate(filter, true);
            }
        }

        public static bool IsProjectModel(string assetPath) =>
            assetPath.Replace('\\', '/').StartsWith(ModelsFolder, System.StringComparison.OrdinalIgnoreCase);

        public static bool IsStaticMesh(string assetPath) =>
            Path.GetFileName(assetPath).StartsWith(StaticMeshPrefix, System.StringComparison.Ordinal);

        public static bool IsSkinnedMesh(string assetPath) =>
            Path.GetFileName(assetPath).StartsWith(SkinnedMeshPrefix, System.StringComparison.Ordinal);

        public static bool IsColliderObject(string objectName) =>
            objectName.StartsWith(ColliderPrefix, System.StringComparison.Ordinal);

        public static bool IsLocomotionClip(string clipName)
        {
            if (string.IsNullOrEmpty(clipName))
                return false;
            foreach (var keyword in LocomotionKeywords)
                if (clipName.IndexOf(keyword, System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            return false;
        }
    }
}

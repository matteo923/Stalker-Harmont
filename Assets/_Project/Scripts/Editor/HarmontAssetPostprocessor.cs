using System.IO;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Réglages d'import imposés aux assets du projet.
    /// Textures de Art/Textures : filtre Point, mipmaps, aniso 1, sans compression,
    /// 512 max (256 si le nom finit par _256), Repeat.
    /// </summary>
    public class HarmontAssetPostprocessor : AssetPostprocessor
    {
        public const string TexturesFolder = "Assets/_Project/Art/Textures/";
        public const string SmallSuffix = "_256";
        public const int DefaultMaxSize = 512;
        public const int SmallMaxSize = 256;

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
    }
}

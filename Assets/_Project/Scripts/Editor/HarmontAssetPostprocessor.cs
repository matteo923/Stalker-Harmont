using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Réglages d'import imposés aux assets du projet.
    /// Textures de Art/Textures : filtre Point, mipmaps, aniso 1, sans compression,
    /// 512 max (256 si le nom finit par _256), Repeat.
    /// Modèles de Art/Models : SM_ sans animation ni matériaux importés ; SK_ en Humanoid (mappage par nom
    /// des os HumanBodyBones et pose en T enregistrés dans le .meta) ;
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
        public override uint GetVersion() => 2;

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

        // ---------- Avatar Humanoid (SK_) ----------

        const float SkeletonTolerance = 1e-4f;

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved,
            string[] movedFrom)
        {
            foreach (string path in imported)
                if (IsProjectModel(path) && IsSkinnedMesh(path))
                    EnsureHumanoidMapping(path);
        }

        /// <summary>
        /// Mappage Humanoid explicite, enregistré dans le .meta : chaque os nommé comme un HumanBodyBones
        /// (Hips, Chest, LeftUpperArm…) est associé à cet os humain (le mappage automatique peut en omettre,
        /// ex. Chest) ; pose en T recopiée de la hiérarchie importée. Réimporte une fois si le mappage ou
        /// la pose diffèrent de l'import courant, rien sinon.
        /// </summary>
        public static void EnsureHumanoidMapping(string path)
        {
            if (!(AssetImporter.GetAtPath(path) is ModelImporter importer)
                || importer.animationType != ModelImporterAnimationType.Human)
                return;
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (root == null)
                return;

            HumanDescription description = importer.humanDescription;
            var skeleton = new List<SkeletonBone>(description.skeleton);
            var human = new List<HumanBone>();
            bool changed = false;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == root.transform)
                    continue;
                var bone = new SkeletonBone
                {
                    name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale,
                };
                int index = skeleton.FindIndex(b => b.name == t.name);
                if (index < 0)
                {
                    skeleton.Add(bone);
                    changed = true;
                }
                else if (!SamePose(skeleton[index], bone))
                {
                    skeleton[index] = bone;
                    changed = true;
                }

                if (System.Enum.TryParse(t.name, out HumanBodyBones body) && body != HumanBodyBones.LastBone)
                {
                    var humanBone = new HumanBone { boneName = t.name, humanName = HumanTrait.BoneName[(int)body] };
                    humanBone.limit.useDefaultValues = true;
                    human.Add(humanBone);
                }
            }

            if (human.Count == 0)
                return;
            var current = new HashSet<string>();
            foreach (HumanBone b in description.human)
                current.Add(b.humanName + ">" + b.boneName);
            if (current.Count != human.Count || !human.TrueForAll(b => current.Contains(b.humanName + ">" + b.boneName)))
                changed = true;
            if (!changed)
                return;

            description.human = human.ToArray();
            description.skeleton = skeleton.ToArray();
            importer.humanDescription = description;
            importer.SaveAndReimport();
        }

        static bool SamePose(SkeletonBone a, SkeletonBone b) =>
            Vector3.Distance(a.position, b.position) < SkeletonTolerance
            && Quaternion.Angle(a.rotation, b.rotation) < 0.01f
            && Vector3.Distance(a.scale, b.scale) < SkeletonTolerance;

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

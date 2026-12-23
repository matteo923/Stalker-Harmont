using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Harmont.Tests
{
    /// <summary>
    /// Vérifie le rig de SK_Stalker (gen_stalker.py) : import Humanoid, avatar valide, os requis
    /// mappés, 4 influences au plus ; de sa variante PNJ (même squelette, masque à gaz séparé) ; des six habitués du bar (même squelette, texture propre) ; et le prefab Player : modèle riggé à la place de la capsule.
    /// </summary>
    public class StalkerRigTests
    {
        const string ModelPath = "Assets/_Project/Art/Models/Characters/SK_Stalker.fbx";
        const string NpcPath = "Assets/_Project/Art/Models/Characters/SK_Stalker_NPC.fbx";
        const string NpcMaskName = "SK_Stalker_NPC_GasMask";
        const string PlayerPath = "Assets/_Project/Prefabs/Player.prefab";

        const string CivilPrefix = "Assets/_Project/Art/Models/Characters/SK_Civil_";

        static readonly string[] Civils =
        {
            CivilPrefix + "Barman.fbx", CivilPrefix + "Receleur.fbx", CivilPrefix + "Tomas.fbx",
            CivilPrefix + "Client1.fbx", CivilPrefix + "Client2.fbx", CivilPrefix + "Client3.fbx",
        };

        static readonly string[] Models = Civils.Concat(new[] { ModelPath, NpcPath }).ToArray();

        static readonly string[] Variants = Civils.Concat(new[] { NpcPath }).ToArray();

        static readonly HumanBodyBones[] Required =
        {
            HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Neck,
            HumanBodyBones.Head, HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder,
            HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
            HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
            HumanBodyBones.LeftToes, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg,
            HumanBodyBones.RightFoot, HumanBodyBones.RightToes,
        };

        [Test]
        public void Model_IsImportedAsHumanoidWithValidAvatar([ValueSource(nameof(Models))] string path)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            Assert.IsNotNull(importer, $"{path} introuvable : lancer gen_stalker.py");
            Assert.AreEqual(ModelImporterAnimationType.Human, importer.animationType);

            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(path);
            Assert.IsNotNull(avatar, "aucun avatar généré");
            Assert.IsTrue(avatar.isValid, "avatar invalide (erreur de configuration)");
            Assert.IsTrue(avatar.isHuman, "avatar non Humanoid");
        }

        [Test]
        public void Model_MapsEveryRigBone([ValueSource(nameof(Models))] string path)
        {
            var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            try
            {
                var animator = model.GetComponent<Animator>();
                Assert.IsNotNull(animator);
                foreach (HumanBodyBones bone in Required)
                {
                    Transform t = animator.GetBoneTransform(bone);
                    Assert.IsNotNull(t, $"{bone} non mappé");
                    Assert.AreEqual(bone.ToString(), t.name, $"{bone} mappé sur {t.name}");
                }
            }
            finally
            {
                Object.DestroyImmediate(model);
            }
        }

        [Test]
        public void Model_SkinUsesAtMostFourInfluences([ValueSource(nameof(Models))] string path)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var skin = System.Array.Find(model.GetComponentsInChildren<SkinnedMeshRenderer>(true),
                r => r.name != NpcMaskName);
            Assert.IsNotNull(skin, "aucun SkinnedMeshRenderer");
            Assert.AreEqual(21, skin.bones.Length);
            Mesh mesh = skin.sharedMesh;
            var perVertex = mesh.GetBonesPerVertex();
            Assert.AreEqual(mesh.vertexCount, perVertex.Length);
            foreach (byte count in perVertex)
                Assert.That(count, Is.InRange(1, 4));
        }

        [Test]
        public void Variant_SharesPlayerSkeleton([ValueSource(nameof(Variants))] string path)
        {
            var player = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath).GetComponent<Animator>();
            var npc = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<Animator>();
            foreach (HumanBodyBones bone in Required)
            {
                Transform expected = System.Array.Find(player.GetComponentsInChildren<Transform>(), t => t.name == bone.ToString());
                Transform actual = System.Array.Find(npc.GetComponentsInChildren<Transform>(), t => t.name == bone.ToString());
                Assert.IsNotNull(actual, $"{bone} absent");
                Assert.AreEqual(expected.parent.name, actual.parent.name, $"parent de {bone}");
                Assert.Less(Vector3.Distance(expected.position, actual.position), 1e-4f, $"position de {bone}");
                Assert.Less(Quaternion.Angle(expected.rotation, actual.rotation), 0.05f, $"rotation de {bone}");
            }
        }

        [Test]
        public void Npc_GasMaskIsSeparateRenderer()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(NpcPath);
            var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Assert.AreEqual(2, skins.Length, "corps et masque attendus");
            var mask = System.Array.Find(skins, r => r.name == NpcMaskName);
            Assert.IsNotNull(mask, "masque absent");
            foreach (var skin in skins)
            {
                Assert.IsNotNull(skin.sharedMaterial, $"{skin.name} sans matériau");
                Assert.IsNotNull(skin.sharedMaterial.mainTexture, $"{skin.name} sans texture");
                Assert.AreEqual("T_Stalker_NPC", skin.sharedMaterial.mainTexture.name);
            }
        }

        [Test]
        public void Civil_HasOneRendererWithItsOwnTexture([ValueSource(nameof(Civils))] string path)
        {
            var skins = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Assert.AreEqual(1, skins.Length);
            Assert.IsNotNull(skins[0].sharedMaterial, "sans matériau");
            Assert.IsNotNull(skins[0].sharedMaterial.mainTexture, "sans texture");
            Assert.AreEqual(System.IO.Path.GetFileNameWithoutExtension(path).Replace("SK_", "T_"),
                skins[0].sharedMaterial.mainTexture.name);
        }

        [Test]
        public void Player_UsesRiggedModelInsteadOfCapsule()
        {
            var player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath);
            Assert.IsNotNull(player, $"{PlayerPath} introuvable : Tools/Harmont/Build Player");
            Assert.IsNull(player.transform.Find("Body"), "la capsule est toujours présente");
            // Seuls les modèles d'armes tenues (WeaponModels) sont des maillages statiques.
            var weaponModels = player.GetComponent<Harmont.Combat.WeaponModels>();
            foreach (var filter in player.GetComponentsInChildren<MeshFilter>(true))
                Assert.IsTrue(weaponModels != null && IsWeaponModel(weaponModels, filter.transform),
                    $"maillage statique restant : {filter.name}");

            var animator = player.GetComponentInChildren<Animator>(true);
            Assert.IsNotNull(animator, "aucun Animator");
            Assert.AreSame(AssetDatabase.LoadAssetAtPath<Avatar>(ModelPath), animator.avatar);
            Assert.IsFalse(animator.applyRootMotion);
            Assert.IsNotNull(animator.GetComponentInChildren<SkinnedMeshRenderer>(true));
        }

        static bool IsWeaponModel(Harmont.Combat.WeaponModels weaponModels, Transform t)
        {
            var models = new SerializedObject(weaponModels).FindProperty("models");
            for (int i = 0; i < models.arraySize; i++)
            {
                var model = models.GetArrayElementAtIndex(i).FindPropertyRelative("model").objectReferenceValue as GameObject;
                if (model != null && t.IsChildOf(model.transform)) return true;
            }
            return false;
        }
    }
}

using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Harmont.Tests
{
    /// <summary>
    /// Vérifie le rig de SK_Stalker (gen_stalker.py) : import Humanoid, avatar valide, os requis
    /// mappés, 4 influences au plus ; et le prefab Player : modèle riggé à la place de la capsule.
    /// </summary>
    public class StalkerRigTests
    {
        const string ModelPath = "Assets/_Project/Art/Models/Characters/SK_Stalker.fbx";
        const string PlayerPath = "Assets/_Project/Prefabs/Player.prefab";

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
        public void Model_IsImportedAsHumanoidWithValidAvatar()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            Assert.IsNotNull(importer, $"{ModelPath} introuvable : lancer gen_stalker.py");
            Assert.AreEqual(ModelImporterAnimationType.Human, importer.animationType);

            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(ModelPath);
            Assert.IsNotNull(avatar, "aucun avatar généré");
            Assert.IsTrue(avatar.isValid, "avatar invalide (erreur de configuration)");
            Assert.IsTrue(avatar.isHuman, "avatar non Humanoid");
        }

        [Test]
        public void Model_MapsEveryRigBone()
        {
            var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath));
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
        public void Model_SkinUsesAtMostFourInfluences()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
            Assert.IsNotNull(skin, "aucun SkinnedMeshRenderer");
            Assert.AreEqual(21, skin.bones.Length);
            Mesh mesh = skin.sharedMesh;
            var perVertex = mesh.GetBonesPerVertex();
            Assert.AreEqual(mesh.vertexCount, perVertex.Length);
            foreach (byte count in perVertex)
                Assert.That(count, Is.InRange(1, 4));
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

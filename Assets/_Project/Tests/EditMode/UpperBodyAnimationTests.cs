using System.Linq;
using Harmont.Editor;
using Harmont.Items;
using Harmont.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Harmont.Tests
{
    /// <summary>
    /// Couche haut du corps de AC_Player (Build Animator) : masque sans jambes, passe IK, états de visée, de charge et
    /// de lancer, Animation Event ReleaseBolt ; geste joué sur le prefab Player : main droite armée derrière le buste,
    /// puis devant lui au lâcher, près du point de départ des boulons (ThrowHand) ; prefab relié.
    /// </summary>
    public class UpperBodyAnimationTests
    {
        const string PlayerPath = "Assets/_Project/Prefabs/Player.prefab";
        const float MaxReleaseDistance = 0.3f;

        static AnimatorControllerLayer UpperLayer(AnimatorController controller) =>
            controller.layers.FirstOrDefault(l => l.name == AnimatorBuilder.UpperBodyLayer);

        static AnimatorController LoadController()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(AnimatorBuilder.ControllerPath);
            Assert.IsNotNull(controller, $"{AnimatorBuilder.ControllerPath} introuvable (Tools/Harmont/Build Animator).");
            return controller;
        }

        [Test]
        public void Controller_HasMaskedUpperBodyLayerWithIK()
        {
            AnimatorControllerLayer layer = UpperLayer(LoadController());
            Assert.IsNotNull(layer, "Couche UpperBody absente.");
            Assert.IsTrue(layer.iKPass, "Passe IK requise pour OnAnimatorIK.");
            Assert.AreEqual(AnimatorLayerBlendingMode.Override, layer.blendingMode);
            AvatarMask mask = layer.avatarMask;
            Assert.IsNotNull(mask, "AvatarMask absent.");
            foreach (AvatarMaskBodyPart part in new[] { AvatarMaskBodyPart.Body, AvatarMaskBodyPart.Head,
                         AvatarMaskBodyPart.LeftArm, AvatarMaskBodyPart.RightArm })
                Assert.IsTrue(mask.GetHumanoidBodyPartActive(part), $"{part} doit être dans le masque.");
            foreach (AvatarMaskBodyPart part in new[] { AvatarMaskBodyPart.Root, AvatarMaskBodyPart.LeftLeg,
                         AvatarMaskBodyPart.RightLeg })
                Assert.IsFalse(mask.GetHumanoidBodyPartActive(part), $"{part} ne doit pas être dans le masque.");

            string[] states = layer.stateMachine.states.Select(s => s.state.name).ToArray();
            CollectionAssert.IsSubsetOf(new[] { AnimatorBuilder.AimState, AnimatorBuilder.WindUpState,
                AnimatorBuilder.ThrowState }, states);
        }

        [Test]
        public void ThrowClip_HasReleaseBoltEventMidGesture()
        {
            AnimationClip clip = ThrowClip();
            AnimationEvent[] events = AnimationUtility.GetAnimationEvents(clip);
            Assert.AreEqual(1, events.Length, "Un seul Animation Event attendu.");
            Assert.AreEqual(nameof(AnimatorEventRelay.ReleaseBolt), events[0].functionName);
            Assert.Greater(events[0].time, 0.1f, "Le lâcher suit l'armé du bras.");
            Assert.Less(events[0].time, clip.length * 0.6f, "Le lâcher précède l'accompagnement.");
        }

        [Test]
        public void ThrowGesture_HandBehindThenForwardAtRelease()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath);
            Assert.IsNotNull(prefab, $"{PlayerPath} introuvable (Tools/Harmont/Build Player).");
            var player = Object.Instantiate(prefab);
            player.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var animator = player.GetComponentInChildren<Animator>();
                Transform root = player.transform;
                Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                Transform chest = animator.GetBoneTransform(HumanBodyBones.Chest);
                Transform throwHand = root.Find("ThrowHand");
                Assert.IsNotNull(throwHand, "ThrowHand absent du prefab.");

                AnimationClip clip = ThrowClip();
                float release = AnimationUtility.GetAnimationEvents(clip)[0].time;

                clip.SampleAnimation(animator.gameObject, 0f);
                Vector3 armed = root.InverseTransformPoint(hand.position);
                Vector3 armedChest = root.InverseTransformPoint(chest.position);
                clip.SampleAnimation(animator.gameObject, release);
                Vector3 released = root.InverseTransformPoint(hand.position);
                Vector3 releasedChest = root.InverseTransformPoint(chest.position);
                Vector3 start = root.InverseTransformPoint(throwHand.position);
                Debug.Log($"[UpperBodyAnimationTests] armé {armed} (buste {armedChest}), lâcher {released} "
                    + $"(buste {releasedChest}), ThrowHand {start}");

                Assert.Less(armed.z, armedChest.z, "Armé : main droite derrière le buste.");
                Assert.Greater(armed.y, armedChest.y, "Armé : main droite au-dessus du buste.");
                Assert.Greater(released.z, releasedChest.z + 0.15f, "Lâcher : main droite devant le buste.");
                Assert.Less(Vector3.Distance(released, start), MaxReleaseDistance,
                    "Lâcher : la main doit être au point de départ des boulons (ThrowHand).");
            }
            finally
            {
                Object.DestroyImmediate(player);
            }
        }

        [Test]
        public void PlayerPrefab_RelaysEventsAndThrowsOnAnimationEvent()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath);
            Assert.IsNotNull(prefab, $"{PlayerPath} introuvable (Tools/Harmont/Build Player).");
            var animator = prefab.GetComponentInChildren<Animator>();
            var relay = animator.GetComponent<AnimatorEventRelay>();
            Assert.IsNotNull(relay, "AnimatorEventRelay doit être sur l'objet de l'Animator.");

            var playerAnimator = new SerializedObject(prefab.GetComponent<PlayerAnimator>());
            Assert.AreEqual(relay, playerAnimator.FindProperty("relay").objectReferenceValue);
            Assert.IsNotNull(playerAnimator.FindProperty("thrower").objectReferenceValue);
            Assert.IsNotNull(playerAnimator.FindProperty("input").objectReferenceValue);
            var thrower = new SerializedObject(prefab.GetComponent<BoltThrower>());
            Assert.IsTrue(thrower.FindProperty("releaseOnAnimationEvent").boolValue);
        }

        static AnimationClip ThrowClip()
        {
            AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(AnimatorBuilder.ControllerPath)
                .OfType<AnimationClip>().FirstOrDefault(c => c.name == AnimatorBuilder.ThrowClip);
            Assert.IsNotNull(clip, "Clip Throw absent de AC_Player.");
            return clip;
        }
    }
}

using System.Linq;
using Harmont.Editor;
using Harmont.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Harmont.Tests
{
    /// <summary>
    /// Coup reçu et mort dans AC_Player (Build Animator) : état Hit de la couche UpperBody sur le trigger Hit, état Die
    /// de la couche de base sur Dead (retour à l'idle quand Dead est faux) ; chute jouée sur le prefab Player :
    /// jamais plus de 8 cm sous le sol, personnage allongé à la fin ; prefab relié à PlayerHealth.
    /// </summary>
    public class HitDeathAnimationTests
    {
        const string PlayerPath = "Assets/_Project/Prefabs/Player.prefab";
        const float MaxPenetration = 0.08f;

        static AnimatorController LoadController()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(AnimatorBuilder.ControllerPath);
            Assert.IsNotNull(controller, $"{AnimatorBuilder.ControllerPath} introuvable (Tools/Harmont/Build Animator).");
            return controller;
        }

        static AnimationClip Clip(string name)
        {
            AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(AnimatorBuilder.ControllerPath)
                .OfType<AnimationClip>().FirstOrDefault(c => c.name == name);
            Assert.IsNotNull(clip, $"Clip {name} absent de AC_Player.");
            return clip;
        }

        [Test]
        public void Controller_HasHitOnUpperBodyAndDieOnBaseLayer()
        {
            AnimatorController controller = LoadController();
            AnimatorControllerParameter hitParam = controller.parameters.FirstOrDefault(p => p.name == AnimatorBuilder.HitParameter);
            AnimatorControllerParameter deadParam = controller.parameters.FirstOrDefault(p => p.name == AnimatorBuilder.DeadParameter);
            Assert.AreEqual(AnimatorControllerParameterType.Trigger, hitParam?.type, "Trigger Hit attendu.");
            Assert.AreEqual(AnimatorControllerParameterType.Bool, deadParam?.type, "Booléen Dead attendu.");

            AnimatorStateMachine upper = controller.layers.First(l => l.name == AnimatorBuilder.UpperBodyLayer).stateMachine;
            AnimatorStateTransition hitIn = upper.anyStateTransitions.FirstOrDefault(t => t.destinationState?.name == AnimatorBuilder.HitState);
            Assert.IsNotNull(hitIn, "Hit doit partir de n'importe quel état de UpperBody.");
            Assert.IsTrue(hitIn.conditions.Any(c => c.parameter == AnimatorBuilder.HitParameter && c.mode == AnimatorConditionMode.If));

            AnimatorStateMachine baseMachine = controller.layers[0].stateMachine;
            AnimatorStateTransition dieIn = baseMachine.anyStateTransitions.FirstOrDefault(t => t.destinationState?.name == AnimatorBuilder.DieState);
            Assert.IsNotNull(dieIn, "Die doit partir de n'importe quel état de la couche de base.");
            Assert.IsFalse(dieIn.canTransitionToSelf, "Die ne doit pas se relancer en boucle.");
            Assert.IsTrue(dieIn.conditions.Any(c => c.parameter == AnimatorBuilder.DeadParameter && c.mode == AnimatorConditionMode.If));

            AnimatorState die = dieIn.destinationState;
            AnimatorStateTransition standUp = die.transitions.FirstOrDefault(t => t.destinationState?.name == AnimatorBuilder.IdleState);
            Assert.IsNotNull(standUp, "Dead faux doit ramener Die à l'idle.");
            Assert.IsTrue(standUp.conditions.Any(c => c.parameter == AnimatorBuilder.DeadParameter && c.mode == AnimatorConditionMode.IfNot));
            Assert.IsFalse(AnimationUtility.GetAnimationClipSettings((AnimationClip)die.motion).loopTime, "Die ne boucle pas.");
        }

        [Test]
        public void DieClip_FallsToTheGroundWithoutSinking()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath);
            Assert.IsNotNull(prefab, $"{PlayerPath} introuvable (Tools/Harmont/Build Player).");
            var player = Object.Instantiate(prefab);
            player.hideFlags = HideFlags.HideAndDontSave;
            var mesh = new Mesh();
            try
            {
                var animator = player.GetComponentInChildren<Animator>();
                var skin = player.GetComponentInChildren<SkinnedMeshRenderer>();
                Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
                AnimationClip clip = Clip(AnimatorBuilder.DieClip);

                float lowest = float.MaxValue, top = 0f;
                for (float t = 0f; t <= clip.length + 1e-4f; t += 0.05f)
                {
                    clip.SampleAnimation(animator.gameObject, t);
                    skin.BakeMesh(mesh, true);
                    Matrix4x4 m = skin.transform.localToWorldMatrix;
                    float low = mesh.vertices.Min(v => m.MultiplyPoint3x4(v).y);
                    lowest = Mathf.Min(lowest, low);
                    if (t >= clip.length - 0.05f) top = mesh.vertices.Max(v => m.MultiplyPoint3x4(v).y);
                }
                Debug.Log($"[HitDeathAnimationTests] point le plus bas {lowest:0.000} m, hauteur allongé {top:0.00} m, "
                    + $"hanches {hips.position.y:0.00} m, tête {head.position.y:0.00} m");
                Assert.Greater(lowest, -MaxPenetration, "La chute ne doit pas enfoncer le corps dans le sol.");
                Assert.Less(top, 0.8f, "Fin de Die : personnage allongé.");
                Assert.Less(hips.position.y, 0.45f);
                Assert.Less(head.position.y, 0.45f);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(player);
            }
        }

        [Test]
        public void HitClip_RecoilsAndReturnsToRest()
        {
            AnimationClip clip = Clip(AnimatorBuilder.HitClip);
            Assert.AreEqual(AnimatorBuilder.HitLength, clip.length, 0.01f);
            Assert.LessOrEqual(clip.length, 1f, "Le coup reçu est plus court que l'intervalle minimal entre deux coups.");
            Assert.IsFalse(AnimationUtility.GetAnimationClipSettings(clip).loopTime);
            EditorCurveBinding spine = AnimationUtility.GetCurveBindings(clip).First(b => b.propertyName == "Spine Front-Back");
            AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, spine);
            Assert.Less(curve.Evaluate(0.08f), curve.Evaluate(0f) - 0.2f, "Buste rejeté en arrière au pic du coup.");
            Assert.AreEqual(curve.Evaluate(0f), curve.Evaluate(clip.length), 0.01f, "Retour à la pose de repos.");
        }

        [Test]
        public void PlayerPrefab_AnimatorFollowsHealth()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath);
            Assert.IsNotNull(prefab, $"{PlayerPath} introuvable (Tools/Harmont/Build Player).");
            var so = new SerializedObject(prefab.GetComponent<PlayerAnimator>());
            Assert.AreEqual(prefab.GetComponent<PlayerHealth>(), so.FindProperty("health").objectReferenceValue);
        }
    }
}

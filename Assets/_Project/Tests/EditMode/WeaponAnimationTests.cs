using System.Linq;
using Harmont.Combat;
using Harmont.Editor;
using Harmont.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Harmont.Tests
{
    /// <summary>
    /// Armes de la couche haut du corps (AC_Player) : visée, tir et rechargement par jeu d'animations (paramètre
    /// Weapon), Animation Event ReloadMagazine des rechargements à l'instant où l'arme est prête, clip de
    /// rechargement du pistolet (Blender) Humanoid, fusil aligné vers l'avant, armes et prefab reliés.
    /// </summary>
    public sealed class WeaponAnimationTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string PistolPath = "Assets/_Project/ScriptableObjects/Weapons/Weapon_Pistol.asset";
        const string RiflePath = "Assets/_Project/ScriptableObjects/Weapons/Weapon_AssaultRifle.asset";

        static AnimatorController Controller()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(AnimatorBuilder.ControllerPath);
            Assert.IsNotNull(controller, "AC_Player introuvable (Tools/Harmont/Build Animator).");
            return controller;
        }

        static AnimatorState State(AnimatorController controller, string name)
        {
            AnimatorControllerLayer layer = controller.layers.First(l => l.name == AnimatorBuilder.UpperBodyLayer);
            AnimatorState state = layer.stateMachine.states.Select(s => s.state).FirstOrDefault(s => s.name == name);
            Assert.IsNotNull(state, $"État {name} absent de la couche UpperBody.");
            return state;
        }

        [Test]
        public void Controller_HasWeaponParametersAndStates()
        {
            AnimatorController controller = Controller();
            Assert.IsTrue(controller.parameters.Any(p => p.name == AnimatorBuilder.WeaponParameter
                && p.type == AnimatorControllerParameterType.Int));
            Assert.IsTrue(controller.parameters.Any(p => p.name == AnimatorBuilder.FireParameter
                && p.type == AnimatorControllerParameterType.Trigger));
            Assert.IsTrue(controller.parameters.Any(p => p.name == AnimatorBuilder.ReloadParameter
                && p.type == AnimatorControllerParameterType.Trigger));

            foreach (string name in new[] { AnimatorBuilder.PistolAimState, AnimatorBuilder.RifleAimState })
                Assert.IsNotNull(State(controller, name).motion, $"{name} sans clip.");
            foreach (string name in new[] { AnimatorBuilder.PistolFireState, AnimatorBuilder.PistolReloadState,
                         AnimatorBuilder.RifleFireState, AnimatorBuilder.RifleReloadState })
            {
                AnimatorState state = State(controller, name);
                Assert.IsNotNull(state.motion, $"{name} sans clip.");
                Assert.AreEqual(AnimatorBuilder.WeaponActionTag, state.tag, $"{name} : tag WeaponAction attendu.");
                Assert.IsFalse(((AnimationClip)state.motion).isLooping, $"{name} ne doit pas boucler.");
            }

            // Le tir et le rechargement partent de n'importe quel état, pour le jeu d'animations de l'arme en main.
            AnimatorStateMachine machine = controller.layers.First(l => l.name == AnimatorBuilder.UpperBodyLayer).stateMachine;
            foreach ((string state, string trigger, int set) in new[]
                     {
                         (AnimatorBuilder.PistolFireState, AnimatorBuilder.FireParameter, (int)WeaponAnimationSet.Pistol),
                         (AnimatorBuilder.PistolReloadState, AnimatorBuilder.ReloadParameter, (int)WeaponAnimationSet.Pistol),
                         (AnimatorBuilder.RifleFireState, AnimatorBuilder.FireParameter, (int)WeaponAnimationSet.Rifle),
                         (AnimatorBuilder.RifleReloadState, AnimatorBuilder.ReloadParameter, (int)WeaponAnimationSet.Rifle),
                     })
            {
                AnimatorStateTransition t = machine.anyStateTransitions.FirstOrDefault(x => x.destinationState.name == state);
                Assert.IsNotNull(t, $"Transition Any State → {state} absente.");
                Assert.IsTrue(t.conditions.Any(c => c.parameter == trigger && c.mode == AnimatorConditionMode.If));
                Assert.IsTrue(t.conditions.Any(c => c.parameter == AnimatorBuilder.WeaponParameter
                    && c.mode == AnimatorConditionMode.Equals && Mathf.Approximately(c.threshold, set)));
            }
        }

        [TestCase(AnimatorBuilder.PistolReloadState, AnimatorBuilder.PistolReadyTime)]
        [TestCase(AnimatorBuilder.RifleReloadState, AnimatorBuilder.RifleReadyTime)]
        public void ReloadClip_HasReloadMagazineEventWhenReady(string stateName, float readyTime)
        {
            var clip = (AnimationClip)State(Controller(), stateName).motion;
            AnimationEvent[] events = AnimationUtility.GetAnimationEvents(clip)
                .Where(e => e.functionName == AnimatorBuilder.ReloadMagazineEvent).ToArray();
            Assert.AreEqual(1, events.Length, $"{clip.name} : un Animation Event ReloadMagazine attendu.");
            Assert.AreEqual(readyTime, events[0].time, 0.05f, $"{clip.name} : arme prête attendue à {readyTime} s.");
            Assert.Less(events[0].time, clip.length, "L'arme doit être prête avant la fin du clip.");
        }

        [Test]
        public void PistolReloadClip_IsHumanoidFromBlender()
        {
            AnimationClip clip = AnimatorBuilder.LoadClip(AnimatorBuilder.PistolReloadClip);
            Assert.IsNotNull(clip, "Pistol_Reload.fbx absent (Blender/Scripts/gen_anim_pistol_reload.py).");
            Assert.IsTrue(clip.isHumanMotion, "Pistol_Reload doit être importé en Humanoid.");
            Assert.AreEqual(1.8f, clip.length, 0.05f);
        }

        [Test]
        public void RifleClips_PointForward()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(AnimatorBuilder.ModelPath);
            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(AnimatorBuilder.ModelPath);
            var clip = (AnimationClip)State(Controller(), AnimatorBuilder.RifleAimState).motion;
            float yaw = AnimatorBuilder.MeasureRifleYaw(clip, model, avatar);
            Assert.AreEqual(0f, yaw, 3f, "Le fusil (main droite vers main gauche) doit pointer vers l'avant en visée.");
        }

        [Test]
        public void RifleModel_PointsForwardAndLevelInAimPose()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Assert.IsNotNull(prefab, "Player.prefab introuvable (Tools/Harmont/Build Player).");
            var player = Object.Instantiate(prefab);
            player.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var animator = player.GetComponentInChildren<Animator>();
                Transform rifle = animator.GetComponentsInChildren<Transform>(true)
                    .FirstOrDefault(t => t.name == "SM_Weapon_AssaultRifle");
                Assert.IsNotNull(rifle, "Modèle du fusil absent de la main droite.");
                var clip = (AnimationClip)State(Controller(), AnimatorBuilder.RifleAimState).motion;
                player.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                clip.SampleAnimation(animator.gameObject, 0f);
                // Clip Mixamo : main tournée par WeaponAimRig (correction écrite par Build Player).
                var models = new SerializedObject(player.GetComponent<WeaponModels>()).FindProperty("models");
                Quaternion correction = models.GetArrayElementAtIndex(1).FindPropertyRelative("clipCorrection").quaternionValue;
                animator.GetBoneTransform(HumanBodyBones.RightHand).localRotation *= correction;
                Assert.Less(Vector3.Angle(rifle.forward, Vector3.forward), 5f,
                    $"En visée, le canon doit pointer vers l'avant (canon {rifle.forward}).");
                Assert.Less(Vector3.Angle(rifle.up, Vector3.up), 10f, $"En visée, le fusil doit rester droit (dessus {rifle.up}).");
            }
            finally
            {
                Object.DestroyImmediate(player);
            }
        }

        [Test]
        public void RifleCarry_HoldsRifleAcrossChest()
        {
            AnimatorController controller = Controller();
            AnimatorState carry = State(controller, AnimatorBuilder.RifleCarryState);
            Assert.IsTrue(((AnimationClip)carry.motion).isLooping, "La pose de port doit boucler.");
            Assert.IsTrue(carry.transitions.Any(t => t.destinationState.name == AnimatorBuilder.RifleAimState
                && t.conditions.Any(c => c.parameter == AnimatorBuilder.AimParameter && c.mode == AnimatorConditionMode.If)),
                "Port → RifleAim à la visée attendu.");

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var player = Object.Instantiate(prefab);
            player.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var animator = player.GetComponentInChildren<Animator>();
                Transform rifle = animator.GetComponentsInChildren<Transform>(true).First(t => t.name == "SM_Weapon_AssaultRifle");
                player.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                ((AnimationClip)carry.motion).SampleAnimation(animator.gameObject, 0f);
                // En travers de la poitrine : canon vers le bas à gauche, poignée devant le buste à droite.
                Assert.Less(rifle.forward.x, -0.5f, $"Canon vers la gauche attendu ({rifle.forward}).");
                Assert.Less(rifle.forward.y, -0.3f, $"Canon vers le bas attendu ({rifle.forward}).");
                // Dessus vers le haut, flanc droit vers l'avant : ni couchée à plat, ni canon écarté du corps.
                Assert.Greater(rifle.up.y, 0.6f, $"Dessus de l'arme vers le haut attendu ({rifle.up}).");
                Assert.Greater(rifle.right.z, 0.9f, $"Flanc droit vers l'avant attendu ({rifle.right}).");
                Assert.Less(Mathf.Abs(rifle.forward.z), 0.25f, $"Canon dans le plan du torse attendu ({rifle.forward}).");
                Assert.Greater(rifle.position.z, 0.1f, "Arme devant le buste attendue.");
                Assert.AreEqual(1.15f, rifle.position.y, 0.15f, "Poignée à hauteur de poitrine attendue.");
                Transform left = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                Vector3 local = rifle.InverseTransformPoint(left.position);
                Assert.Greater(local.z, 0.15f, "Main gauche sur le garde-main, devant la poignée, attendue.");
                Assert.Less(new Vector2(local.x, local.y).magnitude, 0.12f, "Main gauche contre l'arme attendue.");
            }
            finally
            {
                Object.DestroyImmediate(player);
            }
        }

        [Test]
        public void PistolCarry_HoldsPistolUpNearShoulder()
        {
            AnimatorState carry = State(Controller(), AnimatorBuilder.PistolCarryState);
            Assert.IsTrue(carry.transitions.Any(t => t.destinationState.name == AnimatorBuilder.PistolAimState
                && t.conditions.Any(c => c.parameter == AnimatorBuilder.AimParameter && c.mode == AnimatorConditionMode.If)),
                "Port → PistolAim à la visée attendu.");

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var player = Object.Instantiate(prefab);
            player.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var animator = player.GetComponentInChildren<Animator>();
                Transform pistol = animator.GetComponentsInChildren<Transform>(true).First(t => t.name == "SM_Weapon_Pistol");
                player.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                ((AnimationClip)carry.motion).SampleAnimation(animator.gameObject, 0f);
                Assert.Greater(pistol.forward.y, 0.9f, $"Canon vers le haut attendu ({pistol.forward}).");
                Assert.AreEqual(1.4f, pistol.position.y, 0.1f, "Arme levée à hauteur du menton attendue.");
                Assert.Greater(pistol.position.x, 0.05f, "Arme du côté de l'épaule droite attendue.");
                Assert.Greater(pistol.position.z, 0.2f, "Arme devant le visage, sans le toucher, attendue.");
                float support = Vector3.Distance(animator.GetBoneTransform(HumanBodyBones.LeftHand).position,
                    animator.GetBoneTransform(HumanBodyBones.RightHand).position);
                Assert.Less(support, 0.15f, "Main gauche en soutien de la main droite attendue.");
            }
            finally
            {
                Object.DestroyImmediate(player);
            }
        }

        [Test]
        public void WeaponsAndPrefab_AreWired()
        {
            Assert.AreEqual(WeaponAnimationSet.Pistol, AssetDatabase.LoadAssetAtPath<WeaponData>(PistolPath).AnimationSet);
            Assert.AreEqual(WeaponAnimationSet.Rifle, AssetDatabase.LoadAssetAtPath<WeaponData>(RiflePath).AnimationSet);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Assert.IsNotNull(prefab, "Player.prefab introuvable (Tools/Harmont/Build Player).");
            var weapon = prefab.GetComponent<WeaponController>();
            Assert.IsTrue(weapon.ReloadOnAnimationEvent, "Rechargement à l'Animation Event attendu.");
            var so = new SerializedObject(prefab.GetComponent<PlayerAnimator>());
            Assert.AreSame(weapon, so.FindProperty("weapon").objectReferenceValue, "PlayerAnimator non relié à WeaponController.");
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using Harmont.Combat;
using Harmont.Items;
using Harmont.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Armes animées du prefab Player : le rechargement suit l'animation (chargeur rempli à l'Animation Event
    /// ReloadMagazine du clip de la couche UpperBody, pas au minuteur ni au début du geste), couche pleine pendant le
    /// geste, retour à l'arme tenue (visée ou port) ; chargeur retiré, rangé et remplacé (MagazineSwap) ; un tir joue l'état de tir de l'arme en main.
    /// </summary>
    public sealed class WeaponAnimationPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const float PistolReadyTime = 1.55f;   // AnimatorBuilder.PistolReadyTime
        const float RifleReadyTime = 2.45f;    // AnimatorBuilder.RifleReadyTime
        const float EventTolerance = 0.2f;

        GameObject _floor, _player;
        Animator _animator;
        WeaponController _weapon;
        PlayerAnimator _playerAnimator;
        InventoryManager _inventory;
        int _layer;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
#else
            GameObject prefab = null;
#endif
            Assert.IsNotNull(prefab, $"{PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
            _floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _floor.transform.position = new Vector3(0f, -0.5f, 0f);
            _floor.transform.localScale = new Vector3(20f, 1f, 20f);

            _player = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            _inventory = _player.GetComponent<InventoryManager>();
            if (_inventory == null)
            {
                _inventory = _player.AddComponent<InventoryManager>();
                _inventory.Initialize(ScriptableObject.CreateInstance<InventoryConfig>());
            }
            yield return null;
            var cameraController = _player.GetComponent<PlayerCameraController>();
            if (cameraController != null) cameraController.enabled = false;
            _animator = _player.GetComponentInChildren<Animator>();
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _weapon = _player.GetComponent<WeaponController>();
            _playerAnimator = _player.GetComponent<PlayerAnimator>();
            _layer = _animator.GetLayerIndex(PlayerAnimator.UpperBodyLayer);
            Assert.IsNotNull(_weapon, "WeaponController absent du prefab Player.");
            Assert.GreaterOrEqual(_layer, 0, "Couche UpperBody absente.");
            Assert.IsTrue(_weapon.ReloadOnAnimationEvent, "Le rechargement doit attendre l'Animation Event (Build Player).");
            yield return new WaitForSeconds(0.2f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var go in new[] { _player, _floor })
                if (go != null) Object.Destroy(go);
            yield return null;
        }

        [UnityTest]
        public IEnumerator PistolReload_FollowsAnimation() =>
            ReloadFollowsAnimation(0, PlayerAnimator.PistolReloadState, PistolReadyTime);

        [UnityTest]
        public IEnumerator RifleReload_FollowsAnimation() =>
            ReloadFollowsAnimation(1, PlayerAnimator.RifleReloadState, RifleReadyTime);

        IEnumerator ReloadFollowsAnimation(int slot, string state, float readyTime)
        {
            WeaponData data = _weapon.Slots[slot];
            if (_weapon.Weapon != data) Assert.IsTrue(_weapon.ToggleSlot(slot));
            Assert.IsTrue(_inventory.TryAdd(data.Ammo, data.MagazineSize), "Munitions de test non ajoutées.");
            Assert.Greater(data.ReloadTime, readyTime, $"{data.name} : délai de secours plus court que l'animation.");
            yield return new WaitForSeconds(0.3f); // passage à la visée de l'arme

            float completedAt = -1f;
            void OnCompleted() => completedAt = Time.time;
            _weapon.ReloadCompleted += OnCompleted;
            var sounds = new List<WeaponHandling>();
            _player.GetComponentInChildren<WeaponHandlingAudio>().Played += sounds.Add;
            Assert.IsTrue(_weapon.TryReload(), "Le rechargement doit commencer.");
            float startedAt = Time.time;

            bool sawState = false;
            float maxWeightDuringReload = 1f;
            while (completedAt < 0f && Time.time - startedAt < data.ReloadTime + 0.5f)
            {
                yield return null;
                AnimatorStateInfo current = _animator.GetCurrentAnimatorStateInfo(_layer);
                bool inState = current.IsName(state);
                sawState |= inState;
                // Après la montée de la couche (fondu UpperBody) et l'entrée dans l'état.
                if (inState && !_animator.IsInTransition(_layer) && Time.time - startedAt > 0.3f)
                    maxWeightDuringReload = Mathf.Min(maxWeightDuringReload, _playerAnimator.UpperBodyWeight);
                if (completedAt < 0f)
                    Assert.AreEqual(0, _weapon.AmmoInMagazine, "Le chargeur ne doit pas se remplir avant l'Animation Event.");
            }
            _weapon.ReloadCompleted -= OnCompleted;

            CollectionAssert.AreEqual(new[] { WeaponHandling.MagazineOut, WeaponHandling.MagazineIn, WeaponHandling.Chamber },
                sounds, "Bruits du rechargement.");
            Assert.IsTrue(sawState, $"État {state} non joué par la couche UpperBody.");
            Assert.Greater(completedAt, 0f, "Rechargement jamais terminé.");
            float elapsed = completedAt - startedAt;
            Assert.AreEqual(readyTime, elapsed, EventTolerance,
                $"Chargeur rempli à {elapsed:0.00} s : l'Animation Event du clip est attendu vers {readyTime} s.");
            Assert.Less(elapsed, data.ReloadTime - 0.05f, "Rempli par le délai de secours, pas par l'animation.");
            Assert.AreEqual(data.MagazineSize, _weapon.AmmoInMagazine);
            Assert.IsFalse(_weapon.IsReloading);
            Assert.Greater(maxWeightDuringReload, 0.9f, "La couche UpperBody doit être pleine pendant le rechargement.");

            // Fin du clip : arme tenue de nouveau, en visée ou portée (sans visée, la visée cède au port).
            yield return new WaitForSeconds(1.2f);
            string aimState = slot == 0 ? "PistolAim" : "RifleAim";
            string carryState = slot == 0 ? PlayerAnimator.PistolCarryState : PlayerAnimator.RifleCarryState;
            bool Held(AnimatorStateInfo info) => info.IsName(aimState) || info.IsName(carryState);
            Assert.IsTrue(Held(_animator.GetCurrentAnimatorStateInfo(_layer)) || Held(_animator.GetNextAnimatorStateInfo(_layer)),
                $"Retour à {aimState} ou {carryState} attendu.");
        }

        [UnityTest]
        public IEnumerator PistolReload_StowsMagazine_ThenInsertsNewOne() => ReloadSwapsMagazine(0);

        [UnityTest]
        public IEnumerator RifleReload_StowsMagazine_ThenInsertsNewOne() => ReloadSwapsMagazine(1);

        /// <summary>Chargeur sorti de l'arme dans la main gauche, rangé à la ceinture, puis un autre en ressort et s'engage.</summary>
        IEnumerator ReloadSwapsMagazine(int slot)
        {
            WeaponData data = _weapon.Slots[slot];
            if (_weapon.Weapon != data) Assert.IsTrue(_weapon.ToggleSlot(slot));
            Assert.IsTrue(_inventory.TryAdd(data.Ammo, data.MagazineSize));
            yield return new WaitForSeconds(0.3f);
            var swap = _player.GetComponent<MagazineSwap>();
            Transform magazine = _player.GetComponent<WeaponModels>().CurrentMagazine;
            Assert.IsNotNull(magazine, "Chargeur séparé de l'arme attendu.");
            Vector3 home = magazine.localPosition;
            Transform hand = _animator.GetBoneTransform(HumanBodyBones.LeftHand), hips = _animator.GetBoneTransform(HumanBodyBones.Hips);

            Assert.IsTrue(_weapon.TryReload());
            var stages = new System.Collections.Generic.List<MagazineSwap.Stage> { MagazineSwap.Stage.InWeapon };
            float farthest = 0f, handGap = 0f, pouch = float.MaxValue, end = Time.time + data.ReloadTime + 1f;
            while (Time.time < end)
            {
                yield return null;
                if (swap.Current != stages[stages.Count - 1]) stages.Add(swap.Current);
                farthest = Mathf.Max(farthest, Vector3.Distance(magazine.localPosition, home));
                if (swap.Current == MagazineSwap.Stage.InPouch)
                {
                    Assert.Less(magazine.localScale.y, 0.01f, "Chargeur caché dans la poche attendu.");
                    pouch = Mathf.Min(pouch, Vector3.Distance(hand.position, hips.position));
                }
                else if (swap.Current != MagazineSwap.Stage.InWeapon)
                    handGap = Mathf.Max(handGap, Vector3.Distance(hand.position,
                        magazine.position + magazine.rotation * data.MagazineChange.handPosition));
            }
            CollectionAssert.AreEqual(new[] { MagazineSwap.Stage.InWeapon, MagazineSwap.Stage.OldInHand, MagazineSwap.Stage.InPouch,
                MagazineSwap.Stage.NewInHand, MagazineSwap.Stage.InWeapon }, stages);
            Assert.Greater(farthest, 0.2f, "Le chargeur doit quitter l'arme.");
            Assert.Less(handGap, 0.002f, "Le chargeur doit rester dans la main gauche.");
            Assert.Less(pouch, 0.3f, "La main doit aller à la ceinture.");
            Assert.Less(Vector3.Distance(magazine.localPosition, home), 1e-4f, "Chargeur engagé à sa place attendu.");
            Assert.AreEqual(1f, magazine.localScale.y, 1e-3f);
        }

        [UnityTest]
        public IEnumerator Reload_InterruptedBySwitch_PutsMagazineBack()
        {
            WeaponData rifle = _weapon.Slots[1];
            if (_weapon.Weapon != rifle) Assert.IsTrue(_weapon.ToggleSlot(1));
            Assert.IsTrue(_inventory.TryAdd(rifle.Ammo, rifle.MagazineSize));
            yield return new WaitForSeconds(0.3f);
            Transform magazine = _player.GetComponent<WeaponModels>().CurrentMagazine;
            Vector3 home = magazine.localPosition;
            Assert.IsTrue(_weapon.TryReload());
            yield return new WaitForSeconds(rifle.MagazineChange.stowed + 0.1f);
            Assert.AreEqual(MagazineSwap.Stage.InPouch, _player.GetComponent<MagazineSwap>().Current);
            Assert.IsTrue(_weapon.ToggleSlot(0), "Passage au pistolet.");
            yield return new WaitForSeconds(0.2f);
            Assert.Less(Vector3.Distance(magazine.localPosition, home), 1e-4f, "Le chargeur doit revenir dans le fusil.");
            Assert.AreEqual(1f, magazine.localScale.y, 1e-3f);
        }

        [UnityTest]
        public IEnumerator Rifle_CarriedWhenNotAiming()
        {
            if (_weapon.Weapon != _weapon.Slots[1]) Assert.IsTrue(_weapon.ToggleSlot(1));
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(_animator.GetCurrentAnimatorStateInfo(_layer).IsName(PlayerAnimator.RifleCarryState),
                "Fusil en main sans viser : pose de port (RifleCarry) attendue.");
            Assert.Greater(_playerAnimator.UpperBodyWeight, 0.95f, "La couche UpperBody doit tenir la pose de port.");

            Assert.IsTrue(_weapon.ToggleSlot(1), "Fusil rangé.");
            yield return new WaitForSeconds(0.5f);
            Assert.Less(_playerAnimator.UpperBodyWeight, 0.05f, "Arme rangée : couche UpperBody éteinte hors visée.");
        }

        [UnityTest]
        public IEnumerator Pistol_CarriedWhenNotAiming()
        {
            if (_weapon.Weapon != _weapon.Slots[0]) Assert.IsTrue(_weapon.ToggleSlot(0));
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(_animator.GetCurrentAnimatorStateInfo(_layer).IsName(PlayerAnimator.PistolCarryState),
                "Pistolet en main sans viser : pose de port (PistolCarry) attendue.");
            Assert.Greater(_playerAnimator.UpperBodyWeight, 0.95f, "La couche UpperBody doit tenir la pose de port.");
        }

        [UnityTest]
        public IEnumerator Reload_InterruptedBySwitch_StopsSounds()
        {
            WeaponData pistol = _weapon.Slots[0];
            if (_weapon.Weapon != pistol) Assert.IsTrue(_weapon.ToggleSlot(0));
            Assert.IsTrue(_inventory.TryAdd(pistol.Ammo, pistol.MagazineSize));
            yield return new WaitForSeconds(0.3f);
            var sounds = new List<WeaponHandling>();
            _player.GetComponentInChildren<WeaponHandlingAudio>().Played += sounds.Add;
            Assert.IsTrue(_weapon.TryReload());
            yield return new WaitForSeconds(0.7f);
            Assert.IsTrue(_weapon.ToggleSlot(1));
            yield return new WaitForSeconds(1.5f);
            CollectionAssert.AreEqual(new[] { WeaponHandling.MagazineOut }, sounds, "Bruits joués après l'interruption.");
        }

        [UnityTest]
        public IEnumerator Reload_InterruptedBySwitch_DoesNotFillLater()
        {
            WeaponData pistol = _weapon.Slots[0];
            if (_weapon.Weapon != pistol) Assert.IsTrue(_weapon.ToggleSlot(0));
            Assert.IsTrue(_inventory.TryAdd(pistol.Ammo, pistol.MagazineSize));
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(_weapon.TryReload());
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(_weapon.ToggleSlot(1), "Passage au fusil.");
            yield return new WaitForSeconds(pistol.ReloadTime + 0.3f);
            Assert.IsFalse(_animator.GetCurrentAnimatorStateInfo(_layer).IsName(PlayerAnimator.PistolReloadState),
                "Changer d'arme doit interrompre le rechargement animé.");
            Assert.IsTrue(_weapon.ToggleSlot(0));
            Assert.AreEqual(0, _weapon.AmmoInMagazine, "Le chargeur du pistolet ne doit pas s'être rempli.");
        }
    }
}

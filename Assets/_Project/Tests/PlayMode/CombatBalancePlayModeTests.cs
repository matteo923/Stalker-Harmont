using System.Collections;
using Harmont.Combat;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// CombatBalance en jeu : le multiplicateur de dégâts du joueur, changé entre deux tirs du prefab Player sur
    /// l'asset du projet, agit dès le tir suivant ; les réglages ennemis n'y changent rien.
    /// </summary>
    public sealed class CombatBalancePlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";

        sealed class Target : MonoBehaviour, IDamageable
        {
            public float Last;
            public void TakeDamage(in DamageInfo info) => Last = info.amount;
        }

        GameObject _floor, _player, _target;
        InventoryConfig _inventoryConfig;
        Mouse _mouse;
        CombatBalance _balance;
        float _playerDamage, _enemyDamage;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_balance != null)
            {
                _balance.playerDamageMultiplier = _playerDamage;
                _balance.enemyDamageMultiplier = _enemyDamage;
            }
            if (_mouse != null)
            {
                InputSystem.QueueStateEvent(_mouse, new MouseState());
                yield return null;
                InputSystem.RemoveDevice(_mouse);
            }
            foreach (var go in new[] { _target, _player, _floor })
                if (go != null) Object.Destroy(go);
            if (_inventoryConfig != null) Object.Destroy(_inventoryConfig);
            yield return null;
        }

        [UnityTest]
        public IEnumerator PlayerDamageMultiplier_ActsOnNextShot()
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
#else
            GameObject prefab = null;
#endif
            Assert.IsNotNull(prefab, $"{PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
            _mouse = InputSystem.AddDevice<Mouse>();
            _floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _floor.transform.position = new Vector3(0f, -0.5f, 0f);
            _floor.transform.localScale = new Vector3(20f, 1f, 20f);
            _player = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            var inventory = _player.GetComponent<InventoryManager>();
            if (inventory == null)
            {
                inventory = _player.AddComponent<InventoryManager>();
                _inventoryConfig = ScriptableObject.CreateInstance<InventoryConfig>();
                inventory.Initialize(_inventoryConfig);
            }
            yield return null;
            var weapon = _player.GetComponent<WeaponController>();
            var casings = _player.GetComponent<CasingEjector>();
            int landings = 0;
            casings.Landed += _ => landings++;
            WeaponData pistol = weapon.Slots[0];
            Assert.IsNotNull(pistol.Balance, "Relancer Tools/Harmont/Build Weapons.");
            _balance = pistol.Balance;
            _playerDamage = _balance.playerDamageMultiplier;
            _enemyDamage = _balance.enemyDamageMultiplier;

            Assert.IsTrue(inventory.TryAdd(pistol.Ammo, pistol.MagazineSize), "Munitions de test non ajoutées.");
            if (weapon.Weapon != pistol) Assert.IsTrue(weapon.ToggleSlot(0));
            Assert.IsTrue(weapon.TryReload(), "Le rechargement doit commencer.");
            yield return new WaitForSeconds(pistol.ReloadTime + 0.2f);
            InputSystem.QueueStateEvent(_mouse, new MouseState().WithButton(MouseButton.Right));
            yield return new WaitForSeconds(0.8f); // caméra de visée en place
            Assert.IsTrue(weapon.IsAiming, "La visée simulée n'est pas prise en compte.");

            Transform eye = Camera.main.transform;
            _target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _target.transform.SetPositionAndRotation(eye.position + eye.forward * 6f, eye.rotation);
            _target.transform.localScale = new Vector3(6f, 6f, 0.5f);
            var target = _target.AddComponent<Target>();
            Physics.SyncTransforms();

            foreach (float multiplier in new[] { 1f, 2f, 0.5f })
            {
                _balance.playerDamageMultiplier = multiplier;
                _balance.enemyDamageMultiplier = 7f;
                target.Last = -1f;
                Assert.IsTrue(weapon.TryFire(), "Le coup doit partir.");
                Assert.IsTrue(_player.GetComponentInChildren<ShotAudio>().IsPlaying, "Tir du joueur muet (Build Player).");
                Assert.IsTrue(_player.GetComponent<ShotEffects>().IsImpactPlaying, "Impact muet.");
                Assert.AreEqual(pistol.Damage * multiplier, target.Last, 1e-3f, $"Multiplicateur {multiplier}.");
                yield return new WaitForSeconds(pistol.SecondsPerShot + 0.05f);
            }

            // Une douille par coup, au sol à la fin, dans le décor mais sans collider.
            Assert.AreEqual(3, casings.ActiveCount, "Une douille par coup.");
            float limit = Time.time + 4f;
            while (casings.FlyingCount > 0 && Time.time < limit) yield return null;
            Assert.AreEqual(0, casings.FlyingCount, "Douille jamais posée.");
            Assert.AreEqual(0f, casings.Last.position.y, 0.02f, "Douille pas au sol.");
            Assert.AreEqual(3, landings, "Un tintement par douille.");
            Assert.IsNull(casings.Last.GetComponent<Collider>());

            // Chargeur vidé : la détente suivante claque à vide.
            var sounds = new System.Collections.Generic.List<WeaponHandling>();
            _player.GetComponentInChildren<WeaponHandlingAudio>().Played += sounds.Add;
            while (weapon.AmmoInMagazine > 0)
            {
                Assert.IsTrue(weapon.TryFire(), "Le coup doit partir.");
                yield return new WaitForSeconds(pistol.SecondsPerShot + 0.05f);
            }
            Assert.IsEmpty(sounds, "Clic à vide avec des munitions.");
            Assert.IsFalse(weapon.TryFire());
            CollectionAssert.AreEqual(new[] { WeaponHandling.DryFire }, sounds);
        }
    }
}

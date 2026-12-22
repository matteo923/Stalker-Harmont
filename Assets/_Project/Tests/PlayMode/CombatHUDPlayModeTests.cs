using System.Collections;
using Harmont.Combat;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.UI;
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
    /// Compteur de munitions CombatHUD du prefab HUD avec le prefab Player : masqué hors visée ou sans arme,
    /// chargeur / réserve justes en visée (avant et après rechargement, après un tir) ; vacille sous le seuil
    /// d'instabilité de la morale sans fausser les chiffres, jamais au-dessus. Visée simulée par une souris virtuelle.
    /// </summary>
    public sealed class CombatHUDPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string HudPrefabPath = "Assets/_Project/Prefabs/HUD.prefab";

        GameObject _floor, _player, _hud, _moral;
        MoralConfig _moralConfig;
        Mouse _mouse;
        WeaponController _weapon;
        InventoryManager _inventory;
        CombatHUD _combatHud;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var hudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath);
#else
            GameObject playerPrefab = null, hudPrefab = null;
#endif
            Assert.IsNotNull(playerPrefab, $"{PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
            Assert.IsNotNull(hudPrefab, $"{HudPrefabPath} introuvable (Tools/Harmont/Build HUD).");

            _mouse = InputSystem.AddDevice<Mouse>();
            _floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _floor.transform.position = new Vector3(0f, -0.5f, 0f);
            _floor.transform.localScale = new Vector3(20f, 1f, 20f);

            _player = Object.Instantiate(playerPrefab, Vector3.zero, Quaternion.identity);
            _inventory = _player.GetComponent<InventoryManager>();
            if (_inventory == null)
            {
                _inventory = _player.AddComponent<InventoryManager>();
                _inventory.Initialize(ScriptableObject.CreateInstance<InventoryConfig>());
            }
            _hud = Object.Instantiate(hudPrefab);
            yield return null;

            var cameraController = _player.GetComponent<PlayerCameraController>();
            if (cameraController != null) cameraController.enabled = false;
            _weapon = _player.GetComponent<WeaponController>();
            _combatHud = _hud.GetComponentInChildren<CombatHUD>(true);
            Assert.IsNotNull(_weapon, "WeaponController absent du prefab Player.");
            Assert.IsNotNull(_combatHud, "CombatHUD absent du HUD (Tools/Harmont/Build HUD).");
            yield return new WaitForSeconds(0.2f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_mouse != null)
            {
                InputSystem.QueueStateEvent(_mouse, new MouseState());
                yield return null;
                InputSystem.RemoveDevice(_mouse);
            }
            foreach (var go in new[] { _hud, _player, _floor, _moral })
                if (go != null) Object.Destroy(go);
            if (_moralConfig != null) Object.Destroy(_moralConfig);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Counter_ShowsMagazineAndReserveWhileAiming()
        {
            WeaponData pistol = _weapon.Slots[0];
            int stock = pistol.MagazineSize * 2 + 3;
            Assert.IsTrue(_inventory.TryAdd(pistol.Ammo, stock), "Munitions de test non ajoutées.");

            if (_weapon.HasWeapon) _weapon.Holster();
            Aim(true);
            yield return Frames(3);
            Assert.IsFalse(_combatHud.IsShown, "Sans arme en main, pas de compteur.");

            Aim(false);
            Assert.IsTrue(_weapon.ToggleSlot(0));
            yield return Frames(3);
            Assert.IsFalse(_combatHud.IsShown, "Hors visée, pas de compteur.");

            Aim(true);
            yield return Frames(3);
            Assert.IsTrue(_weapon.IsAiming, "La visée simulée n'est pas prise en compte.");
            AssertCounter(0, stock);

            bool completed = false;
            void OnCompleted() => completed = true;
            _weapon.ReloadCompleted += OnCompleted;
            Assert.IsTrue(_weapon.TryReload(), "Le rechargement doit commencer.");
            float start = Time.time;
            while (!completed && Time.time - start < pistol.ReloadTime + 0.5f) yield return null;
            _weapon.ReloadCompleted -= OnCompleted;
            Assert.IsTrue(completed, "Rechargement jamais terminé.");
            yield return Frames(2);
            AssertCounter(pistol.MagazineSize, stock - pistol.MagazineSize);

            Assert.IsTrue(_weapon.TryFire(), "Le coup doit partir.");
            yield return Frames(2);
            AssertCounter(pistol.MagazineSize - 1, stock - pistol.MagazineSize);

            Aim(false);
            yield return Frames(3);
            Assert.IsFalse(_combatHud.IsShown, "Visée relâchée : compteur masqué.");
        }

        [UnityTest]
        public IEnumerator Counter_FlickersOnlyWhenMoraleUnstable()
        {
            WeaponData pistol = _weapon.Slots[0];
            Assert.IsTrue(_inventory.TryAdd(pistol.Ammo, 5), "Munitions de test non ajoutées.");
            if (_weapon.Weapon != pistol) Assert.IsTrue(_weapon.ToggleSlot(0));
#if UNITY_EDITOR
            var so = new SerializedObject(_combatHud);
            so.FindProperty("flickerMeanInterval").floatValue = 0.1f;
            so.ApplyModifiedPropertiesWithoutUndo();
#endif
            _moralConfig = ScriptableObject.CreateInstance<MoralConfig>(); // départ 60, instabilité sous 45
            _moral = new GameObject("TestMoral");
            var manager = _moral.AddComponent<MoralManager>();
            manager.Initialize(_moralConfig);

            Aim(true);
            yield return Frames(3);
            Assert.IsTrue(_combatHud.IsShown);

            float start = Time.unscaledTime;
            while (Time.unscaledTime - start < 1f)
            {
                Assert.IsFalse(_combatHud.IsFlickering, "Morale stable : le compteur ne doit pas vaciller.");
                yield return null;
            }

            manager.ModifyMoral(_moralConfig.instabilityThreshold - manager.Score - 10f, "Test");
            Assert.IsTrue(manager.IsUnstable);
            bool flickered = false;
            start = Time.unscaledTime;
            while (Time.unscaledTime - start < 3f)
            {
                yield return null;
                if (!_combatHud.IsFlickering) continue;
                flickered = true;
                AssertCounter(0, 5);
            }
            Assert.IsTrue(flickered, "Morale instable : le compteur doit vaciller parfois.");
        }

        void AssertCounter(int magazine, int reserve)
        {
            Assert.IsTrue(_combatHud.IsShown, "Compteur masqué en visée.");
            Assert.AreEqual(magazine, _weapon.AmmoInMagazine, "Chargeur de l'arme inattendu.");
            Assert.AreEqual(reserve, _weapon.ReserveAmmo, "Réserve de l'arme inattendue.");
            Assert.AreEqual(magazine, _combatHud.ShownMagazine, "Chargeur affiché faux.");
            Assert.AreEqual(reserve, _combatHud.ShownReserve, "Réserve affichée fausse.");
            Assert.AreEqual(string.Format(_combatHud.AmmoFormat, magazine, reserve), _combatHud.LabelText);
        }

        void Aim(bool aim)
        {
            var state = new MouseState();
            if (aim) state = state.WithButton(MouseButton.Right);
            InputSystem.QueueStateEvent(_mouse, state);
        }

        static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }
    }
}

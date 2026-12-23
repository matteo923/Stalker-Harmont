using System.Collections;
using Harmont.Combat;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Stand de tir de la vraie scène TestRoom (Build Test Room) : munitions ramassées au sol, une munition consommée
    /// par coup puis clic sec, rechargement depuis l'inventaire, dégâts sur une cible qui tombe puis se relève.
    /// Clavier et souris virtuels.
    /// </summary>
    public sealed class ShootingRangePlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/TestRoom.unity";
        static readonly float[] TargetDistances = { 5f, 10f, 20f };

        Scene _scene;
        Keyboard _keyboard;
        Mouse _mouse;
        GameObject _player;
        WeaponController _weapon;
        InventoryManager _inventory;
        WeaponData _pistol;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath,
                new LoadSceneParameters(LoadSceneMode.Additive));
            Assert.IsNotNull(load, $"{ScenePath} introuvable (Tools/Harmont/Build Test Room).");
            while (!load.isDone) yield return null;
            _scene = SceneManager.GetSceneByPath(ScenePath);
            SceneManager.SetActiveScene(_scene);
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
#endif
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();

            _weapon = Object.FindAnyObjectByType<WeaponController>();
            Assert.IsNotNull(_weapon, "Player armé absent de TestRoom.");
            _player = _weapon.gameObject;
            _inventory = _player.GetComponent<InventoryManager>();
            _pistol = _weapon.Slots[0];

            // La caméra ne suit ni la vraie souris ni le recul : le tir reste droit vers +Z.
            _player.GetComponent<PlayerCameraController>().enabled = false;
            if (_weapon.Weapon != _pistol) Assert.IsTrue(_weapon.ToggleSlot(0));
            Teleport(LinePosition());
            yield return new WaitForSeconds(0.3f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_keyboard != null) InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            if (_mouse != null) InputSystem.QueueStateEvent(_mouse, new MouseState());
            yield return null;
            if (_keyboard != null) InputSystem.RemoveDevice(_keyboard);
            if (_mouse != null) InputSystem.RemoveDevice(_mouse);
            if (_scene.IsValid() && _scene.isLoaded)
            {
                AsyncOperation unload = SceneManager.UnloadSceneAsync(_scene);
                while (unload != null && !unload.isDone) yield return null;
            }
            if (MoralManager.Instance != null) Object.Destroy(MoralManager.Instance.gameObject); // persistant
        }

        [UnityTest]
        public IEnumerator Range_HasTargets_AndAmmoForBothWeapons()
        {
            float lineZ = LinePosition().z;
            foreach (float distance in TargetDistances)
                Assert.AreEqual(distance, Target(distance).transform.position.z - lineZ, 0.01f, $"Cible à {distance} m mal placée.");

            foreach (WeaponData weapon in _weapon.Slots)
            {
                int before = _inventory.Count(weapon.Ammo);
                WorldItem ammo = GroundAmmo(weapon);
                int amount = ammo.Amount;
                Assert.GreaterOrEqual(amount, weapon.MagazineSize, "Au moins un chargeur au sol.");
                Assert.AreEqual(PickupResult.PickedUp, ammo.TryPickup(_inventory));
                Assert.AreEqual(before + amount, _inventory.Count(weapon.Ammo));
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator Fire_ConsumesOneRoundPerShot_ThenClicksDry()
        {
            const int rounds = 3;
            yield return Load(rounds);
            Assert.AreEqual(rounds, _weapon.AmmoInMagazine);
            yield return Aim();

            int fired = 0, dry = 0;
            _weapon.Fired += () => fired++;
            _weapon.DryFired += () => dry++;
            for (int shot = 1; shot <= rounds; shot++)
            {
                yield return Click();
                Assert.AreEqual(shot, fired, "Un clic doit tirer un coup.");
                Assert.AreEqual(rounds - shot, _weapon.AmmoInMagazine, "Un coup consomme une munition.");
            }

            yield return Click();
            Assert.AreEqual(rounds, fired, "Chargeur vide : aucun coup ne part.");
            Assert.AreEqual(1, dry, "Chargeur vide : clic sec.");
            Assert.AreEqual(0, _weapon.AmmoInMagazine);
            Assert.AreEqual(0, _weapon.ReserveAmmo, "Tirer ne touche pas à la réserve.");
        }

        [UnityTest]
        public IEnumerator Reload_TakesOnlyMissingRoundsFromInventory()
        {
            Assert.IsFalse(_weapon.TryReload(), "Sans réserve, pas de rechargement.");
            GroundAmmo(_pistol).TryPickup(_inventory);
            int total = _weapon.ReserveAmmo;
            Assert.Greater(total, _pistol.MagazineSize);

            yield return PressReload();
            Assert.AreEqual(_pistol.MagazineSize, _weapon.AmmoInMagazine);
            Assert.AreEqual(total - _pistol.MagazineSize, _weapon.ReserveAmmo);
            Assert.IsFalse(_weapon.TryReload(), "Chargeur plein, pas de rechargement.");

            yield return Aim();
            yield return Click();
            yield return Click();
            Assert.AreEqual(_pistol.MagazineSize - 2, _weapon.AmmoInMagazine);
            yield return PressReload();
            Assert.AreEqual(_pistol.MagazineSize, _weapon.AmmoInMagazine);
            Assert.AreEqual(total - _pistol.MagazineSize - 2, _weapon.ReserveAmmo, "Seules les munitions manquantes sont prises.");
        }

        [UnityTest]
        public IEnumerator Damage_DropsTarget_ThenItRisesIntact()
        {
            yield return Load(_pistol.MagazineSize);
            yield return Aim();
            ShootingTarget target = Target(TargetDistances[0]);
            yield return AimAt(target);

            float perShot = _pistol.DamageFor(CombatSide.Player);
            float full = target.Config.health;
            Assert.AreEqual(full, target.Health);
            int needed = Mathf.CeilToInt(full / perShot);
            Assert.LessOrEqual(needed, _pistol.MagazineSize, "La cible doit tomber en un chargeur.");
            for (int shot = 1; shot <= needed; shot++)
            {
                Assert.IsFalse(target.IsDown, "La cible tombe trop tôt.");
                yield return Click();
                Assert.AreEqual(Mathf.Max(0f, full - shot * perShot), target.Health, 1e-3f, $"Dégâts du coup {shot}.");
            }
            Assert.IsTrue(target.IsDown, "À zéro PV, la cible tombe.");
            foreach (float distance in new[] { TargetDistances[1], TargetDistances[2] })
                Assert.AreEqual(full, Target(distance).Health, "Les autres cibles restent intactes.");

            Transform body = target.transform.Find("Hinge/Body");
            yield return new WaitForSeconds(target.Config.fallDuration + 0.1f);
            Assert.Less(body.position.y, 0.5f, "La cible est couchée.");

            yield return new WaitForSeconds(target.Config.resetDelay + target.Config.fallDuration + 0.1f);
            Assert.IsFalse(target.IsDown, "La cible se relève.");
            Assert.AreEqual(full, target.Health);
            Assert.Greater(body.position.y, 1f, "La cible est debout.");
        }

        static ShootingTarget Target(float distance)
        {
            GameObject go = GameObject.Find($"ShootingRange/Target_{distance:0}m");
            Assert.IsNotNull(go, $"Cible à {distance} m absente (Tools/Harmont/Build Test Room).");
            return go.GetComponent<ShootingTarget>();
        }

        static Vector3 LinePosition()
        {
            GameObject line = GameObject.Find("ShootingRange/StartLine");
            Assert.IsNotNull(line, "Ligne de tir absente (Tools/Harmont/Build Test Room).");
            Vector3 p = line.transform.position;
            return new Vector3(p.x, 0f, p.z);
        }

        static WorldItem GroundAmmo(WeaponData weapon)
        {
            GameObject root = GameObject.Find("ShootingRangeAmmo");
            Assert.IsNotNull(root, "Munitions du stand absentes.");
            foreach (WorldItem item in root.GetComponentsInChildren<WorldItem>())
                if (item.Item == weapon.Ammo) return item;
            Assert.Fail($"Aucune munition au sol pour {weapon.name}.");
            return null;
        }

        /// <summary>Charge exactement <paramref name="rounds"/> munitions, sans laisser de réserve.</summary>
        IEnumerator Load(int rounds)
        {
            Assert.AreEqual(0, _weapon.ReserveAmmo, "Le joueur de TestRoom part sans munitions.");
            Assert.IsTrue(_inventory.TryAdd(_pistol.Ammo, rounds));
            yield return PressReload();
        }

        /// <summary>Touche R, puis attente de la fin du rechargement.</summary>
        IEnumerator PressReload()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.R));
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            Assert.IsTrue(_weapon.IsReloading, "R doit recharger.");
            float limit = Time.time + _pistol.ReloadTime + 0.5f;
            while (_weapon.IsReloading && Time.time < limit) yield return null;
            Assert.IsFalse(_weapon.IsReloading, "Rechargement jamais terminé.");
        }

        IEnumerator Aim()
        {
            InputSystem.QueueStateEvent(_mouse, new MouseState().WithButton(MouseButton.Right));
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(_weapon.IsAiming, "La visée simulée n'est pas prise en compte.");
        }

        /// <summary>Clic gauche en gardant la visée, puis attente de la cadence.</summary>
        IEnumerator Click()
        {
            InputSystem.QueueStateEvent(_mouse, new MouseState().WithButton(MouseButton.Right).WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(_mouse, new MouseState().WithButton(MouseButton.Right));
            yield return new WaitForSeconds(_pistol.SecondsPerShot + 0.05f);
        }

        /// <summary>
        /// Tourne le joueur pour que le centre de l'écran tombe au milieu de la cible (le mur du couloir empêche de se
        /// placer en face) : la dispersion de l'arme ne doit pas faire manquer la cible.
        /// </summary>
        IEnumerator AimAt(ShootingTarget target)
        {
            Transform eye = Camera.main.transform;
            float error = float.MaxValue;
            for (int i = 0; i < 6 && Mathf.Abs(error) > 0.1f; i++)
            {
                _player.transform.Rotate(0f, YawError(eye, target), 0f);
                yield return new WaitForSeconds(0.4f); // caméra replacée
                error = YawError(eye, target);
            }
            Assert.AreEqual(0f, error, 0.1f, "Le centre de l'écran doit tomber au milieu de la cible.");
        }

        /// <summary>Angle horizontal (degrés) entre le regard et le milieu de la cible.</summary>
        static float YawError(Transform eye, ShootingTarget target)
        {
            Vector3 to = Vector3.ProjectOnPlane(target.transform.position - eye.position, Vector3.up);
            return Vector3.SignedAngle(Vector3.ProjectOnPlane(eye.forward, Vector3.up), to, Vector3.up);
        }

        void Teleport(Vector3 position)
        {
            var controller = _player.GetComponent<CharacterController>();
            controller.enabled = false;
            _player.transform.SetPositionAndRotation(position, Quaternion.identity);
            controller.enabled = true;
            Physics.SyncTransforms();
        }
    }
}

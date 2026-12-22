using System.Collections;
using System.Collections.Generic;
using Harmont.Combat;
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
    /// Visée et tir du prefab Player, clavier et souris virtuels : en visée, le canon du pistolet et du fusil pointe
    /// vers le point visé, dessus vers le haut, main gauche sur l'arme, à plat comme en levant ou baissant le regard ;
    /// AK automatique détente tenue, touche B pour passer en coup par coup et revenir ; le pistolet reste au coup par coup.
    /// </summary>
    public sealed class WeaponAimPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";

        GameObject _floor, _player, _pool;
        Keyboard _keyboard;
        Mouse _mouse;
        WeaponController _weapon;
        InventoryManager _inventory;
        Animator _animator;
        Transform _cameraTarget;
        int _fired;
        readonly List<InputDevice> _realPointers = new();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
#else
            GameObject prefab = null;
#endif
            Assert.IsNotNull(prefab, $"{PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            // Un bouton tenu sur la vraie souris masquerait les appuis simulés.
            _realPointers.Clear();
            foreach (InputDevice device in InputSystem.devices)
                if (device is Pointer && device != _mouse && device.enabled) _realPointers.Add(device);
            foreach (InputDevice device in _realPointers) InputSystem.DisableDevice(device);
            _floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _floor.transform.position = new Vector3(0f, -0.5f, 0f);
            _floor.transform.localScale = new Vector3(20f, 1f, 20f);
            if (Object.FindAnyObjectByType<BoltPool>() == null) _pool = CreatePool();

            _player = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            _inventory = _player.GetComponent<InventoryManager>();
            if (_inventory == null)
            {
                _inventory = _player.AddComponent<InventoryManager>();
                _inventory.Initialize(ScriptableObject.CreateInstance<InventoryConfig>());
            }
            yield return null;
            _player.GetComponent<PlayerCameraController>().enabled = false; // ni souris réelle ni recul
            _cameraTarget = _player.transform.Find("CameraTarget");
            _animator = _player.GetComponentInChildren<Animator>();
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _weapon = _player.GetComponent<WeaponController>();
            _fired = 0;
            _weapon.Fired += () => _fired++;
        }

        static GameObject CreatePool()
        {
            var go = new GameObject("TestBoltPool");
            go.SetActive(false);
            var pool = go.AddComponent<BoltPool>();
#if UNITY_EDITOR
            string[] configs = AssetDatabase.FindAssets("t:BoltConfig");
            Assert.IsNotEmpty(configs, "BoltConfig introuvable.");
            var so = new SerializedObject(pool);
            so.FindProperty("config").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<BoltConfig>(AssetDatabase.GUIDToAssetPath(configs[0]));
            so.ApplyModifiedPropertiesWithoutUndo();
#endif
            go.SetActive(true);
            return go;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            InputSystem.QueueStateEvent(_mouse, new MouseState());
            yield return null;
            InputSystem.RemoveDevice(_keyboard);
            InputSystem.RemoveDevice(_mouse);
            foreach (InputDevice device in _realPointers) InputSystem.EnableDevice(device);
            foreach (var go in new[] { _player, _floor, _pool })
                if (go != null) Object.Destroy(go);
            yield return null;
        }

        [UnityTest]
        public IEnumerator PistolAim_PointsAtTarget() => AimPointsAtTarget(0);

        [UnityTest]
        public IEnumerator RifleAim_PointsAtTarget() => AimPointsAtTarget(1);

        IEnumerator AimPointsAtTarget(int slot)
        {
            Equip(slot);
            Buttons(aim: true);
            var thrower = _player.GetComponent<BoltThrower>();
            foreach (float pitch in new[] { 0f, -30f, 20f })
            {
                _cameraTarget.rotation = Quaternion.Euler(pitch, 0f, 0f);
                yield return new WaitForSeconds(0.8f);
                yield return new WaitForEndOfFrame();
                Assert.IsTrue(_weapon.IsAiming, "La visée simulée n'est pas prise en compte.");
                Transform model = _player.GetComponent<WeaponModels>().Current.transform;
                Assert.IsTrue(thrower.TryGetAimPoint(out Vector3 point), "Aucun point visé.");
                Assert.Less(Vector3.Angle(model.forward, point - model.position), 4f,
                    $"{model.name}, regard à {pitch}° : canon {model.forward} hors du point visé.");
                Assert.Less(Mathf.Abs(model.right.y), 0.05f, $"{model.name} penché sur le côté.");
                Vector3 hand = _animator.GetBoneTransform(HumanBodyBones.LeftHand).position;
                Assert.Less(Vector3.Distance(hand, model.TransformPoint(_weapon.Weapon.SupportHandPosition)), 0.02f,
                    $"{model.name}, regard à {pitch}° : main gauche hors de sa prise.");
                Assert.Less(Vector3.Distance(_weapon.MuzzlePosition, model.position), 0.8f);
                Assert.Greater(model.InverseTransformPoint(_weapon.MuzzlePosition).z, 0.1f, "Bouche au bout du canon attendue.");
            }
        }

        [UnityTest]
        public IEnumerator Rifle_FiresAutomatically_AndBTogglesSingleShots()
        {
            Equip(1);
            yield return Load();
            Assert.IsTrue(_weapon.IsAutomatic, "L'AK démarre en automatique.");
            Buttons(aim: true);
            yield return new WaitForSeconds(0.4f);

            float period = _weapon.Weapon.SecondsPerShotFor(CombatSide.Player);
            Buttons(aim: true, fire: true);
            yield return new WaitForSeconds(period * 6.5f);
            Buttons(aim: true);
            yield return null;
            yield return null;
            Assert.That(_fired, Is.InRange(5, 8), "Détente tenue : les coups doivent se suivre à la cadence de l'arme.");
            Assert.AreEqual(_weapon.Weapon.MagazineSize - _fired, _weapon.AmmoInMagazine);
            int afterBurst = _fired;
            yield return new WaitForSeconds(period * 3f);
            Assert.AreEqual(afterBurst, _fired, "Détente relâchée : la rafale s'arrête.");

            yield return PressB();
            Assert.IsFalse(_weapon.IsAutomatic, "B doit passer en coup par coup.");
            Buttons(aim: true, fire: true);
            yield return new WaitForSeconds(period * 4f);
            Assert.AreEqual(afterBurst + 1, _fired, "Coup par coup : un seul coup, détente tenue.");
            Buttons(aim: true);
            yield return PressB();
            Assert.IsTrue(_weapon.IsAutomatic, "B doit revenir en automatique.");
        }

        [UnityTest]
        public IEnumerator Rifle_BurstStopsWhenMagazineIsEmpty()
        {
            Equip(1);
            yield return Load(3);
            int dry = 0;
            _weapon.DryFired += () => dry++;
            Buttons(aim: true);
            yield return new WaitForSeconds(0.4f);
            Buttons(aim: true, fire: true);
            yield return new WaitForSeconds(0.8f);
            Assert.AreEqual(3, _fired, "La rafale vide le chargeur puis s'arrête.");
            Assert.AreEqual(0, dry, "Pas de clics secs en série détente tenue.");
        }

        [UnityTest]
        public IEnumerator Pistol_HasNoAutomaticMode()
        {
            Equip(0);
            yield return Load();
            yield return PressB();
            Assert.IsFalse(_weapon.IsAutomatic);
            Assert.IsFalse(_weapon.ToggleFireMode(), "Le pistolet n'a pas de sélecteur.");
            Buttons(aim: true);
            yield return new WaitForSeconds(0.4f);
            Buttons(aim: true, fire: true);
            yield return new WaitForSeconds(0.8f);
            Assert.AreEqual(1, _fired, "Pistolet : un coup par pression.");
        }

        void Equip(int slot)
        {
            if (_weapon.CurrentSlot != slot) Assert.IsTrue(_weapon.ToggleSlot(slot));
        }

        IEnumerator Load(int rounds = 0)
        {
            WeaponData data = _weapon.Weapon;
            Assert.IsTrue(_inventory.TryAdd(data.Ammo, rounds > 0 ? rounds : data.MagazineSize));
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(_weapon.TryReload());
            float limit = Time.time + data.ReloadTime + 0.5f;
            while (_weapon.IsReloading && Time.time < limit) yield return null;
            Assert.Greater(_weapon.AmmoInMagazine, 0, "Chargeur vide après rechargement.");
        }

        IEnumerator PressB()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.B));
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
        }

        void Buttons(bool aim, bool fire = false)
        {
            var state = new MouseState();
            if (aim) state = state.WithButton(MouseButton.Right);
            if (fire) state = state.WithButton(MouseButton.Left);
            InputSystem.QueueStateEvent(_mouse, state);
        }
    }
}

using System.Collections;
using Harmont.Combat;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using Harmont.Quests;
using Harmont.Visitors;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Zone sûre de Hub_BarBorscht : arme rangée à l'arrivée, impossible à sortir, aucun tir (souris et clavier
    /// virtuels) ni Visiteur. Chaque refus est vérifié par son contraire, la zone coupée.
    /// </summary>
    public sealed class SafeZonePlayModeTests
    {
        const string BarPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";
        const string VisitorPrefabPath = "Assets/_Project/Prefabs/Visitor_Entity.prefab";

        Mouse _mouse;
        Keyboard _keyboard;
        WeaponController _weapon;
        SafeZone _zone;
        int _shots;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _mouse = InputSystem.AddDevice<Mouse>();
            _keyboard = InputSystem.AddDevice<Keyboard>();
#if UNITY_EDITOR
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(BarPath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{BarPath} introuvable (Tools/Harmont/Build Hub).");
            while (!load.isDone) yield return null;
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
#endif
            yield return new WaitForSeconds(0.3f);
            _weapon = Object.FindAnyObjectByType<WeaponController>();
            _zone = Object.FindAnyObjectByType<SafeZone>();
            Assert.IsNotNull(_weapon, "WeaponController absent.");
            Assert.IsNotNull(_zone, "SafeZone absente du bar (Tools/Harmont/Build Hub).");
            _shots = 0;
            EventBus.Subscribe<GunshotFired>(OnGunshot);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            EventBus.Unsubscribe<GunshotFired>(OnGunshot);
            InputSystem.QueueStateEvent(_mouse, new MouseState());
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            InputSystem.RemoveDevice(_mouse);
            InputSystem.RemoveDevice(_keyboard);
            PersistentRoot.Clear();
            QuestManager.Clear();
            Scene loaded = SceneManager.GetActiveScene();
            Scene empty = SceneManager.CreateScene("SafeZoneTests_Empty");
            SceneManager.SetActiveScene(empty);
            if (loaded.IsValid() && loaded.isLoaded)
            {
                AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
                while (unload != null && !unload.isDone) yield return null;
            }
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
        }

        void OnGunshot(GunshotFired shot) => _shots++;

        [UnityTest]
        public IEnumerator Bar_HolstersWeaponAndBlocksFire()
        {
            Assert.IsFalse(_weapon.HasWeapon, "Arme rangée à l'arrivée au bar.");

            // Zone coupée : arme sortie, chargée, et le tir part.
            _zone.enabled = false;
            WeaponData pistol = _weapon.Slots[0];
            Assert.IsTrue(_weapon.Inventory.TryAdd(pistol.Ammo, pistol.MagazineSize), "Munitions de test non ajoutées.");
            yield return PressWeapon1();
            Assert.AreSame(pistol, _weapon.Weapon, "Hors zone sûre, l'arme sort.");
            Assert.IsTrue(_weapon.TryReload(), "Rechargement refusé.");
            float deadline = Time.time + pistol.ReloadTime + 1f;
            while (_weapon.IsReloading && Time.time < deadline) yield return null;
            Assert.Greater(_weapon.AmmoInMagazine, 0, "Chargeur vide.");
            yield return AimAndFire();
            Assert.AreEqual(1, _shots, "Hors zone sûre, le coup part.");
            yield return new WaitForSeconds(1f); // cadence écoulée

            // Zone rétablie, visée tenue et chargeur plein : même un tir dans l'image est refusé.
            Aim(false);
            _zone.enabled = true;
            Assert.IsFalse(_weapon.CanFire);
            Assert.IsFalse(_weapon.TryFire(), "Tir direct refusé.");
            yield return null;
            yield return null;
            Assert.IsFalse(_weapon.HasWeapon, "L'arme est rangée.");

            yield return PressWeapon1();
            Assert.IsFalse(_weapon.HasWeapon, "Weapon1 ne sort pas l'arme.");
            Assert.IsFalse(_weapon.ToggleSlot(0));
            _weapon.Equip(pistol);
            Assert.IsFalse(_weapon.HasWeapon, "Equip ne sort pas l'arme.");
            yield return AimAndFire();
            Assert.AreEqual(1, _shots, "Aucun tir au bar.");
        }

        [UnityTest]
        public IEnumerator Bar_RefusesVisitors()
        {
#if UNITY_EDITOR
            Assert.IsEmpty(Object.FindObjectsByType<VisitorAI>(FindObjectsInactive.Include), "Visiteur posé au bar.");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(VisitorPrefabPath);
            Assert.IsNotNull(prefab, $"{VisitorPrefabPath} introuvable.");
            var config = Object.Instantiate(prefab.GetComponent<VisitorAI>().Config);
            config.directorSpawnDistanceMin = 0f;

            // Point derrière la caméra : seule la zone sûre peut s'opposer à l'apparition.
            Transform player = _weapon.transform;
            Camera cam = Camera.main;
            var point = new GameObject("TestVisitorPoint").transform;
            point.position = player.position;
            cam.transform.GetPositionAndRotation(out Vector3 eye, out Quaternion _);
            var viewer = new GameObject("TestViewer").AddComponent<Camera>();
            viewer.enabled = false;
            viewer.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(Vector3.up));

            var go = new GameObject("TestDirector");
            go.SetActive(false);
            var director = go.AddComponent<VisitorDirector>();
            director.Configure(config, prefab, new[]
            {
                new VisitorDirector.Zone { name = "Bar", area = new Bounds(Vector3.zero, Vector3.one * 50f), spawnPoints = new[] { point } }
            });
            var so = new SerializedObject(director);
            so.FindProperty("viewCamera").objectReferenceValue = viewer;
            so.ApplyModifiedPropertiesWithoutUndo();
            go.SetActive(true);

            Assert.IsNull(director.TrySpawn(), "Aucune apparition au bar.");
            _zone.enabled = false;
            VisitorAI visitor = director.TrySpawn();
            Assert.IsNotNull(visitor, "Zone coupée, l'apparition a lieu.");
            Object.DestroyImmediate(visitor.gameObject);
            Object.Destroy(go);
            Object.Destroy(config);
#endif
            yield return null;
        }

        IEnumerator PressWeapon1()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Digit1));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            yield return null;
        }

        void Aim(bool held) =>
            InputSystem.QueueStateEvent(_mouse, held ? new MouseState().WithButton(MouseButton.Right) : new MouseState());

        /// <summary>Visée tenue puis un clic de tir ; la visée reste tenue.</summary>
        IEnumerator AimAndFire()
        {
            Aim(true);
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(_weapon.IsAiming, "La visée simulée n'est pas prise en compte.");
            InputSystem.QueueStateEvent(_mouse,
                new MouseState().WithButton(MouseButton.Right).WithButton(MouseButton.Left));
            yield return null;
            yield return null;
            Aim(true);
            yield return null;
            yield return null;
        }
    }
}

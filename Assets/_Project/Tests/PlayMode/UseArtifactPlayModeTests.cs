#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Harmont.Items;
using Harmont.Player;
using Harmont.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// Action UseArtifact (Q physique ; LB) sur le prefab Player avec l'Éclat porté : le flash part et une charge est
    /// retirée sans couper la marche ; le HUD affiche les charges restantes et se masque sans répulsif porté.
    /// </summary>
    public sealed class UseArtifactPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string HudPrefabPath = "Assets/_Project/Prefabs/HUD.prefab";
        const string EclatPath = "Assets/_Project/ScriptableObjects/Items/Artifact_Eclat.asset";

        readonly List<Object> _created = new();
        Keyboard _keyboard;
        Gamepad _gamepad;
        GameObject _player;
        ArtifactRepulsor _repulsor;
        ArtifactEquip _equip;
        ArtifactData _eclat;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _eclat = AssetDatabase.LoadAssetAtPath<ArtifactData>(EclatPath);
            Assert.IsNotNull(_eclat, $"{EclatPath} introuvable (Tools/Harmont/Build Items).");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Assert.IsNotNull(prefab, $"{PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _gamepad = InputSystem.AddDevice<Gamepad>();
            InputSystem.actions.FindActionMap("Player").Enable();

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(80f, 1f, 80f);
            _created.Add(floor);
            _player = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            _created.Add(_player);
            var cameraController = _player.GetComponent<PlayerCameraController>();
            if (cameraController != null) cameraController.enabled = false; // cap fixe +Z

            var config = ScriptableObject.CreateInstance<InventoryConfig>();
            _created.Add(config);
            var inventory = _player.AddComponent<InventoryManager>();
            inventory.Initialize(config);
            Assert.IsTrue(inventory.TryAdd(_eclat));

            _repulsor = _player.GetComponent<ArtifactRepulsor>();
            _equip = _player.GetComponent<ArtifactEquip>();
            Assert.IsNotNull(_repulsor, "ArtifactRepulsor absent du prefab Player.");
            Assert.IsNotNull(_equip, "ArtifactEquip absent du prefab Player.");
            Assert.IsTrue(_equip.Equip(_eclat));
            yield return new WaitForSeconds(0.2f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_keyboard != null) InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            if (_gamepad != null) InputSystem.QueueStateEvent(_gamepad, new GamepadState());
            yield return null;
            if (_keyboard != null) InputSystem.RemoveDevice(_keyboard);
            if (_gamepad != null) InputSystem.RemoveDevice(_gamepad);
            foreach (var o in _created) if (o != null) Object.Destroy(o);
            _created.Clear();
            yield return null;
        }

        [Test]
        public void UseArtifact_BoundToQAndLeftShoulder()
        {
            InputAction action = InputSystem.actions.FindAction("Player/UseArtifact", true);
            var paths = new List<string>();
            foreach (var b in action.bindings) paths.Add(b.path);
            CollectionAssert.Contains(paths, "<Keyboard>/q");
            CollectionAssert.Contains(paths, "<Gamepad>/leftShoulder");
        }

        [UnityTest]
        public IEnumerator Q_WhileWalking_FlashesWithoutStopping()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.W));
            yield return new WaitForSeconds(0.5f);
            Vector3 before = _player.transform.position;

            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.W, Key.Q));
            yield return null;
            Assert.IsTrue(_repulsor.IsFlashing, "Q ne déclenche pas le flash.");
            Assert.AreEqual(2, _repulsor.ChargesLeft(_eclat));

            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.W));
            yield return new WaitForSeconds(0.5f);
            float advance = _player.transform.position.z - before.z;
            Assert.Greater(advance, 0.5f, $"La marche est gênée par Q (avance {advance:0.00} m en 0,5 s).");
            Assert.AreEqual(2, _repulsor.ChargesLeft(_eclat), "Q maintenu ou relâché décharge à nouveau.");
        }

        [UnityTest]
        public IEnumerator LeftShoulder_Discharges_NothingWhenNotWorn()
        {
            InputSystem.QueueStateEvent(_gamepad, new GamepadState(GamepadButton.LeftShoulder));
            yield return null;
            InputSystem.QueueStateEvent(_gamepad, new GamepadState());
            yield return null;
            Assert.AreEqual(2, _repulsor.ChargesLeft(_eclat), "LB ne décharge pas.");

            Assert.IsTrue(_equip.Unequip());
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Q));
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            Assert.AreEqual(2, _repulsor.ChargesLeft(_eclat), "Q décharge un artefact non porté.");
        }

        [UnityTest]
        public IEnumerator Hud_ShowsChargesLeft()
        {
            var hudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath);
            Assert.IsNotNull(hudPrefab, $"{HudPrefabPath} introuvable (Tools/Harmont/Build HUD).");
            var hud = Object.Instantiate(hudPrefab);
            _created.Add(hud);
            yield return null;

            var display = hud.GetComponentInChildren<ArtifactChargesDisplay>(true);
            Assert.IsNotNull(display, "ArtifactChargesDisplay absent du HUD.");
            StringAssert.Contains(_eclat.DisplayName, display.Text);
            StringAssert.Contains("●●●", display.Text);

            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Q));
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            StringAssert.Contains("●●○", display.Text, "Le HUD ne suit pas la décharge.");

            Assert.IsTrue(_equip.Unequip());
            Assert.AreEqual(string.Empty, display.Text, "Le HUD reste affiché sans répulsif porté.");
        }
    }
}
#endif

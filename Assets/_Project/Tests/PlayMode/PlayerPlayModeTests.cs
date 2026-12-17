using System.Collections;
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
    /// Tests PlayMode du prefab Player : collision avec un mur, vitesses marche/course/visée (±5 %),
    /// décharge de la batterie de la lampe. Entrées simulées par un clavier et une souris virtuels.
    /// </summary>
    public sealed class PlayerPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string MotorConfigPath = "Assets/_Project/ScriptableObjects/Player/PlayerMotorConfig.asset";
        const string EnvironmentLayer = "Environment";
        const float SpeedTolerance = 0.05f;
        const float SettleTime = 1f;
        const float MeasureTime = 1f;

        GameObject _floor, _wall, _player;
        Keyboard _keyboard;
        Mouse _mouse;
        PlayerMotorConfig _config;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            _config = AssetDatabase.LoadAssetAtPath<PlayerMotorConfig>(MotorConfigPath);
#else
            GameObject prefab = null;
#endif
            Assert.IsNotNull(prefab, $"{PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
            Assert.IsNotNull(_config, $"{MotorConfigPath} introuvable (Tools/Harmont/Build Player).");

            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();

            _floor = CreateBox("TestFloor", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f));
            _player = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            yield return null;

            // La caméra ne doit pas suivre la vraie souris pendant le test : le cap reste +Z.
            var cameraController = _player.GetComponent<PlayerCameraController>();
            if (cameraController != null) cameraController.enabled = false;
            yield return new WaitForSeconds(0.2f); // le joueur se pose au sol
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Release();
            yield return null;
            if (_keyboard != null) InputSystem.RemoveDevice(_keyboard);
            if (_mouse != null) InputSystem.RemoveDevice(_mouse);
            if (_player != null) Object.Destroy(_player);
            if (_floor != null) Object.Destroy(_floor);
            if (_wall != null) Object.Destroy(_wall);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Player_DoesNotPassThroughWall()
        {
            const float wallFront = 2f;
            const float wallThickness = 0.3f;
            _wall = CreateBox("TestWall", new Vector3(0f, 1.5f, wallFront + wallThickness * 0.5f),
                new Vector3(6f, 3f, wallThickness));

            Press(run: true, aim: false);
            yield return new WaitForSeconds(3f); // > 10 m à pleine course sans mur

            var controller = _player.GetComponent<CharacterController>();
            float frontOfCapsule = _player.transform.position.z + controller.radius;
            Assert.Greater(_player.transform.position.z, 1f, "Le joueur n'a pas avancé jusqu'au mur.");
            Assert.LessOrEqual(frontOfCapsule, wallFront + 0.05f, "Le joueur a traversé le mur.");
        }

        [UnityTest]
        public IEnumerator WalkSpeed_MatchesConfig() => MeasureSpeed(run: false, aim: false, _config.walkSpeed);

        [UnityTest]
        public IEnumerator RunSpeed_MatchesConfig() => MeasureSpeed(run: true, aim: false, _config.runSpeed);

        [UnityTest]
        public IEnumerator AimSpeed_MatchesConfig() => MeasureSpeed(run: false, aim: true, _config.aimSpeed);

        [UnityTest]
        public IEnumerator FlashlightBattery_DrainsWhenOn()
        {
            var flashlight = _player.GetComponentInChildren<Flashlight>();
            Assert.IsNotNull(flashlight, "Flashlight absente du prefab Player.");
            Assert.IsTrue(flashlight.HasBattery, "FlashlightConfig non assignée.");

            flashlight.SetOn(true);
            Assert.IsTrue(flashlight.IsOn);
            float before = flashlight.Charge;
            yield return new WaitForSeconds(1f);

            Assert.Less(flashlight.Charge, before, "La batterie ne baisse pas lampe allumée.");

            flashlight.SetOn(false);
            float off = flashlight.Charge;
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(off, flashlight.Charge, 1e-4f, "La batterie baisse lampe éteinte.");
        }

        IEnumerator MeasureSpeed(bool run, bool aim, float target)
        {
            Press(run, aim);
            yield return new WaitForSeconds(SettleTime); // accélération terminée

            Vector3 start = _player.transform.position;
            float elapsed = 0f;
            while (elapsed < MeasureTime)
            {
                yield return null;
                elapsed += Time.deltaTime;
            }
            Vector3 delta = _player.transform.position - start;
            delta.y = 0f;
            float speed = delta.magnitude / elapsed;

            Assert.AreEqual(target, speed, target * SpeedTolerance,
                $"Vitesse mesurée {speed:0.000} m/s, attendue {target:0.000} m/s ±5 %.");
        }

        void Press(bool run, bool aim)
        {
            var keys = run ? new KeyboardState(Key.W, Key.LeftShift) : new KeyboardState(Key.W);
            InputSystem.QueueStateEvent(_keyboard, keys);
            var mouseState = new MouseState();
            if (aim) mouseState = mouseState.WithButton(MouseButton.Right);
            InputSystem.QueueStateEvent(_mouse, mouseState);
        }

        void Release()
        {
            if (_keyboard != null) InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            if (_mouse != null) InputSystem.QueueStateEvent(_mouse, new MouseState());
        }

        static GameObject CreateBox(string name, Vector3 position, Vector3 size)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.position = position;
            box.transform.localScale = size;
            int layer = LayerMask.NameToLayer(EnvironmentLayer);
            if (layer >= 0) box.layer = layer;
            return box;
        }
    }
}

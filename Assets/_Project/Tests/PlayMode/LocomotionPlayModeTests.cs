using System.Collections;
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
    /// Réactivité de la course du prefab Player (PlayerMotor, PlayerAnimator, AC_Player), entrées clavier simulées :
    /// l'allure de course apparaît vite après l'appui ; un changement de direction au clavier (touches relâchées une
    /// image entre deux directions) ne coupe ni la course, ni sa vitesse, ni l'animation de course vers l'avant.
    /// </summary>
    public sealed class LocomotionPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const float MaxRunStartTime = 0.5f;     // s, de l'appui à l'allure de course dans le blend tree
        const float MinTurnSpeedRatio = 0.75f;  // vitesse minimale pendant les virages, en part de la course
        const float MinForwardness = 0.7f;      // part avant de la position dans le blend tree (pas de pas chassés)
        const float MinRunningFrames = 0.95f;   // part des images en course pendant les virages
        const float TurnHoldTime = 0.6f;

        static readonly int MoveX = Animator.StringToHash("MoveX");
        static readonly int MoveY = Animator.StringToHash("MoveY");

        GameObject _floor, _player;
        Keyboard _keyboard;
        PlayerMotor _motor;
        Animator _animator;
        PlayerMotorConfig _config;
        float _runGaitThreshold;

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

            _floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _floor.transform.position = new Vector3(0f, -0.5f, 0f);
            _floor.transform.localScale = new Vector3(80f, 1f, 80f);
            _player = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            _motor = _player.GetComponent<PlayerMotor>();
            _animator = _player.GetComponentInChildren<Animator>();
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            var playerAnimator = _player.GetComponent<PlayerAnimator>();
            Vector4 walk = Vector4.one, run = Vector4.one * 3f;
#if UNITY_EDITOR
            var so = new SerializedObject(playerAnimator);
            walk = so.FindProperty("walkSpeeds").vector4Value;
            run = so.FindProperty("runSpeeds").vector4Value;
            _config = (PlayerMotorConfig)so.FindProperty("config").objectReferenceValue;
#endif
            Assert.IsNotNull(_config, "PlayerMotorConfig absent de PlayerAnimator.");
            // Allure de course : position avant dans le blend tree à mi-chemin entre marche et course naturelles.
            _runGaitThreshold = 0.5f * (walk.z + run.z);
            yield return null;

            var cameraController = _player.GetComponent<PlayerCameraController>();
            if (cameraController != null) cameraController.enabled = false; // cap fixe +Z
            yield return new WaitForSeconds(0.3f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_keyboard != null) InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            if (_keyboard != null) InputSystem.RemoveDevice(_keyboard);
            if (_player != null) Object.Destroy(_player);
            if (_floor != null) Object.Destroy(_floor);
            yield return null;
        }

        Vector2 Blend => new Vector2(_animator.GetFloat(MoveX), _animator.GetFloat(MoveY));

        [UnityTest]
        public IEnumerator RunStart_RunGaitQuickly()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.W, Key.LeftShift));
            float elapsed = 0f;
            while (Blend.y < _runGaitThreshold && elapsed < 2f)
            {
                yield return null;
                elapsed += Time.deltaTime;
            }
            Debug.Log($"[Locomotion] allure de course atteinte en {elapsed:0.00} s (seuil {_runGaitThreshold:0.00} m/s)");
            Assert.Less(elapsed, MaxRunStartTime, $"l'animation de course arrive après {elapsed:0.00} s");
        }

        [UnityTest]
        public IEnumerator KeyboardDirectionChanges_KeepRunning()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.W, Key.LeftShift));
            yield return new WaitForSeconds(1.2f);

            float minSpeed = float.MaxValue, minForward = float.MaxValue, minGait = float.MaxValue;
            int frames = 0, running = 0;
            foreach (Key key in new[] { Key.D, Key.S, Key.A, Key.W })
            {
                // Changement de touche : une image sans direction, Maj toujours maintenue.
                InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.LeftShift));
                yield return null;
                InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key, Key.LeftShift));
                float t = 0f;
                while (t < TurnHoldTime)
                {
                    yield return null;
                    t += Time.deltaTime;
                    frames++;
                    if (_motor.IsRunning) running++;
                    minSpeed = Mathf.Min(minSpeed, _motor.HorizontalSpeed);
                    Vector2 blend = Blend;
                    minGait = Mathf.Min(minGait, blend.magnitude);
                    if (blend.sqrMagnitude > 1e-4f)
                        minForward = Mathf.Min(minForward, blend.y / blend.magnitude);
                }
            }
            float runningShare = (float)running / frames;
            Debug.Log($"[Locomotion] virages : vitesse min {minSpeed:0.00} m/s, course {runningShare:P0} des images, "
                + $"part avant min {minForward:0.00}, position min dans le blend tree {minGait:0.00} m/s");
            Assert.GreaterOrEqual(runningShare, MinRunningFrames, "la course se coupe pendant les virages");
            Assert.GreaterOrEqual(minSpeed, _config.runSpeed * MinTurnSpeedRatio,
                $"la vitesse tombe à {minSpeed:0.00} m/s pendant les virages");
            Assert.GreaterOrEqual(minForward, MinForwardness, "l'animation passe en pas chassés ou en marche arrière");
            Assert.GreaterOrEqual(minGait, _runGaitThreshold, "l'animation retombe en marche pendant les virages");
        }
    }
}

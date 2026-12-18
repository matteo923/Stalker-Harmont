using System.Collections;
using System.Collections.Generic;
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
    /// Glissement des pieds du prefab Player animé par AC_Player (PlayerAnimator) : pendant l'appui (pied à moins
    /// de 3 cm de son point le plus bas), la vitesse horizontale médiane du pied rapportée à celle du joueur
    /// reste sous 20 % à la marche, à la course et en visée (avant, arrière, côtés). Entrées simulées.
    /// </summary>
    public sealed class FootSlidingPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const float StanceHeightTolerance = 0.03f;
        const float SettleTime = 1.5f;
        const float MeasureTime = 2f;
        const float MaxSlideRatio = 0.2f;

        GameObject _floor, _player;
        Keyboard _keyboard;
        Mouse _mouse;

        /// <summary>Relève la position des pieds après l'évaluation de l'Animator.</summary>
        sealed class FootRecorder : MonoBehaviour
        {
            public Transform[] feet;
            public Transform body;
            public bool recording;
            public readonly List<Vector3>[] positions = { new List<Vector3>(), new List<Vector3>() };
            public readonly List<float> times = new List<float>();
            public Vector3 startBody, endBody;

            void LateUpdate()
            {
                if (!recording)
                    return;
                if (times.Count == 0)
                    startBody = body.position;
                endBody = body.position;
                times.Add(Time.time);
                for (int f = 0; f < 2; f++)
                    positions[f].Add(feet[f].position);
            }
        }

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

            _floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _floor.transform.position = new Vector3(0f, -0.5f, 0f);
            _floor.transform.localScale = new Vector3(60f, 1f, 60f);
            _player = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            yield return null;

            var cameraController = _player.GetComponent<PlayerCameraController>();
            if (cameraController != null) cameraController.enabled = false; // cap fixe +Z
            yield return new WaitForSeconds(0.2f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_keyboard != null) InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            if (_mouse != null) InputSystem.QueueStateEvent(_mouse, new MouseState());
            yield return null;
            if (_keyboard != null) InputSystem.RemoveDevice(_keyboard);
            if (_mouse != null) InputSystem.RemoveDevice(_mouse);
            if (_player != null) Object.Destroy(_player);
            if (_floor != null) Object.Destroy(_floor);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Walk_FeetBarelySlide() => Measure(new KeyboardState(Key.W), aim: false);

        [UnityTest]
        public IEnumerator Run_FeetBarelySlide() => Measure(new KeyboardState(Key.W, Key.LeftShift), aim: false);

        [UnityTest]
        public IEnumerator AimForward_FeetBarelySlide() => Measure(new KeyboardState(Key.W), aim: true);

        [UnityTest]
        public IEnumerator AimBackward_FeetBarelySlide() => Measure(new KeyboardState(Key.S), aim: true);

        [UnityTest]
        public IEnumerator AimLeft_FeetBarelySlide() => Measure(new KeyboardState(Key.A), aim: true);

        [UnityTest]
        public IEnumerator AimRight_FeetBarelySlide() => Measure(new KeyboardState(Key.D), aim: true);





        IEnumerator Measure(KeyboardState keys, bool aim)
        {
            var playerAnimator = _player.GetComponent<PlayerAnimator>();
            Assert.IsNotNull(playerAnimator, "PlayerAnimator absent du prefab Player.");
            var animator = _player.GetComponentInChildren<Animator>();
            Assert.IsNotNull(animator.runtimeAnimatorController, "Animator sans controller (AC_Player).");
            Assert.IsFalse(animator.applyRootMotion, "root motion actif");
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // indépendant de la caméra de test

            var recorder = _player.AddComponent<FootRecorder>();
            recorder.body = _player.transform;
            recorder.feet = new[]
            {
                animator.GetBoneTransform(HumanBodyBones.LeftFoot),
                animator.GetBoneTransform(HumanBodyBones.RightFoot),
            };

            InputSystem.QueueStateEvent(_keyboard, keys);
            var mouse = new MouseState();
            if (aim) mouse = mouse.WithButton(MouseButton.Right);
            InputSystem.QueueStateEvent(_mouse, mouse);
            yield return new WaitForSeconds(SettleTime);

            recorder.recording = true;
            yield return new WaitForSeconds(MeasureTime);
            recorder.recording = false;

            float duration = recorder.times[recorder.times.Count - 1] - recorder.times[0];
            Vector3 travel = recorder.endBody - recorder.startBody;
            travel.y = 0f;
            float speed = travel.magnitude / duration;
            Assert.Greater(speed, 0.5f, "le joueur n'avance pas");

            var slides = new List<float>();
            var along = new List<float>(); // composante du glissement dans le sens du déplacement
            for (int f = 0; f < 2; f++)
            {
                List<Vector3> p = recorder.positions[f];
                float minY = float.MaxValue;
                foreach (Vector3 v in p) minY = Mathf.Min(minY, v.y);
                for (int i = 0; i + 1 < p.Count; i++)
                {
                    float dt = recorder.times[i + 1] - recorder.times[i];
                    if (dt <= 0f || p[i].y > minY + StanceHeightTolerance || p[i + 1].y > minY + StanceHeightTolerance)
                        continue;
                    Vector3 d = p[i + 1] - p[i];
                    d.y = 0f;
                    slides.Add(d.magnitude / dt);
                    along.Add(Vector3.Dot(d, travel.normalized) / dt);
                }
            }
            Assert.Greater(slides.Count, 4, "aucun appui détecté");
            slides.Sort();
            float ratio = slides[slides.Count / 2] / speed;
            along.Sort();
            Debug.Log($"[FootSliding] vitesse {speed:0.00} m/s, glissement médian à l'appui {ratio:P0} "
                + $"(dans le sens du déplacement : {along[along.Count / 2]:+0.00;-0.00} m/s)");
            Assert.Less(ratio, MaxSlideRatio, $"les pieds glissent de {ratio:P0} de la vitesse ({speed:0.00} m/s)");
        }
    }
}

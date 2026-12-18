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
    /// Haut du corps animé du prefab Player : le boulon ne part pas au relâchement mais à l'Animation Event du geste
    /// Throw (couche UpperBody), depuis la main droite ; en visée, la couche est pleine et la tête suit une cible
    /// haute (OnAnimatorIK). Entrées simulées.
    /// </summary>
    public sealed class UpperBodyPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string BoltConfigPath = "Assets/_Project/ScriptableObjects/Items/BoltConfig.asset";
        const float MaxHandDistance = 0.35f;

        GameObject _floor, _player, _poolGo;
        Keyboard _keyboard;
        Mouse _mouse;
        Animator _animator;

        /// <summary>Relève la main en fin d'image, une fois demandé.</summary>
        sealed class HandRecorder : MonoBehaviour
        {
            public Transform hand;
            public bool pending;
            public Vector3 handAtThrow;

            void LateUpdate()
            {
                if (!pending) return;
                pending = false;
                handAtThrow = hand.position;
            }
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var config = AssetDatabase.LoadAssetAtPath<BoltConfig>(BoltConfigPath);
#else
            GameObject prefab = null;
            BoltConfig config = null;
#endif
            Assert.IsNotNull(prefab, $"{PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
            Assert.IsNotNull(config, $"{BoltConfigPath} introuvable (Tools/Harmont/Build Test Room).");
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();

            _floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _floor.transform.position = new Vector3(0f, -0.5f, 0f);
            _floor.transform.localScale = new Vector3(60f, 1f, 60f);

            _poolGo = new GameObject("TestBoltPool");
            _poolGo.SetActive(false);
            var pool = _poolGo.AddComponent<BoltPool>();
#if UNITY_EDITOR
            var so = new SerializedObject(pool);
            so.FindProperty("config").objectReferenceValue = config;
            so.ApplyModifiedPropertiesWithoutUndo();
#endif
            _poolGo.SetActive(true);

            _player = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            yield return null;
            var cameraController = _player.GetComponent<PlayerCameraController>();
            if (cameraController != null) cameraController.enabled = false; // cap fixe +Z
            _animator = _player.GetComponentInChildren<Animator>();
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // indépendant de la caméra de test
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
            foreach (var go in new[] { _player, _floor, _poolGo })
                if (go != null) Object.Destroy(go);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Throw_BoltLeavesAtGestureEvent()
        {
            var thrower = _player.GetComponent<BoltThrower>();
            var playerAnimator = _player.GetComponent<PlayerAnimator>();
            Transform hand = _animator.GetBoneTransform(HumanBodyBones.RightHand);
            int layer = _animator.GetLayerIndex(PlayerAnimator.UpperBodyLayer);
            Assert.GreaterOrEqual(layer, 0, "Couche UpperBody absente de l'Animator.");

            BoltProjectile bolt = null;
            float thrownAt = -1f;
            Vector3 boltStart = default;
            // L'Animation Event part pendant l'évaluation de l'Animator : la main est relevée sur la pose finale
            // de la même image (LateUpdate, après l'IK).
            var recorder = _player.AddComponent<HandRecorder>();
            recorder.hand = hand;
            void OnThrown(BoltProjectile b, float _)
            {
                bolt = b;
                thrownAt = Time.time;
                boltStart = b.Body.position;
                recorder.pending = true;
            }
            thrower.Thrown += OnThrown;

            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.G));
            yield return new WaitForSeconds(0.4f);
            Assert.IsTrue(thrower.IsCharging, "Maintenir ThrowBolt doit charger.");
            Assert.Greater(playerAnimator.UpperBodyWeight, 0.9f, "La couche UpperBody doit être pleine pendant la charge.");
            Assert.IsTrue(_animator.GetCurrentAnimatorStateInfo(layer).IsName("WindUp")
                || _animator.GetNextAnimatorStateInfo(layer).IsName("WindUp"), "Charge : bras armé (WindUp) attendu.");

            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            float releasedAt = Time.time;
            yield return null;
            Assert.IsNull(bolt, "Le boulon ne doit pas partir au relâchement mais au geste.");
            Assert.IsTrue(thrower.IsThrowPending, "Le geste de lancer doit être en cours.");

            float elapsed = 0f;
            bool sawThrowState = false;
            while (bolt == null && elapsed < 2f)
            {
                sawThrowState |= _animator.GetCurrentAnimatorStateInfo(layer).IsName(PlayerAnimator.ThrowState);
                yield return null;
                elapsed += Time.deltaTime;
            }
            thrower.Thrown -= OnThrown;
            Vector3 handAtThrow = recorder.handAtThrow;
            Debug.Log($"[UpperBodyPlayModeTests] délai {thrownAt - releasedAt:0.000} s, main {handAtThrow}, "
                + $"départ {boltStart}, dt {Time.deltaTime:0.000}");

            Assert.IsNotNull(bolt, "Le geste doit lancer le boulon.");
            Assert.IsTrue(sawThrowState, "L'état Throw de la couche UpperBody doit jouer.");
            float delay = thrownAt - releasedAt;
            Assert.Less(delay, thrower.Config.throwReleaseTimeout * 0.75f,
                $"Boulon parti après {delay:0.00} s : délai de secours, pas l'Animation Event.");
            Assert.Greater(delay, 0.1f, $"Boulon parti après {delay:0.00} s : avant le geste.");
            float handDistance = Vector3.Distance(handAtThrow, boltStart);
            Assert.Less(handDistance, MaxHandDistance,
                $"Le boulon part à {handDistance:0.00} m de la main droite : pas au moment du geste.");
        }

        [UnityTest]
        public IEnumerator Aim_HeadFollowsHighTarget()
        {
            var playerAnimator = _player.GetComponent<PlayerAnimator>();
            Transform head = _animator.GetBoneTransform(HumanBodyBones.Head);
            Quaternion restHead = Quaternion.Inverse(_player.transform.rotation) * head.rotation;

            // Caméra figée, levée de 40° : le point visé est haut devant le joueur.
            Camera view = _player.GetComponentInChildren<Camera>();
            foreach (Behaviour b in view.GetComponents<Behaviour>())
                if (!(b is Camera) && !(b is AudioListener)) b.enabled = false; // CinemachineBrain
            view.transform.rotation = Quaternion.Euler(-40f, 0f, 0f);

            InputSystem.QueueStateEvent(_mouse, new MouseState().WithButton(MouseButton.Right));
            yield return new WaitForSeconds(0.6f);
            Assert.Greater(playerAnimator.UpperBodyWeight, 0.99f, "La couche UpperBody doit être pleine en visée.");

            // Rotation de la tête par rapport à la pose sans visée, appliquée à l'avant du joueur.
            Quaternion headNow = Quaternion.Inverse(_player.transform.rotation) * head.rotation;
            Vector3 facing = _player.transform.rotation * (headNow * Quaternion.Inverse(restHead)) * Vector3.forward;
            float pitchUp = Mathf.Asin(Mathf.Clamp(facing.y, -1f, 1f)) * Mathf.Rad2Deg;
            Assert.Greater(pitchUp, 10f, $"La tête doit se lever vers la cible ({pitchUp:0.0}°).");
        }
    }
}

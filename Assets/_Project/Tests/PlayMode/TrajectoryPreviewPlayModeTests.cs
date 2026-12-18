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
    /// Test PlayMode de l'aperçu de trajectoire : le boulon réellement lancé touche le mur à moins de 0,25 m
    /// de l'impact prévu par <see cref="TrajectoryPreview"/> pendant la charge.
    /// </summary>
    public sealed class TrajectoryPreviewPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string BoltConfigPath = "Assets/_Project/ScriptableObjects/Items/BoltConfig.asset";
        const string EnvironmentLayer = "Environment";
        const float MaxImpactError = 0.25f;

        GameObject _floor, _wall, _player, _poolGo;
        BoltConfig _config;
        Keyboard _keyboard;
        Mouse _mouse;

        /// <summary>Note le premier point de contact du boulon.</summary>
        sealed class ImpactRecorder : MonoBehaviour
        {
            public bool HasImpact;
            public Vector3 Point;

            void OnCollisionEnter(Collision collision)
            {
                if (HasImpact || collision.contactCount == 0) return;
                HasImpact = true;
                Point = collision.GetContact(0).point;
            }
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var configAsset = AssetDatabase.LoadAssetAtPath<BoltConfig>(BoltConfigPath);
#else
            GameObject prefab = null;
            BoltConfig configAsset = null;
#endif
            Assert.IsNotNull(prefab, $"{PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
            Assert.IsNotNull(configAsset, $"{BoltConfigPath} introuvable (Tools/Harmont/Build Test Room).");

            // Copie : l'aperçu est forcé sans toucher à l'asset.
            _config = Object.Instantiate(configAsset);
            _config.showPreview = true;

            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();

            _floor = CreateBox("TestFloor", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f));
            _wall = CreateBox("TestWall", new Vector3(0f, 3f, 7f), new Vector3(12f, 6f, 0.5f));

            _poolGo = new GameObject("TestBoltPool");
            _poolGo.SetActive(false);
            var pool = _poolGo.AddComponent<BoltPool>();
#if UNITY_EDITOR
            var so = new SerializedObject(pool);
            so.FindProperty("config").objectReferenceValue = _config;
            so.ApplyModifiedPropertiesWithoutUndo();
#endif
            _poolGo.SetActive(true);

            _player = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            yield return null;
            var cameraController = _player.GetComponent<PlayerCameraController>();
            if (cameraController != null) cameraController.enabled = false; // le cap reste +Z
            yield return new WaitForSeconds(0.2f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_keyboard != null) InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            if (_keyboard != null) InputSystem.RemoveDevice(_keyboard);
            if (_mouse != null) InputSystem.RemoveDevice(_mouse);
            foreach (var go in new[] { _player, _floor, _wall, _poolGo })
                if (go != null) Object.Destroy(go);
            if (_config != null) Object.Destroy(_config);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Preview_PredictsRealImpact()
        {
            var thrower = _player.GetComponent<BoltThrower>();
            var preview = _player.GetComponentInChildren<TrajectoryPreview>();
            Assert.IsNotNull(preview, "TrajectoryPreview absent du prefab Player.");

            BoltProjectile bolt = null;
            ImpactRecorder recorder = null;
            bool predicted = false;
            Vector3 predictedPoint = default;
            void OnThrown(BoltProjectile b, float _)
            {
                bolt = b;
                recorder = b.gameObject.AddComponent<ImpactRecorder>();
            }
            thrower.Thrown += OnThrown;

            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.G));
            yield return new WaitForSeconds(0.4f);
            yield return null;
            Assert.IsTrue(thrower.IsCharging, "Maintenir ThrowBolt doit charger.");
            Assert.IsTrue(preview.IsVisible, "L'aperçu doit être tracé pendant la charge.");
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            // Le boulon part au geste (Animation Event) : la prévision retenue est la dernière tracée pendant la charge.
            float elapsed = 0f;
            while (bolt == null && elapsed < 1.5f)
            {
                if (preview.IsVisible)
                {
                    predicted = preview.HasImpact;
                    predictedPoint = preview.ImpactPoint;
                }
                yield return null;
                elapsed += Time.deltaTime;
            }
            thrower.Thrown -= OnThrown;

            Assert.IsNotNull(bolt, "Relâcher ThrowBolt doit lancer un boulon.");
            Assert.IsTrue(predicted, "L'aperçu doit prévoir un impact sur le mur.");
            Assert.IsFalse(preview.IsVisible, "L'aperçu doit disparaître après le lancer.");

            elapsed = 0f;
            while (!recorder.HasImpact && elapsed < 3f)
            {
                yield return new WaitForFixedUpdate();
                elapsed += Time.fixedDeltaTime;
            }
            Assert.IsTrue(recorder.HasImpact, "Le boulon n'a rien touché en 3 s.");

            float error = Vector3.Distance(predictedPoint, recorder.Point);
            Assert.Less(error, MaxImpactError,
                $"Impact réel {recorder.Point} à {error:0.000} m de l'impact prévu {predictedPoint}.");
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

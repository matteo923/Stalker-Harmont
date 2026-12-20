using System.Collections;
using Harmont.Core;
using Harmont.Morale;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Harmont.Tests
{
    /// <summary>Reprendre au point de contrôle restaure le score et l'historique de la morale.</summary>
    public sealed class MoralCheckpointPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";

        GameObject _floor, _player, _systems, _moral, _checkpoint;
        MoralConfig _config;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
#else
            GameObject prefab = null;
#endif
            Assert.IsNotNull(prefab, $"{PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
            _floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _floor.transform.position = new Vector3(0f, -0.5f, 0f);
            _floor.transform.localScale = new Vector3(40f, 1f, 40f);
            _player = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var go in new[] { _player, _floor, _systems, _moral, _checkpoint })
                if (go != null) Object.Destroy(go);
            if (_config != null) Object.Destroy(_config);
            yield return null;
            Time.timeScale = 1f;
        }

        [UnityTest]
        public IEnumerator Retry_RestoresScoreAndHistory()
        {
            _config = ScriptableObject.CreateInstance<MoralConfig>(); // départ 60
            _moral = new GameObject("TestMoral");
            var manager = _moral.AddComponent<MoralManager>();
            manager.Initialize(_config);
            Assert.AreSame(manager, MoralManager.Instance);

            _systems = new GameObject("TestSystems");
            _systems.AddComponent<GameStateController>();
            var checkpoints = _systems.AddComponent<CheckpointSystem>();
            yield return null;
            Assert.IsTrue(checkpoints.HasSave, "Le départ doit être enregistré.");
            Assert.AreEqual(60f, checkpoints.SavedMoral.score);

            manager.ModifyMoral(-10f, "avant le point");
            _checkpoint = new GameObject("TestCheckpoint");
            _checkpoint.AddComponent<BoxCollider>().isTrigger = true;
            _checkpoint.transform.position = new Vector3(0f, 0f, 20f); // hors de portée du joueur
            var checkpoint = _checkpoint.AddComponent<Checkpoint>();
            checkpoints.Reach(checkpoint);
            Assert.AreEqual(50f, checkpoints.SavedMoral.score);
            Assert.AreEqual(1, checkpoints.SavedMoral.history.Count);

            manager.ModifyMoral(-30f, "après le point");
            Assert.AreEqual(20f, manager.Score);
            Assert.AreEqual(2, manager.History.Count);

            EventBus.Publish(new RetryRequested());
            yield return null;

            Assert.AreEqual(50f, manager.Score, "Score du point de contrôle.");
            Assert.AreEqual(MoralState.Medium, manager.State);
            Assert.AreEqual(1, manager.History.Count, "Historique du point de contrôle.");
            Assert.AreEqual("avant le point", manager.History[0].reason);
            Assert.AreEqual(-10f, manager.History[0].delta);
        }
    }
}

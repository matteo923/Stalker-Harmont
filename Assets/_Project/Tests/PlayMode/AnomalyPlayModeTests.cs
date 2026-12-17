using System.Collections;
using System.Text.RegularExpressions;
using Harmont.Anomalies;
using Harmont.Core;
using Harmont.Items;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Test PlayMode d'AnomalyBase : une anomalie de test (volume 2 m, layer Anomaly) journalise
    /// le boulon qui tombe dedans et le joueur (prefab Player) qui y entre puis en sort.
    /// </summary>
    public sealed class AnomalyPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";

        /// <summary>Anomalie de test : journalise boulons et corps.</summary>
        sealed class LoggingAnomaly : AnomalyBase
        {
            public int BoltCount, EnterCount, StayCount, ExitCount;

            protected override void OnBoltEnter(BoltProjectile bolt)
            {
                BoltCount++;
                Debug.Log($"[Anomaly] Boulon entré : {bolt.name}");
            }

            protected override void OnBodyEnter(IDamageable body)
            {
                EnterCount++;
                Debug.Log($"[Anomaly] Corps entré : {((Component)body).name}");
            }

            protected override void OnBodyStay(IDamageable body) => StayCount++;

            protected override void OnBodyExit(IDamageable body)
            {
                ExitCount++;
                Debug.Log($"[Anomaly] Corps sorti : {((Component)body).name}");
            }
        }

        GameObject _player, _ground, _anomalyObject, _bolt;
        AnomalyConfig _config;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var go in new[] { _player, _ground, _anomalyObject, _bolt })
                if (go != null) Object.Destroy(go);
            if (_config != null) Object.Destroy(_config);
            yield return null;
        }

        [UnityTest]
        public IEnumerator TestAnomaly_LogsBoltAndPlayerEntering()
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
#else
            GameObject prefab = null;
#endif
            if (prefab == null) Assert.Ignore($"{PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");

            _ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _ground.transform.localScale = new Vector3(20f, 1f, 20f);
            _ground.transform.position = new Vector3(0f, -0.5f, 0f);

            _config = ScriptableObject.CreateInstance<AnomalyConfig>();
            _config.triggerSize = new Vector3(2f, 2f, 2f);
            _config.triggerCenter = new Vector3(0f, 1f, 0f);

            _anomalyObject = new GameObject("TestAnomaly");
            _anomalyObject.SetActive(false);
            _anomalyObject.transform.position = new Vector3(0f, 0f, 4f);
            var anomaly = _anomalyObject.AddComponent<LoggingAnomaly>();
            anomaly.SetConfig(_config);
            _anomalyObject.SetActive(true);

            Assert.AreEqual(LayerMask.NameToLayer("Anomaly"), _anomalyObject.layer, "Layer Anomaly attendue.");
            var box = _anomalyObject.GetComponent<BoxCollider>();
            Assert.IsTrue(box.isTrigger);
            Assert.GreaterOrEqual(Mathf.Min(box.size.x, Mathf.Min(box.size.y, box.size.z)), 1f);
            Assert.AreEqual(AnomalyState.Idle, anomaly.State);

            // Boulon lâché au-dessus de l'anomalie.
            _bolt = new GameObject("TestBolt");
            _bolt.SetActive(false);
            _bolt.layer = LayerMask.NameToLayer("Projectile");
            _bolt.AddComponent<SphereCollider>().radius = 0.05f;
            _bolt.AddComponent<Rigidbody>();
            var bolt = _bolt.AddComponent<BoltProjectile>();
            LogAssert.Expect(LogType.Log, new Regex(@"\[Anomaly\] Boulon entré : TestBolt"));
            bolt.Launch(new Vector3(0f, 3.5f, 4f), Quaternion.identity, Vector3.zero, Vector3.zero);

            float t = 0f;
            while (anomaly.BoltCount == 0 && t < 2f) { t += Time.deltaTime; yield return null; }
            Assert.AreEqual(1, anomaly.BoltCount, "Le boulon n'a pas été détecté.");
            Assert.AreEqual(0, anomaly.EnterCount, "Le boulon ne doit pas compter comme corps.");

            // Le joueur traverse l'anomalie (z 0 → 8).
            _player = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            _player.name = "Player";
            yield return new WaitForFixedUpdate();
            var cc = _player.GetComponent<CharacterController>();
            LogAssert.Expect(LogType.Log, new Regex(@"\[Anomaly\] Corps entré : Player"));
            LogAssert.Expect(LogType.Log, new Regex(@"\[Anomaly\] Corps sorti : Player"));

            t = 0f;
            while (_player.transform.position.z < 8f && t < 5f)
            {
                cc.Move(new Vector3(0f, -0.05f, 3f * Time.fixedDeltaTime));
                t += Time.fixedDeltaTime;
                yield return new WaitForFixedUpdate();
            }
            yield return new WaitForFixedUpdate();

            Assert.AreEqual(1, anomaly.EnterCount, "Le joueur doit entrer une seule fois.");
            Assert.Greater(anomaly.StayCount, 0, "OnBodyStay doit être appelé pendant la traversée.");
            Assert.AreEqual(1, anomaly.ExitCount, "Le joueur doit sortir une seule fois.");
            Assert.AreEqual(1, anomaly.BoltCount);
        }
    }
}

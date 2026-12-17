using System.Collections;
using Harmont.Anomalies;
using Harmont.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Test PlayMode du piège de GravityAnomaly avec le prefab Player : ressortir pendant la grâce (à la vitesse ralentie)
    /// ne coûte aucun PV et rend la vitesse ; rester au centre (arrêté juste après l'entrée) ne blesse pas avant la grâce, puis tue.
    /// </summary>
    public sealed class GravityAnomalyPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const float AnomalyZ = 4f;

        GameObject _player, _ground, _anomalyObject;
        AnomalyConfig _config;
        GravityAnomaly _anomaly;
        PlayerHealth _health;
        PlayerMotor _motor;
        CharacterController _cc;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var go in new[] { _player, _ground, _anomalyObject })
                if (go != null) Object.Destroy(go);
            if (_config != null) Object.Destroy(_config);
            yield return null;
        }

        IEnumerator Setup()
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
            _config.triggerSize = new Vector3(3f, 2.5f, 3f);
            _config.triggerCenter = new Vector3(0f, 1.25f, 0f);

            _anomalyObject = new GameObject("TestGravity");
            _anomalyObject.SetActive(false);
            _anomalyObject.transform.position = new Vector3(0f, 0f, AnomalyZ);
            _anomaly = _anomalyObject.AddComponent<GravityAnomaly>();
            _anomaly.SetConfig(_config);
            _anomalyObject.SetActive(true);

            _player = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            _health = _player.GetComponent<PlayerHealth>();
            _motor = _player.GetComponent<PlayerMotor>();
            _cc = _player.GetComponent<CharacterController>();
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(_health.Max, _health.Current);
        }

        bool Inside => _anomaly.TimeInside(_health) >= 0f;

        /// <summary>Un pas physique à la vitesse actuelle du PlayerMotor (ralentie dans l'anomalie), plaqué au sol.</summary>
        IEnumerator Step(float direction)
        {
            _cc.Move(new Vector3(0f, -0.05f, direction * _motor.CurrentMaxSpeed * Time.fixedDeltaTime));
            yield return new WaitForFixedUpdate();
        }

        [UnityTest]
        public IEnumerator EscapingDuringGrace_TakesNoDamage_AndRestoresSpeed()
        {
            yield return Setup();
            float walk = _motor.CurrentMaxSpeed;

            float timeout = 5f;
            while (!Inside && timeout > 0f) { timeout -= Time.fixedDeltaTime; yield return Step(1f); }
            Assert.IsTrue(Inside, "Le joueur doit entrer dans l'anomalie.");
            Assert.AreEqual(walk * (1f - _anomaly.SlowPercent / 100f), _motor.CurrentMaxSpeed, 0.001f, "Ralentissement de 60 % attendu.");

            // Encore 0,2 s vers l'avant, ralenti, puis demi-tour.
            for (float t = 0f; t < 0.2f; t += Time.fixedDeltaTime) yield return Step(1f);
            timeout = 2f;
            while (Inside && timeout > 0f) { timeout -= Time.fixedDeltaTime; yield return Step(-1f); }

            Assert.IsFalse(Inside, "Le joueur doit pouvoir ressortir.");
            Assert.AreEqual(_health.Max, _health.Current, "Ressortir pendant la grâce ne doit coûter aucun PV.");
            Assert.AreEqual(walk, _motor.CurrentMaxSpeed, 0.001f, "Le ralentissement doit cesser à la sortie.");
        }

        [UnityTest]
        public IEnumerator StayingInside_WaitsForGrace_ThenKills()
        {
            yield return Setup();

            // Entrer, avancer 0,2 s (ralenti) puis s'immobiliser dans la zone.
            float timeout = 5f;
            while (!Inside && timeout > 0f) { timeout -= Time.fixedDeltaTime; yield return Step(1f); }
            for (float t = 0f; t < 0.2f; t += Time.fixedDeltaTime) yield return Step(1f);
            Assert.IsTrue(Inside, "Le joueur doit être dans l'anomalie.");

            while (_anomaly.TimeInside(_health) < _anomaly.GraceDuration - 0.05f) yield return new WaitForFixedUpdate();
            Assert.AreEqual(_health.Max, _health.Current, "Aucun dégât pendant la grâce.");

            float start = Time.time;
            float limit = _anomaly.GraceDuration + _health.Max / _anomaly.DamagePerSecond + 1f;
            while (!_health.IsDead && Time.time - start < limit) yield return new WaitForFixedUpdate();
            Assert.IsTrue(_health.IsDead, "Rester dans l'anomalie doit tuer.");
            float expected = _health.Max / _anomaly.DamagePerSecond;
            Assert.AreEqual(expected, Time.time - start, 0.25f, "Mort attendue après environ Max / 35 s une fois la grâce écoulée.");
        }
    }
}

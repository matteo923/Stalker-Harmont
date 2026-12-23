using System.Collections;
using Harmont.Anomalies;
using Harmont.Morale;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Test PlayMode d'AnomalyRegistry : inscription automatique, IsDangerous, et contours des volumes
    /// affichés puis masqués par F2 ; un seul afficheur après chargement d'une scène.
    /// </summary>
    public sealed class AnomalyRegistryPlayModeTests
    {
        const string SceneForDisplayTest = "Assets/_Project/Scenes/TestRoom.unity";

        sealed class InertAnomaly : AnomalyBase { }

        GameObject _anomalyObject;
        AnomalyConfig _config;
        Keyboard _keyboard;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_anomalyObject != null) Object.Destroy(_anomalyObject);
            if (_config != null) Object.Destroy(_config);
            if (_keyboard != null) InputSystem.RemoveDevice(_keyboard);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Registry_TracksAnomalies_AndF2TogglesOutlines()
        {
            _config = ScriptableObject.CreateInstance<AnomalyConfig>();
            _config.triggerSize = new Vector3(2f, 2f, 2f);
            _config.triggerCenter = new Vector3(0f, 1f, 0f);

            _anomalyObject = new GameObject("RegistryAnomaly");
            _anomalyObject.SetActive(false);
            _anomalyObject.transform.position = new Vector3(10f, 0f, 0f);
            var anomaly = _anomalyObject.AddComponent<InertAnomaly>();
            anomaly.SetConfig(_config);
            Assert.IsFalse(Contains(anomaly), "Inactive : pas inscrite.");

            _anomalyObject.SetActive(true);
            Assert.IsTrue(Contains(anomaly), "Inscription automatique à l'activation.");

            // Volume : x ∈ [9, 11], y ∈ [0, 2].
            Assert.IsTrue(AnomalyRegistry.IsDangerous(new Vector3(10f, 1f, 0f), 0f), "Centre du volume.");
            Assert.IsTrue(AnomalyRegistry.IsDangerous(new Vector3(12f, 1f, 0f), 1.1f), "Sphère qui touche le bord.");
            Assert.IsFalse(AnomalyRegistry.IsDangerous(new Vector3(12f, 1f, 0f), 0.9f), "Sphère hors du volume.");
            Assert.AreSame(anomaly, AnomalyRegistry.FindDangerous(new Vector3(10f, 1f, 0f), 0.1f));

            _keyboard = InputSystem.AddDevice<Keyboard>();
            yield return null;
            Assert.IsNull(Outline(), "Contours masqués par défaut.");

            yield return PressF2();
            var outline = Outline();
            Assert.IsNotNull(outline, "F2 doit afficher le contour du volume.");
            Assert.IsTrue(outline.gameObject.activeInHierarchy);
            Assert.AreEqual(16, outline.positionCount);
            Debug.Log($"[Anomaly] Contour affiché : {outline.bounds.size}");

            yield return PressF2();
            Assert.IsFalse(outline.gameObject.activeInHierarchy, "F2 doit masquer le contour.");

            _anomalyObject.SetActive(false);
            Assert.IsFalse(Contains(anomaly), "Désinscription à la désactivation.");
        }

        [UnityTest]
        public IEnumerator SceneLoad_KeepsExactlyOneVolumeDisplay()
        {
#if UNITY_EDITOR
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(SceneForDisplayTest,
                new LoadSceneParameters(LoadSceneMode.Additive));
            Assert.IsNotNull(load, $"{SceneForDisplayTest} introuvable (Tools/Harmont/Build Field).");
            while (!load.isDone) yield return null;
            yield return null;

            int count = CountVolumeDisplays();
            Debug.Log($"[Anomaly] Afficheurs après chargement de scène : {count}");
            Assert.AreEqual(1, count, "Exactement un AnomalyVolumeDisplay par session de jeu.");

            AsyncOperation unload = SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(SceneForDisplayTest));
            while (unload != null && !unload.isDone) yield return null;
            if (MoralManager.Instance != null) Object.Destroy(MoralManager.Instance.gameObject); // persistant
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
            yield break;
#endif
        }

        /// <summary>Compte les afficheurs, DontSave compris (FindObjectsByType les ignore ; type interne : par nom).</summary>
        static int CountVolumeDisplays()
        {
            int count = 0;
            foreach (var behaviour in Resources.FindObjectsOfTypeAll<MonoBehaviour>())
                if (behaviour != null && behaviour.GetType().Name == "AnomalyVolumeDisplay") count++;
            return count;
        }

        IEnumerator PressF2()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.F2));
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            yield return null;
        }

        LineRenderer Outline()
        {
            var t = _anomalyObject.transform.Find("VolumeOutline");
            return t != null && t.gameObject.activeSelf ? t.GetComponent<LineRenderer>() : null;
        }

        static bool Contains(AnomalyBase anomaly)
        {
            foreach (var a in AnomalyRegistry.All)
                if (a == anomaly) return true;
            return false;
        }
    }
}

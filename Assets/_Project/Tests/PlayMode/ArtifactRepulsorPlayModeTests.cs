#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Items;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// Éclat (ArtifactRepulsor du prefab Player, artefact de Build Items) : chaque utilisation part en flash, repousse
    /// les IRepellable à moins de 5 m (pas au-delà) et retire une charge ; après 3 charges, plus d'utilisation.
    /// </summary>
    public sealed class ArtifactRepulsorPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string EclatPath = "Assets/_Project/ScriptableObjects/Items/Artifact_Eclat.asset";

        sealed class Dummy : MonoBehaviour, IRepellable
        {
            public int Hits;
            public float LastForce, LastDuration;

            public void RepelByArtifact(float force, float duration)
            {
                Hits++;
                LastForce = force;
                LastDuration = duration;
            }
        }

        readonly List<Object> _created = new();
        GameObject _player;
        ArtifactRepulsor _repulsor;
        ArtifactData _eclat;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _eclat = AssetDatabase.LoadAssetAtPath<ArtifactData>(EclatPath);
            Assert.IsNotNull(_eclat, $"{EclatPath} introuvable (Tools/Harmont/Build Items).");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Assert.IsNotNull(prefab, $"{PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(40f, 1f, 40f);
            _created.Add(floor);
            _player = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            _created.Add(_player);
            var cameraController = _player.GetComponent<Harmont.Player.PlayerCameraController>();
            if (cameraController != null) cameraController.enabled = false;

            var config = ScriptableObject.CreateInstance<InventoryConfig>();
            _created.Add(config);
            var inventory = _player.AddComponent<InventoryManager>();
            inventory.Initialize(config);
            Assert.IsTrue(inventory.TryAdd(_eclat));

            _repulsor = _player.GetComponent<ArtifactRepulsor>();
            Assert.IsNotNull(_repulsor, "ArtifactRepulsor absent du prefab Player (Tools/Harmont/Build Player).");
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _created) if (o != null) Object.Destroy(o);
            _created.Clear();
        }

        Dummy SpawnTarget(Vector3 position)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.transform.position = position;
            _created.Add(go);
            return go.AddComponent<Dummy>();
        }

        [Test]
        public void Eclat_HasThreeChargesAndFiveMetres()
        {
            Assert.AreEqual(3, _eclat.Repulse.charges);
            Assert.AreEqual(5f, _eclat.Repulse.radius, 1e-4f);
            Assert.AreEqual(3, _repulsor.ChargesLeft(_eclat));
            Assert.IsTrue(_repulsor.CanUse(_eclat));
        }

        [UnityTest]
        public IEnumerator Use_FlashesRepelsAndSpendsCharge()
        {
            var near = SpawnTarget(new Vector3(3f, 1.2f, 0f));
            var far = SpawnTarget(new Vector3(9f, 1.2f, 0f));
            yield return new WaitForFixedUpdate();

            Assert.IsTrue(_repulsor.Use(_eclat));
            Assert.IsTrue(_repulsor.IsFlashing, "Le flash ne part pas.");
            Assert.Greater(_repulsor.Flash.intensity, 0f);
            Assert.AreEqual(2, _repulsor.ChargesLeft(_eclat));
            Assert.AreEqual(1, near.Hits);
            Assert.AreEqual(_eclat.Repulse.force, near.LastForce, 1e-4f);
            Assert.AreEqual(_eclat.Repulse.duration, near.LastDuration, 1e-4f);
            Assert.AreEqual(0, far.Hits, "Cible hors du rayon repoussée.");

            yield return new WaitForSeconds(_eclat.Repulse.flashDuration + 0.1f);
            Assert.IsFalse(_repulsor.IsFlashing, "Le flash ne s'éteint pas.");
        }

        [Test]
        public void Charges_RunOut_ThenUseRefused()
        {
            Assert.IsTrue(_repulsor.Use(_eclat));
            Assert.IsTrue(_repulsor.Use(_eclat));
            Assert.IsTrue(_repulsor.Use(_eclat));
            Assert.AreEqual(0, _repulsor.ChargesLeft(_eclat));
            Assert.IsFalse(_repulsor.CanUse(_eclat));
            Assert.IsFalse(_repulsor.Use(_eclat));
        }
    }
}
#endif

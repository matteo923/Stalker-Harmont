#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Harmont.Items;
using Harmont.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// Visée de l'interaction (prefab Player, caméra TPS décalée sur l'épaule) : un petit artefact posé au sol et pris
    /// sous le réticule à portée de main est visé (« Ramasser ») ; le même artefact trop loin ne l'est pas.
    /// </summary>
    public sealed class InteractionAimPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string ArtifactPrefabPath = "Assets/_Project/Prefabs/Artifacts/Artifact_Goutte.prefab";

        readonly List<Object> _created = new();
        GameObject _player;
        PlayerInteractor _interactor;
        Transform _cameraTarget;
        Camera _camera;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Assert.IsNotNull(prefab, $"{PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(20f, 1f, 20f);
            _created.Add(floor);
            _player = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            _created.Add(_player);
            // La visée est pilotée par le test : orientation de la cible suivie par la caméra.
            var cameraController = _player.GetComponent<PlayerCameraController>();
            if (cameraController != null) cameraController.enabled = false;
            var config = ScriptableObject.CreateInstance<InventoryConfig>();
            _created.Add(config);
            _player.AddComponent<InventoryManager>().Initialize(config);
            _interactor = _player.GetComponent<PlayerInteractor>();
            _cameraTarget = _player.transform.Find("CameraTarget");
            _camera = _player.GetComponentInChildren<Camera>();
            Assert.IsNotNull(_cameraTarget, "CameraTarget absent du prefab Player.");
            Assert.IsNotNull(_camera, "Caméra absente du prefab Player.");
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _created) if (o != null) Object.Destroy(o);
            _created.Clear();
        }

        [UnityTest]
        public IEnumerator SmallArtifactOnGround_UnderReticle_IsFocused([Values(1.2f, 1.6f)] float distance)
        {
            var artifact = SpawnArtifact(distance);
            yield return AimAt(artifact);
            Assert.AreSame(artifact.GetComponent<WorldItem>(), _interactor.Current as WorldItem,
                $"Artefact au sol à {distance} m sous le réticule : il doit être visé.");
        }

        [UnityTest]
        public IEnumerator ArtifactOutOfReach_UnderReticle_IsNotFocused()
        {
            var artifact = SpawnArtifact(4f);
            yield return AimAt(artifact);
            Assert.IsNull(_interactor.Current, "Artefact à 4 m : hors de portée.");
        }

        GameObject SpawnArtifact(float distance)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ArtifactPrefabPath);
            Assert.IsNotNull(prefab, $"{ArtifactPrefabPath} introuvable (Tools/Harmont/Build Artifact Prefabs).");
            var artifact = Object.Instantiate(prefab, new Vector3(0f, 0f, distance), Quaternion.identity);
            _created.Add(artifact);
            return artifact;
        }

        /// <summary>Oriente la caméra jusqu'à placer le centre de l'artefact sous le réticule (centre de l'écran).</summary>
        IEnumerator AimAt(GameObject artifact)
        {
            Vector3 center = artifact.GetComponent<Collider>().bounds.center;
            for (int i = 0; i < 20; i++)
            {
                _cameraTarget.rotation = Quaternion.LookRotation(center - _camera.transform.position);
                yield return null;
            }
            Vector3 toCenter = (center - _camera.transform.position).normalized;
            Assert.Greater(Vector3.Dot(_camera.transform.forward, toCenter), 0.999f, "Réticule non posé sur l'artefact.");
            yield return null;
        }
    }
}
#endif

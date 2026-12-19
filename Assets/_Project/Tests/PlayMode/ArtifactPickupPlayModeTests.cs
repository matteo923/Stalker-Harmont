#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Harmont.Items;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>Prefabs Artifact_* (Tools/Harmont/Build Artifact Prefabs) : lueur pulsante, son, ramassage.</summary>
    public class ArtifactPickupPlayModeTests
    {
        const string PrefabFolder = "Assets/_Project/Prefabs/Artifacts";
        static readonly string[] Names = { "Goutte", "Braise", "Noeud" };
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created) if (o != null) Object.Destroy(o);
            created.Clear();
        }

        ArtifactPickup Spawn(string name)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/Artifact_{name}.prefab");
            Assert.IsNotNull(prefab, $"Artifact_{name}.prefab manquant (Tools/Harmont/Build Artifact Prefabs)");
            var go = Object.Instantiate(prefab);
            created.Add(go);
            return go.GetComponent<ArtifactPickup>();
        }

        [UnityTest]
        public IEnumerator GlowLightsTheDarkAndPulses([ValueSource(nameof(Names))] string name)
        {
            var pickup = Spawn(name);
            Assert.IsNotNull(pickup);
            Assert.IsNotNull(pickup.Artifact, "le WorldItem doit porter l'ArtifactData");
            yield return null;

            Light light = pickup.GlowLight;
            Assert.IsNotNull(light);
            Assert.IsTrue(light.isActiveAndEnabled);
            Assert.AreEqual(LightType.Point, light.type);
            Assert.Greater(light.intensity, 0f);
            Assert.AreEqual(pickup.Artifact.GlowRange, light.range, 1e-4f);

            var renderer = pickup.GetComponentInChildren<MeshRenderer>();
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            Color emission = block.GetColor(EmissionColorId);
            Assert.Greater(emission.maxColorComponent, 0.3f, "l'émission doit rester visible dans le noir");

            Assert.IsTrue(pickup.HumSource.isPlaying, "le bourdonnement doit jouer");
            Assert.AreEqual(1f, pickup.HumSource.spatialBlend);

            float min = float.MaxValue, max = float.MinValue;
            float end = Time.time + 1f / pickup.Artifact.GlowPulseHz;
            while (Time.time < end)
            {
                min = Mathf.Min(min, light.intensity);
                max = Mathf.Max(max, light.intensity);
                yield return null;
            }
            Assert.Greater(min, 0f, "la lueur ne s'éteint jamais");
            Assert.Greater(max - min, max * 0.3f, "la lueur doit pulser");
        }

        [UnityTest]
        public IEnumerator ArtifactIsPickedUp([ValueSource(nameof(Names))] string name)
        {
            var config = ScriptableObject.CreateInstance<InventoryConfig>();
            config.slotCount = 4;
            config.slotsPerRow = 4;
            config.maxWeightKg = 100f;
            created.Add(config);
            var player = new GameObject("Player");
            created.Add(player);
            var inventory = player.AddComponent<InventoryManager>();
            inventory.Initialize(config);

            var pickup = Spawn(name);
            var worldItem = pickup.GetComponent<WorldItem>();
            Assert.AreEqual($"Ramasser {pickup.Artifact.DisplayName}", worldItem.Prompt);
            Assert.IsTrue(worldItem.CanInteract(player));
            ArtifactData artifact = pickup.Artifact;

            worldItem.Interact(player);
            yield return null;

            Assert.AreEqual(1, inventory.Count(artifact));
            Assert.IsTrue(pickup == null, "l'artefact ramassé doit disparaître avec sa lueur");
        }
    }
}
#endif

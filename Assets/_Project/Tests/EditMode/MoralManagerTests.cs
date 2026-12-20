using System.Collections.Generic;
using Harmont.Morale;
using NUnit.Framework;
using UnityEngine;

namespace Harmont.Tests
{
    public class MoralManagerTests
    {
        GameObject go;
        MoralConfig config;
        MoralManager manager;
        List<(float score, MoralState state)> changes;

        [SetUp]
        public void SetUp()
        {
            config = ScriptableObject.CreateInstance<MoralConfig>(); // valeurs par défaut : 0..100, départ 60, 70/35/45
            go = new GameObject("MoralManagerTest");
            manager = go.AddComponent<MoralManager>();
            manager.Initialize(config);
            changes = new List<(float, MoralState)>();
            manager.OnMoralChanged += (s, st) => changes.Add((s, st));
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(config);
        }

        [Test]
        public void Starts_AtConfigStart_Medium()
        {
            Assert.AreEqual(60f, manager.Score);
            Assert.AreEqual(MoralState.Medium, manager.State);
            Assert.IsFalse(manager.IsUnstable);
            Assert.AreSame(manager, MoralManager.Instance);
        }

        [Test]
        public void Clamped_AtMaxAndMin()
        {
            manager.ModifyMoral(500f, "test haut");
            Assert.AreEqual(100f, manager.Score);
            manager.ModifyMoral(10f, "déjà au max");
            Assert.AreEqual(1, changes.Count, "aucun événement si le score ne bouge pas");

            manager.ModifyMoral(-500f, "test bas");
            Assert.AreEqual(0f, manager.Score);
            Assert.AreEqual((0f, MoralState.Low), changes[^1]);
        }

        [Test]
        public void Thresholds_HighMediumLow()
        {
            manager.ModifyMoral(10f, "seuil haut atteint"); // 70
            Assert.AreEqual(MoralState.High, manager.State);
            manager.ModifyMoral(-0.5f, "juste sous le seuil haut"); // 69.5
            Assert.AreEqual(MoralState.Medium, manager.State);
            manager.ModifyMoral(-34.5f, "seuil bas atteint"); // 35
            Assert.AreEqual(MoralState.Medium, manager.State);
            manager.ModifyMoral(-0.5f, "juste sous le seuil bas"); // 34.5
            Assert.AreEqual(MoralState.Low, manager.State);
        }

        [Test]
        public void Instability_BelowItsThreshold()
        {
            manager.ModifyMoral(-15f, "seuil d'instabilité"); // 45
            Assert.IsFalse(manager.IsUnstable);
            manager.ModifyMoral(-1f, "sous l'instabilité"); // 44
            Assert.IsTrue(manager.IsUnstable);
            Assert.AreEqual(MoralState.Medium, manager.State);
        }

        [Test]
        public void Event_CarriesScoreAndState()
        {
            manager.ModifyMoral(15f, "gain");
            manager.ModifyMoral(-50f, "perte");
            CollectionAssert.AreEqual(new[] { (75f, MoralState.High), (25f, MoralState.Low) }, changes);
        }

        [Test]
        public void Initialize_ResetsToStart()
        {
            manager.ModifyMoral(-30f, "perte");
            manager.Initialize(config);
            Assert.AreEqual(60f, manager.Score);
            Assert.AreEqual(0, manager.History.Count, "historique vidé");
        }

        [Test]
        public void History_RecordsReasonAndAppliedDelta()
        {
            manager.ModifyMoral(-10f, "cadavre");
            manager.ModifyMoral(100f, "repos"); // borné : +50
            manager.ModifyMoral(5f, "déjà au max"); // aucun changement, rien d'enregistré
            Assert.AreEqual(2, manager.History.Count);
            Assert.AreEqual("cadavre", manager.History[0].reason);
            Assert.AreEqual(-10f, manager.History[0].delta);
            Assert.AreEqual("repos", manager.History[1].reason);
            Assert.AreEqual(50f, manager.History[1].delta);
        }

        [Test]
        public void Snapshot_RestoresScoreAndHistory()
        {
            manager.ModifyMoral(-10f, "avant");
            MoralSnapshot snapshot = manager.CaptureSnapshot();
            manager.ModifyMoral(-30f, "après");
            changes.Clear();

            manager.RestoreSnapshot(snapshot);
            Assert.AreEqual(50f, manager.Score);
            Assert.AreEqual(1, manager.History.Count);
            Assert.AreEqual("avant", manager.History[0].reason);
            CollectionAssert.AreEqual(new[] { (50f, MoralState.Medium) }, changes, "événement levé à la restauration");

            manager.ModifyMoral(-5f, "encore");
            Assert.AreEqual(1, snapshot.history.Count, "la copie enregistrée ne suit pas l'historique vivant");
        }
    }
}

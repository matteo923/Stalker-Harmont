using System.Collections.Generic;
using Harmont.Core;
using Harmont.Save;
using Harmont.World;
using NUnit.Framework;
using UnityEngine;

namespace Harmont.Tests
{
    /// <summary>Horloge du monde : phases, événements dans l'ordre, passage de minuit, ciel et lumière continus.</summary>
    public sealed class WorldClockTests
    {
        readonly List<string> _events = new();
        WorldClockConfig _config;
        WorldClock _clock;

        [SetUp]
        public void SetUp()
        {
            EventBus.Clear();
            WorldClock.Clear();
            _events.Clear();
            _config = ScriptableObject.CreateInstance<WorldClockConfig>();
            _clock = new GameObject("Clock").AddComponent<WorldClock>();
            _clock.Config = _config;
            EventBus.Subscribe<DuskStarted>(_ => _events.Add("dusk"));
            EventBus.Subscribe<NightStarted>(_ => _events.Add("night"));
            EventBus.Subscribe<DawnStarted>(_ => _events.Add("dawn"));
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_clock.gameObject);
            Object.DestroyImmediate(_config);
            EventBus.Clear();
            WorldClock.Clear();
        }

        [Test]
        public void StartsAtThreePm_FortyMinuteDay()
        {
            Assert.AreEqual(15d, _clock.Hour);
            Assert.AreEqual(DayPhase.Day, _clock.Phase);
            Assert.AreEqual(40f, _config.dayMinutes);
        }

        [Test]
        public void SmallSteps_PublishEachPhaseOnce_AcrossMidnight()
        {
            for (int i = 0; i < 24000; i++) _clock.Advance(0.001d);
            CollectionAssert.AreEqual(new[] { "dusk", "night", "dawn" }, _events);
            Assert.AreEqual(15d, _clock.Hour, 1e-6);
        }

        [Test]
        public void BigStep_PublishesInOrder()
        {
            _clock.Advance(30d);
            CollectionAssert.AreEqual(new[] { "dusk", "night", "dawn", "dusk", "night" }, _events);
            Assert.AreEqual(21d, _clock.Hour, 1e-6);
        }

        [Test]
        public void Load_RestoresHour_WithoutEvents_OldFileStartsOver()
        {
            WorldClock.Saveable.LoadFrom(new SaveData { worldHour = 23.5d }, null);
            Assert.AreEqual(DayPhase.Night, _clock.Phase);
            Assert.IsEmpty(_events);

            var old = SaveData.FromJson("{\"version\":1,\"scene\":\"Assets/A.unity\",\"position\":{\"x\":0,\"y\":0,\"z\":0},\"health\":50}");
            WorldClock.Saveable.LoadFrom(old, null);
            Assert.AreEqual(15d, _clock.Hour);
            string broken = new SaveData { scene = "Assets/A.unity", worldHour = 25d }.ToJson();
            Assert.AreEqual(-1d, SaveData.FromJson(broken).worldHour);
        }

        [Test]
        public void LookAndLight_AreContinuous_AndLightStaysAboveHorizon()
        {
            const double step = 0.01d;
            WorldClockConfig.Look previous = _config.LookAt(0d);
            float previousIntensity = Intensity(0d, out Quaternion previousRotation);
            for (double hour = step; hour <= 24d; hour += step)
            {
                double wrapped = hour % 24d;
                WorldClockConfig.Look look = _config.LookAt(wrapped);
                float intensity = Intensity(wrapped, out Quaternion rotation);
                Assert.Less(Mathf.Abs(look.sky.grayscale - previous.sky.grayscale), 0.02f, $"Ciel à {hour:F2} h.");
                Assert.Less(Mathf.Abs(look.fog.grayscale - previous.fog.grayscale), 0.02f, $"Brouillard à {hour:F2} h.");
                Assert.Less(Mathf.Abs(intensity - previousIntensity), 0.05f, $"Lumière à {hour:F2} h.");
                Assert.LessOrEqual((rotation * Vector3.forward).y, 1e-4f, $"Lumière venue du sol à {hour:F2} h.");
                if (Quaternion.Angle(rotation, previousRotation) > 2f)
                    Assert.Less(Mathf.Max(intensity, previousIntensity), 0.03f, $"Saut visible à {hour:F2} h.");
                (previous, previousIntensity, previousRotation) = (look, intensity, rotation);
            }
        }

        [Test]
        public void Sun_RisesEast_SetsWest()
        {
            Assert.Less((_config.LightRotationAt(8d, out _) * Vector3.forward).x, -0.5f, "Matin : la lumière va vers l'ouest.");
            Assert.Greater((_config.LightRotationAt(18d, out _) * Vector3.forward).x, 0.5f, "Soir : la lumière va vers l'est.");
        }

        float Intensity(double hour, out Quaternion rotation)
        {
            rotation = _config.LightRotationAt(hour, out float fade);
            return _config.LookAt(hour).lightIntensity * fade;
        }
    }
}

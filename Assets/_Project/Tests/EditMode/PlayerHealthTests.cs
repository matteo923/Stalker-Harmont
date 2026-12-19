using System.Collections.Generic;
using Harmont.Core;
using Harmont.Player;
using NUnit.Framework;
using UnityEngine;

namespace Harmont.Tests
{
    public class PlayerHealthTests
    {
        GameObject go;
        PlayerHealth health;
        List<DamageTaken> damages;
        int deaths;

        [SetUp]
        public void SetUp()
        {
            EventBus.Clear();
            go = new GameObject("PlayerHealthTest");
            health = go.AddComponent<PlayerHealth>();
            damages = new List<DamageTaken>();
            deaths = 0;
            EventBus.Subscribe<DamageTaken>(damages.Add);
            EventBus.Subscribe<PlayerDied>(OnDied);
        }

        [TearDown]
        public void TearDown()
        {
            EventBus.Clear();
            Object.DestroyImmediate(go);
        }

        void OnDied(PlayerDied _) => deaths++;

        static DamageInfo Hit(float amount, DamageType type = DamageType.Physical) => new(amount, type);

        [Test]
        public void StartsFull_At100()
        {
            Assert.AreEqual(100f, health.Current);
            Assert.AreEqual(100f, health.Max);
            Assert.IsFalse(health.IsDead);
        }

        [Test]
        public void Resistance_ReducesOnlyItsType_ClampedAndFullBlocksEvent()
        {
            health.SetResistance(DamageType.Chemical, 0.5f);
            health.TakeDamage(Hit(10f, DamageType.Chemical));
            Assert.AreEqual(95f, health.Current, 1e-4f);
            Assert.AreEqual(5f, damages[0].amount, 1e-4f);
            health.TakeDamage(Hit(10f, DamageType.Physical));
            Assert.AreEqual(85f, health.Current, 1e-4f, "Autre type : dégâts entiers.");

            health.SetResistance(DamageType.Physical, 2f);
            Assert.AreEqual(1f, health.GetResistance(DamageType.Physical));
            health.TakeDamage(Hit(10f, DamageType.Physical));
            Assert.AreEqual(85f, health.Current, 1e-4f);
            Assert.AreEqual(2, damages.Count, "Coup entièrement résisté : pas de DamageTaken.");
        }

        [Test]
        public void TakeDamage_ReducesAndPublishesDamageTaken()
        {
            health.TakeDamage(Hit(30f, DamageType.Chemical));
            Assert.AreEqual(70f, health.Current);
            Assert.AreEqual(1, damages.Count);
            Assert.AreEqual(30f, damages[0].amount);
            Assert.AreEqual(DamageType.Chemical, damages[0].type);
            Assert.AreEqual(0, deaths);
        }

        [Test]
        public void ZeroOrNegativeDamage_Ignored()
        {
            health.TakeDamage(Hit(0f));
            health.TakeDamage(Hit(-5f));
            Assert.AreEqual(100f, health.Current);
            Assert.IsEmpty(damages);
        }

        [Test]
        public void LethalDamage_ClampsToZero_PublishesPlayerDiedOnce()
        {
            health.TakeDamage(Hit(150f, DamageType.Gravity));
            health.TakeDamage(Hit(10f));
            Assert.AreEqual(0f, health.Current);
            Assert.IsTrue(health.IsDead);
            Assert.AreEqual(1, deaths);
            Assert.AreEqual(1, damages.Count);
            Assert.AreEqual(100f, damages[0].amount);
        }

        [Test]
        public void Heal_CappedAtMax()
        {
            health.TakeDamage(Hit(40f));
            Assert.AreEqual(40f, health.Heal(60f));
            Assert.AreEqual(100f, health.Current);
            Assert.AreEqual(0f, health.Heal(10f));
        }

        [Test]
        public void Heal_IgnoredWhenDead()
        {
            health.TakeDamage(Hit(100f));
            Assert.AreEqual(0f, health.Heal(50f));
            Assert.IsTrue(health.IsDead);
        }
    }
}

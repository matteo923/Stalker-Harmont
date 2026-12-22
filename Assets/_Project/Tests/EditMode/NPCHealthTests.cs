using System.Collections.Generic;
using Harmont.AI;
using Harmont.Core;
using NUnit.Framework;
using UnityEngine;

namespace Harmont.Tests
{
    public class NPCHealthTests
    {
        // Loin de l'origine : un DamageInfo sans point ne doit pas toucher la tête par hasard.
        static readonly Vector3 Origin = new(50f, 0f, 50f);

        GameObject npc;
        GameObject killer;
        NPCHealthConfig config;
        NPCHealth health;
        List<NPCDied> deaths;

        [SetUp]
        public void SetUp()
        {
            EventBus.Clear();
            killer = new GameObject("Killer");
            npc = new GameObject("NPCHealthTest");
            npc.transform.position = Origin;
            var body = npc.AddComponent<CapsuleCollider>();
            body.center = new Vector3(0f, 0.75f, 0f);
            body.height = 1.5f;
            body.radius = 0.25f;

            var head = new GameObject("Head");
            head.transform.SetParent(npc.transform, false);
            head.transform.localPosition = new Vector3(0f, 1.7f, 0f);
            var headCollider = head.AddComponent<SphereCollider>();
            headCollider.radius = 0.12f;

            health = npc.AddComponent<NPCHealth>();
            config = ScriptableObject.CreateInstance<NPCHealthConfig>();
            health.Config = config;
            health.HeadCollider = headCollider;
            Physics.SyncTransforms();

            deaths = new List<NPCDied>();
            EventBus.Subscribe<NPCDied>(deaths.Add);
        }

        [TearDown]
        public void TearDown()
        {
            EventBus.Clear();
            Object.DestroyImmediate(npc);
            Object.DestroyImmediate(killer);
            Object.DestroyImmediate(config);
        }

        /// <summary>Tire à l'horizontale à la hauteur donnée, comme WeaponController : un vrai point d'impact.</summary>
        void Shoot(float height, float amount, DamageType type = DamageType.Physical)
        {
            Assert.IsTrue(Physics.Raycast(Origin + new Vector3(0f, height, -5f), Vector3.forward, out RaycastHit hit, 10f));
            var target = hit.collider.GetComponentInParent<IDamageable>();
            Assert.AreSame(health, target);
            target.TakeDamage(new DamageInfo(amount, type, killer, hit.point));
        }

        [Test]
        public void BodyHit_FullDamage_HeadHit_Doubled()
        {
            Assert.AreEqual(100f, health.Current);
            Shoot(1f, 20f);
            Assert.AreEqual(80f, health.Current, 1e-4f);
            Shoot(1.7f, 20f);
            Assert.AreEqual(40f, health.Current, 1e-4f);
            Assert.IsEmpty(deaths);
        }

        [Test]
        public void HeadMultiplier_OnlyForPhysicalDamage_AndActiveHead()
        {
            Shoot(1.7f, 10f, DamageType.Chemical);
            Assert.AreEqual(90f, health.Current, 1e-4f);
            health.HeadCollider.enabled = false;
            Shoot(1f, 10f);
            Assert.AreEqual(80f, health.Current, 1e-4f, "Tête désactivée : coup au corps.");
        }

        [Test]
        public void Config_SetsHealthAndHeadMultiplier()
        {
            config.maxHealth = 200f;
            config.headMultiplier = 3f;
            Assert.AreEqual(200f, health.Max);
            Assert.AreEqual(200f, health.Current);
            Shoot(1.7f, 20f);
            Assert.AreEqual(140f, health.Current, 1e-4f);
        }

        [Test]
        public void ZeroOrNegativeDamage_Ignored()
        {
            Shoot(1.7f, 0f);
            Shoot(1.7f, -5f);
            Assert.AreEqual(100f, health.Current);
        }

        [TestCase(Faction.Hostile)]
        [TestCase(Faction.Neutral)]
        [TestCase(Faction.Friendly)]
        public void Death_PublishesFactionAndKiller_Once(Faction faction)
        {
            health.Faction = faction;
            Shoot(1.7f, 60f);
            Shoot(1f, 10f);
            Assert.AreEqual(0f, health.Current);
            Assert.IsTrue(health.IsDead);
            Assert.AreEqual(1, deaths.Count);
            Assert.AreEqual(faction, deaths[0].faction);
            Assert.AreSame(killer, deaths[0].killer);
        }
    }
}

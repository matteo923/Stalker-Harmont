using Harmont.Core;
using NUnit.Framework;
using UnityEngine;

namespace Harmont.Tests
{
    public class EventBusTests
    {
        [SetUp]
        [TearDown]
        public void ClearBus() => EventBus.Clear();

        [Test]
        public void Subscribe_ThenPublish_DeliversEvent()
        {
            NoiseEmitted? received = null;
            void OnNoise(NoiseEmitted e) => received = e;

            EventBus.Subscribe<NoiseEmitted>(OnNoise);
            EventBus.Publish(new NoiseEmitted(new Vector3(1f, 2f, 3f), 5f));

            Assert.IsTrue(received.HasValue);
            Assert.AreEqual(new Vector3(1f, 2f, 3f), received.Value.position);
            Assert.AreEqual(5f, received.Value.radius);
        }

        [Test]
        public void Unsubscribe_StopsDelivery_AndOtherTypesAreIgnored()
        {
            int damageCalls = 0, deathCalls = 0;
            void OnDamage(DamageTaken e) => damageCalls++;
            void OnDeath(PlayerDied e) => deathCalls++;

            EventBus.Subscribe<DamageTaken>(OnDamage);
            EventBus.Subscribe<PlayerDied>(OnDeath);
            EventBus.Publish(new DamageTaken(10f, DamageType.Physical));
            EventBus.Unsubscribe<DamageTaken>(OnDamage);
            EventBus.Publish(new DamageTaken(10f, DamageType.Physical));

            Assert.AreEqual(1, damageCalls);
            Assert.AreEqual(0, deathCalls);
        }
    }
}

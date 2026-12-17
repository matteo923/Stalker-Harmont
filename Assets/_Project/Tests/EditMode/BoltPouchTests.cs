using System.Collections.Generic;
using Harmont.Items;
using NUnit.Framework;
using UnityEngine;

namespace Harmont.Tests
{
    public class BoltPouchTests
    {
        GameObject go;
        BoltPouch pouch;
        List<int> changes;

        [SetUp]
        public void SetUp()
        {
            go = new GameObject("BoltPouchTest");
            pouch = go.AddComponent<BoltPouch>();
            changes = new List<int>();
            pouch.Changed += changes.Add;
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(go);

        [Test]
        public void StartsWith20_Max30()
        {
            Assert.AreEqual(20, pouch.Count);
            Assert.AreEqual(30, pouch.Max);
        }

        [Test]
        public void TryConsume_DecrementsAndRaisesChanged()
        {
            Assert.IsTrue(pouch.TryConsume());
            Assert.AreEqual(19, pouch.Count);
            CollectionAssert.AreEqual(new[] { 19 }, changes);
        }

        [Test]
        public void TryConsume_WhenEmpty_FailsWithoutEvent()
        {
            for (int i = 0; i < 20; i++) Assert.IsTrue(pouch.TryConsume());
            Assert.IsTrue(pouch.IsEmpty);
            changes.Clear();

            Assert.IsFalse(pouch.TryConsume());
            Assert.AreEqual(0, pouch.Count);
            Assert.IsEmpty(changes);
        }

        [Test]
        public void Add_ClampsToMax_AndReturnsAddedAmount()
        {
            Assert.AreEqual(10, pouch.Add(50));
            Assert.AreEqual(30, pouch.Count);
            Assert.IsTrue(pouch.IsFull);
            CollectionAssert.AreEqual(new[] { 30 }, changes);
        }

        [Test]
        public void Add_WhenFull_AddsNothingWithoutEvent()
        {
            pouch.Add(10);
            changes.Clear();

            Assert.AreEqual(0, pouch.Add(1));
            Assert.AreEqual(30, pouch.Count);
            Assert.IsEmpty(changes);
        }

        [Test]
        public void Add_ZeroOrNegative_IsIgnored()
        {
            Assert.AreEqual(0, pouch.Add(0));
            Assert.AreEqual(0, pouch.Add(-5));
            Assert.AreEqual(20, pouch.Count);
            Assert.IsEmpty(changes);
        }
    }
}

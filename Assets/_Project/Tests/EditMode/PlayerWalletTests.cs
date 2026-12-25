using System.Collections.Generic;
using Harmont.Items;
using NUnit.Framework;
using UnityEngine;

namespace Harmont.Tests
{
    public class PlayerWalletTests
    {
        readonly List<int> changes = new List<int>();
        PlayerWallet wallet;

        [SetUp]
        public void SetUp()
        {
            changes.Clear();
            wallet = new GameObject("Wallet").AddComponent<PlayerWallet>();
            wallet.Changed += changes.Add;
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(wallet.gameObject);

        [Test]
        public void AddAndSpend_UpdateBalance_AndRaiseChanged()
        {
            Assert.AreEqual(0, wallet.Balance);
            wallet.Add(500);
            Assert.IsTrue(wallet.TrySpend(200));
            Assert.IsTrue(wallet.TrySpend(300), "tout le solde peut être dépensé");
            Assert.AreEqual(0, wallet.Balance);
            CollectionAssert.AreEqual(new[] { 500, 300, 0 }, changes);
        }

        [Test]
        public void Spend_IsRefused_WhenBalanceIsTooLow()
        {
            wallet.Add(100);
            changes.Clear();
            Assert.IsFalse(wallet.TrySpend(101));
            Assert.AreEqual(100, wallet.Balance);
            CollectionAssert.IsEmpty(changes);
        }

        [Test]
        public void NegativeOrZeroAmounts_NeverChangeBalance()
        {
            wallet.Add(100);
            changes.Clear();
            wallet.Add(-50);
            wallet.Add(0);
            Assert.IsFalse(wallet.TrySpend(-50));
            Assert.IsTrue(wallet.TrySpend(0), "gratuit");
            Assert.AreEqual(100, wallet.Balance);
            CollectionAssert.IsEmpty(changes);
        }

        [Test]
        public void Add_IsCapped_InsteadOfOverflowing()
        {
            wallet.Add(int.MaxValue);
            wallet.Add(10);
            Assert.AreEqual(int.MaxValue, wallet.Balance);
        }

        [Test]
        public void Restore_NeverGoesBelowZero()
        {
            wallet.Restore(250);
            Assert.AreEqual(250, wallet.Balance);
            wallet.Restore(-1);
            Assert.AreEqual(0, wallet.Balance);
        }
    }
}

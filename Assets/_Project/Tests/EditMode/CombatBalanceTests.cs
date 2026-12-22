using Harmont.Combat;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Harmont.Tests
{
    /// <summary>Équilibrage du combat : les armes livrées y sont reliées et suivent ses multiplicateurs sans délai.</summary>
    public sealed class CombatBalanceTests
    {
        const string WeaponsFolder = "Assets/_Project/ScriptableObjects/Weapons/";

        WeaponData _weapon;
        CombatBalance _balance;

        [SetUp]
        public void SetUp()
        {
            // Copies : les assets du projet ne sont pas modifiés.
            _weapon = Object.Instantiate(Load("Weapon_Pistol"));
            _balance = ScriptableObject.CreateInstance<CombatBalance>();
            var so = new SerializedObject(_weapon);
            so.FindProperty("balance").objectReferenceValue = _balance;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_weapon);
            Object.DestroyImmediate(_balance);
        }

        static WeaponData Load(string file) => AssetDatabase.LoadAssetAtPath<WeaponData>(WeaponsFolder + file + ".asset");

        [TestCase("Weapon_Pistol")]
        [TestCase("Weapon_AssaultRifle")]
        public void ProjectWeapons_ReferenceBalance(string file) =>
            Assert.IsNotNull(Load(file).Balance, "Relancer Tools/Harmont/Build Weapons.");

        [Test]
        public void DamageMultipliers_ApplyPerSide_Immediately()
        {
            Assert.AreEqual(_weapon.Damage, _weapon.DamageFor(CombatSide.Player), 1e-4f);
            _balance.playerDamageMultiplier = 2f;
            _balance.enemyDamageMultiplier = 0.5f;
            Assert.AreEqual(_weapon.Damage * 2f, _weapon.DamageFor(CombatSide.Player), 1e-4f);
            Assert.AreEqual(_weapon.Damage * 0.5f, _weapon.DamageFor(CombatSide.Enemy), 1e-4f);
        }

        [Test]
        public void EnemyFireRate_LeavesPlayerRateUnchanged()
        {
            _balance.enemyFireRateMultiplier = 2f;
            Assert.AreEqual(_weapon.SecondsPerShot * 0.5f, _weapon.SecondsPerShotFor(CombatSide.Enemy), 1e-4f);
            Assert.AreEqual(_weapon.SecondsPerShot, _weapon.SecondsPerShotFor(CombatSide.Player), 1e-4f);
        }
    }
}

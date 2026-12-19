#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using Harmont.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Harmont.Tests
{
    /// <summary>
    /// Artefact porté (ArtifactEquip du prefab Player, artefacts de Build Items) : porter puis retirer applique et
    /// annule chaque effet — Goutte +5 kg et endurance x0,9 ; Braise +0,5 PV/s, brûlure -50 % et lampe deux fois plus
    /// gourmande ; Noeud bruit des pas divisé par deux, vitesse -10 %, endurance x1,25 et chocs -20 %. Un seul artefact porté ; menu Porter / Retirer ; jeté = retiré.
    /// </summary>
    public sealed class ArtifactEquipPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string ItemsFolder = "Assets/_Project/ScriptableObjects/Items";

        readonly List<Object> _created = new();
        GameObject _player;
        InventoryManager _inventory;
        ArtifactEquip _equip;
        PlayerMotor _motor;
        Flashlight _flashlight;
        PlayerHealth _health;
        ArtifactData _goutte, _braise, _noeud;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _goutte = LoadArtifact("Artifact_Goutte");
            _braise = LoadArtifact("Artifact_Braise");
            _noeud = LoadArtifact("Artifact_Noeud");

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Assert.IsNotNull(prefab, $"{PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(20f, 1f, 20f);
            _created.Add(floor);
            _player = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            _created.Add(_player);
            var cameraController = _player.GetComponent<PlayerCameraController>();
            if (cameraController != null) cameraController.enabled = false;

            // Comme la scène : l'inventaire est ajouté au joueur.
            var config = ScriptableObject.CreateInstance<InventoryConfig>();
            _created.Add(config);
            _inventory = _player.AddComponent<InventoryManager>();
            _inventory.Initialize(config);
            _motor = _player.GetComponent<PlayerMotor>();
            _motor.SetInventory(_inventory);
            _flashlight = _player.GetComponentInChildren<Flashlight>();
            _health = _player.GetComponent<PlayerHealth>();
            _equip = _player.GetComponent<ArtifactEquip>();
            Assert.IsNotNull(_equip, "ArtifactEquip absent du prefab Player (Tools/Harmont/Build Player).");
            Assert.IsTrue(_inventory.TryAdd(_goutte));
            Assert.IsTrue(_inventory.TryAdd(_braise));
            Assert.IsTrue(_inventory.TryAdd(_noeud));
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _created) if (o != null) Object.Destroy(o);
            _created.Clear();
            foreach (var w in Object.FindObjectsByType<WorldItem>()) Object.Destroy(w.gameObject); // objets jetés
        }

        static ArtifactData LoadArtifact(string file)
        {
            var a = AssetDatabase.LoadAssetAtPath<ArtifactData>($"{ItemsFolder}/{file}.asset");
            Assert.IsNotNull(a, $"{file} introuvable (Tools/Harmont/Build Items).");
            return a;
        }

        [Test]
        public void Goutte_AddsFiveKg_RemovedOnUnequip()
        {
            float baseMax = _inventory.MaxWeightKg;
            Assert.IsTrue(_equip.Equip(_goutte));
            Assert.AreEqual(_goutte, _equip.Worn);
            Assert.AreEqual(baseMax + 5f, _inventory.MaxWeightKg, 1e-4f);
            Assert.IsTrue(_equip.Unequip());
            Assert.IsNull(_equip.Worn);
            Assert.AreEqual(baseMax, _inventory.MaxWeightKg, 1e-4f);
        }

        [UnityTest]
        public IEnumerator Braise_HealsHalfHpPerSecond_DoublesLampDrain_RemovedOnUnequip()
        {
            Assert.IsTrue(_flashlight.HasBattery, "FlashlightConfig non assignée.");
            _health.TakeDamage(new DamageInfo(50f, DamageType.Physical));
            _flashlight.SetOn(true);

            // Sans artefact : 1 s de charge par seconde, pas de régénération.
            float hp = _health.Current, charge = _flashlight.Charge;
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(hp, _health.Current, 1e-4f, "Pas de régénération sans artefact.");
            float neutralDrain = charge - _flashlight.Charge;

            Assert.IsTrue(_equip.Equip(_braise));
            Assert.AreEqual(2f, _flashlight.DrainMultiplier, 1e-4f);
            hp = _health.Current;
            charge = _flashlight.Charge;
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(0.5f, _health.Current - hp, 0.1f, "+0,5 PV/s porté.");
            Assert.AreEqual(neutralDrain * 2f, charge - _flashlight.Charge, 0.15f, "Lampe deux fois plus gourmande.");

            Assert.IsTrue(_equip.Unequip());
            Assert.AreEqual(1f, _flashlight.DrainMultiplier, 1e-4f);
            hp = _health.Current;
            charge = _flashlight.Charge;
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(hp, _health.Current, 1e-4f, "Régénération arrêtée une fois retiré.");
            Assert.AreEqual(neutralDrain, charge - _flashlight.Charge, 0.1f, "Consommation normale une fois retiré.");
        }

        [Test]
        public void Noeud_HalvesStepNoise_SlowsTenPercent_RemovedOnUnequip()
        {
            float baseNoise = _motor.RunNoiseRadius, baseSpeed = _motor.CurrentMaxSpeed;
            Assert.Greater(baseNoise, 0f);
            Assert.IsTrue(_equip.Equip(_noeud));
            Assert.AreEqual(baseNoise * 0.5f, _motor.RunNoiseRadius, 1e-4f);
            Assert.AreEqual(baseSpeed * 0.9f, _motor.CurrentMaxSpeed, 1e-4f);
            Assert.IsTrue(_equip.Unequip());
            Assert.AreEqual(baseNoise, _motor.RunNoiseRadius, 1e-4f);
            Assert.AreEqual(baseSpeed, _motor.CurrentMaxSpeed, 1e-4f);
        }

        [Test]
        public void Goutte_SlowsStaminaRecharge_RemovedOnUnequip()
        {
            var stamina = _player.GetComponent<PlayerStamina>();
            float neutral = RechargeOverOneSecond(stamina);
            Assert.IsTrue(_equip.Equip(_goutte));
            Assert.AreEqual(neutral * 0.9f, RechargeOverOneSecond(stamina), 1e-4f, "Endurance x0,9 portée.");
            Assert.IsTrue(_equip.Unequip());
            Assert.AreEqual(neutral, RechargeOverOneSecond(stamina), 1e-4f);
        }

        [Test]
        public void Braise_HalvesBurnDamage_RemovedOnUnequip()
        {
            Assert.IsTrue(_equip.Equip(_braise));
            _health.TakeDamage(new DamageInfo(10f, DamageType.Chemical));
            Assert.AreEqual(95f, _health.Current, 1e-4f, "Brûlure -50 % portée.");
            _health.TakeDamage(new DamageInfo(10f, DamageType.Gravity));
            Assert.AreEqual(85f, _health.Current, 1e-4f, "Gravité non résistée.");
            Assert.IsTrue(_equip.Unequip());
            _health.TakeDamage(new DamageInfo(10f, DamageType.Chemical));
            Assert.AreEqual(75f, _health.Current, 1e-4f, "Brûlure entière une fois retirée.");
        }

        [Test]
        public void Noeud_FasterStaminaRecharge_ResistsImpacts_RemovedOnUnequip()
        {
            var stamina = _player.GetComponent<PlayerStamina>();
            float neutral = RechargeOverOneSecond(stamina);
            Assert.IsTrue(_equip.Equip(_noeud));
            Assert.AreEqual(neutral * 1.25f, RechargeOverOneSecond(stamina), 1e-4f, "Endurance x1,25 portée.");
            _health.TakeDamage(new DamageInfo(10f, DamageType.Physical));
            Assert.AreEqual(92f, _health.Current, 1e-4f, "Chocs -20 % portés.");
            Assert.IsTrue(_equip.Unequip());
            Assert.AreEqual(neutral, RechargeOverOneSecond(stamina), 1e-4f);
            _health.TakeDamage(new DamageInfo(10f, DamageType.Physical));
            Assert.AreEqual(82f, _health.Current, 1e-4f, "Chocs entiers une fois retiré.");
        }

        /// <summary>Vide la jauge puis renvoie la recharge obtenue en 1 s.</summary>
        static float RechargeOverOneSecond(PlayerStamina stamina)
        {
            stamina.Tick(true, 100f);
            Assert.AreEqual(0f, stamina.Normalized);
            stamina.Tick(false, 1f);
            return stamina.Normalized;
        }

        [Test]
        public void OnlyOneWorn_SwitchingRemovesPreviousEffects()
        {
            float baseMax = _inventory.MaxWeightKg, baseSpeed = _motor.CurrentMaxSpeed;
            Assert.IsTrue(_equip.Equip(_goutte));
            Assert.IsTrue(_equip.Equip(_noeud));
            Assert.AreEqual(_noeud, _equip.Worn);
            Assert.AreEqual(baseMax, _inventory.MaxWeightKg, 1e-4f, "Goutte retirée en portant le Noeud.");
            Assert.AreEqual(baseSpeed * 0.9f, _motor.CurrentMaxSpeed, 1e-4f);
            Assert.IsTrue(_equip.Equip(_braise));
            Assert.AreEqual(baseSpeed, _motor.CurrentMaxSpeed, 1e-4f, "Noeud retiré en portant la Braise.");
            Assert.AreEqual(2f, _flashlight.DrainMultiplier, 1e-4f);
        }

        [UnityTest]
        public IEnumerator Menu_WearThenRemove_DropUnequips()
        {
            InventoryUI ui = BuildUI(_inventory);
            yield return null;
            float baseMax = _inventory.MaxWeightKg;
            int slot = SlotOf(_goutte);

            Assert.IsTrue(ui.OpenItemMenu(slot));
            Assert.IsTrue(ui.IsActionAvailable(ItemAction.Equip), "« Porter » proposé pour un artefact.");
            Assert.IsTrue(ui.ChooseAction(ItemAction.Equip));
            Assert.AreEqual(_goutte, _equip.Worn);
            Assert.AreEqual(baseMax + 5f, _inventory.MaxWeightKg, 1e-4f);

            Assert.IsTrue(ui.OpenItemMenu(slot));
            Assert.IsTrue(ui.ChooseAction(ItemAction.Equip), "« Retirer ».");
            Assert.IsNull(_equip.Worn);
            Assert.AreEqual(baseMax, _inventory.MaxWeightKg, 1e-4f);

            Assert.IsTrue(_equip.Equip(_goutte));
            Assert.IsTrue(ui.OpenItemMenu(slot));
            Assert.IsTrue(ui.ChooseAction(ItemAction.Drop));
            Assert.IsNull(_equip.Worn, "Jeter l'artefact porté le retire.");
            Assert.AreEqual(baseMax, _inventory.MaxWeightKg, 1e-4f);
        }

        int SlotOf(ItemData item)
        {
            foreach (var s in _inventory.Stacks)
                if (s.Item == item) return s.Slot;
            Assert.Fail($"{item.DisplayName} absent de l'inventaire.");
            return -1;
        }

        InventoryUI BuildUI(InventoryManager inventory)
        {
            var root = new GameObject("InventoryPanel", typeof(RectTransform), typeof(Canvas));
            _created.Add(root);
            root.SetActive(false);
            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(root.transform, false);
            var grid = new GameObject("Grid", typeof(RectTransform));
            grid.transform.SetParent(content.transform, false);
            var weight = new GameObject("Weight", typeof(RectTransform)).AddComponent<Text>();
            weight.transform.SetParent(content.transform, false);
            var details = new GameObject("Details", typeof(RectTransform)).AddComponent<Text>();
            details.transform.SetParent(content.transform, false);

            var ui = root.AddComponent<InventoryUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("content").objectReferenceValue = content;
            so.FindProperty("grid").objectReferenceValue = grid.transform;
            so.FindProperty("weightLabel").objectReferenceValue = weight;
            so.FindProperty("detailsLabel").objectReferenceValue = details;
            so.FindProperty("inventory").objectReferenceValue = inventory;
            so.ApplyModifiedPropertiesWithoutUndo();
            root.SetActive(true);
            return ui;
        }
    }
}
#endif

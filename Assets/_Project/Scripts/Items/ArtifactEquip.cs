using System;
using Harmont.Core;
using Harmont.Player;
using Harmont.Save;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Artefact porté (un seul à la fois, sur le joueur) : il reste dans l'inventaire et son
    /// <see cref="ArtifactData.WornEffect"/> s'applique tant qu'il est porté — poids transportable en plus
    /// (<see cref="InventoryManager.SetBonusWeight"/>), PV rendus par seconde (<see cref="PlayerHealth.Heal"/>),
    /// récupération d'endurance (<see cref="PlayerStamina.RechargeMultiplier"/>), résistances aux brûlures
    /// (<see cref="DamageType.Chemical"/>) et aux chocs (<see cref="DamageType.Physical"/>) via
    /// <see cref="PlayerHealth.SetResistance"/>, consommation de la lampe (<see cref="Flashlight.DrainMultiplier"/>), bruit des pas
    /// (<see cref="PlayerMotor.NoiseMultiplier"/>) et vitesse (modificateur de <see cref="PlayerMotor"/>).
    /// Porter un autre artefact retire d'abord le précédent ; retirer annule tout. L'artefact est retiré de lui-même
    /// quand il quitte l'inventaire (jeté, transféré). Composant désactivé : effets suspendus.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ArtifactEquip : MonoBehaviour, ISaveable
    {
        const string SpeedModifierId = "ArtifactWorn";

        [SerializeField, Tooltip("Inventaire qui contient l'artefact porté ; à défaut, celui de cet objet.")]
        InventoryManager inventory;
        [SerializeField, Tooltip("Vitesse et bruit des pas ; à défaut, celui de cet objet.")]
        PlayerMotor motor;
        [SerializeField, Tooltip("Lampe dont la consommation varie ; à défaut, cherchée sous cet objet.")]
        Flashlight flashlight;
        [SerializeField, Tooltip("PV rendus par l'artefact ; à défaut, ceux de cet objet.")]
        PlayerHealth health;
        [SerializeField, Tooltip("Endurance dont la recharge varie ; à défaut, celle de cet objet.")]
        PlayerStamina stamina;

        ArtifactData _worn;
        bool _applied;
        InventoryManager _bound;

        /// <summary>Levé quand l'artefact porté change (null = aucun).</summary>
        public event Action<ArtifactData> Changed;

        /// <summary>Artefact porté, null si aucun.</summary>
        public ArtifactData Worn => _worn;

        /// <summary>Inventaire (ajouté au joueur par la scène, d'où la recherche tardive).</summary>
        public InventoryManager Inventory => inventory != null ? inventory : inventory = GetComponent<InventoryManager>();

        PlayerMotor Motor => motor != null ? motor : motor = GetComponent<PlayerMotor>();
        Flashlight Lamp => flashlight != null ? flashlight : flashlight = GetComponentInChildren<Flashlight>(true);
        PlayerHealth Health => health != null ? health : health = GetComponent<PlayerHealth>();
        PlayerStamina Stamina => stamina != null ? stamina : stamina = GetComponent<PlayerStamina>();

        public bool IsWorn(ItemData item) => item != null && item == _worn;

        /// <summary>Vrai si l'objet est un artefact présent dans l'inventaire.</summary>
        public bool CanEquip(ItemData item) =>
            item is ArtifactData && Inventory != null && Inventory.Count(item) > 0;

        /// <summary>Porte <paramref name="artifact"/> (retire le précédent) ; faux s'il n'est pas dans l'inventaire.</summary>
        public bool Equip(ArtifactData artifact)
        {
            if (!CanEquip(artifact)) return false;
            if (artifact == _worn) return true;
            RemoveEffects();
            _worn = artifact;
            Bind();
            if (isActiveAndEnabled) ApplyEffects();
            Changed?.Invoke(_worn);
            return true;
        }

        /// <summary>Retire l'artefact porté et annule ses effets ; faux si aucun n'était porté.</summary>
        public bool Unequip()
        {
            if (_worn == null) return false;
            RemoveEffects();
            _worn = null;
            Changed?.Invoke(null);
            return true;
        }

        /// <summary>Retire <paramref name="artifact"/> s'il est porté, sinon le porte.</summary>
        public bool Toggle(ArtifactData artifact) => IsWorn(artifact) ? Unequip() : Equip(artifact);

        int ISaveable.LoadOrder => 1; // l'artefact doit déjà être dans l'inventaire

        void ISaveable.SaveTo(SaveData data) => data.worn = _worn != null ? _worn.Id : "";

        void ISaveable.LoadFrom(SaveData data, ISaveAssets assets)
        {
            Unequip();
            if (string.IsNullOrEmpty(data.worn)) return;
            if (!Equip(assets.FindItem(data.worn) as ArtifactData))
                Debug.LogWarning($"[Save] Artefact porté « {data.worn} » inconnu ou absent de l'inventaire : ignoré.", this);
        }

        void OnEnable()
        {
            Bind();
            if (_worn != null) ApplyEffects();
        }

        void OnDisable()
        {
            if (_bound != null) _bound.OnChanged -= OnInventoryChanged;
            _bound = null;
            RemoveEffects();
        }

        void Update()
        {
            if (!_applied) return;
            float rate = _worn.WornEffect.healthPerSecond;
            if (rate > 0f && Health != null) Health.Heal(rate * Time.deltaTime);
        }

        void Bind()
        {
            if (_bound == Inventory || !isActiveAndEnabled) return;
            if (_bound != null) _bound.OnChanged -= OnInventoryChanged;
            _bound = Inventory;
            if (_bound != null) _bound.OnChanged += OnInventoryChanged;
        }

        void OnInventoryChanged()
        {
            if (_worn != null && (Inventory == null || Inventory.Count(_worn) <= 0)) Unequip();
        }

        void ApplyEffects()
        {
            if (_applied || _worn == null) return;
            _applied = true;
            ArtifactWornEffect e = _worn.WornEffect;
            if (Inventory != null) Inventory.SetBonusWeight(e.carryWeightBonusKg);
            if (Lamp != null) Lamp.DrainMultiplier = e.flashlightDrainMultiplier;
            if (Stamina != null) Stamina.RechargeMultiplier = e.staminaRegenMultiplier;
            if (Health != null)
            {
                Health.SetResistance(DamageType.Chemical, e.burnResistance);
                Health.SetResistance(DamageType.Physical, e.impactResistance);
            }
            if (Motor != null)
            {
                Motor.NoiseMultiplier = e.footstepNoiseMultiplier;
                if (Mathf.Approximately(e.moveSpeedMultiplier, 1f)) Motor.RemoveSpeedModifier(SpeedModifierId);
                else Motor.AddSpeedModifier(SpeedModifierId, e.moveSpeedMultiplier);
            }
        }

        void RemoveEffects()
        {
            if (!_applied) return;
            _applied = false;
            if (Inventory != null) Inventory.SetBonusWeight(0f);
            if (Lamp != null) Lamp.DrainMultiplier = 1f;
            if (Stamina != null) Stamina.RechargeMultiplier = 1f;
            if (Health != null)
            {
                Health.SetResistance(DamageType.Chemical, 0f);
                Health.SetResistance(DamageType.Physical, 0f);
            }
            if (Motor != null)
            {
                Motor.NoiseMultiplier = 1f;
                Motor.RemoveSpeedModifier(SpeedModifierId);
            }
        }
    }
}

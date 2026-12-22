using System;
using Harmont.Core;
using UnityEngine;

namespace Harmont.AI
{
    /// <summary>
    /// Points de vie d'un PNJ et sa faction. Un coup physique dont le point d'impact est sur
    /// <see cref="headCollider"/> compte <see cref="headMultiplier"/> fois. Publie <see cref="NPCDied"/>
    /// une seule fois à 0 PV, avec l'auteur du coup fatal ; mort, il ignore les dégâts.
    /// </summary>
    public sealed class NPCHealth : MonoBehaviour, IDamageable
    {
        /// <summary>Écart toléré entre le point d'impact et la surface de la tête, en mètres.</summary>
        const float HeadTolerance = 0.01f;

        [SerializeField] Faction faction = Faction.Neutral;
        [SerializeField, Min(1f)] float maxHealth = 100f;
        [SerializeField, Min(1f), Tooltip("Multiplicateur des dégâts physiques reçus à la tête.")]
        float headMultiplier = 2f;
        [SerializeField, Tooltip("Collider de la tête (sphère, capsule, boîte ou maillage convexe). Vide : pas de tir à la tête.")]
        Collider headCollider;

        float current;
        bool initialized;

        /// <summary>Nouvelle valeur de PV après un coup.</summary>
        public event Action<float> Changed;

        public Faction Faction { get => faction; set => faction = value; }
        public Collider HeadCollider { get => headCollider; set => headCollider = value; }
        public float Current { get { EnsureInitialized(); return current; } }
        public float Max => maxHealth;
        public bool IsDead => Current <= 0f;

        void Awake() => EnsureInitialized();

        public void TakeDamage(in DamageInfo info)
        {
            EnsureInitialized();
            if (current <= 0f || info.amount <= 0f) return;

            float amount = IsHeadHit(info) ? info.amount * headMultiplier : info.amount;
            current = Mathf.Max(0f, current - amount);
            Changed?.Invoke(current);
            if (current <= 0f) EventBus.Publish(new NPCDied(faction, info.source));
        }

        bool IsHeadHit(in DamageInfo info)
        {
            // Collider désactivé : ClosestPoint rendrait le point lui-même, donc toujours la tête.
            if (info.type != DamageType.Physical || headCollider == null
                || !headCollider.enabled || !headCollider.gameObject.activeInHierarchy) return false;
            Vector3 closest = headCollider.ClosestPoint(info.point);
            return (closest - info.point).sqrMagnitude <= HeadTolerance * HeadTolerance;
        }

        void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;
            current = maxHealth;
        }
    }
}

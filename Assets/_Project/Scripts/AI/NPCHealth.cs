using System;
using Harmont.Core;
using UnityEngine;

namespace Harmont.AI
{
    /// <summary>
    /// Points de vie d'un PNJ et sa faction. Un coup physique dont le point d'impact est sur
    /// <see cref="headCollider"/> compte <see cref="NPCHealthConfig.headMultiplier"/> fois. Publie <see cref="NPCDied"/>
    /// une seule fois à 0 PV, avec l'auteur du coup fatal ; mort, il ignore les dégâts.
    /// </summary>
    public sealed class NPCHealth : MonoBehaviour, IDamageable
    {
        /// <summary>Écart toléré entre le point d'impact et la surface de la tête, en mètres.</summary>
        const float HeadTolerance = 0.01f;

        [SerializeField] NPCHealthConfig config;
        [SerializeField] Faction faction = Faction.Neutral;
        [SerializeField, Tooltip("Collider de la tête (sphère, capsule, boîte ou maillage convexe). Vide : pas de tir à la tête.")]
        Collider headCollider;

        float current;
        bool initialized;

        /// <summary>Nouvelle valeur de PV après un coup.</summary>
        public event Action<float> Changed;

        public NPCHealthConfig Config { get => config; set => config = value; }
        public Faction Faction { get => faction; set => faction = value; }
        public Collider HeadCollider { get => headCollider; set => headCollider = value; }
        public float Current { get { EnsureInitialized(); return current; } }
        public float Max => config != null ? config.maxHealth : 0f;
        /// <summary>Auteur du dernier coup reçu ; null si inconnu. À jour quand <see cref="Changed"/> est levé.</summary>
        public GameObject LastAttacker => LastHit.source;
        /// <summary>Dernier coup reçu ; à jour quand <see cref="Changed"/> est levé.</summary>
        public DamageInfo LastHit { get; private set; }
        public bool IsDead => Current <= 0f && initialized;

        void Awake()
        {
            if (config == null)
            {
                Debug.LogError("[NPCHealth] Réglages manquants.", this);
                enabled = false;
                return;
            }
            EnsureInitialized();
        }

        public void TakeDamage(in DamageInfo info)
        {
            EnsureInitialized();
            if (!initialized || current <= 0f || info.amount <= 0f) return;

            float amount = IsHeadHit(info) ? info.amount * config.headMultiplier : info.amount;
            current = Mathf.Max(0f, current - amount);
            LastHit = info;
            Changed?.Invoke(current);
            if (current <= 0f) EventBus.Publish(new NPCDied(faction, info.source));
        }

        /// <summary>
        /// Déjà mort lors d'une visite précédente : <see cref="Changed"/> est levé, sans coup ni auteur, mais pas
        /// <see cref="NPCDied"/>, la mort ayant déjà compté.
        /// </summary>
        public void RestoreDead()
        {
            EnsureInitialized();
            if (!initialized || current <= 0f) return;
            current = 0f;
            LastHit = default;
            Changed?.Invoke(current);
        }

        /// <summary>Reprise au point de contrôle : ce PNJ, mort ou blessé, retrouve ces PV ; <see cref="Changed"/> est levé, sans coup ni auteur.</summary>
        internal void Restore(float value)
        {
            EnsureInitialized();
            if (!initialized || value <= 0f || Mathf.Approximately(current, value)) return;
            current = Mathf.Min(value, Max);
            LastHit = default;
            Changed?.Invoke(current);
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
            if (initialized || config == null) return;
            initialized = true;
            current = config.maxHealth;
        }
    }
}

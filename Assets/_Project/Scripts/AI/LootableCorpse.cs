using Harmont.Core;
using Harmont.Items;
using Harmont.Morale;
using UnityEngine;

namespace Harmont.AI
{
    /// <summary>
    /// Cadavre fouillable : le <see cref="LootContainer"/> du PNJ, fermé de son vivant, s'ouvre à sa mort
    /// (<see cref="NPCHealth"/>). Le butin est tiré de <see cref="table"/> dès le réveil et non à la mort : les points de
    /// contrôle enregistrent ainsi un corps plein, qu'une reprise de partie ne vide pas.
    /// Prendre un objet sur un innocent (Neutre ou Amical) coûte de la morale, une seule fois par cadavre ; une reprise
    /// de partie, qui rend le butin et la morale, remet aussi ce malus dans l'état du point de contrôle.
    /// </summary>
    [RequireComponent(typeof(NPCHealth), typeof(LootContainer))]
    public sealed class LootableCorpse : MonoBehaviour
    {
        [SerializeField, Tooltip("Table de butin du PNJ.")] LootTable table;
        [SerializeField, Tooltip("Graine du butin de ce corps ; 0 : au hasard à chaque partie.")] int seed;
        [SerializeField, Min(0f), Tooltip("Morale perdue au premier objet pris sur un innocent.")] float innocentMoralLoss = 10f;
        [SerializeField, Tooltip("Raison notée dans l'historique de la morale.")] string innocentLootReason = "Looted innocent";

        NPCHealth _health;
        LootContainer _container;
        CheckpointSystem _checkpoints;
        int _units; // unités dans le corps au dernier changement : une baisse = un objet pris
        bool _penalized, _savedPenalized;

        public LootTable Table => table;
        public LootContainer Container => _container;
        /// <summary>Vrai si ce corps a déjà coûté de la morale.</summary>
        public bool Penalized => _penalized;

        void Awake()
        {
            _health = GetComponent<NPCHealth>();
            _container = GetComponent<LootContainer>();
            _container.enabled = false; // un vivant ne se fouille pas
            if (table == null)
            {
                Debug.LogError("[LootableCorpse] Table de butin manquante (Build NPC Stalker).", this);
                enabled = false;
                return;
            }
            Fill(seed != 0 ? seed : Random.Range(1, int.MaxValue));
        }

        void OnEnable()
        {
            _health.Changed += OnHealthChanged;
            _container.Inventory.OnChanged += OnContentsChanged;
            _units = CountUnits();
            if (_checkpoints == null) _checkpoints = FindAnyObjectByType<CheckpointSystem>();
            if (_checkpoints == null) return;
            _checkpoints.Reached += OnCheckpointReached;
            _checkpoints.Restored += OnCheckpointRestored;
        }

        void OnDisable()
        {
            _health.Changed -= OnHealthChanged;
            _container.Inventory.OnChanged -= OnContentsChanged;
            if (_checkpoints == null) return;
            _checkpoints.Reached -= OnCheckpointReached;
            _checkpoints.Restored -= OnCheckpointRestored;
        }

        /// <summary>Remplace le butin par celui que la table donne pour <paramref name="lootSeed"/>.</summary>
        public void Fill(int lootSeed)
        {
            _units = 0; // un butin remplacé n'est pas un objet pris
            _container.SetContents(table.Roll(lootSeed));
        }

        /// <summary>Malus déjà compté, ou non, lors d'une visite précédente de la scène.</summary>
        internal void RestorePenalized(bool value) => _penalized = _savedPenalized = value;

        void OnHealthChanged(float value)
        {
            _container.enabled = value <= 0f; // refermé si une reprise le ranime
        }

        void OnContentsChanged()
        {
            int before = _units;
            _units = CountUnits();
            if (_units >= before || _penalized || !_health.IsDead || _health.Faction == Faction.Hostile) return;
            _penalized = true;
            if (MoralManager.Instance != null)
                MoralManager.Instance.ModifyMoral(-innocentMoralLoss, innocentLootReason);
        }

        int CountUnits()
        {
            int total = 0;
            foreach (InventoryStack stack in _container.Inventory.Stacks) total += stack.Amount;
            return total;
        }

        void OnCheckpointReached(Checkpoint _) => _savedPenalized = _penalized;

        // Levé après la restauration des conteneurs puis de la morale : un malus compté entre-temps est déjà effacé.
        void OnCheckpointRestored() => _penalized = _savedPenalized;
    }
}

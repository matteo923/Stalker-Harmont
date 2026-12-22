using Harmont.Items;
using UnityEngine;

namespace Harmont.AI
{
    /// <summary>
    /// Cadavre fouillable : le <see cref="LootContainer"/> du PNJ, fermé de son vivant, s'ouvre à sa mort
    /// (<see cref="NPCHealth"/>). Le butin est tiré de <see cref="table"/> dès le réveil et non à la mort : les points de
    /// contrôle enregistrent ainsi un corps plein, qu'une reprise de partie ne vide pas.
    /// </summary>
    [RequireComponent(typeof(NPCHealth), typeof(LootContainer))]
    public sealed class LootableCorpse : MonoBehaviour
    {
        [SerializeField, Tooltip("Table de butin du PNJ.")] LootTable table;
        [SerializeField, Tooltip("Graine du butin de ce corps ; 0 : au hasard à chaque partie.")] int seed;

        NPCHealth _health;
        LootContainer _container;

        public LootTable Table => table;
        public LootContainer Container => _container;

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

        void OnEnable() => _health.Changed += OnHealthChanged;

        void OnDisable() => _health.Changed -= OnHealthChanged;

        /// <summary>Remplace le butin par celui que la table donne pour <paramref name="lootSeed"/>.</summary>
        public void Fill(int lootSeed) => _container.SetContents(table.Roll(lootSeed));

        void OnHealthChanged(float value)
        {
            if (value <= 0f) _container.enabled = true;
        }
    }
}

using System;
using Harmont.Save;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Portefeuille du joueur : solde jamais négatif, argent de départ de <see cref="EconomyConfig"/>, conservé entre les scènes avec le joueur.
    /// <see cref="Changed"/> est levé (nouveau solde) uniquement quand le solde change.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerWallet : MonoBehaviour, ISaveable
    {
        [SerializeField, Tooltip("Argent de départ ; vide = aucun.")]
        EconomyConfig economy;

        /// <summary>Nouveau solde après un changement.</summary>
        public event Action<int> Changed;

        public int Balance { get; private set; }

        // En Awake, avant que le CheckpointSystem n'enregistre l'état de départ.
        void Awake()
        {
            if (economy != null) Add(economy.startingMoney);
        }

        /// <summary>Ajoute <paramref name="amount"/> au solde, plafonné à int.MaxValue ; sans effet si le montant n'est pas positif.</summary>
        public void Add(int amount)
        {
            if (amount > 0) SetBalance(amount > int.MaxValue - Balance ? int.MaxValue : Balance + amount);
        }

        /// <summary>Vrai si le solde couvre <paramref name="amount"/> ; faux pour un montant négatif.</summary>
        public bool CanAfford(int amount) => amount >= 0 && amount <= Balance;

        /// <summary>Retire <paramref name="amount"/> en entier, ou rien (faux) si le solde ne suffit pas ou si le montant est négatif.</summary>
        public bool TrySpend(int amount)
        {
            if (!CanAfford(amount)) return false;
            SetBalance(Balance - amount);
            return true;
        }

        /// <summary>Fixe le solde (au moins 0) : reprise à un point de contrôle.</summary>
        public void Restore(int balance) => SetBalance(Mathf.Max(0, balance));

        void ISaveable.SaveTo(SaveData data) => data.money = Balance;

        void ISaveable.LoadFrom(SaveData data, ISaveAssets assets) => Restore(data.money);

        void SetBalance(int value)
        {
            if (value == Balance) return;
            Balance = value;
            Changed?.Invoke(value);
        }
    }
}

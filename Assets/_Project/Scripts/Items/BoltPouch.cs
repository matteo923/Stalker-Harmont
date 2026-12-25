using System;
using Harmont.Save;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Sacoche de boulons du joueur : stock borné entre 0 et <see cref="Max"/>, départ à <see cref="startCount"/>.
    /// <see cref="Changed"/> est levé (nouveau total) uniquement quand le total change.
    /// </summary>
    public class BoltPouch : MonoBehaviour, ISaveable
    {
        [SerializeField, Min(0)] int startCount = 20;
        [SerializeField, Min(1)] int maxCount = 30;

        int count;
        bool initialized;

        /// <summary>Nouveau nombre de boulons après un changement.</summary>
        public event Action<int> Changed;

        public int Count { get { EnsureInitialized(); return count; } }
        public int Max => maxCount;
        public bool IsFull => Count >= maxCount;
        public bool IsEmpty => Count <= 0;

        void Awake() => EnsureInitialized();

        void OnValidate()
        {
            if (maxCount < 1) maxCount = 1;
            startCount = Mathf.Clamp(startCount, 0, maxCount);
        }

        /// <summary>Retire un boulon s'il en reste un ; false si la sacoche est vide.</summary>
        public bool TryConsume()
        {
            EnsureInitialized();
            if (count <= 0) return false;
            SetCount(count - 1);
            return true;
        }

        /// <summary>Ajoute jusqu'à <paramref name="amount"/> boulons dans la limite de Max ; renvoie le nombre réellement ajouté.</summary>
        public int Add(int amount)
        {
            EnsureInitialized();
            if (amount <= 0) return 0;
            int added = Mathf.Min(amount, maxCount - count);
            if (added > 0) SetCount(count + added);
            return added;
        }

        /// <summary>Fixe le nombre de boulons (borné à [0, Max]) : reprise à un point de contrôle.</summary>
        public void Restore(int value)
        {
            EnsureInitialized();
            value = Mathf.Clamp(value, 0, maxCount);
            if (value != count) SetCount(value);
        }

        void ISaveable.SaveTo(SaveData data) => data.bolts = Count;

        void ISaveable.LoadFrom(SaveData data, ISaveAssets assets) => Restore(data.bolts);

        void SetCount(int value)
        {
            count = value;
            Changed?.Invoke(count);
        }

        void EnsureInitialized()
        {
            if (initialized) return;
            count = Mathf.Clamp(startCount, 0, maxCount);
            initialized = true;
        }
    }
}

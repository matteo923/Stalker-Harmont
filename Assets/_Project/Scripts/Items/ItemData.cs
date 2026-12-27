using System;
using System.Collections.Generic;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>Catégorie d'un objet d'inventaire.</summary>
    public enum ItemCategory
    {
        Soin,
        Munition,
        Artefact,
        Quete,
        Divers
    }

    /// <summary>Définition d'un objet d'inventaire : identité, encombrement, pile et valeur.</summary>
    [CreateAssetMenu(menuName = "Harmont/Items/Item", fileName = "Item")]
    public class ItemData : ScriptableObject
    {
        public const int MinSize = 1;
        public const int MaxSize = 2;

        [SerializeField, Tooltip("Identifiant unique, stable (utilisé par les sauvegardes et la base).")]
        string id;
        [SerializeField] string displayName;
        [SerializeField, TextArea(3, 10)] string description;
        [SerializeField] Sprite icon;
        [SerializeField, Min(0f), Tooltip("Poids d'une unité, en kg.")]
        float weightKg = 0.1f;
        [SerializeField, Range(MinSize, MaxSize), Tooltip("Cases occupées dans l'inventaire.")]
        int size = MinSize;
        [SerializeField, Min(1), Tooltip("Nombre maximal d'unités par pile.")]
        int maxStack = 1;
        [SerializeField] ItemCategory category = ItemCategory.Divers;
        [SerializeField, Min(0), Tooltip("Prix de vente d'une unité.")]
        int sellValue;
        [SerializeField, Tooltip("Effet à l'utilisation depuis l'inventaire ; vide = objet non utilisable.")]
        ItemEffect effect;
        [SerializeField, Tooltip("Notes et enregistrements contenus dans l'objet, versés dans le PDA dès qu'il est ramassé (ItemNoteArchiver).")]
        NoteData[] notes = Array.Empty<NoteData>();

        public IReadOnlyList<NoteData> Notes => notes;
        public ItemEffect Effect => effect;
        public string Id => id;
        public string DisplayName => displayName;
        public string Description => description;
        public Sprite Icon => icon;
        public float WeightKg => weightKg;
        public int Size => size;
        public int MaxStack => maxStack;
        public ItemCategory Category => category;
        public int SellValue => sellValue;
        public bool IsStackable => maxStack > 1;

        protected virtual void OnValidate()
        {
            if (id != null) id = id.Trim();
            weightKg = Mathf.Max(0f, weightKg);
            size = Mathf.Clamp(size, MinSize, MaxSize);
            maxStack = Mathf.Max(1, maxStack);
            sellValue = Mathf.Max(0, sellValue);
        }
    }
}

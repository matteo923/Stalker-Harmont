using System;
using System.Collections.Generic;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>Catalogue des objets : recherche par id, ids vides ou en double signalés.</summary>
    [CreateAssetMenu(menuName = "Harmont/Items/Item Database", fileName = "ItemDatabase")]
    public sealed class ItemDatabase : ScriptableObject
    {
        [SerializeField] List<ItemData> items = new List<ItemData>();

        Dictionary<string, ItemData> byId;

        public IReadOnlyList<ItemData> Items => items;
        public int Count => items.Count;

        /// <summary>Objet portant cet id, ou null.</summary>
        public ItemData Get(string id)
        {
            return TryGet(id, out var item) ? item : null;
        }

        public bool TryGet(string id, out ItemData item)
        {
            item = null;
            if (string.IsNullOrEmpty(id)) return false;
            EnsureIndex();
            return byId.TryGetValue(id, out item);
        }

        public bool Contains(string id) => TryGet(id, out _);

        /// <summary>Ids présents plusieurs fois dans la liste (le premier objet l'emporte à la recherche).</summary>
        public List<string> FindDuplicateIds()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var duplicates = new List<string>();
            foreach (var item in items)
            {
                if (item == null || string.IsNullOrEmpty(item.Id)) continue;
                if (!seen.Add(item.Id) && !duplicates.Contains(item.Id)) duplicates.Add(item.Id);
            }
            return duplicates;
        }

        /// <summary>Reconstruit l'index et signale dans la console ids vides et doublons.</summary>
        public void Rebuild()
        {
            byId = new Dictionary<string, ItemData>(items.Count, StringComparer.Ordinal);
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item == null) continue;
                if (string.IsNullOrEmpty(item.Id))
                {
                    Debug.LogWarning($"[ItemDatabase] {name} : l'objet '{item.name}' (index {i}) n'a pas d'id.", this);
                    continue;
                }
                if (byId.TryGetValue(item.Id, out var first))
                {
                    Debug.LogWarning($"[ItemDatabase] {name} : id en double '{item.Id}' ('{first.name}' et '{item.name}', index {i}) ; '{first.name}' est conservé.", this);
                    continue;
                }
                byId.Add(item.Id, item);
            }
        }

        void EnsureIndex()
        {
            if (byId == null) Rebuild();
        }

        void OnEnable() => byId = null;

        void OnValidate() => byId = null;
    }
}

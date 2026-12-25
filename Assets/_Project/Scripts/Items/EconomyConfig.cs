using System;
using System.Collections.Generic;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Réglages d'économie communs à toutes les boutiques : argent de départ, prix d'achat et part de la valeur
    /// de vente (<see cref="ItemData.SellValue"/>) payée au rachat. Lu à chaque transaction : un prix se change
    /// dans l'Inspector, même en jeu.
    /// </summary>
    [CreateAssetMenu(menuName = "Harmont/Items/Economy Config", fileName = "EconomyConfig")]
    public sealed class EconomyConfig : ScriptableObject
    {
        [Serializable]
        public struct ItemPrice
        {
            public ItemData item;
            [Min(0), Tooltip("Prix d'achat d'une unité.")]
            public int price;
        }

        [Serializable]
        public struct BuybackRate
        {
            public ItemCategory category;
            [Range(0, 100), Tooltip("Part de la valeur de vente payée au joueur, en % (0 = non repris).")]
            public int percent;
        }

        [Min(0), Tooltip("Argent du joueur en début de partie.")]
        public int startingMoney;
        [Min(0), Tooltip("Prix d'achat d'un boulon.")]
        public int boltPrice = 5;
        [Tooltip("Prix d'achat des objets ; un objet absent de la liste n'est pas vendu.")]
        public List<ItemPrice> itemPrices = new List<ItemPrice>();
        [Tooltip("Rachat par catégorie ; une catégorie absente n'est pas reprise.")]
        public List<BuybackRate> buybackRates = new List<BuybackRate>();

        /// <summary>Prix d'achat d'une unité de l'article ; faux si aucun prix n'est fixé.</summary>
        public bool TryGetPrice(in ShopOffer offer, out int price)
        {
            price = boltPrice;
            if (offer.kind == ShopOfferKind.Bolts) return true;
            if (offer.item != null)
            {
                foreach (ItemPrice entry in itemPrices)
                {
                    if (entry.item != offer.item) continue;
                    price = entry.price;
                    return true;
                }
            }
            price = 0;
            return false;
        }

        /// <summary>Prix de rachat d'une unité ; 0 si la catégorie de l'objet n'est pas reprise.</summary>
        public int BuybackPrice(ItemData item)
        {
            if (item == null) return 0;
            foreach (BuybackRate rate in buybackRates)
                if (rate.category == item.Category) return (int)((long)item.SellValue * rate.percent / 100);
            return 0;
        }

        void OnValidate()
        {
            startingMoney = Mathf.Max(0, startingMoney);
            boltPrice = Mathf.Max(0, boltPrice);
            for (int i = 0; i < itemPrices.Count; i++)
            {
                ItemPrice entry = itemPrices[i];
                entry.price = Mathf.Max(0, entry.price);
                itemPrices[i] = entry;
            }
            for (int i = 0; i < buybackRates.Count; i++)
            {
                BuybackRate rate = buybackRates[i];
                rate.percent = Mathf.Clamp(rate.percent, 0, 100);
                buybackRates[i] = rate;
            }
        }
    }
}

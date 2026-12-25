using System;
using System.Collections.Generic;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>Destination d'un article acheté : l'inventaire (munitions, soins…) ou la sacoche de boulons.</summary>
    public enum ShopOfferKind
    {
        Item,
        Bolts
    }

    /// <summary>Article en vente : nature et stock de départ ; son prix est dans <see cref="EconomyConfig"/>.</summary>
    [Serializable]
    public struct ShopOffer
    {
        public ShopOfferKind kind;
        [Tooltip("Objet vendu ; ignoré pour des boulons.")]
        public ItemData item;
        [Min(0), Tooltip("Unités disponibles au départ.")]
        public int stock;

        public bool IsValid => kind == ShopOfferKind.Bolts || item != null;
    }

    /// <summary>
    /// Boutique : articles en vente, aux prix et taux de rachat de <see cref="EconomyConfig"/>. Le stock restant vit dans le <see cref="ShopManager"/>, jamais dans cet asset.
    /// </summary>
    [CreateAssetMenu(menuName = "Harmont/Items/Shop", fileName = "Shop")]
    public sealed class ShopData : ScriptableObject
    {
        [SerializeField] List<ShopOffer> offers = new List<ShopOffer>();
        [SerializeField, Tooltip("Prix d'achat et taux de rachat.")]
        EconomyConfig economy;

        public IReadOnlyList<ShopOffer> Offers => offers;

        /// <summary>Prix d'achat d'une unité de l'article ; faux s'il n'existe pas ou n'a pas de prix (non vendu).</summary>
        public bool TryGetPrice(int offerIndex, out int price)
        {
            price = 0;
            return economy != null && offerIndex >= 0 && offerIndex < offers.Count &&
                   economy.TryGetPrice(offers[offerIndex], out price);
        }

        /// <summary>Prix de rachat d'une unité ; 0 si la boutique ne reprend pas cet objet.</summary>
        public int BuybackPrice(ItemData item) => economy != null ? economy.BuybackPrice(item) : 0;

        void OnValidate()
        {
            for (int i = 0; i < offers.Count; i++)
            {
                ShopOffer offer = offers[i];
                offer.stock = Mathf.Max(0, offer.stock);
                offers[i] = offer;
            }
        }
    }
}

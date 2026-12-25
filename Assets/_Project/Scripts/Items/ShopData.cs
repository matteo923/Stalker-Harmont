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

    /// <summary>Article en vente : nature, prix d'achat à l'unité et stock de départ.</summary>
    [Serializable]
    public struct ShopOffer
    {
        public ShopOfferKind kind;
        [Tooltip("Objet vendu ; ignoré pour des boulons.")]
        public ItemData item;
        [Min(0), Tooltip("Prix d'achat d'une unité.")]
        public int price;
        [Min(0), Tooltip("Unités disponibles au départ.")]
        public int stock;

        public bool IsValid => kind == ShopOfferKind.Bolts || item != null;
    }

    /// <summary>
    /// Boutique : articles en vente et part de la valeur de vente (<see cref="ItemData.SellValue"/>) payée pour
    /// un artefact. Le stock restant vit dans le <see cref="ShopManager"/>, jamais dans cet asset.
    /// </summary>
    [CreateAssetMenu(menuName = "Harmont/Items/Shop", fileName = "Shop")]
    public sealed class ShopData : ScriptableObject
    {
        [SerializeField] List<ShopOffer> offers = new List<ShopOffer>();
        [SerializeField, Range(0, 100), Tooltip("Part de la valeur de vente payée pour un artefact, en % (0 = aucun rachat).")]
        int artifactBuybackPercent = 100;

        public IReadOnlyList<ShopOffer> Offers => offers;

        /// <summary>Prix de rachat d'une unité ; 0 si la boutique ne reprend pas cet objet (seuls les artefacts le sont).</summary>
        public int BuybackPrice(ItemData item) =>
            item is ArtifactData ? (int)((long)item.SellValue * artifactBuybackPercent / 100) : 0;

        void OnValidate()
        {
            for (int i = 0; i < offers.Count; i++)
            {
                ShopOffer offer = offers[i];
                offer.price = Mathf.Max(0, offer.price);
                offer.stock = Mathf.Max(0, offer.stock);
                offers[i] = offer;
            }
        }
    }
}

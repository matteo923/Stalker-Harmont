using System;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>Issue d'un achat ou d'une vente ; tout sauf <see cref="Success"/> est un refus sans aucun effet.</summary>
    public enum ShopResult
    {
        Success,
        /// <summary>Article inconnu ou sans prix, quantité non positive ou client sans le composant nécessaire.</summary>
        Invalid,
        OutOfStock,
        NotEnoughMoney,
        /// <summary>Inventaire plein, trop lourd, ou sacoche de boulons trop remplie.</summary>
        NotEnoughRoom,
        /// <summary>La boutique ne reprend pas cet objet.</summary>
        NotBought,
        /// <summary>Le client n'a pas la quantité à vendre.</summary>
        NotOwned
    }

    /// <summary>Demande d'ouverture de la fenêtre d'une boutique ; ignorée hors de l'état Playing.</summary>
    public readonly struct ShopRequested
    {
        public readonly ShopManager shop;
        /// <summary>Client : le joueur.</summary>
        public readonly GameObject customer;

        public ShopRequested(ShopManager shop, GameObject customer)
        {
            this.shop = shop;
            this.customer = customer;
        }
    }

    /// <summary>
    /// Logique d'une boutique, sans UI : vend les articles de <see cref="ShopData"/> dans la limite du stock et
    /// rachète les artefacts. Le client est le joueur, qui porte <see cref="PlayerWallet"/>,
    /// <see cref="InventoryManager"/> et <see cref="BoltPouch"/>. Chaque transaction est tout-ou-rien.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShopManager : MonoBehaviour
    {
        [SerializeField] ShopData data;

        int[] _stock;

        /// <summary>Levé après chaque achat ou vente réussi, et quand le stock est restauré.</summary>
        public event Action Changed;

        public ShopData Data => data;

        /// <summary>Remplace la boutique et remet le stock à son niveau de départ.</summary>
        public void Initialize(ShopData newData)
        {
            data = newData;
            _stock = null;
        }

        /// <summary>Unités restantes de l'article <paramref name="offerIndex"/> (0 s'il n'existe pas).</summary>
        public int GetStock(int offerIndex)
        {
            EnsureStock();
            return offerIndex >= 0 && offerIndex < _stock.Length ? _stock[offerIndex] : 0;
        }

        /// <summary>Vérifie un achat sans l'effectuer : article, puis stock, argent et place.</summary>
        public ShopResult CheckBuy(GameObject customer, int offerIndex, int amount = 1)
        {
            if (customer == null || data == null || amount <= 0) return ShopResult.Invalid;
            if (!data.TryGetPrice(offerIndex, out int price)) return ShopResult.Invalid;
            ShopOffer offer = data.Offers[offerIndex];
            if (!offer.IsValid || !customer.TryGetComponent(out PlayerWallet wallet)) return ShopResult.Invalid;

            if (amount > GetStock(offerIndex)) return ShopResult.OutOfStock;
            long cost = (long)price * amount;
            if (cost > wallet.Balance) return ShopResult.NotEnoughMoney;

            if (offer.kind == ShopOfferKind.Bolts)
            {
                if (!customer.TryGetComponent(out BoltPouch pouch)) return ShopResult.Invalid;
                return amount <= pouch.Max - pouch.Count ? ShopResult.Success : ShopResult.NotEnoughRoom;
            }
            if (!customer.TryGetComponent(out InventoryManager inventory)) return ShopResult.Invalid;
            return inventory.CanFit(offer.item, amount) ? ShopResult.Success : ShopResult.NotEnoughRoom;
        }

        /// <summary>Vend <paramref name="amount"/> unités de l'article au client, ou rien (raison du refus renvoyée).</summary>
        public ShopResult Buy(GameObject customer, int offerIndex, int amount = 1)
        {
            ShopResult result = CheckBuy(customer, offerIndex, amount);
            if (result != ShopResult.Success) return result;

            ShopOffer offer = data.Offers[offerIndex];
            data.TryGetPrice(offerIndex, out int price);
            _stock[offerIndex] -= amount;
            customer.GetComponent<PlayerWallet>().TrySpend(price * amount);
            if (offer.kind == ShopOfferKind.Bolts) customer.GetComponent<BoltPouch>().Add(amount);
            else customer.GetComponent<InventoryManager>().TryAdd(offer.item, amount);
            Changed?.Invoke();
            return ShopResult.Success;
        }

        /// <summary>Vérifie une vente du client à la boutique sans l'effectuer.</summary>
        public ShopResult CheckSell(GameObject customer, ItemData item, int amount = 1)
        {
            if (customer == null || data == null || item == null || amount <= 0) return ShopResult.Invalid;
            if (!customer.TryGetComponent(out PlayerWallet _) ||
                !customer.TryGetComponent(out InventoryManager inventory)) return ShopResult.Invalid;
            if (data.BuybackPrice(item) <= 0) return ShopResult.NotBought;
            return inventory.Count(item) >= amount ? ShopResult.Success : ShopResult.NotOwned;
        }

        /// <summary>
        /// Rachète <paramref name="amount"/> artefacts au client, ou rien (raison du refus renvoyée). Un artefact
        /// porté est retiré de lui-même en quittant l'inventaire (<see cref="ArtifactEquip"/>).
        /// </summary>
        public ShopResult Sell(GameObject customer, ItemData item, int amount = 1)
        {
            ShopResult result = CheckSell(customer, item, amount);
            if (result != ShopResult.Success) return result;

            customer.GetComponent<InventoryManager>().Remove(item, amount);
            long gain = (long)data.BuybackPrice(item) * amount;
            customer.GetComponent<PlayerWallet>().Add((int)Math.Min(gain, int.MaxValue));
            Changed?.Invoke();
            return ShopResult.Success;
        }

        /// <summary>Copie du stock restant, article par article (point de contrôle, WorldState).</summary>
        public int[] CaptureStock()
        {
            EnsureStock();
            return (int[])_stock.Clone();
        }

        /// <summary>Rétablit un stock relevé par <see cref="CaptureStock"/> ; un article ajouté depuis garde le sien.</summary>
        public void RestoreStock(int[] stock)
        {
            if (stock == null) return;
            EnsureStock();
            Array.Copy(stock, _stock, Math.Min(stock.Length, _stock.Length));
            Changed?.Invoke();
        }

        void EnsureStock()
        {
            if (_stock != null) return;
            _stock = new int[data != null ? data.Offers.Count : 0];
            for (int i = 0; i < _stock.Length; i++) _stock[i] = Mathf.Max(0, data.Offers[i].stock);
        }
    }
}

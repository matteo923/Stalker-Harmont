using System.Collections.Generic;
using Harmont.Items;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Réglages d'économie et boutiques, créés si absents (Build Economy, Build Hub, Build Player) : prix, rachat,
    /// argent de départ et stock se règlent ensuite dans l'Inspector.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class ShopsBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Economy";
        public const string EconomyPath = "Assets/_Project/ScriptableObjects/Shops/EconomyConfig.asset";
        public const string FencePath = "Assets/_Project/ScriptableObjects/Shops/Shop_Fence.asset";
        const string ItemsFolder = "Assets/_Project/ScriptableObjects/Items/";

        // Réglages de départ. Prix au-dessus de la valeur de vente des objets ; un artefact paie plusieurs passages.
        static readonly (string item, int price, int stock)[] Items =
        {
            ("Item_PistolAmmo", 5, 120),
            ("Item_RifleAmmo", 10, 90),
            ("Item_ShotgunShells", 15, 40),
            ("Item_Bandage", 120, 8),
            ("Item_Medkit", 600, 3),
        };
        const int BoltPrice = 5;
        const int BoltStock = 60;

        [MenuItem(MenuPath)]
        public static void Run()
        {
            if (LoadOrCreateFence() == null) return; // erreur déjà signalée
            AssetDatabase.SaveAssets();
            Debug.Log($"[Harmont] Build Economy : {EconomyPath} relié à {FencePath}.");
        }

        /// <summary>Réglages d'économie ; null s'il manque un objet.</summary>
        public static EconomyConfig LoadOrCreateEconomy()
        {
            var economy = AssetDatabase.LoadAssetAtPath<EconomyConfig>(EconomyPath);
            if (economy != null) return economy;

            var prices = new List<EconomyConfig.ItemPrice>();
            foreach ((string name, int price, int _) in Items)
            {
                ItemData item = LoadItem(name, EconomyPath);
                if (item == null) return null;
                prices.Add(new EconomyConfig.ItemPrice { item = item, price = price });
            }
            economy = ScriptableObject.CreateInstance<EconomyConfig>();
            economy.boltPrice = BoltPrice;
            economy.itemPrices = prices;
            economy.buybackRates.Add(new EconomyConfig.BuybackRate { category = ItemCategory.Artefact, percent = 100 });
            Create(economy, EconomyPath);
            return economy;
        }

        /// <summary>Boutique du Receleur : munitions, soins, boulons, reliée à l'économie ; null s'il manque un objet.</summary>
        public static ShopData LoadOrCreateFence()
        {
            EconomyConfig economy = LoadOrCreateEconomy();
            if (economy == null) return null;

            var shop = AssetDatabase.LoadAssetAtPath<ShopData>(FencePath);
            bool exists = shop != null;
            if (!exists) shop = ScriptableObject.CreateInstance<ShopData>();
            var so = new SerializedObject(shop);
            SerializedProperty economyProperty = so.FindProperty("economy");
            if (economyProperty.objectReferenceValue == null) economyProperty.objectReferenceValue = economy;
            if (exists)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                return shop;
            }

            SerializedProperty offers = so.FindProperty("offers");
            offers.arraySize = Items.Length + 1;
            for (int i = 0; i < Items.Length; i++)
            {
                ItemData item = LoadItem(Items[i].item, FencePath);
                if (item == null)
                {
                    Object.DestroyImmediate(shop);
                    return null;
                }
                SetOffer(offers.GetArrayElementAtIndex(i), ShopOfferKind.Item, item, Items[i].stock);
            }
            SetOffer(offers.GetArrayElementAtIndex(Items.Length), ShopOfferKind.Bolts, null, BoltStock);
            so.ApplyModifiedPropertiesWithoutUndo();
            Create(shop, FencePath);
            return shop;
        }

        static ItemData LoadItem(string name, string target)
        {
            string path = $"{ItemsFolder}{name}.asset";
            var item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (item == null) Debug.LogError($"[Harmont] {target} : {path} introuvable.");
            return item;
        }

        static void Create(Object asset, string path)
        {
            TestRoomBuilder.EnsureFolder(path.Substring(0, path.LastIndexOf('/')));
            AssetDatabase.CreateAsset(asset, path);
        }

        static void SetOffer(SerializedProperty offer, ShopOfferKind kind, ItemData item, int stock)
        {
            offer.FindPropertyRelative("kind").enumValueIndex = (int)kind;
            offer.FindPropertyRelative("item").objectReferenceValue = item;
            offer.FindPropertyRelative("stock").intValue = stock;
        }
    }
}

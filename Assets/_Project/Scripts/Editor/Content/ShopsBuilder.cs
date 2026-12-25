using Harmont.Items;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>Boutiques, créées si absentes par Build Hub : prix et stock se règlent ensuite dans l'Inspector.</summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class ShopsBuilder
    {
        public const string FencePath = "Assets/_Project/ScriptableObjects/Shops/Shop_Fence.asset";
        const string ItemsFolder = "Assets/_Project/ScriptableObjects/Items/";

        /// <summary>Boutique du Receleur : munitions, soins, boulons, rachat des artefacts ; null s'il manque un objet.</summary>
        public static ShopData LoadOrCreateFence()
        {
            var shop = AssetDatabase.LoadAssetAtPath<ShopData>(FencePath);
            if (shop != null) return shop;

            // Prix au-dessus de la valeur de vente des objets ; un artefact paie plusieurs passages.
            (string item, int price, int stock)[] items =
            {
                ("Item_PistolAmmo", 5, 120),
                ("Item_RifleAmmo", 10, 90),
                ("Item_ShotgunShells", 15, 40),
                ("Item_Bandage", 120, 8),
                ("Item_Medkit", 600, 3),
            };
            shop = ScriptableObject.CreateInstance<ShopData>();
            var so = new SerializedObject(shop);
            SerializedProperty offers = so.FindProperty("offers");
            offers.arraySize = items.Length + 1;
            for (int i = 0; i < items.Length; i++)
            {
                string path = $"{ItemsFolder}{items[i].item}.asset";
                var item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
                if (item == null)
                {
                    Debug.LogError($"[Harmont] {FencePath} : {path} introuvable.");
                    Object.DestroyImmediate(shop);
                    return null;
                }
                SetOffer(offers.GetArrayElementAtIndex(i), ShopOfferKind.Item, item, items[i].price, items[i].stock);
            }
            SetOffer(offers.GetArrayElementAtIndex(items.Length), ShopOfferKind.Bolts, null, 5, 60);
            so.ApplyModifiedPropertiesWithoutUndo();

            TestRoomBuilder.EnsureFolder(FencePath.Substring(0, FencePath.LastIndexOf('/')));
            AssetDatabase.CreateAsset(shop, FencePath);
            return shop;
        }

        static void SetOffer(SerializedProperty offer, ShopOfferKind kind, ItemData item, int price, int stock)
        {
            offer.FindPropertyRelative("kind").enumValueIndex = (int)kind;
            offer.FindPropertyRelative("item").objectReferenceValue = item;
            offer.FindPropertyRelative("price").intValue = price;
            offer.FindPropertyRelative("stock").intValue = stock;
        }
    }
}

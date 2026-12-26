using Harmont.UI;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Paquet de boulons (sur le joueur, <see cref="IItemUseHandler"/>) : « Utiliser » <see cref="pack"/> depuis
    /// l'inventaire verse <see cref="boltsPerPack"/> boulons dans la <see cref="BoltPouch"/> ; refusé, sans rien
    /// consommer, si le paquet entier n'y tient pas.
    /// </summary>
    public sealed class BoltPackUser : MonoBehaviour, IItemUseHandler
    {
        [SerializeField] BoltPouch pouch;
        [SerializeField, Tooltip("Objet d'inventaire qui contient les boulons.")]
        ItemData pack;
        [SerializeField, Min(1), Tooltip("Boulons par paquet.")]
        int boltsPerPack = 5;

        public int BoltsPerPack => boltsPerPack;

        void Awake()
        {
            if (pouch == null) pouch = GetComponent<BoltPouch>();
        }

        public bool CanUse(ItemData item) => item != null && item == pack && pouch != null;

        public bool Use(ItemData item)
        {
            if (!CanUse(item) || pouch.Count + boltsPerPack > pouch.Max) return false;
            pouch.Add(boltsPerPack);
            return true;
        }
    }
}

using UnityEngine;

namespace Harmont.Items
{
    /// <summary>Réglages de l'inventaire : nombre de cases, cases par rangée, poids maximal.</summary>
    [CreateAssetMenu(fileName = "InventoryConfig", menuName = "Harmont/Items/Inventory Config")]
    public sealed class InventoryConfig : ScriptableObject
    {
        [Tooltip("Nombre total de cases.")]
        [Min(1)] public int slotCount = 12;
        [Tooltip("Cases par rangée : un objet de 2 cases ne chevauche jamais deux rangées.")]
        [Min(1)] public int slotsPerRow = 6;
        [Tooltip("Poids total maximal transporté, en kg.")]
        [Min(0f)] public float maxWeightKg = 25f;

        void OnValidate()
        {
            slotCount = Mathf.Max(1, slotCount);
            slotsPerRow = Mathf.Clamp(slotsPerRow, 1, slotCount);
            maxWeightKg = Mathf.Max(0f, maxWeightKg);
        }
    }
}

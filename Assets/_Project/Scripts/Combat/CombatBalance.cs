using UnityEngine;

namespace Harmont.Combat
{
    /// <summary>Camp de celui qui tient l'arme : choisit les multiplicateurs de <see cref="CombatBalance"/>.</summary>
    public enum CombatSide
    {
        Player = 0,
        Enemy = 1,
    }

    /// <summary>
    /// Équilibrage global du combat : multiplicateurs appliqués par-dessus les valeurs de chaque arme
    /// (<see cref="WeaponData.DamageFor"/>, <see cref="WeaponData.SecondsPerShotFor"/>) et aux vitesses des ennemis.
    /// Relus à chaque usage : une modification dans l'Inspector agit aussitôt, même en jeu.
    /// </summary>
    [CreateAssetMenu(menuName = "Harmont/Combat/Combat Balance", fileName = "CombatBalance")]
    public sealed class CombatBalance : ScriptableObject
    {
        [Header("Joueur")]
        [Min(0f), Tooltip("Multiplie les dégâts infligés par les armes du joueur.")]
        public float playerDamageMultiplier = 1f;

        [Header("Ennemis")]
        [Min(0f), Tooltip("Multiplie les dégâts infligés par les armes des ennemis.")]
        public float enemyDamageMultiplier = 1f;
        [Min(0.01f), Tooltip("Multiplie la cadence de tir des ennemis (2 : deux fois plus de coups par minute).")]
        public float enemyFireRateMultiplier = 1f;
        [Min(0f), Tooltip("Multiplie toutes les vitesses de déplacement des ennemis (marche, course).")]
        public float enemySpeedMultiplier = 1f;

        /// <summary>Multiplicateur des dégâts infligés par ce camp.</summary>
        public float DamageMultiplier(CombatSide side) =>
            side == CombatSide.Enemy ? enemyDamageMultiplier : playerDamageMultiplier;

        /// <summary>Multiplicateur de cadence de ce camp (le joueur garde celle de l'arme).</summary>
        public float FireRateMultiplier(CombatSide side) =>
            side == CombatSide.Enemy ? Mathf.Max(0.01f, enemyFireRateMultiplier) : 1f;
    }
}

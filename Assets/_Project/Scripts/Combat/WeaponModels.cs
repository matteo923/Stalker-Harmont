using System;
using UnityEngine;

namespace Harmont.Combat
{
    /// <summary>
    /// Modèles des armes tenues dans la main : n'affiche que celui de l'arme en main du WeaponController
    /// (aucun quand l'arme est rangée), à chaque <see cref="WeaponController.WeaponChanged"/>.
    /// </summary>
    public sealed class WeaponModels : MonoBehaviour
    {
        [Serializable]
        public struct Entry
        {
            public WeaponData weapon;
            [Tooltip("Modèle posé dans la main (enfant de l'os de la main).")]
            public GameObject model;
        }

        [SerializeField] WeaponController controller;
        [SerializeField] Entry[] models = Array.Empty<Entry>();

        /// <summary>Modèle affiché (null : aucun).</summary>
        public GameObject Current { get; private set; }

        void OnEnable()
        {
            if (controller != null) controller.WeaponChanged += Show;
            Show(controller != null ? controller.Weapon : null);
        }

        void OnDisable()
        {
            if (controller != null) controller.WeaponChanged -= Show;
        }

        void Show(WeaponData weapon)
        {
            Current = null;
            foreach (Entry entry in models)
            {
                if (entry.model == null) continue;
                bool active = weapon != null && entry.weapon == weapon;
                entry.model.SetActive(active);
                if (active) Current = entry.model;
            }
        }
    }
}

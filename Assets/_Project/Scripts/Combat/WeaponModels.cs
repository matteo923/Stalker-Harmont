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
            [Tooltip("Bout du canon dans le repère du modèle.")]
            public Vector3 muzzle;
            [Tooltip("Rotation de la main (repère de l'os) qui rend à l'arme son orientation dans les clips Mixamo.")]
            public Quaternion clipCorrection;
            [Tooltip("Chargeur du modèle, détaché pendant le rechargement.")]
            public Transform magazine;
        }

        [SerializeField] WeaponController controller;
        [SerializeField] Entry[] models = Array.Empty<Entry>();

        GameObject _dropped;

        /// <summary>Modèle affiché (null : aucun).</summary>
        public GameObject Current { get; private set; }
        /// <summary>Bout du canon du modèle affiché, dans son repère.</summary>
        public Vector3 CurrentMuzzle { get; private set; }
        /// <summary>Correction de la main droite pendant les clips Mixamo de l'arme affichée.</summary>
        public Quaternion CurrentClipCorrection { get; private set; } = Quaternion.identity;

        /// <summary>Chargeur du modèle affiché (null : aucun).</summary>
        public Transform CurrentMagazine { get; private set; }

        void OnEnable()
        {
            if (controller != null) controller.WeaponChanged += Show;
            Show(controller != null ? controller.Weapon : null);
        }

        void OnDisable()
        {
            if (controller != null) controller.WeaponChanged -= Show;
        }

        /// <summary>Mort : une copie de l’arme affichée tombe au sol, l’original est masqué jusqu’à <see cref="PickUp"/>.</summary>
        public void Drop(Vector3 velocity)
        {
            if (Current == null || _dropped != null) return;
            _dropped = Instantiate(Current, Current.transform.position, Current.transform.rotation);
            WeaponDrop.Release(_dropped.transform, velocity);
            Current.SetActive(false);
        }

        /// <summary>Reprise : la copie disparaît, l’arme revient en main.</summary>
        public void PickUp()
        {
            if (_dropped == null) return;
            Destroy(_dropped);
            _dropped = null;
            Show(controller != null ? controller.Weapon : null);
        }

        void OnDestroy()
        {
            if (_dropped != null) Destroy(_dropped);
        }

        void Show(WeaponData weapon)
        {
            Current = null;
            CurrentMagazine = null;
            foreach (Entry entry in models)
            {
                if (entry.model == null) continue;
                bool active = weapon != null && entry.weapon == weapon;
                entry.model.SetActive(active);
                if (!active) continue;
                Current = entry.model;
                CurrentMuzzle = entry.muzzle;
                CurrentMagazine = entry.magazine;
                CurrentClipCorrection = entry.clipCorrection;
            }
        }
    }
}

using System;
using Harmont.Audio;
using Harmont.Combat;
using UnityEngine;

namespace Harmont.Player
{
    /// <summary>Bruits de manipulation d'une arme.</summary>
    public enum WeaponHandling
    {
        DryFire,
        MagazineOut,
        MagazineIn,
        Chamber,
    }

    /// <summary>
    /// Bruits de manipulation de l'arme du joueur : clic à vide, puis au rechargement chargeur sorti et engagé, calés sur le
    /// clip (<see cref="MagazineChange"/>), et culasse quand l'arme est prête. Rechargement interrompu : la suite ne joue
    /// pas. Sons provisoires.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class WeaponHandlingAudio : MonoBehaviour
    {
        [SerializeField] WeaponController weapon;
        [SerializeField] PlayerAnimator playerAnimator;

        AudioSource _source;
        float _reloadTime;

        /// <summary>Levé à chaque bruit joué.</summary>
        public event Action<WeaponHandling> Played;

        void Awake()
        {
            _source = GetComponent<AudioSource>();
            if (weapon != null && playerAnimator != null) return;
            Debug.LogError("[WeaponHandlingAudio] Références manquantes (Tools/Harmont/Build Player).", this);
            enabled = false;
        }

        void OnEnable()
        {
            if (weapon == null) return;
            weapon.DryFired += OnDryFired;
            weapon.ReloadStarted += OnReloadStarted;
            weapon.ReloadCompleted += OnReloadCompleted;
        }

        void OnDisable()
        {
            if (weapon == null) return;
            weapon.DryFired -= OnDryFired;
            weapon.ReloadStarted -= OnReloadStarted;
            weapon.ReloadCompleted -= OnReloadCompleted;
        }

        void OnDryFired() => Play(WeaponHandling.DryFire);

        void OnReloadStarted() => _reloadTime = 0f;

        void OnReloadCompleted() => Play(WeaponHandling.Chamber);

        void LateUpdate()
        {
            if (!weapon.IsReloading || !playerAnimator.TryGetReloadTime(out float time) || time <= _reloadTime) return;
            MagazineChange change = weapon.Weapon.MagazineChange;
            if (change.IsValid)
            {
                // Déclic au début de la sortie, claquement quand le chargeur est au fond.
                if (_reloadTime < change.grab && time >= change.grab) Play(WeaponHandling.MagazineOut);
                if (_reloadTime < change.seated && time >= change.seated) Play(WeaponHandling.MagazineIn);
            }
            _reloadTime = time;
        }

        void Play(WeaponHandling handling)
        {
            _source.PlayOneShot(PlaceholderAudio.Get(handling switch
            {
                WeaponHandling.MagazineOut => PlaceholderSound.MagazineOut,
                WeaponHandling.MagazineIn => PlaceholderSound.MagazineIn,
                WeaponHandling.Chamber => PlaceholderSound.Chamber,
                _ => PlaceholderSound.DryFire,
            }));
            Played?.Invoke(handling);
        }
    }
}

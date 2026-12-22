using Harmont.Audio;
using UnityEngine;

namespace Harmont.Combat
{
    /// <summary>
    /// Son de tir à la bouche de l'arme : à chaque coup du <see cref="WeaponController"/> s'il y en a un (joueur), ou par
    /// <see cref="Play"/> (PNJ). Son de l'arme (<see cref="WeaponData.ShotClip"/>), provisoire s'il manque.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class ShotAudio : MonoBehaviour
    {
        [SerializeField, Tooltip("Arme du joueur, écoutée à chaque coup (vide : PNJ).")]
        WeaponController weapon;
        [SerializeField, Range(0f, 0.3f), Tooltip("Variation au hasard de la hauteur d'un coup à l'autre.")]
        float pitchJitter = 0.05f;

        AudioSource _source;

        public bool IsPlaying => _source != null && _source.isPlaying;

        void Awake() => _source = GetComponent<AudioSource>();

        void OnEnable()
        {
            if (weapon != null) weapon.Fired += OnFired;
        }

        void OnDisable()
        {
            if (weapon != null) weapon.Fired -= OnFired;
        }

        void OnFired() => Play(weapon.Weapon);

        /// <summary>Joue un coup de cette arme ; les coups d'une rafale se superposent.</summary>
        public void Play(WeaponData shot)
        {
            AudioClip clip = shot != null && shot.ShotClip != null
                ? shot.ShotClip : PlaceholderAudio.Get(PlaceholderSound.Gunshot);
            _source.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            _source.PlayOneShot(clip);
        }
    }
}

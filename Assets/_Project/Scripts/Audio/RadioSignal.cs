using UnityEngine;

namespace Harmont.Audio
{
    /// <summary>
    /// Poste resté ouvert dans le monde : souffle en boucle et bip d'appel régulier, sons 3D que l'on suit à l'oreille.
    /// Sans clip fourni, sons provisoires de <see cref="PlaceholderAudio"/>. Suspendu quand le jeu est figé.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class RadioSignal : MonoBehaviour
    {
        [Tooltip("Souffle en boucle ; vide : son provisoire.")]
        [SerializeField] AudioClip loop;
        [Tooltip("Appel répété ; vide : son provisoire.")]
        [SerializeField] AudioClip call;
        [SerializeField, Min(0.5f)] float callInterval = 3.5f;
        [SerializeField, Range(0f, 1f)] float callVolume = 0.6f;

        AudioSource _source;
        float _nextCall;
        bool _paused;

        void Awake()
        {
            _source = GetComponent<AudioSource>();
            _source.clip = loop != null ? loop : PlaceholderAudio.Get(PlaceholderSound.TapeHiss);
            _source.loop = true;
            _source.Play();
        }

        void Update()
        {
            bool frozen = Time.timeScale == 0f;
            if (frozen != _paused)
            {
                _paused = frozen;
                if (frozen) _source.Pause();
                else _source.UnPause();
            }
            if (frozen || Time.time < _nextCall) return;
            _nextCall = Time.time + callInterval;
            _source.PlayOneShot(call != null ? call : PlaceholderAudio.Get(PlaceholderSound.TapeBeep), callVolume);
        }
    }
}

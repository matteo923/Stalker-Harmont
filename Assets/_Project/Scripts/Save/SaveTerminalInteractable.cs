using Harmont.Audio;
using Harmont.Core;
using UnityEngine;

namespace Harmont.Save
{
    /// <summary>
    /// Vieux poste radio qui sauvegarde la partie (Interact) dans son emplacement, par le <see cref="SaveManager"/> du
    /// joueur, autant de fois que voulu : la sauvegarde précédente de l'emplacement est remplacée. Le prompt annonce le
    /// résultat pendant <see cref="messageDuration"/> secondes, avec un grésillement (réussite) ou un déclic (refus).
    /// </summary>
    public sealed class SaveTerminalInteractable : MonoBehaviour, IInteractable
    {
        [Tooltip("Emplacement écrit (0 = le premier).")]
        [SerializeField, Range(0, SaveManager.SlotCount - 1)] int slot;
        [SerializeField] string prompt = "Sauvegarder";
        [SerializeField] string savedText = "Partie sauvegardée";
        [SerializeField] string failedText = "Sauvegarde impossible";
        [SerializeField, Min(0f)] float messageDuration = 2f;
        [SerializeField] AudioSource source;
        [Tooltip("Son de réussite ; vide : grésillement provisoire.")]
        [SerializeField] AudioClip savedClip;
        [Tooltip("Son de refus ; vide : déclic provisoire.")]
        [SerializeField] AudioClip failedClip;

        string _message;
        float _messageUntil;

        public int Slot => slot;

        public string Prompt => _message != null && Time.time < _messageUntil ? _message : prompt;

        public bool CanInteract(GameObject interactor) => isActiveAndEnabled && FindManager(interactor) != null;

        public void Interact(GameObject interactor)
        {
            SaveManager manager = FindManager(interactor);
            if (manager == null) return;

            bool saved = manager.Save(slot);
            _message = saved ? savedText : failedText;
            _messageUntil = Time.time + messageDuration;
            if (source == null) return;
            AudioClip clip = saved ? savedClip : failedClip;
            if (clip == null) clip = PlaceholderAudio.Get(saved ? PlaceholderSound.Static : PlaceholderSound.DryFire);
            source.PlayOneShot(clip);
        }

        static SaveManager FindManager(GameObject interactor) =>
            interactor != null ? interactor.GetComponentInParent<SaveManager>() : null;
    }
}

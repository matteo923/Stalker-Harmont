using Harmont.Audio;
using Harmont.Core;
using UnityEngine;

namespace Harmont.Save
{
    /// <summary>Demande d'ouverture du choix de l'emplacement (SaveSlotUI), publiée sur l'EventBus.</summary>
    public readonly struct SaveSlotsRequested
    {
        public readonly SaveManager manager;
        /// <summary>Poste qui sonorise le résultat ; peut être nul.</summary>
        public readonly SaveTerminalInteractable terminal;

        public SaveSlotsRequested(SaveManager manager, SaveTerminalInteractable terminal)
        {
            this.manager = manager;
            this.terminal = terminal;
        }
    }

    /// <summary>
    /// Vieux poste radio de sauvegarde (Interact) : ouvre le choix de l'emplacement pour le <see cref="SaveManager"/> du
    /// joueur, autant de fois que voulu. Chaque sauvegarde s'y entend : grésillement (réussite) ou déclic (refus).
    /// </summary>
    public sealed class SaveTerminalInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField] string prompt = "Sauvegarder ou charger";
        [SerializeField] AudioSource source;
        [Tooltip("Son de réussite ; vide : grésillement provisoire.")]
        [SerializeField] AudioClip savedClip;
        [Tooltip("Son de refus ; vide : déclic provisoire.")]
        [SerializeField] AudioClip failedClip;

        public string Prompt => prompt;

        public bool CanInteract(GameObject interactor) => isActiveAndEnabled && FindManager(interactor) != null;

        public void Interact(GameObject interactor)
        {
            SaveManager manager = FindManager(interactor);
            if (manager != null) EventBus.Publish(new SaveSlotsRequested(manager, this));
        }

        /// <summary>Fait entendre le résultat d'une sauvegarde.</summary>
        public void PlayResult(bool saved)
        {
            if (source == null) return;
            AudioClip clip = saved ? savedClip : failedClip;
            if (clip == null) clip = PlaceholderAudio.Get(saved ? PlaceholderSound.Static : PlaceholderSound.DryFire);
            source.PlayOneShot(clip);
        }

        static SaveManager FindManager(GameObject interactor) =>
            interactor != null ? interactor.GetComponentInParent<SaveManager>() : null;
    }
}

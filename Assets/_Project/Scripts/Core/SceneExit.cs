using Harmont.Player;
using Harmont.Quests;
using UnityEngine;
using UnityEngine.Serialization;

namespace Harmont.Core
{
    /// <summary>Déclenchement d'une sortie de scène : en entrant dans la zone, ou par interaction (porte).</summary>
    public enum SceneExitMode
    {
        Zone,
        Door
    }

    /// <summary>
    /// Passage vers une autre scène (zone trigger ou porte <see cref="IInteractable"/>), confié au
    /// <see cref="SceneTransitionManager"/> : le joueur arrive sur le <see cref="SpawnPoint"/> nommé
    /// <see cref="targetSpawnId"/> de la scène cible. Avec une <see cref="requiredQuest"/>, le passage reste fermé tant
    /// que cette quête n'a pas commencé.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public sealed class SceneExit : MonoBehaviour, IInteractable
    {
        [Tooltip("Scène à charger (nom ou chemin, présente dans la liste des scènes du build).")]
        [SerializeField] string targetScene;
        [Tooltip("Nom du SpawnPoint d'arrivée dans la scène cible ; vide = position du joueur de cette scène.")]
        [SerializeField, FormerlySerializedAs("targetExitId")] string targetSpawnId;
        [SerializeField] SceneExitMode mode = SceneExitMode.Zone;
        [Tooltip("Texte d'interaction (mode Door).")]
        [SerializeField] string prompt = "Passer";
        [Tooltip("Quête à avoir commencée pour passer (même finie) ; vide : toujours ouvert.")]
        [SerializeField] QuestData requiredQuest;
        [Tooltip("Texte d'interaction tant que le passage est fermé (mode Door).")]
        [SerializeField] string lockedPrompt = "Verrouillée";
        [Tooltip("Point au sol devant la sortie, hors du collider (en général son SpawnPoint) ; ce transform s'il est vide.")]
        [SerializeField] Transform spawnPoint;
        [SerializeField, Min(0f)] float fadeDuration = 0.5f;
        [SerializeField] Color fadeColor = Color.black;

        public string TargetScene => targetScene;
        public string TargetSpawnId => targetSpawnId;
        public SceneExitMode Mode => mode;
        public Vector3 SpawnPosition => (spawnPoint != null ? spawnPoint : transform).position;
        /// <summary>Vrai tant que la quête exigée n'a pas commencé.</summary>
        public bool IsLocked => requiredQuest != null && QuestManager.GetStatus(requiredQuest) == QuestStatus.NotStarted;
        public string Prompt => IsLocked ? lockedPrompt : prompt;

        void Awake()
        {
            if (mode == SceneExitMode.Zone) GetComponent<Collider>().isTrigger = true;
        }

        void OnTriggerEnter(Collider other)
        {
            if (mode != SceneExitMode.Zone) return;
            var health = other.GetComponentInParent<PlayerHealth>();
            if (health != null) Use(health);
        }

        public bool CanInteract(GameObject interactor)
        {
            if (mode != SceneExitMode.Door || SceneTransitionManager.IsTransitioning || interactor == null) return false;
            var health = interactor.GetComponentInParent<PlayerHealth>();
            return health != null && !health.IsDead;
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract(interactor)) return;
            Use(interactor.GetComponentInParent<PlayerHealth>());
        }

        /// <summary>Lance le passage pour ce joueur ; ignoré si le passage est fermé, pendant une autre transition ou sans scène cible.</summary>
        public bool Use(PlayerHealth player)
        {
            if (IsLocked) return false;
            if (string.IsNullOrEmpty(targetScene))
            {
                Debug.LogWarning($"[Harmont] SceneExit {name} : scène cible vide.", this);
                return false;
            }
            return SceneTransitionManager.Load(player, targetScene, targetSpawnId, fadeDuration, fadeColor);
        }
    }
}

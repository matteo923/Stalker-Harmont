using System.Collections;
using Harmont.Items;
using Harmont.Player;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Harmont.Core
{
    /// <summary>Déclenchement d'une sortie de scène : en entrant dans la zone, ou par interaction (porte).</summary>
    public enum SceneExitMode
    {
        Zone,
        Door
    }

    /// <summary>
    /// Passage vers une autre scène (zone trigger ou porte <see cref="IInteractable"/>) : fondu au noir,
    /// chargement, puis le joueur de la nouvelle scène reprend PV, boulons et batterie de lampe, et apparaît
    /// au point d'arrivée de la sortie d'identifiant <see cref="targetExitId"/>. L'état est appliqué avant
    /// les Start de la scène : le <see cref="CheckpointSystem"/> enregistre donc l'état transmis à l'arrivée.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public sealed class SceneExit : MonoBehaviour, IInteractable
    {
        [Tooltip("Identifiant de cette sortie : point d'arrivée des sorties qui la visent.")]
        [SerializeField] string exitId;
        [Tooltip("Scène à charger (nom ou chemin, présente dans la liste des scènes du build).")]
        [SerializeField] string targetScene;
        [Tooltip("Identifiant de la sortie d'arrivée dans la scène cible ; vide = position du joueur de cette scène.")]
        [SerializeField] string targetExitId;
        [SerializeField] SceneExitMode mode = SceneExitMode.Zone;
        [Tooltip("Texte d'interaction (mode Door).")]
        [SerializeField] string prompt = "Passer";
        [Tooltip("Point d'arrivée (au sol, hors du collider) ; ce transform s'il est vide.")]
        [SerializeField] Transform spawnPoint;
        [SerializeField, Min(0f)] float fadeDuration = 0.5f;
        [SerializeField] Color fadeColor = Color.black;

        bool _ignorePlayerUntilExit;

        public string ExitId => exitId;
        public string TargetScene => targetScene;
        public string TargetExitId => targetExitId;
        public SceneExitMode Mode => mode;
        public Vector3 SpawnPosition => (spawnPoint != null ? spawnPoint : transform).position;
        public Quaternion SpawnRotation => (spawnPoint != null ? spawnPoint : transform).rotation;
        public string Prompt => prompt;

        /// <summary>Vrai du début du fondu sortant à la fin du fondu entrant.</summary>
        public static bool IsTransitioning => SceneTransition.Active != null;

        void Reset()
        {
            if (mode == SceneExitMode.Zone) GetComponent<Collider>().isTrigger = true;
        }

        void Awake()
        {
            if (mode == SceneExitMode.Zone) GetComponent<Collider>().isTrigger = true;
        }

        void OnTriggerEnter(Collider other)
        {
            if (mode != SceneExitMode.Zone) return;
            var health = other.GetComponentInParent<PlayerHealth>();
            if (health == null || health.IsDead || _ignorePlayerUntilExit) return;
            Use(health);
        }

        void OnTriggerExit(Collider other)
        {
            if (other.GetComponentInParent<PlayerHealth>() != null) _ignorePlayerUntilExit = false;
        }

        public bool CanInteract(GameObject interactor)
        {
            if (mode != SceneExitMode.Door || IsTransitioning || interactor == null) return false;
            var health = interactor.GetComponentInParent<PlayerHealth>();
            return health != null && !health.IsDead;
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract(interactor)) return;
            Use(interactor.GetComponentInParent<PlayerHealth>());
        }

        /// <summary>Lance le passage pour ce joueur ; ignoré pendant une autre transition ou sans scène cible.</summary>
        public bool Use(PlayerHealth player)
        {
            if (IsTransitioning || player == null || player.IsDead) return false;
            if (string.IsNullOrEmpty(targetScene))
            {
                Debug.LogWarning($"[Harmont] SceneExit {name} : scène cible vide.", this);
                return false;
            }

            var go = new GameObject("SceneTransition");
            DontDestroyOnLoad(go);
            go.AddComponent<SceneTransition>().Begin(player, targetScene, targetExitId, fadeDuration, fadeColor);
            return true;
        }

        /// <summary>Place le joueur au point d'arrivée ; la zone l'ignore tant qu'il n'en est pas ressorti.</summary>
        internal void Receive(Transform player)
        {
            _ignorePlayerUntilExit = true;
            var controller = player.GetComponent<CharacterController>();
            bool wasEnabled = controller != null && controller.enabled;
            if (wasEnabled) controller.enabled = false; // sinon le CharacterController annule le déplacement
            player.SetPositionAndRotation(SpawnPosition, SpawnRotation);
            if (wasEnabled) controller.enabled = true;
            Physics.SyncTransforms();
        }

        void OnDrawGizmos()
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(SpawnPosition, 0.3f);
            Gizmos.DrawRay(SpawnPosition, SpawnRotation * Vector3.forward);
        }
    }

    /// <summary>
    /// Transition en cours (objet DontDestroyOnLoad créé par <see cref="SceneExit"/>) : fondu sortant en temps réel,
    /// relevé de l'état du joueur, chargement, application dans <see cref="SceneManager.sceneLoaded"/>
    /// (avant les Start), fondu entrant, puis destruction.
    /// </summary>
    [NoAutoStaticsCleanup] // Active réinitialisé à la main par ResetStatics
    internal sealed class SceneTransition : MonoBehaviour
    {
        internal static SceneTransition Active { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Active = null;

        struct PlayerState
        {
            public float health;
            public int bolts;
            public bool hasBattery;
            public float charge;
            public bool flashlightOn;
        }

        PlayerState _state;
        string _targetExitId;
        float _fadeDuration;
        Color _color;
        float _alpha;
        bool _applied;
        Texture2D _texture;

        internal void Begin(PlayerHealth player, string scene, string targetExitId, float fadeDuration, Color color)
        {
            Active = this;
            _targetExitId = targetExitId;
            _fadeDuration = fadeDuration;
            _color = color;
            _texture = Texture2D.whiteTexture;
            StartCoroutine(Run(player, scene));
        }

        IEnumerator Run(PlayerHealth player, string scene)
        {
            yield return Fade(0f, 1f);

            if (player != null) _state = Capture(player);
            SceneManager.sceneLoaded += OnSceneLoaded;
            AsyncOperation load = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
            if (load == null)
            {
                Debug.LogError($"[Harmont] SceneExit : scène « {scene} » introuvable dans la liste des scènes du build.");
                SceneManager.sceneLoaded -= OnSceneLoaded;
            }
            else
            {
                while (!load.isDone) yield return null;
                SceneManager.sceneLoaded -= OnSceneLoaded;
                yield return null; // un rendu de la nouvelle scène sous le voile
            }

            yield return Fade(1f, 0f);
            Destroy(gameObject);
        }

        IEnumerator Fade(float from, float to)
        {
            float t = 0f;
            while (t < _fadeDuration)
            {
                _alpha = Mathf.Lerp(from, to, t / _fadeDuration);
                yield return null;
                t += Time.unscaledDeltaTime; // indépendant d'une pause ou d'un jeu figé
            }
            _alpha = to;
        }

        static PlayerState Capture(PlayerHealth player)
        {
            var bolts = player.GetComponentInChildren<BoltPouch>(true);
            var flashlight = player.GetComponentInChildren<Flashlight>(true);
            return new PlayerState
            {
                health = player.Current,
                bolts = bolts != null ? bolts.Count : 0,
                hasBattery = flashlight != null && flashlight.HasBattery,
                charge = flashlight != null ? flashlight.Charge : 0f,
                flashlightOn = flashlight != null && flashlight.IsOn
            };
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode loadMode)
        {
            if (_applied) return;
            _applied = true;

            PlayerHealth player = null;
            SceneExit arrival = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (player == null) player = root.GetComponentInChildren<PlayerHealth>(true);
                if (arrival == null && !string.IsNullOrEmpty(_targetExitId))
                {
                    foreach (SceneExit exit in root.GetComponentsInChildren<SceneExit>(true))
                    {
                        if (exit.ExitId != _targetExitId) continue;
                        arrival = exit;
                        break;
                    }
                }
            }

            if (player == null)
            {
                Debug.LogWarning($"[Harmont] SceneExit : aucun joueur dans {scene.name}, état non transmis.");
                return;
            }

            player.Restore(_state.health);
            var bolts = player.GetComponentInChildren<BoltPouch>(true);
            if (bolts != null) bolts.Restore(_state.bolts);
            var flashlight = player.GetComponentInChildren<Flashlight>(true);
            if (flashlight != null && _state.hasBattery)
            {
                flashlight.RestoreCharge(_state.charge);
                flashlight.SetOn(_state.flashlightOn);
            }

            if (arrival != null) arrival.Receive(player.transform);
            else if (!string.IsNullOrEmpty(_targetExitId))
                Debug.LogWarning($"[Harmont] SceneExit : sortie d'arrivée « {_targetExitId} » absente de {scene.name}.");
        }

        void OnGUI()
        {
            if (_alpha <= 0f) return;
            GUI.depth = -1000; // au-dessus des autres OnGUI
            Color previous = GUI.color;
            GUI.color = new Color(_color.r, _color.g, _color.b, _color.a * _alpha);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _texture);
            GUI.color = previous;
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Active == this) Active = null;
        }
    }
}

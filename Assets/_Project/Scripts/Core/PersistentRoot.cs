using System;
using Harmont.Player;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Harmont.Core
{
    /// <summary>
    /// Objets conservés d'une scène à l'autre (DontDestroyOnLoad) : joueur et son inventaire, GameState et HUD, morale.
    /// Les quêtes, statiques (QuestManager), survivent d'elles-mêmes.
    /// Chaque scène reliée contient son exemplaire, pour pouvoir être lancée directement : le premier chargé est gardé,
    /// les objets des suivants sont détruits avant leur propre Awake, si bien que les composants de la nouvelle scène
    /// ne trouvent que ceux conservés. Le joueur conservé prend la place et la hauteur de marche du joueur remplacé ;
    /// le <see cref="SceneTransitionManager"/> le pose ensuite sur le <see cref="SpawnPoint"/> demandé.
    /// </summary>
    [DefaultExecutionOrder(-10000)] // avant l'Awake de tous les objets de la scène
    [NoAutoStaticsCleanup] // s_current réinitialisé à la main par ResetStatics
    public sealed class PersistentRoot : MonoBehaviour
    {
        [Tooltip("Objets racines à conserver : joueur, GameState (HUD compris), MoralManager.")]
        [SerializeField] GameObject[] objects = Array.Empty<GameObject>();

        static PersistentRoot s_current;

        bool _arriving;

        /// <summary>Exemplaire conservé ; null si la scène n'en a pas.</summary>
        public static PersistentRoot Current => s_current;

        /// <summary>Joueur conservé.</summary>
        public PlayerHealth Player => Find<PlayerHealth>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_current = null;

        void Awake()
        {
            if (s_current != null)
            {
                s_current.Replace(this);
                return;
            }
            s_current = this;
            DontDestroyOnLoad(gameObject);
            foreach (GameObject kept in objects)
                if (kept != null) DontDestroyOnLoad(kept);
        }

        // Première image de la nouvelle scène : ses Start sont passés et le joueur est à sa place.
        void Update()
        {
            if (!_arriving) return;
            _arriving = false;
            var checkpoints = Find<CheckpointSystem>();
            if (checkpoints != null) checkpoints.SaveStart();
        }

        void OnDestroy()
        {
            if (s_current == this) s_current = null;
        }

        /// <summary>Détruit les objets conservés et oublie le monde : la prochaine scène chargée repart à neuf.</summary>
        public static void Clear()
        {
            WorldState.Clear();
            if (s_current == null) return;
            PersistentRoot root = s_current;
            s_current = null;
            root.DestroyObjects();
            Destroy(root.gameObject);
        }

        /// <summary>Garde ces objets et supprime ceux de <paramref name="copy"/>, chargés avec la nouvelle scène.</summary>
        void Replace(PersistentRoot copy)
        {
            PlayerHealth player = Player, replaced = copy.Player;
            if (player != null && replaced != null)
            {
                if (player.TryGetComponent(out CharacterController controller)
                    && replaced.TryGetComponent(out CharacterController sceneController))
                    controller.stepOffset = sceneController.stepOffset;
                SpawnPoint.Place(player.transform, replaced.transform.position, replaced.transform.rotation);
            }

            var checkpoints = Find<CheckpointSystem>();
            if (checkpoints != null) checkpoints.Forget();
            _arriving = true;

            copy.DestroyObjects();
            Destroy(copy.gameObject);
        }

        /// <summary>Immédiat : une référence de la scène vers ces objets est nulle dès son Awake, donc recherchée.</summary>
        void DestroyObjects()
        {
            foreach (GameObject item in objects)
                if (item != null) DestroyImmediate(item);
        }

        T Find<T>() where T : Component
        {
            foreach (GameObject item in objects)
            {
                if (item == null) continue;
                var found = item.GetComponentInChildren<T>(true);
                if (found != null) return found;
            }
            return null;
        }
    }
}

using Harmont.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Harmont.Core
{
    /// <summary>
    /// Point d'arrivée nommé d'une scène : le <see cref="SceneTransitionManager"/> y place le joueur,
    /// orienté comme ce transform. À poser au sol, hors de toute zone de sortie.
    /// </summary>
    public sealed class SpawnPoint : MonoBehaviour
    {
        [Tooltip("Nom du point, unique dans la scène : visé par le champ Target Spawn Id des sorties.")]
        [SerializeField] string id;

        public string Id => id;

        /// <summary>Point de ce nom dans la scène, objets inactifs compris ; null s'il est absent ou le nom vide.</summary>
        public static SpawnPoint Find(Scene scene, string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (SpawnPoint point in root.GetComponentsInChildren<SpawnPoint>(true))
                    if (point.id == id) return point;
            return null;
        }

        /// <summary>Place le joueur sur ce point.</summary>
        public void Place(Transform player) => Place(player, transform.position, transform.rotation);

        /// <summary>Déplace le joueur d'un coup, caméra remise derrière lui.</summary>
        internal static void Place(Transform player, Vector3 position, Quaternion rotation)
        {
            var controller = player.GetComponent<CharacterController>();
            bool wasEnabled = controller != null && controller.enabled;
            if (wasEnabled) controller.enabled = false; // sinon le CharacterController annule le déplacement
            player.SetPositionAndRotation(position, rotation);
            if (wasEnabled) controller.enabled = true;
            Physics.SyncTransforms();
            if (player.TryGetComponent(out PlayerCameraController view)) view.SnapBehindPlayer();
        }

        void OnDrawGizmos()
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(transform.position, 0.3f);
            Gizmos.DrawRay(transform.position, transform.forward);
        }
    }
}

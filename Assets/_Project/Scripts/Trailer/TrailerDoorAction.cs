using Harmont.Items;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Harmont.Trailer
{
    /// <summary>
    /// Ouvre la porte d'un plan, à l'opposé de l'ouvreur. La porte du plan remplace celle du décor, sans composant Door :
    /// les objets du décor qu'elle double sont masqués dès son chargement, avant la première image.
    /// </summary>
    public sealed class TrailerDoorAction : MonoBehaviour, ITrailerAction
    {
        [SerializeField] Door door;
        [Tooltip("Personnage qui pousse la porte : elle s'ouvre du côté opposé.")]
        [SerializeField] GameObject opener;
        [Tooltip("Chemins, dans le décor, des objets que le plan remplace.")]
        [SerializeField] string[] replacedDecor = System.Array.Empty<string>();

        void Awake() => SceneManager.sceneLoaded += OnSceneLoaded;

        void OnDestroy() => SceneManager.sceneLoaded -= OnSceneLoaded;

        public void Trigger(string argument)
        {
            if (!door.IsOpen) door.Interact(opener);
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene == gameObject.scene) return;
            foreach (string path in replacedDecor)
            {
                GameObject replaced = GameObject.Find(path);
                if (replaced != null) replaced.SetActive(false);
                else Debug.LogError($"[TrailerDoorAction] Objet « {path} » absent du décor.", this);
            }
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using Harmont.World;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

namespace Harmont.Trailer
{
    /// <summary>
    /// Démarre un plan : charge en additif sa scène de décor, y désactive les objets portant un type listé par
    /// <see cref="TrailerSettings"/> (joueur, HUD, IA, directeurs), puis lance le PlayableDirector.
    /// La désactivation a lieu dans <see cref="SceneManager.sceneLoaded"/>, donc après les Awake du décor mais avant
    /// ses Start et avant toute image. Un décor posé dans le monde (<see cref="WorldPlacement"/>) revient à l'origine. L'image reste noire pendant le chargement et une fois la Timeline finie.
    /// </summary>
    public sealed class TrailerShotLoader : MonoBehaviour
    {
        [SerializeField] TrailerSettings settings;
        [SerializeField] PlayableDirector director;
        [SerializeField] Camera shotCamera;
        [Tooltip("Chemin de la scène de décor (Assets/…/X.unity) ; vide si le plan n'en a pas.")]
        [SerializeField] string decorScenePath;
        [Tooltip("Objets du décor (nom ou chemin) à masquer dans ce plan seulement.")]
        [SerializeField] string[] hiddenDecor = System.Array.Empty<string>();

        IEnumerator Start()
        {
            if (settings == null || director == null || shotCamera == null)
            {
                Debug.LogError("[TrailerShotLoader] Références manquantes.", this);
                yield break;
            }

            shotCamera.enabled = false;
            if (!string.IsNullOrEmpty(decorScenePath))
            {
                SceneManager.sceneLoaded += OnSceneLoaded;
                AsyncOperation load = LoadDecor();
                if (load == null)
                {
                    Debug.LogError($"[TrailerShotLoader] Décor {decorScenePath} impossible à charger.", this);
                    yield break;
                }
                yield return load;

                // Ambiance, skybox et brouillard sont ceux de la scène active.
                SceneManager.SetActiveScene(SceneManager.GetSceneByPath(decorScenePath));
                yield return null; // l'image longue du chargement ne compte pas dans le plan
            }

            shotCamera.enabled = true;
            director.stopped += OnDirectorStopped;
            director.Play();
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (director != null) director.stopped -= OnDirectorStopped;
        }

        /// <summary>Dans l'Éditeur, un décor n'a pas besoin d'être dans la liste des scènes du build.</summary>
        AsyncOperation LoadDecor()
        {
#if UNITY_EDITOR
            return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                decorScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
#else
            return SceneManager.LoadSceneAsync(decorScenePath, LoadSceneMode.Additive);
#endif
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != decorScenePath) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            foreach (WorldPlacement placement in FindObjectsByType<WorldPlacement>()) placement.ResetToOrigin();
            DisableGameplay();
        }

        /// <summary>
        /// Parcourt toutes les scènes sauf celle du plan : le PersistentRoot du décor a déjà déplacé le joueur et le HUD
        /// dans DontDestroyOnLoad.
        /// </summary>
        void DisableGameplay()
        {
            // Le plan se joue à l'origine, sans les cellules ni la vue du monde ouvert.
            foreach (CellStreamer streamer in FindObjectsByType<CellStreamer>()) streamer.gameObject.SetActive(false);

            var types = new HashSet<string>(settings.DisabledTypes);
            foreach (MonoBehaviour behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
            {
                if (behaviour.gameObject.scene == gameObject.scene) continue;
                if (types.Contains(behaviour.GetType().Name)) behaviour.gameObject.SetActive(false);
            }

            foreach (string hidden in hiddenDecor)
            {
                GameObject found = GameObject.Find(hidden);
                if (found != null) found.SetActive(false);
                else Debug.LogError($"[TrailerShotLoader] Objet « {hidden} » absent du décor.", this);
            }
        }

        void OnDirectorStopped(PlayableDirector _)
        {
            if (shotCamera != null) shotCamera.enabled = false;
        }
    }
}

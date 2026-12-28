using System;
using System.Collections;
using Harmont.Items;
using Harmont.Player;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Harmont.Core
{
    /// <summary>
    /// Changement de scène : fondu au noir, chargement, arrivée du joueur sur le <see cref="SpawnPoint"/> nommé,
    /// fondu entrant. Le joueur est celui conservé par <see cref="PersistentRoot"/> ; dans une scène qui n'en a pas,
    /// le joueur de la nouvelle scène reprend PV, boulons et batterie de lampe, l'état étant appliqué
    /// dans <see cref="SceneManager.sceneLoaded"/>, avant les Start : le <see cref="CheckpointSystem"/> enregistre
    /// donc l'état transmis. Aucun contrôle (maps Player et UI) du début du fondu sortant à la fin du fondu entrant ;
    /// le <see cref="GameStateController"/> les rend ensuite. Si le joueur meurt pendant le fondu sortant, le passage
    /// est abandonné. La scène quittée est mémorisée et la scène retrouvée rétablie par <see cref="WorldState"/>.
    /// <see cref="LoadSave"/> charge une sauvegarde par le même fondu, mais avec un joueur et un monde neufs. L'objet (DontDestroyOnLoad) est créé par <see cref="Load"/> et détruit à la fin.
    /// </summary>
    [NoAutoStaticsCleanup] // _active réinitialisé à la main par ResetStatics
    public sealed class SceneTransitionManager : MonoBehaviour
    {
        const string PlayerMapName = "Player";
        const string UIMapName = "UI";
        // Le chargement peut produire une image très longue : elle ne doit pas avaler le fondu entrant.
        const float MaxFadeStep = 0.1f;

        static SceneTransitionManager _active;

        /// <summary>Vrai du début du fondu sortant à la fin du fondu entrant : les contrôles sont coupés.</summary>
        public static bool IsTransitioning => _active != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => _active = null;

        struct PlayerState
        {
            public float health;
            public int bolts;
            public bool hasBattery;
            public float charge;
            public bool flashlightOn;
        }

        PlayerState _state;
        string _spawnId;
        float _fadeDuration;
        Color _color;
        float _alpha;
        bool _arrived;
        Action _restoreWorld; // non nul : chargement d'une sauvegarde
        Func<PlayerHealth, IEnumerator> _restorePlayer;
        IEnumerator _arrival; // suite de _restorePlayer, déroulée sous le voile

        /// <summary>
        /// Lance le passage du joueur vers une scène du build (nom ou chemin). <paramref name="spawnId"/> vide :
        /// le joueur garde sa position dans cette scène. Faux si un passage est en cours, si le joueur est mort
        /// ou si la scène ne peut pas être chargée.
        /// </summary>
        public static bool Load(PlayerHealth player, string scene, string spawnId, float fadeDuration, Color fadeColor)
        {
            if (player == null || player.IsDead || !TryCreate(scene, fadeDuration, fadeColor, out SceneTransitionManager manager))
                return false;
            manager._spawnId = spawnId;
            manager.StartCoroutine(manager.Run(player, scene));
            return true;
        }

        /// <summary>
        /// Charge la scène d'une sauvegarde, même joueur mort ou absent. Sous le voile, la scène en cours est éteinte et les
        /// objets conservés sont détruits (<see cref="PersistentRoot.Clear"/>) : rien de la partie en cours ne subsiste.
        /// <paramref name="restoreWorld"/> remplit alors le <see cref="WorldState"/> ; <paramref name="restorePlayer"/>
        /// reçoit le joueur de la nouvelle scène, entre ses Awake et ses Start ; la suite qu'il renvoie (ou null) est
        /// déroulée sous le voile, qui ne se lève qu'après elle.
        /// </summary>
        internal static bool LoadSave(string scene, float fadeDuration, Color fadeColor, Action restoreWorld,
            Func<PlayerHealth, IEnumerator> restorePlayer)
        {
            if (!TryCreate(scene, fadeDuration, fadeColor, out SceneTransitionManager manager)) return false;
            manager._restoreWorld = restoreWorld;
            manager._restorePlayer = restorePlayer;
            manager.StartCoroutine(manager.Run(null, scene));
            return true;
        }

        static bool TryCreate(string scene, float fadeDuration, Color fadeColor, out SceneTransitionManager manager)
        {
            manager = null;
            if (IsTransitioning) return false;
            if (string.IsNullOrEmpty(scene) || !Application.CanStreamedLevelBeLoaded(scene))
            {
                Debug.LogError($"[Harmont] SceneTransitionManager : scène « {scene} » absente de la liste des scènes du build.");
                return false;
            }

            var go = new GameObject(nameof(SceneTransitionManager));
            DontDestroyOnLoad(go);
            manager = go.AddComponent<SceneTransitionManager>();
            manager._fadeDuration = fadeDuration;
            manager._color = fadeColor;
            _active = manager;
            DisableControls();
            return true;
        }

        /// <summary>Coupe toutes les entrées du jeu ; appelé aussi par le GameStateController pendant un passage.</summary>
        internal static void DisableControls()
        {
            InputActionAsset asset = InputSystem.actions;
            if (asset == null) return;
            asset.FindActionMap(PlayerMapName)?.Disable();
            asset.FindActionMap(UIMapName)?.Disable();
        }

        IEnumerator Run(PlayerHealth player, string scene)
        {
            yield return Fade(0f, 1f);

            // Mort (ou joueur détruit) pendant le fondu : on reste ici, l'écran de mort prend la suite.
            bool loadingSave = _restoreWorld != null;
            if (loadingSave || (player != null && !player.IsDead))
            {
                if (loadingSave) LeaveGame();
                else
                {
                    _state = Capture(player);
                    WorldState.CaptureLoaded();
                }
                SceneManager.sceneLoaded += OnSceneLoaded;
                AsyncOperation load = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
                while (load != null && !load.isDone) yield return null;
                SceneManager.sceneLoaded -= OnSceneLoaded;
                if (_arrival != null) yield return _arrival;
                yield return null; // un rendu de la nouvelle scène sous le voile
            }

            yield return Fade(1f, 0f);
            End();
        }

        /// <summary>Abandonne la partie en cours ; les scènes chargées, cellules comprises, sont éteintes d'abord, pour ne pas tourner sans joueur jusqu'à leur déchargement.</summary>
        void LeaveGame()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (GameObject root in scene.GetRootGameObjects()) root.SetActive(false);
            }
            PersistentRoot.Clear();
            _restoreWorld();
        }

        IEnumerator Fade(float from, float to)
        {
            float t = 0f;
            while (t < _fadeDuration)
            {
                _alpha = Mathf.Lerp(from, to, t / _fadeDuration);
                yield return null;
                t += Mathf.Min(Time.unscaledDeltaTime, MaxFadeStep); // temps réel : indépendant d'un jeu figé
            }
            _alpha = to;
        }

        /// <summary>Fin du passage : les contrôles reviennent selon l'état de jeu de la scène courante.</summary>
        void End()
        {
            _active = null;
            var gameState = FindAnyObjectByType<GameStateController>();
            if (gameState != null) gameState.RefreshControls();
            else InputSystem.actions?.FindActionMap(PlayerMapName)?.Enable(); // scène sans état de jeu
            Destroy(gameObject);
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
            if (_arrived) return;
            _arrived = true;
            DisableControls(); // l'EventSystem de la nouvelle scène vient d'activer ses actions UI
            WorldState.Restore(scene);

            PlayerHealth player = PersistentRoot.Current != null ? PersistentRoot.Current.Player : null;
            bool kept = player != null; // conservé avec tout son état
            if (!kept) player = FindPlayer(scene);
            if (player == null)
            {
                Debug.LogWarning($"[Harmont] SceneTransitionManager : aucun joueur dans {scene.name}, état non transmis.");
                return;
            }

            if (_restorePlayer != null)
            {
                _arrival = _restorePlayer(player);
                return;
            }
            if (!kept) ApplyState(player);

            SpawnPoint spawn = SpawnPoint.Find(scene, _spawnId);
            if (spawn != null) spawn.Place(player.transform);
            else if (!string.IsNullOrEmpty(_spawnId))
                Debug.LogWarning($"[Harmont] SceneTransitionManager : point d'arrivée « {_spawnId} » absent de {scene.name}.");
        }

        static PlayerHealth FindPlayer(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                var player = root.GetComponentInChildren<PlayerHealth>(true);
                if (player != null) return player;
            }
            return null;
        }

        void ApplyState(PlayerHealth player)
        {
            player.Restore(_state.health);
            var bolts = player.GetComponentInChildren<BoltPouch>(true);
            if (bolts != null) bolts.Restore(_state.bolts);
            var flashlight = player.GetComponentInChildren<Flashlight>(true);
            if (flashlight != null && _state.hasBattery)
            {
                flashlight.RestoreCharge(_state.charge);
                flashlight.SetOn(_state.flashlightOn);
            }
        }

        void OnGUI()
        {
            if (_alpha <= 0f) return;
            GUI.depth = -1000; // au-dessus des autres OnGUI
            Color previous = GUI.color;
            GUI.color = new Color(_color.r, _color.g, _color.b, _color.a * _alpha);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = previous;
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_active == this) _active = null;
        }
    }
}

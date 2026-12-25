using System.Collections;
using Harmont.Combat;
using Harmont.Core;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.Quests;
using Harmont.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Aller-retour entre SceneExit_A (zone) et SceneExit_B (porte), générées par Build Scene Exit Test :
    /// PV, boulons et batterie de lampe conservés, arrivée au point de la sortie visée, point de contrôle
    /// enregistré avec l'état transmis, pas de renvoi immédiat par la zone d'arrivée ;
    /// aucun contrôle pendant le fondu ; passage abandonné si le joueur meurt pendant le fondu sortant.
    /// </summary>
    public sealed class SceneExitPlayModeTests
    {
        const string SceneAPath = "Assets/_Project/Scenes/SceneExit_A.unity";
        const string SceneBPath = "Assets/_Project/Scenes/SceneExit_B.unity";
        const string SpawnAId = "A_North";
        const string SpawnBId = "B_North";
        const float Health = 37f;
        const int Bolts = 7;
        const float Charge = 123f;
        const float TransitionTimeout = 10f;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(SceneAPath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{SceneAPath} introuvable (Tools/Harmont/Build Scene Exit Test).");
            while (!load.isDone) yield return null;
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
#endif
            yield return new WaitForSeconds(0.3f); // le joueur se pose au sol
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            while (SceneTransitionManager.IsTransitioning) yield return null;
            PersistentRoot.Clear();
            QuestManager.Clear();
            Scene loaded = SceneManager.GetActiveScene();
            Scene empty = SceneManager.CreateScene("SceneExitTests_Empty");
            SceneManager.SetActiveScene(empty);
            if (loaded.IsValid() && loaded.isLoaded)
            {
                AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
                while (unload != null && !unload.isDone) yield return null;
            }
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
        }

        /// <summary>
        /// Avancer tenu et Échap martelée pendant tout le passage : maps coupées à chaque image, joueur immobile
        /// sur le point d'arrivée, pas de pause ; les contrôles reviennent une fois le fondu terminé.
        /// </summary>
        [UnityTest]
        public IEnumerator Transition_BlocksControlsUntilFadeEnds()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputActionMap playerMap = InputSystem.actions.FindActionMap("Player");
                InputActionMap uiMap = InputSystem.actions.FindActionMap("UI");
                Assert.IsTrue(playerMap.enabled, "Contrôles absents avant le passage.");

                var pressed = new KeyboardState(Key.W, Key.Escape);
                var held = new KeyboardState(Key.W);
                Assert.IsTrue(FindExit().Use(FindPlayer()));

                bool escape = false;
                int framesInB = 0;
                float waited = 0f;
                while (SceneTransitionManager.IsTransitioning && waited < TransitionTimeout)
                {
                    Assert.IsFalse(playerMap.enabled, "Map Player active pendant le fondu.");
                    Assert.IsFalse(uiMap.enabled, "Map UI active pendant le fondu.");
                    var gameState = Object.FindAnyObjectByType<GameStateController>();
                    if (gameState != null) Assert.AreEqual(GameState.Playing, gameState.Current);
                    if (SceneManager.GetActiveScene().path == SceneBPath)
                    {
                        framesInB++;
                        AssertAt(FindPlayer().transform, SpawnBId, "pendant le fondu entrant");
                    }
                    escape = !escape;
                    InputSystem.QueueStateEvent(keyboard, escape ? pressed : held);
                    waited += Time.unscaledDeltaTime;
                    yield return null;
                }
                Assert.IsFalse(SceneTransitionManager.IsTransitioning, "Passage non terminé à temps.");
                Assert.Greater(framesInB, 2, "Fondu entrant absent.");

                Assert.IsTrue(playerMap.enabled, "Contrôles non rendus après le fondu.");
                Assert.IsFalse(uiMap.enabled);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                InputSystem.QueueStateEvent(keyboard, held);
                yield return null;
                yield return null;
                Assert.Greater(Object.FindAnyObjectByType<PlayerInputReader>().Move.y, 0.5f,
                    "Déplacement sans effet après le fondu.");
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }
        }

        /// <summary>Mort pendant le fondu sortant : passage abandonné, la scène reste, l'interface répond.</summary>
        [UnityTest]
        public IEnumerator DeathDuringFadeOut_CancelsTransition()
        {
            PlayerHealth health = FindPlayer();
            Assert.IsTrue(FindExit().Use(health));
            yield return null;
            health.TakeDamage(new DamageInfo(10000f, DamageType.Physical));
            Assert.IsTrue(health.IsDead);

            float waited = 0f;
            while (SceneTransitionManager.IsTransitioning && waited < TransitionTimeout)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.IsFalse(SceneTransitionManager.IsTransitioning, "Passage non terminé à temps.");
            Assert.AreEqual(SceneAPath, SceneManager.GetActiveScene().path);
            Object.FindAnyObjectByType<GameStateController>().SetState(GameState.Dead);
            Assert.IsTrue(InputSystem.actions.FindActionMap("UI").enabled, "Interface inactive après la mort.");
        }

        [UnityTest]
        public IEnumerator RoundTrip_KeepsHealthBoltsAndBattery()
        {
            // Scène A : état non standard.
            PlayerHealth health = FindPlayer();
            health.Restore(Health);
            health.GetComponentInChildren<BoltPouch>().Restore(Bolts);
            Flashlight flashlight = health.GetComponentInChildren<Flashlight>(true);
            Assert.IsTrue(flashlight.HasBattery, "Lampe sans FlashlightConfig.");
            flashlight.SetOn(false); // éteinte : la charge ne bouge plus
            flashlight.RestoreCharge(Charge);

            // Aller : le joueur entre dans la zone de sortie de A.
            SceneExit zone = FindExit();
            Assert.AreEqual(SceneExitMode.Zone, zone.Mode);
            Teleport(health.transform, zone.transform.position);
            yield return WaitForArrival(SceneBPath);

            health = FindPlayer();
            AssertState(health, "après l'aller");
            SceneExit door = FindExit();
            AssertAt(health.transform, SpawnBId, "arrivée dans B");
            Assert.AreEqual(Health, Object.FindAnyObjectByType<CheckpointSystem>().SavedHealth, 1e-4f,
                "Le point de contrôle de B n'a pas enregistré les PV transmis.");

            // Retour : interaction avec la porte de B.
            Assert.AreEqual(SceneExitMode.Door, door.Mode);
            Assert.IsTrue(door.CanInteract(health.gameObject));
            door.Interact(health.gameObject);
            yield return WaitForArrival(SceneAPath);

            health = FindPlayer();
            AssertState(health, "après le retour");
            AssertAt(health.transform, SpawnAId, "arrivée dans A");
            Assert.AreEqual(Bolts, Object.FindAnyObjectByType<CheckpointSystem>().SavedBolts);

            // Arrivée hors de la zone : pas de renvoi vers B.
            yield return new WaitForSeconds(1f);
            Assert.IsFalse(SceneTransitionManager.IsTransitioning, "La zone d'arrivée a relancé un passage.");
            Assert.AreEqual(SceneAPath, SceneManager.GetActiveScene().path);
        }

        /// <summary>
        /// Dix allers-retours depuis A, puis A lancée directement par-dessus : un seul exemplaire de chaque objet
        /// conservé, toujours les mêmes, avec inventaire, morale et quête ; ceux des scènes ne se réveillent jamais.
        /// </summary>
        [UnityTest]
        public IEnumerator TenRoundTrips_KeepSingleInstances()
        {
            PlayerHealth health = FindPlayer();
            var inventory = health.GetComponent<InventoryManager>();
            Assert.IsNotNull(inventory, "Joueur sans inventaire (Tools/Harmont/Build Scene Exit Test).");
            var gameState = Object.FindAnyObjectByType<GameStateController>();
            var hud = Object.FindAnyObjectByType<InventoryUI>(FindObjectsInactive.Include);
            MoralManager moral = MoralManager.Instance;
            Assert.IsNotNull(moral, "MoralManager absent.");

            var item = ScriptableObject.CreateInstance<ItemData>();
            JsonUtility.FromJsonOverwrite("{\"id\":\"test_persistence\"}", item); // sans id, un objet n'est pas enregistré
            var quest = ScriptableObject.CreateInstance<QuestData>();
            quest.id = "test_persistence";
            quest.title = "Test";
            quest.summary = "Test";
            quest.steps = new[] { new QuestStep { id = "step", objective = "Test", targetId = "test" } };
            int awakened = 0;
            void CountAwakened(Scene scene, LoadSceneMode mode)
            {
                // Le pool de douilles est créé par l'Awake du joueur : absent si celui de la scène ne s'est pas réveillé.
                foreach (GameObject root in scene.GetRootGameObjects())
                    if (root.name == $"Casings_{health.name}") awakened++; // les PNJ ont aussi le leur
            }

            SceneManager.sceneLoaded += CountAwakened;
            try
            {
                Assert.IsTrue(inventory.TryAdd(item));
                moral.ModifyMoral(-5f, "test");
                float score = moral.Score;
                Assert.IsTrue(QuestManager.TryStart(quest));

                for (int trip = 1; trip <= 20; trip++)
                {
                    bool toB = trip % 2 == 1;
                    Assert.IsTrue(FindExit().Use(health), $"Passage {trip} refusé.");
                    yield return WaitForArrival(toB ? SceneBPath : SceneAPath);
                    AssertAt(health.transform, toB ? SpawnBId : SpawnAId, $"passage {trip}");
                    AssertKept($"passage {trip}");
                }

#if UNITY_EDITOR
                // Chargement direct, sans SceneTransitionManager.
                AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(SceneAPath,
                    new LoadSceneParameters(LoadSceneMode.Single));
                while (!load.isDone) yield return null;
                yield return null;
                yield return null;
                AssertKept("chargement direct");
                Assert.Less(health.transform.position.magnitude, 0.5f, "Joueur hors du départ de la scène.");
#endif

                // Les effets de tir, perdus avec l'ancienne scène, se recréent.
                health.GetComponent<ShotEffects>().PlayFlash(health.transform, false);
                Assert.IsTrue(health.GetComponent<ShotEffects>().IsFlashing);

                void AssertKept(string when)
                {
                    AssertSingle(health, when);
                    Assert.AreSame(inventory, health.GetComponent<InventoryManager>(), when); // la scène a aussi des conteneurs
                    AssertSingle(gameState, when);
                    AssertSingle(hud, when);
                    AssertSingle(moral, when);
                    AssertSingle(PersistentRoot.Current, when);
                    AssertSingle(Object.FindAnyObjectByType<Camera>(), when);
                    AssertSingle(Object.FindAnyObjectByType<AudioListener>(), when);
                    AssertSingle(Object.FindAnyObjectByType<EventSystem>(), when);
                    Assert.AreEqual(0, awakened, $"Joueur de la scène réveillé, {when}.");
                    Assert.AreSame(moral, MoralManager.Instance);
                    Assert.AreEqual(1, inventory.Count(item), $"Inventaire, {when}.");
                    Assert.AreEqual(score, moral.Score, 1e-4f, $"Morale, {when}.");
                    Assert.AreEqual(QuestStatus.Active, QuestManager.GetStatus(quest), $"Quête, {when}.");
                    var checkpoints = Object.FindAnyObjectByType<CheckpointSystem>();
                    Assert.IsTrue(checkpoints.HasSave, $"Départ non enregistré, {when}.");
                    Assert.Less(Vector3.Distance(checkpoints.SavedPosition, health.transform.position), 0.3f,
                        $"Départ enregistré dans l'ancienne scène, {when}.");
                }
            }
            finally
            {
                SceneManager.sceneLoaded -= CountAwakened;
                Object.Destroy(item);
                Object.Destroy(quest);
            }
        }

        static void AssertSingle<T>(T expected, string when) where T : Component
        {
            T[] all = Object.FindObjectsByType<T>(FindObjectsInactive.Include);
            Assert.AreEqual(1, all.Length, $"{typeof(T).Name} en double ou absent, {when}.");
            Assert.AreSame(expected, all[0], $"{typeof(T).Name} remplacé, {when}.");
        }

        static IEnumerator WaitForArrival(string scenePath)
        {
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(SceneTransitionManager.IsTransitioning, "Aucun passage lancé.");
            float waited = 0f;
            while (SceneTransitionManager.IsTransitioning && waited < TransitionTimeout)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.IsFalse(SceneTransitionManager.IsTransitioning, "Passage non terminé à temps.");
            Assert.AreEqual(scenePath, SceneManager.GetActiveScene().path);
        }

        static void AssertState(PlayerHealth health, string when)
        {
            Assert.AreEqual(Health, health.Current, 1e-4f, $"PV {when}.");
            Assert.AreEqual(Bolts, health.GetComponentInChildren<BoltPouch>().Count, $"Boulons {when}.");
            Flashlight flashlight = health.GetComponentInChildren<Flashlight>(true);
            Assert.AreEqual(Charge, flashlight.Charge, 1e-3f, $"Batterie {when}.");
            Assert.IsFalse(flashlight.IsOn, $"Lampe rallumée {when}.");
        }

        static void AssertAt(Transform player, string spawnId, string when)
        {
            SpawnPoint spawn = SpawnPoint.Find(SceneManager.GetActiveScene(), spawnId);
            Assert.IsNotNull(spawn, $"SpawnPoint « {spawnId} » absent.");
            Vector3 delta = player.position - spawn.transform.position;
            delta.y = 0f;
            Assert.Less(delta.magnitude, 0.2f, $"Position {when}.");
        }

        static PlayerHealth FindPlayer()
        {
            var health = Object.FindAnyObjectByType<PlayerHealth>();
            Assert.IsNotNull(health, "Player absent.");
            return health;
        }

        static SceneExit FindExit()
        {
            var exit = Object.FindAnyObjectByType<SceneExit>();
            Assert.IsNotNull(exit, "SceneExit absente.");
            return exit;
        }

        static void Teleport(Transform player, Vector3 position)
        {
            var controller = player.GetComponent<CharacterController>();
            controller.enabled = false;
            player.position = position;
            controller.enabled = true;
            Physics.SyncTransforms();
        }
    }
}

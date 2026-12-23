using System.Collections;
using Harmont.Core;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.UI;
using NUnit.Framework;
using UnityEngine;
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
    /// Tests PlayMode dans la vraie scène TestRoom (générée par Build Test Room) : couloir de lancer
    /// (cibles à 5, 10 et 15 m), lancer qui consomme un boulon, ramassage qui le rend,
    /// mort puis « Reprendre » qui restaure PV et boulons du point de contrôle. Clavier et souris virtuels.
    /// </summary>
    public sealed class TestRoomPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/TestRoom.unity";
        const float LaneLength = 20f;
        const float LaneHalfWidth = 1.5f;
        static readonly float[] TargetDistances = { 5f, 10f, 15f };

        Scene _scene;
        Keyboard _keyboard;
        Mouse _mouse;
        GameObject _player;
        PlayerHealth _health;
        BoltPouch _pouch;
        BoltThrower _thrower;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath,
                new LoadSceneParameters(LoadSceneMode.Additive));
            Assert.IsNotNull(load, $"{ScenePath} introuvable (Tools/Harmont/Build Test Room).");
            while (!load.isDone) yield return null;
            _scene = SceneManager.GetSceneByPath(ScenePath);
            SceneManager.SetActiveScene(_scene);
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
#endif
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();

            _health = Object.FindAnyObjectByType<PlayerHealth>();
            Assert.IsNotNull(_health, "Player absent de TestRoom.");
            _player = _health.gameObject;
            _pouch = _player.GetComponentInChildren<BoltPouch>();
            _thrower = _player.GetComponent<BoltThrower>();

            // La caméra ne doit pas suivre la vraie souris : le cap reste celui du spawn (+Z).
            var cameraController = _player.GetComponent<PlayerCameraController>();
            if (cameraController != null) cameraController.enabled = false;
            yield return new WaitForSeconds(0.3f); // le joueur se pose au sol
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_keyboard != null) InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            if (_mouse != null) InputSystem.QueueStateEvent(_mouse, new MouseState());
            yield return null;
            if (_keyboard != null) InputSystem.RemoveDevice(_keyboard);
            if (_mouse != null) InputSystem.RemoveDevice(_mouse);
            if (_scene.IsValid() && _scene.isLoaded)
            {
                AsyncOperation unload = SceneManager.UnloadSceneAsync(_scene);
                while (unload != null && !unload.isDone) yield return null;
            }
            if (MoralManager.Instance != null) Object.Destroy(MoralManager.Instance.gameObject); // persistant
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
        }

        [UnityTest]
        public IEnumerator ThrowingLane_TargetsAt5_10_15m()
        {
            Vector3 start = LaneStart();
            for (int i = 0; i < TargetDistances.Length; i++)
            {
                GameObject target = GameObject.Find($"ThrowingTargets/Target_{TargetDistances[i]:0}m");
                Assert.IsNotNull(target, $"Cible à {TargetDistances[i]} m absente.");
                Assert.AreEqual(TargetDistances[i], target.transform.position.z - start.z, 0.01f,
                    $"Cible {target.name} mal placée.");
                Assert.IsNotNull(target.GetComponentInChildren<Collider>(), $"{target.name} doit arrêter les boulons.");
            }

            GameObject end = GameObject.Find("Environment/ThrowingLane/Wall_End");
            Assert.IsNotNull(end, "Mur du fond du couloir de lancer absent.");
            float length = end.GetComponent<Collider>().bounds.min.z - start.z;
            Assert.AreEqual(LaneLength, length, 0.01f, "Le couloir de lancer doit mesurer 20 m.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Lane_ThrowConsumesBolt_PickupGivesItBack()
        {
            Teleport(LaneStart());
            yield return new WaitForSeconds(0.2f);
            int start = _pouch.Count;

            BoltProjectile bolt = null;
            yield return Throw(0.5f, b => bolt = b);
            Assert.IsNotNull(bolt, "Relâcher ThrowBolt doit lancer un boulon.");
            Assert.AreEqual(start - 1, _pouch.Count, "Lancer doit consommer un boulon.");

            float elapsed = 0f;
            while (!bolt.IsAtRest && elapsed < 12f)
            {
                yield return null;
                elapsed += Time.deltaTime;
            }
            Assert.IsTrue(bolt.IsAtRest, "Le boulon doit s'immobiliser.");
            Vector3 rest = bolt.transform.position, lane = LaneStart();
            Assert.Less(Mathf.Abs(rest.x - lane.x), LaneHalfWidth, "Le boulon doit retomber dans le couloir.");
            Assert.That(rest.z - lane.z, Is.InRange(0f, LaneLength), "Le boulon doit retomber dans le couloir.");

            Assert.IsTrue(bolt.CanInteract(_player), "Un boulon immobile se ramasse.");
            bolt.Interact(_player);
            Assert.AreEqual(start, _pouch.Count, "Ramasser doit rendre le boulon.");
            Assert.IsFalse(bolt.gameObject.activeSelf, "Le boulon ramassé retourne au pool.");
        }

        [UnityTest]
        public IEnumerator LootCrate_TakeAllEmptiesIt_AndItStaysEmpty()
        {
            var crate = GameObject.Find("LootCrate_Test")?.GetComponent<LootContainer>();
            Assert.IsNotNull(crate, "Caisse de test LootCrate_Test absente de TestRoom.");
            var ui = Object.FindAnyObjectByType<TransferUI>(FindObjectsInactive.Include);
            Assert.IsNotNull(ui, "TransferUI absent du HUD (Tools/Harmont/Build HUD).");
            var gameState = Object.FindAnyObjectByType<GameStateController>();
            var inventory = _player.GetComponent<InventoryManager>();
            Assert.IsFalse(crate.IsEmpty, "La caisse de test doit être remplie.");
            int crateUnits = 0;
            foreach (var stack in crate.Inventory.Stacks) crateUnits += stack.Amount;
            int playerUnits = TotalUnits(inventory);

            Assert.IsTrue(crate.CanInteract(_player));
            crate.Interact(_player);
            yield return null;
            Assert.IsTrue(ui.IsOpen, "Fouiller la caisse ouvre l'écran de transfert.");
            Assert.AreEqual(GameState.Looting, gameState.Current);
            Assert.AreEqual(crate.Inventory.Stacks.Count, ui.ContainerRowCount);

            Assert.IsTrue(ui.TakeAll(), "« Tout prendre » vide la caisse.");
            yield return null;
            Assert.IsTrue(crate.IsEmpty);
            Assert.AreEqual(0, ui.ContainerRowCount);
            Assert.AreEqual(playerUnits + crateUnits, TotalUnits(inventory), "Tout le contenu passe dans l'inventaire.");

            // Échap referme l'écran.
            _keyboard = _keyboard ?? InputSystem.AddDevice<Keyboard>();
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Escape));
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            Assert.IsFalse(ui.IsOpen, "Échap referme l'écran de transfert.");
            Assert.AreEqual(GameState.Playing, gameState.Current);

            yield return new WaitForSeconds(0.5f);
            StringAssert.Contains("(vide)", crate.Prompt);
            crate.Interact(_player);
            yield return null;
            Assert.IsTrue(ui.IsOpen);
            Assert.IsTrue(crate.IsEmpty, "La caisse reste vide.");
            Assert.AreEqual(0, ui.ContainerRowCount);
            ui.Close();
            yield return null;
            Assert.AreEqual(GameState.Playing, gameState.Current);
        }

        static int TotalUnits(InventoryManager inventory)
        {
            int total = 0;
            foreach (var stack in inventory.Stacks) total += stack.Amount;
            return total;
        }

        [UnityTest]
        public IEnumerator DeathThenRetry_RestoresHealthAndBolts()
        {
            var system = Object.FindAnyObjectByType<CheckpointSystem>();
            var gameState = Object.FindAnyObjectByType<GameStateController>();
            var screen = Object.FindAnyObjectByType<DeathScreen>(FindObjectsInactive.Include);
            Assert.IsNotNull(system, "CheckpointSystem absent de TestRoom.");
            Assert.IsNotNull(screen, "DeathScreen absent de TestRoom.");
            Assert.IsTrue(system.HasSave, "Le point de départ doit être enregistré.");

            Teleport(LaneStart());
            yield return new WaitForSeconds(0.2f);
            yield return Throw(0.05f, _ => { });
            _pouch.TryConsume();
            _health.TakeDamage(new DamageInfo(30f, DamageType.Physical));
            Assert.AreNotEqual(system.SavedBolts, _pouch.Count);
            Assert.AreNotEqual(system.SavedHealth, _health.Current);

            _health.TakeDamage(new DamageInfo(_health.Max, DamageType.Physical));
            yield return null;
            Assert.AreEqual(GameState.Dead, gameState.Current, "Mourir doit passer en état Dead.");

            float timeout = 5f;
            while (!screen.IsRetryAvailable && timeout > 0f)
            {
                timeout -= Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.IsTrue(screen.IsRetryAvailable, "Le bouton « Reprendre » doit apparaître.");
            screen.GetComponentInChildren<UnityEngine.UI.Button>().onClick.Invoke();
            yield return null;

            Assert.AreEqual(GameState.Playing, gameState.Current, "Reprendre doit repasser en Playing.");
            Assert.IsFalse(_health.IsDead);
            Assert.AreEqual(system.SavedHealth, _health.Current, 0.001f, "Reprendre doit restaurer les PV.");
            Assert.AreEqual(system.SavedBolts, _pouch.Count, "Reprendre doit restaurer les boulons.");
            Assert.Less(Vector3.Distance(system.SavedPosition, _player.transform.position), 0.1f,
                "Reprendre doit ramener au point de contrôle.");
        }

        [UnityTest]
        public IEnumerator PickupUseDieRetry_RestoresInventoryAndCrate()
        {
            var system = Object.FindAnyObjectByType<CheckpointSystem>();
            var gameState = Object.FindAnyObjectByType<GameStateController>();
            var screen = Object.FindAnyObjectByType<DeathScreen>(FindObjectsInactive.Include);
            var inventory = _player.GetComponent<InventoryManager>();
            var user = _player.GetComponent<ItemEffectUser>();
            var crate = GameObject.Find("LootCrate_Test")?.GetComponent<LootContainer>();
            var ui = Object.FindAnyObjectByType<TransferUI>(FindObjectsInactive.Include);
            Assert.IsNotNull(system, "CheckpointSystem absent de TestRoom.");
            Assert.IsNotNull(inventory, "InventoryManager absent du Player.");
            Assert.IsNotNull(user, "ItemEffectUser absent du Player.");
            Assert.IsNotNull(crate, "Caisse de test LootCrate_Test absente de TestRoom.");
            Assert.IsNotNull(ui, "TransferUI absent du HUD.");
            Assert.IsTrue(system.HasSave, "Le point de départ doit être enregistré.");
            Assert.IsNotNull(system.SavedInventory, "Le point de contrôle enregistre l'inventaire.");
            Assert.IsNotNull(system.SavedContainer(crate), "Le point de contrôle enregistre la caisse.");

            string savedPlayer = Describe(inventory);
            string savedCrate = Describe(crate.Inventory);
            Assert.IsFalse(crate.IsEmpty, "La caisse de test doit être remplie.");

            // Ramasser : un soin posé au sol.
            WorldItem heal = null;
            foreach (var item in Object.FindObjectsByType<WorldItem>(FindObjectsInactive.Exclude))
                if (item.Item.Effect != null && item.Item.Effect.HealAmount > 0f && inventory.CanFit(item.Item, item.Amount))
                {
                    heal = item;
                    break;
                }
            Assert.IsNotNull(heal, "Un soin doit être posé au sol de TestRoom.");
            Assert.AreEqual(PickupResult.PickedUp, heal.TryPickup(inventory));
            yield return null;

            // Vider la caisse.
            crate.Interact(_player);
            yield return null;
            Assert.IsTrue(ui.TakeAll(), "« Tout prendre » vide la caisse.");
            ui.Close();
            yield return null;
            Assert.IsTrue(crate.IsEmpty);

            // Utiliser : soin rapide après une blessure.
            _health.TakeDamage(new DamageInfo(40f, DamageType.Physical));
            string beforeUse = Describe(inventory);
            Assert.IsTrue(user.QuickHeal(), "Le soin rapide doit s'appliquer.");
            yield return null;
            Assert.AreNotEqual(beforeUse, Describe(inventory), "Utiliser consomme un soin.");
            Assert.AreNotEqual(savedPlayer, Describe(inventory));

            // Mourir puis reprendre.
            _health.TakeDamage(new DamageInfo(_health.Max * 2f, DamageType.Physical));
            yield return null;
            Assert.AreEqual(GameState.Dead, gameState.Current, "Mourir doit passer en état Dead.");
            float timeout = 5f;
            while (!screen.IsRetryAvailable && timeout > 0f)
            {
                timeout -= Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.IsTrue(screen.IsRetryAvailable, "Le bouton « Reprendre » doit apparaître.");
            screen.GetComponentInChildren<UnityEngine.UI.Button>().onClick.Invoke();
            yield return null;

            Assert.AreEqual(GameState.Playing, gameState.Current);
            Assert.AreEqual(savedPlayer, Describe(inventory), "Reprendre rend l'inventaire du point de contrôle.");
            Assert.AreEqual(savedCrate, Describe(crate.Inventory), "Reprendre remplit la caisse comme au point de contrôle.");
            Assert.IsFalse(crate.IsEmpty);
            Assert.AreEqual(system.SavedHealth, _health.Current, 0.001f);

            // Après la reprise, l'inventaire reste cohérent (place et poids recalculés).
            float weight = 0f;
            foreach (var stack in inventory.Stacks) weight += stack.WeightKg;
            Assert.AreEqual(weight, inventory.TotalWeightKg, 0.001f);
            foreach (var stack in inventory.Stacks)
                Assert.AreSame(stack, inventory.GetStackAt(stack.Slot), "Chaque pile retrouve sa case.");
        }

        static string Describe(InventoryManager inventory)
        {
            var parts = new System.Collections.Generic.List<string>();
            foreach (var stack in inventory.Stacks) parts.Add($"{stack.Item.Id}@{stack.Slot}x{stack.Amount}");
            parts.Sort(System.StringComparer.Ordinal);
            return string.Join(";", parts);
        }

        static Vector3 LaneStart()
        {
            GameObject line = GameObject.Find("ThrowingTargets/StartLine");
            Assert.IsNotNull(line, "Ligne de départ du couloir de lancer absente.");
            Vector3 p = line.transform.position;
            return new Vector3(p.x, 0f, p.z);
        }

        void Teleport(Vector3 position)
        {
            var controller = _player.GetComponent<CharacterController>();
            controller.enabled = false;
            _player.transform.SetPositionAndRotation(position, Quaternion.identity);
            controller.enabled = true;
            Physics.SyncTransforms();
        }

        IEnumerator Throw(float holdSeconds, System.Action<BoltProjectile> result)
        {
            BoltProjectile bolt = null;
            void OnThrown(BoltProjectile b, float _) => bolt = b;
            _thrower.Thrown += OnThrown;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.G));
            yield return new WaitForSeconds(holdSeconds);
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            // Le boulon part au geste (Animation Event), quelques dixièmes de seconde après le relâchement.
            float elapsed = 0f;
            while (bolt == null && elapsed < 1.5f)
            {
                yield return null;
                elapsed += Time.deltaTime;
            }
            _thrower.Thrown -= OnThrown;
            result(bolt);
        }
    }
}

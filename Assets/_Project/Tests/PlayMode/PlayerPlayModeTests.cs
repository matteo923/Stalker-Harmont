using System.Collections;
using Harmont.Items;
using Harmont.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Tests PlayMode du prefab Player : collision avec un mur, vitesses marche/course/visée (±5 %),
    /// décharge de la batterie de la lampe, lancer chargé de boulons (court/long, annulation par Aim), compteur HUD de boulons, ramassage, écran de mort, zone de dégâts et reprise. Entrées simulées par un clavier et une souris virtuels.
    /// </summary>
    public sealed class PlayerPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string MotorConfigPath = "Assets/_Project/ScriptableObjects/Player/PlayerMotorConfig.asset";
        const string BoltConfigPath = "Assets/_Project/ScriptableObjects/Items/BoltConfig.asset";
        const string EnvironmentLayer = "Environment";
        const float SpeedTolerance = 0.05f;
        const float SettleTime = 1f;
        const float MeasureTime = 1f;

        const string HudPrefabPath = "Assets/_Project/Prefabs/HUD.prefab";

        GameObject _floor, _wall, _player, _poolGo, _hud;
        Harmont.Core.GameStateController _gameState;
        BoltConfig _boltConfig;
        Keyboard _keyboard;
        Mouse _mouse;
        PlayerMotorConfig _config;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            _config = AssetDatabase.LoadAssetAtPath<PlayerMotorConfig>(MotorConfigPath);
#else
            GameObject prefab = null;
#endif
            Assert.IsNotNull(prefab, $"{PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
            Assert.IsNotNull(_config, $"{MotorConfigPath} introuvable (Tools/Harmont/Build Player).");

            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();

            _floor = CreateBox("TestFloor", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f));
            _player = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            yield return null;

            // La caméra ne doit pas suivre la vraie souris pendant le test : le cap reste +Z.
            var cameraController = _player.GetComponent<PlayerCameraController>();
            if (cameraController != null) cameraController.enabled = false;
            yield return new WaitForSeconds(0.2f); // le joueur se pose au sol
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Release();
            yield return null;
            if (_keyboard != null) InputSystem.RemoveDevice(_keyboard);
            if (_mouse != null) InputSystem.RemoveDevice(_mouse);
            if (_player != null) Object.Destroy(_player);
            if (_floor != null) Object.Destroy(_floor);
            if (_wall != null) Object.Destroy(_wall);
            if (_poolGo != null) Object.Destroy(_poolGo);
            if (_hud != null) Object.Destroy(_hud);
            if (_gameState != null)
            {
                Object.Destroy(_gameState.gameObject); // OnDestroy remet timeScale à 1
                InputSystem.actions.FindActionMap("UI").Disable();
                InputSystem.actions.FindActionMap("Player").Enable();
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator Player_DoesNotPassThroughWall()
        {
            const float wallFront = 2f;
            const float wallThickness = 0.3f;
            _wall = CreateBox("TestWall", new Vector3(0f, 1.5f, wallFront + wallThickness * 0.5f),
                new Vector3(6f, 3f, wallThickness));

            Press(run: true, aim: false);
            yield return new WaitForSeconds(3f); // > 10 m à pleine course sans mur

            var controller = _player.GetComponent<CharacterController>();
            float frontOfCapsule = _player.transform.position.z + controller.radius;
            Assert.Greater(_player.transform.position.z, 1f, "Le joueur n'a pas avancé jusqu'au mur.");
            Assert.LessOrEqual(frontOfCapsule, wallFront + 0.05f, "Le joueur a traversé le mur.");
        }

        [UnityTest]
        public IEnumerator WalkSpeed_MatchesConfig() => MeasureSpeed(run: false, aim: false, _config.walkSpeed);

        [UnityTest]
        public IEnumerator RunSpeed_MatchesConfig() => MeasureSpeed(run: true, aim: false, _config.runSpeed);

        [UnityTest]
        public IEnumerator AimSpeed_MatchesConfig() => MeasureSpeed(run: false, aim: true, _config.aimSpeed);

        [UnityTest]
        public IEnumerator FlashlightBattery_DrainsWhenOn()
        {
            var flashlight = _player.GetComponentInChildren<Flashlight>();
            Assert.IsNotNull(flashlight, "Flashlight absente du prefab Player.");
            Assert.IsTrue(flashlight.HasBattery, "FlashlightConfig non assignée.");

            flashlight.SetOn(true);
            Assert.IsTrue(flashlight.IsOn);
            float before = flashlight.Charge;
            yield return new WaitForSeconds(1f);

            Assert.Less(flashlight.Charge, before, "La batterie ne baisse pas lampe allumée.");

            flashlight.SetOn(false);
            float off = flashlight.Charge;
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(off, flashlight.Charge, 1e-4f, "La batterie baisse lampe éteinte.");
        }

        [UnityTest]
        public IEnumerator BoltThrow_ShortAndLongPress_GiveDifferentDistances()
        {
            var thrower = _player.GetComponent<BoltThrower>();
            var pouch = _player.GetComponent<BoltPouch>();
            Assert.IsNotNull(thrower, "BoltThrower absent du prefab Player.");
            CreateBoltPool();
            int startCount = pouch.Count;

            float shortSpeed = 0f, shortDistance = 0f;
            yield return ThrowAndMeasure(thrower, 0.05f, (s, d) => { shortSpeed = s; shortDistance = d; });
            float longSpeed = 0f, longDistance = 0f;
            yield return ThrowAndMeasure(thrower, 1.3f, (s, d) => { longSpeed = s; longDistance = d; });

            Assert.AreEqual(startCount - 2, pouch.Count, "Chaque lancer doit consommer un boulon.");
            Assert.AreEqual(_boltConfig.maxThrowSpeed, longSpeed, 0.01f, "Appui long : vitesse maximale attendue.");
            Assert.Less(shortSpeed, _boltConfig.minThrowSpeed + 1f, "Appui court : vitesse proche du minimum attendue.");
            Assert.Greater(longDistance, shortDistance + 1f,
                $"Distances trop proches : court {shortDistance:0.00} m, long {longDistance:0.00} m.");
        }

        [UnityTest]
        public IEnumerator BoltThrow_AimCancelsCharge()
        {
            var thrower = _player.GetComponent<BoltThrower>();
            var pouch = _player.GetComponent<BoltPouch>();
            CreateBoltPool();
            int startCount = pouch.Count;
            int thrown = 0;
            thrower.Thrown += (_, _) => thrown++;

            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.G));
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(thrower.IsCharging, "Maintenir ThrowBolt doit charger.");
            InputSystem.QueueStateEvent(_mouse, new MouseState().WithButton(MouseButton.Right));
            yield return null;
            yield return null;
            Assert.IsFalse(thrower.IsCharging, "Aim doit annuler la charge.");
            InputSystem.QueueStateEvent(_mouse, new MouseState());
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return new WaitForSeconds(0.2f);

            Assert.AreEqual(0, thrown, "Aucun boulon ne doit partir après annulation.");
            Assert.AreEqual(startCount, pouch.Count, "Aucun boulon ne doit être consommé après annulation.");
        }

        [UnityTest]
        public IEnumerator BoltCounter_FollowsEachThrow()
        {
#if UNITY_EDITOR
            var hudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath);
#else
            GameObject hudPrefab = null;
#endif
            Assert.IsNotNull(hudPrefab, $"{HudPrefabPath} introuvable (Tools/Harmont/Build HUD).");
            var thrower = _player.GetComponent<BoltThrower>();
            var pouch = _player.GetComponent<BoltPouch>();
            CreateBoltPool();
            _hud = Object.Instantiate(hudPrefab);
            yield return null; // BoltCounter.Start trouve la sacoche et le lanceur

            var counter = _hud.GetComponentInChildren<Harmont.UI.BoltCounter>();
            Assert.IsNotNull(counter, "BoltCounter absent du HUD.");
            var label = counter.GetComponentInChildren<UnityEngine.UI.Text>();
            var gauge = counter.GetComponentInChildren<CanvasGroup>();
            AssertCountShown(label, pouch.Count);
            Assert.AreEqual(0f, gauge.alpha, "La jauge de charge doit être masquée hors charge.");

            for (int i = 0; i < 3; i++)
            {
                int expected = pouch.Count - 1;
                InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.G));
                yield return new WaitForSeconds(0.3f);
                Assert.IsTrue(thrower.IsCharging, "Maintenir ThrowBolt doit charger.");
                Assert.AreEqual(1f, gauge.alpha, "La jauge de charge doit être visible pendant le maintien.");
                InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
                yield return null;
                yield return null;
                yield return WaitForThrow(() => pouch.Count == expected);
                yield return null; // relâchement du geste avant le prochain appui

                Assert.AreEqual(expected, pouch.Count, "Chaque lancer doit consommer un boulon.");
                AssertCountShown(label, expected);
                Assert.AreEqual(0f, gauge.alpha, "La jauge de charge doit disparaître après le lancer.");
            }
        }

        [UnityTest]
        public IEnumerator Death_ShowsScreenAndBlocksControls()
        {
#if UNITY_EDITOR
            var hudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath);
#else
            GameObject hudPrefab = null;
#endif
            Assert.IsNotNull(hudPrefab, $"{HudPrefabPath} introuvable (Tools/Harmont/Build HUD).");
            _gameState = new GameObject("TestGameState").AddComponent<Harmont.Core.GameStateController>();
            _hud = Object.Instantiate(hudPrefab);
            yield return null;

            var screen = _hud.GetComponentInChildren<Harmont.UI.DeathScreen>(true);
            Assert.IsNotNull(screen, "DeathScreen absent du HUD.");
            Assert.IsFalse(screen.IsShown, "L'écran de mort doit être masqué en jeu.");

            bool retried = false;
            System.Action<Harmont.Core.RetryRequested> onRetry = _ => retried = true;
            Harmont.Core.EventBus.Subscribe(onRetry);
            try
            {
                var health = _player.GetComponent<PlayerHealth>();
                health.TakeDamage(new Harmont.Core.DamageInfo(health.Max, Harmont.Core.DamageType.Physical));
                yield return null;

                Assert.AreEqual(Harmont.Core.GameState.Dead, _gameState.Current, "Mourir doit passer en état Dead.");
                Assert.AreEqual(0f, Time.timeScale, "Le jeu doit être figé à la mort.");
                Assert.IsFalse(InputSystem.actions.FindActionMap("Player").enabled, "Les commandes de jeu doivent être coupées.");
                Assert.IsTrue(screen.IsShown, "L'écran de mort doit s'afficher.");

                Vector3 before = _player.transform.position;
                InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.W));
                float timeout = 5f;
                while (!screen.IsRetryAvailable && timeout > 0f)
                {
                    timeout -= Time.unscaledDeltaTime;
                    yield return null;
                }
                InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
                Assert.IsTrue(screen.IsRetryAvailable, "Le bouton « Reprendre » doit apparaître après le fondu.");
                Assert.Less(Vector3.Distance(before, _player.transform.position), 0.01f, "Le joueur ne doit plus bouger une fois mort.");

                yield return null; // le Canvas doit avoir rendu le bouton tout juste activé pour qu'il soit touchable
                var button = screen.GetComponentInChildren<UnityEngine.UI.Button>();
                var eventSystem = UnityEngine.EventSystems.EventSystem.current;
                Assert.IsNotNull(eventSystem, "EventSystem absent du HUD.");
                var pointer = new UnityEngine.EventSystems.PointerEventData(eventSystem)
                {
                    position = RectTransformUtility.WorldToScreenPoint(null, button.transform.position)
                };
                var hits = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
                eventSystem.RaycastAll(pointer, hits);
                Assert.IsTrue(hits.Count > 0 && hits[0].gameObject == button.gameObject,
                    "Un clic souris sur « Reprendre » doit atteindre le bouton (GraphicRaycaster sur le Canvas). " +
                    $"Point {pointer.position}, écran {Screen.width}x{Screen.height}, " +
                    $"premier touché : {(hits.Count > 0 ? hits[0].gameObject.name : "aucun")} ({hits.Count}).");

                button.onClick.Invoke();
                Assert.IsTrue(retried, "« Reprendre » doit publier RetryRequested.");
            }
            finally
            {
                Harmont.Core.EventBus.Unsubscribe(onRetry);
            }
        }

        [UnityTest]
        public IEnumerator Checkpoint_RetryRestoresLastReachedState()
        {
#if UNITY_EDITOR
            var hudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath);
#else
            GameObject hudPrefab = null;
#endif
            Assert.IsNotNull(hudPrefab, $"{HudPrefabPath} introuvable (Tools/Harmont/Build HUD).");
            _gameState = new GameObject("TestGameState").AddComponent<Harmont.Core.GameStateController>();
            var system = _gameState.gameObject.AddComponent<Harmont.Core.CheckpointSystem>();
            _hud = Object.Instantiate(hudPrefab);

            // Trigger au sol 2 m devant le joueur (cap +Z), layer Ignore Raycast.
            _wall = new GameObject("TestCheckpoint") { layer = 2 };
            _wall.transform.position = new Vector3(0f, 0f, 2f);
            var box = _wall.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(3f, 2.5f, 1f);
            box.center = Vector3.up * 1.25f;
            var checkpoint = _wall.AddComponent<Harmont.Core.Checkpoint>();
            yield return null;

            var health = _player.GetComponent<PlayerHealth>();
            var pouch = _player.GetComponentInChildren<BoltPouch>();
            health.TakeDamage(new Harmont.Core.DamageInfo(40f, Harmont.Core.DamageType.Physical));
            pouch.TryConsume();
            float savedHealth = health.Current;
            int savedBolts = pouch.Count;

            // Avancer jusqu'au point de contrôle.
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.W));
            float timeout = 4f;
            while (!checkpoint.IsReached && timeout > 0f)
            {
                timeout -= Time.deltaTime;
                yield return null;
            }
            Assert.IsTrue(checkpoint.IsReached, "Le joueur doit atteindre le point de contrôle.");
            Assert.AreSame(checkpoint, system.Last);

            // Continuer, perdre des boulons, puis mourir plus loin.
            yield return new WaitForSeconds(1.5f);
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            pouch.TryConsume();
            pouch.TryConsume();
            yield return null;
            Assert.Greater(_player.transform.position.z, 2.5f, "Le joueur doit avoir dépassé le point de contrôle.");
            health.TakeDamage(new Harmont.Core.DamageInfo(health.Max, Harmont.Core.DamageType.Physical));
            yield return null;
            Assert.AreEqual(Harmont.Core.GameState.Dead, _gameState.Current);

            Harmont.Core.EventBus.Publish(new Harmont.Core.RetryRequested());
            yield return null;

            Assert.AreEqual(Harmont.Core.GameState.Playing, _gameState.Current, "Reprendre doit repasser en Playing.");
            Assert.AreEqual(1f, Time.timeScale, "Le jeu ne doit plus être figé.");
            Assert.Less(Vector3.Distance(_player.transform.position, checkpoint.SpawnPosition), 0.1f, "Reprendre doit ramener au point de contrôle.");
            Assert.AreEqual(savedHealth, health.Current, 0.001f, "Les PV enregistrés doivent être restaurés.");
            Assert.IsFalse(health.IsDead);
            Assert.AreEqual(savedBolts, pouch.Count, "Les boulons enregistrés doivent être restaurés.");
            Assert.IsFalse(_hud.GetComponentInChildren<Harmont.UI.DeathScreen>(true).IsShown, "L'écran de mort doit disparaître.");
        }

        [UnityTest]
        public IEnumerator DamageZone_KillsInAboutFiveSeconds_ThenRetryWorks()
        {
#if UNITY_EDITOR
            var hudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath);
#else
            GameObject hudPrefab = null;
#endif
            Assert.IsNotNull(hudPrefab, $"{HudPrefabPath} introuvable (Tools/Harmont/Build HUD).");
            _gameState = new GameObject("TestGameState").AddComponent<Harmont.Core.GameStateController>();
            _gameState.gameObject.AddComponent<Harmont.Core.CheckpointSystem>();
            _hud = Object.Instantiate(hudPrefab);

            // Point de contrôle à 2 m, zone de 20 PV/s de 3,5 à 6,5 m (cap +Z), layer Ignore Raycast.
            _wall = new GameObject("TestCheckpoint") { layer = 2 };
            _wall.transform.position = new Vector3(0f, 0f, 2f);
            var box = _wall.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(3f, 2.5f, 1f);
            box.center = Vector3.up * 1.25f;
            var checkpoint = _wall.AddComponent<Harmont.Core.Checkpoint>();

            _poolGo = new GameObject("TestDamageZone") { layer = 2 };
            _poolGo.transform.position = new Vector3(0f, 0f, 5f);
            var zoneBox = _poolGo.AddComponent<BoxCollider>();
            zoneBox.isTrigger = true;
            zoneBox.size = new Vector3(3f, 2.5f, 3f);
            zoneBox.center = Vector3.up * 1.25f;
            var zone = _poolGo.AddComponent<Harmont.Core.DamageZone>();
            Assert.AreEqual(20f, zone.DamagePerSecond, 0.001f);
            yield return null;

            var health = _player.GetComponent<PlayerHealth>();

            // Avancer jusqu'aux premiers dégâts, puis s'arrêter dans la zone.
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.W));
            float timeout = 5f;
            while (health.Current >= health.Max && timeout > 0f)
            {
                timeout -= Time.deltaTime;
                yield return null;
            }
            float start = Time.time;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            Assert.IsTrue(checkpoint.IsReached, "Le point de contrôle doit précéder la zone.");
            Assert.Less(health.Current, health.Max, "La zone doit infliger des dégâts.");

            timeout = 8f;
            while (!health.IsDead && timeout > 0f)
            {
                timeout -= Time.deltaTime;
                yield return null;
            }
            float elapsed = Time.time - start;
            Assert.IsTrue(health.IsDead, "La zone doit tuer le joueur.");
            Assert.AreEqual(5f, elapsed, 0.5f, "100 PV à 20 PV/s : mort en 5 s environ.");
            Assert.AreEqual(Harmont.Core.GameState.Dead, _gameState.Current);

            Harmont.Core.EventBus.Publish(new Harmont.Core.RetryRequested());
            yield return null;
            yield return new WaitForSeconds(0.5f);

            Assert.AreEqual(Harmont.Core.GameState.Playing, _gameState.Current, "Reprendre doit repasser en Playing.");
            Assert.Less(Vector3.Distance(_player.transform.position, checkpoint.SpawnPosition), 0.1f, "Reprendre doit ramener au point de contrôle.");
            Assert.AreEqual(health.Max, health.Current, 0.001f, "Hors de la zone, les PV restaurés ne doivent plus baisser.");
        }

        [UnityTest]
        public IEnumerator BoltPickup_ThrowPickUpThrowAgain()
        {
            var thrower = _player.GetComponent<BoltThrower>();
            var pouch = _player.GetComponent<BoltPouch>();
            var interactor = _player.GetComponent<PlayerInteractor>();
            CreateBoltPool();
#if UNITY_EDITOR
            int interactorMask = new SerializedObject(interactor).FindProperty("mask").intValue;
            Assert.AreNotEqual(0, interactorMask & (1 << LayerMask.NameToLayer(_boltConfig.layerName)),
                "PlayerInteractor doit détecter la layer des boulons.");
#endif
            int startCount = pouch.Count;

            BoltProjectile bolt = null;
            thrower.Thrown += (b, _) => bolt = b;
            yield return ThrowAndMeasure(thrower, 0.05f, (_, _) => { });
            Assert.IsNotNull(bolt);
            Assert.IsFalse(bolt.CanInteract(_player), "Un boulon en vol ne se ramasse pas.");

            float elapsed = 0f;
            while (!bolt.IsAtRest && elapsed < 12f)
            {
                yield return null;
                elapsed += Time.deltaTime;
            }
            Assert.IsTrue(bolt.IsAtRest, $"Le boulon ne s'immobilise pas ({bolt.Body.linearVelocity.magnitude:0.00} m/s, y {bolt.transform.position.y:0.00}).");

            // Sacoche pleine : refus.
            int added = pouch.Add(pouch.Max);
            Assert.IsFalse(bolt.CanInteract(_player), "Sacoche pleine : ramassage refusé.");
            bolt.Interact(_player);
            Assert.IsTrue(bolt.gameObject.activeSelf, "Sacoche pleine : le boulon reste au sol.");
            for (int i = 0; i < added; i++) pouch.TryConsume();

            Assert.AreEqual(startCount - 1, pouch.Count);
            Assert.IsTrue(bolt.CanInteract(_player), "Boulon immobile ramassable.");
            Assert.AreEqual("Ramasser le boulon", bolt.Prompt);
            bolt.Interact(_player);
            Assert.AreEqual(startCount, pouch.Count, "Ramasser ajoute un boulon.");
            Assert.IsFalse(bolt.gameObject.activeSelf, "Le boulon ramassé retourne au pool.");

            bolt = null;
            yield return ThrowAndMeasure(thrower, 0.05f, (_, _) => { });
            Assert.IsNotNull(bolt, "On peut relancer après ramassage.");
            Assert.AreEqual(startCount - 1, pouch.Count);
        }

        [UnityTest]
        public IEnumerator BoltAutoPickup_WalkingOverRestingBoltPicksItUp()
        {
            var thrower = _player.GetComponent<BoltThrower>();
            var pouch = _player.GetComponent<BoltPouch>();
            Assert.IsNotNull(_player.GetComponent<BoltAutoPickup>(), "BoltAutoPickup absent du prefab joueur.");
            CreateBoltPool();
            int startCount = pouch.Count;

            BoltProjectile bolt = null;
            thrower.Thrown += (b, _) => bolt = b;
            yield return ThrowAndMeasure(thrower, 0.05f, (_, _) => { });
            Assert.IsNotNull(bolt);

            float elapsed = 0f;
            while (!bolt.IsAtRest && elapsed < 12f)
            {
                yield return null;
                elapsed += Time.deltaTime;
            }
            Assert.IsTrue(bolt.IsAtRest, "Le boulon ne s'immobilise pas.");
            Assert.IsTrue(bolt.gameObject.activeSelf, "Un boulon loin du joueur ne doit pas être ramassé.");
            Assert.AreEqual(startCount - 1, pouch.Count);

            // Le joueur se place sur le boulon.
            var controller = _player.GetComponent<CharacterController>();
            controller.enabled = false;
            Vector3 target = bolt.transform.position;
            _player.transform.position = new Vector3(target.x, _player.transform.position.y, target.z);
            controller.enabled = true;

            for (int i = 0; i < 5 && bolt.gameObject.activeSelf; i++)
                yield return new WaitForFixedUpdate();

            Assert.IsFalse(bolt.gameObject.activeSelf, "Marcher sur un boulon immobile doit le ramasser.");
            Assert.AreEqual(startCount, pouch.Count, "Le boulon ramassé revient dans la sacoche.");
        }

        static void AssertCountShown(UnityEngine.UI.Text label, int count)
        {
            Assert.IsNotNull(label, "Texte du compteur absent.");
            Assert.IsTrue(label.enabled, "Le compteur doit être affiché.");
            StringAssert.EndsWith(count.ToString(), label.text.TrimEnd(),
                $"Compteur « {label.text} », {count} attendu.");
        }

        IEnumerator ThrowAndMeasure(BoltThrower thrower, float holdSeconds, System.Action<float, float> result)
        {
            BoltProjectile bolt = null;
            float speed = 0f;
            void OnThrown(BoltProjectile b, float s) { bolt = b; speed = s; }
            thrower.Thrown += OnThrown;

            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.G));
            yield return new WaitForSeconds(holdSeconds);
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return WaitForThrow(() => bolt != null);
            thrower.Thrown -= OnThrown;
            Assert.IsNotNull(bolt, "Relâcher ThrowBolt doit lancer un boulon.");

            Vector3 start = bolt.transform.position;
            // Distance au premier contact avec le sol (descente sous la hauteur du boulon).
            float elapsed = 0f;
            while (bolt.transform.position.y > 0.05f && elapsed < 3f)
            {
                yield return null;
                elapsed += Time.deltaTime;
            }
            Vector3 delta = bolt.transform.position - start;
            delta.y = 0f;
            result(speed, delta.magnitude);
        }

        /// <summary>Le boulon part au geste (Animation Event), quelques dixièmes de seconde après le relâchement.</summary>
        static IEnumerator WaitForThrow(System.Func<bool> thrown)
        {
            float elapsed = 0f;
            while (!thrown() && elapsed < 1.5f)
            {
                yield return null;
                elapsed += Time.deltaTime;
            }
        }

        void CreateBoltPool()
        {
#if UNITY_EDITOR
            _boltConfig = AssetDatabase.LoadAssetAtPath<BoltConfig>(BoltConfigPath);
#endif
            Assert.IsNotNull(_boltConfig, $"{BoltConfigPath} introuvable (Tools/Harmont/Build Test Room).");
            _poolGo = new GameObject("TestBoltPool");
            _poolGo.SetActive(false);
            var pool = _poolGo.AddComponent<BoltPool>();
#if UNITY_EDITOR
            var so = new SerializedObject(pool);
            so.FindProperty("config").objectReferenceValue = _boltConfig;
            so.ApplyModifiedPropertiesWithoutUndo();
#endif
            _poolGo.SetActive(true);
        }

        [UnityTest]
        public IEnumerator Overload_SlowsDown_BlocksRunAtMax_AndClearsWhenDropped()
        {
#if UNITY_EDITOR
            var motor = _player.GetComponent<PlayerMotor>();
            var invConfig = ScriptableObject.CreateInstance<InventoryConfig>();
            invConfig.slotCount = 4;
            invConfig.slotsPerRow = 4;
            invConfig.maxWeightKg = 10f;
            var item = ScriptableObject.CreateInstance<ItemData>();
            var so = new SerializedObject(item);
            so.FindProperty("id").stringValue = "test_weight";
            so.FindProperty("weightKg").floatValue = 1f;
            so.FindProperty("maxStack").intValue = 10;
            so.ApplyModifiedPropertiesWithoutUndo();

            var inventory = _player.GetComponent<InventoryManager>();
            if (inventory == null) inventory = _player.AddComponent<InventoryManager>();
            inventory.Initialize(invConfig);
            motor.SetInventory(inventory);
            Transform icon = _player.transform.Find("StaminaHUD/OverloadIcon");
            Assert.IsNotNull(icon, "Icône de surcharge absente (Tools/Harmont/Build Player).");

            try
            {
                Assert.IsTrue(inventory.TryAdd(item, 8));
                Assert.IsFalse(motor.IsOverloaded, "80 % pile ne doit pas surcharger.");
                Assert.IsTrue(inventory.TryAdd(item, 1));
                Assert.IsTrue(motor.IsOverloaded);
                Assert.IsTrue(icon.gameObject.activeSelf, "L'icône doit être visible en surcharge.");
                yield return MeasureSpeed(run: false, aim: false, _config.walkSpeed * _config.overloadSpeedMultiplier);

                Assert.IsTrue(inventory.TryAdd(item, 1));
                Assert.IsTrue(motor.IsAtMaxWeight);
                Press(run: true, aim: false);
                yield return new WaitForSeconds(0.2f);
                Assert.IsFalse(motor.IsRunning, "La course doit être bloquée au poids maximal.");

                Assert.IsTrue(inventory.Remove(item, 3));
                Assert.IsFalse(motor.IsOverloaded);
                Assert.IsFalse(icon.gameObject.activeSelf, "L'icône doit disparaître après avoir jeté.");
                yield return MeasureSpeed(run: true, aim: false, _config.runSpeed);
            }
            finally
            {
                Object.Destroy(item);
                Object.Destroy(invConfig);
            }
#else
            yield break;
#endif
        }

        IEnumerator MeasureSpeed(bool run, bool aim, float target)
        {
            Press(run, aim);
            yield return new WaitForSeconds(SettleTime); // accélération terminée

            Vector3 start = _player.transform.position;
            float elapsed = 0f;
            while (elapsed < MeasureTime)
            {
                yield return null;
                elapsed += Time.deltaTime;
            }
            Vector3 delta = _player.transform.position - start;
            delta.y = 0f;
            float speed = delta.magnitude / elapsed;

            Assert.AreEqual(target, speed, target * SpeedTolerance,
                $"Vitesse mesurée {speed:0.000} m/s, attendue {target:0.000} m/s ±5 %.");
        }

        void Press(bool run, bool aim)
        {
            var keys = run ? new KeyboardState(Key.W, Key.LeftShift) : new KeyboardState(Key.W);
            InputSystem.QueueStateEvent(_keyboard, keys);
            var mouseState = new MouseState();
            if (aim) mouseState = mouseState.WithButton(MouseButton.Right);
            InputSystem.QueueStateEvent(_mouse, mouseState);
        }

        void Release()
        {
            if (_keyboard != null) InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            if (_mouse != null) InputSystem.QueueStateEvent(_mouse, new MouseState());
        }

        static GameObject CreateBox(string name, Vector3 position, Vector3 size)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.position = position;
            box.transform.localScale = size;
            int layer = LayerMask.NameToLayer(EnvironmentLayer);
            if (layer >= 0) box.layer = layer;
            return box;
        }
    }
}

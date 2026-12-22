using System;
using System.Collections;
using System.Collections.Generic;
using Harmont.AI;
using Harmont.Combat;
using Harmont.Core;
using Harmont.Morale;
using Harmont.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Tests PlayMode dans l'arène Test_Stalkers (générée par Build Stalker Test) : rondes complètes sans voir le joueur
    /// caché au départ ; couvertures posées sur la NavMesh et cachant du côté opposé, prises en combat ; joueur détecté :
    /// combat, et l'autre Stalker alerté ; mort d'un Stalker sous les balles du joueur ; mort du joueur sous les leurs.
    /// </summary>
    public sealed class StalkerArenaPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/Test_Stalkers.unity";
        /// <summary>8 m devant le premier Stalker à son départ, hors de vue du second.</summary>
        static readonly Vector3 AheadOfFirst = new(-11f, 0f, 14f);

        Scene _scene;
        HostileStalkerAI[] _stalkers;
        GameObject _player;
        PlayerHealth _playerHealth;
        Mouse _mouse;
        Action<NPCDied> _onNpcDied;
        Action<PlayerDied> _onPlayerDied;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath,
                new LoadSceneParameters(LoadSceneMode.Additive));
            Assert.IsNotNull(load, $"{ScenePath} introuvable (Tools/Harmont/Build Stalker Test).");
            while (!load.isDone) yield return null;
            _scene = SceneManager.GetSceneByPath(ScenePath);
            SceneManager.SetActiveScene(_scene);
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
#endif
            _mouse = InputSystem.AddDevice<Mouse>();
            _stalkers = Array.FindAll(Object.FindObjectsByType<HostileStalkerAI>(), s => s.enabled); // sans le Désespéré, encore neutre
            Array.Sort(_stalkers, (a, b) => string.CompareOrdinal(a.name, b.name));
            Assert.AreEqual(2, _stalkers.Length, "deux Stalkers attendus");
            foreach (HostileStalkerAI stalker in _stalkers)
                stalker.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _playerHealth = Object.FindAnyObjectByType<PlayerHealth>();
            Assert.IsNotNull(_playerHealth, "Player absent de l'arène.");
            _player = _playerHealth.gameObject;
            yield return new WaitForSeconds(0.2f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            if (_onNpcDied != null) EventBus.Unsubscribe(_onNpcDied);
            if (_onPlayerDied != null) EventBus.Unsubscribe(_onPlayerDied);
            _onNpcDied = null;
            _onPlayerDied = null;
            if (_mouse != null)
            {
                InputSystem.QueueStateEvent(_mouse, new MouseState());
                yield return null;
                InputSystem.RemoveDevice(_mouse);
            }
            // Le MoralManager est persistant (DontDestroyOnLoad) : il ne part pas avec la scène.
            if (MoralManager.Instance != null) Object.Destroy(MoralManager.Instance.gameObject);
            if (_scene.IsValid() && _scene.isLoaded)
            {
                AsyncOperation unload = SceneManager.UnloadSceneAsync(_scene);
                while (unload != null && !unload.isDone) yield return null;
            }
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Patrols_CompleteLoop_WithoutNoticingHiddenPlayer()
        {
            const int Points = 4;
            var visited = new[] { new HashSet<int>(), new HashSet<int>() };
            Time.timeScale = 4f;
            float limit = Time.time + 70f; // un tour : environ 48 m et 4 pauses de 2 s, soit 40 s
            while ((visited[0].Count < Points || visited[1].Count < Points) && Time.time < limit)
            {
                yield return null;
                for (int i = 0; i < _stalkers.Length; i++)
                {
                    Assert.AreEqual(HostileStalkerState.Patrol, _stalkers[i].State, $"{_stalkers[i].name} quitte sa ronde");
                    Assert.AreEqual(0f, Perception(i).Awareness, $"{_stalkers[i].name} voit le joueur caché");
                    Transform route = GameObject.Find($"Patrol_{i + 1}").transform;
                    Assert.AreEqual(Points, route.childCount);
                    for (int p = 0; p < Points; p++)
                        if (Vector3.Distance(_stalkers[i].transform.position, route.GetChild(p).position) < 0.4f)
                            visited[i].Add(p);
                }
            }
            Assert.AreEqual(Points, visited[0].Count, "ronde ouest incomplète");
            Assert.AreEqual(Points, visited[1].Count, "ronde est incomplète");
        }

        [UnityTest]
        public IEnumerator Covers_AreOnNavMesh_AndHideFromOtherSide()
        {
            Assert.GreaterOrEqual(CoverPoint.All.Count, 8, "pas assez de couvertures");
            LayerMask occluders = Perception(0).Occluders;
            foreach (CoverPoint cover in CoverPoint.All)
            {
                Vector3 position = cover.transform.position;
                Assert.IsTrue(NavMesh.SamplePosition(position, out NavMeshHit hit, 0.3f, NavMesh.AllAreas),
                    $"{cover.name} hors NavMesh");
                Assert.Less(Vector2.Distance(new Vector2(position.x, position.z), new Vector2(hit.position.x, hit.position.z)),
                    0.1f, $"{cover.name} trop près du muret");
                string wallName = cover.name.Replace("CoverPoint", "Cover").TrimEnd('A', 'B');
                Vector3 away = GameObject.Find($"Environment/{wallName}").transform.position - position;
                away.y = 0f;
                Assert.IsTrue(cover.Hides(position + away.normalized * 8f + Vector3.up * 1.65f, occluders),
                    $"{cover.name} ne cache pas");
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator Detection_SeenPlayer_StartsCombat_AndAlertsOther()
        {
            HostileStalkerAI first = _stalkers[0], second = _stalkers[1];
            int shouts = 0;
            first.Shouted += () => shouts++;
            KeepPlayerAlive();
            Teleport(AheadOfFirst);

            float limit = Time.time + 8f;
            while (!Perception(0).HasDetectedPlayer && Time.time < limit)
            {
                Assert.AreEqual(HostileStalkerState.Patrol, first.State, "réagit avant la détection");
                yield return null;
            }
            Assert.IsTrue(Perception(0).HasDetectedPlayer, "joueur jamais détecté");
            yield return null;
            Assert.AreEqual(HostileStalkerState.Combat, first.State);
            Assert.AreEqual(1, shouts, "pas de cri");
            Assert.IsFalse(Perception(1).HasDetectedPlayer, "le second ne doit pas voir le joueur lui-même");
            Assert.AreEqual(HostileStalkerState.Alert, second.State, "escouade non alertée");
            Assert.Less(Vector3.Distance(second.AlertPosition, _player.transform.position), 1f, "alerté au mauvais endroit");
        }

        [UnityTest]
        public IEnumerator Combat_UsesArenaCover_ThenFires()
        {
            HostileStalkerAI stalker = _stalkers[0];
            _stalkers[1].gameObject.SetActive(false);
            KeepPlayerAlive();
            Teleport(new Vector3(-6f, 0f, -5f));
            Assert.IsTrue(stalker.GetComponent<NavMeshAgent>().Warp(new Vector3(-5.5f, 0f, 6f)));
            stalker.transform.rotation = Quaternion.LookRotation(Vector3.back);
            stalker.SetPatrol(); // reste face au joueur

            float limit = Time.time + 20f;
            while (!stalker.IsInCover && Time.time < limit) yield return null;
            Assert.IsTrue(stalker.IsInCover, "ne prend aucune couverture de l'arène");
            int shots = 0;
            stalker.Fired += () => shots++;
            limit = Time.time + 12f;
            while (shots == 0 && Time.time < limit) yield return null;
            Assert.Greater(shots, 0, "ne sort pas tirer");
        }

        [UnityTest]
        public IEnumerator Death_StalkerShotByPlayer_StopsForGood()
        {
            HostileStalkerAI victim = _stalkers[0];
            var health = victim.GetComponent<NPCHealth>();
            var deaths = new List<NPCDied>();
            _onNpcDied = deaths.Add;
            EventBus.Subscribe(_onNpcDied);
            KeepPlayerAlive();
            Teleport(AheadOfFirst);

            var weapon = _player.GetComponent<WeaponController>();
            WeaponData rifle = weapon.Slots[1];
            if (weapon.Weapon != rifle) Assert.IsTrue(weapon.ToggleSlot(1));
            Assert.GreaterOrEqual(weapon.ReserveAmmo, rifle.MagazineSize, "joueur sans munitions");
            Assert.IsTrue(weapon.TryReload());
            float limit = Time.time + rifle.ReloadTime + 1f;
            while (weapon.IsReloading && Time.time < limit) yield return null;
            Assert.AreEqual(rifle.MagazineSize, weapon.AmmoInMagazine);
            InputSystem.QueueStateEvent(_mouse, new MouseState().WithButton(MouseButton.Right));
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(weapon.IsAiming, "visée simulée non prise en compte");

            // Caméra tenue sur le buste : vraies balles, sans dépendre du suivi de la souris ni du recul.
            _player.GetComponent<PlayerCameraController>().enabled = false;
            Camera view = weapon.ViewCamera;
            if (view.GetComponent("CinemachineBrain") is Behaviour brain) brain.enabled = false;
            int shotsAfterDeath = 0;
            limit = Time.time + 10f;
            while (!health.IsDead && Time.time < limit)
            {
                view.transform.position = _player.transform.position + Vector3.up * 1.6f;
                view.transform.LookAt(victim.transform.position + Vector3.up * 1.1f);
                weapon.TryFire();
                yield return null;
            }
            Assert.IsTrue(health.IsDead, "survit aux balles du joueur");
            victim.Fired += () => shotsAfterDeath++;
            Assert.AreEqual(1, deaths.Count, "mort publiée une seule fois");
            Assert.AreEqual(Faction.Hostile, deaths[0].faction);
            Assert.AreSame(_player, deaths[0].killer);

            yield return new WaitForSeconds(1f); // il freine
            Vector3 stopped = victim.transform.position;
            yield return new WaitForSeconds(2f);
            Assert.IsFalse(victim.enabled, "IA encore active");
            Assert.Less(Vector3.Distance(stopped, victim.transform.position), 0.05f, "bouge encore");
            Assert.AreEqual(0, shotsAfterDeath, "tire encore");
            Assert.AreEqual(1, deaths.Count);
            Assert.AreNotEqual(HostileStalkerState.Patrol, _stalkers[1].State, "l'autre ignore la fusillade");
        }

        [UnityTest]
        public IEnumerator Death_PlayerInTheOpen_IsKilled()
        {
            int deaths = 0;
            _onPlayerDied = _ => deaths++;
            EventBus.Subscribe(_onPlayerDied);
            _playerHealth.TakeDamage(new DamageInfo(_playerHealth.Max - 1f, DamageType.Physical));
            Assert.IsFalse(_playerHealth.IsDead);
            Teleport(AheadOfFirst);

            float limit = Time.time + 40f;
            while (!_playerHealth.IsDead && Time.time < limit) yield return null;
            Assert.IsTrue(_playerHealth.IsDead, "les Stalkers ne touchent jamais un joueur immobile");
            yield return null;
            Assert.AreEqual(1, deaths, "PlayerDied attendu une fois");
        }

        NPCPerception Perception(int index) => _stalkers[index].GetComponent<NPCPerception>();

        void KeepPlayerAlive() => _playerHealth.Changed += value =>
        {
            if (value < _playerHealth.Max) _playerHealth.Restore(_playerHealth.Max);
        };

        void Teleport(Vector3 position)
        {
            var controller = _player.GetComponent<CharacterController>();
            controller.enabled = false;
            _player.transform.position = position;
            controller.enabled = true;
            Physics.SyncTransforms();
        }
    }
}

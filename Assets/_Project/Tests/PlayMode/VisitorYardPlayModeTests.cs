using System.Collections;
using Harmont.Core;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Visitors;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Tests PlayMode dans la cour Test_Visitor (générée par Build Visitor Test) : le Visiteur y est actif ;
    /// à morale moyenne, un bruit le fait apparaître dans le champ et fixer le joueur ; un changement de
    /// morale en cours de partie (curseur F1) bascule aussitôt son comportement ; état selon chaque tranche de morale,
    /// porte ouverte refermée au calme (laissée en poursuite), poursuite, barrage, contact, répulsion par l'Éclat, balles.
    /// </summary>
    public sealed class VisitorYardPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/Test_Visitor.unity";

        Scene _scene;
        MoralManager _moral;
        VisitorAI _visitor;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath,
                new LoadSceneParameters(LoadSceneMode.Additive));
            Assert.IsNotNull(load, $"{ScenePath} introuvable (Tools/Harmont/Build Visitor Test).");
            while (!load.isDone) yield return null;
            _scene = SceneManager.GetSceneByPath(ScenePath);
            SceneManager.SetActiveScene(_scene);
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
#endif
            yield return new WaitForSeconds(0.3f); // le joueur se pose, le Visiteur choisit son guet
            _moral = MoralManager.Instance;
            Assert.IsNotNull(_moral, "MoralManager absent de la cour.");
            _visitor = Object.FindAnyObjectByType<VisitorAI>();
            Assert.IsNotNull(_visitor, "Le Visiteur doit être actif et présent dans la cour.");
            Assert.IsTrue(_visitor.enabled, "VisitorAI doit être activé dans la cour.");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            // Le MoralManager est persistant (DontDestroyOnLoad) : il ne part pas avec la scène.
            if (_moral != null) Object.Destroy(_moral.gameObject);
            if (_scene.IsValid() && _scene.isLoaded)
            {
                AsyncOperation unload = SceneManager.UnloadSceneAsync(_scene);
                while (unload != null && !unload.isDone) yield return null;
            }
            Time.timeScale = 1f;
            UnityEngine.InputSystem.InputSystem.actions.FindActionMap("UI").Disable();
            UnityEngine.InputSystem.InputSystem.actions.FindActionMap("Player").Enable();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Noise_AtMorale50_VisitorAppearsInViewAndStaresAtPlayer()
        {
            SetMoral(50f);
            yield return null;
            Assert.AreEqual(VisitorState.Observing, _visitor.State, "Morale 50 : guet.");
            Assert.IsFalse(_visitor.IsStaring, "Caché avant le bruit.");

            Transform eye = Camera.main.transform;
            EventBus.Publish(new NoiseEmitted(eye.position, 10f));
            yield return null;
            Assert.IsTrue(_visitor.IsStaring, "Le bruit doit le faire apparaître.");

            Vector3 toVisitor = Flat(_visitor.transform.position - eye.position);
            Assert.LessOrEqual(Vector3.Angle(Flat(eye.forward), toVisitor),
                _visitor.Config.observeAppearViewAngle + 1f, "Il apparaît dans le champ.");
            Assert.Greater(Vector3.Dot(_visitor.transform.forward, -toVisitor.normalized), 0.99f,
                "Il fait face au joueur.");
            Assert.IsTrue(_visitor.GetComponent<ParticleSystem>().isEmitting, "Le nuage se forme.");
        }

        /// <summary>
        /// Coup de feu (GunshotFired puis NoiseEmitted, comme une arme) : le Visiteur se forme au loin hors du champ,
        /// marche sans jamais approcher jusque dans le champ, s'y arrête et fixe la scène.
        /// </summary>
        [UnityTest]
        public IEnumerator Gunshot_AtMorale50_VisitorFormsOutOfViewThenWatchesFromAfar()
        {
            SetMoral(50f);
            yield return null;
            Assert.AreEqual(VisitorState.Observing, _visitor.State, "Morale 50 : guet.");
            var director = Object.FindAnyObjectByType<VisitorDirector>();
            Assert.IsNotNull(director, "VisitorDirector absent de la cour.");

            Camera cam = Camera.main;
            Vector3 shot = cam.transform.position + cam.transform.forward * 0.5f;
            EventBus.Publish(new GunshotFired(shot));
            EventBus.Publish(new NoiseEmitted(shot, 60f));
            Assert.IsTrue(_visitor.IsApproachingScene, "Le tir le met en route.");
            Assert.IsFalse(director.IsSeen(cam, _visitor.transform.position), "Hors champ d'abord.");
            Assert.IsTrue(_visitor.GetComponent<ParticleSystem>().isEmitting, "Le nuage se forme.");

            Vector3 start = _visitor.transform.position;
            float minDistance = float.MaxValue;
            float elapsed = 0f;
            Time.timeScale = 4f;
            while (elapsed < 90f && _visitor.IsApproachingScene)
            {
                minDistance = Mathf.Min(minDistance, Flat(_visitor.transform.position - cam.transform.position).magnitude);
                elapsed += Time.deltaTime;
                yield return null;
            }
            Assert.IsTrue(_visitor.IsStaring, $"Arrivé, il observe (après {elapsed:F1} s).");
            yield return new WaitForSeconds(2f); // le temps de se tourner
            Time.timeScale = 1f;

            Assert.Greater(Flat(_visitor.transform.position - start).magnitude, 2f, "Il s'est déplacé.");
            Assert.Greater(minDistance, _visitor.Config.passiveMinViewerDistance - 1f, "Il reste au loin.");
            Assert.IsTrue(director.IsSeen(cam, _visitor.transform.position), "Il finit visible dans le champ.");
            Assert.Greater(Vector3.Dot(_visitor.transform.forward,
                Flat(shot - _visitor.transform.position).normalized), 0.98f, "Il fixe la scène.");
        }

        /// <summary>De deux Visiteurs en guet, seul le plus proche du tir se met en route ; hors de portée, aucun.</summary>
        [UnityTest]
        public IEnumerator Gunshot_OnlyNearestVisitorInRangeReacts()
        {
            SetMoral(50f);
            yield return null;
            VisitorAI other = Object.Instantiate(_visitor.gameObject).GetComponent<VisitorAI>();
            yield return null;
            Assert.AreEqual(VisitorState.Observing, other.State);
            Assert.IsTrue(_visitor.CanInvestigate && other.CanInvestigate, "Deux Visiteurs en guet.");

            EventBus.Publish(new GunshotFired(new Vector3(500f, 0f, 0f)));
            Assert.IsFalse(_visitor.IsApproachingScene || other.IsApproachingScene, "Trop loin : aucun ne réagit.");

            Vector3 shot = Camera.main.transform.position;
            bool firstNearest = Flat(_visitor.transform.position - shot).magnitude
                                < Flat(other.transform.position - shot).magnitude;
            EventBus.Publish(new GunshotFired(shot));
            Assert.AreEqual(firstNearest, _visitor.IsApproachingScene);
            Assert.AreEqual(!firstNearest, other.IsApproachingScene);
        }

        [UnityTest]
        public IEnumerator MoraleChange_WhileLurking_SwitchesBehaviourAtOnce()
        {
            SetMoral(60f);
            yield return null;
            Assert.AreEqual(VisitorState.Observing, _visitor.State);

            SetMoral(80f); // haute : traversée passive
            yield return null;
            Assert.AreEqual(VisitorState.Passive, _visitor.State, "Morale haute : passif aussitôt.");
            Assert.IsTrue(_visitor.GetComponent<ParticleSystem>().isEmitting, "Le nuage de la traversée se forme.");
        }

        [UnityTest]
        public IEnumerator MoraleLow_WhileLurking_SwitchesToChase()
        {
            SetMoral(50f);
            yield return null;
            Assert.AreEqual(VisitorState.Observing, _visitor.State);

            SetMoral(20f);
            yield return null;
            Assert.AreEqual(VisitorState.Aggressive, _visitor.State, "Morale basse : poursuite aussitôt.");
            Assert.IsTrue(_visitor.GetComponent<ParticleSystem>().isEmitting, "Le nuage se forme pour la poursuite.");
        }

        /// <summary>
        /// État selon la morale, sur toute la plage : chaque score passe par le guet caché (bascule immédiate)
        /// et doit donner le comportement de sa tranche (haute : passif, moyenne : guet, basse : poursuite).
        /// </summary>
        [UnityTest]
        public IEnumerator StateFollowsMorale_AcrossAllBands()
        {
            (float score, MoralState moral, VisitorState visitor)[] cases =
            {
                (95f, MoralState.High, VisitorState.Passive),
                (70f, MoralState.High, VisitorState.Passive),
                (69f, MoralState.Medium, VisitorState.Observing),
                (35f, MoralState.Medium, VisitorState.Observing),
                (34f, MoralState.Low, VisitorState.Aggressive),
                (5f, MoralState.Low, VisitorState.Aggressive),
            };
            foreach (var c in cases)
            {
                SetMoral(50f);
                yield return null;
                Assert.AreEqual(VisitorState.Observing, _visitor.State, "Morale 50 : guet caché avant chaque cas.");
                Assert.IsFalse(_visitor.IsStaring);

                SetMoral(c.score);
                yield return null;
                Assert.AreEqual(c.moral, _moral.State, $"Morale {c.score} : tranche.");
                Assert.AreEqual(c.visitor, _visitor.State, $"Morale {c.score} : comportement.");
                Assert.AreEqual(c.visitor, VisitorAI.StateFor(c.moral));

                if (c.visitor == VisitorState.Aggressive)
                {
                    SetMoral(80f); // morale remontée en poursuite : il se dissipe
                    yield return null;
                    Assert.AreEqual(VisitorState.Dissipating, _visitor.State, "Poursuite + morale haute : dissipation.");
                    yield return RespawnVisitor();
                }
                else if (c.visitor == VisitorState.Passive)
                {
                    yield return RespawnVisitor(); // la traversée ne rebascule qu'à sa fin
                }
            }
        }

        /// <summary>
        /// Porte fermée : en guet ou en traversée, le Visiteur ferme la porte ouverte la plus proche (à moins de
        /// doorCloseRadius) puis attend sa recharge ; en poursuite, il la laisse ouverte.
        /// </summary>
        [UnityTest]
        public IEnumerator Door_OpenNearby_ClosedWhenCalm_LeftOpenWhenAggressive()
        {
            var doors = Object.FindObjectsByType<Door>();
            Door door = System.Array.Find(doors, d => d.name == "Door_North");
            Door other = System.Array.Find(doors, d => d.name == "Door_West");
            Assert.IsNotNull(door, "Door_North absente de la cour.");
            Assert.IsNotNull(other, "Door_West absente de la cour.");
            var trigger = _visitor.GetComponent<VisitorWorldTrigger>();
            Assert.IsNotNull(trigger, "VisitorWorldTrigger absent du Visiteur.");
            var agent = _visitor.GetComponent<NavMeshAgent>();
            Vector3 nearDoor = door.transform.position + new Vector3(0.5f, 0f, -3f);

            foreach (float score in new[] { 50f, 80f })
            {
                if (score > 50f) yield return RespawnVisitor();
                trigger = _visitor.GetComponent<VisitorWorldTrigger>();
                agent = _visitor.GetComponent<NavMeshAgent>();
                SetMoral(score);
                yield return null;
                VisitorState expected = score > 50f ? VisitorState.Passive : VisitorState.Observing;
                Assert.AreEqual(expected, _visitor.State);

                door.Open();
                yield return null;
                Assert.IsTrue(door.IsOpen);
                // En guet, l'agent est coupé : le Visiteur se pose directement.
                // En traversée, Warp efface le chemin : on lui rend sa destination pour qu'il ne se dissipe pas.
                if (agent.enabled)
                {
                    Assert.IsTrue(agent.Warp(Sample(nearDoor)));
                    Assert.IsTrue(agent.SetDestination(_visitor.CrossingEnd));
                }
                else _visitor.transform.position = Sample(nearDoor);
                float elapsed = 0f;
                while (elapsed < 1f && door.IsOpen) { elapsed += Time.deltaTime; yield return null; }
                Assert.IsFalse(door.IsOpen, $"{expected} : il ferme la porte ouverte toute proche.");
                Assert.AreEqual(expected, _visitor.State, "Toujours au calme quand il ferme.");
                Assert.AreSame(door, trigger.LastClosedDoor);
                Assert.IsTrue(trigger.OnCooldown, "Recharge après une porte fermée.");

                door.Open(); // pendant la recharge, elle reste ouverte
                yield return new WaitForSeconds(_visitor.Config.worldScanInterval * 3f);
                Assert.IsTrue(door.IsOpen, $"{expected} : pas de seconde porte pendant la recharge.");
                door.Close();
            }

            // Poursuite : la porte reste ouverte.
            yield return RespawnVisitor();
            var target = new GameObject("ChaseTarget").transform;
            target.position = new Vector3(0f, 0f, -18f);
            SceneManager.MoveGameObjectToScene(target.gameObject, _scene);
            other.Open();
            yield return StartChase(target, other.transform.position + new Vector3(3f, 0f, 0.5f));
            yield return new WaitForSeconds(_visitor.Config.worldScanInterval * 3f);
            Assert.AreEqual(VisitorState.Aggressive, _visitor.State);
            Assert.IsTrue(other.IsOpen, "En poursuite, il ne ferme pas les portes.");
        }

        [UnityTest]
        public IEnumerator Chase_Walking_VisitorCatchesUp()
        {
            yield return RunChaseCourse(walk: true);
        }

        [UnityTest]
        public IEnumerator Chase_Running_BreakingSight_ShakesVisitorOff()
        {
            yield return RunChaseCourse(walk: false);
        }

        /// <summary>
        /// La cible fuit le long du mur nord (36 m vers l'est) puis tourne vers le sud derrière un écran qui
        /// coupe la vue ; le Visiteur part 4 m derrière elle. Marcher : il la rattrape avant le virage.
        /// Courir : elle disparaît derrière l'écran assez loin devant lui pour le semer.
        /// </summary>
        IEnumerator RunChaseCourse(bool walk)
        {
            var target = new GameObject("ChaseTarget").transform;
            Vector3 corner = new Vector3(18f, 0f, 18f);
            target.position = new Vector3(-18f, 0f, 18f);
            var screen = GameObject.CreatePrimitive(PrimitiveType.Cube);
            screen.name = "SightScreen";
            screen.transform.position = new Vector3(-4.5f, 1.5f, 16f); // de x = -24 à x = 15
            screen.transform.localScale = new Vector3(39f, 3f, 0.5f);
            SceneManager.MoveGameObjectToScene(target.gameObject, _scene);
            SceneManager.MoveGameObjectToScene(screen, _scene);
            Physics.SyncTransforms();

            _visitor.ChaseTarget = target;
            SetMoral(50f);
            yield return null;
            SetMoral(20f);
            yield return null;
            Assert.AreEqual(VisitorState.Aggressive, _visitor.State, "Morale basse : poursuite.");
            Assert.IsTrue(_visitor.GetComponent<UnityEngine.AI.NavMeshAgent>().Warp(new Vector3(-22f, 0f, 18f)));

            float speed = walk ? 1.6f : 3.6f; // PlayerMotorConfig : marche et course
            Time.timeScale = 4f;
            bool caught = false;
            float elapsed = 0f;
            while (elapsed < 40f && _visitor != null && _visitor.State == VisitorState.Aggressive)
            {
                float step = speed * Time.deltaTime;
                Vector3 p = target.position;
                if (p.x < corner.x) p.x = Mathf.Min(corner.x, p.x + step);
                else p.z = Mathf.Max(-18f, p.z - step);
                target.position = p;
                elapsed += Time.deltaTime;
                if (_visitor.IsInReach) { caught = true; break; }
                yield return null;
            }
            Time.timeScale = 1f;

            if (walk)
            {
                Assert.IsTrue(caught, $"À la marche, il doit la rattraper (après {elapsed:F1} s).");
                Assert.Less(target.position.x, corner.x, "Rattrapée avant le virage.");
            }
            else
            {
                Assert.IsFalse(caught, "En courant, il ne doit pas la rattraper.");
                Assert.IsTrue(_visitor == null || _visitor.WasShaken, $"En courant, elle doit le semer (après {elapsed:F1} s).");
                Assert.IsTrue(_visitor == null || _visitor.State != VisitorState.Aggressive, "Semé : il se dissipe.");
            }
        }

        /// <summary>
        /// Une sortie de scène au nord de la cour, la cible au sud : le Visiteur va se placer sur son chemin
        /// vers la sortie ; arrivé, il coupe la route directe, et un contournement hors de sa zone reste ouvert.
        /// </summary>
        [UnityTest]
        public IEnumerator Block_CutsRouteToNearestExit_LeavesBypass()
        {
            var target = new GameObject("ChaseTarget").transform;
            target.position = new Vector3(0f, 0f, -10f);
            var exitGo = new GameObject("TestExit");
            exitGo.transform.position = new Vector3(0f, 0f, 20f);
            exitGo.AddComponent<BoxCollider>().size = new Vector3(2f, 2f, 1f);
            exitGo.AddComponent<SceneExit>();
            SceneManager.MoveGameObjectToScene(target.gameObject, _scene);
            SceneManager.MoveGameObjectToScene(exitGo, _scene);
            Physics.SyncTransforms();

            _visitor.ChaseTarget = target;
            SetMoral(50f);
            yield return null;
            SetMoral(20f);
            yield return null;
            Assert.AreEqual(VisitorState.Aggressive, _visitor.State, "Morale basse : poursuite.");
            var agent = _visitor.GetComponent<NavMeshAgent>();
            Assert.IsTrue(agent.Warp(new Vector3(12f, 0f, -10f)));

            Assert.IsTrue(_visitor.TryBlockExit(), "Il doit trouver où barrer la route.");
            Assert.IsTrue(_visitor.IsBlocking);
            Assert.Less(Vector3.Distance(_visitor.BlockExitPoint, exitGo.transform.position), 1.5f, "Route de la sortie.");

            Time.timeScale = 4f;
            float elapsed = 0f;
            while (elapsed < 20f && _visitor.IsBlocking
                   && Flat(_visitor.transform.position - _visitor.BlockPoint).magnitude > 0.6f)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }
            Time.timeScale = 1f;
            Assert.IsTrue(_visitor.IsBlocking, $"Il tient le barrage (après {elapsed:F1} s).");

            VisitorConfig config = _visitor.Config;
            Vector3 visitor = _visitor.transform.position;
            Vector3 from = Sample(target.position);
            Vector3 exit = _visitor.BlockExitPoint;
            Assert.Less(Flat(visitor - _visitor.BlockPoint).magnitude, 0.7f, "Arrivé au point de barrage.");

            // Il coupe la route : le chemin direct vers la sortie passe dans sa zone.
            Assert.IsFalse(PathAvoids(from, exit, visitor, config.blockRadius), "Le chemin direct doit être coupé.");
            Assert.Less(Flat(visitor - from).magnitude, Flat(exit - from).magnitude, "Il est entre la cible et la sortie.");

            // Un contournement reste possible autour de lui.
            bool bypass = false;
            for (int i = 0; i < 16 && !bypass; i++)
            {
                Vector3 side = visitor + Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward
                    * (config.blockRadius + config.blockBypassWidth);
                if (!NavMesh.SamplePosition(side, out NavMeshHit hit, 0.5f, NavMesh.AllAreas)) continue;
                bypass = PathAvoids(from, hit.position, visitor, config.blockRadius)
                         && PathAvoids(hit.position, exit, visitor, config.blockRadius);
            }
            Assert.IsTrue(bypass, "Un contournement doit rester ouvert.");
        }

        /// <summary>
        /// Contact du vrai joueur : ralentissement de 40 % sur son PlayerMotor, PV perdus en Void, son assourdi ;
        /// une morale remontée (dissipation) rend la vitesse.
        /// </summary>
        [UnityTest]
        public IEnumerator Contact_Player_SlowedHurtAndMuffled()
        {
            var motor = Object.FindAnyObjectByType<Harmont.Player.PlayerMotor>();
            var health = Object.FindAnyObjectByType<Harmont.Player.PlayerHealth>();
            Assert.IsNotNull(motor);
            Assert.IsNotNull(health);
            float walk = motor.CurrentMaxSpeed;
            DamageType? lastType = null;
            System.Action<DamageTaken> onHit = e => lastType = e.type;
            EventBus.Subscribe(onHit);
            try
            {
                yield return StartChase(motor.transform, motor.transform.position + motor.transform.forward * 1f);
                float elapsed = 0f;
                while (elapsed < 2f && !_visitor.IsInContact) { elapsed += Time.deltaTime; yield return null; }
                Assert.IsTrue(_visitor.IsInContact, "Il doit toucher le joueur immobile.");
                float before = health.Current;
                yield return new WaitForSeconds(1f);

                Assert.IsTrue(motor.HasSpeedModifier(VisitorAI.ContactModifierId), "Ralentissement posé.");
                Assert.AreEqual(walk * 0.6f, motor.CurrentMaxSpeed, 0.01f, "Vitesse réduite de 40 %.");
                Assert.AreEqual(8f, before - health.Current, 1f, "Environ 8 PV par seconde.");
                Assert.AreEqual(DamageType.Void, lastType, "Dégâts de type Void.");
                Assert.AreEqual(1f, _visitor.MuffleLevel, 1e-3f, "Son pleinement assourdi.");
                var filter = Object.FindAnyObjectByType<AudioListener>().GetComponent<AudioLowPassFilter>();
                Assert.IsNotNull(filter);
                Assert.IsTrue(filter.enabled);
                Assert.Less(filter.cutoffFrequency, 1000f, "Passe-bas sur l'auditeur.");

                SetMoral(80f); // morale remontée : il se dissipe
                yield return null;
                Assert.IsFalse(_visitor.IsInContact);
                Assert.IsFalse(motor.HasSpeedModifier(VisitorAI.ContactModifierId), "Vitesse rendue.");
            }
            finally
            {
                EventBus.Unsubscribe(onHit);
            }
        }

        [UnityTest]
        public IEnumerator Contact_StayingStill_Kills()
        {
            var target = ContactTarget(new Vector3(0f, 0f, 0f), out var health);
            yield return StartChase(target, new Vector3(1f, 0f, 0f));
            Time.timeScale = 4f;
            float elapsed = 0f;
            while (elapsed < 20f && !health.IsDead) { elapsed += Time.deltaTime; yield return null; }
            Time.timeScale = 1f;
            Assert.IsTrue(health.IsDead, $"Rester au contact doit tuer (après {elapsed:F1} s, {health.Current:F0} PV).");
            Assert.Greater(elapsed, 100f / 8f - 1f, "Environ 8 PV/s : pas plus vite.");
        }

        [UnityTest]
        public IEnumerator Contact_RunningSlowed_BreaksFree()
        {
            var target = ContactTarget(new Vector3(-16f, 0f, -16f), out var health);
            yield return StartChase(target, new Vector3(-17f, 0f, -16f));
            float elapsed = 0f;
            while (elapsed < 2f && !_visitor.IsInContact) { elapsed += Time.deltaTime; yield return null; }
            Assert.IsTrue(_visitor.IsInContact, "Il doit d'abord la toucher.");

            float speed = 3.6f * 0.6f; // course du PlayerMotorConfig, ralentie de 40 %
            Vector3 dir = new Vector3(1f, 0f, 1f).normalized;
            Time.timeScale = 4f;
            elapsed = 0f;
            float contactTime = 0f;
            while (elapsed < 12f)
            {
                target.position += dir * speed * Time.deltaTime;
                if (_visitor.IsInContact) contactTime += Time.deltaTime;
                elapsed += Time.deltaTime;
                yield return null;
            }
            Time.timeScale = 1f;
            float hp = health.Current;
            Assert.IsFalse(_visitor.IsInContact, "En courant, elle doit se dégager.");
            Assert.Less(contactTime, 3f, $"Dégagée vite (contact {contactTime:F1} s).");
            Assert.Greater(hp, 70f, "Elle survit.");
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(hp, health.Current, 1e-3f, "Dégagée, elle ne perd plus de PV.");
        }

        [UnityTest]
        public IEnumerator Repel_EclatDischarge_EndsChase()
        {
            var motor = Object.FindAnyObjectByType<Harmont.Player.PlayerMotor>();
            var repulsor = Object.FindAnyObjectByType<Harmont.Items.ArtifactRepulsor>();
            var inventory = Object.FindAnyObjectByType<Harmont.Items.InventoryManager>();
            Assert.IsNotNull(motor);
            Assert.IsNotNull(repulsor, "ArtifactRepulsor absent du joueur.");
            Harmont.Items.ArtifactData eclat = null;
            foreach (var stack in inventory.Stacks)
                if (stack.Item is Harmont.Items.ArtifactData a && a.Repulse.IsRepulsor) eclat = a;
            Assert.IsNotNull(eclat, "L'Éclat doit être dans l'inventaire de départ.");

            yield return StartChase(motor.transform, motor.transform.position + motor.transform.forward * 2.5f);
            float elapsed = 0f;
            while (elapsed < 2f && !_visitor.IsInContact) { elapsed += Time.deltaTime; yield return null; }
            Assert.IsTrue(_visitor.IsInContact, "Il doit d'abord toucher le joueur.");
            float before = Vector3.Distance(motor.transform.position, _visitor.transform.position);

            Assert.IsTrue(repulsor.Discharge(eclat), "La décharge doit partir.");
            Assert.AreEqual(VisitorState.Repelled, _visitor.State, "Touché par l'Éclat : repoussé.");
            Assert.IsFalse(_visitor.IsInContact, "Contact rompu.");
            Assert.IsFalse(motor.HasSpeedModifier(VisitorAI.ContactModifierId), "Vitesse rendue.");

            yield return new WaitForSeconds(eclat.Repulse.duration * 0.5f);
            Assert.AreEqual(VisitorState.Repelled, _visitor.State, "Inactif pendant la répulsion.");
            Assert.Greater(Vector3.Distance(motor.transform.position, _visitor.transform.position), before + 1.5f,
                "Il a reculé loin du joueur.");
            Assert.IsFalse(_visitor.GetComponent<ParticleSystem>().isEmitting, "Dispersé : le nuage ne se reforme pas.");

            elapsed = 0f;
            while (elapsed < eclat.Repulse.duration + 2f && _visitor != null) { elapsed += Time.deltaTime; yield return null; }
            Assert.IsTrue(_visitor == null, "Morale basse : la poursuite est finie, il disparaît sans reprendre.");
        }

        /// <summary>
        /// Un vrai tir du pistolet en poursuite : dispersé et arrêté 0,3 s, balles suivantes au travers, puis il se
        /// reforme et reprend la poursuite.
        /// </summary>
        [UnityTest]
        public IEnumerator Bullet_DuringChase_OnlyDelays()
        {
            var weapon = Object.FindAnyObjectByType<Harmont.Combat.WeaponController>();
            var motor = Object.FindAnyObjectByType<Harmont.Player.PlayerMotor>();
            var inventory = weapon.GetComponent<InventoryManager>();
            var particles = _visitor.GetComponent<ParticleSystem>();
            Harmont.Combat.WeaponData pistol = weapon.Slots[0];
            Assert.IsTrue(inventory.TryAdd(pistol.Ammo, pistol.MagazineSize), "Munitions de test non ajoutées.");
            if (weapon.Weapon != pistol) Assert.IsTrue(weapon.ToggleSlot(0));
            var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            try
            {
                Assert.IsTrue(weapon.TryReload());
                yield return new WaitForSeconds(pistol.ReloadTime + 0.2f);
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,
                    new UnityEngine.InputSystem.LowLevel.MouseState().WithButton(
                        UnityEngine.InputSystem.LowLevel.MouseButton.Right));
                yield return new WaitForSeconds(0.8f); // caméra de visée en place
                Assert.IsTrue(weapon.IsAiming, "La visée simulée n'est pas prise en compte.");

                Transform eye = Camera.main.transform;
                yield return StartChase(motor.transform, eye.position + Flat(eye.forward).normalized * 7f);
                yield return new WaitForSeconds(0.5f); // le nuage se forme
                Assert.Greater(particles.particleCount, 0);

                // Un mur derrière lui : la balle le traverse et ne laisse d'impact que sur le mur.
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.SetPositionAndRotation(eye.position + eye.forward * 10f, eye.rotation);
                wall.transform.localScale = new Vector3(6f, 6f, 0.5f);
                SceneManager.MoveGameObjectToScene(wall, _scene);
                Physics.SyncTransforms();
                var impacts = new System.Collections.Generic.List<Collider>();
                void OnImpact(RaycastHit hit) => impacts.Add(hit.collider);
                weapon.Impact += OnImpact;
                Assert.IsTrue(weapon.TryFire(), "Le coup doit partir.");
                weapon.Impact -= OnImpact;
                Assert.AreEqual(1, impacts.Count, "Un seul impact : aucune étincelle sur le nuage.");
                Assert.AreSame(wall.GetComponent<Collider>(), impacts[0], "La balle finit dans le mur derrière lui.");
                Assert.IsTrue(_visitor.IsDispersed, "La balle doit le toucher et le disperser.");
                float hitTime = Time.time;
                Vector3 at = _visitor.transform.position;
                float compact = MeanDustRadius(particles);
                yield return new WaitForSeconds(0.2f);
                Assert.IsTrue(_visitor.IsDispersed);
                Assert.Greater(MeanDustRadius(particles), compact + 0.4f, "Les poussières s'écartent.");
                Assert.Less(Vector3.Distance(at, _visitor.transform.position), 0.05f, "Arrêté pendant la dispersion.");

                while (_visitor.IsDispersed && Time.time - hitTime < 2f) yield return null;
                Assert.AreEqual(0.3f, Time.time - hitTime, 0.1f, "Dispersé 0,3 s.");
                Assert.AreEqual(VisitorState.Aggressive, _visitor.State, "La poursuite reprend.");
                yield return new WaitForSeconds(0.6f);
                Assert.IsTrue(particles.isEmitting, "Le nuage est reformé.");
                Assert.Less(MeanDustRadius(particles), compact + 0.2f, "Les poussières sont revenues.");
                Assert.Greater(Vector3.Distance(at, _visitor.transform.position), 0.3f, "Il avance de nouveau.");
            }
            finally
            {
                UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
            }
        }

        /// <summary>
        /// Au contact : une balle rompt le contact, qui reprend une fois reformé ; aucun dégât, même énorme, ne le
        /// tue ; les autres types sont sans effet ; le joueur traverse la zone que les balles touchent.
        /// </summary>
        [UnityTest]
        public IEnumerator Bullet_AtContact_BreaksItBriefly_NeverKills()
        {
            var motor = Object.FindAnyObjectByType<Harmont.Player.PlayerMotor>();
            yield return StartChase(motor.transform, motor.transform.position + motor.transform.forward * 1f);
            float elapsed = 0f;
            while (elapsed < 2f && !_visitor.IsInContact) { elapsed += Time.deltaTime; yield return null; }
            Assert.IsTrue(_visitor.IsInContact);

            _visitor.TakeDamage(new DamageInfo(50f, DamageType.Gravity));
            Assert.IsFalse(_visitor.IsDispersed, "Seules les balles le dispersent.");
            for (int i = 0; i < 5; i++)
            {
                _visitor.TakeDamage(new DamageInfo(10000f, DamageType.Physical));
                Assert.IsTrue(_visitor.IsDispersed);
                Assert.IsFalse(_visitor.IsInContact, "Contact rompu.");
                Assert.IsFalse(motor.HasSpeedModifier(VisitorAI.ContactModifierId), "Vitesse rendue.");
                yield return new WaitForSeconds(0.45f);
                Assert.IsFalse(_visitor.IsDispersed);
                Assert.AreEqual(VisitorState.Aggressive, _visitor.State, "Jamais tué ni semé par les balles.");
                Assert.IsTrue(_visitor.IsInContact, "Reformé, il touche de nouveau.");
            }

            Vector3 through = Flat(_visitor.transform.position - motor.transform.position).normalized * 1.5f;
            Vector3 from = motor.transform.position;
            motor.GetComponent<CharacterController>().Move(through);
            Assert.Greater(Flat(motor.transform.position - from).magnitude, 1.3f, "Le joueur traverse le nuage.");

            // Une morale remontée pendant la dispersion l'emporte : le nuage ne se reforme pas.
            _visitor.TakeDamage(new DamageInfo(10f, DamageType.Physical));
            SetMoral(80f);
            yield return new WaitForSeconds(0.6f);
            Assert.IsTrue(_visitor == null || _visitor.State == VisitorState.Dissipating);
            Assert.IsTrue(_visitor == null || !_visitor.GetComponent<ParticleSystem>().isEmitting);
        }

        static float MeanDustRadius(ParticleSystem system)
        {
            var dust = new ParticleSystem.Particle[system.particleCount];
            int count = system.GetParticles(dust);
            float sum = 0f;
            for (int i = 0; i < count; i++) sum += (dust[i].position - Vector3.up * 0.95f).magnitude;
            return count > 0 ? sum / count : 0f;
        }

        /// <summary>Cible factice dotée de PV, sans PlayerMotor.</summary>
        Transform ContactTarget(Vector3 position, out Harmont.Player.PlayerHealth health)
        {
            var go = new GameObject("ContactTarget");
            go.transform.position = position;
            health = go.AddComponent<Harmont.Player.PlayerHealth>();
            SceneManager.MoveGameObjectToScene(go, _scene);
            return go.transform;
        }

        /// <summary>Passe en poursuite de <paramref name="target"/> et place le Visiteur en <paramref name="at"/>.</summary>
        IEnumerator StartChase(Transform target, Vector3 at)
        {
            _visitor.ChaseTarget = target;
            SetMoral(50f);
            yield return null;
            SetMoral(20f);
            yield return null;
            Assert.AreEqual(VisitorState.Aggressive, _visitor.State, "Morale basse : poursuite.");
            Assert.IsTrue(_visitor.GetComponent<NavMeshAgent>().Warp(Sample(at)));
        }

        /// <summary>
        /// Remplace le Visiteur courant par un neuf, à morale 50, par le VisitorDirector de la cour (point hors de
        /// la vue du joueur) : la traversée et la dissipation ne rebasculent qu'à leur fin.
        /// </summary>
        IEnumerator RespawnVisitor()
        {
            var director = Object.FindAnyObjectByType<VisitorDirector>();
            Assert.IsNotNull(director, "VisitorDirector absent de la cour.");
            if (_visitor != null) Object.Destroy(_visitor.gameObject);
            SetMoral(50f);
            yield return null;
            VisitorAI fresh = director.TrySpawn();
            Assert.IsNotNull(fresh, "Le directeur doit pouvoir faire apparaître un Visiteur neuf.");
            SceneManager.MoveGameObjectToScene(fresh.gameObject, _scene);
            yield return null;
            yield return null;
            _visitor = fresh;
            Assert.AreEqual(VisitorState.Observing, _visitor.State, "Visiteur neuf, morale 50 : guet.");
        }

        static Vector3 Sample(Vector3 p)
        {
            Assert.IsTrue(NavMesh.SamplePosition(p, out NavMeshHit hit, 2f, NavMesh.AllAreas));
            return hit.position;
        }

        static bool PathAvoids(Vector3 a, Vector3 b, Vector3 center, float radius)
        {
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(a, b, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
                return false;
            Vector3[] c = path.corners;
            for (int i = 1; i < c.Length; i++)
            {
                Vector3 ab = Flat(c[i] - c[i - 1]);
                Vector3 ap = Flat(center - c[i - 1]);
                float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(ap, ab) / ab.sqrMagnitude) : 0f;
                if ((ap - ab * t).magnitude < radius) return false;
            }
            return true;
        }

        void SetMoral(float score) => _moral.ModifyMoral(score - _moral.Score, "test");

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}

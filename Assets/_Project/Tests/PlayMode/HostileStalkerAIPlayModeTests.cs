using System.Collections;
using System.Collections.Generic;
using Harmont.AI;
using Harmont.Combat;
using Harmont.Core;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Ronde du prefab NPC_Stalker sur une NavMesh cuite à l'exécution : points atteints dans l'ordre, en boucle, avec
    /// leur pause ; point hors d'atteinte ou passage bloqué sauté ; aucun ordre sans point de ronde.
    /// Alerte : bruit ou joueur perdu de vue, recherche de 10 s puis reprise de la ronde.
    /// Combat : cri avant le premier tir, distances gardées, taux de coups au but selon que le joueur bouge ou non ;
    /// couverture : il s'y cache, en sort pour tirer et y revient, la quitte si elle ne cache plus ou si le joueur est parti.
    /// Fuite : sous 20 % de PV, arme lâchée, course loin du joueur, morale perdue par le joueur qui l'achève (lue dans l'overlay F1).
    /// Escouade : un membre alerté alerte les autres ; deux tireurs au plus, la place d'un mort est reprise.
    /// </summary>
    public sealed class HostileStalkerAIPlayModeTests
    {
        const string PrefabPath = "Assets/_Project/Prefabs/NPC_Stalker.prefab";
        const string PlayerPath = "Assets/_Project/Prefabs/Player.prefab";
        const string ConfigPath = "Assets/_Project/ScriptableObjects/AI/HostileStalkerConfig.asset";
        const float Pause = 0.6f;
        const float SearchDuration = 10f;
        const float SearchRadius = 3f;

        // Loin de l'origine : à l'écart des NavMesh d'éventuelles scènes chargées.
        static readonly Vector3 Origin = new(-500f, 0f, 500f);

        readonly List<GameObject> _objects = new();
        NavMeshDataInstance _navMesh;
        GameObject _npc;
        HostileStalkerAI _ai;
        NPCLocomotion _locomotion;
        HostileStalkerConfig _fastConfig; // asset à la cadence modifiée, à rétablir
        float _shotsPerMinute;
        MoralConfig _moralConfig;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
#else
            GameObject prefab = null;
#endif
            Assert.IsNotNull(prefab, $"{PrefabPath} introuvable (Tools/Harmont/Build NPC Stalker).");
            var sources = new List<NavMeshBuildSource>
            {
                Floor(Vector3.zero, 12f),
                Floor(new Vector3(20f, 0f, 0f), 4f), // îlot séparé : hors d'atteinte
            };
            NavMeshData data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(0), sources,
                new Bounds(Origin, new Vector3(60f, 10f, 60f)), Vector3.zero, Quaternion.identity);
            _navMesh = NavMesh.AddNavMeshData(data);

            _npc = Object.Instantiate(prefab, Origin, Quaternion.identity);
            _objects.Add(_npc.GetComponent<NPCWeapon>().Muzzle.parent.gameObject); // arme : détachée s'il la lâche
            _objects.Add(_npc);
            _npc.GetComponent<NPCHealth>().Faction = Faction.Hostile; // Neutre dans le prefab : MoralWitness compterait un meurtre
            _ai = _npc.GetComponent<HostileStalkerAI>();
            _locomotion = _npc.GetComponent<NPCLocomotion>();
            Assert.IsNotNull(_ai, "HostileStalkerAI absent du prefab (Build NPC Stalker).");
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            if (_fastConfig != null) _fastConfig.shotsPerMinute = _shotsPerMinute;
            _fastConfig = null;
            foreach (GameObject go in _objects) Object.Destroy(go);
            _objects.Clear();
            if (_moralConfig != null) Object.Destroy(_moralConfig);
            _navMesh.Remove();
            yield return null;
        }

        static NavMeshBuildSource Floor(Vector3 offset, float size) => new()
        {
            shape = NavMeshBuildSourceShape.Box, size = new Vector3(size, 1f, size),
            transform = Matrix4x4.TRS(Origin + offset + Vector3.down * 0.5f, Quaternion.identity, Vector3.one),
        };

        PatrolPoint Point(float x, float z, Transform parent = null)
        {
            var go = new GameObject("PatrolPoint");
            go.transform.position = Origin + new Vector3(x, 0f, z);
            go.transform.SetParent(parent, true);
            _objects.Add(go);
            return new PatrolPoint { point = go.transform, pause = Pause };
        }

        [UnityTest]
        public IEnumerator Patrol_LoopsThroughPointsWithPauses()
        {
            // Premier point enfant du PNJ : il ne doit pas se déplacer avec lui.
            PatrolPoint[] points = { Point(2f, 0f, _npc.transform), Point(2f, 2f), Point(0f, 2f) };
            var positions = System.Array.ConvertAll(points, p => p.point.position);
            _ai.SetPatrol(points);

            for (int step = 0; step < 2 * points.Length + 1; step++) // deux tours et retour au premier point
            {
                int index = step % points.Length;
                yield return WaitMoving(true, 2f);
                Assert.AreEqual(index, _ai.PatrolIndex, $"étape {step} : mauvais point visé");
                yield return WaitMoving(false, 10f);
                float arrival = Time.time;
                Assert.IsTrue(_locomotion.HasArrived, $"étape {step} : point non atteint");
                Assert.Less(Vector3.Distance(_npc.transform.position, positions[index]), 0.3f, $"étape {step} : loin du point");
                yield return WaitMoving(true, Pause + 1f);
                Assert.AreEqual(Pause, Time.time - arrival, 0.2f, $"étape {step} : pause non respectée");
            }
            Assert.AreEqual(HostileStalkerState.Patrol, _ai.State);
        }

        [UnityTest]
        public IEnumerator Patrol_UnreachablePoint_IsSkipped()
        {
            _ai.SetPatrol(Point(20f, 0f), Point(-2f, 0f));
            yield return WaitReached(Origin + new Vector3(-2f, 0f, 0f), 20f);
        }

        [UnityTest]
        public IEnumerator Patrol_BlockedPoint_IsSkipped()
        {
            // Un autre agent, prioritaire, occupe le premier point.
            var blocker = new GameObject("Blocker");
            _objects.Add(blocker);
            blocker.transform.position = Origin + new Vector3(2f, 0f, 0f);
            var agent = blocker.AddComponent<NavMeshAgent>();
            agent.radius = 0.6f;
            agent.avoidancePriority = 0;
            _ai.SetPatrol(Point(2f, 0f), Point(-2f, 0f));
            yield return WaitReached(Origin + new Vector3(-2f, 0f, 0f), 20f);
        }

        [UnityTest]
        public IEnumerator NoPoints_GivesNoOrder()
        {
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(_locomotion.IsMoving);
            Assert.IsTrue(_locomotion.MoveTo(Origin + new Vector3(1.5f, 0f, 0f)));
            yield return WaitMoving(false, 5f);
            Assert.IsTrue(_locomotion.HasArrived, "trajet donné par un autre composant interrompu");
        }

        [UnityTest]
        public IEnumerator Alert_Noise_DrawsAway_ThenPatrolResumes()
        {
            var perception = _npc.GetComponent<NPCPerception>();
            _npc.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _ai.SetPatrol(Point(0f, 0f), Point(0f, 4f));
            float limit = Time.time + 10f;
            while ((_ai.PatrolIndex != 1 || !_locomotion.IsMoving || _npc.transform.position.z < Origin.z + 0.5f)
                && Time.time < limit) yield return null;
            Vector3 passage = Origin + new Vector3(0f, 1.2f, 5.5f);
            Assert.IsTrue(perception.CanSee(passage), "le passage devrait être surveillé pendant la ronde");

            Vector3 noise = Origin + new Vector3(-1f, 0f, -4f);
            EventBus.Publish(new NoiseEmitted(noise + Vector3.up * 1.5f, 10f)); // choc contre un mur
            yield return null;
            yield return null;
            Assert.AreEqual(HostileStalkerState.Alert, _ai.State);
            yield return WaitReached(noise, 10f);
            Assert.IsFalse(perception.CanSee(passage), "passage toujours surveillé : contournement impossible");

            float start = Time.time, travelled = 0f;
            Vector3 previous = _npc.transform.position;
            while (_ai.State == HostileStalkerState.Alert && Time.time < start + SearchDuration + 3f)
            {
                yield return null;
                travelled += Vector3.Distance(previous, _npc.transform.position);
                previous = _npc.transform.position;
                Assert.Less(Vector3.Distance(previous, noise), SearchRadius + 0.6f, "cherche trop loin");
            }
            Assert.AreEqual(HostileStalkerState.Patrol, _ai.State, "ronde jamais reprise");
            Assert.AreEqual(SearchDuration, Time.time - start, 0.6f);
            Assert.Greater(travelled, 1f, "ne fouille pas les alentours");
            Assert.AreEqual(1, _ai.PatrolIndex, "point de ronde interrompu perdu");
            yield return WaitReached(Origin + new Vector3(0f, 0f, 4f), 15f);
            Assert.AreEqual(HostileStalkerState.Patrol, _ai.State, "réalerté par un vieux bruit");
        }

        [UnityTest]
        public IEnumerator Alert_NewNoise_Redirects()
        {
            EventBus.Publish(new NoiseEmitted(Origin + new Vector3(-4f, 0f, 0f), 10f));
            yield return new WaitForSeconds(1f);
            Vector3 second = Origin + new Vector3(4f, 0f, 0f);
            EventBus.Publish(new NoiseEmitted(second, 10f));
            yield return WaitReached(second, 10f);
            Assert.AreEqual(second, _ai.AlertPosition);
        }

        [UnityTest]
        public IEnumerator Alert_UnreachableNoise_StillEnds()
        {
            _ai.SetPatrol(Point(0f, 2f));
            EventBus.Publish(new NoiseEmitted(Origin + new Vector3(20f, 0f, 0f), 30f));
            yield return null;
            yield return null;
            Assert.AreEqual(HostileStalkerState.Alert, _ai.State);
            float limit = Time.time + 25f;
            while (_ai.State == HostileStalkerState.Alert && Time.time < limit) yield return null;
            Assert.AreEqual(HostileStalkerState.Patrol, _ai.State, "alerte sans fin");
        }

        [UnityTest]
        public IEnumerator Combat_OnlyWhenPlayerDetected_ThenAlertWhereLastSeen()
        {
            var perception = _npc.GetComponent<NPCPerception>();
            GameObject player = SpawnPlayer(new Vector3(0f, 0f, 9f), 40f);

            float limit = Time.time + 5f;
            bool glimpsed = false;
            while (!perception.HasDetectedPlayer && Time.time < limit)
            {
                glimpsed |= perception.CanSeePlayer;
                Assert.AreEqual(HostileStalkerState.Patrol, _ai.State, "réagit avant la détection");
                yield return null;
            }
            Assert.IsTrue(glimpsed, "joueur jamais entrevu avant la détection");
            yield return null;
            Assert.AreEqual(HostileStalkerState.Combat, _ai.State);
            Vector3 seen = perception.LastSeenPosition.Value;
            Object.Destroy(player);
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(HostileStalkerState.Combat, _ai.State, "lâche prise aussitôt");
            yield return new WaitForSeconds(5f);
            Assert.AreEqual(HostileStalkerState.Alert, _ai.State);
            Assert.IsFalse(_locomotion.IsAiming);
            yield return WaitReached(seen, 15f);
            Assert.AreEqual(HostileStalkerState.Alert, _ai.State);
        }

        [UnityTest]
        public IEnumerator Combat_ShoutPrecedesFirstShot_AndDeathStopsFire()
        {
            float shout = -1f, firstShot = -1f;
            int shouts = 0, shots = 0;
            _ai.Shouted += () => { shouts++; shout = Time.time; };
            _ai.Fired += () => { if (shots++ == 0) firstShot = Time.time; };
            SpawnPlayer(new Vector3(0f, 0f, 9f), 40f);

            float limit = Time.time + 10f;
            while (shots < 3 && Time.time < limit) yield return null;
            Assert.AreEqual(3, shots, "ne tire pas");
            Assert.AreEqual(1, shouts, "un seul cri par combat");
            Assert.GreaterOrEqual(firstShot - shout, 1.2f, "tire trop tôt après le cri");
            Assert.GreaterOrEqual(Time.time - firstShot, 1.7f, "cadence trop rapide");

            _npc.GetComponent<NPCHealth>().TakeDamage(new DamageInfo(1000f, DamageType.Physical));
            yield return new WaitForSeconds(2.5f);
            Assert.AreEqual(3, shots, "tire encore, mort");
        }

        [UnityTest]
        public IEnumerator Combat_Shot_FlashesAndSounds_BarrelOnPlayer()
        {
            var weapon = _npc.GetComponent<NPCWeapon>();
            var effects = _npc.GetComponent<ShotEffects>();
            Assert.IsNotNull(weapon, "NPCWeapon absent du prefab (Build NPC Stalker).");
            Assert.IsNotEmpty(weapon.Muzzle.parent.GetComponentsInChildren<Renderer>(), "arme invisible");
            GameObject player = SpawnPlayer(new Vector3(0f, 0f, 9f), 40f);
            bool fired = false;
            _ai.Fired += () => fired = true;
            float limit = Time.time + 10f;
            while (!fired && Time.time < limit) yield return null;
            Assert.IsTrue(fired, "ne tire pas");
            Assert.IsTrue(effects.IsFlashing, "pas de flash");
            Assert.IsTrue(weapon.ShotAudio.IsPlaying, "pas de son");
            Assert.AreEqual(1, _npc.GetComponent<CasingEjector>().ActiveCount, "pas de douille");
            Vector3 toPlayer = player.transform.position + Vector3.up * 1.2f - weapon.Muzzle.position;
            float error = Vector3.Angle(weapon.Muzzle.forward, toPlayer);
            Debug.Log($"[Test] Canon à {error:0.0}° du joueur.");
            Assert.Less(error, 5f, "canon loin du joueur");
        }

        [UnityTest]
        public IEnumerator Combat_TooClose_BacksOff_WhileAiming()
        {
            GameObject player = SpawnPlayer(new Vector3(0f, 0f, 3f), 40f);
            Time.timeScale = 2f;
            yield return WaitDistance(player, 6f, 15f, 15f);
            Assert.IsTrue(_locomotion.IsAiming, "ne vise plus en reculant");
        }

        [UnityTest]
        public IEnumerator Combat_TooFar_ClosesIn_WithoutFiring()
        {
            GameObject player = SpawnPlayer(new Vector3(0f, 0f, 21f), 60f);
            float farthest = 0f;
            int shots = 0;
            _ai.Fired += () =>
            {
                shots++;
                farthest = Mathf.Max(farthest, Vector3.Distance(_npc.transform.position, player.transform.position));
            };
            Time.timeScale = 2f;
            yield return WaitDistance(player, 6f, 15f, 15f);
            float limit = Time.time + 8f;
            while (shots == 0 && Time.time < limit) yield return null;
            Assert.Greater(shots, 0, "ne tire pas une fois à portée");
            Assert.Less(farthest, 15.2f, "tire de trop loin");
        }

        /// <summary>Dangereux mais jouable : à 10 m, un joueur immobile est souvent touché, un joueur qui court rarement.</summary>
        [UnityTest]
        public IEnumerator Combat_StandingIsDangerous_RunningIsSafer()
        {
            // Cadence accélérée : assez de tirs pour un taux fiable (± 7 points à 200 tirs, deux écarts types).
            const int Shots = 200;
            _fastConfig = AssetDatabase.LoadAssetAtPath<HostileStalkerConfig>(ConfigPath);
            _shotsPerMinute = _fastConfig.shotsPerMinute;
            _fastConfig.shotsPerMinute = 300f;
            Random.InitState(12);
            GameObject player = SpawnPlayer(new Vector3(0f, 0f, 10f), 60f);
            var health = player.GetComponent<PlayerHealth>();
            var body = player.GetComponent<CharacterController>();
            int shots = 0, hits = 0;
            _ai.Fired += () => shots++;
            health.Changed += value => { if (value < health.Max) { hits++; health.Restore(health.Max); } };
            Time.timeScale = 5f;

            var rates = new float[2];
            for (int phase = 0; phase < 2; phase++)
            {
                shots = hits = 0;
                float side = 1f, limit = Time.time + 90f;
                while (shots < Shots && Time.time < limit)
                {
                    yield return null;
                    if (phase == 0) continue;
                    float x = player.transform.position.x - Origin.x;
                    if (x * side > 3f) side = -side;
                    body.Move(new Vector3(side * 3.6f * Time.deltaTime, 0f, 0f));
                }
                Assert.AreEqual(Shots, shots, $"phase {phase} : tir interrompu");
                rates[phase] = (float)hits / shots;
            }
            Debug.Log($"[Test] Coups au but à 10 m : immobile {rates[0]:P0}, en course {rates[1]:P0}.");
            Assert.Greater(_npc.GetComponent<ShotEffects>().ActiveDecalCount, 0, "balles perdues sans impact");
            Assert.That(rates[0], Is.InRange(0.2f, 0.7f), "immobile");
            Assert.Less(rates[1], rates[0] * 0.75f, "courir ne protège pas");
        }

        [UnityTest]
        public IEnumerator Combat_HidesBehindCover_ThenStepsOutToFire()
        {
            GameObject player = SpawnPlayer(new Vector3(0f, 0f, 10f), 40f, Wall());
            CoverPoint cover = Cover(4f, 1f);
            var health = player.GetComponent<PlayerHealth>();
            health.Changed += value => { if (value < health.Max) health.Restore(health.Max); };
            int shots = 0;
            float nearest = float.PositiveInfinity;
            var lean = _npc.GetComponent<BodyLean>();
            _ai.Fired += () =>
            {
                shots++;
                // Il tire penché du côté où il est sorti, vu de lui face au joueur (+Z).
                float outward = Mathf.Sign(_npc.transform.position.x - cover.transform.position.x);
                Assert.Greater(lean.Amount * outward, 0.8f, "tire sans se pencher hors de la couverture");
                nearest = Mathf.Min(nearest, Vector3.Distance(_npc.transform.position, cover.transform.position));
            };
            Transform head = _npc.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head);
            for (int cycle = 0; cycle < 2; cycle++)
            {
                yield return WaitInCover(cover, 15f);
                Vector3 eye = player.transform.position + Vector3.up * 1.65f;
                Assert.IsTrue(Physics.Linecast(eye, head.position, LayerMask.GetMask("Default")), "tête visible du joueur");
                Assert.IsTrue(Physics.Linecast(eye, _npc.transform.position + Vector3.up, LayerMask.GetMask("Default")),
                    "buste visible du joueur");
                Assert.AreEqual(0f, lean.Amount, 0.1f, "penché à l'abri");
                int before = shots;
                while (_ai.IsInCover) yield return null;
                Assert.AreEqual(before, shots, "tire à l'abri, dans le mur");
                float limit = Time.time + 10f;
                while (shots == before && Time.time < limit) yield return null;
                Assert.Greater(shots, before, $"cycle {cycle} : ne sort pas tirer");
                Assert.AreEqual(HostileStalkerState.Combat, _ai.State);
            }
            Assert.Greater(nearest, 0.5f, "tire sans se découvrir");
        }

        [UnityTest]
        public IEnumerator Combat_IgnoresTakenOrExposedCover()
        {
            SpawnPlayer(new Vector3(0f, 0f, 10f), 40f, Wall());
            CoverPoint taken = Cover(4f, 1f);
            Cover(-4f, 1f); // rien devant
            Assert.IsTrue(taken.TryClaim(CreateOccupant()));
            bool fired = false;
            _ai.Fired += () => fired = true;
            float limit = Time.time + 10f;
            while (!fired && Time.time < limit)
            {
                yield return null;
                Assert.IsNull(_ai.Cover, "couverture prise ou à découvert choisie");
            }
            Assert.IsTrue(fired, "ne se bat plus sans couverture");
        }

        [UnityTest]
        public IEnumerator Combat_Flanked_LeavesCover()
        {
            GameObject player = SpawnPlayer(new Vector3(0f, 0f, 10f), 40f, Wall());
            CoverPoint cover = Cover(4f, 1f);
            yield return WaitInCover(cover, 15f);
            var body = player.GetComponent<CharacterController>();
            body.enabled = false;
            player.transform.position = Origin + new Vector3(-6f, 0f, 1.5f); // de côté : le mur ne cache plus
            body.enabled = true;
            float limit = Time.time + 10f;
            while (_ai.Cover != null && Time.time < limit) yield return null;
            Assert.IsNull(_ai.Cover, "reste derrière une couverture contournée");
            Assert.IsTrue(cover.IsFreeFor(player), "couverture jamais libérée");
        }

        [UnityTest]
        public IEnumerator Combat_PlayerGoneWhileInCover_EndsInAlert()
        {
            GameObject player = SpawnPlayer(new Vector3(0f, 0f, 10f), 40f, Wall());
            CoverPoint cover = Cover(4f, 1f);
            yield return WaitInCover(cover, 15f);
            Object.Destroy(player);
            float limit = Time.time + 15f;
            while (_ai.State == HostileStalkerState.Combat && Time.time < limit) yield return null;
            Assert.AreEqual(HostileStalkerState.Alert, _ai.State, "alterne sans fin face à personne");
            Assert.IsNull(_ai.Cover);
        }

        [UnityTest]
        public IEnumerator Flee_BelowTwentyPercent_DropsWeaponAndRuns()
        {
            GameObject player = SpawnPlayer(new Vector3(0f, 0f, 8f), 80f);
            var health = _npc.GetComponent<NPCHealth>();
            Transform weapon = _npc.GetComponent<NPCWeapon>().Muzzle.parent;
            int shots = 0;
            _ai.Fired += () => shots++;
            float limit = Time.time + 10f;
            while (shots == 0 && Time.time < limit) yield return null;
            Assert.Greater(shots, 0, "ne combat pas");

            Hurt(health, health.Max * 0.79f, player); // 21 % : pas encore
            yield return null;
            Assert.AreEqual(HostileStalkerState.Combat, _ai.State);
            Hurt(health, health.Max * 0.02f, player);
            yield return null;
            Assert.AreEqual(HostileStalkerState.Flee, _ai.State);
            Assert.IsNull(weapon.parent, "arme encore en main");
            Assert.IsFalse(_locomotion.IsAiming);
            int before = shots;
            float fastest = 0f;
            limit = Time.time + 20f;
            while (Vector3.Distance(_npc.transform.position, player.transform.position) < 28f && Time.time < limit)
            {
                yield return null;
                fastest = Mathf.Max(fastest, _locomotion.Velocity.magnitude);
            }
            Assert.Greater(Vector3.Distance(_npc.transform.position, player.transform.position), 27.9f, "ne s'enfuit pas");
            Assert.Greater(fastest, 3f, "ne court pas");
            Assert.AreEqual(before, shots, "tire sans arme");
            Assert.AreEqual(HostileStalkerState.Flee, _ai.State);
            Assert.That(weapon.position.y - Origin.y, Is.InRange(-0.05f, 0.4f), "arme pas au sol");
        }

        [UnityTest]
        public IEnumerator Flee_FinishedByPlayer_CostsMoral_ShownInF1Overlay()
        {
            MoralManager moral = CreateMoral();
            GameObject player = SpawnPlayer(new Vector3(0f, 0f, 8f), 80f);
            var text = new GameObject("Overlay", typeof(Canvas), typeof(Text));
            _objects.Add(text);
            text.AddComponent<DebugOverlay>();
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.F1));
                yield return null;
                yield return null;
                Assert.IsTrue(text.GetComponent<Text>().enabled, "F1 n'ouvre pas l'overlay");
                StringAssert.Contains("Medium (60)", text.GetComponent<Text>().text);

                var health = _npc.GetComponent<NPCHealth>();
                Hurt(health, health.Max * 0.85f, player);
                yield return null;
                Assert.AreEqual(HostileStalkerState.Flee, _ai.State);
                Assert.AreEqual(60f, moral.Score, "blesser ne coûte rien");
                Hurt(health, 1000f, player);
                Assert.AreEqual(55f, moral.Score);
                Assert.AreEqual(1, moral.History.Count);
                Hurt(health, 1000f, player);
                yield return new WaitForSecondsRealtime(0.5f);
                Assert.AreEqual(55f, moral.Score, "compté deux fois");
                StringAssert.Contains("Medium (55)", text.GetComponent<Text>().text);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [UnityTest]
        public IEnumerator Flee_KilledInCombatOrByOther_CostsNothing()
        {
            MoralManager moral = CreateMoral();
            GameObject player = SpawnPlayer(new Vector3(0f, 0f, 8f), 80f);
            GameObject other = Object.Instantiate(_npc, Origin + new Vector3(3f, 0f, 0f), Quaternion.identity);
            _objects.Add(other);
            _objects.Add(other.GetComponent<NPCWeapon>().Muzzle.parent.gameObject);
            yield return null;
            Hurt(other.GetComponent<NPCHealth>(), 1000f, player); // tué d'un coup, sans avoir fui

            var health = _npc.GetComponent<NPCHealth>();
            Hurt(health, health.Max * 0.85f, player);
            yield return null;
            Assert.AreEqual(HostileStalkerState.Flee, _ai.State);
            Hurt(health, 1000f, CreateOccupant()); // achevé par un autre que le joueur
            Assert.AreEqual(60f, moral.Score);
        }

        [UnityTest]
        public IEnumerator Squad_AlertingOne_AlertsGroup()
        {
            HostileStalkerAI second = SpawnAlly(new Vector3(-4f, 0f, -4f)), third = SpawnAlly(new Vector3(4f, 0f, -4f));
            HostileStalkerAI outsider = SpawnAlly(new Vector3(0f, 0f, -5f));
            yield return null;
            CreateSquad(_ai, second, third);

            // Bruit à portée du premier seulement.
            Vector3 noise = Origin + new Vector3(0f, 0f, 3f);
            EventBus.Publish(new NoiseEmitted(noise, 4f));
            yield return null;
            yield return null;
            foreach (HostileStalkerAI member in new[] { _ai, second, third })
            {
                Assert.AreEqual(HostileStalkerState.Alert, member.State);
                Assert.AreEqual(noise, member.AlertPosition);
            }
            Assert.AreEqual(HostileStalkerState.Patrol, outsider.State, "alerté hors de l'escouade");
            float start = second.transform.position.z;
            yield return new WaitForSeconds(2f);
            Assert.Greater(second.transform.position.z, start + 0.5f, "alerté mais immobile");
        }

        [UnityTest]
        public IEnumerator Squad_TwoShootersAtMost_DeadOneIsReplaced()
        {
            GameObject player = SpawnPlayer(new Vector3(0f, 0f, 10f), 40f);
            var playerHealth = player.GetComponent<PlayerHealth>();
            playerHealth.Changed += value => { if (value < playerHealth.Max) playerHealth.Restore(playerHealth.Max); };
            var members = new[]
            {
                _ai, SpawnAlly(new Vector3(-3f, 0f, 0f)), SpawnAlly(new Vector3(3f, 0f, 0f)), SpawnAlly(new Vector3(6f, 0f, 0f)),
            };
            yield return null;
            Squad squad = CreateSquad(members);
            var shots = new int[members.Length];
            for (int i = 0; i < members.Length; i++)
            {
                int index = i;
                members[i].Fired += () => shots[index]++;
            }

            // Tous en combat, avec assez de temps pour que chacun ait pu tirer.
            float limit = Time.time + 15f;
            while (!System.Array.TrueForAll(members, m => m.State == HostileStalkerState.Combat) && Time.time < limit)
                yield return null;
            Assert.IsTrue(System.Array.TrueForAll(members, m => m.State == HostileStalkerState.Combat), "groupe pas au combat");
            limit = Time.time + 6f;
            while (Time.time < limit)
            {
                yield return null;
                Assert.LessOrEqual(squad.ShooterCount, 2);
            }
            Assert.AreEqual(2, System.Array.FindAll(shots, s => s > 0).Length, "deux tireurs attendus");

            int dead = System.Array.FindIndex(shots, s => s > 0);
            Hurt(members[dead].GetComponent<NPCHealth>(), 1000f, player);
            limit = Time.time + 6f;
            while (System.Array.FindAll(shots, s => s > 0).Length < 3 && Time.time < limit)
            {
                yield return null;
                Assert.LessOrEqual(squad.ShooterCount, 2);
            }
            Assert.AreEqual(3, System.Array.FindAll(shots, s => s > 0).Length, "place du mort jamais reprise");
        }

        HostileStalkerAI SpawnAlly(Vector3 offset)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            GameObject ally = Object.Instantiate(prefab, Origin + offset, Quaternion.identity);
            _objects.Add(ally.GetComponent<NPCWeapon>().Muzzle.parent.gameObject);
            _objects.Add(ally);
            ally.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
            return ally.GetComponent<HostileStalkerAI>();
        }

        Squad CreateSquad(params HostileStalkerAI[] members)
        {
            var go = new GameObject("Squad");
            _objects.Add(go);
            var squad = go.AddComponent<Squad>();
            squad.SetMembers(members);
            return squad;
        }

        static void Hurt(NPCHealth health, float amount, GameObject source) =>
            health.TakeDamage(new DamageInfo(amount, DamageType.Physical, source, health.transform.position));

        MoralManager CreateMoral()
        {
            var go = new GameObject("TestMoral");
            _objects.Add(go);
            var moral = go.AddComponent<MoralManager>();
            _moralConfig = ScriptableObject.CreateInstance<MoralConfig>(); // départ 60
            moral.Initialize(_moralConfig);
            Assert.AreSame(moral, MoralManager.Instance);
            return moral;
        }

        /// <summary>Mur de 2 m de large et 2,5 m de haut, à l'écart de la ligne entre PNJ et joueur.</summary>
        static Bounds Wall() => new(new Vector3(4f, 1.25f, 2f), new Vector3(2f, 2.5f, 0.5f));

        CoverPoint Cover(float x, float z)
        {
            var go = new GameObject("CoverPoint");
            go.transform.position = Origin + new Vector3(x, 0f, z);
            _objects.Add(go);
            return go.AddComponent<CoverPoint>();
        }

        GameObject CreateOccupant()
        {
            var go = new GameObject("Occupant");
            _objects.Add(go);
            return go;
        }

        IEnumerator WaitInCover(CoverPoint cover, float timeout)
        {
            float limit = Time.time + timeout;
            while (!_ai.IsInCover && Time.time < limit) yield return null;
            Assert.IsTrue(_ai.IsInCover, "ne s'abrite pas");
            Assert.AreSame(cover, _ai.Cover);
            Assert.Less(Vector3.Distance(_npc.transform.position, cover.transform.position), 0.3f, "loin de la couverture");
        }

        /// <summary>Joueur lampe allumée face au PNJ, sur un sol et une NavMesh carrés de <paramref name="size"/> m, avec des murs éventuels.</summary>
        GameObject SpawnPlayer(Vector3 offset, float size, params Bounds[] walls)
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath);
#else
            GameObject prefab = null;
#endif
            Assert.IsNotNull(prefab, $"{PlayerPath} introuvable.");
            var sources = new List<NavMeshBuildSource> { Floor(Vector3.zero, size) };
            foreach (Bounds wall in walls)
            {
                GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                block.transform.position = Origin + wall.center;
                block.transform.localScale = wall.size;
                _objects.Add(block);
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box, size = wall.size,
                    transform = Matrix4x4.Translate(Origin + wall.center),
                });
            }
            NavMeshData data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(0), sources,
                new Bounds(Origin, new Vector3(size, 10f, size)), Vector3.zero, Quaternion.identity);
            _navMesh.Remove();
            _navMesh = NavMesh.AddNavMeshData(data);
            Assert.IsTrue(_npc.GetComponent<NavMeshAgent>().Warp(Origin));

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = Origin + Vector3.down * 0.5f;
            floor.transform.localScale = new Vector3(size, 1f, size);
            _objects.Add(floor);
            _npc.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
            GameObject player = Object.Instantiate(prefab, Origin + offset, Quaternion.identity);
            _objects.Add(player);
            player.GetComponentInChildren<Flashlight>().SetOn(true);
            return player;
        }

        IEnumerator WaitDistance(GameObject player, float min, float max, float timeout)
        {
            float limit = Time.time + timeout, distance;
            do
            {
                yield return null;
                distance = Vector3.Distance(_npc.transform.position, player.transform.position);
            }
            while ((_ai.State != HostileStalkerState.Combat || distance < min || distance > max) && Time.time < limit);
            Assert.AreEqual(HostileStalkerState.Combat, _ai.State);
            Assert.That(distance, Is.InRange(min, max), "distance de combat non tenue");
        }

        IEnumerator WaitMoving(bool moving, float timeout)
        {
            float limit = Time.time + timeout;
            while (_locomotion.IsMoving != moving && Time.time < limit) yield return null;
            Assert.AreEqual(moving, _locomotion.IsMoving, moving ? "ne repart pas" : "n'arrive pas");
        }

        IEnumerator WaitReached(Vector3 target, float timeout)
        {
            float limit = Time.time + timeout;
            while (Vector3.Distance(_npc.transform.position, target) > 0.3f && Time.time < limit) yield return null;
            Assert.Less(Vector3.Distance(_npc.transform.position, target), 0.3f, "point suivant jamais atteint");
        }
    }
}

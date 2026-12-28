using System.Collections;
using Harmont.Anomalies;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using Harmont.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Tests PlayMode dans la vraie scène AnomalyField (générée par Build Field) : chaque type d'anomalie réagit
    /// au boulon et au joueur ; mort dans une anomalie puis « Reprendre » au point de contrôle ; le chemin sûr
    /// se parcourt du départ à la sortie sans dégât ni piège, et aucun filament de cheveux d'ange ne le traverse.
    /// </summary>
    public sealed class AnomalyFieldPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/AnomalyField.unity";
        const float WalkStep = 0.25f;

        Scene _scene;
        GameObject _player;
        PlayerHealth _health;
        PlayerMotor _motor;
        CharacterController _cc;
        BoltPool _pool;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath,
                new LoadSceneParameters(LoadSceneMode.Additive));
            Assert.IsNotNull(load, $"{ScenePath} introuvable (Tools/Harmont/Build Field).");
            while (!load.isDone) yield return null;
            _scene = SceneManager.GetSceneByPath(ScenePath);
            SceneManager.SetActiveScene(_scene);
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
#endif
            _health = Object.FindAnyObjectByType<PlayerHealth>();
            Assert.IsNotNull(_health, "Player absent d'AnomalyField.");
            _player = _health.gameObject;
            _motor = _player.GetComponent<PlayerMotor>();
            _cc = _player.GetComponent<CharacterController>();
            _pool = Object.FindAnyObjectByType<BoltPool>();
            Assert.IsNotNull(_pool, "BoltPool absent d'AnomalyField.");

            var cameraController = _player.GetComponent<PlayerCameraController>();
            if (cameraController != null) cameraController.enabled = false;
            yield return new WaitForSeconds(0.3f); // le joueur se pose au sol
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            PersistentRoot.Clear(); // joueur, HUD et morale ne partent pas avec la scène
            if (_scene.IsValid() && _scene.isLoaded)
            {
                AsyncOperation unload = SceneManager.UnloadSceneAsync(_scene);
                while (unload != null && !unload.isDone) yield return null;
            }
            Time.timeScale = 1f;
            UnityEngine.InputSystem.InputSystem.actions.FindActionMap("UI").Disable();
            UnityEngine.InputSystem.InputSystem.actions.FindActionMap("Player").Enable();
            yield return null; // laisse l'Input System se stabiliser avant le test suivant
        }

        // ---------- Boulons ----------

        [UnityTest]
        public IEnumerator Gravity_CapturesBolt_AndPullsItToTheGround()
        {
            var anomaly = First<GravityAnomaly>();
            BoltProjectile bolt = DropBoltInto(anomaly);
            yield return WaitUntil(() => anomaly.IsCaptured(bolt), 1f);
            Assert.IsTrue(anomaly.IsCaptured(bolt), "La gravité doit capturer le boulon.");
            Assert.AreEqual(AnomalyState.Triggered, anomaly.State, "La prise du boulon déclenche l'anomalie.");
            Assert.IsFalse(bolt.CanInteract(_player), "Un boulon capturé ne se ramasse pas.");

            yield return new WaitForSeconds(1f);
            Vector3 center = anomaly.transform.position;
            Vector3 p = bolt.transform.position;
            Assert.Less(new Vector2(p.x - center.x, p.z - center.z).magnitude, 0.5f, "Le boulon doit être attiré au centre.");
            Assert.Less(p.y - center.y, 0.3f, "Le boulon doit être plaqué au sol.");
        }

        [UnityTest]
        public IEnumerator WitchJelly_DissolvesBolt_ThenReturnsItToPool()
        {
            var anomaly = First<WitchJellyAnomaly>();
            BoltProjectile bolt = DropBoltInto(anomaly);
            yield return WaitUntil(() => anomaly.IsDissolving(bolt), 1f);
            Assert.IsTrue(anomaly.IsDissolving(bolt), "La gelée doit engluer le boulon.");
            Assert.AreEqual(AnomalyState.Triggered, anomaly.State);
            Assert.IsFalse(bolt.CanInteract(_player), "Un boulon en dissolution ne se ramasse pas.");

            yield return WaitUntil(() => !bolt.gameObject.activeSelf, anomaly.DissolveDuration + 1f);
            Assert.IsFalse(bolt.gameObject.activeSelf, "Le boulon dissous retourne au pool.");
            Assert.IsTrue(bolt.enabled, "Le composant est rétabli au retour au pool.");
        }

        [UnityTest]
        public IEnumerator AngelHair_HoldsBolt_InTheAir()
        {
            var anomaly = First<AngelHairAnomaly>();
            BoltProjectile bolt = DropBoltInto(anomaly);
            yield return WaitUntil(() => anomaly.IsHolding(bolt), 1f);
            Assert.IsTrue(anomaly.IsHolding(bolt), "Les cheveux d'ange doivent retenir le boulon.");
            Assert.AreEqual(AnomalyState.Triggered, anomaly.State);
            Assert.Greater(anomaly.RevealRemaining, 0f, "La prise fait scintiller les filaments.");

            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(anomaly.IsHolding(bolt), "Le boulon reste tenu.");
            Assert.Less(bolt.Body.linearVelocity.magnitude, 0.01f, "Le boulon tenu ne bouge plus.");
            Assert.IsFalse(bolt.CanInteract(_player), "Un boulon tenu ne se ramasse pas.");
        }

        // ---------- Joueur ----------

        [UnityTest]
        public IEnumerator Gravity_SlowsThenHurtsPlayer()
        {
            var anomaly = First<GravityAnomaly>();
            float walk = _motor.CurrentMaxSpeed;
            yield return MoveTo(Center(anomaly));
            Assert.GreaterOrEqual(anomaly.TimeInside(_health), 0f, "Le joueur doit être pris dans la gravité.");
            Assert.Less(_motor.CurrentMaxSpeed, walk, "La gravité ralentit le joueur.");

            yield return new WaitForSeconds(anomaly.GraceDuration + 0.3f);
            Assert.Less(_health.Current, _health.Max, "Après la grâce, la gravité blesse.");
        }

        [UnityTest]
        public IEnumerator WitchJelly_BurnsPlayer()
        {
            var anomaly = First<WitchJellyAnomaly>();
            yield return MoveTo(Center(anomaly));
            yield return new WaitForSeconds(0.3f);
            Assert.Less(_health.Current, _health.Max, "La gelée brûle au contact.");

            float before = _health.Current;
            yield return MoveTo(Center(anomaly) + Vector3.back * 3f);
            Assert.Greater(anomaly.BurnRemaining(_health), 0f, "La brûlure continue après la sortie.");
            yield return new WaitForSeconds(0.3f);
            Assert.Less(_health.Current, before, "La brûlure blesse encore hors de la gelée.");
        }

        [UnityTest]
        public IEnumerator AngelHair_TrapsPlayer()
        {
            var anomaly = First<AngelHairAnomaly>();
            yield return MoveTo(Center(anomaly));
            Assert.AreEqual(_motor, anomaly.TrappedPlayer, "Les cheveux d'ange prennent le joueur.");
            Assert.AreEqual(0f, _motor.CurrentMaxSpeed, 0.001f, "Le joueur pris est immobilisé.");
            Assert.Greater(anomaly.PressesRemaining, 0);

            yield return new WaitForSeconds(0.3f);
            Assert.Less(_health.Current, _health.Max, "Les fils blessent le joueur pris.");
        }

        // ---------- Mort et reprise ----------

        [UnityTest]
        public IEnumerator DeathInAnomaly_ThenRetry_RestoresCheckpoint()
        {
            var system = Object.FindAnyObjectByType<CheckpointSystem>();
            var gameState = Object.FindAnyObjectByType<GameStateController>();
            var screen = Object.FindAnyObjectByType<DeathScreen>(FindObjectsInactive.Include);
            Assert.IsNotNull(system, "CheckpointSystem absent d'AnomalyField.");
            Assert.IsNotNull(screen, "DeathScreen absent d'AnomalyField.");
            Assert.IsTrue(system.HasSave, "Le départ doit être enregistré.");
            float walk = _motor.CurrentMaxSpeed;

            var anomaly = First<GravityAnomaly>();
            yield return MoveTo(Center(anomaly));
            float limit = anomaly.GraceDuration + _health.Max / anomaly.DamagePerSecond + 2f;
            yield return WaitUntil(() => _health.IsDead, limit);
            Assert.IsTrue(_health.IsDead, "Rester dans la gravité doit tuer.");
            yield return null;
            Assert.AreEqual(GameState.Dead, gameState.Current);

            float timeout = 5f;
            while (!screen.IsRetryAvailable && timeout > 0f)
            {
                timeout -= Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.IsTrue(screen.IsRetryAvailable, "Le bouton « Reprendre » doit apparaître.");
            screen.GetComponentInChildren<UnityEngine.UI.Button>().onClick.Invoke();
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();

            Assert.AreEqual(GameState.Playing, gameState.Current, "Reprendre doit repasser en Playing.");
            Assert.IsFalse(_health.IsDead);
            Assert.AreEqual(system.SavedHealth, _health.Current, 0.001f, "Reprendre restaure les PV.");
            Assert.Less(Vector3.Distance(system.SavedPosition, _player.transform.position), 0.1f,
                "Reprendre ramène au point de contrôle.");
            Assert.Less(anomaly.TimeInside(_health), 0f, "Le joueur repris n'est plus dans l'anomalie.");
            Assert.AreEqual(walk, _motor.CurrentMaxSpeed, 0.001f, "Le ralentissement cesse à la reprise.");
        }

        // ---------- Chemin sûr ----------

        [UnityTest]
        public IEnumerator SafePath_IsVerified_AndWalkableToExit()
        {
            var path = Object.FindAnyObjectByType<SafePath>();
            var exit = Object.FindAnyObjectByType<LevelExit>();
            Assert.IsNotNull(path, "SafePath absent d'AnomalyField.");
            Assert.IsNotNull(exit, "LevelExit absent d'AnomalyField.");
            Assert.GreaterOrEqual(path.PointCount, 2);
            Assert.IsNull(path.Verify(out Vector3 at), $"Une anomalie touche le chemin en {at}.");
            Assert.IsTrue(path.IsVerified);

            for (int i = 0; i + 1 < path.PointCount; i++)
            {
                Vector3 a = path.Point(i), b = path.Point(i + 1);
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / WalkStep));
                for (int s = 1; s <= steps; s++)
                {
                    Teleport(Vector3.Lerp(a, b, s / (float)steps));
                    yield return new WaitForFixedUpdate();
                    Assert.AreEqual(_health.Max, _health.Current, $"Dégâts sur le chemin sûr vers {_player.transform.position}.");
                    foreach (var anomaly in AnomalyRegistry.All)
                        foreach (var body in anomaly.Bodies)
                            Assert.AreNotSame(_health, body, $"{anomaly.name} touche le chemin sûr.");
                }
            }

            yield return new WaitForFixedUpdate();
            Assert.IsTrue(exit.IsReached, "La fin du chemin sûr doit atteindre la sortie.");
        }

        [UnityTest]
        public IEnumerator AngelHair_FilamentsStayOutOfSafePath()
        {
            yield return null; // filaments générés au Start
            var path = Object.FindAnyObjectByType<SafePath>();
            Assert.IsNotNull(path, "SafePath absent d'AnomalyField.");
            var anomalies = Object.FindObjectsByType<AngelHairAnomaly>();
            Assert.IsNotEmpty(anomalies, "Aucun AngelHairAnomaly dans AnomalyField.");
            float radius = path.Width * 0.5f;

            foreach (var anomaly in anomalies)
            {
                Assert.Greater(anomaly.FilamentCount, 0, $"{anomaly.name} n'a pas généré de filaments.");
                for (int i = 0; i < anomaly.FilamentCount; i++)
                    foreach (Vector3 p in anomaly.FilamentPoints(i))
                        for (int k = 0; k + 1 < path.PointCount; k++)
                        {
                            Vector3 a = path.Point(k), b = path.Point(k + 1);
                            Vector3 c = ClosestOnSegment(a, b, p);
                            float height = p.y - c.y;
                            if (height < 0.05f || height > 2f) continue;
                            float flat = new Vector2(p.x - c.x, p.z - c.z).magnitude;
                            Assert.Greater(flat, radius,
                                $"{anomaly.name} filament {i} en {p} dans la bande du chemin sûr (segment {k}, {flat:0.00} m).");
                        }
            }
        }

        // ---------- Artefacts ----------

        [UnityTest]
        public IEnumerator ArtifactSpawner_PlacesMatchingArtifacts_RiskyButReachable()
        {
            var spawner = Object.FindAnyObjectByType<ArtifactSpawner>();
            Assert.IsNotNull(spawner, "ArtifactSpawner absent d'AnomalyField (Tools/Harmont/Build Field).");
            Assert.Greater(spawner.Pairs.Count, 0, "Le champ doit contenir au moins un artefact.");

            foreach (var (anomaly, artifact) in spawner.Pairs)
            {
                Assert.IsNotNull(artifact.Artifact, $"{artifact.name} : WorldItem sans ArtifactData.");
                ArtifactOrigin expected = anomaly switch
                {
                    GravityAnomaly => ArtifactOrigin.Gravite,
                    WitchJellyAnomaly => ArtifactOrigin.Gelee,
                    _ => ArtifactOrigin.CheveuxDAnge
                };
                Assert.AreEqual(expected, artifact.Artifact.Origin, $"{artifact.name} : origine différente de {anomaly.name}.");

                Vector3 p = artifact.transform.position + Vector3.up * 0.25f;
                Assert.IsFalse(AnomalyRegistry.IsDangerous(p, 0.1f), $"{artifact.name} est dans un volume d'anomalie.");
                Assert.AreSame(anomaly, AnomalyRegistry.FindDangerous(p, spawner.EdgeDistance + 0.3f),
                    $"{artifact.name} doit border {anomaly.name}.");
            }

            // Même graine, mêmes emplacements.
            var before = new System.Collections.Generic.List<Vector3>();
            foreach (var pair in spawner.Pairs) before.Add(pair.artifact.transform.position);
            spawner.Spawn();
            yield return null;
            Assert.AreEqual(before.Count, spawner.Pairs.Count, "Le tirage doit être reproductible.");
            for (int i = 0; i < before.Count; i++)
                Assert.Less(Vector3.Distance(before[i], spawner.Pairs[i].artifact.transform.position), 0.01f);
        }

        /// <summary>La pose suit le chargement, un artefact par image ; une sauvegarde faite pendant la pose les a tous.</summary>
        [UnityTest]
        public IEnumerator ArtifactSpawner_SpreadsOverFrames_CaptureMeanwhileIsComplete()
        {
            var spawner = Object.FindAnyObjectByType<ArtifactSpawner>();
            int placed = spawner.transform.childCount; // sans passer par Spawned, qui terminerait la pose
            Assert.Greater(placed, 1, "La pose doit s'être terminée seule après le chargement.");
            Assert.AreEqual(placed, spawner.Spawned.Count, "La pose ne s'est pas terminée seule.");

            ArtifactSpawner captured = Copy(spawner), interrupted = Copy(spawner);
            yield return null;
            Assert.Less(captured.transform.childCount, placed, "Tout a été posé sur la première image.");
            ArtifactSpawnerState state = captured.CaptureState();
            Assert.AreEqual(placed, state.taken.Length, "Sauvegarde incomplète pendant la pose.");
            Assert.AreEqual(spawner.CaptureState().seed, state.seed);

            interrupted.gameObject.SetActive(false);
            yield return null;
            interrupted.gameObject.SetActive(true);
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(placed, interrupted.transform.childCount, "La pose doit reprendre après une désactivation.");
        }

        ArtifactSpawner Copy(ArtifactSpawner source)
        {
            ArtifactSpawner copy = Object.Instantiate(source, source.transform.parent);
            for (int i = copy.transform.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(copy.transform.GetChild(i).gameObject);
            return copy;
        }

        [UnityTest]
        public IEnumerator Artifact_UnderReticleFromItsSide_ShowsPromptAndIsPickedUp()
        {
            var spawner = Object.FindAnyObjectByType<ArtifactSpawner>();
            var interactor = _player.GetComponent<PlayerInteractor>();
            var inventory = _player.GetComponent<InventoryManager>();
            Assert.IsNotNull(inventory, "Joueur d'AnomalyField sans inventaire : rien ne peut être ramassé (Tools/Harmont/Build Field).");
            Assert.Greater(spawner.Pairs.Count, 0, "Le champ doit contenir au moins un artefact.");
            var (anomaly, artifact) = spawner.Pairs[0];
            var item = artifact.GetComponent<WorldItem>();

            // Le joueur se tient à 1,2 m de l'artefact, du côté opposé à l'anomalie, et le vise au réticule.
            Vector3 away = artifact.transform.position - Center(anomaly);
            away.y = 0f;
            Teleport(artifact.transform.position + away.normalized * 1.2f);
            yield return new WaitForSeconds(0.2f);
            Transform cameraTarget = _player.transform.Find("CameraTarget");
            Camera camera = _player.GetComponentInChildren<Camera>();
            Vector3 center = artifact.GetComponent<Collider>().bounds.center;
            for (int i = 0; i < 20; i++)
            {
                cameraTarget.rotation = Quaternion.LookRotation(center - camera.transform.position);
                yield return null;
            }

            Assert.AreSame(item, interactor.Current as WorldItem, $"{artifact.name} sous le réticule : « Ramasser » attendu.");
            StringAssert.Contains(artifact.Artifact.DisplayName, item.Prompt);
            ArtifactData data = artifact.Artifact;
            interactor.Current.Interact(_player);
            yield return null;
            Assert.AreEqual(1, inventory.Count(data), "L'artefact doit être dans l'inventaire.");
            Assert.IsTrue(artifact == null, "L'artefact ramassé quitte le sol.");

            // Porté depuis le menu de l'inventaire du HUD : le poids maximal affiché suit le bonus de l'artefact.
            var ui = Object.FindAnyObjectByType<InventoryUI>(FindObjectsInactive.Include);
            Assert.IsNotNull(ui, "InventoryUI absente d'AnomalyField.");
            int slot = -1;
            foreach (var s in inventory.Stacks) if (s.Item == data) slot = s.Slot;
            Assert.IsTrue(ui.OpenItemMenu(slot));
            Assert.IsTrue(ui.ChooseAction(ItemAction.Equip));
            yield return null;
            float max = inventory.MaxWeightKg;
            Assert.AreEqual(inventory.Config.maxWeightKg + data.WornEffect.carryWeightBonusKg, max, 1e-4f);
            StringAssert.EndsWith($"/ {max:0.0} kg", ui.WeightText, "Le poids maximal affiché doit inclure le bonus porté.");
        }

        [UnityTest]
        public IEnumerator Retry_RestoresWornArtifact_RepulsorCharges_AndTakenArtifacts()
        {
#if UNITY_EDITOR
            var system = Object.FindAnyObjectByType<CheckpointSystem>();
            var checkpoint = Object.FindAnyObjectByType<Checkpoint>();
            var spawner = Object.FindAnyObjectByType<ArtifactSpawner>();
            var inventory = _player.GetComponent<InventoryManager>();
            Assert.IsNotNull(inventory, "Joueur d'AnomalyField sans inventaire (Tools/Harmont/Build Field).");
            var equip = _player.GetComponent<ArtifactEquip>();
            var repulsor = _player.GetComponent<ArtifactRepulsor>();
            Assert.IsNotNull(system, "CheckpointSystem absent d'AnomalyField.");
            Assert.IsNotNull(checkpoint, "Checkpoint absent d'AnomalyField.");
            Assert.IsNotNull(equip, "ArtifactEquip absent du joueur.");
            Assert.IsNotNull(repulsor, "ArtifactRepulsor absent du joueur.");
            Assert.GreaterOrEqual(spawner.Spawned.Count, 2, "Il faut au moins deux artefacts posés.");
            var eclat = UnityEditor.AssetDatabase.LoadAssetAtPath<ArtifactData>(
                "Assets/_Project/ScriptableObjects/Items/Artifact_Eclat.asset");
            Assert.IsNotNull(eclat, "Artifact_Eclat introuvable (Tools/Harmont/Build Items).");

            // Avant le point de contrôle : premier artefact pris et porté, Éclat déchargé une fois.
            ArtifactPickup first = spawner.Spawned[0], second = spawner.Spawned[1];
            ArtifactData firstData = first.Artifact, secondData = second.Artifact;
            Vector3 secondPosition = second.transform.position;
            Assert.AreEqual(PickupResult.PickedUp, first.GetComponent<WorldItem>().TryPickup(inventory));
            Assert.IsTrue(inventory.TryAdd(eclat));
            Assert.IsTrue(equip.Equip(firstData));
            Assert.IsTrue(repulsor.Discharge(eclat));
            int chargesAtSave = repulsor.ChargesLeft(eclat);
            int secondCountAtSave = inventory.Count(secondData);
            yield return null;
            system.Reach(checkpoint);
            Assert.AreSame(firstData, system.SavedWorn);
            Assert.AreEqual(chargesAtSave, system.SavedChargesLeft(eclat));

            // Après : second artefact pris, Éclat porté et déchargé, puis mort.
            Assert.AreEqual(PickupResult.PickedUp, second.GetComponent<WorldItem>().TryPickup(inventory));
            Assert.IsTrue(equip.Equip(eclat));
            Assert.IsTrue(repulsor.DischargeWorn());
            yield return null;
            Assert.IsTrue(spawner.Spawned[1] == null, "Le second artefact doit être ramassé.");
            _health.TakeDamage(new DamageInfo(_health.Max, DamageType.Physical));
            yield return null;
            Assert.IsTrue(_health.IsDead);

            EventBus.Publish(new RetryRequested());
            yield return null;

            Assert.IsFalse(_health.IsDead);
            Assert.AreSame(firstData, equip.Worn, "Reprendre remet l'artefact porté au point de contrôle.");
            Assert.AreEqual(chargesAtSave, repulsor.ChargesLeft(eclat), "Reprendre rend les charges du point de contrôle.");
            Assert.AreEqual(secondCountAtSave, inventory.Count(secondData), "L'artefact pris après n'est plus dans l'inventaire.");
            Assert.IsTrue(spawner.Spawned[0] == null, "L'artefact pris avant le point de contrôle reste pris.");
            Assert.IsTrue(spawner.Spawned[1] != null, "L'artefact pris après le point de contrôle réapparaît.");
            Assert.Less(Vector3.Distance(secondPosition, spawner.Spawned[1].transform.position), 0.01f);
            Assert.AreSame(secondData, spawner.Spawned[1].Artifact);
#else
            Assert.Ignore("Chargement d'asset réservé à l'éditeur.");
            yield break;
#endif
        }

        // ---------- Aides ----------

        static T First<T>() where T : AnomalyBase
        {
            var anomaly = Object.FindAnyObjectByType<T>();
            Assert.IsNotNull(anomaly, $"Aucune {typeof(T).Name} dans AnomalyField.");
            return anomaly;
        }

        static Vector3 Center(AnomalyBase anomaly)
        {
            Vector3 c = anomaly.GetComponent<BoxCollider>().bounds.center;
            return new Vector3(c.x, anomaly.transform.position.y, c.z);
        }

        /// <summary>Point du segment [a, b] le plus proche de p dans le plan horizontal (hauteur interpolée).</summary>
        static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 p)
        {
            Vector2 ab = new(b.x - a.x, b.z - a.z), ap = new(p.x - a.x, p.z - a.z);
            float t = Mathf.Clamp01(Vector2.Dot(ap, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            return Vector3.Lerp(a, b, t);
        }

        BoltProjectile DropBoltInto(AnomalyBase anomaly)
        {
            Vector3 c = anomaly.GetComponent<BoxCollider>().bounds.center;
            BoltProjectile bolt = _pool.Launch(c, Quaternion.identity, Vector3.down * 2f);
            Assert.IsNotNull(bolt, "Le pool doit fournir un boulon.");
            return bolt;
        }

        IEnumerator MoveTo(Vector3 position)
        {
            Teleport(position);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
        }

        void Teleport(Vector3 position)
        {
            _cc.enabled = false;
            _player.transform.SetPositionAndRotation(position, Quaternion.identity);
            _cc.enabled = true;
            Physics.SyncTransforms();
        }

        static IEnumerator WaitUntil(System.Func<bool> condition, float timeout)
        {
            while (!condition() && timeout > 0f)
            {
                timeout -= Time.deltaTime;
                yield return null;
            }
        }
    }
}

#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Harmont.Anomalies;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Player;
using Harmont.Quests;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Harmont.Tests
{
    /// <summary>
    /// Première heure de bout en bout, jouée au clavier et sans téléportation : contrat pris au bar, décharge, campement,
    /// indice, carnet dans sa gravité, extraction, carnet rendu. Le joueur suit un chemin qui évite les anomalies et
    /// court dès qu'il le peut ; la durée de chaque étape et ce qu'il voit des Visiteurs sont écrits dans la console.
    /// Les points d'apparition des deux scènes sont au sol, dégagés, sur la NavMesh et hors des anomalies.
    /// </summary>
    public sealed class FirstHourLoopPlayModeTests
    {
        const string BarPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";
        const string DumpPath = "Assets/_Project/Scenes/S1_IndustrialDump.unity";
        const string QuestPath = "Assets/_Project/ScriptableObjects/Quests/Q_Main_Act1.asset";
        const string LogItemPath = "Assets/_Project/ScriptableObjects/Items/Item_KowalskiLog.asset";
        const string Act2Flag = "Act2Unlocked";
        const string BarSpawnId = "Spawn_Player_Dump";
        const string DumpSpawnId = "S1_Entrance";
        const string HostilePrefix = "Spawn_Hostile_";
        const int Reward = 300;
        const string GateVisitor = "Visitor_VisitorEncounter_Gate";
        const string WestVisitor = "Visitor_VisitorEncounter_West";
        const float MinSight = 1f; // vue minimale d'un Visiteur, en courant

        const float WalkTimeout = 60f;
        const float TransitionTimeout = 20f;
        const float CellSize = 0.15f;
        const float SafeRadius = 0.75f;
        const float DangerCost = 200f;
        const float SnapTolerance = 0.05f;
        const float CornerReach = 0.3f;
        const float StuckDelay = 1f;
        const float BodyClearance = 0.33f;   // gardée aux PNJ et objets, absents de la NavMesh
        const float FenceDistance = 1.5f;      // derrière le Receleur, côté allée
        const float LogSafeDistance = 2.4f;    // hors de la gravité
        const float BodyRadius = 0.3f;
        const float BodyHeight = 1.8f;
        const float HostileMinDistance = 8f;   // de l'arrivée du joueur

        static readonly Vector3 TentStand = new(-18f, 0f, 24.6f);
        static readonly Vector3 LampRoute = new(-1f, 0f, 7f); // entre les deux lampadaires repères, avant la grille
        /// <summary>Des deux côtés de la gravité du carnet, puis le long du mur : tous mènent au passage ouest.</summary>
        static readonly Vector3[] WestStarts = { new(-20f, 0f, 5f), new(-25.2f, 0f, 4f), new(-15f, 0f, 12f) };

        Keyboard _keyboard;
        PlayerHealth _player;
        Transform _view;
        QuestData _quest;
        readonly StringBuilder _report = new();
        float _legStart;
        readonly Dictionary<string, (float seconds, float nearest)> _seen = new();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            QuestManager.Clear();
            DialogueFlags.Clear();
            NoteArchive.Clear();
            _report.Clear();
            _seen.Clear();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _quest = AssetDatabase.LoadAssetAtPath<QuestData>(QuestPath);
            Assert.IsNotNull(_quest, "Q_Main_Act1 absente.");
            yield break;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            InputSystem.RemoveDevice(_keyboard);
            while (SceneTransitionManager.IsTransitioning) yield return null;
            PersistentRoot.Clear();
            QuestManager.Clear();
            DialogueFlags.Clear();
            NoteArchive.Clear();
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("FirstHourTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator Contract_Log_Return_PlayedOnFoot()
        {
            yield return LoadScene(BarPath);
            int money = _player.GetComponent<PlayerWallet>().Balance;
            float start = _legStart = Time.time;

            // Contrat.
            yield return TalkToFence("Contrat", "J'accepte.");
            AssertStep("campement");
            EndLeg("Entrée du bar, contrat");

            Transform back = FindSpawn(BarSpawnId);
            yield return WalkTo(back.position);
            SceneExit door = FindExit("S1_IndustrialDump");
            yield return AimAt(door);
            yield return Press(Key.F);
            yield return Arrive(DumpPath, DumpSpawnId);
            EndLeg("Table, porte de la décharge, chargement");

            // Décharge : campement, indice, carnet.
            var clue = GameObject.Find("Note_S1_Camp_1_Tente").GetComponent<ReadableNote>();
            yield return WalkTo(LampRoute); // passage du centre ; celui de l'ouest : WestPassage_PlaysSecondEncounter_Once
            yield return WalkTo(TentStand);
            AssertStep("indice");
            EndLeg("Arrivée, tente du campement");
            yield return AimAt(clue);
            yield return Press(Key.F);
            AssertStep("carnet");
            yield return Press(Key.Escape);
            float health = _player.Current;
            yield return TakeLog();
            AssertStep("retour");
            EndLeg("Indice, carnet pris");
            _report.AppendLine($"  PV perdus dans la gravité : {health - _player.Current:0.0}");

            // Retour.
            SceneExit exit = FindExit("Hub_BarBorscht");
            yield return WalkTo(exit.transform.position, () => SceneTransitionManager.IsTransitioning);
            yield return Arrive(BarPath, BarSpawnId);
            EndLeg("Carcasses, extraction, chargement");

            yield return TalkToFence("Contrat", "Campement vide. Voilà son carnet.");
            Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(_quest));
            Assert.IsTrue(DialogueFlags.IsSet(Act2Flag), "Rendre le carnet ouvre l'acte 2.");
            Assert.AreEqual(money + Reward, _player.GetComponent<PlayerWallet>().Balance);
            var log = AssetDatabase.LoadAssetAtPath<ItemData>(LogItemPath);
            Assert.AreEqual(0, _player.GetComponent<InventoryManager>().Count(log), "Le carnet est remis au Receleur.");
            EndLeg("Porte, carnet rendu");

            foreach (var (name, sight) in _seen)
                _report.AppendLine($"  {name} : visible {sight.seconds:0.0} s, au plus près à {sight.nearest:0.0} m");
            Debug.Log($"[FirstHour] Boucle jouée en {Time.time - start:0} s, sans lecture ni détour :\n{_report}");
            Assert.AreEqual(2, _seen.Count, "Les deux rencontres du Visiteur doivent se jouer sur le trajet.");
        }


        /// <summary>Par l'ouest, la seconde rencontre se joue aussi, en vue du joueur, puis plus jamais, même par la grille.</summary>
        [UnityTest]
        public IEnumerator WestPassage_PlaysSecondEncounter_Once([ValueSource(nameof(WestStarts))] Vector3 start)
        {
            yield return LoadScene(DumpPath);
            var controller = _player.GetComponent<CharacterController>();
            controller.enabled = false;
            _player.transform.SetPositionAndRotation(start, Quaternion.identity);
            controller.enabled = true;
            Physics.SyncTransforms();
            yield return new WaitForSeconds(0.3f);
            yield return WalkTo(TentStand);
            Assert.IsTrue(_seen.TryGetValue(WestVisitor, out var sight), $"Aucun Visiteur au passage ouest ; vus : {string.Join(", ", _seen.Keys)}.\n{_report}");
            Assert.Greater(sight.seconds, MinSight, $"Visiteur trop peu visible (au plus près à {sight.nearest:0.0} m).");
            Debug.Log($"[FirstHour] Passage ouest depuis {start} : visible {sight.seconds:0.0} s, au plus près à {sight.nearest:0.0} m");

            Assert.IsNull(GameObject.Find("VisitorEncounter_West"), "La rencontre peut se rejouer.");
            Assert.IsNull(GameObject.Find("VisitorEncounter_Gate"), "La variante de la grille reste à jouer.");
            yield return WalkTo(LampRoute);
            Assert.IsFalse(_seen.ContainsKey(GateVisitor), "Les deux variantes se jouent.");
        }

        [UnityTest]
        public IEnumerator SpawnPoints_AreGroundedClearAndSafe([Values(BarPath, DumpPath)] string path)
        {
            yield return LoadScene(path);
            Transform spawns = GameObject.Find("SpawnPoints").transform;
            Assert.Greater(spawns.childCount, 0);
            int environment = LayerMask.GetMask("Environment");
            Vector3 low = Vector3.up * (BodyRadius + 0.05f), high = Vector3.up * (BodyHeight - BodyRadius);
            foreach (Transform spawn in spawns)
            {
                Vector3 p = spawn.position;
                Assert.IsTrue(Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out RaycastHit ground, 1f, environment,
                    QueryTriggerInteraction.Ignore), $"{spawn.name} : aucun sol.");
                Assert.AreEqual(p.y, ground.point.y, 0.05f, $"{spawn.name} n'est pas au sol.");
                Assert.IsFalse(Physics.CheckCapsule(p + low, p + high, BodyRadius, environment, QueryTriggerInteraction.Ignore),
                    $"{spawn.name} obstrué.");
                Assert.IsTrue(NavMesh.SamplePosition(p, out _, 0.3f, NavMesh.AllAreas), $"{spawn.name} hors de la NavMesh.");
                Assert.IsFalse(AnomalyRegistry.IsDangerous(p + Vector3.up * SafeRadius, SafeRadius), $"{spawn.name} dans une anomalie.");
                if (!spawn.name.StartsWith(HostilePrefix)) continue;
                Assert.Greater(Vector3.Distance(p, FindSpawn(DumpSpawnId).position), HostileMinDistance,
                    $"{spawn.name} trop près de l'arrivée.");
            }
        }

        // --- Étapes -------------------------------------------------------------------------------

        IEnumerator TalkToFence(params string[] choices)
        {
            var fence = GameObject.Find("Receleur").GetComponent<DialogueNPC>();
            var dialogue = Object.FindAnyObjectByType<DialogueManager>();
            yield return WalkTo(fence.transform.position - fence.transform.forward * FenceDistance);
            yield return AimAt(fence);
            yield return Press(Key.F);
            Assert.IsTrue(dialogue.IsOpen, "Dialogue du Receleur non ouvert.");
            foreach (string text in choices)
            {
                dialogue.Advance();
                int index = -1;
                for (int i = 0; i < dialogue.Choices.Count; i++)
                    if (dialogue.Choices[i].GetComponentInChildren<UnityEngine.UI.Text>().text == text) index = i;
                Assert.GreaterOrEqual(index, 0, $"Réponse « {text} » absente.");
                dialogue.Choose(index);
            }
            dialogue.Advance(); // complète la dernière réplique
            dialogue.Advance();
            Assert.IsFalse(dialogue.IsOpen, "Le dialogue doit finir.");
            yield return new WaitForSeconds(0.2f);
        }

        /// <summary>Entre dans la gravité en visant le carnet, le prend dès qu'il est à portée et ressort en courant.</summary>
        IEnumerator TakeLog()
        {
            var log = GameObject.Find("WorldItem_KowalskiLog").GetComponent<WorldItem>();
            ItemData item = log.Item;
            var interactor = _player.GetComponent<PlayerInteractor>();
            Vector3 center = log.GetComponent<Collider>().bounds.center;
            Vector3 side = Vector3.ProjectOnPlane(TentStand - center, Vector3.up).normalized;
            yield return WalkTo(log.transform.position + side * LogSafeDistance);

            float waited = 0f;
            while (!ReferenceEquals(interactor.Current, log) && (waited += Time.deltaTime) < 5f)
            {
                LookAt(center);
                // Le regard se pose d'abord sur le carnet, hors de l'anomalie.
                if (waited > 0.7f) Hold(Key.W);
                yield return null;
            }
            Assert.AreSame(log, interactor.Current, "Carnet jamais à portée.");
            yield return Press(Key.F);
            Assert.AreEqual(1, _player.GetComponent<InventoryManager>().Count(item), "Carnet non pris.");
            yield return WalkTo(center + side * LogSafeDistance);
            Assert.IsFalse(_player.IsDead, "Le joueur meurt en prenant le carnet.");
        }

        IEnumerator Arrive(string path, string spawnId)
        {
            float waited = 0f;
            while (!SceneTransitionManager.IsTransitioning && (waited += Time.unscaledDeltaTime) < 2f) yield return null;
            Assert.IsTrue(SceneTransitionManager.IsTransitioning, "Aucun passage lancé.");
            Hold();
            for (waited = 0f; SceneTransitionManager.IsTransitioning && waited < TransitionTimeout; waited += Time.unscaledDeltaTime)
                yield return null;
            Assert.IsFalse(SceneTransitionManager.IsTransitioning, "Passage non terminé à temps.");
            Assert.AreEqual(path, SceneManager.GetActiveScene().path);
            yield return new WaitForSeconds(0.3f);
            Assert.Less(Vector3.Distance(_player.transform.position, FindSpawn(spawnId).position), 0.3f, $"Position à {spawnId}.");
        }

        IEnumerator LoadScene(string path)
        {
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{path} introuvable (Tools/Harmont/Build Hub, Build Sector 1).");
            while (!load.isDone) yield return null;
            yield return new WaitForSeconds(0.3f);
            _player = Object.FindAnyObjectByType<PlayerHealth>();
            _player.GetComponent<PlayerCameraController>().enabled = false; // le regard est piloté par le test
            _view = _player.transform.Find("CameraTarget");
        }

        void AssertStep(string id)
        {
            Assert.AreEqual(QuestStatus.Active, QuestManager.GetStatus(_quest));
            Assert.AreEqual(id, QuestManager.GetCurrentStep(_quest)?.id);
        }

        void EndLeg(string name)
        {
            _report.AppendLine($"  {name} : {Time.time - _legStart:0} s");
            _legStart = Time.time;
        }

        static Transform FindSpawn(string id)
        {
            SpawnPoint spawn = SpawnPoint.Find(SceneManager.GetActiveScene(), id);
            Assert.IsNotNull(spawn, $"SpawnPoint « {id} » absent.");
            return spawn.transform;
        }

        static SceneExit FindExit(string scene)
        {
            SceneExit found = Array.Find(Object.FindObjectsByType<SceneExit>(), e => e.TargetScene == scene);
            Assert.IsNotNull(found, $"Aucune sortie vers {scene}.");
            return found;
        }

        // --- Commandes ----------------------------------------------------------------------------

        void Hold(params Key[] keys) => InputSystem.QueueStateEvent(_keyboard, new KeyboardState(keys));

        IEnumerator Press(Key key)
        {
            Hold(key);
            yield return null;
            yield return null;
            Hold();
            yield return null;
            yield return null;
        }

        void LookAt(Vector3 target) => _view.rotation = Quaternion.LookRotation(target - Camera.main.transform.position);

        IEnumerator AimAt(Component target)
        {
            var interactor = _player.GetComponent<PlayerInteractor>();
            Hold();
            float waited = 0f;
            // Un temps minimal : la caméra glisse, la cible visée en passant ne tient pas.
            while ((waited < 0.7f || !ReferenceEquals(interactor.Current, target)) && (waited += Time.deltaTime) < 4f)
            {
                LookAt(target.GetComponentInChildren<Collider>().bounds.center);
                yield return null;
            }
            Assert.AreSame(target, interactor.Current, $"{target.name} non visé depuis {_player.transform.position}.");
        }

        /// <summary>
        /// Mène le joueur au but en tenant Avancer et Courir, le regard vers le prochain coude. Bloqué (grille refermée),
        /// il cherche un autre chemin.
        /// </summary>
        IEnumerator WalkTo(Vector3 goal, Func<bool> until = null)
        {
            Transform body = _player.transform;
            List<Vector3> path = FindPath(body.position, goal);
            int next = 0;
            Vector3 lastPosition = body.position;
            float lastMove = Time.time, end = Time.time + WalkTimeout;
            while (until == null || !until())
            {
                Assert.Less(Time.time, end, $"{goal} non atteint, joueur en {body.position}, prochain coude {path[Mathf.Min(next, path.Count - 1)]}, contre {string.Join(", ", Array.ConvertAll(Physics.OverlapSphere(body.position + Vector3.up * 0.5f, 0.6f, ~0, QueryTriggerInteraction.Ignore), c => c.transform.root.name + "/" + c.name))}.\n{_report}");
                Assert.IsFalse(_player.IsDead, $"Joueur mort en {body.position}.");
                while (next < path.Count && Flat(path[next] - body.position).magnitude < CornerReach) next++;
                if (next >= path.Count)
                {
                    if (until == null) break;
                    yield return null;
                    continue;
                }

                if (Flat(body.position - lastPosition).magnitude > 0.3f)
                {
                    lastPosition = body.position;
                    lastMove = Time.time;
                }
                else if (Time.time - lastMove > StuckDelay)
                {
                    _report.AppendLine($"  chemin refait en ({body.position.x:0.0}, {body.position.z:0.0})");
                    path = FindPath(body.position, goal);
                    next = 0;
                    lastMove = Time.time;
                }

                _view.rotation = Quaternion.LookRotation(Flat(path[next] - body.position));
                Hold(Key.W, Key.LeftShift);
                WatchVisitors();
                yield return null;
            }
            Hold();
            yield return null;
        }

        /// <summary>Compte le temps où un Visiteur scripté est dans le champ, sans mur devant (brouillard ignoré).</summary>
        void WatchVisitors()
        {
            foreach (string name in new[] { "Visitor_VisitorEncounter_Yard", GateVisitor, WestVisitor })
            {
                GameObject visitor = GameObject.Find(name);
                if (visitor == null) continue;
                if (!_seen.TryGetValue(name, out var sight)) sight = (0f, float.MaxValue);
                Vector3 head = visitor.transform.position + Vector3.up * 1.2f;
                Camera camera = Camera.main;
                Vector3 screen = camera.WorldToViewportPoint(head);
                bool visible = screen.z > 0f && screen.x is > 0f and < 1f && screen.y is > 0f and < 1f
                    && !Physics.Linecast(camera.transform.position, head, LayerMask.GetMask("Environment"), QueryTriggerInteraction.Ignore);
                _seen[name] = (sight.seconds + (visible ? Time.deltaTime : 0f),
                    Mathf.Min(sight.nearest, Vector3.Distance(_player.transform.position, visitor.transform.position)));
            }
        }

        // --- Chemin -------------------------------------------------------------------------------

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

        /// <summary>
        /// Chemin sur la NavMesh, case par case, qui n'approche une anomalie que si c'est inévitable (départ dans l'une
        /// d'elles), réduit à ses coudes.
        /// </summary>
        List<Vector3> FindPath(Vector3 from, Vector3 goal)
        {
            from = Flat(from);
            goal = Flat(goal);
            var cost = new Dictionary<Vector2Int, float> { [Vector2Int.zero] = 0f };
            var parent = new Dictionary<Vector2Int, Vector2Int>();
            var closed = new HashSet<Vector2Int>();
            var ground = new Dictionary<Vector2Int, (bool open, bool safe)> { [Vector2Int.zero] = (true, true) };
            var open = new SortedSet<(float priority, int x, int y)> { (0f, 0, 0) };
            Vector3 At(Vector2Int c) => from + new Vector3(c.x, 0f, c.y) * CellSize;

            while (open.Count > 0)
            {
                var top = open.Min;
                open.Remove(top);
                var cell = new Vector2Int(top.x, top.y);
                if (!closed.Add(cell)) continue;
                if ((At(cell) - goal).magnitude <= CellSize)
                {
                    var cells = new List<Vector3> { goal };
                    for (Vector2Int c = cell; c != Vector2Int.zero; c = parent[c]) cells.Add(At(c));
                    cells.Add(from);
                    cells.Reverse();
                    return Corners(cells);
                }
                for (int x = -1; x <= 1; x++)
                    for (int y = -1; y <= 1; y++)
                    {
                        if (x == 0 && y == 0) continue;
                        var next = new Vector2Int(cell.x + x, cell.y + y);
                        if (closed.Contains(next)) continue;
                        if (!ground.TryGetValue(next, out var state))
                        {
                            Vector3 p = At(next);
                            bool walkable = NavMesh.SamplePosition(p, out NavMeshHit hit, 0.5f, NavMesh.AllAreas)
                                && Flat(hit.position - p).magnitude <= SnapTolerance && !IsBlocked(p);
                            ground[next] = state = (walkable, walkable && IsSafe(p));
                        }
                        if (!state.open) continue;
                        float reached = cost[cell] + new Vector2(x, y).magnitude * CellSize + (state.safe ? 0f : DangerCost * CellSize);
                        if (cost.TryGetValue(next, out float known) && known <= reached) continue;
                        cost[next] = reached;
                        parent[next] = cell;
                        open.Add((reached + (At(next) - goal).magnitude, next.x, next.y));
                    }
            }
            Assert.Fail($"Aucun chemin de {from} à {goal}.");
            return null;
        }

        List<Vector3> Corners(List<Vector3> cells)
        {
            var corners = new List<Vector3>();
            for (int i = 0; i < cells.Count - 1;)
            {
                int far = i + 1;
                for (int j = i + 2; j < cells.Count && IsClear(cells[i], cells[j]); j++) far = j;
                corners.Add(cells[far]);
                i = far;
            }
            return corners;
        }

        bool IsClear(Vector3 from, Vector3 to)
        {
            if (!NavMesh.SamplePosition(from, out NavMeshHit start, 0.5f, NavMesh.AllAreas)
                || NavMesh.Raycast(start.position, to, out _, NavMesh.AllAreas)) return false;
            int steps = Mathf.CeilToInt((to - from).magnitude / CellSize);
            for (int i = 1; i <= steps; i++)
                {
                Vector3 p = Vector3.Lerp(from, to, i / (float)steps);
                if (!IsSafe(p) || IsBlocked(p)) return false;
            }
            return true;
        }

        /// <summary>Un PNJ, une caisse ou la grille occupe la place : la NavMesh cuite ne les connaît pas.</summary>
        bool IsBlocked(Vector3 p)
        {
            Collider[] near = Physics.OverlapCapsule(p + Vector3.up * (0.3f + BodyClearance), p + Vector3.up * (BodyHeight - BodyClearance),
                BodyClearance, ~LayerMask.GetMask("Environment"), QueryTriggerInteraction.Ignore);
            return Array.Exists(near, c => !c.transform.IsChildOf(_player.transform));
        }

        static bool IsSafe(Vector3 p) => !AnomalyRegistry.IsDangerous(p + Vector3.up * SafeRadius, SafeRadius);
    }
}
#endif

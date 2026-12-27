using System.Collections;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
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
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Habitués de Hub_BarBorscht : le Barman, visé par-dessus le comptoir, ouvre Dial_Barman ; le Receleur et
    /// Tomas, abordés depuis l'allée, ouvrent Dial_Fence et Dial_Tomas ; Irina, au bout du comptoir, Dial_Irina. Les trois clients
    /// répondent selon la morale, réglée au curseur de l'overlay F1. Chaque choix de chaque réplique est pris dans
    /// la fenêtre et mène à sa réplique ou à la fin, sans impasse.
    /// </summary>
    public sealed class BarPatronsPlayModeTests
    {
        const string BarPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";
        const float CounterDistance = 2.1f; // du Barman au joueur debout derrière les tabourets
        const float InFrontOfBarman = 0f;
        const float AisleDistance = -1.5f; // les attablés font face à leur table : le joueur arrive dans son dos
        const float CounterPatronDistance = -0.9f; // client du comptoir : abordé de biais, un attablé est juste derrière lui
        const float CounterPatronSide = 0.8f;
        const int AimSteps = 4;
        const float DoorWalkTimeout = 9f; // 7,5 m au plus à 1,6 m/s, plus les contours
        /// <summary>Départs (x, z) : de l'allée, puis au ras des tabourets sur toute la rangée.</summary>
        static readonly Vector2[] AisleStarts = { new(0.9f, 0.4f), new(0.9f, 0f), new(0.9f, -0.3f), new(0.9f, -0.6f), new(2.4f, -0.85f), new(3.6f, -0.85f) };

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(BarPath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{BarPath} introuvable (Tools/Harmont/Build Hub).");
            while (!load.isDone) yield return null;
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
#endif
            yield return new WaitForSeconds(0.3f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            PersistentRoot.Clear();
            QuestManager.Clear();
            DialogueFlags.Clear();
            Scene loaded = SceneManager.GetActiveScene();
            Scene empty = SceneManager.CreateScene("BarPatronsTests_Empty");
            SceneManager.SetActiveScene(empty);
            if (loaded.IsValid() && loaded.isLoaded)
            {
                AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
                while (unload != null && !unload.isDone) yield return null;
            }
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
        }

        [UnityTest]
        public IEnumerator Barman_TalksOverCounter_WithoutDeadChoice()
        {
            yield return TalkThrough("Barman", "Dial_Barman", CounterDistance, InFrontOfBarman, 8, 12);
        }

        [UnityTest]
        public IEnumerator Fence_TalksAtHisTable_TradeOpensShop_ClosingReturnsToGame()
        {
            yield return TalkThrough("Receleur", "Dial_Fence", AisleDistance, 0f, 5, 12);

            DialogueData dialogue = FindNpc("Receleur").SelectDialogue(Object.FindAnyObjectByType<PlayerHealth>().gameObject);
            DialogueChoice contract = System.Array.Find(dialogue.FirstLine.choices, c => c.text == "Contrat");
            Assert.IsNotNull(contract, "Option « Contrat » absente de l'accueil.");
            Assert.IsNotEmpty(dialogue.GetLine(contract.nextLineId)?.text, "Option « Contrat » sans réponse.");

            // Au clavier, deux fois de suite : la boutique se rouvre à chaque passage.
            DialogueNPC npc = FindNpc("Receleur");
            var player = Object.FindAnyObjectByType<PlayerHealth>().gameObject;
            var manager = Object.FindAnyObjectByType<DialogueManager>();
            var shopUI = Object.FindAnyObjectByType<ShopUI>();
            var gameState = Object.FindAnyObjectByType<GameStateController>();
            int trade = System.Array.FindIndex(dialogue.FirstLine.choices, c => c.text == "Commercer");
            Assert.GreaterOrEqual(trade, 0, "Option « Commercer » absente de l'accueil.");
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                for (int visit = 0; visit < 2; visit++)
                {
                    npc.Interact(player);
                    yield return null;
                    manager.Advance();
                    EventSystem.current.SetSelectedGameObject(manager.Choices[trade].gameObject);
                    yield return Press(keyboard, Key.Enter);
                    Assert.IsFalse(manager.IsOpen, "Le dialogue doit se refermer.");
                    Assert.IsTrue(shopUI.IsOpen, "« Commercer » n'ouvre pas la boutique.");
                    Assert.AreSame(npc.GetComponent<ShopManager>(), shopUI.Shop);
                    Assert.AreEqual(GameState.Shop, gameState.Current);
                    Assert.Greater(shopUI.Rows.Count, 0, "Rien en vente.");
                    Assert.IsEmpty(shopUI.MessageText, "L'appui sur « Commercer » ne doit rien acheter.");

                    yield return Press(keyboard, Key.Escape);
                    Assert.IsFalse(shopUI.IsOpen, "Échap doit fermer la boutique.");
                    Assert.IsFalse(manager.IsOpen, "Le dialogue ne doit pas se rouvrir.");
                    Assert.AreEqual(GameState.Playing, gameState.Current);
                    Assert.IsTrue(InputSystem.actions.FindActionMap("Player").enabled, "Contrôles non rendus.");
                    Assert.AreEqual(1f, Time.timeScale);
                }
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }
        }

        static IEnumerator Press(Keyboard keyboard, Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator Tomas_IntroducesHimself_AndStaysWaiting()
        {
            Vector3 place = FindNpc("Tomas").transform.position;

            yield return TalkThrough("Tomas", "Dial_Tomas", AisleDistance, 0f, 5, 12);

            DialogueNPC tomas = FindNpc("Tomas");
            Assert.Less(Vector3.Distance(place, tomas.transform.position), 0.01f, "Tomas doit attendre à sa table.");
            DialogueData dialogue = tomas.SelectDialogue(Object.FindAnyObjectByType<PlayerHealth>().gameObject);
            Assert.IsNotNull(dialogue, "Tomas doit rester abordable après l'échange.");
            Assert.AreEqual("Tomas", dialogue.speakerName);
            Assert.IsTrue(System.Array.Exists(dialogue.lines, l => l.text.Contains("Léna")), "Léna n'est jamais nommée.");
        }

        [UnityTest]
        public IEnumerator Irina_AimedAtCounter_WithoutDeadChoice()
        {
            yield return TalkThrough("Irina", "Dial_Irina", CounterPatronDistance, 0f, 5, 12);
        }

        [UnityTest]
        public IEnumerator Client_AnswersFollowMoral_SetInF1Overlay([Values("Client1", "Client2", "Client3")] string client)
        {
            DialogueNPC npc = FindNpc(client);
            bool atCounter = client == "Client2";
            yield return Approach(npc, atCounter ? CounterPatronDistance : AisleDistance, atCounter ? CounterPatronSide : 0f);

            var overlay = Object.FindAnyObjectByType<DebugOverlay>();
            Assert.IsNotNull(overlay, "Overlay de debug absent du HUD.");
            var slider = overlay.GetComponentInChildren<Slider>(true);
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.F1));
                yield return null;
                yield return null;
                Assert.IsTrue(slider.gameObject.activeInHierarchy, "F1 n'ouvre pas le curseur de morale.");

                slider.value = slider.maxValue;
                yield return PlayEveryChoice(npc, $"Dial_{client}_High", 3, 6);
                slider.value = 50f;
                yield return PlayEveryChoice(npc, $"Dial_{client}_Medium", 2, 3);
                slider.value = slider.minValue;
                yield return PlayEveryChoice(npc, $"Dial_{client}_Low", 1, 3);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }
        }

        /// <summary>De l'allée à la porte de derrière, droit devant en tenant Avancer : ni client ni tabouret n'arrête le joueur.</summary>
        [UnityTest]
        public IEnumerator StraightWalkToDumpDoor_IsNeverStuckAtCounter([ValueSource(nameof(AisleStarts))] Vector2 start)
        {
            var player = Object.FindAnyObjectByType<PlayerHealth>().gameObject;
            Vector3 door = GameObject.Find("Spawn_Player_Dump").transform.position;
            player.GetComponent<PlayerCameraController>().enabled = false; // le regard est piloté par le test
            Transform view = player.transform.Find("CameraTarget");
            var controller = player.GetComponent<CharacterController>();
            controller.enabled = false;
            player.transform.position = new Vector3(start.x, 0f, start.y);
            controller.enabled = true;
            Physics.SyncTransforms();

            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                Vector3 toDoor = door - player.transform.position;
                for (float waited = 0f; toDoor.magnitude > 0.5f; waited += Time.deltaTime)
                {
                    Assert.Less(waited, DoorWalkTimeout, $"Joueur coincé en {player.transform.position}.");
                    toDoor = Vector3.ProjectOnPlane(door - player.transform.position, Vector3.up);
                    view.rotation = Quaternion.LookRotation(toDoor);
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                    yield return null;
                }
            }
            finally
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.RemoveDevice(keyboard);
            }
        }

        static DialogueNPC FindNpc(string name)
        {
            var go = GameObject.Find(name);
            Assert.IsNotNull(go, $"{name} absent (Tools/Harmont/Build Hub).");
            return go.GetComponent<DialogueNPC>();
        }

        static IEnumerator TalkThrough(string npcName, string dialogueName, float distance, float side, int minLines, int maxLines)
        {
            DialogueNPC npc = FindNpc(npcName);
            yield return Approach(npc, distance, side);
            yield return PlayEveryChoice(npc, dialogueName, minLines, maxLines);
        }

        /// <summary>Place le joueur à <paramref name="distance"/> devant le PNJ (négatif : derrière) et le vise.</summary>
        static IEnumerator Approach(DialogueNPC npc, float distance, float side)
        {
            var player = Object.FindAnyObjectByType<PlayerHealth>().gameObject;
            Transform body = npc.transform;
            var controller = player.GetComponent<CharacterController>();
            controller.enabled = false;
            Vector3 position = body.position + body.forward * distance + Vector3.right * side;
            player.transform.SetPositionAndRotation(position, Quaternion.LookRotation(-Mathf.Sign(distance) * body.forward));
            controller.enabled = true;
            Physics.SyncTransforms();
            var view = player.GetComponent<PlayerCameraController>();
            for (int i = 0; i < AimSteps; i++)
            {
                // La caméra est décalée sur l'épaule : le réticule est ramené sur le PNJ par étapes.
                view.SnapBehindPlayer();
                yield return new WaitForSeconds(0.2f);
                Transform eye = Camera.main.transform;
                Vector3 toNpc = Vector3.ProjectOnPlane(body.position - eye.position, Vector3.up);
                Vector3 forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
                player.transform.Rotate(0f, Vector3.SignedAngle(forward, toNpc, Vector3.up), 0f);
            }
            Vector3 drift = player.transform.position - position;
            drift.y = 0f;
            Assert.Less(drift.magnitude, 0.1f, $"Le joueur doit tenir devant {npc.name}.");
            Assert.AreSame(npc, player.GetComponent<PlayerInteractor>().Current, $"{npc.name} non visé.");
        }

        /// <summary>Le PNJ ouvre ce dialogue ; chaque choix de chaque réplique y est pris.</summary>
        static IEnumerator PlayEveryChoice(DialogueNPC npc, string dialogueName, int minLines, int maxLines)
        {
            var player = Object.FindAnyObjectByType<PlayerHealth>().gameObject;
            var manager = Object.FindAnyObjectByType<DialogueManager>();
            DialogueData dialogue = npc.SelectDialogue(player);
            Assert.AreEqual(dialogueName, dialogue.name);
            Assert.That(dialogue.lines.Length, Is.InRange(minLines, maxLines));

            Dictionary<string, int[]> paths = PathsFromFirstLine(dialogue);
            foreach (DialogueLine line in dialogue.lines)
            {
                Assert.IsTrue(paths.ContainsKey(line.id), $"Réplique « {line.id} » jamais atteinte.");
                Assert.IsTrue(CanEnd(dialogue, line), $"Réplique « {line.id} » sans issue.");
                for (int i = 0; i < Mathf.Max(1, line.choices.Length); i++)
                {
                    // Un choix déjà pris a pu démarrer une quête, qui change le dialogue du PNJ.
                    QuestManager.Clear();
                    DialogueFlags.Clear();
                    npc.Interact(player);
                    Assert.IsTrue(manager.IsOpen, "Dialogue refusé.");
                    yield return null;
                    manager.Advance();
                    foreach (int step in paths[line.id])
                    {
                        manager.Choose(step);
                        manager.Advance();
                    }
                    Assert.AreSame(line, manager.CurrentLine);
                    Assert.AreEqual(line.choices.Length, manager.Choices.Count, $"Choix masqués à « {line.id} ».");

                    if (line.choices.Length == 0) manager.Advance();
                    else manager.Choose(i);
                    if (line.choices.Length == 0 || line.choices[i].EndsDialogue)
                    {
                        Assert.IsFalse(manager.IsOpen, $"« {line.id} » doit finir le dialogue.");
                        bool opensShop = line.choices.Length > 0 && DialogueEffect.OpensShop(line.choices[i].effects);
                        var shopUI = Object.FindAnyObjectByType<ShopUI>();
                        Assert.AreEqual(opensShop, shopUI.IsOpen, $"Boutique, à « {line.id} », choix {i}.");
                        if (opensShop) shopUI.Close();
                    }
                    else
                    {
                        Assert.AreEqual(line.choices[i].nextLineId, manager.CurrentLine.id);
                        Object.FindAnyObjectByType<GameStateController>().SetState(GameState.Playing); // interrompt
                    }
                    yield return null;
                    Assert.IsFalse(manager.IsOpen);
                }
            }
        }

        /// <summary>Suite de choix la plus courte de la première réplique à chacune de celles qu'on peut atteindre.</summary>
        static Dictionary<string, int[]> PathsFromFirstLine(DialogueData dialogue)
        {
            var paths = new Dictionary<string, int[]> { [dialogue.FirstLine.id] = new int[0] };
            var queue = new Queue<DialogueLine>();
            queue.Enqueue(dialogue.FirstLine);
            while (queue.Count > 0)
            {
                DialogueLine line = queue.Dequeue();
                for (int i = 0; i < line.choices.Length; i++)
                {
                    DialogueLine next = dialogue.GetLine(line.choices[i].nextLineId);
                    if (next == null || paths.ContainsKey(next.id)) continue;
                    paths[next.id] = new List<int>(paths[line.id]) { i }.ToArray();
                    queue.Enqueue(next);
                }
            }
            return paths;
        }

        static bool CanEnd(DialogueData dialogue, DialogueLine from)
        {
            var seen = new HashSet<string> { from.id };
            var queue = new Queue<DialogueLine>();
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                DialogueLine line = queue.Dequeue();
                if (line.choices.Length == 0) return true;
                foreach (DialogueChoice choice in line.choices)
                {
                    if (choice.EndsDialogue) return true;
                    if (seen.Add(choice.nextLineId)) queue.Enqueue(dialogue.GetLine(choice.nextLineId));
                }
            }
            return false;
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Player;
using Harmont.Quests;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Barman de Hub_BarBorscht : visé par-dessus le comptoir, il ouvre Dial_Barman ; chaque choix de chaque réplique
    /// est pris dans la fenêtre et mène à sa réplique ou à la fin, sans impasse.
    /// </summary>
    public sealed class BarmanPlayModeTests
    {
        const string BarPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";
        const float CounterDistance = 1.8f; // du Barman au joueur accoudé côté salle
        const float BetweenStools = -0.2f; // le tabouret voisin empêche de se tenir juste en face
        const int AimSteps = 4;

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
            Scene empty = SceneManager.CreateScene("BarmanTests_Empty");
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
            var player = Object.FindAnyObjectByType<PlayerHealth>().gameObject;
            var npc = Object.FindAnyObjectByType<DialogueNPC>();
            Assert.IsNotNull(npc, "Barman absent (Tools/Harmont/Build Hub).");

            Transform barman = npc.transform;
            var controller = player.GetComponent<CharacterController>();
            controller.enabled = false;
            Vector3 position = barman.position + barman.forward * CounterDistance + Vector3.right * BetweenStools;
            player.transform.SetPositionAndRotation(position, Quaternion.LookRotation(-barman.forward));
            controller.enabled = true;
            Physics.SyncTransforms();
            var view = player.GetComponent<PlayerCameraController>();
            for (int i = 0; i < AimSteps; i++)
            {
                // La caméra est décalée sur l'épaule : le réticule est ramené sur le Barman par étapes.
                view.SnapBehindPlayer();
                yield return new WaitForSeconds(0.2f);
                Transform eye = Camera.main.transform;
                Vector3 toBarman = Vector3.ProjectOnPlane(barman.position - eye.position, Vector3.up);
                Vector3 forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
                player.transform.Rotate(0f, Vector3.SignedAngle(forward, toBarman, Vector3.up), 0f);
            }
            Vector3 drift = player.transform.position - position;
            drift.y = 0f;
            Assert.Less(drift.magnitude, 0.1f, "Le joueur doit tenir devant le comptoir.");
            Assert.AreSame(npc, player.GetComponent<PlayerInteractor>().Current, "Barman non visé depuis le comptoir.");

            var manager = Object.FindAnyObjectByType<DialogueManager>();
            DialogueData dialogue = npc.SelectDialogue(player);
            Assert.AreEqual("Dial_Barman", dialogue.name);
            Assert.That(dialogue.lines.Length, Is.InRange(8, 12));

            Dictionary<string, int[]> paths = PathsFromFirstLine(dialogue);
            foreach (DialogueLine line in dialogue.lines)
            {
                Assert.IsTrue(paths.ContainsKey(line.id), $"Réplique « {line.id} » jamais atteinte.");
                Assert.IsTrue(CanEnd(dialogue, line), $"Réplique « {line.id} » sans issue.");
                for (int i = 0; i < Mathf.Max(1, line.choices.Length); i++)
                {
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
                        Assert.IsFalse(manager.IsOpen, $"« {line.id} » doit finir le dialogue.");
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

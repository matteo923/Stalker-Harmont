#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using Harmont.Quests;
using Harmont.UI;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Harmont.Tests
{
    /// <summary>
    /// Campement abandonné de S1_IndustrialDump (Build Sector 1) : les trois notes se visent au réticule, se lisent en
    /// entier dans le panneau et se retrouvent dans l'onglet Notes du PDA ; le réchaud n'éclaire pas.
    /// </summary>
    public sealed class Sector1CampPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/S1_IndustrialDump.unity";
        const string QuestPath = "Assets/_Project/ScriptableObjects/Quests/Q_Main_Act1.asset";
        const string NotePrefix = "Note_S1_Camp_";

        // Où se tient le joueur pour lire chaque note, dans l'ordre des noms : devant la tente, la caisse et le mur.
        static readonly Vector3[] Stands = { new(-18.0f, 0f, 24.6f), new(-16.3f, 0f, 22.5f), new(-16.4f, 0f, 15.3f) };

        Keyboard _keyboard;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            NoteArchive.Clear();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{ScenePath} introuvable (Tools/Harmont/Build Sector 1).");
            while (!load.isDone) yield return null;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            InputSystem.RemoveDevice(_keyboard);
            PersistentRoot.Clear();
            QuestManager.Clear();
            NoteArchive.Clear();
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("Sector1CampTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
        }

        [UnityTest]
        public IEnumerator ThreeNotes_AimedAndRead_GoToPDA()
        {
            ReadableNote[] notes = Object.FindObjectsByType<ReadableNote>()
                .Where(n => n.name.StartsWith(NotePrefix)).OrderBy(n => n.name, System.StringComparer.Ordinal).ToArray();
            Assert.AreEqual(Stands.Length, notes.Length, "Notes du campement.");

            var player = Object.FindAnyObjectByType<PlayerHealth>();
            var interactor = player.GetComponent<PlayerInteractor>();
            var state = Object.FindAnyObjectByType<GameStateController>();
            player.GetComponent<PlayerCameraController>().enabled = false; // la visée est pilotée par le test
            for (int i = 0; i < notes.Length; i++)
            {
                yield return StandAndAim(player, Stands[i], notes[i]);
                Assert.AreSame(notes[i], interactor.Current, $"{notes[i].name} non visée.");
                yield return Press(Key.F);
                Assert.AreEqual(GameState.Reading, state.Current, $"{notes[i].name} non ouverte.");

                NoteData data = NoteArchive.Notes.Last();
                Text body = Object.FindAnyObjectByType<NotePanel>().GetComponentsInChildren<Text>().Single(t => t.text == data.Text);
                Assert.LessOrEqual(body.preferredHeight, body.rectTransform.rect.height, $"{data.name} déborde du panneau.");
                yield return Press(Key.Escape);
                Assert.AreEqual(GameState.Playing, state.Current);
            }

            yield return Press(Key.J);
            yield return Press(Key.RightArrow);
            var pda = Object.FindAnyObjectByType<PDAUI>();
            Assert.AreEqual(PDATab.Notes, pda.CurrentTab);
            CollectionAssert.AreEquivalent(notes.Select(n => n.name), pda.DisplayedNotes.Select(n => n.name));
            for (int i = 0; i < notes.Length; i++)
            {
                StringAssert.Contains(pda.SelectedNote.Title, pda.DetailsText);
                StringAssert.Contains(pda.SelectedNote.Text, pda.DetailsText);
                Text details = pda.GetComponentsInChildren<Text>().Single(t => t.text == pda.DetailsText);
                Assert.LessOrEqual(details.preferredHeight, details.rectTransform.rect.height, $"{pda.SelectedNote.name} déborde du PDA.");
                yield return Press(Key.DownArrow);
            }
        }

        [UnityTest]
        public IEnumerator MainQuest_AdvancesAtCamp_ThenWhenNotebookIsRead()
        {
            var quest = UnityEditor.AssetDatabase.LoadAssetAtPath<QuestData>(QuestPath);
            Assert.IsNotNull(quest, "Q_Main_Act1 absente.");
            var player = Object.FindAnyObjectByType<PlayerHealth>();
            Assert.IsTrue(QuestManager.TryStart(quest));
            Assert.IsTrue(QuestManager.TryAdvance(quest, "contrat"));
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual("campement", QuestManager.GetCurrentStep(quest).id, "L'arrivée de la décharge est hors du campement.");

            player.GetComponent<PlayerCameraController>().enabled = false;
            ReadableNote notebook = GameObject.Find(NotePrefix + "1_Tente").GetComponent<ReadableNote>();
            yield return StandAndAim(player, Stands[0], notebook);
            Assert.AreEqual("carnet", QuestManager.GetCurrentStep(quest).id, "Atteindre le campement doit franchir l'étape.");

            Assert.AreSame(notebook, player.GetComponent<PlayerInteractor>().Current);
            yield return Press(Key.F);
            Assert.AreEqual("retour", QuestManager.GetCurrentStep(quest).id, "Lire le carnet doit franchir l'étape.");
            yield return Press(Key.Escape);
        }

        [UnityTest]
        public IEnumerator Stove_IsUnlit()
        {
            GameObject stove = GameObject.Find("Stove_Unlit");
            Assert.IsNotNull(stove, "Réchaud absent.");
            Assert.IsEmpty(stove.GetComponentsInChildren<Light>());
            Assert.IsEmpty(stove.GetComponentsInChildren<ParticleSystem>());
            yield break;
        }

        static IEnumerator StandAndAim(PlayerHealth player, Vector3 stand, ReadableNote note)
        {
            Vector3 center = note.GetComponent<Collider>().bounds.center;
            var controller = player.GetComponent<CharacterController>();
            controller.enabled = false;
            player.transform.SetPositionAndRotation(stand,
                Quaternion.LookRotation(Vector3.ProjectOnPlane(center - stand, Vector3.up)));
            controller.enabled = true;
            Physics.SyncTransforms();
            Transform target = player.transform.Find("CameraTarget");
            Camera camera = Camera.main;
            for (int i = 0; i < 40; i++)
            {
                target.rotation = Quaternion.LookRotation(center - camera.transform.position);
                yield return null;
            }
        }

        IEnumerator Press(Key key)
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            yield return null;
        }
    }
}
#endif

#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using Harmont.Anomalies;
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
    /// entier dans le panneau et se retrouvent dans l'onglet Notes du PDA ; le réchaud n'éclaire pas. L'indice de la tente mène au carnet,
    /// au centre d'une gravité, que l'on prend sans dommage si l'on ressort pendant la grâce. De même, à l'extraction, la boîte de médicaments
    /// de Q01, dans l'ambulance renversée.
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
        public IEnumerator MainQuest_AdvancesAtCamp_ThenClue_ThenLogTakenUnhurt()
        {
            var quest = UnityEditor.AssetDatabase.LoadAssetAtPath<QuestData>(QuestPath);
            Assert.IsNotNull(quest, "Q_Main_Act1 absente.");
            var player = Object.FindAnyObjectByType<PlayerHealth>();
            Assert.IsTrue(QuestManager.TryStart(quest));
            Assert.IsTrue(QuestManager.TryAdvance(quest, "contrat"));
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual("campement", QuestManager.GetCurrentStep(quest).id, "L'arrivée de la décharge est hors du campement.");

            player.GetComponent<PlayerCameraController>().enabled = false;
            ReadableNote clue = GameObject.Find(NotePrefix + "1_Tente").GetComponent<ReadableNote>();
            yield return StandAndAim(player, Stands[0], clue);
            Assert.AreEqual("indice", QuestManager.GetCurrentStep(quest).id, "Atteindre le campement doit franchir l'étape.");

            Assert.AreSame(clue, player.GetComponent<PlayerInteractor>().Current);
            yield return Press(Key.F);
            Assert.AreEqual("carnet", QuestManager.GetCurrentStep(quest).id, "Lire l'indice doit franchir l'étape.");
            yield return Press(Key.Escape);

            var log = GameObject.Find("WorldItem_KowalskiLog").GetComponent<WorldItem>();
            GravityAnomaly guard = Object.FindObjectsByType<GravityAnomaly>()
                .OrderBy(g => Vector3.Distance(g.transform.position, log.transform.position)).First();
            Assert.Less(Vector3.Distance(guard.transform.position, log.transform.position), 0.1f, "Le carnet est au centre de l'anomalie.");
            ItemData item = log.Item;
            var interactor = player.GetComponent<PlayerInteractor>();
            Vector3 side = Vector3.ProjectOnPlane(Stands[0] - log.transform.position, Vector3.up).normalized;

            yield return StandAndAim(player, log.transform.position + side * 2.4f, log);
            Assert.IsNull(interactor.Current, "Le carnet ne se prend pas à distance sûre.");
            float health = player.Current;
            // Visée réglée d'abord, anomalie coupée : seul le geste compte pour la grâce.
            guard.enabled = false;
            yield return StandAndAim(player, log.transform.position + side * 1.3f, log);
            Assert.AreSame(log, interactor.Current);
            guard.enabled = true;
            yield return Press(Key.F);
            Teleport(player, guard.transform.position + side * 2.4f, -side);
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual(1, player.GetComponent<InventoryManager>().Count(item));
            Assert.AreEqual("retour", QuestManager.GetCurrentStep(quest).id, "Prendre le carnet doit franchir l'étape.");
            Assert.AreEqual(health, player.Current, 0.001f, "Ressortir pendant la grâce évite les dégâts.");
        }

        [UnityTest]
        public IEnumerator MedicineBox_InAmbulance_TakenUnhurt_AdvancesQ01()
        {
            var quest = UnityEditor.AssetDatabase.LoadAssetAtPath<QuestData>("Assets/_Project/ScriptableObjects/Quests/Q01_PriceOfMilk.asset");
            var player = Object.FindAnyObjectByType<PlayerHealth>();
            Assert.IsTrue(QuestManager.TryStart(quest));
            Assert.IsTrue(QuestManager.TryAdvance(quest, "demande"));

            GameObject van = GameObject.Find("Ambulance");
            Assert.IsNotNull(van, "Ambulance absente.");
            var box = GameObject.Find("WorldItem_MedicineBox").GetComponent<WorldItem>();
            Assert.IsTrue(van.GetComponent<MeshRenderer>().bounds.Contains(box.transform.position), "La boîte est dans l'ambulance.");
            GravityAnomaly guard = Object.FindObjectsByType<GravityAnomaly>()
                .OrderBy(g => Vector3.Distance(g.transform.position, box.transform.position)).First();
            Assert.Less(Vector3.Distance(guard.transform.position, box.transform.position), 0.1f, "La boîte est au centre de l'anomalie.");

            player.GetComponent<PlayerCameraController>().enabled = false;
            var interactor = player.GetComponent<PlayerInteractor>();
            ItemData item = box.Item;
            // Tout autour, à distance sûre : ni par l'ouverture, ni à travers la tôle.
            for (int angle = 0; angle < 360; angle += 45)
            {
                Vector3 around = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                Vector3 stand = guard.transform.position + around * 2.4f;
                if (Physics.CheckCapsule(stand + Vector3.up * 0.4f, stand + Vector3.up * 1.5f, 0.3f, ~0, QueryTriggerInteraction.Ignore)) continue;
                yield return StandAndAim(player, stand, box);
                Assert.AreNotSame(box, interactor.Current, $"Boîte prise sans risque, à {angle}°.");
            }

            Vector3 open = Vector3.ProjectOnPlane(-van.transform.forward, Vector3.up).normalized; // l'arrière
            float health = player.Current;
            guard.enabled = false; // comme pour le carnet : seul le geste compte pour la grâce
            yield return StandAndAim(player, guard.transform.position + open * 1.3f, box);
            Assert.AreSame(box, interactor.Current);
            guard.enabled = true;
            yield return Press(Key.F);
            Teleport(player, guard.transform.position + open * 2.4f, -open);
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual(1, player.GetComponent<InventoryManager>().Count(item));
            Assert.AreEqual("retour", QuestManager.GetCurrentStep(quest).id, "Prendre la boîte doit franchir l'étape.");
            Assert.AreEqual(health, player.Current, 0.001f, "Ressortir pendant la grâce évite les dégâts.");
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

        static IEnumerator StandAndAim(PlayerHealth player, Vector3 stand, Component aimed)
        {
            Vector3 center = aimed.GetComponent<Collider>().bounds.center;
            Teleport(player, stand, center - stand);
            Transform target = player.transform.Find("CameraTarget");
            Camera camera = Camera.main;
            for (int i = 0; i < 40; i++)
            {
                target.rotation = Quaternion.LookRotation(center - camera.transform.position);
                yield return null;
            }
        }

        static void Teleport(PlayerHealth player, Vector3 position, Vector3 facing)
        {
            var controller = player.GetComponent<CharacterController>();
            controller.enabled = false;
            player.transform.SetPositionAndRotation(position, Quaternion.LookRotation(Vector3.ProjectOnPlane(facing, Vector3.up)));
            controller.enabled = true;
            Physics.SyncTransforms();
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

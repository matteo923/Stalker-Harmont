#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using Harmont.Quests;
using Harmont.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Harmont.Tests
{
    /// <summary>
    /// PDA du prefab HUD, clavier et manette virtuels : ouverture et fermeture, listes en cours et terminées,
    /// fiche qui suit l'avancement, reprise au point de contrôle, défilement d'une longue liste ; onglet Notes : notes lues relisibles.
    /// </summary>
    public sealed class PDAUIPlayModeTests
    {
        const string HudPrefabPath = "Assets/_Project/Prefabs/HUD.prefab";

        readonly List<Object> _created = new();
        Keyboard _keyboard;
        Gamepad _gamepad;
        GameStateController _gameState;
        PDAUI _pda;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            QuestManager.Clear();
            NoteArchive.Clear();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _gamepad = InputSystem.AddDevice<Gamepad>();
            _created.Add(new GameObject("Input", typeof(PlayerInputReader)));
            var state = new GameObject("GameState", typeof(GameStateController));
            _created.Add(state);
            _gameState = state.GetComponent<GameStateController>();
            var hud = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath));
            _created.Add(hud);
            _pda = hud.GetComponentInChildren<PDAUI>(true);
            Assert.IsNotNull(_pda, "PDAUI absent du HUD (Tools/Harmont/Build HUD).");
            yield return null;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            InputSystem.QueueStateEvent(_gamepad, new GamepadState());
            yield return null;
            InputSystem.RemoveDevice(_keyboard);
            InputSystem.RemoveDevice(_gamepad);
            foreach (Object o in _created) if (o != null) Object.Destroy(o);
            _created.Clear();
            QuestManager.Clear();
            NoteArchive.Clear();
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
            yield return null;
        }

        QuestData Quest(string id, bool withEnding = false)
        {
            var quest = ScriptableObject.CreateInstance<QuestData>();
            _created.Add(quest);
            quest.name = "Quest_" + id;
            quest.id = id;
            quest.title = "Titre " + id;
            quest.summary = "Résumé " + id;
            quest.steps = new[]
            {
                new QuestStep { id = "un", objective = "Trouver la cave", type = QuestStepType.Reach, targetId = "cave" },
                new QuestStep { id = "deux", objective = "Monter sur le toit", type = QuestStepType.Reach, targetId = "toit" },
            };
            if (withEnding) quest.endings = new[] { new QuestEnding { id = "fin", text = "Fin" } };
            return quest;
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

        IEnumerator Press(GamepadButton button)
        {
            InputSystem.QueueStateEvent(_gamepad, new GamepadState(button));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_gamepad, new GamepadState());
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator JournalKeys_OpenAndClose_EscapeCloses_WithoutFreezing()
        {
            Assert.IsFalse(_pda.IsOpen);
            yield return Press(Key.J);
            Assert.IsTrue(_pda.IsOpen);
            Assert.AreEqual(GameState.Journal, _gameState.Current);
            Assert.AreEqual(1f, Time.timeScale);
            Assert.IsNull(_pda.SelectedQuest);
            Assert.IsNotEmpty(_pda.DetailsText, "Un PDA sans quête doit le dire.");
            yield return Press(Key.J);
            Assert.IsFalse(_pda.IsOpen);
            Assert.AreEqual(GameState.Playing, _gameState.Current);

            yield return Press(GamepadButton.Select);
            Assert.IsTrue(_pda.IsOpen);
            yield return Press(GamepadButton.Select);
            Assert.IsFalse(_pda.IsOpen);

            yield return Press(Key.J);
            yield return Press(Key.Escape);
            Assert.IsFalse(_pda.IsOpen);
            Assert.AreEqual(GameState.Playing, _gameState.Current, "Échap ferme le PDA sans mettre en pause.");
        }

        [UnityTest]
        public IEnumerator Journal_IgnoredOutsidePlay()
        {
            _gameState.SetState(GameState.Inventory);
            yield return Press(Key.J);
            Assert.IsFalse(_pda.IsOpen);
            Assert.AreEqual(GameState.Inventory, _gameState.Current);
        }

        [UnityTest]
        public IEnumerator Details_FollowProgress_WhileOpen()
        {
            QuestData quest = Quest("a", withEnding: true);
            QuestManager.TryStart(quest);
            yield return Press(Key.J);
            Assert.AreSame(quest, _pda.SelectedQuest);
            StringAssert.Contains("Titre a", _pda.DetailsText);
            StringAssert.Contains("Résumé a", _pda.DetailsText);
            StringAssert.Contains("> Trouver la cave", _pda.DetailsText);
            StringAssert.DoesNotContain("Monter sur le toit", _pda.DetailsText, "L'étape suivante n'est pas dévoilée.");

            QuestManager.TryAdvance(quest, "un");
            StringAssert.Contains("[x] Trouver la cave", _pda.DetailsText);
            StringAssert.Contains("> Monter sur le toit", _pda.DetailsText);

            QuestManager.TryAdvance(quest, "deux");
            StringAssert.Contains("[x] Monter sur le toit", _pda.DetailsText);
            StringAssert.Contains("> Prendre une décision.", _pda.DetailsText);

            Assert.IsTrue(QuestManager.TryComplete(quest, "fin"));
            StringAssert.Contains("Terminée", _pda.DetailsText);
            StringAssert.DoesNotContain("> ", _pda.DetailsText, "Plus d'étape en cours.");
        }

        [UnityTest]
        public IEnumerator List_ActiveFirst_ThenFinished_AndNavigationShowsEachQuest()
        {
            QuestData done = Quest("fini"), failed = Quest("rate"), old = Quest("vieux"), recent = Quest("neuf");
            foreach (QuestData quest in new[] { done, failed, old, recent }) QuestManager.TryStart(quest);
            QuestManager.TryAdvance(done, "un");
            QuestManager.TryAdvance(done, "deux");
            QuestManager.TryFail(failed);

            yield return Press(Key.J);
            CollectionAssert.AreEqual(new[] { recent, old, failed, done }, _pda.DisplayedQuests);
            Assert.AreSame(recent, _pda.SelectedQuest);

            yield return Press(Key.DownArrow);
            Assert.AreSame(old, _pda.SelectedQuest);
            yield return Press(GamepadButton.DpadDown);
            Assert.AreSame(failed, _pda.SelectedQuest);
            StringAssert.Contains("Échouée", _pda.DetailsText);
            StringAssert.DoesNotContain("[x]", _pda.DetailsText);

            QuestManager.TryAdvance(old, "un");
            yield return null;
            Assert.AreSame(failed, _pda.SelectedQuest, "Un avancement ne change pas la fiche consultée.");
        }

        [UnityTest]
        public IEnumerator RestoredSnapshot_IsShownAtNextOpening()
        {
            QuestData kept = Quest("garde"), forgotten = Quest("oubli");
            QuestManager.TryStart(kept);
            QuestSnapshot snapshot = QuestManager.CaptureSnapshot();
            QuestManager.TryAdvance(kept, "un");
            QuestManager.TryStart(forgotten);
            QuestManager.RestoreSnapshot(snapshot);

            yield return Press(Key.J);
            CollectionAssert.AreEqual(new[] { kept }, _pda.DisplayedQuests);
            StringAssert.Contains("> Trouver la cave", _pda.DetailsText);
        }

        [UnityTest]
        public IEnumerator LongList_ScrollsToSelectedRow()
        {
            for (int i = 0; i < 25; i++) QuestManager.TryStart(Quest("q" + i));
            yield return Press(Key.J);
            var viewport = (RectTransform)_pda.GetComponentInChildren<RectMask2D>().transform;
            for (int i = 1; i < 25; i++) yield return Press(Key.DownArrow);
            Assert.AreSame(_pda.DisplayedQuests[24], _pda.SelectedQuest);
            AssertVisible(viewport, (RectTransform)_pda.Rows[24].transform);
            for (int i = 1; i < 25; i++) yield return Press(Key.UpArrow);
            AssertVisible(viewport, (RectTransform)_pda.Rows[0].transform);
        }

        ReadableNote WorldNote(string title, string text)
        {
            var data = ScriptableObject.CreateInstance<NoteData>();
            data.name = "Note_" + title;
            var so = new SerializedObject(data);
            so.FindProperty("title").stringValue = title;
            so.FindProperty("text").stringValue = text;
            so.ApplyModifiedPropertiesWithoutUndo();
            var go = new GameObject(title, typeof(ReadableNote));
            var note = go.GetComponent<ReadableNote>();
            so = new SerializedObject(note);
            so.FindProperty("note").objectReferenceValue = data;
            so.ApplyModifiedPropertiesWithoutUndo();
            _created.Add(data);
            _created.Add(go);
            return note;
        }

        IEnumerator Read(ReadableNote note)
        {
            note.Interact(null);
            Assert.AreEqual(GameState.Reading, _gameState.Current);
            yield return null;
            yield return Press(Key.Escape);
            Assert.AreEqual(GameState.Playing, _gameState.Current);
        }

        [UnityTest]
        public IEnumerator Notes_ReadInWorld_AreReadableAgain()
        {
            ReadableNote first = WorldNote("Lettre", "La cave est vide."), second = WorldNote("Carnet", "Ne pas sortir.");
            yield return Read(first);
            yield return Read(second);
            yield return Read(first); // relue sur place : pas de doublon
            Object.Destroy(first.gameObject);

            yield return Press(Key.J);
            Assert.AreEqual(PDATab.Quests, _pda.CurrentTab);
            yield return Press(Key.RightArrow);
            Assert.AreEqual(PDATab.Notes, _pda.CurrentTab);
            Assert.AreEqual(2, _pda.DisplayedNotes.Count);
            Assert.AreEqual("Carnet", _pda.SelectedNote.Title);
            StringAssert.Contains("Ne pas sortir.", _pda.DetailsText);
            yield return Press(Key.DownArrow);
            StringAssert.Contains("Lettre", _pda.DetailsText);
            StringAssert.Contains("La cave est vide.", _pda.DetailsText);
        }

        [UnityTest]
        public IEnumerator Notes_RefusedOutsidePlay_AreNotArchived()
        {
            ReadableNote note = WorldNote("Lettre", "La cave est vide.");
            _gameState.SetState(GameState.Inventory);
            note.Interact(null);
            yield return null;
            Assert.IsEmpty(NoteArchive.Notes);
        }

        [UnityTest]
        public IEnumerator Tabs_SwitchWithGamepadAndClick_EvenWhenEmpty()
        {
            yield return Press(Key.J);
            yield return Press(GamepadButton.DpadRight);
            Assert.AreEqual(PDATab.Notes, _pda.CurrentTab);
            Assert.AreEqual("Aucune note archivée.", _pda.DetailsText);
            yield return Press(GamepadButton.DpadLeft);
            Assert.AreEqual(PDATab.Quests, _pda.CurrentTab);

            QuestData quest = Quest("a");
            QuestManager.TryStart(quest);
            yield return Press(GamepadButton.DpadRight);
            Assert.AreEqual(PDATab.Notes, _pda.CurrentTab, "Depuis une ligne de quête.");
            QuestManager.TryAdvance(quest, "un");
            Assert.AreEqual(PDATab.Notes, _pda.CurrentTab, "Un avancement ne change pas d'onglet.");
            yield return Click("QuestTab");
            Assert.AreEqual(PDATab.Quests, _pda.CurrentTab);
            Assert.AreSame(quest, _pda.SelectedQuest);
            yield return Click("NoteTab");
            Assert.AreEqual(PDATab.Notes, _pda.CurrentTab);

            yield return Press(Key.J);
            yield return Press(Key.J);
            Assert.AreEqual(PDATab.Quests, _pda.CurrentTab, "Le PDA s'ouvre sur les quêtes.");
        }

        /// <summary>Clic sur l'élément réellement sous le centre du bouton, comme le ferait la souris.</summary>
        IEnumerator Click(string buttonName)
        {
            Button button = System.Array.Find(_pda.GetComponentsInChildren<Button>(), b => b.name == buttonName);
            var rect = (RectTransform)button.transform;
            var pointer = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center)),
            };
            var hits = new List<RaycastResult>();
            _pda.GetComponentInParent<GraphicRaycaster>().Raycast(pointer, hits);
            Assert.IsNotEmpty(hits, "Rien sous le pointeur.");
            Assert.AreSame(button.gameObject, ExecuteEvents.GetEventHandler<IPointerDownHandler>(hits[0].gameObject));
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            yield return null;
            yield return null;
        }

        static void AssertVisible(RectTransform viewport, RectTransform row)
        {
            Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, row);
            Assert.GreaterOrEqual(bounds.min.y, viewport.rect.yMin - 1f, "Ligne coupée en bas.");
            Assert.LessOrEqual(bounds.max.y, viewport.rect.yMax + 1f, "Ligne coupée en haut.");
        }
    }
}
#endif

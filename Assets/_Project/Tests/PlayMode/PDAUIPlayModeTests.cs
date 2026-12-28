#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Harmont.Audio;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Player;
using Harmont.Quests;
using Harmont.Save;
using Harmont.UI;
using Harmont.World;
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
    /// fiche qui suit l'avancement, PDA identique après une reprise au point de contrôle, défilement d'une longue liste ; onglet Notes : notes lues relisibles,
    /// enregistrements lus, sous-titrés et arrêtés.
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
            VisitedCells.Clear();
            MapMarker.Clear();
            MapLayer.ShowAll();
            DialogueFlags.Clear();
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
            VisitedCells.Clear();
            MapMarker.Clear();
            MapLayer.ShowAll();
            DialogueFlags.Clear();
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

        /// <summary>Case de la carte à l'écran : éclairée si visitée.</summary>
        void AssertMap(params Vector2Int[] visited)
        {
            var image = System.Array.Find(_pda.GetComponentsInChildren<RawImage>(), i => i.name == "Cells");
            Assert.IsNotNull(image, "Carte masquée.");
            var texture = (Texture2D)image.texture;
            int side = texture.width / WorldGrid.CellsPerSide;
            for (int y = 0; y < WorldGrid.CellsPerSide; y++)
                for (int x = 0; x < WorldGrid.CellsPerSide; x++)
                {
                    Color32 color = texture.GetPixel(x * side + side / 2, y * side + side / 2);
                    Assert.AreEqual(System.Array.IndexOf(visited, new Vector2Int(x, y)) >= 0, color.g > 80, $"Cellule ({x}, {y}).");
                }
        }

        RawImage Marker() => System.Array.Find(_pda.GetComponentsInChildren<RawImage>(), i => i.name == "Player");

        IEnumerator OpenMap()
        {
            yield return Press(Key.J);
            yield return Press(Key.RightArrow);
            yield return Press(Key.RightArrow);
            Assert.AreEqual(PDATab.Map, _pda.CurrentTab);
        }

        [UnityTest]
        public IEnumerator Map_RevealsWalkedCells_AndSurvivesSave()
        {
            yield return OpenMap();
            AssertMap();
            Assert.IsNull(Marker(), "Hors du monde ouvert, pas de position.");
            yield return Press(Key.J);

            // Cellules sans scène : le streamer ne charge rien.
            var player = new GameObject("Walker");
            _created.Add(player);
            player.transform.position = WorldGrid.CenterOf(new Vector2Int(20, 20));
            var world = new GameObject("World");
            _created.Add(world);
            world.AddComponent<CellStreamer>().Target = player.transform;
            yield return new WaitForSecondsRealtime(0.6f);
            for (int step = 0; step < 10; step++) // une cellule vers l'est, PDA fermé
            {
                player.transform.position += Vector3.right * (WorldGrid.CellSize / 10f);
                yield return null;
            }
            player.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            var walked = new[] { new Vector2Int(20, 20), new Vector2Int(21, 20) };
            yield return OpenMap();
            AssertMap(walked);

            RawImage marker = Marker();
            Assert.IsNotNull(marker, "Joueur absent de la carte.");
            var map = (RectTransform)marker.transform.parent;
            Vector2 at = Rect.PointToNormalized(map.rect, map.InverseTransformPoint(marker.transform.position));
            Assert.AreEqual(21.5f / WorldGrid.CellsPerSide, at.x, 0.001f);
            Assert.AreEqual(20.5f / WorldGrid.CellsPerSide, at.y, 0.001f);
            Assert.Greater(Vector3.Dot(marker.transform.up, map.right), 0.99f, "La flèche doit pointer vers l'est.");
            yield return Press(Key.J);

            var data = new SaveData { scene = "Assets/A.unity" };
            VisitedCells.Saveable.SaveTo(data);
            VisitedCells.Clear();
            VisitedCells.Add(new Vector2Int(5, 5));
            VisitedCells.Saveable.LoadFrom(SaveData.FromJson(data.ToJson()), null);
            yield return OpenMap();
            AssertMap(walked);
        }

        static MapLayer Layer(string id)
        {
            var layer = AssetDatabase.LoadAssetAtPath<MapLayer>($"Assets/_Project/ScriptableObjects/UI/MapLayer_{id}.asset");
            Assert.IsNotNull(layer, $"Couche {id} absente (Tools/Harmont/Build HUD).");
            return layer;
        }

        /// <summary>Positions en cellules des repères visibles de ce nom.</summary>
        List<Vector2> Shown(string markerName)
        {
            var shown = new List<Vector2>();
            foreach (RawImage image in _pda.GetComponentsInChildren<RawImage>())
                if (image.name == markerName) shown.Add(image.rectTransform.anchorMin * WorldGrid.CellsPerSide);
            return shown;
        }

        /// <summary>Quête de test : pose son repère quand elle démarre, l'enlève quand elle échoue.</summary>
        [UnityTest]
        public IEnumerator MapLayers_QuestPlacesMarker_PlayerHidesIt()
        {
            QuestData quest = Quest("a");
            MapLayer layer = Layer("Quests");
            MapMarker placed = null;
            System.Action<QuestStarted> onStarted = _ => placed = MapMarker.Place(layer, WorldGrid.CenterOf(new Vector2Int(6, 3)));
            System.Action<QuestFailed> onFailed = _ => placed.Remove();
            EventBus.Subscribe(onStarted);
            EventBus.Subscribe(onFailed);
            try
            {
                Assert.IsTrue(QuestManager.TryStart(quest));
                yield return OpenMap();
                Assert.AreEqual(4, _pda.Rows.Count, "Trois couches et le repère du joueur.");
                CollectionAssert.AreEqual(new[] { new Vector2(6.5f, 3.5f) }, Shown("LayerMarker"));
                Text label = _pda.Rows[0].GetComponentInChildren<Text>();
                StringAssert.Contains("Quêtes", label.text);
                string shownText = label.text;

                yield return Press(Key.Enter);
                Assert.IsEmpty(Shown("LayerMarker"), "Couche masquée.");
                Assert.AreNotEqual(shownText, label.text);
                yield return Press(Key.J);
                yield return OpenMap();
                Assert.IsEmpty(Shown("LayerMarker"), "Le choix tient d'une ouverture à l'autre.");

                yield return Press(Key.DownArrow);
                yield return Press(Key.Enter);
                Assert.IsFalse(Layer("Sites").IsShown);
                Assert.IsEmpty(Shown("LayerMarker"), "Une autre couche ne change rien.");
                yield return Press(Key.UpArrow);
                yield return Press(GamepadButton.South);
                Assert.AreEqual(1, Shown("LayerMarker").Count, "Couche affichée de nouveau.");

                Assert.IsTrue(QuestManager.TryFail(quest));
                yield return null;
                Assert.IsEmpty(Shown("LayerMarker"), "Repère enlevé par la quête.");
            }
            finally
            {
                EventBus.Unsubscribe(onStarted);
                EventBus.Unsubscribe(onFailed);
            }
        }

        [UnityTest]
        public IEnumerator MapLayers_SiteAppearsOnlyOnceDiscovered()
        {
            var cell = new Vector2Int(3, 3);
            MapMarker.Place(Layer("Sites"), WorldGrid.CenterOf(cell));
            yield return OpenMap();
            Assert.IsEmpty(Shown("LayerMarker"), "Site inconnu dévoilé.");
            VisitedCells.Add(cell);
            yield return null;
            Assert.AreEqual(1, Shown("LayerMarker").Count);
        }

        [UnityTest]
        public IEnumerator PlayerMarker_ClickPlacesAndRemoves_AndSurvivesSave()
        {
            yield return OpenMap();
            Assert.IsEmpty(Shown("PlayerMarker"));
            yield return ClickMap(new Vector2(6.5f, 3.5f), PointerEventData.InputButton.Left);
            AssertPlayerMarker(new Vector2(6.5f, 3.5f));
            yield return ClickMap(new Vector2(20.5f, 10.5f), PointerEventData.InputButton.Left);
            AssertPlayerMarker(new Vector2(20.5f, 10.5f));

            var data = new SaveData { scene = "Assets/A.unity" };
            MapMarker.Saveable.SaveTo(data);
            yield return ClickMap(new Vector2(20.5f, 10.5f), PointerEventData.InputButton.Right);
            Assert.IsEmpty(Shown("PlayerMarker"));
            MapMarker.Saveable.LoadFrom(SaveData.FromJson(data.ToJson()), null);
            yield return null;
            AssertPlayerMarker(new Vector2(20.5f, 10.5f));

            // Au clavier : la dernière ligne enlève le repère.
            for (int i = 0; i < 3; i++) yield return Press(Key.DownArrow);
            yield return Press(Key.Enter);
            Assert.IsEmpty(Shown("PlayerMarker"));
            yield return Press(Key.Enter);
            Assert.IsEmpty(Shown("PlayerMarker"), "Hors du monde ouvert, pas de position où le poser.");
        }

        [UnityTest]
        public IEnumerator PlayerMarker_RowPlacesItAtPlayer()
        {
            var player = new GameObject("Walker");
            _created.Add(player);
            player.transform.position = WorldGrid.CenterOf(new Vector2Int(20, 20));
            var world = new GameObject("World");
            _created.Add(world);
            world.AddComponent<CellStreamer>().Target = player.transform;
            yield return new WaitForSecondsRealtime(0.6f);
            yield return OpenMap();
            for (int i = 0; i < 3; i++) yield return Press(GamepadButton.DpadDown);
            yield return Press(GamepadButton.South);
            AssertPlayerMarker(new Vector2(20.5f, 20.5f));
        }

        void AssertPlayerMarker(Vector2 expected)
        {
            List<Vector2> shown = Shown("PlayerMarker");
            Assert.AreEqual(1, shown.Count);
            Assert.Less(Vector2.Distance(expected, shown[0]), 0.1f, $"Repère en {shown[0]}.");
        }

        /// <summary>Clic à cette position de la carte, en cellules, sur l'élément réellement sous le pointeur.</summary>
        IEnumerator ClickMap(Vector2 cell, PointerEventData.InputButton button)
        {
            RawImage map = System.Array.Find(_pda.GetComponentsInChildren<RawImage>(), i => i.name == "Cells");
            Vector2 local = Rect.NormalizedToPoint(map.rectTransform.rect, cell / WorldGrid.CellsPerSide);
            var pointer = new PointerEventData(EventSystem.current)
            {
                button = button,
                position = RectTransformUtility.WorldToScreenPoint(null, map.transform.TransformPoint(local)),
            };
            var hits = new List<RaycastResult>();
            _pda.GetComponentInParent<GraphicRaycaster>().Raycast(pointer, hits);
            Assert.IsNotEmpty(hits, "Rien sous le pointeur.");
            pointer.pointerPressRaycast = pointer.pointerCurrentRaycast = hits[0];
            ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler);
            yield return null;
        }

        /// <summary>Ouvre le PDA et relève les deux onglets : lignes dans l'ordre et fiche de chacune.</summary>
        IEnumerator ReadPda(List<string> page)
        {
            page.Clear();
            yield return Press(Key.J);
            Assert.IsTrue(_pda.IsOpen);
            foreach (PDATab tab in new[] { PDATab.Quests, PDATab.Notes })
            {
                if (tab == PDATab.Notes) yield return Press(Key.RightArrow);
                Assert.AreEqual(tab, _pda.CurrentTab);
                foreach (Text label in _pda.Rows[0].transform.parent.GetComponentsInChildren<Text>()) page.Add(label.text);
                for (int i = 0; i < _pda.Rows.Count; i++)
                {
                    if (i > 0) yield return Press(Key.DownArrow);
                    page.Add(_pda.DetailsText);
                }
            }
            yield return Press(Key.J);
        }

        [UnityTest]
        public IEnumerator Retry_AfterDeath_RestoresPdaAndFlagsExactly()
        {
            var player = new GameObject("TestPlayer", typeof(PlayerHealth));
            _created.Add(player);
            var checkpoints = new GameObject("TestCheckpoints", typeof(CheckpointSystem)).GetComponent<CheckpointSystem>();
            _created.Add(checkpoints.gameObject);
            var zone = new GameObject("TestCheckpoint", typeof(BoxCollider));
            _created.Add(zone);
            zone.GetComponent<BoxCollider>().isTrigger = true;
            zone.transform.position = new Vector3(0f, 0f, 20f); // hors de portée du joueur
            var checkpoint = zone.AddComponent<Checkpoint>();
            yield return null;

            QuestData done = Quest("fini"), failed = Quest("rate"), active = Quest("encours"), ending = Quest("choix", true), later = Quest("apres");
            foreach (QuestData quest in new[] { done, failed, active, ending }) QuestManager.TryStart(quest);
            foreach (QuestData quest in new[] { done, ending })
            {
                QuestManager.TryAdvance(quest, "un");
                QuestManager.TryAdvance(quest, "deux");
            }
            QuestManager.TryFail(failed);
            QuestManager.TryAdvance(active, "un");
            yield return Read(WorldNote("Lettre", "La cave est vide."));
            yield return Read(WorldNote("Carnet", "Ne pas sortir."));
            ReadableNote laterNote = WorldNote("Journal", "Trop tard.");
            DialogueFlags.Set("avant");
            var before = new List<string>();
            yield return ReadPda(before);
            checkpoints.Reach(checkpoint);

            for (int attempt = 0; attempt < 2; attempt++)
            {
                QuestManager.TryFail(active);
                QuestManager.TryStart(later);
                yield return Read(laterNote);
                DialogueFlags.Set("apres");
                var changed = new List<string>();
                yield return ReadPda(changed);
                CollectionAssert.AreNotEqual(before, changed);

                player.GetComponent<PlayerHealth>().TakeDamage(new DamageInfo(1000f, DamageType.Physical));
                Assert.AreEqual(GameState.Dead, _gameState.Current);
                EventBus.Publish(new RetryRequested());
                yield return null;
                Assert.AreEqual(GameState.Playing, _gameState.Current);

                var after = new List<string>();
                yield return ReadPda(after);
                CollectionAssert.AreEqual(before, after, "Le PDA doit être identique après la reprise.");
                Assert.IsTrue(DialogueFlags.IsSet("avant"));
                Assert.IsFalse(DialogueFlags.IsSet("apres"));
            }
        }

        /// <summary>Joue l'acte 1 jusqu'au bout et renvoie par le PDA le texte de son bilan.</summary>
        IEnumerator FinishAct1(bool advance, bool readAll)
        {
            var recap = AssetDatabase.LoadAssetAtPath<ActRecap>("Assets/_Project/ScriptableObjects/Quests/Recap_Act1.asset");
            Assert.IsNotNull(recap, "Recap_Act1 absent (Tools/Harmont/Build HUD).");
            QuestManager.Clear();
            NoteArchive.Clear();
            DialogueFlags.Clear();
            QuestData contract = recap.finalQuest;
            Assert.IsTrue(QuestManager.TryStart(contract));
            if (advance) DialogueFlags.Set("main_act1_avance");
            foreach (ActRecapEntry entry in recap.discoveries)
                if (entry.note != null && (readAll || entry.id == "silhouette")) NoteArchive.Add(entry.note);

            yield return Press(Key.J);
            yield return Press(Key.RightArrow);
            yield return Press(Key.RightArrow);
            yield return Press(Key.RightArrow);
            Assert.AreEqual(PDATab.Map, _pda.CurrentTab, "Pas de bilan avant la fin de l'acte.");
            yield return Press(Key.J);

            // Sans joueur dans la scène, l'argent est ignoré et signalé.
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("aucun portefeuille"));
            foreach (QuestStep step in contract.steps) Assert.IsTrue(QuestManager.TryAdvance(contract, step.id));
            Assert.IsTrue(QuestManager.TryComplete(contract, advance ? "solde" : "paye"));
            yield return OpenRecap();
        }

        IEnumerator OpenRecap()
        {
            yield return Press(Key.J);
            yield return Press(Key.RightArrow);
            yield return Press(Key.RightArrow);
            yield return Press(Key.RightArrow);
            Assert.AreEqual(PDATab.Recap, _pda.CurrentTab);
            Assert.AreEqual(1, _pda.DisplayedRecaps.Count);
        }

        [UnityTest]
        public IEnumerator Recap_AfterAct_ChangesWithChoicesAndDiscoveries_ThenStaysFrozen()
        {
            yield return FinishAct1(advance: true, readAll: false);
            string withAdvance = _pda.DetailsText;
            StringAssert.Contains("Tu as demandé une avance", withAdvance);
            StringAssert.DoesNotContain("sans rien demander", withAdvance);
            StringAssert.DoesNotContain("les rails", withAdvance, "Une note non lue n'est pas une découverte.");
            yield return Press(Key.LeftArrow);
            Assert.AreEqual(PDATab.Map, _pda.CurrentTab);
            yield return Press(Key.J);

            yield return FinishAct1(advance: false, readAll: true);
            string without = _pda.DetailsText;
            StringAssert.Contains("sans rien demander", without);
            StringAssert.DoesNotContain("Tu as demandé une avance", without);
            StringAssert.Contains("les rails", without);
            foreach (string text in new[] { withAdvance, without })
                StringAssert.DoesNotMatch("[0-9]", System.Text.RegularExpressions.Regex.Replace(text, "<[^>]*>", ""), "Aucun chiffre affiché.");
            yield return Press(Key.J);

            DialogueFlags.Set("main_act1_avance");
            NoteArchive.Clear();
            yield return OpenRecap();
            Assert.AreEqual(without, _pda.DetailsText, "Le bilan ne change plus après la fin de l'acte.");
        }

        AudioLog Recording(params string[] lines)
        {
            var log = ScriptableObject.CreateInstance<AudioLog>();
            _created.Add(log);
            log.speakerName = "Radio";
            log.lines = System.Array.ConvertAll(lines, text => new AudioLogLine { text = text, duration = 0.6f });
            return log;
        }

        /// <summary>Archive une note portant l'enregistrement et l'ouvre dans le PDA.</summary>
        IEnumerator OpenRecording(AudioLog log)
        {
            var note = ScriptableObject.CreateInstance<NoteData>();
            _created.Add(note);
            var so = new SerializedObject(note);
            so.FindProperty("title").stringValue = "Cassette";
            so.FindProperty("recording").objectReferenceValue = log;
            so.ApplyModifiedPropertiesWithoutUndo();
            NoteArchive.Add(note);
            yield return Press(Key.J);
            yield return Press(Key.RightArrow);
            Assert.AreSame(note, _pda.SelectedNote);
        }

        IEnumerator WaitForLine(string line)
        {
            float limit = Time.realtimeSinceStartup + 5f;
            while (_pda.Recorder.CurrentLine != line && Time.realtimeSinceStartup < limit) yield return null;
            Assert.AreEqual(line, _pda.Recorder.CurrentLine);
        }

        AudioSource Tape => _pda.GetComponent<AudioSource>();
        Text Subtitles => _pda.transform.root.GetComponentInChildren<SubtitleUI>(true).GetComponent<Text>();

        [UnityTest]
        public IEnumerator Recording_PlaysSubtitled_ThenEndsByItself()
        {
            AudioLog log = Recording("Première.", "Seconde.");
            yield return OpenRecording(log);
            Assert.IsNull(_pda.Recorder.Current);
            yield return Press(Key.Enter);
            Assert.AreSame(log, _pda.Recorder.Current);
            Assert.IsTrue(Tape.isPlaying);
            Assert.AreSame(PlaceholderAudio.Get(PlaceholderSound.TapeHiss), Tape.clip, "Souffle généré sans fichier.");
            yield return WaitForLine("Première.");
            StringAssert.Contains("Radio : Première.", _pda.DetailsText);
            Assert.AreEqual("Radio : Première.", Subtitles.text);
            yield return Press(Key.J); // la lecture continue PDA fermé
            yield return WaitForLine("Seconde.");
            Assert.AreEqual("Radio : Seconde.", Subtitles.text);
            yield return new WaitForSeconds(1f);
            Assert.IsNull(_pda.Recorder.Current);
            Assert.IsEmpty(Subtitles.text);
            yield return new WaitForSeconds(0.5f); // bip de fin
            Assert.IsFalse(Tape.isPlaying);
        }

        [UnityTest]
        public IEnumerator Recording_SubmitAgain_Stops_AndPauseSuspends()
        {
            AudioLog log = Recording("Première.", "Seconde.");
            yield return OpenRecording(log);
            yield return Press(GamepadButton.South);
            yield return WaitForLine("Première.");
            yield return Press(GamepadButton.South);
            Assert.IsNull(_pda.Recorder.Current);
            Assert.IsFalse(Tape.isPlaying);
            Assert.IsEmpty(Subtitles.text);
            StringAssert.DoesNotContain("Première.", _pda.DetailsText);

            _pda.Rows[0].onClick.Invoke();
            yield return WaitForLine("Première.");
            _gameState.SetState(GameState.Paused);
            yield return new WaitForSecondsRealtime(1.5f);
            Assert.AreEqual("Première.", _pda.Recorder.CurrentLine, "Figé avec le jeu.");
            Assert.IsFalse(Tape.isPlaying);
            _gameState.SetState(GameState.Playing);
            yield return WaitForLine("Seconde.");
            Assert.IsTrue(Tape.isPlaying);
            _gameState.SetState(GameState.Dead);
            Assert.IsNull(_pda.Recorder.Current, "La mort coupe la lecture.");
        }

        [UnityTest]
        public IEnumerator Recording_WithClip_PlaysItToTheEnd()
        {
            AudioLog log = Recording("Seule.");
            log.clip = AudioClip.Create("Voix", 44100, 1, 44100, false);
            _created.Add(log.clip);
            yield return OpenRecording(log);
            yield return Press(Key.Enter);
            Assert.AreSame(log.clip, Tape.clip);
            Assert.AreEqual("Seule.", _pda.Recorder.CurrentLine, "Pas de bip avant un fichier.");
            yield return WaitForLine(null);
            Assert.AreSame(log, _pda.Recorder.Current, "Le fichier dure plus que ses sous-titres.");
            yield return new WaitForSeconds(0.8f);
            Assert.IsNull(_pda.Recorder.Current);
        }

        [Test]
        public void TestRoomNote_HasRecording()
        {
            var note = AssetDatabase.LoadAssetAtPath<NoteData>("Assets/_Project/ScriptableObjects/Items/Notes/Note_TestRoom.asset");
            Assert.IsNotNull(note.Recording, "Enregistrement de test absent (Tools/Harmont/Build Test Room).");
            Assert.IsNotEmpty(note.Recording.lines);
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

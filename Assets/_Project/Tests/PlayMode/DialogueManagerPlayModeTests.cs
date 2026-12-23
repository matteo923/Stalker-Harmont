#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Player;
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
    /// Fenêtre de dialogue des prefabs HUD et Player, clavier et manette virtuels : texte progressif, choix, joueur figé
    /// pendant l'échange puis libéré, interruption par Échap ou par la mort, lien cassé qui ne bloque pas,
    /// choix masqué selon ses conditions, effets appliqués une fois.
    /// </summary>
    public sealed class DialogueManagerPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string HudPrefabPath = "Assets/_Project/Prefabs/HUD.prefab";

        readonly List<Object> _created = new();
        readonly List<DialogueEnded> _ended = new();
        Keyboard _keyboard;
        Gamepad _gamepad;
        GameObject _player;
        GameStateController _gameState;
        DialogueManager _manager;
        DialogueData _dialogue;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _gamepad = InputSystem.AddDevice<Gamepad>();

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(80f, 1f, 80f);
            _created.Add(floor);
            _player = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath));
            _created.Add(_player);
            var cameraController = _player.GetComponent<PlayerCameraController>();
            if (cameraController != null) cameraController.enabled = false; // cap fixe +Z

            var stateGo = new GameObject("GameState");
            _created.Add(stateGo);
            _gameState = stateGo.AddComponent<GameStateController>();
            var hud = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath));
            _created.Add(hud);
            _manager = hud.GetComponentInChildren<DialogueManager>(true);
            Assert.IsNotNull(_manager, "DialogueManager absent du HUD (Tools/Harmont/Build HUD).");

            _dialogue = ScriptableObject.CreateInstance<DialogueData>();
            _created.Add(_dialogue);
            _dialogue.name = "Dialogue_Test";
            _dialogue.speakerName = "Barman";
            _dialogue.lines = new[]
            {
                Line("accueil", "Approche. Qu'est-ce que je te sers, étranger ?", Choice("Des nouvelles.", "nouvelles"), Choice("Rien.", "")),
                Line("nouvelles", "Le calme, pour une fois. Ça ne durera pas."),
            };
            _ended.Clear();
            DialogueFlags.Clear();
            EventBus.Subscribe<DialogueEnded>(_ended.Add);
            yield return new WaitForSeconds(0.2f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            EventBus.Unsubscribe<DialogueEnded>(_ended.Add);
            DialogueFlags.Clear();
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            InputSystem.QueueStateEvent(_gamepad, new GamepadState());
            yield return null;
            InputSystem.RemoveDevice(_keyboard);
            InputSystem.RemoveDevice(_gamepad);
            foreach (var o in _created) if (o != null) Object.Destroy(o);
            _created.Clear();
            // La mort laisse les commandes du joueur coupées : les rendre aux tests suivants.
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
            yield return null;
        }

        static DialogueLine Line(string id, string text, params DialogueChoice[] choices) =>
            new DialogueLine { id = id, text = text, choices = choices };

        static DialogueChoice Choice(string text, string next) =>
            new DialogueChoice { text = text, nextLineId = next };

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
        public IEnumerator Keyboard_TypesText_ThenChoiceAndLastLine_EndCleanly()
        {
            EventBus.Publish(new DialogueRequested(_dialogue));
            Assert.IsTrue(_manager.IsOpen);
            Assert.AreEqual(GameState.Dialogue, _gameState.Current);
            Assert.AreEqual(0, _manager.VisibleCharacters);
            Assert.IsFalse(_manager.Open(_dialogue), "Un dialogue déjà ouvert n'est pas remplacé.");

            yield return new WaitForSecondsRealtime(0.4f);
            int length = _dialogue.lines[0].text.Length;
            Assert.That(_manager.VisibleCharacters, Is.InRange(1, length - 1), "Le texte doit s'afficher progressivement.");
            Assert.IsEmpty(_manager.Choices, "Pas de choix pendant la frappe.");

            yield return Press(Key.Enter);
            Assert.IsFalse(_manager.IsTyping, "Entrée complète la réplique.");
            Assert.AreEqual(2, _manager.Choices.Count);
            Assert.AreSame(_dialogue.lines[0], _manager.CurrentLine, "Compléter ne valide pas un choix.");

            yield return Press(Key.Enter);
            Assert.AreSame(_dialogue.lines[1], _manager.CurrentLine, "Le premier choix mène aux nouvelles.");
            Assert.IsEmpty(_manager.Choices);

            // Sans appui, la réplique s'affiche jusqu'au bout.
            yield return new WaitForSecondsRealtime(2f);
            Assert.IsFalse(_manager.IsTyping);
            Assert.IsTrue(_manager.IsOpen, "La dernière réplique attend une validation.");

            yield return Press(Key.Enter);
            AssertClosed(completed: true);
        }

        [UnityTest]
        public IEnumerator Gamepad_SelectsSecondChoice_EndsWithoutLeakingTheButton()
        {
            int interactions = 0;
            _player.GetComponent<PlayerInputReader>().InteractPressed += () => interactions++;
            Assert.IsTrue(_manager.Open(_dialogue));
            yield return null;
            yield return Press(GamepadButton.South);
            Assert.AreEqual(2, _manager.Choices.Count);

            yield return Press(GamepadButton.DpadDown);
            Assert.AreSame(_manager.Choices[1].gameObject, EventSystem.current.currentSelectedGameObject);
            yield return Press(GamepadButton.South);
            AssertClosed(completed: true);
            Assert.AreEqual(0, interactions, "Le bouton sud qui valide ne doit pas interagir avec le monde.");
        }

        [UnityTest]
        public IEnumerator Player_FrozenDuringDialogue_MovesAfter()
        {
            Assert.IsTrue(_manager.Open(_dialogue));
            yield return null;
            InputSystem.QueueStateEvent(_gamepad, new GamepadState { leftStick = Vector2.up });
            Vector3 before = _player.transform.position;
            yield return new WaitForSeconds(0.5f);
            // À l'horizontale : le CharacterController peut encore se caler au sol (0,08 m de skinWidth).
            Vector3 moved = Vector3.ProjectOnPlane(_player.transform.position - before, Vector3.up);
            Assert.Less(moved.magnitude, 0.05f, "Le joueur doit rester figé.");
            Assert.AreEqual(1f, Time.timeScale, "Le monde continue de vivre.");

            InputSystem.QueueStateEvent(_gamepad, new GamepadState());
            yield return null;
            yield return Press(Key.Escape);
            AssertClosed(completed: false);

            InputSystem.QueueStateEvent(_gamepad, new GamepadState { leftStick = Vector2.up });
            yield return new WaitForSeconds(0.5f);
            Assert.Greater(Vector3.Distance(before, _player.transform.position), 0.3f, "Le joueur doit être libéré.");
        }

        [UnityTest]
        public IEnumerator PlayerDeath_ClosesDialogue()
        {
            Assert.IsTrue(_manager.Open(_dialogue));
            yield return null;
            _gameState.SetState(GameState.Dead);
            yield return null;
            Assert.IsFalse(_manager.IsOpen);
            Assert.AreEqual(GameState.Dead, _gameState.Current);
            Assert.AreEqual(1, _ended.Count);
            Assert.IsFalse(_ended[0].completed);
        }

        [UnityTest]
        public IEnumerator BrokenLink_IsReported_AndFreesPlayer()
        {
            _dialogue.lines[0].choices[0].nextLineId = "absente";
            Assert.IsTrue(_manager.Open(_dialogue));
            yield return null;
            _manager.Advance();
            LogAssert.Expect(LogType.Error, "[DialogueManager] Dialogue_Test : réplique 'absente' introuvable.");
            _manager.Choose(0);
            AssertClosed(completed: false);
        }

        [UnityTest]
        public IEnumerator Box_StaysOnScreen_WithLongLineAndChoices()
        {
            string longText = string.Join(" ", System.Linq.Enumerable.Repeat("La Zone ne rend jamais ce qu'elle prend.", 10));
            _dialogue.lines[0].text = longText;
            _dialogue.lines[0].choices[0].text = longText.Substring(0, 160);
            Assert.IsTrue(_manager.Open(_dialogue));
            yield return null;
            _manager.Advance();
            yield return null;

            var box = (RectTransform)_manager.transform.Find("Content/Box");
            var corners = new Vector3[4];
            box.GetWorldCorners(corners);
            var canvasRect = ((RectTransform)box.GetComponentInParent<Canvas>().transform);
            float bottom = canvasRect.InverseTransformPoint(corners[0]).y - canvasRect.rect.yMin;
            float top = canvasRect.InverseTransformPoint(corners[1]).y - canvasRect.rect.yMin;
            Assert.That(bottom, Is.InRange(0f, 100f), "La boîte est en bas de l'écran.");
            Assert.Less(top, canvasRect.rect.height, "La boîte ne sort pas de l'écran.");
            foreach (var text in box.GetComponentsInChildren<Text>())
                Assert.GreaterOrEqual(text.rectTransform.rect.height + 0.5f, text.preferredHeight, $"{text.name} est coupé.");
        }

        [UnityTest]
        public IEnumerator UnavailableChoice_IsHidden_AndTheOthersKeepTheirTarget()
        {
            DialogueChoice hidden = _dialogue.lines[0].choices[1];
            hidden.conditions = new[] { new DialogueCondition { type = DialogueConditionType.Flag, flag = "habitue" } };
            _dialogue.lines[0].choices = new[] { hidden, _dialogue.lines[0].choices[0] };
            Assert.IsTrue(_manager.Open(_dialogue));
            yield return null;
            _manager.Advance();
            Assert.AreEqual(1, _manager.Choices.Count, "Le choix sans son drapeau est masqué.");
            Assert.AreEqual("Des nouvelles.", _manager.Choices[0].GetComponentInChildren<Text>().text);
            _manager.Choose(0);
            Assert.AreSame(_dialogue.lines[1], _manager.CurrentLine);

            _manager.Advance();
            _manager.Advance();
            DialogueFlags.Set("habitue");
            Assert.IsTrue(_manager.Open(_dialogue));
            yield return null;
            _manager.Advance();
            Assert.AreEqual(2, _manager.Choices.Count, "Le drapeau posé rend le choix.");
        }

        [UnityTest]
        public IEnumerator Effect_AppliesOnce_EvenWhenTheChoiceIsTakenAgain()
        {
            InventoryManager inventory = PlayerInventory(slots: 12);
            ItemData gift = Gift();
            DialogueChoice choice = _dialogue.lines[0].choices[0];
            choice.nextLineId = "accueil"; // la réplique se propose à nouveau
            choice.effects = new[] { new DialogueEffect { type = DialogueEffectType.GiveItem, item = gift } };

            Assert.IsTrue(_manager.Open(_dialogue));
            yield return null;
            _manager.Advance();
            _manager.Choose(0);
            _manager.Choose(0);
            Assert.AreEqual(1, inventory.Count(gift), "Un double appui ne donne pas deux objets.");
            _manager.Advance();
            _manager.Choose(0);
            Assert.AreEqual(1, inventory.Count(gift), "Reprendre le choix ne redonne rien.");

            choice.repeatEffects = true;
            _manager.Advance();
            _manager.Choose(0);
            Assert.AreEqual(2, inventory.Count(gift), "Effets répétables : l'objet est redonné.");
        }

        [UnityTest]
        public IEnumerator GiftThatDoesNotFit_KeepsTheChoice()
        {
            InventoryManager inventory = PlayerInventory(slots: 1);
            ItemData gift = Gift();
            Assert.IsTrue(inventory.TryAdd(gift));
            _dialogue.lines[0].choices[0].effects = new[] { new DialogueEffect { type = DialogueEffectType.GiveItem, item = gift } };

            Assert.IsTrue(_manager.Open(_dialogue));
            yield return null;
            _manager.Advance();
            _manager.Choose(0);
            Assert.AreSame(_dialogue.lines[0], _manager.CurrentLine, "Le dialogue attend un autre choix.");
            Assert.AreEqual(2, _manager.Choices.Count);

            inventory.Remove(gift);
            _manager.Choose(0);
            Assert.AreSame(_dialogue.lines[1], _manager.CurrentLine);
            Assert.AreEqual(1, inventory.Count(gift));
        }

        [UnityTest]
        public IEnumerator Retry_RestoresFlags()
        {
            DialogueFlags.Set("avant");
            var go = new GameObject("Checkpoints");
            _created.Add(go);
            var checkpoints = go.AddComponent<CheckpointSystem>();
            yield return null;
            Assert.IsTrue(checkpoints.HasSave);
            DialogueFlags.Set("apres");
            checkpoints.Restore();
            Assert.IsTrue(DialogueFlags.IsSet("avant"));
            Assert.IsFalse(DialogueFlags.IsSet("apres"), "Un effet annulé par la reprise peut s'appliquer à nouveau.");
        }

        InventoryManager PlayerInventory(int slots)
        {
            var config = ScriptableObject.CreateInstance<InventoryConfig>();
            _created.Add(config);
            config.slotCount = slots;
            if (!_player.TryGetComponent(out InventoryManager inventory)) inventory = _player.AddComponent<InventoryManager>();
            inventory.Initialize(config);
            return inventory;
        }

        ItemData Gift()
        {
            var item = ScriptableObject.CreateInstance<ItemData>();
            _created.Add(item);
            var so = new SerializedObject(item);
            so.FindProperty("maxStack").intValue = 1;
            so.ApplyModifiedPropertiesWithoutUndo();
            return item;
        }

        void AssertClosed(bool completed)
        {
            Assert.IsFalse(_manager.IsOpen, "La fenêtre doit être fermée.");
            Assert.IsFalse(_manager.transform.Find("Content").gameObject.activeSelf);
            Assert.AreEqual(GameState.Playing, _gameState.Current);
            Assert.IsTrue(InputSystem.actions.FindActionMap("Player").enabled, "Le joueur doit retrouver ses commandes.");
            Assert.AreEqual(1, _ended.Count, "La fin est annoncée une seule fois.");
            Assert.AreSame(_dialogue, _ended[0].dialogue);
            Assert.AreEqual(completed, _ended[0].completed);
        }
    }
}
#endif

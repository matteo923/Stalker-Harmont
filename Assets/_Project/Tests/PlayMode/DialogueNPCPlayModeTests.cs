#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// PNJ de dialogue avec les prefabs Player et HUD : visé, il propose « Parler » ; le dialogue change après un drapeau
    /// posé par un choix ; priorité, rien à dire, rotation vers le joueur.
    /// </summary>
    public sealed class DialogueNPCPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string HudPrefabPath = "Assets/_Project/Prefabs/HUD.prefab";
        const string MetFlag = "rencontre";

        readonly List<Object> _created = new();
        GameObject _player;
        DialogueManager _manager;
        DialogueNPC _npc;
        DialogueData _first;
        DialogueData _next;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            DialogueFlags.Clear();
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(40f, 1f, 40f);
            _created.Add(floor);
            _player = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath));
            _created.Add(_player);
            var stateGo = new GameObject("GameState");
            _created.Add(stateGo);
            stateGo.AddComponent<GameStateController>();
            var hud = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath));
            _created.Add(hud);
            _manager = hud.GetComponentInChildren<DialogueManager>(true);

            _first = Dialogue("Dialogue_Premier");
            _first.lines[0].choices = new[]
            {
                new DialogueChoice
                {
                    text = "Je me présente.",
                    effects = new[] { new DialogueEffect { type = DialogueEffectType.SetFlag, flag = MetFlag } },
                },
            };
            _next = Dialogue("Dialogue_Suivant");

            // Devant le joueur, de dos.
            var npcGo = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            npcGo.transform.position = new Vector3(0f, 1f, 1.5f);
            npcGo.transform.localScale = new Vector3(1.4f, 1f, 1f);
            _created.Add(npcGo);
            _npc = npcGo.AddComponent<DialogueNPC>();
            SetDialogues((_first, 0, null), (_next, 10, MetFlag));
            yield return new WaitForSeconds(0.3f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            DialogueFlags.Clear();
            foreach (var o in _created) if (o != null) Object.Destroy(o);
            _created.Clear();
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Dialogue_Changes_AfterFlagSetByChoice()
        {
            IInteractable aimed = _player.GetComponent<PlayerInteractor>().Current;
            Assert.AreSame(_npc, aimed, "Le PNJ devant le joueur doit être visé.");
            Assert.AreEqual("Parler", aimed.Prompt);

            aimed.Interact(_player);
            Assert.IsTrue(_manager.IsOpen);
            Assert.AreSame(_first.lines[0], _manager.CurrentLine);
            yield return null;
            _manager.Advance();
            _manager.Choose(0);
            Assert.IsFalse(_manager.IsOpen);
            Assert.IsTrue(DialogueFlags.IsSet(MetFlag));
            yield return null;

            _npc.Interact(_player);
            Assert.IsTrue(_manager.IsOpen);
            Assert.AreSame(_next.lines[0], _manager.CurrentLine, "Le drapeau posé change le dialogue.");
        }

        [UnityTest]
        public IEnumerator Select_HighestPriority_ThenListOrder_OrNothing()
        {
            DialogueFlags.Set(MetFlag);
            SetDialogues((_next, 10, MetFlag), (_first, 0, null));
            Assert.AreSame(_next, _npc.SelectDialogue(_player), "La priorité l'emporte sur l'ordre.");
            SetDialogues((_first, 5, null), (_next, 5, null));
            Assert.AreSame(_first, _npc.SelectDialogue(_player), "À égalité, le premier de la liste.");

            SetDialogues((_next, 0, "absent"), (null, 50, null));
            Assert.IsNull(_npc.SelectDialogue(_player));
            Assert.IsFalse(_npc.CanInteract(_player), "Rien à dire : pas de « Parler ».");
            _npc.Interact(_player);
            Assert.IsFalse(_manager.IsOpen);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Interact_TurnsTowardsPlayer_StayingUpright()
        {
            Assert.Greater(AngleToPlayer(), 150f);
            _npc.Interact(_player);
            yield return null;
            Assert.Greater(AngleToPlayer(), 90f, "Il se tourne progressivement.");
            yield return new WaitForSeconds(1.2f);
            Assert.Less(AngleToPlayer(), 2f);
            Assert.Less(Vector3.Angle(_npc.transform.up, Vector3.up), 0.1f);
        }

        float AngleToPlayer() => Vector3.Angle(_npc.transform.forward,
            Vector3.ProjectOnPlane(_player.transform.position - _npc.transform.position, Vector3.up));

        DialogueData Dialogue(string name)
        {
            var dialogue = ScriptableObject.CreateInstance<DialogueData>();
            _created.Add(dialogue);
            dialogue.name = name;
            dialogue.lines = new[] { new DialogueLine { id = "debut", text = name } };
            return dialogue;
        }

        void SetDialogues(params (DialogueData dialogue, int priority, string flag)[] options)
        {
            var so = new SerializedObject(_npc);
            SerializedProperty list = so.FindProperty("dialogues");
            list.arraySize = options.Length;
            for (int i = 0; i < options.Length; i++)
            {
                SerializedProperty option = list.GetArrayElementAtIndex(i);
                option.FindPropertyRelative("dialogue").objectReferenceValue = options[i].dialogue;
                option.FindPropertyRelative("priority").intValue = options[i].priority;
                SerializedProperty conditions = option.FindPropertyRelative("conditions");
                conditions.arraySize = options[i].flag == null ? 0 : 1;
                if (options[i].flag == null) continue;
                SerializedProperty condition = conditions.GetArrayElementAtIndex(0);
                condition.FindPropertyRelative("type").intValue = (int)DialogueConditionType.Flag;
                condition.FindPropertyRelative("negate").boolValue = false;
                condition.FindPropertyRelative("flag").stringValue = options[i].flag;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
#endif

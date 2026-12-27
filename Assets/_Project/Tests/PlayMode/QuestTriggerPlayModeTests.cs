#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Player;
using Harmont.Quests;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// Déclencheurs d'étape avec les prefabs Player et HUD, touche Interact réelle : zone atteinte, objet ramassé ou
    /// déjà possédé, PNJ parlé jusqu'au bout, objet activé ; rien n'avance hors de l'étape visée.
    /// </summary>
    public sealed class QuestTriggerPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string HudPrefabPath = "Assets/_Project/Prefabs/HUD.prefab";
        static readonly Vector3 FarAway = new Vector3(0f, 1f, 15f);

        readonly List<Object> _created = new();
        Keyboard _keyboard;
        GameObject _player;
        InventoryManager _inventory;
        DialogueManager _dialogues;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            QuestManager.Clear();
            DialogueFlags.Clear();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            GameObject floor = Primitive(PrimitiveType.Cube, new Vector3(0f, -0.5f, 0f));
            floor.transform.localScale = new Vector3(40f, 1f, 40f);
            _player = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath));
            _created.Add(_player);
            if (!_player.TryGetComponent(out _inventory)) _inventory = _player.AddComponent<InventoryManager>();
            _inventory.Initialize(Create<InventoryConfig>("Inventory"));
            var state = new GameObject("GameState", typeof(GameStateController));
            _created.Add(state);
            var hud = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath));
            _created.Add(hud);
            _dialogues = hud.GetComponentInChildren<DialogueManager>(true);
            yield return new WaitForSeconds(0.3f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            InputSystem.RemoveDevice(_keyboard);
            foreach (Object o in _created) if (o != null) Object.Destroy(o);
            _created.Clear();
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
            yield return null;
            QuestManager.Clear();
            DialogueFlags.Clear();
            Time.timeScale = 1f;
        }

        [UnityTest]
        public IEnumerator Reach_AdvancesOnEntry()
        {
            QuestData quest = StartQuest(Step("lieu", QuestStepType.Reach, "cave"));
            GameObject zone = Zone(FarAway);
            Trigger(zone, quest, QuestStepType.Reach, "cave");
            yield return new WaitForSeconds(0.2f);
            AssertStep(quest, "lieu");

            zone.transform.position = _player.transform.position;
            yield return new WaitForSeconds(0.2f);
            AssertStep(quest, "fin");
        }

        [UnityTest]
        public IEnumerator Reach_PlayerAlreadyInside_AdvancesWhenStepBegins()
        {
            QuestData quest = StartQuest(Step("attente", QuestStepType.Flag, null), Step("lieu", QuestStepType.Reach, "cave"));
            Trigger(Zone(_player.transform.position), quest, QuestStepType.Reach, "cave");
            yield return new WaitForSeconds(0.2f);
            AssertStep(quest, "attente");

            QuestManager.TryAdvance(quest, "attente");
            yield return new WaitForSeconds(0.2f);
            AssertStep(quest, "fin");
        }

        [UnityTest]
        public IEnumerator Collect_WorldItems_AdvancesOnceAmountIsReached()
        {
            ItemData item = Create<ItemData>("Item_Quete");
            QuestData quest = StartQuest(new QuestStep { id = "objet", type = QuestStepType.Collect, item = item, amount = 2 });
            Trigger(new GameObject("Trigger"), quest, QuestStepType.Collect);

            for (int i = 0; i < 2; i++)
            {
                AssertStep(quest, "objet");
                InFront<WorldItem>().Setup(item, 1);
                yield return PressInteract();
                Assert.AreEqual(i + 1, _inventory.Count(item), "L'objet devant le joueur doit être ramassé.");
            }
            AssertStep(quest, "fin");
        }

        [UnityTest]
        public IEnumerator Collect_ItemAlreadyOwned_AdvancesWhenStepBegins()
        {
            ItemData item = Create<ItemData>("Item_Quete");
            Assert.IsTrue(_inventory.TryAdd(item));
            QuestData quest = StartQuest(
                Step("attente", QuestStepType.Flag, null),
                new QuestStep { id = "objet", type = QuestStepType.Collect, item = item });
            Trigger(new GameObject("Trigger"), quest, QuestStepType.Collect);
            yield return null;
            AssertStep(quest, "attente");

            QuestManager.TryAdvance(quest, "attente");
            yield return null;
            yield return null;
            AssertStep(quest, "fin");
            Assert.AreEqual(1, _inventory.Count(item), "L'objet reste au joueur.");
        }

        [UnityTest]
        public IEnumerator Collect_StartsQuest_OnlyWhenAsked()
        {
            ItemData item = Create<ItemData>("Item_Quete");
            QuestData Quest(string id)
            {
                var quest = Create<QuestData>(id);
                quest.id = id;
                quest.title = id;
                quest.steps = new[]
                {
                    new QuestStep { id = "objet", objective = "Objet", type = QuestStepType.Collect, item = item },
                    new QuestStep { id = "fin", objective = "Fin", type = QuestStepType.Reach, targetId = "fin" },
                };
                return quest;
            }
            QuestData started = Quest("Quest_Demarree"), ignored = Quest("Quest_Ignoree");
            var trigger = new GameObject("Trigger");
            _created.Add(trigger);
            trigger.AddComponent<QuestTrigger>().Setup(started, QuestStepType.Collect, newStartsQuest: true);
            trigger.AddComponent<QuestTrigger>().Setup(ignored, QuestStepType.Collect);
            yield return null;
            Assert.AreEqual(QuestStatus.NotStarted, QuestManager.GetStatus(started));

            InFront<WorldItem>().Setup(item, 1);
            yield return PressInteract();
            yield return null;
            AssertStep(started, "fin");
            Assert.AreEqual(QuestStatus.NotStarted, QuestManager.GetStatus(ignored));
        }

        [UnityTest]
        public IEnumerator Talk_AdvancesWhenDialogueIsCompleted_NotInterrupted_NorWithAnotherNpc()
        {
            QuestData quest = StartQuest(Step("parler", QuestStepType.Talk, "barman"));
            DialogueData dialogue = Create<DialogueData>("Dialogue");
            dialogue.lines = new[] { new DialogueLine { id = "debut", text = "Salut." } };
            DialogueNPC npc = Npc(InFront<DialogueNPC>(), dialogue);
            Trigger(npc.gameObject, quest, QuestStepType.Talk, "barman");
            DialogueNPC other = Npc(Primitive(PrimitiveType.Capsule, FarAway).AddComponent<DialogueNPC>(), dialogue);

            other.Interact(_player);
            yield return FinishDialogue();
            AssertStep(quest, "parler");

            yield return PressInteract();
            Assert.IsTrue(_dialogues.IsOpen, "Le PNJ devant le joueur doit parler.");
            AssertStep(quest, "parler");
            yield return Press(Key.Escape);
            Assert.IsFalse(_dialogues.IsOpen);
            AssertStep(quest, "parler");

            yield return PressInteract();
            yield return FinishDialogue();
            AssertStep(quest, "fin");
        }

        [UnityTest]
        public IEnumerator Interact_AdvancesOnlyForTheTargetOfTheCurrentStep()
        {
            QuestData quest = StartQuest(
                Step("attente", QuestStepType.Flag, null),
                Step("levier", QuestStepType.Interact, "levier"));
            var lever = InFront<DebugInteractable>();
            Trigger(lever.gameObject, quest, QuestStepType.Interact, "levier");

            yield return PressInteract();
            AssertStep(quest, "attente");
            QuestManager.TryAdvance(quest, "attente");
            yield return null;
            AssertStep(quest, "levier"); // activé trop tôt : à refaire

            lever.transform.position += Vector3.right * 10f;
            var other = InFront<DebugInteractable>();
            yield return PressInteract();
            AssertStep(quest, "levier");

            Object.Destroy(other.gameObject);
            lever.transform.position -= Vector3.right * 10f;
            yield return PressInteract();
            AssertStep(quest, "fin");
        }

        [UnityTest]
        public IEnumerator Interact_LockedDoor_DoesNotCount()
        {
            QuestData quest = StartQuest(Step("porte", QuestStepType.Interact, "porte"));
            var door = InFront<Door>();
            Trigger(door.gameObject, quest, QuestStepType.Interact, "porte");
            Assert.IsTrue(door.Lock());
            yield return PressInteract();
            AssertStep(quest, "porte");

            door.Unlock();
            yield return PressInteract();
            AssertStep(quest, "fin");
        }

        [UnityTest]
        public IEnumerator FindProblem_ReportsUnusableSettings()
        {
            QuestData quest = StartQuest(Step("lieu", QuestStepType.Reach, "cave"));
            var go = new GameObject("Trigger");
            _created.Add(go);
            go.SetActive(false);
            var trigger = go.AddComponent<QuestTrigger>();
            Assert.IsNotNull(trigger.FindProblem(), "Sans quête.");
            trigger.Setup(quest, QuestStepType.Reach, "cave");
            Assert.IsNotNull(trigger.FindProblem(), "Sans zone.");
            go.AddComponent<BoxCollider>().isTrigger = true;
            Assert.IsNull(trigger.FindProblem());
            trigger.Setup(quest, QuestStepType.Reach, "grotte");
            Assert.IsNotNull(trigger.FindProblem(), "Cible inconnue de la quête.");
            trigger.Setup(quest, QuestStepType.Flag);
            Assert.IsNotNull(trigger.FindProblem(), "Flag non géré.");
            yield return null;
        }

        static void AssertStep(QuestData quest, string id) =>
            Assert.AreEqual(id, QuestManager.GetCurrentStep(quest)?.id);

        static QuestStep Step(string id, QuestStepType type, string target) =>
            new QuestStep { id = id, type = type, targetId = target, flag = type == QuestStepType.Flag ? id : null };

        /// <summary>Quête démarrée ; une étape « fin », jamais franchie, suit <paramref name="steps"/>.</summary>
        QuestData StartQuest(params QuestStep[] steps)
        {
            var quest = Create<QuestData>("Quest_Test");
            quest.id = "test";
            quest.steps = new List<QuestStep>(steps) { Step("fin", QuestStepType.Flag, null) }.ToArray();
            Assert.IsTrue(QuestManager.TryStart(quest));
            return quest;
        }

        void Trigger(GameObject go, QuestData quest, QuestStepType type, string target = null)
        {
            if (!_created.Contains(go)) _created.Add(go);
            go.AddComponent<QuestTrigger>().Setup(quest, type, target);
        }

        GameObject Zone(Vector3 position)
        {
            var zone = new GameObject("Zone", typeof(BoxCollider));
            _created.Add(zone);
            zone.transform.position = position;
            var box = zone.GetComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = Vector3.one * 3f;
            return zone;
        }

        GameObject Primitive(PrimitiveType type, Vector3 position)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.transform.position = position;
            _created.Add(go);
            return go;
        }

        /// <summary>Cube à hauteur d'homme devant le joueur, donc visé.</summary>
        T InFront<T>() where T : Component
        {
            GameObject go = Primitive(PrimitiveType.Cube, new Vector3(0f, 1f, 1.5f));
            go.transform.localScale = new Vector3(1.4f, 2f, 0.5f);
            return go.AddComponent<T>();
        }

        static DialogueNPC Npc(DialogueNPC npc, DialogueData dialogue)
        {
            var so = new SerializedObject(npc);
            SerializedProperty list = so.FindProperty("dialogues");
            list.arraySize = 1;
            list.GetArrayElementAtIndex(0).FindPropertyRelative("dialogue").objectReferenceValue = dialogue;
            so.ApplyModifiedPropertiesWithoutUndo();
            return npc;
        }

        IEnumerator FinishDialogue()
        {
            Assert.IsTrue(_dialogues.IsOpen);
            yield return null;
            _dialogues.Advance(); // complète la réplique
            _dialogues.Advance(); // termine
            Assert.IsFalse(_dialogues.IsOpen);
            yield return null;
        }

        IEnumerator PressInteract()
        {
            yield return new WaitForSeconds(0.1f); // le temps de viser l'objet
            yield return Press(Key.F);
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

        T Create<T>(string name) where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            asset.name = name;
            _created.Add(asset);
            return asset;
        }
    }
}
#endif

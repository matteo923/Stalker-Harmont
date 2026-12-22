#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using Harmont.AI;
using Harmont.Core;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// Stalker blessé dans Test_Stalkers : sans rien à donner il demande de l'aide ; une conserve ou une trousse donnée
    /// à la touche Interact rapporte 10 de morale, un merci et un petit objet, une seule fois ; inventaire plein, le
    /// cadeau attend ; mort, il se fouille ; une reprise de partie rend l'objet et la demande.
    /// </summary>
    public sealed class FriendlyStalkerPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/Test_Stalkers.unity";
        const string ItemsFolder = "Assets/_Project/ScriptableObjects/Items/";

        Scene _scene;
        Keyboard _keyboard;
        GameObject _player;
        PlayerInteractor _interactor;
        InventoryManager _inventory;
        FriendlyStalkerAI _npc;
        ItemData _conserve, _medkit, _bandage;

        static float Moral => MoralManager.Instance.Score;
        static int Helps => MoralManager.Instance.History.Count(c => c.reason == "Helped wounded stalker");

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath,
                new LoadSceneParameters(LoadSceneMode.Additive));
            Assert.IsNotNull(load, $"{ScenePath} introuvable (Tools/Harmont/Build Stalker Test).");
            while (!load.isDone) yield return null;
            _scene = SceneManager.GetSceneByPath(ScenePath);
            SceneManager.SetActiveScene(_scene);
            _keyboard = InputSystem.AddDevice<Keyboard>();
            foreach (HostileStalkerAI stalker in Object.FindObjectsByType<HostileStalkerAI>())
                stalker.gameObject.SetActive(false);
            _interactor = Object.FindAnyObjectByType<PlayerInteractor>();
            _player = _interactor.gameObject;
            _inventory = _player.GetComponent<InventoryManager>();
            _npc = Object.FindAnyObjectByType<FriendlyStalkerAI>();
            Assert.IsNotNull(_npc, "Stalker blessé absent (Tools/Harmont/Build Friendly Stalker, Build Stalker Test).");
            _conserve = Load("Item_Conserve");
            _medkit = Load("Item_Medkit");
            _bandage = Load("Item_Bandage");
            yield return new WaitForSeconds(0.2f);
            Empty();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            InputSystem.RemoveDevice(_keyboard);
            if (MoralManager.Instance != null) Object.Destroy(MoralManager.Instance.gameObject); // persistant
            AsyncOperation unload = SceneManager.UnloadSceneAsync(_scene);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            yield return null;
        }

        static ItemData Load(string asset)
        {
            var item = AssetDatabase.LoadAssetAtPath<ItemData>($"{ItemsFolder}{asset}.asset");
            Assert.IsNotNull(item, $"{asset} introuvable (Tools/Harmont/Build Items).");
            return item;
        }

        void Empty()
        {
            foreach (InventoryStack stack in _inventory.Stacks.ToList()) _inventory.Remove(stack.Item, stack.Amount);
        }

        /// <summary>Joueur à 1 m devant le blessé, caméra à hauteur d'épaule tournée vers son buste.</summary>
        IEnumerator LookAtNpc()
        {
            _player.GetComponent<PlayerCameraController>().enabled = false;
            Camera view = _player.GetComponentInChildren<Camera>();
            if (view.GetComponent("CinemachineBrain") is Behaviour brain) brain.enabled = false;
            var controller = _player.GetComponent<CharacterController>();
            controller.enabled = false;
            _player.transform.position = _npc.transform.position + _npc.transform.forward;
            controller.enabled = true;
            Physics.SyncTransforms();
            view.transform.position = _player.transform.position + Vector3.up * 1.6f;
            view.transform.LookAt(_npc.transform.position + Vector3.up * 1.1f);
            yield return null;
            yield return null;
        }

        IEnumerator PressInteract()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.F));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator Wounded_IsFriendly_AndAsksForHelp()
        {
            var health = _npc.GetComponent<NPCHealth>();
            Assert.AreEqual(Faction.Friendly, health.Faction);
            Assert.Less(health.Current, 100f, "blessé attendu");
            yield return LookAtNpc();
            Assert.AreSame(_npc, _interactor.Current, "blessé non visé");
            Assert.AreEqual(_npc.Config.requestText, _npc.Prompt);

            float before = Moral;
            yield return PressInteract();
            Assert.IsFalse(_npc.Helped, "aidé sans rien donner");
            Assert.AreEqual(before, Moral);
        }

        [UnityTest]
        public IEnumerator Giving_RewardsOnce([Values("Item_Conserve", "Item_Medkit")] string asset)
        {
            ItemData item = Load(asset);
            Assert.IsTrue(_inventory.TryAdd(item, 2));
            float before = Moral;
            yield return LookAtNpc();
            StringAssert.Contains(item.DisplayName, _npc.Prompt);

            yield return PressInteract();
            Assert.IsTrue(_npc.Helped);
            Assert.AreEqual(1, _inventory.Count(item));
            Assert.AreEqual(1, _inventory.Count(_bandage), "petit objet non offert");
            Assert.AreEqual(before + 10f, Moral, 0.001f);
            Assert.AreSame(_npc, _interactor.Current);
            Assert.AreEqual(string.Format(_npc.Config.thanksFormat, _bandage.DisplayName), _npc.Prompt, "aucun merci");

            yield return PressInteract(); // pendant le merci
            _npc.Interact(_player);
            Assert.AreEqual(1, _inventory.Count(item), "aide répétée");
            Assert.AreEqual(1, _inventory.Count(_bandage), "cadeau répété");
            Assert.AreEqual(before + 10f, Moral, 0.001f, "morale répétée");
            Assert.AreEqual(1, Helps);

            yield return new WaitForSeconds(_npc.Config.thanksDuration);
            Assert.IsNull(_interactor.Current, "il demande encore");
        }

        [UnityTest]
        public IEnumerator FullInventory_KeepsTheGiftWaiting()
        {
            Assert.IsTrue(_inventory.TryAdd(_conserve, 2)); // la case reste prise après le don
            ItemData ammo = Load("Item_PistolAmmo");
            while (_inventory.TryAdd(ammo, ammo.MaxStack)) { }
            Assert.IsFalse(_inventory.CanFit(_bandage), "inventaire plein attendu");
            float before = Moral;

            _npc.Interact(_player);
            _npc.Interact(_player);
            Assert.IsTrue(_npc.GiftPending);
            Assert.AreEqual(1, _inventory.Count(_conserve));
            Assert.AreEqual(before + 10f, Moral, 0.001f);

            Assert.IsTrue(_inventory.Remove(ammo, ammo.MaxStack));
            Assert.IsTrue(_npc.CanInteract(_player));
            _npc.Interact(_player);
            Assert.IsFalse(_npc.GiftPending);
            Assert.AreEqual(1, _inventory.Count(_bandage));
            Assert.AreEqual(before + 10f, Moral, 0.001f, "morale répétée");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Dead_IsSearched_NotHelped()
        {
            Assert.IsTrue(_inventory.TryAdd(_medkit));
            _npc.GetComponent<NPCHealth>().TakeDamage(new DamageInfo(1000f, DamageType.Physical, _player,
                _npc.transform.position + Vector3.up));
            Assert.IsFalse(_npc.CanInteract(_player));
            Assert.IsTrue(_npc.GetComponent<LootContainer>().CanInteract(_player), "cadavre non fouillable");

            var ragdoll = _npc.GetComponent<Harmont.Combat.Ragdoll>();
            float limit = Time.time + 6f;
            while (!ragdoll.IsSettled && Time.time < limit) yield return null;
            Vector3 body = ragdoll.Parts[0].bone.position;
            yield return LookAtNpc();
            Camera view = _player.GetComponentInChildren<Camera>();
            view.transform.LookAt(body);
            yield return null;
            yield return null;
            Assert.AreSame(_npc.GetComponent<LootContainer>(), _interactor.Current, "cadavre non visé");
        }

        [UnityTest]
        public IEnumerator Retry_RestoresTheRequest()
        {
            var checkpoints = Object.FindAnyObjectByType<CheckpointSystem>();
            var checkpoint = Object.FindAnyObjectByType<Checkpoint>();
            Assert.IsTrue(_inventory.TryAdd(_conserve));
            checkpoints.Reach(checkpoint);
            float before = Moral;

            _npc.Interact(_player);
            Assert.IsTrue(_npc.Helped);
            checkpoints.Restore();
            Assert.IsFalse(_npc.Helped, "conserve rendue mais aide gardée");
            Assert.AreEqual(1, _inventory.Count(_conserve));
            Assert.AreEqual(before, Moral, 0.001f);

            _npc.Interact(_player);
            checkpoints.Reach(checkpoint); // aide enregistrée
            checkpoints.Restore();
            Assert.IsTrue(_npc.Helped);
            Assert.AreEqual(before + 10f, Moral, 0.001f);
            Assert.AreEqual(1, Helps);
            yield return null;
        }
    }
}
#endif

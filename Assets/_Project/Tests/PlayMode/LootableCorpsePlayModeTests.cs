#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using Harmont.AI;
using Harmont.Combat;
using Harmont.Core;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.UI;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// Cadavres fouillables dans Test_Stalkers : un Vautour vivant ne se fouille pas ; abattu, il est visé par le joueur,
    /// ouvert à la touche Interact et vidé par « Tout prendre » ; une reprise de partie lui rend son butin.
    /// </summary>
    public sealed class LootableCorpsePlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/Test_Stalkers.unity";

        Scene _scene;
        Keyboard _keyboard;
        GameObject _player, _npc;
        PlayerInteractor _interactor;
        LootableCorpse _corpse;
        LootContainer _container;
        InventoryManager _inventory;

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

            _interactor = Object.FindAnyObjectByType<PlayerInteractor>();
            _player = _interactor.gameObject;
            _inventory = _player.GetComponent<InventoryManager>();
            foreach (HostileStalkerAI stalker in Object.FindObjectsByType<HostileStalkerAI>())
            {
                stalker.enabled = false; // ni ronde ni tir
                if (stalker.name == "Stalker_1") _npc = stalker.gameObject;
                else stalker.gameObject.SetActive(false);
            }
            _npc.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _corpse = _npc.GetComponent<LootableCorpse>();
            Assert.IsNotNull(_corpse, "LootableCorpse absent du prefab (Tools/Harmont/Build NPC Stalker).");
            _container = _corpse.Container;
            yield return new WaitForSeconds(0.2f);

            // Butin connu : la première graine qui donne au moins deux objets.
            _corpse.Fill(Enumerable.Range(1, 1000).First(seed => _corpse.Table.Roll(seed).Count >= 2));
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
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
            yield return null;
        }

        static string Describe(InventoryManager inventory) =>
            string.Join(", ", inventory.Stacks.Select(s => $"{s.Item.name} x{s.Amount}"));

        void Kill() => _npc.GetComponent<NPCHealth>().TakeDamage(new DamageInfo(1000f, DamageType.Physical, _player,
            _npc.transform.position + new Vector3(0f, 1.25f, 0.15f)));

        /// <summary>Joueur à 1 m du point visé, caméra à hauteur d'épaule tournée vers lui.</summary>
        IEnumerator LookAt(Vector3 target)
        {
            _player.GetComponent<PlayerCameraController>().enabled = false;
            Camera view = _player.GetComponent<WeaponController>().ViewCamera;
            if (view.GetComponent("CinemachineBrain") is Behaviour brain) brain.enabled = false;
            var controller = _player.GetComponent<CharacterController>();
            controller.enabled = false;
            _player.transform.position = new Vector3(target.x, 0f, target.z - 1f);
            controller.enabled = true;
            Physics.SyncTransforms();
            view.transform.position = _player.transform.position + Vector3.up * 1.6f;
            view.transform.LookAt(target);
            yield return null;
            yield return null;
        }

        IEnumerator WaitSettled()
        {
            var ragdoll = _npc.GetComponent<Ragdoll>();
            float limit = Time.time + 6f;
            while (!ragdoll.IsSettled && Time.time < limit) yield return null;
            Assert.IsTrue(ragdoll.IsSettled, "la chute ne finit pas");
        }

        [UnityTest]
        public IEnumerator LivingNpc_CannotBeSearched()
        {
            yield return LookAt(_npc.transform.position + Vector3.up * 1.1f);
            Assert.IsNull(_interactor.Current, "un vivant ne se fouille pas");
            Assert.IsFalse(_container.CanInteract(_player));
        }

        [UnityTest]
        public IEnumerator ShotNpc_IsSearched_AndEmptied()
        {
            Kill();
            yield return WaitSettled();
            yield return LookAt(_npc.GetComponent<Ragdoll>().Parts[0].bone.position);
            Assert.AreSame(_container, _interactor.Current, "cadavre non visé");
            StringAssert.Contains(_container.DisplayName, _container.Prompt);
            Assert.IsFalse(_container.IsEmpty);

            var loot = _container.Inventory.Stacks.Select(s => (s.Item, total: _inventory.Count(s.Item) + s.Amount)).ToList();
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.F));
            yield return null;
            yield return null;
            var ui = Object.FindAnyObjectByType<TransferUI>(FindObjectsInactive.Include);
            Assert.IsTrue(ui.IsOpen, "écran de transfert fermé");
            Assert.AreSame(_container, ui.Container);

            ui.TakeAll();
            Assert.IsTrue(_container.IsEmpty, "« Tout prendre » laisse du butin");
            foreach (var (item, total) in loot) Assert.AreEqual(total, _inventory.Count(item), item.name);
            ui.Close();
        }

        [UnityTest]
        public IEnumerator Retry_GivesTheLootBackToTheCorpse()
        {
            var checkpoints = Object.FindAnyObjectByType<CheckpointSystem>();
            checkpoints.Reach(Object.FindAnyObjectByType<Checkpoint>()); // PNJ encore vivant
            string loot = Describe(_container.Inventory), before = Describe(_inventory);

            Kill();
            Assert.IsTrue(_container.CanInteract(_player));
            foreach (InventoryStack stack in _container.Inventory.Stacks.ToList())
            {
                Assert.IsTrue(_inventory.TryAdd(stack.Item, stack.Amount));
                Assert.IsTrue(_container.Inventory.Remove(stack.Item, stack.Amount));
            }
            checkpoints.Restore();
            Assert.AreEqual(before, Describe(_inventory));
            Assert.AreEqual(loot, Describe(_container.Inventory), "butin perdu à la reprise");
            Assert.IsTrue(_container.CanInteract(_player), "cadavre refermé");
            yield return null;
        }
    }
}
#endif

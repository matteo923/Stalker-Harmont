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
    /// Fouiller un innocent (Neutre, Amical) coûte 10 de morale une fois par cadavre, jamais un hostile.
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
            Assert.IsFalse(_npc.GetComponent<NPCHealth>().IsDead, "tué après le point : il doit revivre");
            Assert.IsFalse(_container.CanInteract(_player), "un vivant ne se fouille pas");
            yield return null;
        }

        /// <summary>Tué après le point : il se relève à sa place, armé, marche, et peut mourir de nouveau.</summary>
        [UnityTest]
        public IEnumerator Retry_RevivesTheNpc_AsHeWas()
        {
            var checkpoints = Object.FindAnyObjectByType<CheckpointSystem>();
            var health = _npc.GetComponent<NPCHealth>();
            var weapon = _npc.GetComponent<NPCWeapon>();
            var ragdoll = _npc.GetComponent<Ragdoll>();
            var locomotion = _npc.GetComponent<NPCLocomotion>();
            health.TakeDamage(new DamageInfo(10f, DamageType.Chemical));
            float wounded = health.Current;
            Vector3 position = _npc.transform.position;
            Transform hand = weapon.Muzzle.parent.parent;
            checkpoints.Reach(Object.FindAnyObjectByType<Checkpoint>());

            for (int round = 0; round < 2; round++)
            {
                Kill();
                yield return WaitSettled();
                Assert.IsTrue(weapon.DroppedPose.HasValue);
                checkpoints.Restore();
                yield return null;
                yield return null;

                Assert.IsFalse(health.IsDead);
                Assert.AreEqual(wounded, health.Current, 1e-3f);
                Assert.IsFalse(ragdoll.IsActive);
                Assert.Less(Vector3.Distance(position, _npc.transform.position), 0.1f, "place");
                Assert.IsTrue(weapon.enabled && !weapon.DroppedPose.HasValue, "arme non reprise");
                Assert.AreSame(hand, weapon.Muzzle.parent.parent, "arme hors de la main");
                Assert.IsEmpty(_npc.GetComponentsInChildren<Rigidbody>().Where(b => !b.isKinematic), "physique restante");
                Assert.IsTrue(_npc.GetComponent<Collider>().enabled && health.HeadCollider.enabled, "intouchable");
                Assert.IsTrue(_npc.GetComponent<NPCPerception>().enabled, "aveugle");
                Assert.IsFalse(_npc.GetComponent<HostileStalkerAI>().enabled, "IA coupée au point : elle doit le rester");
            }
            Assert.IsTrue(locomotion.MoveTo(position + _npc.transform.forward * 2f), "ne marche plus");
            yield return new WaitForSeconds(1f);
            Assert.Greater(Vector3.Distance(position, _npc.transform.position), 0.5f, "immobile");
        }

        /// <summary>Blessé et déplacé après le point, arme lâchée en fuyant, sans mourir : tout est rendu, l'alerte oubliée.</summary>
        [UnityTest]
        public IEnumerator Retry_RestoresTheLivingNpc()
        {
            var checkpoints = Object.FindAnyObjectByType<CheckpointSystem>();
            var health = _npc.GetComponent<NPCHealth>();
            var ai = _npc.GetComponent<HostileStalkerAI>();
            var weapon = _npc.GetComponent<NPCWeapon>();
            var perception = _npc.GetComponent<NPCPerception>();
            ai.SetPatrol(); // reste sur place
            ai.enabled = true;
            float before = health.Current;
            Vector3 position = _npc.transform.position;
            checkpoints.Reach(Object.FindAnyObjectByType<Checkpoint>());

            EventBus.Publish(new NoiseEmitted(position + Vector3.right * 5f, 50f));
            health.TakeDamage(new DamageInfo(before - 1f, DamageType.Chemical));
            yield return new WaitForSeconds(1.5f);
            Assert.IsFalse(health.IsDead);
            Assert.AreEqual(HostileStalkerState.Flee, ai.State);
            Assert.IsTrue(weapon.DroppedPose.HasValue, "arme gardée en fuyant");
            Assert.Greater(Vector3.Distance(position, _npc.transform.position), 0.5f, "n'a pas fui");

            checkpoints.Restore();
            Assert.AreEqual(before, health.Current, 1e-3f);
            Assert.Less(Vector3.Distance(position, _npc.transform.position), 0.1f, "place");
            Assert.IsTrue(weapon.enabled && !weapon.DroppedPose.HasValue, "arme non reprise");
            Assert.AreEqual(HostileStalkerState.Patrol, ai.State);
            Assert.IsTrue(ai.enabled);
            Assert.IsNull(perception.LastHeardPosition, "bruit retenu");
            yield return null;
            Assert.AreNotEqual(HostileStalkerState.Flee, ai.State);
        }

        /// <summary>Mort avant le point : il le reste.</summary>
        [UnityTest]
        public IEnumerator Retry_LeavesTheAlreadyDead()
        {
            var checkpoints = Object.FindAnyObjectByType<CheckpointSystem>();
            Kill();
            checkpoints.Reach(Object.FindAnyObjectByType<Checkpoint>());
            checkpoints.Restore();
            yield return null;
            Assert.IsTrue(_npc.GetComponent<NPCHealth>().IsDead);
            Assert.IsTrue(_container.CanInteract(_player));
        }

        static float Moral => MoralManager.Instance.Score;

        static int InnocentPenalties => MoralManager.Instance.History.Count(c => c.reason == "Looted innocent");

        void TakeOne() => Assert.IsTrue(_container.Inventory.Remove(_container.Inventory.Stacks[0].Item));

        [UnityTest]
        public IEnumerator InnocentCorpse_CostsMoral_OncePerCorpse(
            [Values(Faction.Neutral, Faction.Friendly)] Faction faction)
        {
            _npc.GetComponent<NPCHealth>().Faction = faction;
            Kill();
            yield return null;
            float before = Moral;
            var ui = Object.FindAnyObjectByType<TransferUI>(FindObjectsInactive.Include);
            Assert.IsTrue(ui.Open(_container, _inventory));
            Assert.AreEqual(before, Moral, "ouvrir sans rien prendre ne coûte rien");

            Assert.Greater(ui.TakeStack(0), 0);
            Assert.AreEqual(before - 10f, Moral, 0.001f);
            Assert.AreEqual(1, InnocentPenalties);
            ui.TakeAll();
            Assert.IsTrue(_container.IsEmpty);
            Assert.AreEqual(before - 10f, Moral, 0.001f, "malus appliqué deux fois");
            Assert.AreEqual(1, InnocentPenalties);
            ui.Close();
        }

        [UnityTest]
        public IEnumerator HostileCorpse_CostsNoMoral()
        {
            Assert.AreEqual(Faction.Hostile, _npc.GetComponent<NPCHealth>().Faction);
            Kill();
            yield return null;
            float before = Moral;
            var ui = Object.FindAnyObjectByType<TransferUI>(FindObjectsInactive.Include);
            Assert.IsTrue(ui.Open(_container, _inventory));
            Assert.IsTrue(ui.TakeAll());
            Assert.AreEqual(before, Moral);
            Assert.AreEqual(0, InnocentPenalties);
            ui.Close();
        }

        [UnityTest]
        public IEnumerator Retry_RestoresTheInnocentPenalty()
        {
            var checkpoints = Object.FindAnyObjectByType<CheckpointSystem>();
            var checkpoint = Object.FindAnyObjectByType<Checkpoint>();
            _npc.GetComponent<NPCHealth>().Faction = Faction.Neutral;
            Kill();
            checkpoints.Reach(checkpoint); // corps encore plein
            float before = Moral;

            TakeOne();
            Assert.AreEqual(before - 10f, Moral, 0.001f);
            checkpoints.Restore();
            Assert.AreEqual(before, Moral, 0.001f, "morale non rendue");
            TakeOne();
            Assert.AreEqual(before - 10f, Moral, 0.001f, "refouiller après une reprise doit coûter");

            checkpoints.Reach(checkpoint); // malus déjà payé
            TakeOne();
            checkpoints.Restore();
            TakeOne();
            Assert.AreEqual(before - 10f, Moral, 0.001f, "malus payé deux fois");
            yield return null;
        }
    }
}
#endif

#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Harmont.AI;
using Harmont.Combat;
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
    /// cadeau attend ; mort, il se fouille ; une reprise de partie rend l'objet et la demande. Visé, il supplie ; blessé
    /// par le joueur, il lui coûte 15 de morale une seule fois et le fuit.
    /// </summary>
    public sealed class FriendlyStalkerPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/Test_Stalkers.unity";
        const string ItemsFolder = "Assets/_Project/ScriptableObjects/Items/";

        Scene _scene;
        Keyboard _keyboard;
        Mouse _mouse;
        readonly List<InputDevice> _realPointers = new();
        GameObject _player;
        PlayerInteractor _interactor;
        InventoryManager _inventory;
        FriendlyStalkerAI _npc;
        ItemData _conserve, _medkit, _bandage;

        static float Moral => MoralManager.Instance.Score;
        static int Wounds => MoralManager.Instance.History.Count(c => c.reason == "Wounded friendly stalker");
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
            _mouse = InputSystem.AddDevice<Mouse>();
            // Un bouton tenu sur la vraie souris masquerait les appuis simulés.
            _realPointers.Clear();
            foreach (InputDevice device in InputSystem.devices)
                if (device is Pointer && device != _mouse && device.enabled) _realPointers.Add(device);
            foreach (InputDevice device in _realPointers) InputSystem.DisableDevice(device);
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
            InputSystem.QueueStateEvent(_mouse, new MouseState());
            yield return null;
            InputSystem.RemoveDevice(_keyboard);
            InputSystem.RemoveDevice(_mouse);
            foreach (InputDevice device in _realPointers) InputSystem.EnableDevice(device);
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

        void Aim(bool on) => InputSystem.QueueStateEvent(_mouse,
            on ? new MouseState().WithButton(MouseButton.Right) : new MouseState());

        void Wound(float amount = 5f) => _npc.GetComponent<NPCHealth>().TakeDamage(new DamageInfo(amount,
            DamageType.Physical, _player, _npc.transform.position + Vector3.up));

        float DistanceToPlayer() => Vector3.Distance(_npc.transform.position, _player.transform.position);

        [UnityTest]
        public IEnumerator Aimed_Pleads_UntilTheWeaponIsLowered()
        {
            Assert.IsTrue(_inventory.TryAdd(_conserve));
            var weapon = _player.GetComponent<WeaponController>();
            float before = Moral;
            yield return LookAtNpc();
            weapon.Holster();
            Aim(true);
            yield return new WaitForSeconds(0.3f);
            Assert.IsFalse(_npc.Pleading, "supplie sans arme pointée");

            _npc.transform.Rotate(0f, 120f, 0f);
            Assert.IsTrue(weapon.ToggleSlot(0));
            yield return new WaitForSeconds(1f);
            Assert.IsTrue(weapon.IsAiming, "visée simulée ignorée");
            Assert.IsTrue(_npc.Pleading, "visé, il ne supplie pas");
            Assert.AreEqual(_npc.Config.pleaText, _npc.Prompt);
            Assert.AreSame(_npc, _interactor.Current, "supplication non affichée");
            Vector3 toPlayer = _player.transform.position - _npc.transform.position;
            toPlayer.y = 0f;
            Assert.Less(Vector3.Angle(_npc.transform.forward, toPlayer), 5f, "ne fait pas face au joueur");
            _npc.Interact(_player);
            Assert.IsFalse(_npc.Helped, "don accepté sous la menace");

            Aim(false);
            yield return new WaitForSeconds(_npc.Config.pleaHold + 0.3f);
            Assert.IsFalse(_npc.Pleading, "supplie encore, arme baissée");
            StringAssert.Contains(_conserve.DisplayName, _npc.Prompt);
            Assert.AreEqual(before, Moral, 0.001f, "viser ne coûte rien");
        }

        [UnityTest]
        public IEnumerator Aimed_BehindAWall_DoesNotPlead()
        {
            yield return LookAtNpc();
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(wall, _scene);
            wall.transform.localScale = new Vector3(1.5f, 4f, 0.1f);
            Camera view = _player.GetComponentInChildren<Camera>();
            wall.transform.position = Vector3.Lerp(view.transform.position, _npc.transform.position + Vector3.up * 1.1f, 0.5f);
            wall.transform.rotation = _npc.transform.rotation;
            Physics.SyncTransforms(); // avant la visée : le mur est là dès le premier rayon
            var weapon = _player.GetComponent<WeaponController>();
            if (!weapon.HasWeapon) weapon.ToggleSlot(0);
            Aim(true);
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(weapon.IsAiming);
            Assert.IsFalse(_npc.Pleading);
        }

        [UnityTest]
        public IEnumerator Wounded_ByPlayer_CostsOnce_AndFlees()
        {
            Assert.IsTrue(_inventory.TryAdd(_conserve));
            yield return LookAtNpc();
            float before = Moral, start = DistanceToPlayer();
            Wound();
            Wound();
            Assert.IsTrue(_npc.Attacked);
            Assert.AreEqual(before - 15f, Moral, 0.001f);
            Assert.AreEqual(1, Wounds, "malus répété");

            yield return null;
            yield return null;
            Assert.IsTrue(_npc.GetComponent<NPCLocomotion>().IsMoving, "ne fuit pas");
            Assert.IsFalse(_npc.CanInteract(_player), "demande encore de l'aide");
            float limit = Time.time + 15f, closest = start;
            while (DistanceToPlayer() < 15f && Time.time < limit)
            {
                closest = Mathf.Min(closest, DistanceToPlayer());
                yield return null;
            }
            Assert.GreaterOrEqual(DistanceToPlayer(), 15f, "fuite trop courte");
            Assert.Greater(closest, start - 0.5f, "il fuit vers le joueur");
        }

        [UnityTest]
        public IEnumerator Wounded_ByOther_CostsNothing_AndKilledOutright_IsOnlyMurder()
        {
            float before = Moral;
            _npc.GetComponent<NPCHealth>().TakeDamage(new DamageInfo(5f, DamageType.Physical));
            Assert.IsFalse(_npc.Attacked);
            Assert.AreEqual(before, Moral, 0.001f);
            Wound(1000f);
            Assert.AreEqual(0, Wounds);
            Assert.AreEqual(before - 20f, Moral, 0.001f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Retry_ForgetsTheAttack()
        {
            var checkpoints = Object.FindAnyObjectByType<CheckpointSystem>();
            checkpoints.Reach(Object.FindAnyObjectByType<Checkpoint>());
            float before = Moral;
            Wound();
            yield return new WaitForSeconds(0.5f);
            checkpoints.Restore();
            Assert.IsFalse(_npc.Attacked);
            Assert.AreEqual(before, Moral, 0.001f);
            Assert.IsFalse(_npc.GetComponent<NPCLocomotion>().IsMoving, "fuit encore");
            Assert.IsTrue(_npc.CanInteract(_player), "ne demande plus d'aide");
            Wound();
            Assert.AreEqual(before - 15f, Moral, 0.001f, "malus non compté après la reprise");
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

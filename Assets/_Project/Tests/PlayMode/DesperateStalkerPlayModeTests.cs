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
    /// Stalker désespéré dans Test_Stalkers : il braque le joueur qui s'approche, vient à lui et exige une conserve.
    /// Donnée à la touche Interact, elle désamorce (morale +5, arme baissée, plus jamais de braquage). Délai écoulé,
    /// éloignement, visée ou blessure : hostile, il tire, et le tuer ne coûte rien. Une reprise de partie le calme.
    /// </summary>
    public sealed class DesperateStalkerPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/Test_Stalkers.unity";
        const string ConservePath = "Assets/_Project/ScriptableObjects/Items/Item_Conserve.asset";

        Scene _scene;
        Keyboard _keyboard;
        Mouse _mouse;
        readonly List<InputDevice> _realPointers = new();
        GameObject _player;
        PlayerInteractor _interactor;
        InventoryManager _inventory;
        FriendlyStalkerAI _npc;
        HostileStalkerAI _hostile;
        NPCHealth _health;
        NPCLocomotion _locomotion;
        ItemData _conserve;

        static float Moral => MoralManager.Instance.Score;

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

            _npc = Object.FindObjectsByType<FriendlyStalkerAI>().FirstOrDefault(s => s.Config.desperate);
            Assert.IsNotNull(_npc, "Stalker désespéré absent (Tools/Harmont/Build Friendly Stalker, Build Stalker Test).");
            _hostile = _npc.GetComponent<HostileStalkerAI>();
            foreach (HostileStalkerAI stalker in Object.FindObjectsByType<HostileStalkerAI>())
                if (stalker != _hostile) stalker.gameObject.SetActive(false);
            _npc.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _health = _npc.GetComponent<NPCHealth>();
            _locomotion = _npc.GetComponent<NPCLocomotion>();
            _interactor = Object.FindAnyObjectByType<PlayerInteractor>();
            _player = _interactor.gameObject;
            _player.GetComponent<PlayerCameraController>().enabled = false;
            if (_player.GetComponentInChildren<Camera>().GetComponent("CinemachineBrain") is Behaviour brain) brain.enabled = false;
            _inventory = _player.GetComponent<InventoryManager>();
            _conserve = AssetDatabase.LoadAssetAtPath<ItemData>(ConservePath);
            Assert.IsNotNull(_conserve);
            yield return new WaitForSeconds(0.2f);
            _inventory.Remove(_conserve, _inventory.Count(_conserve));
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
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
            yield return null;
        }

        /// <summary>Joueur à <paramref name="distance"/> m devant le désespéré.</summary>
        void PlacePlayer(float distance)
        {
            var controller = _player.GetComponent<CharacterController>();
            controller.enabled = false;
            _player.transform.position = _npc.transform.position + _npc.transform.forward * distance;
            controller.enabled = true;
            Physics.SyncTransforms();
        }

        /// <summary>Caméra à l'épaule du joueur, tournée vers le buste du désespéré.</summary>
        void LookAtNpc()
        {
            Camera view = _player.GetComponentInChildren<Camera>();
            view.transform.position = _player.transform.position + Vector3.up * 1.6f;
            view.transform.LookAt(_npc.transform.position + Vector3.up * 1.1f);
        }

        IEnumerator WaitHoldup(float distance = 5f)
        {
            PlacePlayer(distance);
            float limit = Time.time + 5f;
            while (!_npc.HoldingUp && Time.time < limit) yield return null;
            Assert.IsTrue(_npc.HoldingUp, "ne braque pas le joueur");
        }

        /// <summary>Attend qu'il soit venu assez près pour que le joueur le vise en interaction.</summary>
        IEnumerator WaitClose()
        {
            float limit = Time.time + 10f;
            while (!ReferenceEquals(_interactor.Current, _npc) && Time.time < limit)
            {
                LookAtNpc();
                yield return null;
            }
            Assert.AreSame(_npc, _interactor.Current, "demande jamais affichée");
        }

        IEnumerator WaitHostile(float seconds)
        {
            float limit = Time.time + seconds;
            while (!_npc.Hostile && Time.time < limit) yield return null;
            Assert.IsTrue(_npc.Hostile, "pas devenu hostile");
            Assert.IsTrue(_hostile.enabled);
            Assert.AreEqual(Faction.Hostile, _health.Faction);
            Assert.IsFalse(_npc.CanInteract(_player), "demande encore");
        }

        void Aim(bool on) => InputSystem.QueueStateEvent(_mouse,
            on ? new MouseState().WithButton(MouseButton.Right) : new MouseState());

        void Wound(float amount) => _health.TakeDamage(new DamageInfo(amount, DamageType.Physical, _player,
            _npc.transform.position + Vector3.up));

        [UnityTest]
        public IEnumerator FarPlayer_IsLeftAlone()
        {
            Assert.AreEqual(Faction.Neutral, _health.Faction);
            PlacePlayer(_npc.Config.holdupDistance + 2f);
            yield return new WaitForSeconds(3f);
            Assert.IsTrue(_npc.GetComponent<NPCPerception>().HasDetectedPlayer, "joueur non détecté : test sans objet");
            Assert.IsFalse(_npc.HoldingUp);
            Assert.IsFalse(_npc.Hostile);
        }

        [UnityTest]
        public IEnumerator Giving_Defuses()
        {
            float before = Moral;
            yield return WaitHoldup();
            yield return WaitClose();
            Assert.IsTrue(_locomotion.IsAiming, "arme non pointée");
            Assert.AreEqual(_npc.Config.requestText, _npc.Prompt);
            _npc.Interact(_player);
            Assert.IsTrue(_npc.HoldingUp, "désamorcé sans rien donner");

            Assert.IsTrue(_inventory.TryAdd(_conserve, 2));
            StringAssert.Contains(_conserve.DisplayName, _npc.Prompt);
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.F));
            yield return null;
            yield return null;
            Assert.IsTrue(_npc.Helped);
            Assert.IsFalse(_npc.HoldingUp);
            Assert.IsFalse(_locomotion.IsAiming, "braque encore");
            Assert.AreEqual(1, _inventory.Count(_conserve));
            Assert.AreEqual(before + 5f, Moral, 0.001f);
            Assert.AreEqual(Faction.Neutral, _health.Faction);
            Assert.AreEqual(_npc.Config.thanksFormat, _npc.Prompt, "aucun merci");

            Time.timeScale = 4f;
            yield return new WaitForSeconds(_npc.Config.holdupPatience + 2f);
            Assert.IsFalse(_npc.HoldingUp, "braque de nouveau");
            Assert.IsFalse(_npc.Hostile, "hostile malgré le don");
            Assert.IsFalse(_hostile.enabled);
            Assert.AreEqual(1, _inventory.Count(_conserve));
            Assert.AreEqual(before + 5f, Moral, 0.001f, "morale répétée");
        }

        [UnityTest]
        public IEnumerator Refusing_ByWaiting_MakesHimShoot()
        {
            float before = Moral;
            int shots = 0;
            _hostile.Fired += () => shots++;
            yield return WaitHoldup();
            float start = Time.time;
            Time.timeScale = 3f;
            yield return WaitHostile(_npc.Config.holdupPatience + 2f);
            Assert.AreEqual(_npc.Config.holdupPatience, Time.time - start, 0.5f, "délai non respecté");
            float limit = Time.time + 10f;
            while (shots == 0 && Time.time < limit) yield return null;
            Assert.Greater(shots, 0, "hostile, il ne tire pas");
            Wound(1000f);
            Assert.AreEqual(before, Moral, 0.001f, "se défendre coûte de la morale");
        }

        [UnityTest]
        public IEnumerator Refusing_ByLeaving_MakesHimHostile()
        {
            yield return WaitHoldup();
            _npc.transform.rotation = Quaternion.LookRotation(Vector3.right); // le long du mur sud, sans muret
            PlacePlayer(_npc.Config.holdupLeaveDistance + 2f);
            yield return WaitHostile(2f);
            yield return null;
            Assert.AreEqual(HostileStalkerState.Combat, _hostile.State);
        }

        [UnityTest]
        public IEnumerator Aiming_MakesHimHostile_AfterTheGrace()
        {
            var weapon = _player.GetComponent<WeaponController>();
            if (!weapon.HasWeapon) Assert.IsTrue(weapon.ToggleSlot(0));
            yield return WaitHoldup();
            yield return WaitClose();
            Assert.IsFalse(_npc.Hostile, "hostile sans être visé");
            float start = Time.time;
            Aim(true);
            float limit = Time.time + 3f;
            while (!_npc.Hostile && Time.time < limit)
            {
                LookAtNpc();
                yield return null;
            }
            Assert.IsTrue(_npc.Hostile, "visé, il ne réagit pas");
            Assert.GreaterOrEqual(Time.time - start, _npc.Config.holdupAimGrace);
        }

        [UnityTest]
        public IEnumerator Wounding_MakesHimHostile_CostsOnlyBeforeTheThreat([Values(false, true)] bool threatened)
        {
            float before = Moral;
            if (threatened) yield return WaitHoldup();
            Wound(5f);
            Assert.IsTrue(_npc.Hostile);
            Assert.IsTrue(_hostile.enabled);
            Assert.AreEqual(threatened ? before : before - 15f, Moral, 0.001f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator KilledOutright_WhileThreatening_IsNotMurder([Values(false, true)] bool threatened)
        {
            float before = Moral;
            if (threatened) yield return WaitHoldup();
            Wound(1000f);
            Assert.AreEqual(threatened ? before : before - 20f, Moral, 0.001f);
            yield return null;
            Assert.IsFalse(_npc.HoldingUp);
        }

        [UnityTest]
        public IEnumerator Retry_CalmsHim_ThenHeCanBeFed()
        {
            var checkpoints = Object.FindAnyObjectByType<CheckpointSystem>();
            Assert.IsTrue(_inventory.TryAdd(_conserve));
            checkpoints.Reach(Object.FindAnyObjectByType<Checkpoint>());
            float before = Moral;
            yield return WaitHoldup();
            Wound(5f);
            yield return new WaitForSeconds(0.5f);
            checkpoints.Restore();
            Assert.IsFalse(_npc.Hostile);
            Assert.IsFalse(_hostile.enabled, "toujours hostile après la reprise");
            Assert.IsFalse(_locomotion.IsAiming);
            Assert.AreEqual(Faction.Neutral, _health.Faction);

            yield return WaitHoldup();
            _npc.Interact(_player);
            Assert.IsTrue(_npc.Helped);
            Assert.AreEqual(before + 5f, Moral, 0.001f);
            checkpoints.Restore(); // conserve et exigence rendues
            Assert.IsFalse(_npc.Helped);
            Assert.AreEqual(1, _inventory.Count(_conserve));
            Assert.AreEqual(before, Moral, 0.001f);
        }
    }
}
#endif

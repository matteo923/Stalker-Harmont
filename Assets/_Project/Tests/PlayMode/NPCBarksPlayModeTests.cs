#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Harmont.AI;
using Harmont.Combat;
using Harmont.Core;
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
using UnityEngine.UI;

namespace Harmont.Tests
{
    /// <summary>
    /// Répliques des PNJ dans Test_Stalkers : alerte, combat et fuite d'un Vautour, supplication et fuite du Stalker
    /// amical, chacune tirée de ses données et sous-titrée ; jamais deux fois de suite la même, même d'un PNJ à l'autre.
    /// Sous-titres : hors de portée de voix, rien ; une ligne par PNJ, effacée avec le temps ou à la mort.
    /// </summary>
    public sealed class NPCBarksPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/Test_Stalkers.unity";
        /// <summary>8 m devant le premier Stalker à son départ, hors de vue du second.</summary>
        static readonly Vector3 AheadOfFirst = new(-11f, 0f, 14f);

        Scene _scene;
        Mouse _mouse;
        readonly List<InputDevice> _realPointers = new();
        readonly List<BarkSpoken> _spoken = new();
        HostileStalkerAI[] _hostiles;
        FriendlyStalkerAI _friendly;
        GameObject _player;
        Text _subtitles;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath,
                new LoadSceneParameters(LoadSceneMode.Additive));
            Assert.IsNotNull(load, $"{ScenePath} introuvable (Tools/Harmont/Build Stalker Test).");
            while (!load.isDone) yield return null;
            _scene = SceneManager.GetSceneByPath(ScenePath);
            SceneManager.SetActiveScene(_scene);
            _mouse = InputSystem.AddDevice<Mouse>();
            // Un bouton tenu sur la vraie souris masquerait les appuis simulés.
            _realPointers.Clear();
            foreach (InputDevice device in InputSystem.devices)
                if (device is Pointer && device != _mouse && device.enabled) _realPointers.Add(device);
            foreach (InputDevice device in _realPointers) InputSystem.DisableDevice(device);

            _hostiles = Object.FindObjectsByType<HostileStalkerAI>().Where(s => s.enabled).OrderBy(s => s.name).ToArray();
            Assert.AreEqual(2, _hostiles.Length, "deux Vautours attendus");
            _friendly = Object.FindObjectsByType<FriendlyStalkerAI>().First(s => !s.Config.desperate);
            _player = Object.FindAnyObjectByType<PlayerMotor>().gameObject;
            var ui = Object.FindAnyObjectByType<SubtitleUI>();
            Assert.IsNotNull(ui, "SubtitleUI absent du HUD (Tools/Harmont/Build HUD).");
            _subtitles = ui.GetComponent<Text>();
            _spoken.Clear();
            EventBus.Subscribe<BarkSpoken>(OnBark);
            yield return new WaitForSeconds(0.2f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            EventBus.Unsubscribe<BarkSpoken>(OnBark);
            InputSystem.QueueStateEvent(_mouse, new MouseState());
            yield return null;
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

        void OnBark(BarkSpoken bark) => _spoken.Add(bark);

        void PlacePlayer(Vector3 position)
        {
            var controller = _player.GetComponent<CharacterController>();
            controller.enabled = false;
            _player.transform.position = position;
            controller.enabled = true;
            Physics.SyncTransforms();
        }

        void Wound(Component npc, float amount) => npc.GetComponent<NPCHealth>().TakeDamage(new DamageInfo(amount,
            DamageType.Physical, _player, npc.transform.position + Vector3.up));

        /// <summary>Attend une réplique de <paramref name="npc"/>, seule dans cette situation, sous-titrée et tirée de ses données.</summary>
        IEnumerator WaitBark(Component npc, NPCBarkSituation situation, float seconds)
        {
            bool Said(BarkSpoken b) => b.speaker == npc.gameObject && b.situation == situation;
            float limit = Time.time + seconds;
            while (!_spoken.Any(Said) && Time.time < limit) yield return null;
            Assert.AreEqual(1, _spoken.Count(Said), $"réplique {situation} attendue une fois");
            BarkSpoken bark = _spoken.First(Said);
            NPCBarkSet set = npc.GetComponent<NPCBarks>().Set;
            CollectionAssert.Contains(set.Lines(situation), bark.line);
            StringAssert.Contains($"{set.speakerName} : {bark.line}", _subtitles.text);
            Assert.IsTrue(_subtitles.enabled, "sous-titre masqué");
        }

        [UnityTest]
        public IEnumerator Lines_AreFilled_ForEverySituation()
        {
            NPCBarks[] barks = Object.FindObjectsByType<NPCBarks>();
            Assert.GreaterOrEqual(barks.Length, 4, "PNJ sans répliques");
            foreach (NPCBarks npc in barks)
                foreach (NPCBarkSituation situation in System.Enum.GetValues(typeof(NPCBarkSituation)))
                {
                    if (situation == NPCBarkSituation.Plea && npc.GetComponent<FriendlyStalkerAI>() == null) continue;
                    string[] lines = npc.Set.Lines(situation);
                    Assert.GreaterOrEqual(lines.Length, 2, $"{npc.name}, {situation} : se répète");
                    CollectionAssert.AllItemsAreUnique(lines);
                    Assert.IsFalse(lines.Any(string.IsNullOrWhiteSpace), $"{npc.name}, {situation} : réplique vide");
                }
            yield return null;
        }

        [UnityTest]
        public IEnumerator Hostile_Speaks_OnAlert_Combat_AndFlee()
        {
            HostileStalkerAI npc = _hostiles[0];
            _hostiles[1].gameObject.SetActive(false);
            Assert.IsEmpty(_spoken, "parle pendant sa ronde");
            // Le joueur est à portée de voix, mais il faut un moment au Vautour pour le détecter.
            PlacePlayer(AheadOfFirst);
            npc.ReceiveAlert(AheadOfFirst);
            yield return WaitBark(npc, NPCBarkSituation.Alert, 1f);
            Assert.AreEqual(HostileStalkerState.Alert, npc.State);
            yield return WaitBark(npc, NPCBarkSituation.Combat, 10f);
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(2, _spoken.Count, "se répète dans le même état");
            Wound(npc, npc.GetComponent<NPCHealth>().Max - 1f);
            yield return WaitBark(npc, NPCBarkSituation.Flee, 1f);
            Assert.AreEqual(HostileStalkerState.Flee, npc.State);

            Wound(npc, 1000f);
            yield return null;
            yield return null;
            Assert.IsFalse(_subtitles.enabled, "parle encore, mort");
        }

        [UnityTest]
        public IEnumerator Friendly_Speaks_WhenPleading_ThenFleeing()
        {
            foreach (HostileStalkerAI hostile in _hostiles) hostile.gameObject.SetActive(false);
            _player.GetComponent<PlayerCameraController>().enabled = false;
            Camera view = _player.GetComponentInChildren<Camera>();
            if (view.GetComponent("CinemachineBrain") is Behaviour brain) brain.enabled = false;
            PlacePlayer(_friendly.transform.position + _friendly.transform.forward);
            view.transform.position = _player.transform.position + Vector3.up * 1.6f;
            view.transform.LookAt(_friendly.transform.position + Vector3.up * 1.1f);
            var weapon = _player.GetComponent<WeaponController>();
            if (!weapon.HasWeapon) Assert.IsTrue(weapon.ToggleSlot(0));
            Assert.IsEmpty(_spoken);

            InputSystem.QueueStateEvent(_mouse, new MouseState().WithButton(MouseButton.Right));
            yield return WaitBark(_friendly, NPCBarkSituation.Plea, 3f);
            InputSystem.QueueStateEvent(_mouse, new MouseState());
            yield return null;
            Wound(_friendly, 5f);
            yield return WaitBark(_friendly, NPCBarkSituation.Flee, 1f);
        }

        [UnityTest]
        public IEnumerator SameSituation_NeverRepeatsTheLastLine_AcrossNpcs()
        {
            NPCBarks[] barks = _hostiles.Select(h => h.GetComponent<NPCBarks>()).ToArray();
            foreach (HostileStalkerAI npc in _hostiles) npc.ReceiveAlert(npc.transform.position + npc.transform.forward);
            yield return null;
            yield return null;
            for (int i = 0; i < 40; i++)
            {
                NPCBarks npc = barks[i / 2 % 2]; // deux fois l'un, deux fois l'autre
                npc.enabled = false; // il reprend la parole
                npc.enabled = true;
                yield return null;
                yield return null;
            }
            List<string> lines = _spoken.Where(b => b.situation == NPCBarkSituation.Alert).Select(b => b.line).ToList();
            Assert.GreaterOrEqual(lines.Count, 42);
            for (int i = 1; i < lines.Count; i++) Assert.AreNotEqual(lines[i - 1], lines[i], $"répétition à {i}");
            Assert.AreEqual(barks[0].Set.alert.Length, lines.Distinct().Count(), "répliques jamais dites");
        }

        [UnityTest]
        public IEnumerator Subtitles_OneLinePerNpc_WithinEarshot_ThenExpire()
        {
            foreach (HostileStalkerAI hostile in _hostiles) hostile.gameObject.SetActive(false);
            NPCBarkSet set = _hostiles[0].GetComponent<NPCBarks>().Set;
            GameObject a = Speaker(1f), b = Speaker(2f), c = Speaker(3f), far = Speaker(set.audibleDistance + 5f);
            void Say(GameObject who, string line) =>
                EventBus.Publish(new BarkSpoken(who, set, NPCBarkSituation.Alert, line));

            Say(far, "loin");
            Assert.IsFalse(_subtitles.enabled, "entendu de trop loin");
            Say(a, "un");
            Say(a, "deux");
            Assert.AreEqual($"{set.speakerName} : deux", _subtitles.text);
            Say(b, "trois");
            Say(c, "quatre");
            Assert.AreEqual($"{set.speakerName} : trois\n{set.speakerName} : quatre", _subtitles.text);
            EventBus.Publish(new BarkSilenced(b));
            Assert.AreEqual($"{set.speakerName} : quatre", _subtitles.text);
            yield return new WaitForSeconds(set.duration + 0.2f);
            Assert.IsFalse(_subtitles.enabled, "sous-titre jamais effacé");
        }

        /// <summary>Objet à <paramref name="distance"/> m du joueur, déchargé avec la scène.</summary>
        GameObject Speaker(float distance)
        {
            var go = new GameObject("Speaker");
            go.transform.position = _player.transform.position + Vector3.forward * distance;
            return go;
        }
    }
}
#endif

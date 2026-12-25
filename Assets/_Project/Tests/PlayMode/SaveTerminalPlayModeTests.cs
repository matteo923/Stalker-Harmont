using System.Collections;
using System.IO;
using System.Text.RegularExpressions;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Player;
using Harmont.Quests;
using Harmont.Save;
using Harmont.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Poste radio du comptoir de Hub_BarBorscht : visé depuis la salle, la touche Interact (F) sauvegarde, plusieurs fois de
    /// suite, et la partie se recharge au bar ; un échec d'écriture est annoncé.
    /// </summary>
    public sealed class SaveTerminalPlayModeTests
    {
        const string BarPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";
        const float Timeout = 15f;
        const float StandDistance = 1.25f; // du poste au joueur, côté salle
        const float BetweenStools = 0.35f; // le tabouret voisin empêche de se tenir juste en face
        const int AimSteps = 4;

        string _folder;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            ClearStatics();
            _folder = Path.Combine(Application.temporaryCachePath, "SaveTerminalTests");
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
#if UNITY_EDITOR
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(BarPath, new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{BarPath} introuvable (Tools/Harmont/Build Hub).");
            while (!load.isDone) yield return null;
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
#endif
            yield return new WaitForSeconds(0.3f);
            Player.GetComponent<SaveManager>().Folder = _folder;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            while (SceneTransitionManager.IsTransitioning) yield return null;
            PersistentRoot.Clear();
            ClearStatics();
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("SaveTerminalTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        [UnityTest]
        public IEnumerator InteractKey_AtCounter_SavesAgainAndAgain_AndReloads()
        {
            SaveTerminalInteractable radio = Radio();
            yield return Approach(radio);
            string idle = radio.Prompt;
            Assert.IsNotEmpty(idle);
            yield return null;
            string shown = Object.FindAnyObjectByType<InteractionPrompt>().GetComponent<UnityEngine.UI.Text>().text;
            Assert.AreEqual($"F — {idle}", shown, "Touche affichée.");
            var manager = Player.GetComponent<SaveManager>();
            var wallet = Player.GetComponent<PlayerWallet>();
            Vector3 position = Player.transform.position;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                foreach (int money in new[] { 111, 222 })
                {
                    wallet.Restore(money);
                    yield return Press(keyboard, Key.F);
                    Assert.IsTrue(manager.TryRead(radio.Slot, out SaveData data), "Interact n'a pas sauvegardé.");
                    Assert.AreEqual(BarPath, data.scene);
                    Assert.AreEqual(money, data.money);
                    Assert.AreNotEqual(idle, radio.Prompt, "Réussite non annoncée.");
                    Assert.IsTrue(radio.GetComponent<AudioSource>().isPlaying, "Poste muet.");
                }
                yield return new WaitForSeconds(2.2f);
                Assert.AreEqual(idle, radio.Prompt, "L'annonce ne s'efface pas.");
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }

            wallet.Restore(0);
            Assert.IsTrue(manager.Load(radio.Slot));
            float waited = 0f;
            while (SceneTransitionManager.IsTransitioning && (waited += Time.unscaledDeltaTime) < Timeout) yield return null;
            yield return null;
            Assert.AreEqual(BarPath, SceneManager.GetActiveScene().path);
            Assert.AreEqual(222, Player.GetComponent<PlayerWallet>().Balance);
            Assert.Less(Vector3.Distance(position, Player.transform.position), 0.1f, "Position.");
        }

        [UnityTest]
        public IEnumerator FailedWrite_IsAnnounced()
        {
            SaveTerminalInteractable radio = Radio();
            GameObject player = Player.gameObject;
            radio.Interact(player);
            string saved = radio.Prompt;
            string path = Path.Combine(_folder, $"save_{radio.Slot + 1}.json");
            string before = File.ReadAllText(path);

            Directory.CreateDirectory(path + ".tmp"); // temporaire impossible à écrire
            LogAssert.Expect(LogType.Error, new Regex(@"^\[Save\] Écriture de "));
            radio.Interact(player);
            Assert.AreNotEqual(saved, radio.Prompt, "Échec annoncé comme une réussite.");
            Assert.AreEqual(before, File.ReadAllText(path));
            yield return null;
        }

        static PlayerHealth Player => Object.FindAnyObjectByType<PlayerHealth>();

        static SaveTerminalInteractable Radio()
        {
            var radio = Object.FindAnyObjectByType<SaveTerminalInteractable>();
            Assert.IsNotNull(radio, "Poste radio absent du bar (Tools/Harmont/Build Hub).");
            return radio;
        }

        static void ClearStatics()
        {
            QuestManager.Clear();
            DialogueFlags.Clear();
            NoteArchive.Clear();
        }

        /// <summary>Place le joueur côté salle, entre deux tabourets, et ramène le réticule sur le poste.</summary>
        static IEnumerator Approach(SaveTerminalInteractable radio)
        {
            GameObject player = Player.gameObject;
            Transform body = radio.transform;
            Vector3 position = body.position + body.forward * StandDistance + Vector3.right * BetweenStools;
            position.y = player.transform.position.y;
            var controller = player.GetComponent<CharacterController>();
            controller.enabled = false;
            player.transform.SetPositionAndRotation(position, Quaternion.LookRotation(-body.forward));
            controller.enabled = true;
            Physics.SyncTransforms();
            var view = player.GetComponent<PlayerCameraController>();
            for (int i = 0; i < AimSteps; i++)
            {
                view.SnapBehindPlayer();
                yield return new WaitForSeconds(0.2f);
                Transform eye = Camera.main.transform;
                Vector3 toRadio = Vector3.ProjectOnPlane(body.position - eye.position, Vector3.up);
                Vector3 forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
                player.transform.Rotate(0f, Vector3.SignedAngle(forward, toRadio, Vector3.up), 0f);
            }
            Vector3 drift = player.transform.position - position;
            drift.y = 0f;
            Assert.Less(drift.magnitude, 0.1f, "Le joueur doit tenir devant le poste.");
            Assert.AreSame(radio, player.GetComponent<PlayerInteractor>().Current, "Poste non visé.");
        }

        static IEnumerator Press(Keyboard keyboard, Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            yield return null;
        }
    }
}

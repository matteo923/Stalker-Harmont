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
    /// Poste radio du comptoir de Hub_BarBorscht : visé depuis la salle, la touche Interact (F) ouvre le choix de l'emplacement
    /// (<see cref="SaveSlotUI"/>) : sauvegarde et chargement par emplacement, confirmations, date, lieu et durée ; échecs annoncés.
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
        public IEnumerator Keyboard_SavesPerSlot_ConfirmsOverwrite_AndLoadsEachSlot()
        {
            SaveTerminalInteractable radio = Radio();
            yield return Approach(radio);
            Assert.IsNotEmpty(radio.Prompt);
            yield return null;
            string shown = Object.FindAnyObjectByType<InteractionPrompt>().GetComponent<UnityEngine.UI.Text>().text;
            Assert.AreEqual($"F — {radio.Prompt}", shown, "Touche affichée.");
            var manager = Player.GetComponent<SaveManager>();
            var wallet = Player.GetComponent<PlayerWallet>();
            Vector3 position = Player.transform.position;
            SaveSlotUI ui = Window();
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                yield return Press(keyboard, Key.F);
                Assert.IsTrue(ui.IsOpen, "Interact n'ouvre pas le choix.");
                Assert.AreEqual(GameState.Saving, State.Current);
                Assert.AreEqual(0f, Time.timeScale);
                for (int slot = 0; slot < SaveManager.SlotCount; slot++)
                {
                    StringAssert.Contains("Vide", ui.SlotText(slot));
                    Assert.IsFalse(ui.LoadButton(slot).interactable, "Emplacement vide chargeable.");
                    Assert.IsFalse(manager.HasSave(slot), "Ouvrir la fenêtre a sauvegardé.");
                }

                // Emplacement vide : aucune question.
                wallet.Restore(111);
                yield return Press(keyboard, Key.Enter);
                Assert.AreEqual(111, MoneyIn(manager, 0));
                Assert.IsNotEmpty(ui.MessageText, "Réussite non annoncée.");
                Assert.IsTrue(radio.GetComponent<AudioSource>().isPlaying, "Poste muet.");
                StringAssert.Contains(System.DateTime.Now.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture), ui.SlotText(0));
                StringAssert.Contains("0 h 00 min", ui.SlotText(0));
                StringAssert.DoesNotContain("Hub_", ui.SlotText(0), "Lieu sans nom.");

                // Emplacement occupé : « Annuler » d'office, puis accord.
                wallet.Restore(222);
                yield return Press(keyboard, Key.Enter);
                Assert.IsTrue(ui.IsConfirming, "Écrasement sans confirmation.");
                yield return Press(keyboard, Key.Enter);
                Assert.IsFalse(ui.IsConfirming);
                Assert.AreEqual(111, MoneyIn(manager, 0), "Écrasé malgré l'annulation.");
                yield return Press(keyboard, Key.Enter);
                yield return Press(keyboard, Key.LeftArrow);
                yield return Press(keyboard, Key.Enter);
                Assert.AreEqual(222, MoneyIn(manager, 0));

                wallet.Restore(333);
                yield return Press(keyboard, Key.DownArrow);
                yield return Press(keyboard, Key.Enter);
                Assert.AreEqual(333, MoneyIn(manager, 1));
                Assert.AreEqual(222, MoneyIn(manager, 0), "Autre emplacement touché.");
                Assert.IsFalse(manager.HasSave(2));

                yield return Press(keyboard, Key.Escape);
                Assert.IsFalse(ui.IsOpen);
                Assert.AreEqual(GameState.Playing, State.Current);
                Assert.AreEqual(1f, Time.timeScale);

                // Charger le premier emplacement au clavier.
                wallet.Restore(0);
                yield return null;
                yield return Press(keyboard, Key.F);
                Assert.IsTrue(ui.IsOpen, "Le poste ne sert qu'une fois.");
                yield return Press(keyboard, Key.RightArrow);
                yield return Press(keyboard, Key.Enter);
                Assert.IsTrue(ui.IsConfirming, "Chargement sans confirmation.");
                Assert.IsFalse(SceneTransitionManager.IsTransitioning);
                yield return Press(keyboard, Key.LeftArrow);
                yield return Press(keyboard, Key.Enter);
                yield return WaitForLoad();
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }
            Assert.AreEqual(BarPath, SceneManager.GetActiveScene().path);
            Assert.AreEqual(222, Player.GetComponent<PlayerWallet>().Balance);
            Assert.Less(Vector3.Distance(position, Player.transform.position), 0.1f, "Position.");
            Assert.AreEqual(GameState.Playing, State.Current);
            Assert.AreEqual(1f, Time.timeScale);

            // Puis le deuxième, depuis la partie chargée.
            Player.GetComponent<SaveManager>().Folder = _folder;
            ui = Window();
            Assert.IsFalse(ui.IsOpen);
            Radio().Interact(Player.gameObject);
            yield return null;
            ui.LoadButton(1).onClick.Invoke();
            ui.AnswerConfirmation(true);
            yield return WaitForLoad();
            Assert.AreEqual(333, Player.GetComponent<PlayerWallet>().Balance);
        }

        /// <summary>La durée reprend à celle de la sauvegarde ; un fichier sans date ni durée reste chargeable.</summary>
        [UnityTest]
        public IEnumerator PlayTime_FollowsTheSave_AndOldFileStillLoads()
        {
            var manager = Player.GetComponent<SaveManager>();
            Assert.IsTrue(manager.Save(0));
            string path = Path.Combine(_folder, "save_1.json");
            string json = File.ReadAllText(path);
            string old = Regex.Replace(json, "\"savedAt\":\"[^\"]*\",\"playTime\":[^,]*,", "");
            Assert.AreNotEqual(json, old);
            File.WriteAllText(Path.Combine(_folder, "save_2.json"), old);
            Assert.IsTrue(manager.TryRead(0, out SaveData data));
            data.playTime = 7505; // 2 h 05
            File.WriteAllText(path, data.ToJson());

            SaveSlotUI ui = Window();
            Radio().Interact(Player.gameObject);
            yield return null;
            StringAssert.Contains("2 h 05 min", ui.SlotText(0));
            StringAssert.Contains("Date inconnue", ui.SlotText(1));
            Assert.IsTrue(ui.LoadButton(1).interactable);
            ui.LoadButton(0).onClick.Invoke();
            ui.AnswerConfirmation(true);
            yield return WaitForLoad();
            Assert.That(Player.GetComponent<SaveManager>().PlayTime, Is.InRange(7505d, 7505d + Timeout));
        }

        [UnityTest]
        public IEnumerator FailedWrite_IsAnnounced_AndUnreadableSlot_IsNotLoadable()
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(Path.Combine(_folder, "save_2.json"), "abîmé");
            Directory.CreateDirectory(Path.Combine(_folder, "save_1.json.tmp")); // temporaire impossible à écrire
            LogAssert.Expect(LogType.Error, new Regex(@"^\[Save\] Lecture de "));
            SaveSlotUI ui = Window();
            Radio().Interact(Player.gameObject);
            yield return null;
            StringAssert.Contains("illisible", ui.SlotText(1));
            Assert.IsFalse(ui.LoadButton(1).interactable);

            LogAssert.Expect(LogType.Error, new Regex(@"^\[Save\] Écriture de "));
            ui.SaveButton(0).onClick.Invoke();
            StringAssert.Contains("impossible", ui.MessageText);
            StringAssert.Contains("Vide", ui.SlotText(0));

            ui.SaveButton(1).onClick.Invoke();
            Assert.IsTrue(ui.IsConfirming, "Fichier illisible écrasé sans confirmation.");
            ui.AnswerConfirmation(true);
            Assert.IsTrue(ui.LoadButton(1).interactable);
            ui.Close();
            Assert.AreEqual(GameState.Playing, State.Current);
        }

        /// <summary>Trois fichiers cassés : chaque emplacement dit pourquoi, aucun ne se charge, la partie continue.</summary>
        [UnityTest]
        public IEnumerator BrokenFiles_AreExplained_AndNeverLoaded()
        {
            var manager = Player.GetComponent<SaveManager>();
            Assert.IsTrue(manager.Save(0));
            string json = File.ReadAllText(Path.Combine(_folder, "save_1.json"));
            string withoutHealth = Regex.Replace(json, "\"health\":[^,]*,", "");
            string old = json.Replace("\"version\":1,", "\"version\":0,");
            Assert.AreNotEqual(json, withoutHealth);
            Assert.AreNotEqual(json, old);
            File.WriteAllText(Path.Combine(_folder, "save_1.json"), json.Substring(0, json.Length / 2));
            File.WriteAllText(Path.Combine(_folder, "save_2.json"), withoutHealth);
            File.WriteAllText(Path.Combine(_folder, "save_3.json"), old);

            PlayerHealth player = Player;
            SaveSlotUI ui = Window();
            ExpectReadErrors();
            Radio().Interact(player.gameObject);
            yield return null;
            StringAssert.Contains("illisible", ui.SlotText(0));
            StringAssert.Contains("incomplète", ui.SlotText(1));
            StringAssert.Contains("trop ancienne", ui.SlotText(2));

            ExpectReadErrors();
            for (int slot = 0; slot < SaveManager.SlotCount; slot++)
            {
                Assert.IsFalse(ui.LoadButton(slot).interactable, $"Emplacement {slot} chargeable.");
                Assert.IsFalse(manager.Load(slot), $"Emplacement {slot} chargé.");
            }
            Assert.IsFalse(SceneTransitionManager.IsTransitioning);
            ui.Close();
            yield return null;
            Assert.AreSame(player, Player);
            Assert.AreEqual(GameState.Playing, State.Current);

            static void ExpectReadErrors()
            {
                for (int slot = 0; slot < SaveManager.SlotCount; slot++)
                    LogAssert.Expect(LogType.Error, new Regex(@"^\[Save\] Lecture de "));
            }
        }

        static GameStateController State => Object.FindAnyObjectByType<GameStateController>();

        static SaveSlotUI Window()
        {
            var ui = Object.FindAnyObjectByType<SaveSlotUI>();
            Assert.IsNotNull(ui, "SaveSlotUI absent du HUD (Tools/Harmont/Build HUD).");
            return ui;
        }

        static int MoneyIn(SaveManager manager, int slot)
        {
            Assert.IsTrue(manager.TryRead(slot, out SaveData data), $"Emplacement {slot} non écrit.");
            Assert.AreEqual(BarPath, data.scene);
            return data.money;
        }

        static IEnumerator WaitForLoad()
        {
            Assert.IsTrue(SceneTransitionManager.IsTransitioning, "Chargement non lancé.");
            float waited = 0f;
            while (SceneTransitionManager.IsTransitioning && (waited += Time.unscaledDeltaTime) < Timeout) yield return null;
            Assert.IsFalse(SceneTransitionManager.IsTransitioning, "Chargement non terminé à temps.");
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

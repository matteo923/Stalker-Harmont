#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.Quests;
using Harmont.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Harmont.Tests
{
    /// <summary>
    /// Les cinq quêtes secondaires de l'acte I menées ensemble, dans les vraies scènes et avec leurs vrais PNJ : promesses au bar,
    /// objets et appel de Youri à la décharge, les cinq actives à la fois dans le PDA, puis une issue chacune (bar, rue, décharge).
    /// Trois parties couvrent toutes les issues ; morale (bornée à 100) et argent sont vérifiés après chacune, puis au total.
    /// Les ramassages au réticule et les trajets sont dans les tests « World » et « Sector1 » de chaque quête.
    /// </summary>
    public sealed class SideQuestsTogetherPlayModeTests
    {
        const string BarPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";
        const string DumpPath = "Assets/_Project/Scenes/S1_IndustrialDump.unity";
        const string StreetPath = "Assets/_Project/Scenes/Harmont_Street.unity";
        const string Data = "Assets/_Project/ScriptableObjects/";

        GameObject _player;
        DialogueManager _dialogue;
        QuestData _milk, _frequency, _slime, _photo, _stash;
        float _moral;
        int _money, _startMoney;

        InventoryManager Inventory => _player.GetComponent<InventoryManager>();
        QuestData[] All => new[] { _milk, _frequency, _slime, _photo, _stash };

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            ClearProgress();
            _milk = Load<QuestData>("Quests/Q01_PriceOfMilk");
            _frequency = Load<QuestData>("Quests/Q02_LastFrequency");
            _slime = Load<QuestData>("Quests/Q04_ManInSlime");
            _photo = Load<QuestData>("Quests/Q09_TornPhoto");
            _stash = Load<QuestData>("Quests/Q13_HangedStash");
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(BarPath, new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{BarPath} introuvable (Tools/Harmont/Build Hub).");
            while (!load.isDone) yield return null;
            yield return new WaitForSeconds(0.3f);
            FindActors();
            _moral = MoralManager.Instance.Score;
            _money = _startMoney = _player.GetComponent<PlayerWallet>().Balance;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            for (float end = Time.realtimeSinceStartup + 20f; SceneTransitionManager.IsTransitioning && Time.realtimeSinceStartup < end;)
                yield return null;
            PersistentRoot.Clear();
            ClearProgress();
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("SideQuestsTogetherTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
        }

        static void ClearProgress()
        {
            QuestManager.Clear();
            DialogueFlags.Clear();
            NoteArchive.Clear();
        }

        [UnityTest]
        public IEnumerator AllKind_MoralStopsAt100_WithoutMoney()
        {
            yield return StartAllFive();
            yield return GiveMedicine();
            yield return HideBetrayal();
            yield return EndStash("Une lettre et 150. Tout est à toi.", 10f, 0);
            yield return TellAnya("Il est mort, Anya.");
            AssertGained(_photo, 5f, 0);
            yield return SaveYouri();
            AssertAllEnded(100f, 0);
        }

        [UnityTest]
        public IEnumerator AllCruel_MoralFallsTo10_AndPays570()
        {
            yield return StartAllFive();
            yield return Talk("Tomas", "Dial_Tomas_Return", "Je l'ai. C'est 200.", "200, ou je la garde.");
            AssertGained(_milk, -10f, 200);
            yield return RevealBetrayal();
            yield return EndStash("Rien du tout.", -10f, 150);
            yield return TellAnya("Il est vivant.", "Donne les 100. Il les aura.");
            AssertGained(_photo, -10f, 100);

            yield return Travel(DumpPath);
            ItemData braise = Load<ItemData>("Items/Artifact_Braise");
            int owned = Inventory.Count(braise);
            yield return Talk("Youri", "Dial_Youri_Stuck", "Qu'est-ce qu'il y a dans ton sac ?", "Parce que je le prends.");
            AssertGained(_slime, -15f, 0);
            Assert.AreEqual(owned + 1, Inventory.Count(braise), "Le sac doit tenir avec le reste.");
            AssertAllEnded(10f, 570);
        }

        [UnityTest]
        public IEnumerator Mixed_EffectsAddUp()
        {
            yield return StartAllFive();
            yield return GiveMedicine();
            yield return RevealBetrayal();
            yield return EndStash("Une lettre. Rien d'autre.", -5f, 150);
            yield return TellAnya("Il est vivant.", "Donne les 100. Il les aura.");
            AssertGained(_photo, -10f, 100);
            yield return SaveYouri();
            AssertAllEnded(70f, 370);
        }

        // ---------- Mise en route ----------

        /// <summary>Démarre les cinq quêtes, les amène au même moment à leur dernier acte, et revient au bar.</summary>
        IEnumerator StartAllFive()
        {
            Assert.AreEqual(60f, _moral, 0.001f, "Morale de départ.");
            yield return Talk("Tomas", "Dial_Tomas", "Tu es qui ?", "Qu'est-ce qu'elle a ?", "Et les médicaments ?",
                "Je peux t'en chercher un.", "Je te la rapporte.");
            yield return Talk("Irina", "Dial_Irina", "Quelle voix ?", "Quelqu'un les a cherchés ?", "Je le chercherai.");
            AssertStep(_milk, "medicament");
            AssertStep(_frequency, "pda");

            yield return Travel(DumpPath);
            PickUp("WorldItem_TornPhoto_Wreck");
            yield return new WaitForSeconds(0.2f);
            AssertStep(_photo, "photo");
            PickUp("WorldItem_RustyKey");
            yield return new WaitForSeconds(0.2f);
            AssertStep(_stash, "enveloppe");
            yield return Talk("Youri", "Dial_Youri", "Tu es coincé ?", "Comment te sortir de là ?", "Ne bouge pas.");
            Assert.IsTrue(QuestManager.IsAwaitingEnding(_slime));
            AssertAllActive();
            // Aucune n'a avancé à la place d'une autre.
            AssertStep(_milk, "medicament");
            AssertStep(_frequency, "pda");
            AssertStep(_photo, "photo");
            AssertStep(_stash, "enveloppe");

            foreach (string item in new[] { "WorldItem_MedicineBox", "WorldItem_PDA_Marek", "WorldItem_TornPhoto_Camp", "WorldItem_Rope" })
                PickUp(item);
            GameObject.Find("Locker_HangedStash").GetComponent<LootContainer>().Interact(_player);
            var transfer = Object.FindAnyObjectByType<TransferUI>();
            Assert.IsTrue(transfer.IsOpen, "Le casier doit s'ouvrir avec la clé.");
            Assert.IsTrue(transfer.TakeAll(), "Tous les objets de quête doivent tenir ensemble.");
            transfer.Close();
            yield return new WaitForSeconds(0.2f);
            AssertStep(_milk, "retour");
            AssertStep(_frequency, "signal");
            AssertStep(_photo, "barman");
            AssertStep(_stash, "ilya");
            MovePlayer(GameObject.Find("Transformer").transform.position + Vector3.forward * 1.6f);
            yield return new WaitForSeconds(0.3f);
            AssertStep(_frequency, "retour");

            yield return Travel(BarPath);
            AssertAllActive();
            yield return ReadPda();
            AssertGained(null, 0f, 0); // rien n'est remis avant un choix
            yield return Approach("Tomas", _milk);
            yield return Approach("Irina", _frequency);
            yield return Approach("Ilya", _stash);
            yield return Talk("Barman", "Dial_Barman_Photo", "Une photo. Tu les connais ?", "J'irai la voir.");
            AssertStep(_photo, "anya");
            AssertAllActive();
        }

        /// <summary>Le PDA liste les cinq quêtes actives, et la fiche de chacune est la sienne.</summary>
        IEnumerator ReadPda()
        {
            var gameState = Object.FindAnyObjectByType<GameStateController>();
            var pda = Object.FindAnyObjectByType<PDAUI>();
            gameState.SetState(GameState.Journal);
            yield return null;
            yield return null;
            CollectionAssert.AreEquivalent(All, pda.DisplayedQuests);
            for (int i = 0; i < All.Length; i++)
            {
                QuestData quest = pda.DisplayedQuests[i];
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(pda.Rows[i].gameObject); // comme un clic ou la manette
                yield return null;
                Assert.AreSame(quest, pda.SelectedQuest);
                StringAssert.Contains(quest.title, pda.DetailsText);
                StringAssert.Contains(QuestManager.GetCurrentStep(quest)?.objective ?? "Prendre une décision.", pda.DetailsText);
            }
            gameState.SetState(GameState.Playing);
            yield return null;
        }

        // ---------- Issues ----------

        IEnumerator GiveMedicine()
        {
            yield return Talk("Tomas", "Dial_Tomas_Return", "Prends. C'est pour Léna.");
            AssertGained(_milk, 15f, 0);
        }

        IEnumerator HideBetrayal()
        {
            yield return Talk("Irina", "Dial_Irina_Return", "Plus rien. Il est mort à son poste.");
            AssertGained(_frequency, 10f, 0);
        }

        IEnumerator RevealBetrayal()
        {
            yield return Talk("Irina", "Dial_Irina_Return", "La vérité. Elle coûte 120.", "120, et tu sauras tout.");
            AssertGained(_frequency, -5f, 120);
        }

        IEnumerator EndStash(string choice, float moral, int money)
        {
            yield return Talk("Ilya", "Dial_Ilya", "Il est mort. Je l'ai trouvé.", choice);
            AssertGained(_stash, moral, money);
        }

        /// <summary>Sort dans la rue, va à la porte d'Anya et répond ainsi à sa question.</summary>
        IEnumerator TellAnya(params string[] answers)
        {
            yield return Travel(StreetPath);
            yield return Approach("Anya", _photo);
            yield return Talk("Anya", "Dial_Anya", answers.Prepend("J'ai une photo de toi.").ToArray());
        }

        IEnumerator SaveYouri()
        {
            yield return Travel(DumpPath);
            yield return Talk("Youri", "Dial_Youri_Stuck", "Attrape la corde !");
            AssertGained(_slime, 15f, 0);
        }

        // ---------- Vérifications ----------

        void AssertStep(QuestData quest, string id)
        {
            Assert.AreEqual(QuestStatus.Active, QuestManager.GetStatus(quest), quest.name);
            Assert.AreEqual(id, QuestManager.GetCurrentStep(quest)?.id, quest.name);
        }

        void AssertAllActive()
        {
            foreach (QuestData quest in All) Assert.AreEqual(QuestStatus.Active, QuestManager.GetStatus(quest), quest.name);
        }

        /// <summary>Ajoute ces effets au total attendu et le compare au joueur ; <paramref name="ended"/> doit être terminée.</summary>
        void AssertGained(QuestData ended, float moral, int money)
        {
            if (ended != null) Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(ended), ended.name);
            string after = ended != null ? $"après {ended.name}" : "avant tout choix";
            _moral = Mathf.Min(100f, _moral + moral);
            _money += money;
            Assert.AreEqual(_moral, MoralManager.Instance.Score, 0.001f, $"Morale {after}.");
            Assert.AreEqual(_money, _player.GetComponent<PlayerWallet>().Balance, $"Argent {after}.");
        }

        void AssertAllEnded(float moral, int earned)
        {
            foreach (QuestData quest in All) Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(quest), quest.name);
            Assert.AreEqual(moral, MoralManager.Instance.Score, 0.001f, "Morale finale.");
            Assert.AreEqual(earned, _player.GetComponent<PlayerWallet>().Balance - _startMoney, "Argent gagné en tout.");
            foreach (string item in new[] { "Item_MedicineBox", "Item_PDA_Marek", "Item_TornPhoto", "Item_RustyKey", "Item_IlyaEnvelope" })
                Assert.AreEqual(0, Inventory.Count(Load<ItemData>("Items/" + item)), $"{item} doit être remis.");
        }

        // ---------- Gestes ----------

        void FindActors()
        {
            _player = Object.FindAnyObjectByType<PlayerHealth>().gameObject;
            _dialogue = Object.FindAnyObjectByType<DialogueManager>();
        }

        /// <summary>Change de scène comme par une porte : joueur, inventaire et quêtes suivent.</summary>
        IEnumerator Travel(string scene)
        {
            Assert.IsTrue(SceneTransitionManager.Load(_player.GetComponent<PlayerHealth>(), scene, null, 0.05f, Color.black));
            for (float end = Time.realtimeSinceStartup + 30f; SceneTransitionManager.IsTransitioning && Time.realtimeSinceStartup < end;)
                yield return null;
            Assert.IsFalse(SceneTransitionManager.IsTransitioning, "Passage non terminé à temps.");
            yield return new WaitForSeconds(0.3f);
            FindActors();
        }

        /// <summary>Se place devant le PNJ : la zone de l'étape de retour doit mener <paramref name="quest"/> à son choix.</summary>
        IEnumerator Approach(string npc, QuestData quest)
        {
            Transform target = GameObject.Find(npc).transform;
            // Irina est au comptoir et Tomas à sa table : on les aborde par derrière.
            float side = npc == "Irina" || npc == "Tomas" ? -1f : 1f;
            MovePlayer(target.position + target.forward * (side * (npc == "Irina" ? 1f : 1.4f)));
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(QuestManager.IsAwaitingEnding(quest), $"Près de {npc}, {quest.name} doit attendre son choix.");
        }

        void MovePlayer(Vector3 position)
        {
            var controller = _player.GetComponent<CharacterController>();
            controller.enabled = false;
            _player.transform.position = position;
            controller.enabled = true;
            Physics.SyncTransforms();
        }

        void PickUp(string name)
        {
            GameObject found = GameObject.Find(name);
            Assert.IsNotNull(found, $"{name} absent.");
            Assert.AreEqual(PickupResult.PickedUp, found.GetComponent<WorldItem>().TryPickup(Inventory), name);
        }

        /// <summary>Parle au PNJ, prend ces choix par leur texte, puis va au bout du dialogue.</summary>
        IEnumerator Talk(string npcName, string dialogueName, params string[] choices)
        {
            var npc = GameObject.Find(npcName).GetComponent<DialogueNPC>();
            DialogueData selected = npc.SelectDialogue(_player);
            Assert.AreEqual(dialogueName, selected != null ? selected.name : null, npcName);
            npc.Interact(_player);
            Assert.IsTrue(_dialogue.IsOpen, "Dialogue refusé.");
            yield return null;
            foreach (string text in choices)
            {
                _dialogue.Advance();
                string[] offered = _dialogue.Choices.Select(c => c.GetComponentInChildren<UnityEngine.UI.Text>().text).ToArray();
                int index = Array.IndexOf(offered, text);
                Assert.GreaterOrEqual(index, 0, $"« {text} » absent de : {string.Join(" / ", offered)}");
                _dialogue.Choose(index);
            }
            if (_dialogue.IsOpen)
            {
                _dialogue.Advance(); // complète la dernière réplique
                _dialogue.Advance();
            }
            Assert.IsFalse(_dialogue.IsOpen, "Le dialogue doit finir.");
            yield return null;
        }

        static T Load<T>(string file) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>($"{Data}{file}.asset");
            Assert.IsNotNull(asset, $"{file} introuvable.");
            return asset;
        }
    }
}
#endif

using System;
using System.Collections;
using Harmont.AI;
using Harmont.Combat;
using Harmont.Core;
using Harmont.Morale;
using Harmont.Player;
using Harmont.Visitors;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Tests PlayMode dans Test_Combat (générée par Build Combat Test) : 2 Vautours en ronde, 1 amical blessé et
    /// 1 Visiteur en guet cohabitent au calme ; un coup de feu met le Visiteur en route.
    /// </summary>
    public sealed class CombatScenePlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/Test_Combat.unity";

        Scene _scene;
        HostileStalkerAI[] _stalkers;
        VisitorAI _visitor;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath,
                new LoadSceneParameters(LoadSceneMode.Additive));
            Assert.IsNotNull(load, $"{ScenePath} introuvable (Tools/Harmont/Build Combat Test).");
            while (!load.isDone) yield return null;
            _scene = SceneManager.GetSceneByPath(ScenePath);
            SceneManager.SetActiveScene(_scene);
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
#endif
            yield return new WaitForSeconds(0.3f); // le joueur se pose, le Visiteur choisit son guet
            _stalkers = Object.FindObjectsByType<HostileStalkerAI>();
            _visitor = Object.FindAnyObjectByType<VisitorAI>();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            // Le MoralManager est persistant (DontDestroyOnLoad) : il ne part pas avec la scène.
            if (MoralManager.Instance != null) Object.Destroy(MoralManager.Instance.gameObject);
            if (_scene.IsValid() && _scene.isLoaded)
            {
                AsyncOperation unload = SceneManager.UnloadSceneAsync(_scene);
                while (unload != null && !unload.isDone) yield return null;
            }
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Start_PatrolsWoundedAndVisitor_StayCalm()
        {
            Assert.AreEqual(2, _stalkers.Length, "deux Vautours attendus");
            var friendlies = Object.FindObjectsByType<FriendlyStalkerAI>();
            Assert.AreEqual(1, friendlies.Length, "un seul Stalker amical attendu");
            Assert.AreEqual(Faction.Friendly, friendlies[0].GetComponent<NPCHealth>().Faction);
            Assert.AreEqual(1, Object.FindObjectsByType<VisitorAI>().Length, "un seul Visiteur attendu");
            GameObject player = Object.FindAnyObjectByType<PlayerHealth>().gameObject;
            Assert.IsTrue(friendlies[0].CanInteract(player), "le blessé doit demander de l'aide");

            Vector3[] starts = Array.ConvertAll(_stalkers, s => s.transform.position);
            var moved = new bool[_stalkers.Length];
            Time.timeScale = 4f;
            float end = Time.time + 20f;
            while (Time.time < end)
            {
                yield return null;
                for (int i = 0; i < _stalkers.Length; i++)
                {
                    Assert.AreEqual(Faction.Hostile, _stalkers[i].GetComponent<NPCHealth>().Faction);
                    Assert.AreEqual(HostileStalkerState.Patrol, _stalkers[i].State, $"{_stalkers[i].name} quitte sa ronde");
                    moved[i] |= Vector3.Distance(starts[i], _stalkers[i].transform.position) > 3f;
                }
                Assert.AreEqual(VisitorState.Observing, _visitor.State, "le Visiteur doit rester en observation");
            }
            Assert.IsTrue(Array.TrueForAll(moved, m => m), "un Vautour ne fait pas sa ronde");
        }

        [UnityTest]
        public IEnumerator Gunshot_SendsVisitorToWatch()
        {
            Assert.IsTrue(_visitor.CanInvestigate, "le Visiteur doit être en guet");
            EventBus.Publish(new GunshotFired(Camera.main.transform.position));
            yield return null;
            Assert.AreEqual(VisitorState.Observing, _visitor.State);
            Assert.IsTrue(_visitor.IsApproachingScene || _visitor.IsStaring, "le Visiteur ignore le coup de feu");
        }
    }
}

using System.Collections;
using Harmont.Core;
using Harmont.Morale;
using Harmont.Visitors;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Tests PlayMode dans la cour Test_Visitor (générée par Build Visitor Test) : le Visiteur y est actif ;
    /// à morale moyenne, un bruit le fait apparaître dans le champ et fixer le joueur ; un changement de
    /// morale en cours de partie (curseur F1) bascule aussitôt son comportement.
    /// </summary>
    public sealed class VisitorYardPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/Test_Visitor.unity";

        Scene _scene;
        MoralManager _moral;
        VisitorAI _visitor;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath,
                new LoadSceneParameters(LoadSceneMode.Additive));
            Assert.IsNotNull(load, $"{ScenePath} introuvable (Tools/Harmont/Build Visitor Test).");
            while (!load.isDone) yield return null;
            _scene = SceneManager.GetSceneByPath(ScenePath);
            SceneManager.SetActiveScene(_scene);
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
#endif
            yield return new WaitForSeconds(0.3f); // le joueur se pose, le Visiteur choisit son guet
            _moral = MoralManager.Instance;
            Assert.IsNotNull(_moral, "MoralManager absent de la cour.");
            _visitor = Object.FindAnyObjectByType<VisitorAI>();
            Assert.IsNotNull(_visitor, "Le Visiteur doit être actif et présent dans la cour.");
            Assert.IsTrue(_visitor.enabled, "VisitorAI doit être activé dans la cour.");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            // Le MoralManager est persistant (DontDestroyOnLoad) : il ne part pas avec la scène.
            if (_moral != null) Object.Destroy(_moral.gameObject);
            if (_scene.IsValid() && _scene.isLoaded)
            {
                AsyncOperation unload = SceneManager.UnloadSceneAsync(_scene);
                while (unload != null && !unload.isDone) yield return null;
            }
            Time.timeScale = 1f;
            UnityEngine.InputSystem.InputSystem.actions.FindActionMap("UI").Disable();
            UnityEngine.InputSystem.InputSystem.actions.FindActionMap("Player").Enable();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Noise_AtMorale50_VisitorAppearsInViewAndStaresAtPlayer()
        {
            SetMoral(50f);
            yield return null;
            Assert.AreEqual(VisitorState.Observing, _visitor.State, "Morale 50 : guet.");
            Assert.IsFalse(_visitor.IsStaring, "Caché avant le bruit.");

            Transform eye = Camera.main.transform;
            EventBus.Publish(new NoiseEmitted(eye.position, 10f));
            yield return null;
            Assert.IsTrue(_visitor.IsStaring, "Le bruit doit le faire apparaître.");

            Vector3 toVisitor = Flat(_visitor.transform.position - eye.position);
            Assert.LessOrEqual(Vector3.Angle(Flat(eye.forward), toVisitor),
                _visitor.Config.observeAppearViewAngle + 1f, "Il apparaît dans le champ.");
            Assert.Greater(Vector3.Dot(_visitor.transform.forward, -toVisitor.normalized), 0.99f,
                "Il fait face au joueur.");
            Assert.IsTrue(_visitor.GetComponent<ParticleSystem>().isEmitting, "Le nuage se forme.");
        }

        [UnityTest]
        public IEnumerator MoraleChange_WhileLurking_SwitchesBehaviourAtOnce()
        {
            SetMoral(60f);
            yield return null;
            Assert.AreEqual(VisitorState.Observing, _visitor.State);

            SetMoral(80f); // haute : traversée passive
            yield return null;
            Assert.AreEqual(VisitorState.Passive, _visitor.State, "Morale haute : passif aussitôt.");
            Assert.IsTrue(_visitor.GetComponent<ParticleSystem>().isEmitting, "Le nuage de la traversée se forme.");
        }

        [UnityTest]
        public IEnumerator MoraleLow_WhileLurking_SwitchesToPassive()
        {
            SetMoral(50f);
            yield return null;
            Assert.AreEqual(VisitorState.Observing, _visitor.State);

            SetMoral(20f);
            yield return null;
            Assert.AreEqual(VisitorState.Passive, _visitor.State, "Morale basse : passif en attendant son état propre.");
        }

        void SetMoral(float score) => _moral.ModifyMoral(score - _moral.Score, "test");

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}

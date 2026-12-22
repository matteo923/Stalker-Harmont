#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Harmont.AI;
using Harmont.Combat;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// Buste penché du prefab Player (Q à gauche, E à droite, clavier virtuel) : tête et caméra décalées du bon côté puis
    /// revenues, pieds en place, marche possible, bloqué par un mur ; derrière un angle, se pencher expose à la vue et aux
    /// balles d'un PNJ.
    /// </summary>
    public sealed class LeanPlayModeTests
    {
        const string PlayerPath = "Assets/_Project/Prefabs/Player.prefab";
        const string NpcPath = "Assets/_Project/Prefabs/NPC_Stalker.prefab";
        static readonly Vector3 Origin = new(1200f, 0f, -900f);

        readonly List<GameObject> _objects = new();
        Keyboard _keyboard;
        GameObject _player;
        BodyLean _lean;
        Transform _head, _target;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _keyboard = InputSystem.AddDevice<Keyboard>();
            InputSystem.actions.FindActionMap("Player").Enable();
            Box(new Vector3(0f, -0.5f, 0f), new Vector3(60f, 1f, 60f));
            _player = Spawn(PlayerPath, Vector3.zero);
            _lean = _player.GetComponent<BodyLean>();
            Assert.IsNotNull(_lean, "BodyLean absent du prefab (Build Player).");
            var animator = _player.GetComponentInChildren<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _head = animator.GetBoneTransform(HumanBodyBones.Head);
            _target = _player.transform.Find("CameraTarget");
            yield return new WaitForSeconds(0.4f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            InputSystem.RemoveDevice(_keyboard);
            foreach (GameObject go in _objects) Object.Destroy(go);
            _objects.Clear();
            yield return null;
        }

        GameObject Box(Vector3 center, Vector3 size)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.position = Origin + center;
            box.transform.localScale = size;
            _objects.Add(box);
            return box;
        }

        GameObject Spawn(string path, Vector3 offset)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, $"{path} introuvable.");
            GameObject go = Object.Instantiate(prefab, Origin + offset, Quaternion.identity);
            _objects.Add(go);
            return go;
        }

        void Press(params Key[] keys) => InputSystem.QueueStateEvent(_keyboard, new KeyboardState(keys));

        [Test]
        public void Keys_AreNotShared()
        {
            InputActionMap map = InputSystem.actions.FindActionMap("Player", true);
            Assert.IsTrue(map.FindAction("LeanLeft", true).bindings.Any(b => b.path == "<Keyboard>/q"));
            Assert.IsTrue(map.FindAction("LeanRight", true).bindings.Any(b => b.path == "<Keyboard>/e"));
            foreach (IGrouping<string, InputBinding> key in map.bindings.Where(b => !b.isComposite).GroupBy(b => b.path))
                Assert.AreEqual(1, key.Count(), $"{key.Key} sert à plusieurs actions");
        }

        [UnityTest] public IEnumerator Q_LeansLeft() => Leans(Key.Q, -1f);
        [UnityTest] public IEnumerator E_LeansRight() => Leans(Key.E, 1f);

        IEnumerator Leans(Key key, float side)
        {
            float head = _head.position.x, target = _target.position.x;
            Vector3 feet = _player.transform.position;
            Press(key);
            yield return new WaitForSeconds(0.8f);
            Assert.AreEqual(side, _lean.Amount, 0.05f);
            Debug.Log($"[Test] Penché : tête {_head.position.x - head:0.00} m, caméra {_target.position.x - target:0.00} m.");
            Assert.Greater((_head.position.x - head) * side, 0.18f, "tête à peine décalée");
            Assert.Greater((_target.position.x - target) * side, 0.4f, "caméra non décalée");
            Assert.Greater((Camera.main.transform.position.x - _player.transform.position.x) * side, 0.5f, "caméra du mauvais côté");
            Assert.Less(Vector3.Distance(feet, _player.transform.position), 0.05f, "pieds déplacés");

            Press();
            yield return new WaitForSeconds(0.8f);
            Assert.AreEqual(0f, _lean.Amount, 0.01f, "ne se redresse pas");
            Assert.AreEqual(target, _target.position.x, 0.02f);
            Assert.AreEqual(head, _head.position.x, 0.08f);
        }

        [UnityTest]
        public IEnumerator Leaning_StillWalks_ButNeverRuns()
        {
            var motor = _player.GetComponent<PlayerMotor>();
            Press(Key.E, Key.W, Key.LeftShift);
            yield return new WaitForSeconds(0.6f);
            Vector3 start = _player.transform.position;
            yield return new WaitForSeconds(1f);
            Assert.IsFalse(motor.IsRunning, "court penché");
            Vector3 moved = _player.transform.position - start;
            Assert.AreEqual(1f, moved.z, 0.15f, "vitesse de visée attendue");
            Assert.Less(Mathf.Abs(moved.x) + Mathf.Abs(moved.y), 0.05f, "dévié par sa capsule de tir");
        }

        [UnityTest]
        public IEnumerator WallBeside_LimitsLean()
        {
            Box(new Vector3(0.6f, 1.5f, 0f), new Vector3(0.3f, 3f, 3f)); // face à 0,45 m
            yield return new WaitForFixedUpdate();
            Press(Key.E);
            yield return new WaitForSeconds(0.8f);
            Assert.Less(_lean.Amount, 0.7f, "se penche dans le mur");
            Assert.Less(_target.position.x, Origin.x + 0.45f, "caméra dans le mur");
        }

        /// <summary>L'IA place ses sorties de couverture d'après LeanPoint : les vrais yeux doivent y être.</summary>
        [UnityTest]
        public IEnumerator Npc_EyesMoveAsPredicted([Values(-1f, 1f)] float side)
        {
            GameObject npc = Spawn(NpcPath, new Vector3(8f, 0f, 0f));
            npc.GetComponent<UnityEngine.AI.NavMeshAgent>().enabled = false;
            npc.GetComponent<HostileStalkerAI>().enabled = false;
            var animator = npc.GetComponentInChildren<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            Transform eyes = animator.GetBoneTransform(HumanBodyBones.Head).Find("Eyes");
            var locomotion = npc.GetComponent<NPCLocomotion>();
            locomotion.AimAt(npc.transform.position + new Vector3(0f, 1.3f, 10f));
            yield return new WaitForSeconds(1f);
            float upright = eyes.position.x;
            locomotion.Lean = side;
            yield return new WaitForSeconds(1f);
            float actual = (eyes.position.x - upright) * side;
            float predicted = Mathf.Abs(npc.GetComponent<BodyLean>().LeanPoint(npc.transform.position + Vector3.up * 1.65f).x
                - npc.transform.position.x);
            Debug.Log($"[Test] Yeux décalés de {actual:0.00} m, prévu {predicted:0.00} m.");
            Assert.AreEqual(predicted, actual, 0.06f);
        }

        [UnityTest]
        public IEnumerator BehindCorner_LeaningExposesToSightAndBullets()
        {
            // Mur entre les deux, dont l'angle est juste à droite du joueur ; le PNJ lui fait face.
            Box(new Vector3(-2.84f, 1.5f, 1f), new Vector3(6f, 3f, 0.3f)); // angle à x = 0,16
            _player.GetComponentInChildren<Flashlight>().SetOn(true);
            GameObject npc = Spawn(NpcPath, new Vector3(0f, 0f, 9f));
            npc.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            npc.GetComponent<UnityEngine.AI.NavMeshAgent>().enabled = false;
            npc.GetComponent<HostileStalkerAI>().enabled = false;
            npc.GetComponent<NPCLocomotion>().enabled = false;
            npc.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var perception = npc.GetComponent<NPCPerception>();
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(perception.CanSeePlayer, "vu à travers le mur");

            Press(Key.E);
            yield return new WaitForSeconds(0.8f);
            Assert.IsTrue(perception.CanSeePlayer, "penché hors de l'angle, il devrait être vu");
            Vector3 from = npc.transform.position + Vector3.up * 1.4f;
            Assert.IsTrue(Physics.Raycast(from, perception.LastSeenBodyPoint - from, out RaycastHit hit, 20f,
                LayerMask.GetMask("Default", "Environment", "Interactable", "Player"), QueryTriggerInteraction.Ignore));
            Assert.AreSame(_player.GetComponent<PlayerHealth>(), hit.collider.GetComponentInParent<IDamageable>(),
                "vu mais intouchable");

            Press();
            yield return new WaitForSeconds(0.8f);
            Assert.IsFalse(perception.CanSeePlayer, "redressé, il devrait être caché");
        }
    }
}
#endif

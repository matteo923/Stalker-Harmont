using System.Collections;
using System.Linq;
using Harmont.AI;
using Harmont.Combat;
using Harmont.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Effondrement physique du prefab NPC_Stalker : au coup mortel, il lâche son arme, s'écroule sans traverser le sol
    /// ni se disloquer, s'immobilise, et son cadavre ne barre pas le passage ; les balles le font saigner (BloodEffects). La mort du joueur est dans
    /// HitDeathPlayModeTests.
    /// </summary>
    public sealed class RagdollPlayModeTests
    {
        const string PrefabPath = "Assets/_Project/Prefabs/NPC_Stalker.prefab";
        const float MaxGap = 0.06f; // m, écart toléré entre deux membres articulés

        // Loin de l'origine : à l'écart des scènes éventuellement chargées.
        static readonly Vector3 Origin = new(-500f, 0f, 500f);

        GameObject _floor, _npc, _shooter, _walker;
        Ragdoll _ragdoll;
        NPCHealth _health;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
#else
            GameObject prefab = null;
#endif
            Assert.IsNotNull(prefab, $"{PrefabPath} introuvable (Tools/Harmont/Build NPC Stalker).");
            _floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _floor.transform.position = Origin + Vector3.down * 0.5f;
            _floor.transform.localScale = new Vector3(30f, 1f, 30f);
            _shooter = new GameObject("Shooter");
            _shooter.transform.position = Origin + Vector3.forward * 8f;

            // Pas de NavMesh ici : ni agent ni IA.
            var holder = new GameObject("Holder");
            holder.SetActive(false);
            _npc = Object.Instantiate(prefab, Origin, Quaternion.identity, holder.transform);
            _npc.GetComponent<NavMeshAgent>().enabled = false;
            _npc.GetComponent<NPCLocomotion>().enabled = false;
            _npc.GetComponent<HostileStalkerAI>().enabled = false;
            _npc.GetComponent<NPCPerception>().enabled = false;
            _npc.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate; // pas de caméra
            _npc.transform.SetParent(null, true);
            Object.Destroy(holder);
            _ragdoll = _npc.GetComponent<Ragdoll>();
            _health = _npc.GetComponent<NPCHealth>();
            yield return new WaitForSeconds(0.2f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (Rigidbody body in Object.FindObjectsByType<Rigidbody>())
                if ((body.position - Origin).sqrMagnitude < 900f && body.transform.parent == null) Object.Destroy(body.gameObject); // arme
            Object.Destroy(_npc);
            Object.Destroy(_floor);
            Object.Destroy(_shooter);
            if (_walker != null) Object.Destroy(_walker);
            yield return null;
        }

        void Shoot(float height) => _health.TakeDamage(new DamageInfo(1000f, DamageType.Physical, _shooter,
            Origin + new Vector3(0f, height, 0.15f)));

        IEnumerator WaitSettled()
        {
            float limit = Time.time + 5f;
            while (!_ragdoll.IsSettled && Time.time < limit) yield return null;
            Assert.IsTrue(_ragdoll.IsSettled, "la chute ne finit pas");
        }

        [UnityTest]
        public IEnumerator Death_CollapsesInOnePiece([Values(1.65f, 1.25f, 0.6f)] float hitHeight)
        {
            Transform hips = _ragdoll.Parts[0].bone, head = _ragdoll.Parts[3].bone;
            Assert.AreEqual(HumanBodyBones.Head.ToString(), head.name, "membre 3 : la tête");
            Transform weapon = _npc.GetComponentsInChildren<MeshFilter>()
                .Select(f => f.transform).First(t => t.IsChildOf(_npc.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.RightHand)));
            float standing = head.position.y;
            Assert.IsNull(_ragdoll.BodyOf(0), "physique active avant la mort");

            Shoot(hitHeight);
            Assert.IsTrue(_ragdoll.IsActive);
            Assert.AreEqual(standing, head.position.y, 0.01f, "le corps saute à l'instant de la mort");
            Assert.IsFalse(weapon.IsChildOf(_npc.transform), "arme encore en main");

            float gap = 0f, lowest = 1f, fastest = 0f;
            float limit = Time.time + 5f;
            while (!_ragdoll.IsSettled && Time.time < limit)
            {
                yield return new WaitForFixedUpdate();
                for (int i = 0; i < _ragdoll.Parts.Count; i++)
                {
                    Rigidbody body = _ragdoll.BodyOf(i);
                    lowest = Mathf.Min(lowest, body.worldCenterOfMass.y);
                    fastest = Mathf.Max(fastest, body.linearVelocity.magnitude);
                    if (!body.TryGetComponent(out ConfigurableJoint joint)) continue;
                    gap = Mathf.Max(gap, Vector3.Distance(body.position,
                        joint.connectedBody.position + joint.connectedBody.rotation * joint.connectedAnchor));
                }
            }
            Debug.Log($"[RagdollPlayModeTests] touché à {hitHeight:0.00} m : écart {gap:0.000} m, plus bas {lowest:0.00} m, {fastest:0.0} m/s, tête à {head.position.y:0.00} m, hanches à {hips.position.y:0.00} m");
            Assert.IsTrue(_ragdoll.IsSettled, "la chute ne finit pas");
            Assert.Less(gap, MaxGap, "membres disloqués");
            Assert.Greater(lowest, -0.05f, "traverse le sol");
            Assert.Less(fastest, 10f, "membre projeté");
            Assert.Less(head.position.y, 0.6f, "tête encore haute");
            Assert.Less(hips.position.y, 0.5f, "hanches encore hautes");
            Assert.Less(Vector3.Distance(hips.position, Origin), 2f, "corps projeté au loin");

            Vector3 rest = hips.position;
            yield return new WaitForSeconds(1f);
            Assert.Less(Vector3.Distance(rest, hips.position), 0.1f, "le cadavre bouge encore");
        }

        [UnityTest]
        public IEnumerator Corpse_DoesNotBlockThePlayer()
        {
            Shoot(1.25f);
            yield return WaitSettled();

            _walker = new GameObject("Walker") { layer = LayerMask.NameToLayer("Player") };
            Vector3 body = _ragdoll.Parts[0].bone.position;
            _walker.transform.position = new Vector3(body.x - 2f, 0.1f, body.z);
            var controller = _walker.AddComponent<CharacterController>();
            controller.center = Vector3.up * 0.9f;
            controller.height = 1.8f;
            controller.radius = 0.3f;
            float highest = 0f;
            for (int i = 0; i < 100; i++)
            {
                controller.Move(new Vector3(0.04f, -0.05f, 0f));
                highest = Mathf.Max(highest, _walker.transform.position.y);
                yield return null;
            }
            Assert.Greater(_walker.transform.position.x, body.x + 1.5f, "bloqué par le cadavre");
            Assert.Less(highest, 0.15f, "monte sur le cadavre");
        }

        [UnityTest]
        public IEnumerator Bullets_DrawBlood_ThenPoolSpreads()
        {
            var blood = _npc.GetComponent<BloodEffects>();
            _health.TakeDamage(new DamageInfo(1f, DamageType.Gravity, _shooter, Origin + Vector3.up));
            Assert.AreEqual(0, blood.StainCount, "seules les balles font saigner");

            _health.TakeDamage(new DamageInfo(1f, DamageType.Physical, _shooter, Origin + new Vector3(0f, 1.25f, 0.15f)));
            Assert.AreEqual(1, blood.StainCount, "tache sur le corps");
            Assert.Greater(blood.SplatCount, 0, "éclaboussures au sol");
            Assert.Greater(blood.DropCount, 0, "gouttes");
            var stain = _npc.GetComponentInChildren<UnityEngine.Rendering.Universal.DecalProjector>();
            Assert.IsNotNull(stain, "la tache doit être portée par un os");
            Assert.IsTrue(_ragdoll.Parts.Any(p => p.bone == stain.transform.parent));
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(0f, blood.PoolDiameter, "flaque avant la mort");

            Shoot(1.25f);
            yield return WaitSettled();
            float early = blood.PoolDiameter;
            Assert.Greater(early, 0f, "pas de flaque sous le cadavre");
            yield return new WaitForSeconds(1.5f);
            Assert.Greater(blood.PoolDiameter, early, "la flaque ne s’étend pas");
        }

        [UnityTest]
        public IEnumerator StandUp_GivesTheBodyBackToTheAnimator()
        {
            var animator = _npc.GetComponentInChildren<Animator>();
            Transform head = _ragdoll.Parts[3].bone;
            float standing = head.position.y;
            Shoot(1.25f);
            yield return WaitSettled();

            _ragdoll.StandUp();
            yield return null;
            yield return null;
            Assert.IsFalse(_ragdoll.IsActive);
            Assert.IsTrue(animator.enabled);
            Assert.IsEmpty(_npc.GetComponentsInChildren<Rigidbody>(), "corps rigides restants");
            Assert.IsEmpty(_npc.GetComponentsInChildren<Joint>(), "articulations restantes");
            Assert.AreEqual(standing, head.position.y, 0.05f, "pose de l'Animator non reprise");
        }
    }
}

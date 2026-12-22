#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using Harmont.AI;
using Harmont.Core;
using Harmont.Morale;
using Harmont.Player;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// Meurtre injustifié dans Test_Stalkers : tuer un Neutre ou un Amical coûte 20 de morale, sauf s'il a attaqué le
    /// premier (blessure ou simple tir) ; riposter ne compte pas ; un hostile ou un PNJ tué par un autre ne coûte rien.
    /// </summary>
    public sealed class MoralWitnessPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/Test_Stalkers.unity";
        const float Loss = 20f;

        Scene _scene;
        GameObject _player, _npc;
        NPCHealth _health;
        HostileStalkerAI _ai;

        static float Moral => MoralManager.Instance.Score;
        static int Murders => MoralManager.Instance.History.Count(c => c.reason == "Killed innocent");

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath,
                new LoadSceneParameters(LoadSceneMode.Additive));
            Assert.IsNotNull(load, $"{ScenePath} introuvable (Tools/Harmont/Build Stalker Test).");
            while (!load.isDone) yield return null;
            _scene = SceneManager.GetSceneByPath(ScenePath);
            SceneManager.SetActiveScene(_scene);
            _player = Object.FindAnyObjectByType<PlayerHealth>().gameObject;
            foreach (HostileStalkerAI stalker in Object.FindObjectsByType<HostileStalkerAI>())
            {
                stalker.enabled = false; // ni ronde ni tir
                if (stalker.name == "Stalker_1") _npc = stalker.gameObject;
                else stalker.gameObject.SetActive(false);
            }
            _ai = _npc.GetComponent<HostileStalkerAI>();
            _health = _npc.GetComponent<NPCHealth>();
            Assert.IsNotNull(_npc.GetComponent<MoralWitness>(), "MoralWitness absent du prefab (Tools/Harmont/Build NPC Stalker).");
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (MoralManager.Instance != null) Object.Destroy(MoralManager.Instance.gameObject); // persistant
            AsyncOperation unload = SceneManager.UnloadSceneAsync(_scene);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            yield return null;
        }

        void HitNpc(float amount, GameObject source) => _health.TakeDamage(
            new DamageInfo(amount, DamageType.Physical, source, _npc.transform.position + Vector3.up));

        void NpcHitsPlayer() => _player.GetComponent<PlayerHealth>().TakeDamage(
            new DamageInfo(5f, DamageType.Physical, _npc, _player.transform.position));

        [UnityTest]
        public IEnumerator Unprovoked_CostsMoral_ExceptHostile(
            [Values(Faction.Hostile, Faction.Neutral, Faction.Friendly)] Faction faction)
        {
            _health.Faction = faction;
            float before = Moral;
            HitNpc(10f, _player);
            Assert.AreEqual(before, Moral, "blesser ne coûte rien");
            HitNpc(1000f, _player);
            HitNpc(1000f, _player); // déjà mort
            bool innocent = faction != Faction.Hostile;
            Assert.AreEqual(innocent ? before - Loss : before, Moral, 0.001f);
            Assert.AreEqual(innocent ? 1 : 0, Murders);
            yield return null;
        }

        [UnityTest]
        public IEnumerator AttackedFirst_CostsNothing(
            [Values(Faction.Hostile, Faction.Neutral, Faction.Friendly)] Faction faction)
        {
            _health.Faction = faction;
            float before = Moral;
            NpcHitsPlayer();
            HitNpc(10f, _player);
            HitNpc(1000f, _player);
            Assert.AreEqual(before, Moral);
            Assert.AreEqual(0, Murders);
            yield return null;
        }

        [UnityTest]
        public IEnumerator FightingBack_IsStillMurder([Values(Faction.Neutral, Faction.Friendly)] Faction faction)
        {
            _health.Faction = faction;
            float before = Moral;
            HitNpc(10f, _player);
            NpcHitsPlayer();
            HitNpc(1000f, _player);
            Assert.AreEqual(before - Loss, Moral, 0.001f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator KilledByOther_CostsNothing([Values(Faction.Neutral, Faction.Friendly)] Faction faction)
        {
            _health.Faction = faction;
            float before = Moral;
            HitNpc(10f, _player);
            HitNpc(1000f, null);
            Assert.AreEqual(before, Moral);
            yield return null;
        }

        [UnityTest]
        public IEnumerator AnotherAttacker_DoesNotExcuseTheVictim()
        {
            _health.Faction = Faction.Neutral;
            float before = Moral;
            _player.GetComponent<PlayerHealth>().TakeDamage(new DamageInfo(5f, DamageType.Physical));
            HitNpc(1000f, _player);
            Assert.AreEqual(before - Loss, Moral, 0.001f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ShotAtPlayer_CountsAsAttack()
        {
            _health.Faction = Faction.Neutral;
            float before = Moral;
            var controller = _player.GetComponent<CharacterController>();
            controller.enabled = false;
            _player.transform.position = _npc.transform.position + _npc.transform.forward * 8f;
            controller.enabled = true;
            _player.GetComponent<PlayerHealth>().SetResistance(DamageType.Physical, 1f); // aucun DamageTaken : le tir seul compte
            Physics.SyncTransforms();

            bool fired = false;
            _ai.Fired += () => fired = true;
            _ai.enabled = true;
            float limit = Time.time + 15f;
            while (!fired && Time.time < limit) yield return null;
            Assert.IsTrue(fired, "le PNJ n'a pas tiré");
            HitNpc(1000f, _player);
            Assert.AreEqual(before, Moral);
        }
    }
}
#endif

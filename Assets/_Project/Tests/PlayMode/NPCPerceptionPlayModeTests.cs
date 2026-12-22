using System.Collections;
using Harmont.AI;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Vue du prefab NPC_Stalker face au prefab Player : cône, portée, occlusion, et durée de détection dans le noir,
    /// en pleine lumière et lampe allumée. Ouïe : boulon réel, rayon du bruit, coup de feu, oubli.
    /// </summary>
    public sealed class NPCPerceptionPlayModeTests
    {
        const string NpcPath = "Assets/_Project/Prefabs/NPC_Stalker.prefab";
        const string PlayerPath = "Assets/_Project/Prefabs/Player.prefab";
        const string BoltConfigPath = "Assets/_Project/ScriptableObjects/Items/BoltConfig.asset";

        // Loin de l'origine : à l'écart des scènes éventuellement chargées.
        static readonly Vector3 Origin = new(900f, 0f, 900f);

        GameObject _floor, _wall, _npc, _player, _lamp, _pool;
        NPCPerception _perception;
        Flashlight _flashlight;
        UnityEngine.Rendering.AmbientMode _ambientMode;
        Color _ambient;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _ambientMode = RenderSettings.ambientMode;
            _ambient = RenderSettings.ambientLight;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;
            _floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _floor.transform.position = Origin + Vector3.down * 0.5f;
            _floor.transform.localScale = new Vector3(100f, 1f, 100f);
            _npc = Spawn(NpcPath, Origin);
            _npc.GetComponent<UnityEngine.AI.NavMeshAgent>().enabled = false; // pas de NavMesh ici
            _npc.GetComponent<NPCLocomotion>().enabled = false;
            _npc.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _perception = _npc.GetComponent<NPCPerception>();
            Assert.IsNotNull(_perception, "NPCPerception absent (Tools/Harmont/Build NPC Stalker).");
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (GameObject go in new[] { _npc, _player, _floor, _wall, _lamp, _pool })
                if (go != null) Object.Destroy(go);
            RenderSettings.ambientMode = _ambientMode;
            RenderSettings.ambientLight = _ambient;
            yield return null;
        }

        static GameObject Spawn(string path, Vector3 position)
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
#else
            GameObject prefab = null;
#endif
            Assert.IsNotNull(prefab, $"{path} introuvable.");
            return Object.Instantiate(prefab, position, Quaternion.identity);
        }

        void PlacePlayer(float angle, float distance)
        {
            _player = Spawn(PlayerPath, Origin + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * distance);
            _flashlight = _player.GetComponentInChildren<Flashlight>();
            foreach (Light other in Object.FindObjectsByType<Light>())
                if (other.gameObject != _flashlight.gameObject) other.enabled = false; // noir complet
        }

        void Illuminate()
        {
            _lamp = new GameObject("Lamp");
            _lamp.transform.position = _player.transform.position + Vector3.up * 4f;
            var light = _lamp.AddComponent<Light>();
            light.type = LightType.Point;
            light.intensity = 30f;
            light.range = 12f;
            light.shadows = LightShadows.Soft;
        }

        [UnityTest]
        public IEnumerator Eyes_LookAhead()
        {
            Transform eyes = _npc.transform.Find("Model").GetComponentInChildren<Animator>()
                .GetBoneTransform(HumanBodyBones.Head).Find("Eyes");
            yield return new WaitForSeconds(0.5f);
            float angle = Vector3.Angle(eyes.forward, _npc.transform.forward);
            Debug.Log($"[NPCPerception] regard à {angle:0.0}° de l'avant, yeux à {eyes.position.y - Origin.y:0.00} m");
            Assert.Less(angle, 20f, "le regard s'écarte de l'avant du PNJ");
        }

        [UnityTest] public IEnumerator Sees_Ahead() => Sight(0f, 10f, false, true);
        [UnityTest] public IEnumerator Sees_InsideCone() => Sight(40f, 10f, false, true);
        [UnityTest] public IEnumerator Sees_ConeEdge() => Sight(65f, 10f, false, true);
        [UnityTest] public IEnumerator Blind_OutsideCone() => Sight(100f, 10f, false, false);
        [UnityTest] public IEnumerator Blind_Behind() => Sight(180f, 5f, false, false);
        [UnityTest] public IEnumerator Notices_RightBehind() => Sight(180f, 1.5f, false, true);
        [UnityTest] public IEnumerator Sees_NearLimit() => Sight(0f, 38f, false, true);
        [UnityTest] public IEnumerator Blind_BeyondRange() => Sight(0f, 42f, false, false);
        [UnityTest] public IEnumerator Blind_ThroughWall() => Sight(0f, 10f, true, false);

        IEnumerator Sight(float angle, float distance, bool wall, bool expected)
        {
            PlacePlayer(angle, distance);
            if (wall)
            {
                _wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _wall.transform.position = Origin + new Vector3(0f, 1.5f, 5f);
                _wall.transform.localScale = new Vector3(6f, 3f, 0.3f);
            }
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(expected, _perception.CanSeePlayer);
            Assert.AreEqual(expected, _perception.Awareness > 0f);
        }

        [UnityTest]
        public IEnumerator Detection_DarkSlowest_FlashlightFastest()
        {
            PlacePlayer(0f, 8f);
            float dark = 0f, lit = 0f, lamp = 0f;
            yield return Measure(t => dark = t);
            Assert.AreEqual(0f, _perception.PlayerLight, 0.01f, "noir attendu");
            _flashlight.SetOn(true);
            yield return Measure(t => lamp = t);
            _flashlight.SetOn(false);
            Illuminate();
            yield return Measure(t => lit = t);
            Assert.Greater(_perception.PlayerLight, 0.9f, "pleine lumière attendue");
            Debug.Log($"[NPCPerception] détection : noir {dark:0.00} s, lumière {lit:0.00} s, lampe {lamp:0.00} s");
            Assert.AreEqual(2f, dark, 0.3f);
            Assert.AreEqual(0.5f, lit, 0.2f);
            Assert.AreEqual(0.25f, lamp, 0.2f);
        }

        IEnumerator Measure(System.Action<float> result)
        {
            _perception.enabled = false; // oublie le joueur et relit les lumières au prochain contrôle
            yield return new WaitForSeconds(2.1f);
            _perception.enabled = true;
            float start = Time.time;
            while (!_perception.HasDetectedPlayer && Time.time < start + 8f) yield return null;
            Assert.IsTrue(_perception.HasDetectedPlayer, "joueur jamais détecté");
            result(Time.time - start);
        }

        [UnityTest]
        public IEnumerator Hidden_IsForgotten()
        {
            PlacePlayer(0f, 8f);
            _flashlight.SetOn(true);
            yield return new WaitForSeconds(1f);
            Assert.IsTrue(_perception.HasDetectedPlayer, "joueur non détecté");
            Object.Destroy(_player);
            yield return new WaitForSeconds(1f);
            Assert.IsTrue(_perception.HasDetectedPlayer, "oublié trop tôt");
            Assert.IsTrue(_perception.LastSeenPosition.HasValue);
            yield return new WaitForSeconds(9.6f);
            Assert.IsFalse(_perception.HasDetectedPlayer, "jamais oublié");
            Assert.IsFalse(_perception.LastSeenPosition.HasValue);
        }

        [UnityTest]
        public IEnumerator Bolt_BehindNpc_DrawsAttention()
        {
            BoltPool pool = CreateBoltPool();
            Vector3 target = Origin + new Vector3(0f, 0f, -4f); // derrière lui, hors de vue
            pool.Launch(target + Vector3.up * 1.5f, Quaternion.identity, Vector3.down * 3f);
            Assert.IsNull(_perception.LastKnownPosition, "alerté avant le choc");
            float end = Time.time + 3f;
            while (!_perception.LastKnownPosition.HasValue && Time.time < end) yield return null;
            Assert.IsTrue(_perception.LastKnownPosition.HasValue, "boulon non entendu");
            Assert.Less(Vector3.Distance(target, _perception.LastKnownPosition.Value), 0.5f);
            Assert.IsFalse(_perception.HeardGunshot);
            Assert.IsFalse(_perception.HasDetectedPlayer, "un bruit ne détecte pas le joueur");
        }

        [UnityTest]
        public IEnumerator Bolt_TooFar_IsIgnored()
        {
            BoltPool pool = CreateBoltPool();
            BoltProjectile bolt = pool.Launch(Origin + new Vector3(0f, 1.5f, -12f), Quaternion.identity, Vector3.down * 3f);
            var impact = bolt.GetComponent<BoltImpact>();
            float end = Time.time + 3f;
            while (impact.SoundsThisThrow == 0 && Time.time < end) yield return null;
            Assert.Greater(impact.SoundsThisThrow, 0, "le boulon n'a pas touché le sol");
            Assert.IsNull(_perception.LastKnownPosition);
        }

        [Test]
        public void Gunshot_IsRecognized_WithinRange()
        {
            Vector3 far = Origin + Vector3.back * 60f, near = Origin + Vector3.back * 30f;
            EventBus.Publish(new GunshotFired(far));
            Assert.IsNull(_perception.LastHeardPosition, "entendu hors de portée");
            // Même ordre que WeaponController : le bruit du tir ne masque pas le coup de feu.
            EventBus.Publish(new GunshotFired(near));
            EventBus.Publish(new NoiseEmitted(near, 40f));
            Assert.AreEqual(near, _perception.LastKnownPosition);
            Assert.IsTrue(_perception.HeardGunshot);
        }

        [UnityTest]
        public IEnumerator Noise_YieldsToSight_ThenIsForgotten()
        {
            PlacePlayer(0f, 8f);
            yield return new WaitForSeconds(0.5f);
            Vector3 noise = Origin + Vector3.back * 3f;
            EventBus.Publish(new NoiseEmitted(noise, 6f));
            Assert.IsTrue(_perception.CanSeePlayer);
            Assert.AreEqual(_perception.LastSeenPosition, _perception.LastKnownPosition, "le joueur en vue prime");
            Object.Destroy(_player);
            yield return new WaitForSeconds(0.3f);
            EventBus.Publish(new NoiseEmitted(noise, 6f));
            Assert.AreEqual(noise, _perception.LastKnownPosition, "le bruit le plus récent prime hors de vue");
            yield return new WaitForSeconds(9.5f);
            Assert.AreEqual(noise, _perception.LastKnownPosition, "oublié trop tôt");
            yield return new WaitForSeconds(0.8f);
            Assert.IsNull(_perception.LastKnownPosition, "jamais oublié");
        }

        [Test]
        public void Disabled_HearsNothing()
        {
            _perception.enabled = false;
            EventBus.Publish(new NoiseEmitted(Origin, 6f));
            Assert.IsNull(_perception.LastKnownPosition);
        }

        BoltPool CreateBoltPool()
        {
            _pool = new GameObject("TestBoltPool");
            _pool.SetActive(false);
            var pool = _pool.AddComponent<BoltPool>();
#if UNITY_EDITOR
            var config = AssetDatabase.LoadAssetAtPath<BoltConfig>(BoltConfigPath);
            Assert.IsNotNull(config, $"{BoltConfigPath} introuvable (Tools/Harmont/Build Test Room).");
            var so = new SerializedObject(pool);
            so.FindProperty("config").objectReferenceValue = config;
            so.ApplyModifiedPropertiesWithoutUndo();
#endif
            _pool.SetActive(true);
            return pool;
        }
    }
}

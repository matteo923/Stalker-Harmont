using System.Collections;
using Harmont.Combat;
using Harmont.Core;
using Harmont.Player;
using Harmont.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Coup reçu et mort animés sur le prefab Player : sous des dégâts continus, l'état Hit (couche UpperBody) se
    /// rejoue au plus une fois par seconde ; la mort effondre le corps (Ragdoll, jeu figé, en temps réel), l'écran de mort
    /// attend la fin de l'animation avant son fondu, et « Reprendre » remet le personnage debout au point de contrôle.
    /// </summary>
    public sealed class HitDeathPlayModeTests
    {
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string HudPrefabPath = "Assets/_Project/Prefabs/HUD.prefab";
        const float StandingHipsHeight = 0.85f;
        const float LyingHipsHeight = 0.45f;

        GameObject _floor, _player, _hud, _systems;
        Animator _animator;
        PlayerHealth _health;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
#else
            GameObject prefab = null;
#endif
            Assert.IsNotNull(prefab, $"{PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
            _floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _floor.transform.position = new Vector3(0f, -0.5f, 0f);
            _floor.transform.localScale = new Vector3(40f, 1f, 40f);

            _player = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            yield return null;
            var cameraController = _player.GetComponent<PlayerCameraController>();
            if (cameraController != null) cameraController.enabled = false;
            _animator = _player.GetComponentInChildren<Animator>();
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // indépendant de la caméra de test
            _health = _player.GetComponent<PlayerHealth>();
            yield return new WaitForSeconds(0.2f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var go in new[] { _player, _floor, _hud, _systems })
                if (go != null) Object.Destroy(go);
            yield return null;
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
        }

        [UnityTest]
        public IEnumerator ContinuousDamage_HitAtMostOncePerSecond()
        {
            int layer = _animator.GetLayerIndex(PlayerAnimator.UpperBodyLayer);
            Assert.GreaterOrEqual(layer, 0, "Couche UpperBody absente de l'Animator.");
            var playerAnimator = _player.GetComponent<PlayerAnimator>();

            int entries = 0;
            float firstEntry = -1f, secondEntry = -1f, maxWeight = 0f;
            bool wasHit = false;
            float elapsed = 0f;
            while (elapsed < 1.6f)
            {
                _health.TakeDamage(new DamageInfo(0.2f, DamageType.Physical)); // un coup par image
                yield return null;
                elapsed += Time.deltaTime;
                bool hit = _animator.GetCurrentAnimatorStateInfo(layer).IsName(PlayerAnimator.HitState);
                maxWeight = Mathf.Max(maxWeight, playerAnimator.UpperBodyWeight);
                if (hit && !wasHit)
                {
                    entries++;
                    if (entries == 1) firstEntry = Time.time;
                    else if (entries == 2) secondEntry = Time.time;
                }
                wasHit = hit;
            }
            Debug.Log($"[HitDeathPlayModeTests] entrées dans Hit : {entries}, écart {secondEntry - firstEntry:0.000} s");
            Assert.AreEqual(2, entries, "Sous des dégâts continus pendant 1,6 s : deux coups animés (à 0 et 1 s).");
            Assert.GreaterOrEqual(secondEntry - firstEntry, 0.95f, "Au plus un coup animé par seconde.");
            Assert.Greater(maxWeight, 0.9f, "La couche UpperBody doit être pleine pendant le coup reçu.");
        }

        [UnityTest]
        public IEnumerator Death_ScreenWaitsForAnimation_RetryStandsUp()
        {
#if UNITY_EDITOR
            var hudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath);
#else
            GameObject hudPrefab = null;
#endif
            Assert.IsNotNull(hudPrefab, $"{HudPrefabPath} introuvable (Tools/Harmont/Build HUD).");
            _systems = new GameObject("TestSystems");
            var gameState = _systems.AddComponent<GameStateController>();
            var checkpoints = _systems.AddComponent<CheckpointSystem>();
            _hud = Object.Instantiate(hudPrefab);
            yield return null;
            Assert.IsTrue(checkpoints.HasSave, "Le départ doit être enregistré.");

            var screen = _hud.GetComponentInChildren<DeathScreen>(true);
            var playerAnimator = _player.GetComponent<PlayerAnimator>();
            Transform hips = _animator.GetBoneTransform(HumanBodyBones.Hips);
            Assert.Greater(hips.position.y, StandingHipsHeight, "Debout avant la mort.");

            // Balle venue de face.
            _health.TakeDamage(new DamageInfo(_health.Max, DamageType.Physical, _systems,
                _player.transform.position + new Vector3(0f, 1.3f, 0.15f)));
            var blood = _player.GetComponent<BloodEffects>();
            Assert.Greater(blood.StainCount, 0, "Le joueur touché saigne.");
            float diedAt = Time.realtimeSinceStartup;
            yield return null;
            Assert.AreEqual(GameState.Dead, gameState.Current);
            Assert.AreEqual(0f, Time.timeScale, "Le jeu doit être figé à la mort.");
            Assert.IsTrue(playerAnimator.IsDead);
            Assert.IsTrue(screen.IsWaitingForAnimation, "L'écran de mort attend la fin de l'animation.");

            yield return null;
            yield return null;
            var ragdoll = _player.GetComponent<Ragdoll>();
            Assert.IsTrue(ragdoll.IsActive, "Le corps doit passer au ragdoll.");
            Assert.IsFalse(_player.GetComponent<CharacterController>().enabled, "La capsule du joueur gêne la chute.");
            GameObject held = _player.GetComponent<WeaponModels>().Current;
            Assert.IsTrue(held == null || !held.activeSelf, "Arme encore en main.");

            float timeout = 5f;
            while (!playerAnimator.DeathAnimationEnded && timeout > 0f)
            {
                Assert.IsTrue(screen.IsWaitingForAnimation, "Pas de fondu avant la fin de l'animation.");
                timeout -= Time.unscaledDeltaTime;
                yield return null;
            }
            float animationTime = Time.realtimeSinceStartup - diedAt;
            Debug.Log($"[HitDeathPlayModeTests] animation de mort : {animationTime:0.00} s, hanches à {hips.position.y:0.00} m");
            Assert.IsTrue(playerAnimator.DeathAnimationEnded, "L'animation de mort doit se terminer.");
            Assert.Greater(animationTime, 0.7f, "Chute trop courte.");
            Assert.Less(animationTime, 3f, "Chute plus longue que l’attente de l’écran de mort.");
            Assert.Less(hips.position.y, LyingHipsHeight, "Fin de la chute : le personnage est au sol, malgré le jeu figé.");
            yield return null;
            Assert.AreEqual(SimulationMode.FixedUpdate, Physics.simulationMode, "Physique rendue au jeu après la chute.");
            yield return null;
            Assert.IsFalse(screen.IsWaitingForAnimation, "Le fondu démarre à la fin de l'animation.");

            timeout = 4f;
            while (!screen.IsRetryAvailable && timeout > 0f)
            {
                timeout -= Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.IsTrue(screen.IsRetryAvailable, "Le bouton « Reprendre » doit apparaître après le fondu.");

            screen.GetComponentInChildren<UnityEngine.UI.Button>().onClick.Invoke();
            yield return null;
            yield return null;
            Assert.AreEqual(GameState.Playing, gameState.Current, "Reprendre doit repasser en Playing.");
            Assert.IsFalse(playerAnimator.IsDead);
            Assert.IsFalse(ragdoll.IsActive);
            Assert.AreEqual(0, blood.StainCount + blood.SplatCount, "Reprendre efface le sang.");
            Assert.AreEqual(0f, blood.PoolDiameter);
            Assert.IsEmpty(_player.GetComponentsInChildren<UnityEngine.Rendering.Universal.DecalProjector>());
            Assert.IsEmpty(_player.GetComponentsInChildren<Joint>(), "Articulations restantes.");
            Assert.IsTrue(_animator.enabled);
            Assert.IsTrue(_player.GetComponent<CharacterController>().enabled, "Le joueur doit pouvoir marcher.");
            Assert.IsTrue(held == null || held.activeSelf, "Arme non reprise en main.");
            Assert.IsTrue(_animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"), "Reprendre : retour à l'idle.");
            Assert.AreEqual(AnimatorUpdateMode.Normal, _animator.updateMode, "L'Animator repasse en temps de jeu.");
            Assert.Greater(hips.position.y, StandingHipsHeight, "Reprendre remet le personnage debout.");
            Assert.Less(Vector3.Distance(checkpoints.SavedPosition, _player.transform.position), 0.1f);
        }
    }
}

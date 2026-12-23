using System.Collections.Generic;
using Harmont.AI;
using Harmont.Core;
using Harmont.Player;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Harmont.Combat
{
    /// <summary>
    /// Sang d'un personnage touché par une balle (joueur ou PNJ) : gouttes à l'impact, éclaboussures sur le sol et les murs
    /// derrière lui, tache qui s'étend sur ses vêtements et suit le membre, puis flaque sous son cadavre
    /// (<see cref="Ragdoll"/>). Tout est repris en anneau. Effacé quand le joueur se relève à un point de contrôle.
    /// Réglages : <see cref="BloodConfig"/>.
    /// </summary>
    [RequireComponent(typeof(Ragdoll))]
    public sealed class BloodEffects : MonoBehaviour
    {
        const float SplatDepth = 0.3f;     // m, épaisseur projetée : suit les petites marches
        const float StainDepth = 0.34f;    // m : la capsule de tir déborde du corps, sans traverser jusqu’au dos
        const float PoolDepth = 0.24f;
        const float DropFlight = 4f;       // m/s, délai d'arrivée d'une éclaboussure
        const float FloorSearch = 4f;      // m sous la blessure

        struct Splat
        {
            public DecalProjector decal;
            public float showTime;
        }

        struct Stain
        {
            public DecalProjector decal;
            public float age, size;
        }

        [SerializeField] BloodConfig config;

        Ragdoll _ragdoll;
        NPCHealth _npc;
        PlayerHealth _player;
        Transform _root;
        ParticleSystem _drops;
        readonly List<Splat> _splats = new();
        readonly List<Stain> _stains = new();
        int _nextSplat, _nextStain;
        DecalProjector _pool;
        float _clock, _deathTime, _poolSize;
        float _lastHealth;
        bool _dead, _bled;

        /// <summary>Éclaboussures posées, taches sur le corps.</summary>
        public int SplatCount => _splats.Count;
        public int StainCount => _stains.Count;
        /// <summary>Gouttes en vol.</summary>
        public int DropCount => _drops != null ? _drops.particleCount : 0;
        /// <summary>Diamètre actuel (m) de la flaque ; 0 sans flaque.</summary>
        public float PoolDiameter => _pool != null ? _pool.size.x : 0f;

        void Awake()
        {
            if (config == null)
            {
                Debug.LogError("[BloodEffects] Réglages manquants (Build Player, Build NPC Stalker).", this);
                enabled = false;
                return;
            }
            _ragdoll = GetComponent<Ragdoll>();
            TryGetComponent(out _npc);
            TryGetComponent(out _player);
        }

        void OnEnable()
        {
            if (_npc != null) { _npc.Changed += OnNpcChanged; _lastHealth = _npc.Current; }
            if (_player != null) { _player.Changed += OnPlayerChanged; _lastHealth = _player.Current; }
        }

        void OnDisable()
        {
            if (_npc != null) _npc.Changed -= OnNpcChanged;
            if (_player != null) _player.Changed -= OnPlayerChanged;
        }

        void OnDestroy()
        {
            if (_root != null) Destroy(_root.gameObject);
        }

        void OnNpcChanged(float health) => OnHealthChanged(health, _npc.LastHit);

        void OnPlayerChanged(float health) => OnHealthChanged(health, _player.LastHit);

        void OnHealthChanged(float health, in DamageInfo hit)
        {
            bool hurt = health < _lastHealth, revived = _lastHealth <= 0f && health > 0f;
            _lastHealth = health;
            if (revived) Clear();
            if (!hurt) return;
            if (Ragdoll.TryGetShotDirection(hit, out Vector3 direction)) Bleed(hit.point, direction);
            if (health > 0f || _dead) return;
            _dead = true;
            _deathTime = _clock;
        }

        void Bleed(Vector3 point, Vector3 direction)
        {
            if (_bled && _root == null) Clear(); // scène déchargée avec ses taches
            _bled = true;
            if (_root == null) _root = new GameObject($"Blood_{name}").transform;
            Spray(point, direction);
            AddStain(point, direction);
            for (int i = 0; i < config.splatsPerHit; i++) AddSplat(point, direction);
        }

        void Spray(Vector3 point, Vector3 direction)
        {
            if (config.sprayMaterial == null) return;
            if (_drops == null) _drops = CreateDrops();
            for (int i = 0; i < config.dropsPerHit; i++)
            {
                Vector3 way = Random.value < config.backSpray ? -direction : direction;
                _drops.Emit(new ParticleSystem.EmitParams
                {
                    position = point + Random.insideUnitSphere * 0.03f,
                    applyShapeToPosition = false,
                    velocity = (way + Random.insideUnitSphere * 0.7f + Vector3.up * 0.2f).normalized
                        * Random.Range(config.dropSpeed.x, config.dropSpeed.y),
                    startLifetime = Random.Range(config.dropLifetime.x, config.dropLifetime.y),
                    startSize = Random.Range(config.dropSize.x, config.dropSize.y),
                    startColor = Color.white,
                }, 1);
            }
        }

        /// <summary>Tache collée au membre touché.</summary>
        void AddStain(Vector3 point, Vector3 direction)
        {
            if (config.stainMaterial == null) return;
            var stain = new Stain { size = Random.Range(0.75f, 1.25f) };
            int slot = _nextStain;
            if (_stains.Count < config.stainPoolSize)
            {
                stain.decal = CreateDecal("BloodStain");
                slot = _stains.Count;
                _stains.Add(stain);
            }
            else
            {
                stain.decal = _stains[slot].decal;
                _nextStain = (slot + 1) % _stains.Count;
            }
            stain.decal.material = config.stainMaterial;
            stain.decal.transform.SetParent(_ragdoll.NearestBone(point), true);
            // Du dehors vers le corps, un peu plus loin que la capsule touchée.
            stain.decal.transform.SetPositionAndRotation(point + direction * 0.05f,
                Quaternion.LookRotation(direction) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            Resize(stain.decal, config.stainSize.x * stain.size, StainDepth);
            _stains[slot] = stain;
        }

        /// <summary>Éclaboussure sur le mur derrière la victime, à défaut au sol, plus loin que le corps.</summary>
        void AddSplat(Vector3 point, Vector3 direction)
        {
            if (config.splatMaterials.Length == 0) return;
            Vector3 way = Vector3.Slerp(direction, Random.onUnitSphere, Random.value * config.splatSpread / 90f).normalized;
            PhysicsScene physics = gameObject.scene.GetPhysicsScene();
            if (!physics.Raycast(point, way, out RaycastHit hit, config.splatRange, config.surfaces, QueryTriggerInteraction.Ignore)
                && !physics.Raycast(point + way * (config.splatRange * Random.Range(0.05f, 0.8f)), Vector3.down, out hit,
                    FloorSearch, config.surfaces, QueryTriggerInteraction.Ignore)) return;
            if (hit.rigidbody != null) return; // la tache ne suivrait pas l'objet

            var splat = new Splat { showTime = _clock + Vector3.Distance(point, hit.point) / DropFlight };
            int slot = _nextSplat;
            if (_splats.Count < config.splatPoolSize)
            {
                splat.decal = CreateDecal("BloodSplat");
                slot = _splats.Count;
                _splats.Add(splat);
            }
            else
            {
                splat.decal = _splats[slot].decal;
                _nextSplat = (slot + 1) % _splats.Count;
            }
            splat.decal.material = config.splatMaterials[Random.Range(0, config.splatMaterials.Length)];
            Lay(splat.decal.transform, hit);
            float size = Mathf.Lerp(config.splatSize.x, config.splatSize.y, Random.value * Random.value);
            Resize(splat.decal, size, SplatDepth);
            splat.decal.gameObject.SetActive(false);
            _splats[slot] = splat;
        }

        /// <summary>Projecteur centré sur la surface, tourné au hasard autour de sa normale.</summary>
        static void Lay(Transform decal, in RaycastHit hit)
        {
            Vector3 up = Mathf.Abs(hit.normal.y) > 0.9f ? Vector3.forward : Vector3.up;
            decal.SetPositionAndRotation(hit.point,
                Quaternion.LookRotation(-hit.normal, up) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
        }

        void Update()
        {
            if (!_bled) return;
            if (_root == null) // scène déchargée avec ses taches (joueur conservé)
            {
                Clear();
                return;
            }
            // Mort du joueur : le jeu est figé, son sang coule quand même.
            float step = _dead && _player != null ? Time.unscaledDeltaTime : Time.deltaTime;
            _clock += step;
            if (_drops != null)
            {
                ParticleSystem.MainModule main = _drops.main;
                main.useUnscaledTime = _dead && _player != null;
            }
            foreach (Splat splat in _splats)
                if (_clock >= splat.showTime && !splat.decal.gameObject.activeSelf) splat.decal.gameObject.SetActive(true);
            for (int i = 0; i < _stains.Count; i++)
            {
                Stain stain = _stains[i];
                if (stain.age >= config.stainDuration) continue;
                stain.age += step;
                Resize(stain.decal, Spread(config.stainSize, stain.age / config.stainDuration) * stain.size, StainDepth);
                _stains[i] = stain;
            }
            if (_dead) UpdatePool();
        }

        /// <summary>Flaque sous le buste : le suit tant qu'il tombe, puis s'étend.</summary>
        void UpdatePool()
        {
            float age = _clock - _deathTime - config.poolDelay;
            if (config.poolMaterial == null || !_ragdoll.IsActive || age < 0f || age > config.poolDuration + 1f) return;
            if (_pool == null || !_ragdoll.IsSettled)
            {
                Vector3 chest = _ragdoll.Parts[Ragdoll.ChestPart].bone.position + Vector3.up * 0.2f;
                if (!gameObject.scene.GetPhysicsScene().Raycast(chest, Vector3.down, out RaycastHit hit, FloorSearch,
                        config.surfaces, QueryTriggerInteraction.Ignore)) return;
                if (_pool == null)
                {
                    _pool = CreateDecal("BloodPool");
                    _pool.material = config.poolMaterial;
                    _poolSize = Random.Range(config.poolSize.x, config.poolSize.y);
                    Lay(_pool.transform, hit);
                }
                _pool.transform.position = hit.point;
            }
            Resize(_pool, Spread(new Vector2(0.15f, _poolSize), age / config.poolDuration), PoolDepth);
        }

        /// <summary>Étalement rapide puis de plus en plus lent.</summary>
        static float Spread(Vector2 size, float progress)
        {
            float left = 1f - Mathf.Clamp01(progress);
            return Mathf.Lerp(size.x, size.y, 1f - left * left);
        }

        static void Resize(DecalProjector decal, float size, float depth) => decal.size = new Vector3(size, size, depth);

        DecalProjector CreateDecal(string objectName)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(_root, false);
            var decal = go.AddComponent<DecalProjector>();
            decal.pivot = Vector3.zero;
            decal.drawDistance = config.drawDistance;
            decal.fadeScale = 0.8f;
            return decal;
        }

        ParticleSystem CreateDrops()
        {
            var go = new GameObject("BloodDrops");
            go.transform.SetParent(_root, false);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.Max(1, config.dropsPerHit * 8);
            main.gravityModifier = 1f;
            main.startSpeed = 0f;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = config.sprayMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.018f;
            renderer.lengthScale = 1f;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            system.Play();
            return system;
        }

        /// <summary>Le joueur se relève : plus une goutte.</summary>
        void Clear()
        {
            foreach (Stain stain in _stains) Destroy(stain.decal.gameObject); // hors de _root : portées par les os
            if (_root != null) Destroy(_root.gameObject);
            _root = null;
            _drops = null;
            _pool = null;
            _stains.Clear();
            _splats.Clear();
            _nextSplat = _nextStain = 0;
            _dead = _bled = false;
        }
    }
}

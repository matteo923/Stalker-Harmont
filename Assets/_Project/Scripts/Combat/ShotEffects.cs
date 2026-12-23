using Harmont.Audio;
using Harmont.Core;
using UnityEngine;

namespace Harmont.Combat
{
    /// <summary>
    /// Effets du tir d'un <see cref="WeaponController"/>, tous réutilisés (aucune instanciation par coup) :
    /// flash de bouche (une particule additive et une lumière ponctuelle brèves à la bouche), étincelles (particules
    /// d'un système unique émises dans l'hémisphère de la normale à chaque impact) et marques d'impact (quads en
    /// anneau de <see cref="ShotEffectsConfig.decalPoolSize"/>, la plus ancienne reprise). Pas de marque sur un corps
    /// mobile (Rigidbody) ni sur un IDamageable : elle n'y resterait pas collée. Son 3D au point touché (sources en anneau aussi). Réglages : <see cref="ShotEffectsConfig"/>.
    /// </summary>
    public sealed class ShotEffects : MonoBehaviour
    {
        [SerializeField] WeaponController weapon;
        [SerializeField] ShotEffectsConfig config;

        GameObject _root;
        Mesh _quad;
        ParticleSystem _flash;
        Light _flashLight;
        float _flashEndTime;
        ParticleSystem _sparks;
        Transform[] _decals;
        int _nextDecal;
        int _activeDecals;
        AudioSource[] _impactSources;
        int _nextImpactSource;

        /// <summary>Marques d'impact posées (au plus la taille du pool).</summary>
        public int ActiveDecalCount => _activeDecals;
        /// <summary>Vrai tant que le flash de bouche est visible.</summary>
        public bool IsFlashing => _flashLight != null && _flashLight.enabled;
        /// <summary>Vrai tant qu'un son d'impact joue.</summary>
        public bool IsImpactPlaying => _root != null && System.Array.Exists(_impactSources, s => s.isPlaying);
        /// <summary>Particules d'étincelles vivantes.</summary>
        public int SparkCount => _sparks != null ? _sparks.particleCount : 0;

        void Awake()
        {
            if (weapon == null) weapon = GetComponent<WeaponController>();
            if (config == null)
            {
                Debug.LogError($"[Harmont] ShotEffects sur {name} : aucun ShotEffectsConfig assigné.", this);
                enabled = false;
                return;
            }
            Build();
        }

        void OnEnable()
        {
            if (weapon == null) return;
            weapon.Fired += OnFired;
            weapon.Impact += PlayImpact;
        }

        void OnDisable()
        {
            if (weapon != null)
            {
                weapon.Fired -= OnFired;
                weapon.Impact -= PlayImpact;
            }
            if (_flashLight != null) _flashLight.enabled = false;
        }

        void OnDestroy()
        {
            if (_root != null) Destroy(_root);
            if (_quad != null) Destroy(_quad);
        }

        void LateUpdate()
        {
            if (_flashLight != null && _flashLight.enabled && Time.time >= _flashEndTime) _flashLight.enabled = false;
        }

        void OnFired() => PlayFlash(weapon.Muzzle, weapon.IsAutomatic);

        /// <summary>Flash et lumière d'un coup à cette bouche, lumière atténuée (automaticLightFactor) si <paramref name="dimmed"/> ; appelé aussi par un tireur sans WeaponController (PNJ).</summary>
        public void PlayFlash(Transform muzzle, bool dimmed)
        {
            if (!EnsureBuilt()) return;
            _flash.transform.SetPositionAndRotation(muzzle.position, muzzle.rotation);
            _flash.Emit(new ParticleSystem.EmitParams
            {
                position = muzzle.position,
                applyShapeToPosition = false,
                startSize = config.flashSize,
                startLifetime = config.flashDuration,
                startColor = config.flashColor,
                rotation = Random.Range(0f, 360f),
            }, 1);

            _flashLight.transform.position = muzzle.position;
            _flashLight.intensity = config.flashLightIntensity * (dimmed ? config.automaticLightFactor : 1f);
            _flashLight.enabled = true;
            _flashEndTime = Time.time + config.flashDuration;
        }

        /// <summary>Étincelles (sauf sur un corps qui saigne), son, et marque si la surface est fixe, au point touché.</summary>
        public void PlayImpact(RaycastHit hit)
        {
            if (!EnsureBuilt()) return;
            if (hit.collider.GetComponentInParent<BloodEffects>() == null) EmitSparks(hit.point, hit.normal); // sinon, du sang
            PlayImpactSound(hit.point);
            if (hit.rigidbody == null && hit.collider.GetComponentInParent<IDamageable>() == null)
                PlaceDecal(hit.point, hit.normal);
        }

        void EmitSparks(Vector3 point, Vector3 normal)
        {
            var emit = new ParticleSystem.EmitParams
            {
                applyShapeToPosition = false,
                startSize = config.sparkSize,
                startColor = config.sparkColor,
            };
            for (int i = 0; i < config.sparksPerImpact; i++)
            {
                Vector3 direction = Random.onUnitSphere;
                if (Vector3.Dot(direction, normal) < 0f) direction = -direction;
                direction = (direction + normal).normalized;
                emit.position = point + normal * 0.01f;
                emit.velocity = direction * Random.Range(config.sparkSpeed.x, config.sparkSpeed.y);
                emit.startLifetime = Random.Range(config.sparkLifetime.x, config.sparkLifetime.y);
                _sparks.Emit(emit, 1);
            }
        }

        void PlayImpactSound(Vector3 point)
        {
            AudioSource source = _impactSources[_nextImpactSource];
            _nextImpactSource = (_nextImpactSource + 1) % _impactSources.Length;
            source.transform.position = point;
            source.clip = config.impactClip != null ? config.impactClip : PlaceholderAudio.Get(PlaceholderSound.BulletImpact);
            source.pitch = 1f + Random.Range(-config.impactPitchJitter, config.impactPitchJitter);
            source.Play();
        }

        void PlaceDecal(Vector3 point, Vector3 normal)
        {
            Transform decal = _decals[_nextDecal];
            _nextDecal = (_nextDecal + 1) % _decals.Length;
            if (!decal.gameObject.activeSelf)
            {
                decal.gameObject.SetActive(true);
                _activeDecals++;
            }
            // Le quad regarde vers -Z : on l'oriente face à la normale, tourné au hasard autour d'elle.
            decal.SetPositionAndRotation(point + normal * config.decalOffset,
                Quaternion.LookRotation(-normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            decal.localScale = Vector3.one * config.decalSize;
        }

        /// <summary>Recrée les effets si leur scène a été déchargée avec eux (joueur conservé) ; faux sans réglages.</summary>
        bool EnsureBuilt()
        {
            if (_quad == null) return false; // jamais construits
            if (_root == null) Build();
            return true;
        }

        /// <summary>Crée le flash, la lumière, le système d'étincelles et le pool de marques, hors de la hiérarchie du joueur.</summary>
        void Build()
        {
            _root = new GameObject($"ShotEffects_{name}");

            _flash = CreateParticles("MuzzleFlash", config.flashMaterial, 4, 0f, ParticleSystemRenderMode.Billboard);

            var lightGo = new GameObject("MuzzleLight");
            lightGo.transform.SetParent(_root.transform, false);
            _flashLight = lightGo.AddComponent<Light>();
            _flashLight.type = LightType.Point;
            _flashLight.color = config.flashColor.maxColorComponent > 0f
                ? (config.flashColor / config.flashColor.maxColorComponent)
                : Color.white;
            _flashLight.range = config.flashLightRange;
            _flashLight.shadows = LightShadows.None;
            _flashLight.enabled = false;

            _sparks = CreateParticles("ImpactSparks", config.sparkMaterial, config.maxSparks, config.sparkGravity,
                ParticleSystemRenderMode.Stretch);

            _impactSources = new AudioSource[Mathf.Max(1, config.impactSourcePoolSize)];
            for (int i = 0; i < _impactSources.Length; i++)
            {
                var go = new GameObject($"ImpactSound_{i}");
                go.transform.SetParent(_root.transform, false);
                AudioSource source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 1f;
                source.volume = config.impactVolume;
                source.minDistance = config.impactMinDistance;
                source.maxDistance = config.impactMaxDistance;
                source.dopplerLevel = 0f;
                _impactSources[i] = source;
            }

            var decalRoot = new GameObject("ImpactDecals").transform;
            decalRoot.SetParent(_root.transform, false);
            if (_quad == null) _quad = BuildQuad();
            _nextDecal = _activeDecals = _nextImpactSource = 0;
            _decals = new Transform[Mathf.Max(1, config.decalPoolSize)];
            for (int i = 0; i < _decals.Length; i++)
            {
                var go = new GameObject($"Decal_{i:00}", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(decalRoot, false);
                go.GetComponent<MeshFilter>().sharedMesh = _quad;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = config.decalMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.SetActive(false);
                _decals[i] = go.transform;
            }
        }

        ParticleSystem CreateParticles(string objectName, Material material, int maxParticles, float gravity,
            ParticleSystemRenderMode renderMode)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(_root.transform, false);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = system.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
            main.gravityModifier = gravity;
            main.startSpeed = 0f;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = renderMode;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (renderMode == ParticleSystemRenderMode.Stretch)
            {
                renderer.velocityScale = 0.04f;
                renderer.lengthScale = 1f;
            }

            system.Play();
            return system;
        }

        /// <summary>Quad unitaire centré, face vers -Z (UV 0..1).</summary>
        static Mesh BuildQuad()
        {
            var mesh = new Mesh { name = "ImpactDecalQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f),
            };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            mesh.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}

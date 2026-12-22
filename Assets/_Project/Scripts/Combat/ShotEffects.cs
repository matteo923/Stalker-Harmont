using Harmont.Core;
using UnityEngine;

namespace Harmont.Combat
{
    /// <summary>
    /// Effets visuels du tir d'un <see cref="WeaponController"/>, tous réutilisés (aucune instanciation par coup) :
    /// flash de bouche (une particule additive et une lumière ponctuelle brèves à la bouche), étincelles (particules
    /// d'un système unique émises dans l'hémisphère de la normale à chaque impact) et marques d'impact (quads en
    /// anneau de <see cref="ShotEffectsConfig.decalPoolSize"/>, la plus ancienne reprise). Pas de marque sur un corps
    /// mobile (Rigidbody) ni sur un IDamageable : elle n'y resterait pas collée. Réglages : <see cref="ShotEffectsConfig"/>.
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

        /// <summary>Marques d'impact posées (au plus la taille du pool).</summary>
        public int ActiveDecalCount => _activeDecals;
        /// <summary>Vrai tant que le flash de bouche est visible.</summary>
        public bool IsFlashing => _flashLight != null && _flashLight.enabled;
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
            weapon.Impact += OnImpact;
        }

        void OnDisable()
        {
            if (weapon != null)
            {
                weapon.Fired -= OnFired;
                weapon.Impact -= OnImpact;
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

        void OnFired()
        {
            Transform muzzle = weapon.Muzzle;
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
            _flashLight.intensity = config.flashLightIntensity * (weapon.IsAutomatic ? config.automaticLightFactor : 1f);
            _flashLight.enabled = true;
            _flashEndTime = Time.time + config.flashDuration;
        }

        void OnImpact(RaycastHit hit)
        {
            EmitSparks(hit.point, hit.normal);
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

            var decalRoot = new GameObject("ImpactDecals").transform;
            decalRoot.SetParent(_root.transform, false);
            _quad = BuildQuad();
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

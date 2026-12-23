using System;
using Harmont.Audio;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Harmont.Combat
{
    /// <summary>
    /// Douilles éjectées à chaque coup, par la fenêtre de l'arme (<see cref="WeaponData.CasingPort"/>) : elles volent,
    /// rebondissent et restent couchées au sol, la plus ancienne étant reprise au-delà du pool. Ni Rigidbody ni collider :
    /// elles suivent le décor par raycast, sans arrêter les balles ni gêner personne. Elles tintent en touchant le sol. Joueur : à chaque coup du
    /// <see cref="WeaponController"/> ; PNJ : <see cref="Eject"/>. Réglages : <see cref="ShotEffectsConfig"/>.
    /// </summary>
    public sealed class CasingEjector : MonoBehaviour
    {
        const int Sides = 10;
        const int SoundSources = 6;

        struct Casing
        {
            public Transform transform;
            public Vector3 velocity, spinAxis;
            public float spinSpeed, radius;
            public int bounces;
            public bool flying, landed;
        }

        [SerializeField, Tooltip("Arme du joueur (vide : PNJ).")] WeaponController weapon;
        [SerializeField, Tooltip("Modèles des armes du joueur (vide : PNJ).")] WeaponModels models;
        [SerializeField] ShotEffectsConfig config;

        GameObject _root;
        Mesh _mesh;
        Casing[] _casings;
        AudioSource[] _sources;
        int _next, _nextSource;

        /// <summary>Levé quand une douille touche le sol pour la première fois.</summary>
        public event Action<Vector3> Landed;

        /// <summary>Douilles visibles, en vol ou au sol (au plus la taille du pool).</summary>
        public int ActiveCount { get; private set; }
        /// <summary>Douilles encore en vol.</summary>
        public int FlyingCount { get; private set; }
        /// <summary>Dernière douille éjectée (null : aucune).</summary>
        public Transform Last { get; private set; }

        void Awake()
        {
            if (config == null || config.casingMaterial == null)
            {
                Debug.LogError($"[Harmont] CasingEjector sur {name} : réglages ou matériau de douille manquants (Build Shot Effects).", this);
                enabled = false;
                return;
            }
            Build();
        }

        /// <summary>Crée le pool dans la scène active ; refait si elle a été déchargée avec lui (joueur conservé).</summary>
        void Build()
        {
            _root = new GameObject($"Casings_{name}");
            if (_mesh == null) _mesh = BuildMesh();
            ActiveCount = FlyingCount = _next = _nextSource = 0;
            _casings = new Casing[Mathf.Max(1, config.casingPoolSize)];
            for (int i = 0; i < _casings.Length; i++)
            {
                var go = new GameObject($"Casing_{i:00}", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(_root.transform, false);
                go.GetComponent<MeshFilter>().sharedMesh = _mesh;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = config.casingMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.SetActive(false);
                _casings[i].transform = go.transform;
            }
            _sources = new AudioSource[SoundSources];
            for (int i = 0; i < _sources.Length; i++)
            {
                var go = new GameObject($"CasingSound_{i}");
                go.transform.SetParent(_root.transform, false);
                AudioSource source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 1f;
                source.volume = config.casingVolume;
                source.minDistance = 2f;
                source.maxDistance = config.casingMaxDistance;
                source.dopplerLevel = 0f;
                _sources[i] = source;
            }
        }

        void OnEnable()
        {
            if (weapon != null) weapon.Fired += OnFired;
        }

        void OnDisable()
        {
            if (weapon != null) weapon.Fired -= OnFired;
        }

        void OnDestroy()
        {
            if (_root != null) Destroy(_root);
            if (_mesh != null) Destroy(_mesh);
        }

        void OnFired()
        {
            if (models != null && models.Current != null) Eject(weapon.Weapon, models.Current.transform);
        }

        /// <summary>Éjecte une douille de cette arme par la fenêtre de son modèle (avant = canon).</summary>
        public void Eject(WeaponData data, Transform model)
        {
            if (_casings == null || data == null || data.CasingSize.x <= 0f) return;
            if (_root == null) Build();
            ref Casing casing = ref _casings[_next];
            _next = (_next + 1) % _casings.Length;
            Transform t = casing.transform;
            if (!t.gameObject.activeSelf)
            {
                t.gameObject.SetActive(true);
                ActiveCount++;
            }
            if (!casing.flying) FlyingCount++;

            float scale = config.casingScale;
            casing.radius = data.CasingSize.x * scale;
            t.localScale = new Vector3(casing.radius, casing.radius, data.CasingSize.y * scale);
            t.SetPositionAndRotation(model.TransformPoint(data.CasingPort), model.rotation);
            Vector3 velocity = config.casingVelocity + Vector3.Scale(Random.insideUnitSphere, config.casingVelocityJitter);
            casing.velocity = model.TransformDirection(velocity);
            casing.spinAxis = Random.onUnitSphere;
            casing.spinSpeed = Random.Range(0.5f, 1f) * config.casingSpin;
            casing.bounces = 0;
            casing.flying = true;
            casing.landed = false;
            Last = t;
        }

        void Update()
        {
            if (_root == null || FlyingCount == 0 || Time.deltaTime <= 0f) return;
            PhysicsScene physics = gameObject.scene.GetPhysicsScene();
            for (int i = 0; i < _casings.Length; i++)
                if (_casings[i].flying) Fly(ref _casings[i], physics, Time.deltaTime);
        }

        void Fly(ref Casing casing, PhysicsScene physics, float step)
        {
            casing.velocity += Physics.gravity * step;
            Transform t = casing.transform;
            Vector3 move = casing.velocity * step;
            float distance = move.magnitude;
            if (distance <= 0f) return;
            if (!physics.Raycast(t.position, move / distance, out RaycastHit hit, distance + casing.radius,
                    config.casingSurfaces, QueryTriggerInteraction.Ignore))
            {
                t.position += move;
                t.rotation = Quaternion.AngleAxis(casing.spinSpeed * step, casing.spinAxis) * t.rotation;
                if (t.position.y < transform.position.y - config.casingMaxFall) Hide(ref casing);
                return;
            }

            t.position = hit.point + hit.normal * casing.radius;
            casing.bounces++;
            Vector3 normalSpeed = Vector3.Project(casing.velocity, hit.normal);
            Vector3 slide = casing.velocity - normalSpeed;
            casing.velocity = slide * 0.6f - normalSpeed * config.casingBounce;
            casing.spinSpeed *= 0.6f;
            bool ground = hit.normal.y > 0.7f;
            if (ground && !casing.landed)
            {
                casing.landed = true;
                PlayLanding(hit.point);
            }
            if (ground && (casing.bounces >= 5 || (normalSpeed * config.casingBounce).magnitude < 0.35f)) Rest(ref casing, hit);
        }

        void PlayLanding(Vector3 point)
        {
            AudioSource source = _sources[_nextSource];
            _nextSource = (_nextSource + 1) % _sources.Length;
            source.transform.position = point;
            source.clip = config.casingClip != null ? config.casingClip : PlaceholderAudio.Get(PlaceholderSound.CasingDrop);
            source.pitch = 1f + Random.Range(-config.casingPitchJitter, config.casingPitchJitter);
            source.Play();
            Landed?.Invoke(point);
        }

        /// <summary>Couche la douille sur la surface.</summary>
        void Rest(ref Casing casing, in RaycastHit hit)
        {
            Vector3 along = Vector3.ProjectOnPlane(casing.transform.forward, hit.normal);
            if (along.sqrMagnitude < 1e-4f) along = Vector3.ProjectOnPlane(casing.transform.up, hit.normal);
            casing.transform.rotation = Quaternion.LookRotation(along, hit.normal);
            casing.flying = false;
            FlyingCount--;
        }

        void Hide(ref Casing casing)
        {
            casing.transform.gameObject.SetActive(false);
            casing.flying = false;
            FlyingCount--;
            ActiveCount--;
        }

        /// <summary>Douille de rayon 1 et de longueur 1 le long de Z, centrée : culot à gorge, corps, collet ouvert.</summary>
        static Mesh BuildMesh()
        {
            // Profil (z, rayon) du culot au collet, puis retour à l'intérieur.
            Vector2[] profile =
            {
                new(-0.5f, 0f), new(-0.5f, 1f), new(-0.46f, 1f), new(-0.45f, 0.82f), new(-0.41f, 0.82f), new(-0.39f, 1f),
                new(0.22f, 0.92f), new(0.3f, 0.66f), new(0.5f, 0.66f), new(0.5f, 0.54f), new(0.1f, 0.54f), new(0.1f, 0f),
            };
            int segments = profile.Length - 1;
            var vertices = new Vector3[segments * Sides * 4];
            var triangles = new int[segments * Sides * 6];
            int v = 0, n = 0;
            for (int s = 0; s < segments; s++)
                for (int k = 0; k < Sides; k++)
                {
                    vertices[v] = Point(profile[s], k);
                    vertices[v + 1] = Point(profile[s + 1], k);
                    vertices[v + 2] = Point(profile[s + 1], k + 1);
                    vertices[v + 3] = Point(profile[s], k + 1);
                    foreach (int corner in new[] { 0, 2, 1, 0, 3, 2 }) triangles[n++] = v + corner;
                    v += 4;
                }
            var mesh = new Mesh { name = "Casing", vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Vector3 Point(Vector2 profile, int side)
        {
            float angle = side * Mathf.PI * 2f / Sides;
            return new Vector3(Mathf.Cos(angle) * profile.y, Mathf.Sin(angle) * profile.y, profile.x);
        }
    }
}

using System.Collections.Generic;
using Harmont.Audio;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using UnityEngine;

namespace Harmont.Anomalies
{
    /// <summary>
    /// Anomalie Gravité (diamètre 3 m) : un boulon qui entre est capturé et plaqué vers le centre au sol
    /// (accélération <see cref="pullAcceleration"/>, 80 m/s², freinage horizontal), avec un son sourd au moment
    /// où il touche le sol. Capturé, il n'est plus ramassable (composant <see cref="BoltProjectile"/> désactivé,
    /// donc ni E ni ramassage au contact) jusqu'à ce que le pool le rende ou le relance.
    /// Piège : un corps (IDamageable) qui entre est ralenti de <see cref="slowPercent"/> (60 %) tant qu'il reste dedans,
    /// a <see cref="graceDuration"/> (0,6 s) de grâce, puis subit <see cref="damagePerSecond"/> (35 PV/s) de dégâts Gravity.
    /// Indice discret : disque de gravier aplati généré sous l'anomalie. Le pivot de l'objet est le centre au sol.
    /// </summary>
    public sealed class GravityAnomaly : AnomalyBase
    {
        [Header("Gravité")]
        [Tooltip("Diamètre de la zone d'attraction et du disque de gravier, en m.")]
        [SerializeField, Min(1f)] float diameter = 3f;
        [Tooltip("Accélération vers le centre au sol, en m/s².")]
        [SerializeField, Min(0f)] float pullAcceleration = 80f;
        [Tooltip("Freinage de la vitesse horizontale du boulon capturé, en 1/s.")]
        [SerializeField, Min(0f)] float horizontalBrake = 6f;
        [Tooltip("Distance au centre sous laquelle le boulon est seulement plaqué vers le bas, en m.")]
        [SerializeField, Min(0.01f)] float centerTolerance = 0.05f;

        [Header("Piège du joueur")]
        [Tooltip("Temps passé dans la zone avant les premiers dégâts, en s.")]
        [SerializeField, Min(0f)] float graceDuration = 0.6f;
        [Tooltip("Ralentissement appliqué au déplacement tant que le corps est dans la zone, en %.")]
        [SerializeField, Range(0f, 100f)] float slowPercent = 60f;
        [Tooltip("Dégâts (type Gravity) par seconde après la grâce.")]
        [SerializeField, Min(0f)] float damagePerSecond = 35f;
        [Tooltip("Identifiant du modificateur de vitesse posé sur le PlayerMotor.")]
        [SerializeField] string slowModifierId = "GravityAnomaly";

        [Header("Son sourd")]
        [SerializeField, Range(0f, 1f)] float thudVolume = 0.9f;
        [SerializeField, Range(0.1f, 2f)] float thudPitch = 0.6f;
        [Tooltip("Durée jouée du son (un seul battement), en s.")]
        [SerializeField, Min(0.05f)] float thudDuration = 0.4f;
        [Tooltip("Vitesse verticale de chute (m/s) au-delà de laquelle l'arrêt au sol déclenche le son.")]
        [SerializeField, Min(0f)] float thudFallSpeed = 2f;
        [SerializeField, Min(0.1f)] float thudMaxDistance = 20f;

        [Header("Indice : gravier aplati")]
        [Tooltip("Matériau du gravier ; vide = matériau par défaut des primitives.")]
        [SerializeField] Material hintMaterial;
        [SerializeField] Color hintColor = new(0.32f, 0.31f, 0.29f);
        [SerializeField, Min(0)] int pebbleCount = 160;
        [Tooltip("Part des cailloux repoussés sur le bord du disque.")]
        [SerializeField, Range(0f, 1f)] float rimShare = 0.35f;
        [SerializeField] Vector2 pebbleRadius = new(0.025f, 0.06f);
        [Tooltip("Hauteur des cailloux aplatis, en m.")]
        [SerializeField, Min(0.001f)] float pebbleHeight = 0.006f;
        [SerializeField] int hintSeed = 7;

        sealed class Captured
        {
            public BoltProjectile Bolt;
            public float LaunchTime;
            public float LastVerticalSpeed;
            public bool Thudded;
        }

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");

        sealed class Trapped
        {
            public float Elapsed;
            public PlayerMotor Motor;
        }

        readonly List<Captured> _captured = new();
        readonly Dictionary<IDamageable, Trapped> _trapped = new();
        AudioSource _thud;
        GameObject _hint;
        Mesh _hintMesh;
        Material _ownedMaterial;

        public float Diameter => diameter;
        public float PullAcceleration => pullAcceleration;

        /// <summary>Nombre de boulons actuellement capturés.</summary>
        public int CapturedCount => _captured.Count;

        /// <summary>Vrai si ce boulon est tenu par l'anomalie.</summary>
        public bool IsCaptured(BoltProjectile bolt) => IndexOf(bolt) >= 0;

        public float GraceDuration => graceDuration;
        public float SlowPercent => slowPercent;
        public float DamagePerSecond => damagePerSecond;

        /// <summary>Temps passé dans la zone par ce corps, ou -1 s'il n'y est pas.</summary>
        public float TimeInside(IDamageable body) => body != null && _trapped.TryGetValue(body, out var t) ? t.Elapsed : -1f;

        protected override void Awake()
        {
            base.Awake();
            _thud = gameObject.AddComponent<AudioSource>();
            _thud.playOnAwake = false;
            _thud.loop = false;
            _thud.spatialBlend = 1f;
            _thud.rolloffMode = AudioRolloffMode.Logarithmic;
            _thud.minDistance = 1f;
            _thud.maxDistance = thudMaxDistance;
            BuildHint();
        }

        protected override void OnDisable()
        {
            for (int i = _captured.Count - 1; i >= 0; i--) Free(i);
            base.OnDisable(); // OnBodyExit pour chaque corps : ralentissements retirés
            _trapped.Clear();
        }

        protected override void OnBodyEnter(IDamageable body)
        {
            var motor = body is Component c ? c.GetComponentInParent<PlayerMotor>() : null;
            if (motor != null) motor.AddSpeedModifier(slowModifierId, 1f - slowPercent / 100f);
            _trapped[body] = new Trapped { Motor = motor };
            Trigger();
        }

        protected override void OnBodyStay(IDamageable body)
        {
            if (!_trapped.TryGetValue(body, out var t)) return;
            float before = t.Elapsed;
            t.Elapsed += Time.fixedDeltaTime;
            // Seule la part du pas qui dépasse la grâce est comptée.
            float hurt = t.Elapsed - Mathf.Max(before, graceDuration);
            if (hurt <= 0f || damagePerSecond <= 0f) return;
            Vector3 point = body is Component c ? c.transform.position : transform.position;
            body.TakeDamage(new DamageInfo(damagePerSecond * hurt, DamageType.Gravity, gameObject, point));
        }

        protected override void OnBodyExit(IDamageable body)
        {
            if (!_trapped.Remove(body, out var t)) return;
            if (t.Motor != null) t.Motor.RemoveSpeedModifier(slowModifierId);
        }

        void OnDestroy()
        {
            if (_hintMesh != null) Destroy(_hintMesh);
            if (_ownedMaterial != null) Destroy(_ownedMaterial);
        }

        protected override void OnBoltEnter(BoltProjectile bolt)
        {
            if (bolt == null || IndexOf(bolt) >= 0) return;
            bolt.enabled = false; // IsAtRest faux : plus de ramassage (E ou contact)
            _captured.Add(new Captured
            {
                Bolt = bolt,
                LaunchTime = bolt.LaunchTime,
                LastVerticalSpeed = bolt.Body.linearVelocity.y,
            });
            Trigger();
        }

        protected override void FixedUpdate()
        {
            base.FixedUpdate();
            Vector3 center = transform.position;
            Vector3 up = transform.up;
            for (int i = _captured.Count - 1; i >= 0; i--)
            {
                var c = _captured[i];
                // Rendu au pool ou relancé ailleurs : libéré.
                if (c.Bolt == null || !c.Bolt.gameObject.activeInHierarchy || c.Bolt.LaunchTime != c.LaunchTime)
                {
                    Free(i);
                    continue;
                }

                Rigidbody rb = c.Bolt.Body;
                Vector3 velocity = rb.linearVelocity;
                Vector3 toCenter = center - rb.position;
                Vector3 pull = toCenter.sqrMagnitude > centerTolerance * centerTolerance
                    ? toCenter.normalized * pullAcceleration
                    : -up * pullAcceleration;
                Vector3 horizontal = Vector3.ProjectOnPlane(velocity, up);
                rb.AddForce(pull - horizontal * horizontalBrake, ForceMode.Acceleration);
                rb.WakeUp();

                float vertical = Vector3.Dot(velocity, up);
                if (!c.Thudded && c.LastVerticalSpeed < -thudFallSpeed && vertical > -thudFallSpeed * 0.25f)
                {
                    c.Thudded = true;
                    PlayThud();
                }
                c.LastVerticalSpeed = vertical;
            }
        }

        void Free(int index)
        {
            var bolt = _captured[index].Bolt;
            _captured.RemoveAt(index);
            if (bolt != null) bolt.enabled = true;
        }

        int IndexOf(BoltProjectile bolt)
        {
            for (int i = 0; i < _captured.Count; i++)
                if (_captured[i].Bolt == bolt) return i;
            return -1;
        }

        void PlayThud()
        {
            if (_thud == null) return;
            _thud.clip = PlaceholderAudio.Get(PlaceholderSound.Heartbeat);
            _thud.volume = thudVolume;
            _thud.pitch = thudPitch;
            _thud.Stop();
            _thud.Play();
            // Un seul battement : coupé avant le second.
            _thud.SetScheduledEndTime(AudioSettings.dspTime + thudDuration);
        }

        // Indice : cailloux plats en disque, plus serrés sur le bord, sans collider ni ombre.
        void BuildHint()
        {
            if (pebbleCount <= 0) return;
            _hint = new GameObject("GravityHint");
            _hint.transform.SetParent(transform, false);
            _hint.layer = gameObject.layer;

            _hintMesh = BuildPebbleMesh();
            _hint.AddComponent<MeshFilter>().sharedMesh = _hintMesh;
            var renderer = _hint.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.sharedMaterial = hintMaterial != null ? hintMaterial : DefaultMaterial();
            var block = new MaterialPropertyBlock();
            block.SetColor(BaseColorId, hintColor);
            block.SetColor(ColorId, hintColor);
            renderer.SetPropertyBlock(block);
        }

        Material DefaultMaterial()
        {
            var probe = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _ownedMaterial = new Material(probe.GetComponent<MeshRenderer>().sharedMaterial) { name = "GravityHint" };
            Destroy(probe);
            return _ownedMaterial;
        }

        Mesh BuildPebbleMesh()
        {
            const int Sides = 6;
            var rng = new System.Random(hintSeed);
            float radius = diameter * 0.5f;
            var vertices = new List<Vector3>(pebbleCount * (Sides + 1));
            var triangles = new List<int>(pebbleCount * Sides * 3);

            for (int p = 0; p < pebbleCount; p++)
            {
                bool rim = rng.NextDouble() < rimShare;
                float t = rim ? Mathf.Lerp(0.85f, 1f, (float)rng.NextDouble()) : Mathf.Sqrt((float)rng.NextDouble()) * 0.85f;
                float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
                float size = Mathf.Lerp(pebbleRadius.x, pebbleRadius.y, (float)rng.NextDouble());
                float dist = Mathf.Max(0f, t * radius - size);
                var c = new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);
                // Plus aplatis vers le centre.
                float height = pebbleHeight * Mathf.Lerp(0.4f, 1.2f, t);
                float spin = (float)rng.NextDouble() * Mathf.PI * 2f;
                float stretch = Mathf.Lerp(0.7f, 1.3f, (float)rng.NextDouble());

                int top = vertices.Count;
                vertices.Add(c + Vector3.up * (0.002f + height));
                for (int s = 0; s < Sides; s++)
                {
                    float a = spin + s * Mathf.PI * 2f / Sides;
                    float r = size * Mathf.Lerp(0.75f, 1f, (float)rng.NextDouble());
                    vertices.Add(c + new Vector3(Mathf.Cos(a) * r * stretch, 0.002f, Mathf.Sin(a) * r));
                }
                for (int s = 0; s < Sides; s++)
                {
                    triangles.Add(top);
                    triangles.Add(top + 1 + (s + 1) % Sides);
                    triangles.Add(top + 1 + s);
                }
            }

            var mesh = new Mesh { name = "GravityHintPebbles" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        protected override void OnDrawGizmos()
        {
            base.OnDrawGizmos();
            Gizmos.matrix = Matrix4x4.identity;
            Gizmos.color = new Color(0.6f, 0.3f, 1f, 0.9f);
            const int Segments = 32;
            float r = diameter * 0.5f;
            Vector3 prev = transform.TransformPoint(new Vector3(r, 0f, 0f));
            for (int i = 1; i <= Segments; i++)
            {
                float a = i * Mathf.PI * 2f / Segments;
                Vector3 next = transform.TransformPoint(new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
                Gizmos.DrawLine(prev, next);
                prev = next;
            }
        }
    }
}

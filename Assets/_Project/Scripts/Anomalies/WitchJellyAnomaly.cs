using System.Collections.Generic;
using Harmont.Audio;
using Harmont.Core;
using Harmont.Items;
using UnityEngine;

namespace Harmont.Anomalies
{
    /// <summary>
    /// Anomalie Gelée de sorcière (diamètre 2 à 4 m) : un boulon qui entre est englué (vitesse freinée, gravité
    /// conservée) et se dissout en <see cref="dissolveDuration"/> (1 s) : il rétrécit jusqu'à disparaître dans une
    /// fumée de particules, avec un grésillement, puis retourne au pool. En dissolution il n'est plus ramassable
    /// (composant <see cref="BoltProjectile"/> désactivé). Échelle et composant sont rétablis au retour au pool.
    /// Un corps (IDamageable) au contact subit <see cref="contactDamagePerSecond"/> (15 PV/s, Chemical) ; à sa sortie
    /// il brûle <see cref="burnDamagePerSecond"/> (5 PV/s) pendant <see cref="burnDuration"/> (4 s). Sans cumul :
    /// une nouvelle sortie remet la brûlure à sa durée pleine, un retour au contact la remplace.
    /// <see cref="BurnCured"/> (bandage) arrête la brûlure du corps visé.
    /// </summary>
    public sealed class WitchJellyAnomaly : AnomalyBase
    {
        [Header("Gelée")]
        [Tooltip("Diamètre de la flaque, en m (gizmo).")]
        [SerializeField, Range(2f, 4f)] float diameter = 3f;
        [Tooltip("Temps de dissolution d'un boulon, en s.")]
        [SerializeField, Min(0.05f)] float dissolveDuration = 1f;
        [Tooltip("Freinage de la vitesse du boulon englué, en 1/s.")]
        [SerializeField, Min(0f)] float stickyBrake = 8f;

        [Header("Brûlure")]
        [Tooltip("Dégâts au contact, en PV/s.")]
        [SerializeField, Min(0f)] float contactDamagePerSecond = 15f;
        [Tooltip("Dégâts de brûlure après la sortie, en PV/s.")]
        [SerializeField, Min(0f)] float burnDamagePerSecond = 5f;
        [Tooltip("Durée de la brûlure après la sortie, en s.")]
        [SerializeField, Min(0f)] float burnDuration = 4f;

        [Header("Fumée")]
        [Tooltip("Matériau des particules ; vide = URP Particles/Unlit généré.")]
        [SerializeField] Material smokeMaterial;
        [SerializeField] Color smokeColor = new(0.55f, 0.6f, 0.45f, 0.75f);
        [Tooltip("Particules émises par seconde et par boulon en dissolution.")]
        [SerializeField, Min(0f)] float smokeRate = 45f;
        [SerializeField] Vector2 smokeSize = new(0.12f, 0.3f);
        [SerializeField, Min(0.1f)] float smokeLifetime = 1.2f;
        [Tooltip("Vitesse de montée de la fumée, en m/s.")]
        [SerializeField, Min(0f)] float smokeRise = 0.5f;

        [Header("Grésillement")]
        [SerializeField, Range(0f, 1f)] float sizzleVolume = 0.7f;
        [SerializeField, Range(0.1f, 3f)] float sizzlePitch = 1.6f;
        [SerializeField, Min(0.1f)] float sizzleMaxDistance = 15f;

        sealed class Dissolving
        {
            public BoltProjectile Bolt;
            public float LaunchTime;
            public Vector3 Scale;
            public float Elapsed;
            public float EmitDebt;
        }

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

        readonly List<Dissolving> _dissolving = new();
        readonly Dictionary<IDamageable, float> _burns = new(); // temps de brûlure restant, en s
        readonly List<IDamageable> _burnScratch = new();
        ParticleSystem _smoke;
        AudioSource _sizzle;
        Material _ownedMaterial;
        Texture2D _ownedTexture;

        public float Diameter => diameter;
        public float DissolveDuration => dissolveDuration;
        public float ContactDamagePerSecond => contactDamagePerSecond;
        public float BurnDamagePerSecond => burnDamagePerSecond;
        public float BurnDuration => burnDuration;

        /// <summary>Temps de brûlure restant pour ce corps, en s ; 0 s'il ne brûle pas.</summary>
        public float BurnRemaining(IDamageable body) =>
            body != null && _burns.TryGetValue(body, out float t) ? t : 0f;

        /// <summary>Nombre de boulons en cours de dissolution.</summary>
        public int DissolvingCount => _dissolving.Count;

        /// <summary>Vrai si ce boulon est en cours de dissolution.</summary>
        public bool IsDissolving(BoltProjectile bolt) => IndexOf(bolt) >= 0;

        protected override void Awake()
        {
            base.Awake();
            _sizzle = gameObject.AddComponent<AudioSource>();
            _sizzle.playOnAwake = false;
            _sizzle.loop = false;
            _sizzle.spatialBlend = 1f;
            _sizzle.rolloffMode = AudioRolloffMode.Logarithmic;
            _sizzle.minDistance = 1f;
            _sizzle.maxDistance = sizzleMaxDistance;
            BuildSmoke();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            EventBus.Subscribe<BurnCured>(OnBurnCured);
        }

        protected override void OnDisable()
        {
            EventBus.Unsubscribe<BurnCured>(OnBurnCured);
            for (int i = _dissolving.Count - 1; i >= 0; i--) Finish(i, release: false);
            base.OnDisable();
            _burns.Clear(); // pas de brûlure orpheline après les sorties forcées par base.OnDisable
        }

        void OnDestroy()
        {
            if (_ownedMaterial != null) Destroy(_ownedMaterial);
            if (_ownedTexture != null) Destroy(_ownedTexture);
        }

        protected override void OnBoltEnter(BoltProjectile bolt)
        {
            // Désactivé = déjà tenu (ici ou par une autre anomalie).
            if (bolt == null || !bolt.enabled || IndexOf(bolt) >= 0) return;
            bolt.enabled = false; // IsAtRest faux : plus de ramassage
            _dissolving.Add(new Dissolving
            {
                Bolt = bolt,
                LaunchTime = bolt.LaunchTime,
                Scale = bolt.transform.localScale,
            });
            PlaySizzle();
            Trigger();
        }

        protected override void OnBodyEnter(IDamageable body)
        {
            _burns.Remove(body); // le contact remplace la brûlure
            Trigger();
        }

        protected override void OnBodyStay(IDamageable body)
        {
            if (contactDamagePerSecond > 0f) Hurt(body, contactDamagePerSecond * Time.fixedDeltaTime);
        }

        protected override void OnBodyExit(IDamageable body)
        {
            // Sans cumul : remise à la durée pleine.
            if (body != null && burnDuration > 0f && burnDamagePerSecond > 0f) _burns[body] = burnDuration;
        }

        void OnBurnCured(BurnCured evt)
        {
            if (evt.target == null || _burns.Count == 0) return;
            foreach (var body in evt.target.GetComponentsInChildren<IDamageable>())
                _burns.Remove(body);
        }

        void TickBurns(float dt)
        {
            if (_burns.Count == 0) return;
            _burnScratch.Clear();
            _burnScratch.AddRange(_burns.Keys);
            foreach (var body in _burnScratch)
            {
                if (body is Component c && (c == null || !c.gameObject.activeInHierarchy))
                {
                    _burns.Remove(body);
                    continue;
                }
                float remaining = _burns[body];
                float step = Mathf.Min(dt, remaining);
                Hurt(body, burnDamagePerSecond * step);
                remaining -= step;
                if (remaining <= 0f) _burns.Remove(body);
                else _burns[body] = remaining;
            }
            _burnScratch.Clear();
        }

        void Hurt(IDamageable body, float amount)
        {
            if (amount <= 0f) return;
            Vector3 point = body is Component c ? c.transform.position : transform.position;
            body.TakeDamage(new DamageInfo(amount, DamageType.Chemical, gameObject, point));
        }

        protected override void FixedUpdate()
        {
            base.FixedUpdate();
            TickBurns(Time.fixedDeltaTime);
            foreach (var d in _dissolving)
            {
                if (!IsValid(d)) continue;
                Rigidbody rb = d.Bolt.Body;
                rb.AddForce(-rb.linearVelocity * stickyBrake, ForceMode.Acceleration);
            }
        }

        protected override void Update()
        {
            base.Update();
            float dt = Time.deltaTime;
            for (int i = _dissolving.Count - 1; i >= 0; i--)
            {
                var d = _dissolving[i];
                // Recyclé par le pool ou relancé : rendu tel quel.
                if (!IsValid(d))
                {
                    Finish(i, release: false);
                    continue;
                }

                d.Elapsed += dt;
                float t = Mathf.Clamp01(d.Elapsed / dissolveDuration);
                d.Bolt.transform.localScale = d.Scale * (1f - t * t);
                EmitSmoke(d, dt);
                if (t >= 1f) Finish(i, release: true);
            }
        }

        static bool IsValid(Dissolving d) =>
            d.Bolt != null && d.Bolt.gameObject.activeInHierarchy && d.Bolt.LaunchTime == d.LaunchTime;

        void Finish(int index, bool release)
        {
            var d = _dissolving[index];
            _dissolving.RemoveAt(index);
            if (d.Bolt == null) return;
            if (release && d.Bolt.gameObject.activeInHierarchy) d.Bolt.Release();
            d.Bolt.transform.localScale = d.Scale;
            d.Bolt.enabled = true;
        }

        int IndexOf(BoltProjectile bolt)
        {
            for (int i = 0; i < _dissolving.Count; i++)
                if (_dissolving[i].Bolt == bolt) return i;
            return -1;
        }

        void PlaySizzle()
        {
            if (_sizzle == null) return;
            _sizzle.pitch = sizzlePitch;
            _sizzle.PlayOneShot(PlaceholderAudio.Get(PlaceholderSound.Static), sizzleVolume);
        }

        void EmitSmoke(Dissolving d, float dt)
        {
            if (_smoke == null || smokeRate <= 0f) return;
            d.EmitDebt += smokeRate * dt;
            int count = Mathf.FloorToInt(d.EmitDebt);
            if (count <= 0) return;
            d.EmitDebt -= count;

            Vector3 origin = d.Bolt.transform.position;
            float spread = d.Bolt.transform.lossyScale.magnitude * 0.3f;
            var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < count; i++)
            {
                emit.position = origin + Random.insideUnitSphere * spread;
                emit.velocity = Vector3.up * smokeRise * Random.Range(0.6f, 1.4f) + Random.insideUnitSphere * 0.15f;
                emit.startSize = Random.Range(smokeSize.x, smokeSize.y);
                emit.startLifetime = smokeLifetime * Random.Range(0.7f, 1.1f);
                emit.rotation = Random.Range(0f, 360f);
                _smoke.Emit(emit, 1);
            }
        }

        // Système de particules en espace monde, sans émission propre : alimenté par EmitSmoke.
        void BuildSmoke()
        {
            var go = new GameObject("WitchJellySmoke");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            go.layer = gameObject.layer;
            _smoke = go.AddComponent<ParticleSystem>();

            var main = _smoke.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = smokeColor;
            main.gravityModifier = -0.02f;
            main.maxParticles = 512;

            var emission = _smoke.emission;
            emission.enabled = false;
            var shape = _smoke.shape;
            shape.enabled = false;

            var size = _smoke.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.2f));

            var color = _smoke.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.8f, 0.8f, 0.8f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.sharedMaterial = smokeMaterial != null ? smokeMaterial : DefaultSmokeMaterial();

            go.SetActive(true);
        }

        Material DefaultSmokeMaterial()
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null)
            {
                Debug.LogWarning($"[Harmont] {name} : shader de particules URP introuvable, assigner smokeMaterial.", this);
                return null;
            }

            _ownedTexture = SoftDisc(32);
            _ownedMaterial = new Material(shader) { name = "WitchJellySmoke" };
            // Transparent, mélange alpha.
            _ownedMaterial.SetFloat("_Surface", 1f);
            _ownedMaterial.SetFloat("_Blend", 0f);
            _ownedMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _ownedMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _ownedMaterial.SetFloat("_ZWrite", 0f);
            _ownedMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _ownedMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            _ownedMaterial.SetTexture(BaseMapId, _ownedTexture);
            _ownedMaterial.SetColor(BaseColorId, Color.white);
            return _ownedMaterial;
        }

        // Disque blanc à bord doux (alpha radial).
        static Texture2D SoftDisc(int resolution)
        {
            var tex = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false)
            {
                name = "WitchJellySmokeDisc",
                wrapMode = TextureWrapMode.Clamp,
            };
            var pixels = new Color32[resolution * resolution];
            float half = (resolution - 1) * 0.5f;
            for (int y = 0; y < resolution; y++)
            for (int x = 0; x < resolution; x++)
            {
                float r = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                float a = Mathf.Clamp01(1f - r);
                pixels[y * resolution + x] = new Color32(255, 255, 255, (byte)(a * a * 255f));
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        protected override void OnDrawGizmos()
        {
            base.OnDrawGizmos();
            Gizmos.matrix = Matrix4x4.identity;
            Gizmos.color = new Color(0.5f, 0.9f, 0.3f, 0.9f);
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

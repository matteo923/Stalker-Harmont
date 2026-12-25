using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using UnityEngine;

namespace Harmont.Anomalies
{
    /// <summary>
    /// Anomalie Cheveux d'ange, visuel : <see cref="filamentCount"/> (20 à 40) filaments LineRenderer tendus entre le
    /// sol et les murs proches, sans sortir du volume élargi de <see cref="boundsMargin"/> (0,5 m), générés au Start
    /// avec une graine fixe (<see cref="seed"/>, même tirage à chaque chargement, sans toucher à UnityEngine.Random).
    /// Invisibles par défaut : chaque point d'un filament n'apparaît que s'il est éclairé par la lampe torche
    /// (<see cref="Flashlight.Illuminates"/>), avec un fondu court, si bien que seule la portion prise dans le faisceau
    /// se révèle. Faute d'ancrage dans cette marge après
    /// <see cref="AnchorAttempts"/> essais, un filament reste court et flotte dans la marge.
    /// Un boulon qui entre est pris dans les fils : gravité coupée, vitesse annulée, glissé vers le point de filament
    /// le plus proche puis tenu en l'air ; composant <see cref="BoltProjectile"/> désactivé, donc non ramassable.
    /// Chaque prise fait scintiller tous les filaments pendant <see cref="revealDuration"/> s, lampe ou non.
    /// Le boulon est rendu (gravité, composant) s'il est recyclé par le pool ou si l'anomalie se désactive.
    /// Piège : le joueur (<see cref="PlayerMotor"/>) qui entre est immobilisé (vitesse ×0) et subit
    /// <see cref="trapDamagePerSecond"/> (5 PV/s, Web) ; la prise publie NoiseEmitted (<see cref="trapNoiseRadius"/>, 12 m)
    /// et affiche « F — Se dégager » (touche d'Interact). <see cref="pressesToFree"/> (8) appuis sur Interact le libèrent, avec
    /// <see cref="immunityDuration"/> (2 s) d'immunité pour sortir ; resté dedans au-delà, il est repris.
    /// </summary>
    public sealed class AngelHairAnomaly : AnomalyBase
    {
        const int PointsPerFilament = 8; // ≤ 8 : une clé d'alpha de gradient par point
        const int AnchorAttempts = 10;
        const float FindInterval = 1f;

        [Header("Génération")]
        [Tooltip("Graine du tirage des filaments (fixe : même disposition à chaque chargement).")]
        [SerializeField] int seed = 7031;
        [Tooltip("Nombre de filaments tirés entre ces bornes (incluses).")]
        [SerializeField] Vector2Int filamentCount = new(20, 40);
        [Tooltip("Hauteur de l'accroche au mur, en m au-dessus du sol.")]
        [SerializeField] Vector2 wallHeight = new(0.4f, 2.4f);
        [Tooltip("Distance maximale cherchée vers un mur depuis l'ancrage au sol, en m.")]
        [SerializeField, Min(0.5f)] float wallReach = 6f;
        [Tooltip("Affaissement au milieu du filament, en fraction de sa longueur.")]
        [SerializeField, Range(0f, 0.2f)] float sag = 0.04f;
        [Tooltip("Ondulation latérale aléatoire, en m.")]
        [SerializeField, Min(0f)] float wobble = 0.05f;
        [Tooltip("Marge autour du volume que les filaments ne dépassent pas, en m.")]
        [SerializeField, Min(0f)] float boundsMargin = 0.5f;
        [Tooltip("Layers du sol et des murs où s'accrochent les filaments.")]
        [SerializeField] LayerMask surfaceMask = ~0;

        [Header("Rendu")]
        [Tooltip("Lampe qui révèle les filaments ; vide = trouvée dans la scène.")]
        [SerializeField] Flashlight flashlight;
        [Tooltip("Matériau des filaments (couleur de sommet, alpha) ; vide = Sprites/Default généré.")]
        [SerializeField] Material filamentMaterial;
        [SerializeField] Color filamentColor = new(0.92f, 0.94f, 1f, 0.85f);
        [Tooltip("Épaisseur d'un filament, en m.")]
        [SerializeField, Min(0.0005f)] float width = 0.006f;
        [Tooltip("Vitesse d'apparition dans le faisceau, en 1/s.")]
        [SerializeField, Min(0.1f)] float fadeInRate = 12f;
        [Tooltip("Vitesse de disparition hors du faisceau, en 1/s.")]
        [SerializeField, Min(0.1f)] float fadeOutRate = 5f;
        [Tooltip("Scintillement des reflets, 0 = aucun.")]
        [SerializeField, Range(0f, 1f)] float glint = 0.35f;

        [Header("Boulon")]
        [Tooltip("Durée du scintillement révélé par un boulon pris, en s.")]
        [SerializeField, Min(0f)] float revealDuration = 1.5f;
        [Tooltip("Vitesse du scintillement révélé (bruit par point).")]
        [SerializeField, Min(0.1f)] float revealSparkleSpeed = 14f;
        [Tooltip("Distance maximale à laquelle le boulon est attiré vers un filament, en m (au-delà : tenu sur place).")]
        [SerializeField, Min(0f)] float catchRadius = 1.5f;
        [Tooltip("Vitesse à laquelle le boulon glisse vers le filament, en m/s.")]
        [SerializeField, Min(0.01f)] float catchSpeed = 3f;

        [Header("Piège")]
        [Tooltip("Dégâts subis par le joueur pris dans les fils, en PV/s.")]
        [SerializeField, Min(0f)] float trapDamagePerSecond = 5f;
        [Tooltip("Appuis sur Interact nécessaires pour se dégager.")]
        [SerializeField, Min(1)] int pressesToFree = 8;
        [Tooltip("Immunité après s'être dégagé, en s (le temps de sortir).")]
        [SerializeField, Min(0f)] float immunityDuration = 2f;
        [Tooltip("Rayon du bruit émis à la prise, en m.")]
        [SerializeField, Min(0f)] float trapNoiseRadius = 12f;
        [Tooltip("Action affichée pendant la prise.")]
        [SerializeField] string trapPrompt = "Se dégager";
        [Tooltip("Format du texte ; {0} = touche d'Interact, {1} = action.")]
        [SerializeField] string trapKeyFormat = "{0} — {1}";

        const string TrapModifierId = "AngelHairTrap";

        sealed class Filament
        {
            public LineRenderer Line;
            public readonly Vector3[] Points = new Vector3[PointsPerFilament];
            public readonly float[] Alpha = new float[PointsPerFilament];
            public Bounds Bounds;
            public float Phase;
        }

        sealed class Held
        {
            public BoltProjectile Bolt;
            public float LaunchTime;
            public bool UsedGravity;
            public Vector3 Anchor;
        }

        Filament[] _filaments = System.Array.Empty<Filament>();
        readonly System.Collections.Generic.List<Held> _held = new();
        float _revealTime;
        GradientColorKey[] _colorKeys;
        readonly GradientAlphaKey[] _alphaKeys = new GradientAlphaKey[PointsPerFilament];
        readonly Gradient _gradient = new();
        Material _ownedMaterial;
        float _nextFind;

        PlayerMotor _trapped;
        IDamageable _trappedBody;
        PlayerInputReader _trappedInput;
        int _presses;
        PlayerMotor _immunePlayer;
        float _immuneUntil;
        GUIStyle _promptStyle;

        public int FilamentCount => _filaments.Length;
        public int Seed => seed;

        /// <summary>Points (monde) du filament i.</summary>
        public Vector3[] FilamentPoints(int i) => _filaments[i].Points;

        /// <summary>Opacité actuelle 0..1 du point j du filament i (0 = invisible).</summary>
        public float FilamentAlpha(int i, int j) => _filaments[i].Alpha[j];

        /// <summary>Vrai si au moins un point du filament i est visible.</summary>
        public bool IsFilamentVisible(int i) => _filaments[i].Line.enabled;

        /// <summary>Nombre de boulons tenus dans les fils.</summary>
        public int HeldBoltCount => _held.Count;

        /// <summary>Vrai si ce boulon est tenu dans les fils.</summary>
        public bool IsHolding(BoltProjectile bolt) => IndexOf(bolt) >= 0;

        /// <summary>Temps restant du scintillement révélé, en s (0 = aucun).</summary>
        public float RevealRemaining => _revealTime;

        /// <summary>Joueur actuellement pris dans les fils (null = aucun).</summary>
        public PlayerMotor TrappedPlayer => _trapped;

        /// <summary>Appuis sur Interact restants pour se dégager (0 = personne n'est pris).</summary>
        public int PressesRemaining => _trapped != null ? Mathf.Max(0, pressesToFree - _presses) : 0;

        /// <summary>Vrai si ce joueur est immunisé (vient de se dégager).</summary>
        public bool IsImmune(PlayerMotor player) =>
            player != null && player == _immunePlayer && Time.time < _immuneUntil;

        void Start() => Generate();

        protected override void OnDisable()
        {
            for (int i = _held.Count - 1; i >= 0; i--) Free(i);
            _revealTime = 0f;
            base.OnDisable(); // OnBodyExit relâche le joueur pris
            Release(false);
        }

        void OnDestroy()
        {
            if (_ownedMaterial != null) Destroy(_ownedMaterial);
        }

        /// <summary>(Re)génère les filaments à partir de la graine ; tout est invisible jusqu'au prochain faisceau.</summary>
        public void Generate()
        {
            foreach (var f in _filaments)
                if (f.Line != null) Destroy(f.Line.gameObject);

            var rng = new System.Random(seed);
            int min = Mathf.Max(1, Mathf.Min(filamentCount.x, filamentCount.y));
            int max = Mathf.Max(min, filamentCount.y);
            int count = rng.Next(min, max + 1);

            Material material = ResolveMaterial();
            _colorKeys = new[]
            {
                new GradientColorKey(filamentColor, 0f),
                new GradientColorKey(filamentColor, 1f)
            };

            _filaments = new Filament[count];
            for (int i = 0; i < count; i++)
            {
                var f = new Filament { Phase = (float)rng.NextDouble() * 100f };
                BuildPath(rng, f.Points);
                f.Bounds = new Bounds(f.Points[0], Vector3.zero);
                foreach (var p in f.Points) f.Bounds.Encapsulate(p);
                f.Line = CreateLine(i, material, f.Points);
                _filaments[i] = f;
            }
        }

        void BuildPath(System.Random rng, Vector3[] points)
        {
            var box = GetComponent<BoxCollider>();
            Vector3 half = box.size * 0.5f;
            Vector3 limit = AllowedHalfExtents(box);
            Vector3 start = Vector3.zero, from = Vector3.zero, dir = Vector3.forward;

            for (int attempt = 0; attempt < AnchorAttempts; attempt++)
            {
                // Ancrage au sol : point de l'empreinte du volume, projeté vers le bas.
                Vector3 local = box.center + new Vector3(Range(rng, -half.x, half.x), half.y, Range(rng, -half.z, half.z));
                Vector3 top = transform.TransformPoint(local);
                float drop = box.size.y * transform.lossyScale.y + 2f;
                start = Physics.Raycast(top, Vector3.down, out RaycastHit ground, drop, surfaceMask,
                    QueryTriggerInteraction.Ignore)
                    ? ground.point
                    : top + Vector3.down * (box.size.y * transform.lossyScale.y);

                // Accroche au mur : rayon horizontal tiré depuis une hauteur aléatoire.
                float height = Range(rng, wallHeight.x, wallHeight.y);
                float angle = Range(rng, 0f, Mathf.PI * 2f);
                dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                from = start + Vector3.up * height;
                if (!Physics.Raycast(from, dir, out RaycastHit wall, wallReach, surfaceMask,
                        QueryTriggerInteraction.Ignore) || Mathf.Abs(wall.normal.y) >= 0.5f) continue;

                // Ancrage retenu seulement si tout le filament reste dans le volume élargi.
                FillPath(rng, points, start, wall.point);
                if (AllInside(box, limit, points)) return;
            }

            // Repli : filament court qui flotte, coupé au bord du volume lui-même (la marge ne sert qu'à
            // atteindre un mur ; un filament sans accroche n'a aucune raison de s'y étendre vers un passage).
            start = ClampInside(box, half, start);
            from = ClampInside(box, half, from);
            float reach = Mathf.Min(wallReach * 0.4f, ExitDistance(box, half, from, dir));
            FillPath(rng, points, start, from + dir * reach);
            for (int j = 0; j < PointsPerFilament; j++) points[j] = ClampInside(box, limit, points[j]);
        }

        void FillPath(System.Random rng, Vector3[] points, Vector3 start, Vector3 end)
        {
            float length = Vector3.Distance(start, end);
            Vector3 axis = (end - start) / Mathf.Max(length, 1e-4f);
            Vector3 side = Vector3.Cross(axis, Vector3.up);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
            side.Normalize();
            float wobblePhase = Range(rng, 0f, Mathf.PI * 2f);
            float wobbleAmp = Range(rng, -wobble, wobble);

            for (int j = 0; j < PointsPerFilament; j++)
            {
                float t = j / (PointsPerFilament - 1f);
                float belly = 4f * t * (1f - t);
                Vector3 p = Vector3.Lerp(start, end, t);
                p += Vector3.down * (sag * length * belly);
                p += side * (wobbleAmp * belly * Mathf.Sin(wobblePhase + t * Mathf.PI * 2f));
                points[j] = p;
            }
        }

        /// <summary>Demi-taille locale du volume élargi de <see cref="boundsMargin"/> m (monde) sur chaque axe.</summary>
        Vector3 AllowedHalfExtents(BoxCollider box)
        {
            Vector3 s = transform.lossyScale;
            return box.size * 0.5f + new Vector3(
                boundsMargin / Mathf.Max(Mathf.Abs(s.x), 1e-4f),
                boundsMargin / Mathf.Max(Mathf.Abs(s.y), 1e-4f),
                boundsMargin / Mathf.Max(Mathf.Abs(s.z), 1e-4f));
        }

        bool AllInside(BoxCollider box, Vector3 limit, Vector3[] points)
        {
            foreach (var p in points)
            {
                Vector3 l = transform.InverseTransformPoint(p) - box.center;
                if (Mathf.Abs(l.x) > limit.x || Mathf.Abs(l.y) > limit.y || Mathf.Abs(l.z) > limit.z) return false;
            }
            return true;
        }

        Vector3 ClampInside(BoxCollider box, Vector3 limit, Vector3 world)
        {
            Vector3 l = transform.InverseTransformPoint(world) - box.center;
            l.x = Mathf.Clamp(l.x, -limit.x, limit.x);
            l.y = Mathf.Clamp(l.y, -limit.y, limit.y);
            l.z = Mathf.Clamp(l.z, -limit.z, limit.z);
            return transform.TransformPoint(l + box.center);
        }

        /// <summary>Distance (m, monde) parcourue depuis <paramref name="from"/> (dedans) avant de sortir du volume élargi.</summary>
        float ExitDistance(BoxCollider box, Vector3 limit, Vector3 from, Vector3 dir)
        {
            Vector3 o = transform.InverseTransformPoint(from) - box.center;
            Vector3 d = transform.InverseTransformVector(dir); // déplacement local par mètre monde
            float t = float.MaxValue;
            for (int a = 0; a < 3; a++)
            {
                if (Mathf.Abs(d[a]) < 1e-6f) continue;
                float bound = d[a] > 0f ? limit[a] : -limit[a];
                t = Mathf.Min(t, Mathf.Max(0f, (bound - o[a]) / d[a]));
            }
            return t;
        }

        LineRenderer CreateLine(int index, Material material, Vector3[] points)
        {
            var go = new GameObject($"Filament_{index:00}");
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = points.Length;
            line.SetPositions(points);
            line.widthMultiplier = width;
            line.numCapVertices = 0;
            line.alignment = LineAlignment.View;
            line.textureMode = LineTextureMode.Stretch;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            line.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            line.sharedMaterial = material;
            line.enabled = false; // invisible hors du faisceau
            return line;
        }

        Material ResolveMaterial()
        {
            if (filamentMaterial != null) return filamentMaterial;
            if (_ownedMaterial != null) return _ownedMaterial;
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                Debug.LogWarning("[Harmont] AngelHairAnomaly : shader Sprites/Default introuvable.", this);
                return null;
            }
            _ownedMaterial = new Material(shader) { name = "AngelHair", hideFlags = HideFlags.DontSave };
            return _ownedMaterial;
        }

        protected override void OnBoltEnter(BoltProjectile bolt)
        {
            // Désactivé = déjà tenu (ici ou par une autre anomalie).
            if (bolt == null || !bolt.enabled || IndexOf(bolt) >= 0) return;
            bolt.enabled = false; // IsAtRest faux : plus de ramassage
            Rigidbody rb = bolt.Body;
            _held.Add(new Held
            {
                Bolt = bolt,
                LaunchTime = bolt.LaunchTime,
                UsedGravity = rb.useGravity,
                Anchor = ClosestFilamentPoint(rb.position),
            });
            rb.useGravity = false;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            _revealTime = revealDuration;
            Trigger();
        }

        protected override void OnBodyEnter(IDamageable body) => TryTrap(body);

        protected override void OnBodyStay(IDamageable body)
        {
            if (_trapped == null) TryTrap(body); // immunité finie, encore dans les fils : repris
            if (body != _trappedBody || trapDamagePerSecond <= 0f) return;
            float amount = trapDamagePerSecond * Time.fixedDeltaTime;
            body.TakeDamage(new DamageInfo(amount, DamageType.Web, gameObject, _trapped.transform.position));
        }

        protected override void OnBodyExit(IDamageable body)
        {
            if (body == _trappedBody) Release(false);
        }

        void TryTrap(IDamageable body)
        {
            if (_trapped != null || body is not Component c || c == null) return;
            var motor = c.GetComponentInParent<PlayerMotor>();
            if (motor == null || IsImmune(motor)) return;
            var input = motor.GetComponentInParent<PlayerInputReader>();
            if (input == null) input = motor.GetComponentInChildren<PlayerInputReader>();

            _trapped = motor;
            _trappedBody = body;
            _trappedInput = input;
            _presses = 0;
            motor.AddSpeedModifier(TrapModifierId, 0f);
            if (input != null) input.InteractPressed += OnStruggle;
            if (trapNoiseRadius > 0f) EventBus.Publish(new NoiseEmitted(motor.transform.position, trapNoiseRadius));
            _revealTime = revealDuration;
            Trigger();
        }

        void OnStruggle()
        {
            if (_trapped == null) return;
            if (++_presses >= pressesToFree) Release(true);
        }

        /// <summary>Relâche le joueur pris ; <paramref name="freed"/> = dégagé par ses appuis (donne l'immunité).</summary>
        void Release(bool freed)
        {
            if (_trappedInput != null) _trappedInput.InteractPressed -= OnStruggle;
            if (_trapped != null)
            {
                _trapped.RemoveSpeedModifier(TrapModifierId);
                if (freed)
                {
                    _immunePlayer = _trapped;
                    _immuneUntil = Time.time + immunityDuration;
                }
            }
            _trapped = null;
            _trappedBody = null;
            _trappedInput = null;
            _presses = 0;
        }

        void OnGUI()
        {
            if (_trapped == null || string.IsNullOrEmpty(trapPrompt)) return;
            _promptStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 22,
                normal = { textColor = Color.white }
            };
            var rect = new Rect(0f, Screen.height * 0.62f, Screen.width, 40f);
            GUI.Label(rect, string.Format(trapKeyFormat, InputKeys.Keyboard(InputKeys.Interact), trapPrompt), _promptStyle);
        }

        Vector3 ClosestFilamentPoint(Vector3 position)
        {
            Vector3 best = position;
            float bestSqr = catchRadius * catchRadius;
            foreach (var f in _filaments)
            {
                if (f.Bounds.SqrDistance(position) > bestSqr) continue;
                for (int j = 1; j < PointsPerFilament; j++)
                {
                    Vector3 a = f.Points[j - 1], ab = f.Points[j] - a;
                    float t = Mathf.Clamp01(Vector3.Dot(position - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                    Vector3 p = a + ab * t;
                    float sqr = (p - position).sqrMagnitude;
                    if (sqr < bestSqr)
                    {
                        bestSqr = sqr;
                        best = p;
                    }
                }
            }
            return best;
        }

        protected override void FixedUpdate()
        {
            base.FixedUpdate();
            float step = catchSpeed * Time.fixedDeltaTime;
            for (int i = _held.Count - 1; i >= 0; i--)
            {
                var h = _held[i];
                if (!IsValid(h))
                {
                    Free(i);
                    continue;
                }
                Rigidbody rb = h.Bolt.Body;
                rb.linearVelocity = Vector3.zero; // tenu : ni chute ni poussée
                rb.angularVelocity = Vector3.zero;
                rb.position = Vector3.MoveTowards(rb.position, h.Anchor, step);
            }
        }

        static bool IsValid(Held h) =>
            h.Bolt != null && h.Bolt.gameObject.activeInHierarchy && h.Bolt.LaunchTime == h.LaunchTime;

        /// <summary>Rend le boulon i à la physique normale (recyclé, relancé ou anomalie désactivée).</summary>
        void Free(int index)
        {
            var h = _held[index];
            _held.RemoveAt(index);
            if (h.Bolt == null) return;
            h.Bolt.Body.useGravity = h.UsedGravity;
            h.Bolt.enabled = true;
        }

        int IndexOf(BoltProjectile bolt)
        {
            for (int i = 0; i < _held.Count; i++)
                if (_held[i].Bolt == bolt) return i;
            return -1;
        }

        protected override void Update()
        {
            base.Update();
            for (int i = _held.Count - 1; i >= 0; i--)
                if (!IsValid(_held[i])) Free(i);

            bool revealing = _revealTime > 0f;
            if (revealing) _revealTime = Mathf.Max(0f, _revealTime - Time.deltaTime);
            if (_filaments.Length == 0) return;

            Flashlight lamp = ResolveFlashlight();
            bool lampActive = lamp != null && lamp.IsOn;
            Vector3 lampPos = lampActive ? lamp.transform.position : Vector3.zero;
            float dt = Time.deltaTime;

            foreach (var f in _filaments)
            {
                // Filament hors de portée : aucun rayon, simple fondu.
                bool candidate = lampActive && f.Bounds.SqrDistance(lampPos) <= lamp.Range * lamp.Range;
                bool any = false, changed = false;
                for (int j = 0; j < PointsPerFilament; j++)
                {
                    float target = revealing || (candidate && lamp.Illuminates(f.Points[j])) ? 1f : 0f;
                    float rate = target > f.Alpha[j] ? fadeInRate : fadeOutRate;
                    float next = Mathf.MoveTowards(f.Alpha[j], target, rate * dt);
                    if (!Mathf.Approximately(next, f.Alpha[j])) changed = true;
                    f.Alpha[j] = next;
                    if (next > 0.001f) any = true;
                }

                if (f.Line.enabled != any) f.Line.enabled = any;
                if (any && (changed || glint > 0f || revealing)) ApplyAlpha(f, revealing);
            }
        }

        void ApplyAlpha(Filament f, bool revealing)
        {
            float shimmer = glint > 0f
                ? 1f - glint + glint * Mathf.PerlinNoise(Time.time * 3f, f.Phase)
                : 1f;
            for (int j = 0; j < PointsPerFilament; j++)
            {
                // Révélé par un boulon : scintillement vif, propre à chaque point.
                float s = revealing
                    ? 0.25f + 0.75f * Mathf.PerlinNoise(Time.time * revealSparkleSpeed, f.Phase + j * 1.7f)
                    : shimmer;
                _alphaKeys[j] = new GradientAlphaKey(filamentColor.a * s * f.Alpha[j], j / (PointsPerFilament - 1f));
            }
            _gradient.SetKeys(_colorKeys, _alphaKeys);
            f.Line.colorGradient = _gradient;
        }

        Flashlight ResolveFlashlight()
        {
            if (flashlight != null || Time.time < _nextFind) return flashlight;
            _nextFind = Time.time + FindInterval;
            flashlight = FindAnyObjectByType<Flashlight>();
            return flashlight;
        }

        static float Range(System.Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);

        protected override void OnDrawGizmos()
        {
            base.OnDrawGizmos();
            Gizmos.matrix = Matrix4x4.identity;
            Gizmos.color = new Color(filamentColor.r, filamentColor.g, filamentColor.b, 0.35f);
            foreach (var f in _filaments)
                for (int j = 1; j < PointsPerFilament; j++)
                    Gizmos.DrawLine(f.Points[j - 1], f.Points[j]);
        }
    }
}

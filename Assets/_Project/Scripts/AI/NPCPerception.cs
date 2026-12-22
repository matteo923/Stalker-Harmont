using Harmont.Combat;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace Harmont.AI
{
    /// <summary>
    /// Perception d'un PNJ. Vue : le joueur est en vue si un point de son corps (tête, buste, jambes, épaules), penché ou
    /// non, est à portée, non masqué, et dans le cône des yeux ou tout près. En vue, <see cref="Awareness"/> monte vers 1, lentement dans le noir, plus
    /// vite en pleine lumière, plus vite encore lampe allumée ; hors de vue, elle retombe. À 1 le joueur est détecté, et
    /// le reste jusqu'à l'oubli complet. Ouïe : un bruit (<see cref="NoiseEmitted"/>) à portée ou un coup de feu
    /// (<see cref="GunshotFired"/>) laisse sa position en mémoire, sans détecter le joueur.
    /// <see cref="LastKnownPosition"/> réunit les deux sens. Gizmos : champ de vision découpé par les obstacles, rayons
    /// vers le joueur, dernier bruit entendu.
    /// </summary>
    public sealed class NPCPerception : MonoBehaviour
    {
        /// <summary>Distance (m) avant une lumière où s'arrête le test d'ombre : son support ne la masque pas.</summary>
        const float LightSourceMargin = 0.3f;
        const float SunDistance = 200f;
        /// <summary>Secondes entre deux recherches des lumières de la scène, joueur en vue.</summary>
        const float LightRefreshInterval = 2f;

        /// <summary>
        /// Points du corps testés : écart (m) à droite du corps vu par le PNJ, et fraction de la hauteur du joueur. Tête,
        /// buste (qui sert à mesurer la lumière), jambes, épaules : dépasser d'un angle suffit à être vu.
        /// Épaules dans la capsule que touchent les balles (rayon réel : 0,8 fois celui du CharacterController).
        /// </summary>
        static readonly Vector2[] BodyPoints =
            { new(0f, 0.92f), new(0f, 0.65f), new(0f, 0.3f), new(-0.15f, 0.78f), new(0.15f, 0.78f) };
        const int ChestIndex = 1;

        [SerializeField] NPCPerceptionConfig config;
        [Tooltip("Position des yeux et direction du regard (sous l'os de la tête).")]
        [SerializeField] Transform eyes;

        readonly Vector3[] _bodyPoints = new Vector3[BodyPoints.Length];
        readonly bool[] _pointSeen = new bool[BodyPoints.Length];
        PlayerMotor _player;
        BodyLean _playerLean;
        CharacterController _playerBody;
        Flashlight _flashlight;
        Light _flashlightLight;
        Light[] _lights;
        float _nextLightRefresh, _lastCheck, _nextCheck;

        /// <summary>Vrai si le joueur est en vue au dernier contrôle, détecté ou non.</summary>
        public bool CanSeePlayer { get; private set; }
        /// <summary>Progression de la détection, 0 (rien remarqué) à 1 (détecté).</summary>
        public float Awareness { get; private set; }
        /// <summary>Vrai dès que <see cref="Awareness"/> atteint 1, jusqu'à son retour à 0.</summary>
        public bool HasDetectedPlayer { get; private set; }
        /// <summary>Dernière position (pieds) où le joueur a été en vue ; null s'il a été oublié ou jamais vu.</summary>
        public Vector3? LastSeenPosition { get; private set; }
        /// <summary>Point du corps du joueur vu en dernier : le buste, sinon le premier point visible (tête, jambes, épaules).</summary>
        public Vector3 LastSeenBodyPoint { get; private set; }
        /// <summary>Instant (Time.time) de <see cref="LastSeenPosition"/>.</summary>
        public float LastSeenTime { get; private set; }
        /// <summary>Origine du dernier bruit entendu ; null si rien entendu ou oublié.</summary>
        public Vector3? LastHeardPosition { get; private set; }
        /// <summary>Instant (Time.time) de <see cref="LastHeardPosition"/>.</summary>
        public float LastHeardTime { get; private set; }
        /// <summary>Vrai si le dernier bruit entendu, encore en mémoire, est un coup de feu.</summary>
        public bool HeardGunshot { get; private set; }
        /// <summary>Position à surveiller : le joueur s'il est en vue, sinon la plus récente vue ou entendue ; null si aucune.</summary>
        public Vector3? LastKnownPosition =>
            LastHeardPosition.HasValue && !CanSeePlayer && (!LastSeenPosition.HasValue || LastHeardTime > LastSeenTime)
                ? LastHeardPosition
                : LastSeenPosition;
        /// <summary>Éclairage du joueur à la dernière vue, hors lampe : 0 dans le noir, 1 en pleine lumière.</summary>
        public float PlayerLight { get; private set; }

        /// <summary>Layers qui coupent la vue.</summary>
        public LayerMask Occluders => config.occluders;

        void Awake()
        {
            if (config != null && eyes != null) return;
            Debug.LogError("[NPCPerception] Réglages ou yeux manquants.", this);
            enabled = false;
        }

        void OnEnable()
        {
            _lastCheck = Time.time;
            _nextCheck = Time.time + Random.value * (config != null ? config.checkInterval : 0f); // PNJ désynchronisés
            EventBus.Subscribe<NoiseEmitted>(OnNoise);
            EventBus.Subscribe<GunshotFired>(OnGunshot);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<NoiseEmitted>(OnNoise);
            EventBus.Unsubscribe<GunshotFired>(OnGunshot);
            CanSeePlayer = false;
            Forget();
            ForgetNoise();
        }

        // Après l'Animator : la tête est à sa place.
        void LateUpdate()
        {
            if (Time.time < _nextCheck) return;
            float elapsed = Time.time - _lastCheck;
            _lastCheck = Time.time;
            _nextCheck = Time.time + config.checkInterval;

            CanSeePlayer = FindPlayer() && LookForPlayer();
            if (CanSeePlayer)
            {
                LastSeenPosition = _player.transform.position;
                LastSeenBodyPoint = _bodyPoints[_pointSeen[ChestIndex] ? ChestIndex : System.Array.IndexOf(_pointSeen, true)];
                LastSeenTime = Time.time;
                Awareness = Mathf.Min(1f, Awareness + elapsed / DetectionTime());
                if (Awareness >= 1f) HasDetectedPlayer = true;
            }
            else
            {
                Awareness = Mathf.Max(0f, Awareness - elapsed / config.forgetTime);
                if (Awareness <= 0f) Forget();
            }
            if (LastHeardPosition.HasValue && Time.time >= LastHeardTime + config.noiseMemory) ForgetNoise();
        }

        void Forget()
        {
            Awareness = 0f;
            HasDetectedPlayer = false;
            LastSeenPosition = null;
        }

        void ForgetNoise()
        {
            LastHeardPosition = null;
            HeardGunshot = false;
        }

        void OnNoise(NoiseEmitted noise)
        {
            // Une arme publie aussi un NoiseEmitted à chaque tir : il ne remplace pas le coup de feu déjà reconnu.
            if (HeardGunshot && LastHeardTime == Time.time) return;
            Hear(noise.position, noise.radius, false);
        }

        void OnGunshot(GunshotFired shot) => Hear(shot.position, config.gunshotHearingDistance, true);

        void Hear(Vector3 position, float radius, bool gunshot)
        {
            if ((position - transform.position).sqrMagnitude > radius * radius) return;
            LastHeardPosition = position;
            HeardGunshot = gunshot;
            LastHeardTime = Time.time;
        }

        bool FindPlayer()
        {
            if (_player != null) return _player.isActiveAndEnabled;
            _player = FindAnyObjectByType<PlayerMotor>();
            if (_player == null) return false;
            _playerBody = _player.GetComponent<CharacterController>();
            _playerLean = _player.GetComponent<BodyLean>();
            _flashlight = _player.GetComponentInChildren<Flashlight>(true);
            _flashlightLight = _flashlight != null ? _flashlight.GetComponent<Light>() : null;
            return true;
        }

        bool LookForPlayer()
        {
            Vector3 feet = _playerBody.center + Vector3.down * (_playerBody.height * 0.5f);
            Vector3 side = Vector3.Cross(Vector3.up, _player.transform.position - eyes.position).normalized;
            bool seen = false;
            for (int i = 0; i < BodyPoints.Length; i++)
            {
                Vector3 point = _player.transform.TransformPoint(feet + Vector3.up * (_playerBody.height * BodyPoints[i].y))
                    + side * BodyPoints[i].x;
                _bodyPoints[i] = _playerLean != null ? _playerLean.LeanPoint(point) : point;
                _pointSeen[i] = CanSee(_bodyPoints[i]);
                seen |= _pointSeen[i];
            }
            return seen;
        }

        /// <summary>Vrai si le point est à portée, dans le cône ou tout près, et qu'aucun obstacle ne le masque.</summary>
        public bool CanSee(Vector3 point)
        {
            Vector3 toPoint = point - eyes.position;
            return toPoint.sqrMagnitude <= config.viewDistance * config.viewDistance
                && (toPoint.sqrMagnitude <= config.closeDistance * config.closeDistance
                    || Vector3.Angle(eyes.forward, toPoint) <= config.viewAngle * 0.5f)
                && !IsBlocked(eyes.position, toPoint.normalized, toPoint.magnitude);
        }

        bool IsBlocked(Vector3 origin, Vector3 direction, float distance) =>
            distance > 0f && gameObject.scene.GetPhysicsScene().Raycast(origin, direction, distance, config.occluders,
                QueryTriggerInteraction.Ignore);

        /// <summary>Secondes en vue nécessaires pour détecter le joueur dans son éclairage actuel.</summary>
        float DetectionTime()
        {
            PlayerLight = Mathf.InverseLerp(config.darkLevel, config.litLevel, BrightnessAt(_bodyPoints[ChestIndex]));
            return _flashlight != null && _flashlight.IsOn
                ? config.flashlightDetectionTime
                : Mathf.Lerp(config.darkDetectionTime, config.litDetectionTime, PlayerLight);
        }

        /// <summary>Luminosité perçue (gamma) en un point : ambiance et lumières de la scène, sans la lampe du joueur.</summary>
        float BrightnessAt(Vector3 point)
        {
            if (_lights == null || Time.time >= _nextLightRefresh)
            {
                _lights = FindObjectsByType<Light>();
                _nextLightRefresh = Time.time + LightRefreshInterval;
            }

            LightProbes.GetInterpolatedProbe(point, null, out SphericalHarmonicsL2 ambient);
            float sum = Mathf.Max(0f, new Color(ambient[0, 0], ambient[1, 0], ambient[2, 0]).grayscale);
            foreach (Light source in _lights)
                if (source != null && source.isActiveAndEnabled && source != _flashlightLight)
                    sum += LightAt(source, point);
            return Mathf.Clamp01(Mathf.LinearToGammaSpace(sum));
        }

        /// <summary>Éclairement linéaire d'une lumière en un point, atténuée comme dans URP ; ombre si elle en projette.</summary>
        float LightAt(Light source, Vector3 point)
        {
            // Entièrement cuite : déjà dans les light probes.
            LightBakingOutput baking = source.bakingOutput;
            if (baking.isBaked && baking.lightmapBakeType == LightmapBakeType.Baked) return 0f;

            float amount = source.color.linear.grayscale * source.intensity;
            Vector3 toLight;
            float shadowDistance;
            if (source.type == LightType.Directional)
            {
                toLight = -source.transform.forward;
                shadowDistance = SunDistance;
            }
            else if (source.type is LightType.Point or LightType.Spot)
            {
                toLight = source.transform.position - point;
                float distance = toLight.magnitude;
                if (distance >= source.range) return 0f;
                toLight = distance > 1e-4f ? toLight / distance : Vector3.up;
                float edge = Mathf.Pow(distance / source.range, 4f);
                amount *= (1f - edge) * (1f - edge) / Mathf.Max(distance * distance, 0.01f);
                if (source.type == LightType.Spot)
                {
                    float cosOuter = Mathf.Cos(source.spotAngle * 0.5f * Mathf.Deg2Rad);
                    float cosInner = Mathf.Cos(source.innerSpotAngle * 0.5f * Mathf.Deg2Rad);
                    float cone = Mathf.InverseLerp(cosOuter, Mathf.Max(cosInner, cosOuter + 1e-3f),
                        Vector3.Dot(source.transform.forward, -toLight));
                    amount *= cone * cone;
                }
                shadowDistance = distance - LightSourceMargin;
            }
            else return 0f;

            if (amount <= 0f) return 0f;
            return source.shadows != LightShadows.None && IsBlocked(point, toLight, shadowDistance) ? 0f : amount;
        }

#if UNITY_EDITOR
        const int GizmoRays = 48;

        /// <summary>
        /// Champ de vision réel, coupé par les obstacles, dans le plan horizontal et le plan vertical du regard (gris :
        /// rien, jaune : joueur remarqué, rouge : détecté) ; vers le joueur, trait vert si le point est vu, rouge sinon ;
        /// sphère sur la dernière position vue ; trait et sphère cyan (magenta : coup de feu) sur le dernier bruit entendu.
        /// </summary>
        void OnDrawGizmos()
        {
            if (config == null || eyes == null || !isActiveAndEnabled) return;

            Color color = HasDetectedPlayer ? Color.red : Color.Lerp(Color.gray, Color.yellow, Awareness * 4f);
            DrawFan(eyes.up, color, true);
            DrawFan(eyes.right, color, false);
            UnityEditor.Handles.color = color;
            UnityEditor.Handles.DrawWireDisc(eyes.position, Vector3.up, config.closeDistance);
            if (!Application.isPlaying) return;

            if (_player != null)
            {
                for (int i = 0; i < _bodyPoints.Length; i++)
                {
                    Gizmos.color = _pointSeen[i] ? Color.green : new Color(1f, 0f, 0f, 0.35f);
                    Gizmos.DrawLine(eyes.position, _bodyPoints[i]);
                    Gizmos.DrawWireSphere(_bodyPoints[i], 0.06f);
                }
            }
            if (LastSeenPosition.HasValue)
            {
                Gizmos.color = color;
                Gizmos.DrawWireSphere(LastSeenPosition.Value, 0.4f);
            }
            if (LastHeardPosition.HasValue)
            {
                Gizmos.color = HeardGunshot ? Color.magenta : Color.cyan;
                Gizmos.DrawLine(eyes.position, LastHeardPosition.Value);
                Gizmos.DrawWireSphere(LastHeardPosition.Value, 0.3f);
            }
            string lamp = _flashlight != null && _flashlight.IsOn ? ", lampe allumée" : "";
            UnityEditor.Handles.Label(eyes.position + Vector3.up * 0.4f, CanSeePlayer
                ? $"Détection {Awareness:P0} (lumière {PlayerLight:P0}{lamp})"
                : $"Détection {Awareness:P0}");
        }

        void DrawFan(Vector3 axis, Color color, bool filled)
        {
            Vector3 origin = eyes.position, previous = origin;
            PhysicsScene physics = gameObject.scene.GetPhysicsScene();
            for (int i = 0; i <= GizmoRays; i++)
            {
                float angle = config.viewAngle * ((float)i / GizmoRays - 0.5f);
                Vector3 direction = Quaternion.AngleAxis(angle, axis) * eyes.forward;
                bool hit = physics.Raycast(origin, direction, out RaycastHit wall, config.viewDistance, config.occluders,
                    QueryTriggerInteraction.Ignore);
                Vector3 end = hit ? wall.point : origin + direction * config.viewDistance;
                Gizmos.color = color;
                Gizmos.DrawLine(previous, end); // le premier et le dernier segment ferment le contour
                if (filled)
                {
                    Gizmos.color = new Color(color.r, color.g, color.b, 0.25f);
                    Gizmos.DrawLine(origin, end);
                }
                previous = end;
            }
            Gizmos.color = color;
            Gizmos.DrawLine(previous, origin);
        }
#endif
    }
}

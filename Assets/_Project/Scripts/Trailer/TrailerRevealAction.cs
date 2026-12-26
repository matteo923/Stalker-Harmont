using Harmont.Combat;
using TMPro;
using UnityEngine;
using UnityEngine.Playables;

namespace Harmont.Trailer
{
    /// <summary>
    /// Révélation du titre. <see cref="ShotArgument"/> : éclair blanc au bord du cadre, étincelles à l'impact sur la
    /// pancarte (<see cref="ShotEffects"/>, sans WeaponController : ni balle, ni dégâts, ni bruit) et lumière rouge du logo.
    /// <see cref="FallArgument"/> : la pancarte sursaute, pivote autour de l'anneau qui tient encore, puis tombe hors champ.
    /// Une chaîne tient chaque anneau : celle de droite casse et part avec la pancarte, celle de gauche reste et se balance.
    /// <see cref="TaglineArgument"/> : affiche l'accroche de <see cref="TrailerSettings"/>, si elle n'est pas vide ;
    /// <see cref="TaglineEndArgument"/> : sa suite, à la place déjà réservée sur la ligne.
    /// Aucune physique : la pose ne dépend que du temps de jeu écoulé, SlowMo compris, donc chaque lecture est identique.
    /// </summary>
    public sealed class TrailerRevealAction : MonoBehaviour, ITrailerAction
    {
        public const string ShotArgument = "shot";
        public const string FallArgument = "fall";
        public const string TaglineArgument = "tagline";
        public const string TaglineEndArgument = "taglineEnd";

        const string TmpSettingsResource = "TMP Settings";
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] TrailerSettings settings;
        [SerializeField] PlayableDirector director;

        [Header("Pancarte")]
        [Tooltip("Repère à l'anneau qui tient, X vers l'autre anneau, Y vers le haut ; la pancarte en est l'enfant.")]
        [SerializeField] Transform hinge;
        [Tooltip("Balancement du début du plan : durée (s de plan), amplitude (degrés), allers-retours.")]
        [SerializeField, Min(0.01f)] float swayDuration = 1.5f;
        [SerializeField] float swayAngle = 7f;
        [SerializeField] float swayCycles = 1.5f;

        [Header("Tir")]
        [SerializeField] ShotEffects effects;
        [SerializeField] Collider signCollider;
        [Tooltip("Origine du tir, hors champ, et point visé sur la pancarte.")]
        [SerializeField] Transform shotOrigin;
        [SerializeField] Transform impactPoint;
        [SerializeField] int sparkSeed = 1986;
        [SerializeField] Light flashLight;
        [Tooltip("Halo additif au bord du cadre.")]
        [SerializeField] Renderer flashGlow;
        [SerializeField, Min(0.01f)] float flashDuration = 0.1f;
        [SerializeField] Light logoLight;

        [Header("Chute (s de jeu)")]
        [SerializeField, Min(0.01f)] float fallDuration = 0.6f;
        [SerializeField, Min(0.01f)] float joltDuration = 0.08f;
        [SerializeField] float joltAngle = 6f;
        [SerializeField] float joltHeight = 0.02f;
        [Tooltip("Instant où l'anneau lâche, et angle atteint alors (degrés).")]
        [SerializeField, Min(0.01f)] float releaseTime = 0.32f;
        [SerializeField] float releaseAngle = 32f;
        [Tooltip("Distance tombée entre cet instant et la fin (m).")]
        [SerializeField, Min(0f)] float dropDistance = 1.5f;
        [SerializeField] ParticleSystem dust;

        [Header("Chaînes")]
        [Tooltip("Chaîne de l'anneau qui tient encore, puis de celui qui lâche au tir.")]
        [SerializeField] TrailerChain heldChain;
        [SerializeField] TrailerChain brokenChain;
        [Tooltip("Vitesse du bout libre (m/s) quand la pancarte lâche, et quand la chaîne casse.")]
        [SerializeField] Vector3 heldRecoil = new Vector3(0.7f, 0f, -0.25f);
        [SerializeField] Vector3 brokenRecoil = new Vector3(-0.8f, 0f, -0.4f);

        [Header("Accroche")]
        [SerializeField] Transform taglineAnchor;
        [SerializeField, Min(0.1f)] float taglineFontSize = 1.7f;
        [SerializeField] float taglineSpacing = 18f;
        [SerializeField] Color taglineColor = new Color(0.8f, 0.78f, 0.74f);

        Vector3 _restPosition;
        float _flashIntensity;
        Color _glowColor;
        MaterialPropertyBlock _glowBlock;
        TextMeshPro _tagline;
        bool _signReleased;
        double _shotTime = -1d, _fallTime = -1d; // temps de jeu du déclenchement (double : même chute à chaque lecture) ; < 0 : pas encore

        void Awake()
        {
            if (settings == null || director == null || hinge == null || effects == null || signCollider == null
                || shotOrigin == null || impactPoint == null || flashLight == null || flashGlow == null
                || logoLight == null || dust == null || taglineAnchor == null || heldChain == null || brokenChain == null)
            {
                Debug.LogError("[TrailerRevealAction] Références manquantes.", this);
                enabled = false;
                return;
            }
            _restPosition = hinge.localPosition;
            _flashIntensity = flashLight.intensity;
            _glowColor = flashGlow.sharedMaterial.GetColor(BaseColorId);
            _glowBlock = new MaterialPropertyBlock();
            logoLight.enabled = false;
            SetFlash(0f);
        }

        public void Trigger(string argument)
        {
            if (!enabled) return;
            switch (argument)
            {
                case ShotArgument: Shoot(); break;
                case FallArgument:
                    _fallTime = Time.timeAsDouble;
                    dust.Play();
                    heldChain.Simulate();
                    brokenChain.Release(true, brokenRecoil);
                    break;
                case TaglineArgument: ShowTagline(); break;
                case TaglineEndArgument:
                    if (_tagline != null) _tagline.maxVisibleCharacters = int.MaxValue;
                    break;
                default:
                    Debug.LogError($"[TrailerRevealAction] Action « {argument} » inconnue.", this);
                    break;
            }
        }

        /// <summary>Après le Director : son temps et les déclenchements sont ceux de l'image en cours.</summary>
        void LateUpdate()
        {
            if (_shotTime >= 0d) SetFlash(1f - (float)(Time.timeAsDouble - _shotTime) / flashDuration);
            if (_fallTime < 0d) ApplySway((float)director.time);
            else ApplyFall((float)(Time.timeAsDouble - _fallTime));
            heldChain.Advance();
            brokenChain.Advance();
        }

        // --- Tir --------------------------------------------------------------------------------------

        void Shoot()
        {
            _shotTime = Time.timeAsDouble;
            logoLight.enabled = true;

            Vector3 origin = shotOrigin.position;
            var ray = new Ray(origin, impactPoint.position - origin);
            Physics.SyncTransforms();
            if (!signCollider.Raycast(ray, out RaycastHit hit, float.PositiveInfinity))
            {
                Debug.LogError("[TrailerRevealAction] Le point d'impact n'est pas sur la pancarte.", this);
                return;
            }
            // Gerbe tirée au hasard par ShotEffects : graine fixe, sans déranger le hasard des autres.
            Random.State state = Random.state;
            Random.InitState(sparkSeed);
            effects.PlayImpact(hit);
            Random.state = state;
        }

        void SetFlash(float strength)
        {
            strength = Mathf.Clamp01(strength);
            bool visible = strength > 0f;
            flashLight.enabled = visible;
            flashGlow.enabled = visible;
            if (!visible) return;
            flashLight.intensity = _flashIntensity * strength;
            _glowBlock.SetColor(BaseColorId, _glowColor * strength);
            flashGlow.SetPropertyBlock(_glowBlock);
        }

        // --- Pancarte ---------------------------------------------------------------------------------

        /// <summary>Balancement d'avant en arrière autour des deux anneaux, amorti jusqu'à l'arrêt.</summary>
        void ApplySway(float time)
        {
            float t = Mathf.Clamp01(time / swayDuration);
            float angle = swayAngle * (1f - t) * (1f - t) * Mathf.Sin(2f * Mathf.PI * swayCycles * t);
            hinge.SetLocalPositionAndRotation(_restPosition, Quaternion.Euler(angle, 0f, 0f));
        }

        /// <summary>
        /// Sursaut, puis pivot accéléré autour de l'anneau ; à <see cref="releaseTime"/> l'anneau lâche : la rotation
        /// garde sa vitesse et la chute accélère depuis l'arrêt.
        /// </summary>
        void ApplyFall(float time)
        {
            if (!_signReleased && time >= releaseTime)
            {
                _signReleased = true;
                heldChain.Release(false, heldRecoil);
            }
            if (time >= fallDuration)
            {
                brokenChain.gameObject.SetActive(false); // hors champ avec la pancarte
                hinge.gameObject.SetActive(false);
                return;
            }

            float jolt = Mathf.Sin(Mathf.PI * Mathf.Clamp01(time / joltDuration));
            float pivotDuration = releaseTime - joltDuration;
            float pivot = Mathf.Max(0f, time - joltDuration) / pivotDuration;
            float angle = pivot < 1f ? releaseAngle * pivot * pivot : releaseAngle * (2f * pivot - 1f);
            float drop = Mathf.Max(0f, time - releaseTime) / (fallDuration - releaseTime);

            hinge.SetLocalPositionAndRotation(
                _restPosition + Vector3.up * (joltHeight * jolt - dropDistance * drop * drop),
                Quaternion.Euler(-joltAngle * jolt, 0f, -angle));
        }

        // --- Accroche ---------------------------------------------------------------------------------

        /// <summary>Texte créé ici, et non dans la scène : sans les ressources de TextMeshPro, il ouvrirait leur importateur.</summary>
        void ShowTagline()
        {
            if (string.IsNullOrWhiteSpace(settings.TaglineText)) return;
            if (Resources.Load<TMP_Settings>(TmpSettingsResource) == null)
            {
                Debug.LogError("[TrailerRevealAction] Accroche impossible : importer Window/TextMeshPro/Import TMP Essential Resources.", this);
                return;
            }

            var text = _tagline = new GameObject("Tagline").AddComponent<TextMeshPro>();
            text.transform.SetParent(taglineAnchor, false);
            text.text = $"{settings.TaglineText} {settings.TaglineEndText}".TrimEnd();
            text.maxVisibleCharacters = settings.TaglineText.Length; // la ligne ne bougera pas à l'arrivée de la suite
            text.characterSpacing = taglineSpacing;
            text.fontSize = taglineFontSize;
            text.color = taglineColor;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
        }
    }
}

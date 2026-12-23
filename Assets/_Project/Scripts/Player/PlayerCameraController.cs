using Harmont.Combat;
using Unity.Cinemachine;
using UnityEngine;

namespace Harmont.Player
{
    /// <summary>
    /// Caméra TPS par-dessus l'épaule : oriente la cible suivie par VCam_Explore (yaw/pitch)
    /// à partir de PlayerInputReader.Look, et applique le cadrage de CameraConfig.
    /// Aim maintenu : bascule sur VCam_Aim (même cible), fondu aimBlendTime via le CinemachineBrain.
    /// ShoulderSwap : inverse le côté des deux caméras (transition shoulderSwapTime) et mémorise le côté.
    /// Penché (<see cref="BodyLean"/>) : la cible se décale avec le buste et la caméra passe du même côté, le temps de l'être.
    /// Recul (<see cref="AddRecoil"/>) : décalage de visée ajouté au yaw/pitch, résorbé progressivement (exponentiel).
    /// </summary>
    public sealed class PlayerCameraController : MonoBehaviour
    {
        [SerializeField] PlayerInputReader input;
        [SerializeField] CameraConfig config;
        [Tooltip("Pivot suivi par la caméra (enfant du joueur, à hauteur d'épaule).")]
        [SerializeField] Transform cameraTarget;
        [Tooltip("VCam_Explore (CinemachineCamera + CinemachineThirdPersonFollow).")]
        [SerializeField] CinemachineCamera exploreCamera;
        [Tooltip("VCam_Aim (CinemachineCamera + CinemachineThirdPersonFollow), active tant que Aim est maintenu.")]
        [SerializeField] CinemachineCamera aimCamera;
        [Tooltip("Brain de la caméra Unity : son fondu par défaut prend la durée aimBlendTime.")]
        [SerializeField] CinemachineBrain brain;
        [Tooltip("Buste penché du joueur.")]
        [SerializeField] BodyLean lean;

        Vector3 _targetRest; // position de la cible dans le repère du joueur, debout
        float _yaw, _pitch;
        CinemachineThirdPersonFollow _exploreFollow, _aimFollow;
        float _side = 1f; // Progression 0 (gauche) → 1 (droite), avant lissage.
        Vector2 _recoil; // Décalage de visée en degrés : x = relèvement (haut), y = latéral (droite).
        float _recoilRecoveryTime = 0.15f;

        public float Yaw => _yaw;
        public bool IsAiming { get; private set; }
        /// <summary>Côté mémorisé (cible de la transition) : true = épaule droite.</summary>
        public bool IsRightShoulder { get; private set; } = true;
        /// <summary>Décalage de recul courant, en degrés : x = relèvement, y = latéral.</summary>
        public Vector2 RecoilOffset => _recoil;

        /// <summary>
        /// Ajoute un recul à la visée : <paramref name="up"/> degrés vers le haut, <paramref name="side"/> degrés vers
        /// la droite ; il revient ensuite vers zéro avec la constante de temps <paramref name="recoveryTime"/> (s).
        /// </summary>
        public void AddRecoil(float up, float side, float recoveryTime)
        {
            _recoil += new Vector2(up, side);
            _recoilRecoveryTime = Mathf.Max(0.01f, recoveryTime);
        }

        void Awake()
        {
            if (input == null || config == null || cameraTarget == null || exploreCamera == null
                || aimCamera == null || brain == null)
            {
                Debug.LogError("[PlayerCameraController] Références manquantes.", this);
                enabled = false;
                return;
            }

            _targetRest = transform.InverseTransformPoint(cameraTarget.position);
            Vector3 euler = cameraTarget.rotation.eulerAngles;
            _yaw = euler.y;
            _pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, euler.x), config.minPitch, config.maxPitch);
            _side = IsRightShoulder ? 1f : 0f;
            _exploreFollow = ApplyRig(exploreCamera, config.distance, config.shoulderOffset, config.fieldOfView);
            _aimFollow = ApplyRig(aimCamera, config.aimDistance, config.aimShoulderOffset, config.aimFieldOfView);
            brain.DefaultBlend = new CinemachineBlendDefinition(
                CinemachineBlendDefinition.Styles.EaseInOut, config.aimBlendTime);
            SetAiming(false);
        }

        void OnEnable()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            if (input != null) input.ShoulderSwapPressed += OnShoulderSwap;
        }

        void OnDisable()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (input != null) input.ShoulderSwapPressed -= OnShoulderSwap;
        }

        /// <summary>Caméra dans le dos du joueur, sans glissement (joueur déplacé d'un coup).</summary>
        public void SnapBehindPlayer()
        {
            if (cameraTarget == null) return;
            _yaw = transform.eulerAngles.y;
            _pitch = 0f;
            _recoil = Vector2.zero;
            cameraTarget.rotation = Quaternion.Euler(0f, _yaw, 0f);
            if (exploreCamera != null) exploreCamera.PreviousStateIsValid = false;
            if (aimCamera != null) aimCamera.PreviousStateIsValid = false;
        }

        void OnShoulderSwap() => IsRightShoulder = !IsRightShoulder;

        void Update()
        {
            Vector2 look = input.Look;
            if (look != Vector2.zero)
            {
                // Souris : delta en pixels déjà proportionnel au temps. Stick : vitesse, donc × deltaTime.
                float scale = input.IsLookFromPointer
                    ? config.mouseSensitivity
                    : config.stickSensitivity * Time.deltaTime;

                _yaw = Mathf.Repeat(_yaw + look.x * scale, 360f);
                float dy = look.y * scale * (config.invertY ? 1f : -1f);
                _pitch = Mathf.Clamp(_pitch + dy, config.minPitch, config.maxPitch);
            }

            _recoil *= Mathf.Exp(-Time.deltaTime / _recoilRecoveryTime);
            if (_recoil.sqrMagnitude < 1e-6f) _recoil = Vector2.zero;
            float pitch = Mathf.Clamp(_pitch - _recoil.x, config.minPitch, config.maxPitch);
            cameraTarget.rotation = Quaternion.Euler(pitch, _yaw + _recoil.y, 0f);
            if (lean != null)
                cameraTarget.position = transform.TransformPoint(_targetRest)
                    + Quaternion.Euler(0f, _yaw, 0f) * Vector3.right * lean.CameraShift;

            bool aiming = input.IsAiming;
            if (aiming != IsAiming) SetAiming(aiming);

            UpdateShoulderSide();
        }

        /// <summary>
        /// Glisse CameraSide des deux caméras vers le côté mémorisé : la visée garde l'épaule choisie. Penché, la caméra
        /// passe du côté où le joueur regarde : de l'autre, l'angle du mur la masquerait.
        /// </summary>
        void UpdateShoulderSide()
        {
            float leaning = lean != null ? lean.Target : 0f;
            bool right = leaning != 0f ? leaning > 0f : IsRightShoulder;
            float target = right ? 1f : 0f;
            if (Mathf.Approximately(_side, target)) return;

            float step = config.shoulderSwapTime > 0f ? Time.deltaTime / config.shoulderSwapTime : 1f;
            _side = Mathf.MoveTowards(_side, target, step);
            float eased = Mathf.SmoothStep(0f, 1f, _side);
            if (_exploreFollow != null) _exploreFollow.CameraSide = eased;
            if (_aimFollow != null) _aimFollow.CameraSide = eased;
        }

        /// <summary>VCam_Aim activée = caméra la plus récente à priorité égale : le brain fond vers elle (et inversement).</summary>
        void SetAiming(bool aiming)
        {
            IsAiming = aiming;
            aimCamera.enabled = aiming;
        }

        CinemachineThirdPersonFollow ApplyRig(CinemachineCamera vcam, float distance, Vector3 shoulderOffset, float fieldOfView)
        {
            LensSettings lens = vcam.Lens;
            lens.FieldOfView = fieldOfView;
            vcam.Lens = lens;
            vcam.Follow = cameraTarget;

            if (!vcam.TryGetComponent(out CinemachineThirdPersonFollow follow))
            {
                Debug.LogError($"[PlayerCameraController] CinemachineThirdPersonFollow absent de {vcam.name}.", vcam);
                return null;
            }

            follow.CameraDistance = distance;
            follow.ShoulderOffset = shoulderOffset;
            follow.VerticalArmLength = 0f;
            follow.CameraSide = _side;

            CinemachineThirdPersonFollow.ObstacleSettings avoid = follow.AvoidObstacles;
            avoid.Enabled = true;
            avoid.CollisionFilter = config.obstacleLayers;
            avoid.CameraRadius = config.cameraRadius;
            follow.AvoidObstacles = avoid;
            return follow;
        }
    }
}

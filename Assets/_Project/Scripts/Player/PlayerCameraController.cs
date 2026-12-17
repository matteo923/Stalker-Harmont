using Unity.Cinemachine;
using UnityEngine;

namespace Harmont.Player
{
    /// <summary>
    /// Caméra TPS par-dessus l'épaule : oriente la cible suivie par VCam_Explore (yaw/pitch)
    /// à partir de PlayerInputReader.Look, et applique le cadrage de CameraConfig.
    /// </summary>
    public sealed class PlayerCameraController : MonoBehaviour
    {
        [SerializeField] PlayerInputReader input;
        [SerializeField] CameraConfig config;
        [Tooltip("Pivot suivi par la caméra (enfant du joueur, à hauteur d'épaule).")]
        [SerializeField] Transform cameraTarget;
        [Tooltip("VCam_Explore (CinemachineCamera + CinemachineThirdPersonFollow).")]
        [SerializeField] CinemachineCamera exploreCamera;

        float _yaw, _pitch;

        public float Yaw => _yaw;

        void Awake()
        {
            if (input == null || config == null || cameraTarget == null || exploreCamera == null)
            {
                Debug.LogError("[PlayerCameraController] Références manquantes.", this);
                enabled = false;
                return;
            }

            Vector3 euler = cameraTarget.rotation.eulerAngles;
            _yaw = euler.y;
            _pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, euler.x), config.minPitch, config.maxPitch);
            ApplyExploreRig();
        }

        void OnEnable()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        void OnDisable()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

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

            cameraTarget.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        }

        void ApplyExploreRig()
        {
            LensSettings lens = exploreCamera.Lens;
            lens.FieldOfView = config.fieldOfView;
            exploreCamera.Lens = lens;
            exploreCamera.Follow = cameraTarget;

            if (!exploreCamera.TryGetComponent(out CinemachineThirdPersonFollow follow))
            {
                Debug.LogError("[PlayerCameraController] CinemachineThirdPersonFollow absent de VCam_Explore.", exploreCamera);
                return;
            }

            follow.CameraDistance = config.distance;
            follow.ShoulderOffset = config.shoulderOffset;
            follow.VerticalArmLength = 0f;
            follow.CameraSide = 1f;

            CinemachineThirdPersonFollow.ObstacleSettings avoid = follow.AvoidObstacles;
            avoid.Enabled = true;
            avoid.CollisionFilter = config.obstacleLayers;
            avoid.CameraRadius = config.cameraRadius;
            follow.AvoidObstacles = avoid;
        }
    }
}

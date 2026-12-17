using UnityEngine;

namespace Harmont.Player
{
    /// <summary>Réglages de la caméra d'exploration TPS (sensibilité, limites, cadrage VCam_Explore / VCam_Aim).</summary>
    [CreateAssetMenu(fileName = "CameraConfig", menuName = "Harmont/Player/Camera Config")]
    public sealed class CameraConfig : ScriptableObject
    {
        [Header("Sensibilité")]
        [Tooltip("Degrés par pixel de delta souris (non multiplié par deltaTime).")]
        [Min(0f)] public float mouseSensitivity = 0.1f;
        [Tooltip("Degrés par seconde à déflexion maximale du stick (multiplié par deltaTime).")]
        [Min(0f)] public float stickSensitivity = 180f;
        public bool invertY;

        [Header("Pitch (degrés, positif = vers le bas)")]
        public float minPitch = -35f;
        public float maxPitch = 60f;

        [Header("VCam_Explore")]
        [Min(0f)] public float distance = 2.4f;
        public Vector3 shoulderOffset = new Vector3(0.5f, -0.1f, 0f);
        [Range(1f, 179f)] public float fieldOfView = 55f;

        [Header("VCam_Aim (visée à l'épaule)")]
        [Min(0f)] public float aimDistance = 1.3f;
        public Vector3 aimShoulderOffset = new Vector3(0.6f, 0f, 0f);
        [Range(1f, 179f)] public float aimFieldOfView = 45f;
        [Tooltip("Durée du fondu entre VCam_Explore et VCam_Aim, en secondes.")]
        [Min(0f)] public float aimBlendTime = 0.2f;

        [Header("Changement d'épaule")]
        [Tooltip("Durée de la transition d'une épaule à l'autre (VCam_Explore et VCam_Aim), en secondes.")]
        [Min(0f)] public float shoulderSwapTime = 0.25f;

        [Header("Évitement d'obstacles")]
        [Tooltip("Layers bloquant la caméra (Environment).")]
        public LayerMask obstacleLayers;
        [Min(0f)] public float cameraRadius = 0.2f;
    }
}

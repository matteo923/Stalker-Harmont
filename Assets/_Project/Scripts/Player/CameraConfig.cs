using UnityEngine;

namespace Harmont.Player
{
    /// <summary>Réglages de la caméra d'exploration TPS (sensibilité, limites, cadrage VCam_Explore).</summary>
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

        [Header("Évitement d'obstacles")]
        [Tooltip("Layers bloquant la caméra (Environment).")]
        public LayerMask obstacleLayers;
        [Min(0f)] public float cameraRadius = 0.2f;
    }
}

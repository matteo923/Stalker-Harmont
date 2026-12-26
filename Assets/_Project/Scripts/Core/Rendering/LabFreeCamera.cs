using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Harmont.Core.Rendering
{
    /// <summary>
    /// Caméra libre de mise au point : CinemachineCamera prioritaire qui part de la vue courante quand elle est
    /// activée. Déplacement par les touches de position WASD (ZQSD en AZERTY), touches de position Q et E (A et E en AZERTY) pour
    /// descendre et monter, Maj pour accélérer, clic droit maintenu pour regarder.
    /// Lue directement au clavier et à la souris : les maps d'entrée du joueur sont coupées pendant son usage.
    /// </summary>
    [RequireComponent(typeof(CinemachineCamera))]
    public sealed class LabFreeCamera : MonoBehaviour
    {
        const float MaxPitch = 89f;

        [Tooltip("Vitesse de déplacement, en m/s.")]
        [SerializeField, Min(0.1f)] float speed = 4f;
        [Tooltip("Multiplicateur de vitesse avec Maj.")]
        [SerializeField, Min(1f)] float fastMultiplier = 4f;
        [Tooltip("Sensibilité du regard, en degrés par pixel.")]
        [SerializeField, Min(0.01f)] float lookSensitivity = 0.12f;

        CinemachineCamera _camera;
        float _yaw, _pitch;

        void OnEnable()
        {
            if (_camera == null) _camera = GetComponent<CinemachineCamera>();
            Camera view = Camera.main;
            if (view != null) SetPose(view.transform.position, view.transform.rotation);
            _camera.enabled = true;
        }

        void OnDisable()
        {
            if (_camera != null) _camera.enabled = false;
        }

        /// <summary>Place la caméra (le roulis est ignoré).</summary>
        public void SetPose(Vector3 position, Quaternion rotation)
        {
            Vector3 euler = rotation.eulerAngles;
            _yaw = euler.y;
            _pitch = Mathf.DeltaAngle(0f, euler.x);
            transform.SetPositionAndRotation(position, Quaternion.Euler(_pitch, _yaw, 0f));
        }

        void Update()
        {
            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue() * lookSensitivity;
                _yaw += delta.x;
                _pitch = Mathf.Clamp(_pitch - delta.y, -MaxPitch, MaxPitch);
                transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            var move = new Vector3(
                Axis(keyboard.dKey.isPressed, keyboard.aKey.isPressed),
                Axis(keyboard.eKey.isPressed, keyboard.qKey.isPressed),
                Axis(keyboard.wKey.isPressed, keyboard.sKey.isPressed));
            if (move == Vector3.zero) return;

            float distance = speed * (keyboard.leftShiftKey.isPressed ? fastMultiplier : 1f) * Time.unscaledDeltaTime;
            transform.position += transform.rotation * Vector3.ClampMagnitude(move, 1f) * distance;
        }

        static float Axis(bool positive, bool negative) => (positive ? 1f : 0f) - (negative ? 1f : 0f);
    }
}

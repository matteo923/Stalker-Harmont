using UnityEngine;

namespace Harmont.Combat
{
    /// <summary>
    /// Buste penché à gauche ou à droite pour dépasser d'un angle sans découvrir les jambes ; commun au joueur
    /// (PlayerMotor, touches LeanLeft et LeanRight) et aux PNJ (NPCLocomotion, en sortant d'une couverture). Suit
    /// <see cref="Target"/> en douceur, moins loin si un mur gêne. Le propriétaire de la pose appelle
    /// <see cref="ApplyPose"/> après l'Animator. Penché, une capsule de tir suit le buste : qui voit peut être touché.
    /// </summary>
    public sealed class BodyLean : MonoBehaviour
    {
        /// <summary>Inclinaison (part) à partir de laquelle la capsule du buste reçoit les balles.</summary>
        const float HitboxThreshold = 0.1f;
        const float HeadHeight = 1.65f;
        /// <summary>Part de l'inclinaison prise par le bas du dos, le reste par la poitrine.</summary>
        const float SpineShare = 0.7f;

        [SerializeField] LeanConfig config;
        [Tooltip("Capsule de tir du buste, sur un enfant placé à la taille ; active seulement penché.")]
        [SerializeField] CapsuleCollider hitbox;

        Collider _body;
        Vector3 _facing;
        float _amount, _speed;

        public LeanConfig Config => config;
        /// <summary>Côté voulu : -1 à gauche, 0 debout, 1 à droite.</summary>
        public float Target { get; set; }
        /// <summary>Inclinaison courante, -1 (à gauche) à 1 (à droite).</summary>
        public float Amount => _amount;
        /// <summary>Direction du regard à l'horizontale : le buste s'incline perpendiculairement à elle.</summary>
        public Vector3 Facing
        {
            get => _facing;
            set
            {
                value.y = 0f;
                if (value.sqrMagnitude > 1e-4f) _facing = value.normalized;
            }
        }
        /// <summary>Décalage courant de la caméra (m), positif à droite du regard.</summary>
        public float CameraShift => _amount * config.cameraShift;

        Vector3 Pivot => transform.position + Vector3.up * config.pivotHeight;
        Quaternion Roll(float share) => Quaternion.AngleAxis(-_amount * config.angle * share, _facing);

        void Awake()
        {
            _body = GetComponent<Collider>();
            _facing = transform.forward;
            if (config != null && hitbox != null)
            {
                hitbox.enabled = false;
                hitbox.excludeLayers = ~0; // cible des rayons seulement : ne pousse rien, ne déclenche rien
                return;
            }
            Debug.LogError("[BodyLean] Réglages ou capsule manquants (Build Player, Build NPC Stalker).", this);
            enabled = false;
        }

        void OnDisable()
        {
            Target = _amount = _speed = 0f;
            if (hitbox != null) hitbox.enabled = false;
        }

        void Update()
        {
            if (Time.deltaTime <= 0f) return; // jeu figé
            float target = Mathf.Clamp(Target, -1f, 1f);
            if (target != 0f) target *= FreeShare(Mathf.Sign(target));
            _amount = Mathf.SmoothDamp(_amount, target, ref _speed, config.duration / 3f, Mathf.Infinity, Time.deltaTime);
            if (target == 0f && Mathf.Abs(_amount) < 1e-3f) _amount = _speed = 0f;
            UpdateHitbox();
        }

        /// <summary>Part (0 à 1) de l'inclinaison permise par la place libre de ce côté.</summary>
        float FreeShare(float sign)
        {
            Vector3 side = Vector3.Cross(Vector3.up, _facing) * sign;
            float reach = Mathf.Max(config.cameraShift, 0.01f);
            return gameObject.scene.GetPhysicsScene().SphereCast(transform.position + Vector3.up * HeadHeight,
                config.clearance, side, out RaycastHit hit, reach, config.obstacles, QueryTriggerInteraction.Ignore)
                ? hit.distance / reach
                : 1f;
        }

        void UpdateHitbox()
        {
            bool active = Mathf.Abs(_amount) > HitboxThreshold;
            if (hitbox.enabled != active)
            {
                hitbox.enabled = active;
                // À refaire à chaque activation : Unity l'oublie quand un collider est coupé.
                if (active && _body != null) Physics.IgnoreCollision(_body, hitbox);
            }
            if (active) hitbox.transform.SetPositionAndRotation(Pivot, Roll(1f) * Quaternion.LookRotation(_facing));
        }

        /// <summary>Où se trouve, une fois le buste penché, un point du corps debout.</summary>
        public Vector3 LeanPoint(Vector3 point)
        {
            Vector3 pivot = Pivot;
            return _amount == 0f || point.y <= pivot.y ? point : pivot + Roll(1f) * (point - pivot);
        }

        /// <summary>Incline dos et poitrine, et redresse en partie la tête. À appeler sur la pose de l'Animator.</summary>
        public void ApplyPose(Transform spine, Transform chest, Transform head)
        {
            if (_amount == 0f) return;
            spine.rotation = Roll(SpineShare) * spine.rotation;
            chest.rotation = Roll(1f - SpineShare) * chest.rotation;
            head.rotation = Roll(-config.headLevel) * head.rotation;
        }
    }
}

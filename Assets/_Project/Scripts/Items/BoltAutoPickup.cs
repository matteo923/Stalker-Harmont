using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Ramassage au contact : chaque pas physique, tout boulon immobile touchant la capsule du joueur
    /// (élargie de <see cref="BoltConfig.pickupMargin"/>) entre dans la <see cref="BoltPouch"/>, sauf sacoche pleine.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class BoltAutoPickup : MonoBehaviour
    {
        const int MaxHits = 16;

        [SerializeField] BoltPouch pouch;
        [Tooltip("Donne le BoltConfig du pool de la scène.")]
        [SerializeField] BoltThrower thrower;

        readonly Collider[] _hits = new Collider[MaxHits];
        CharacterController _controller;
        int _mask = -1;

        void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (pouch == null) pouch = GetComponent<BoltPouch>();
            if (thrower == null) thrower = GetComponent<BoltThrower>();
        }

        void FixedUpdate()
        {
            BoltConfig config = thrower != null ? thrower.Config : null;
            if (config == null || pouch == null || pouch.IsFull) return;
            if (_mask < 0)
            {
                int layer = LayerMask.NameToLayer(config.layerName);
                if (layer < 0) return;
                _mask = 1 << layer;
            }

            Vector3 center = transform.TransformPoint(_controller.center);
            float radius = _controller.radius + config.pickupMargin;
            float half = Mathf.Max(0f, _controller.height * 0.5f - _controller.radius);
            Vector3 up = transform.up * half;
            int count = Physics.OverlapCapsuleNonAlloc(center - up, center + up, radius, _hits, _mask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count && !pouch.IsFull; i++)
            {
                var bolt = _hits[i].GetComponentInParent<BoltProjectile>();
                if (bolt != null && bolt.CanInteract(gameObject)) bolt.Interact(gameObject);
            }
        }
    }
}

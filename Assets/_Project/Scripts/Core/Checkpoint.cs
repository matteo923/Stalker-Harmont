using Harmont.Player;
using UnityEngine;

namespace Harmont.Core
{
    /// <summary>
    /// Point de contrôle (trigger) : la première entrée du joueur vivant enregistre son état
    /// dans le <see cref="CheckpointSystem"/>. Réapparition sur <see cref="spawnPoint"/>, ou sur ce transform.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public sealed class Checkpoint : MonoBehaviour
    {
        [Tooltip("Point de réapparition (au sol) ; ce transform s'il est vide.")]
        [SerializeField] Transform spawnPoint;
        [Tooltip("Cherché dans la scène s'il est vide.")]
        [SerializeField] CheckpointSystem system;

        public bool IsReached { get; private set; }
        public Vector3 SpawnPosition => (spawnPoint != null ? spawnPoint : transform).position;
        public Quaternion SpawnRotation => (spawnPoint != null ? spawnPoint : transform).rotation;

        void Reset() => GetComponent<Collider>().isTrigger = true;

        void Awake()
        {
            GetComponent<Collider>().isTrigger = true;
            if (system == null) system = FindAnyObjectByType<CheckpointSystem>();
        }

        void OnTriggerEnter(Collider other)
        {
            if (IsReached || system == null) return;
            var health = other.GetComponentInParent<PlayerHealth>();
            if (health == null || health.IsDead) return;

            IsReached = true;
            system.Reach(this);
        }

        void OnDrawGizmos()
        {
            Gizmos.color = IsReached ? Color.green : Color.cyan;
            Gizmos.DrawWireSphere(SpawnPosition, 0.3f);
            Gizmos.DrawRay(SpawnPosition, SpawnRotation * Vector3.forward);
        }
    }
}

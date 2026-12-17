using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Boulon lancé : Rigidbody léger en collision Continuous Dynamic, géré par <see cref="BoltPool"/>.
    /// <see cref="AddExtraAcceleration"/> cumule des accélérations (anomalies) appliquées au prochain pas physique.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class BoltProjectile : MonoBehaviour
    {
        Rigidbody body;
        Vector3 extraAcceleration;

        public Rigidbody Body => body != null ? body : body = GetComponent<Rigidbody>();

        /// <summary>Pool propriétaire (null si le boulon n'en a pas).</summary>
        public BoltPool Pool { get; private set; }

        /// <summary>Instant (Time.time) du dernier lancement.</summary>
        public float LaunchTime { get; private set; }

        /// <summary>Applique les réglages physiques ; appelé par le pool à la création.</summary>
        public void Configure(BoltConfig config, BoltPool pool, PhysicsMaterial material)
        {
            Pool = pool;
            var rb = Body;
            rb.mass = config.mass;
            rb.linearDamping = config.linearDamping;
            rb.angularDamping = config.angularDamping;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            if (TryGetComponent(out Collider col)) col.sharedMaterial = material;
        }

        /// <summary>Place le boulon et lui donne sa vitesse initiale.</summary>
        public void Launch(Vector3 position, Quaternion rotation, Vector3 velocity, Vector3 angularVelocity)
        {
            extraAcceleration = Vector3.zero;
            transform.SetPositionAndRotation(position, rotation);
            var rb = Body;
            rb.position = position;
            rb.rotation = rotation;
            gameObject.SetActive(true);
            rb.linearVelocity = velocity;
            rb.angularVelocity = angularVelocity;
            LaunchTime = Time.time;
        }

        /// <summary>Ajoute une accélération (m/s²) appliquée au prochain pas physique puis remise à zéro.</summary>
        public void AddExtraAcceleration(Vector3 acceleration) => extraAcceleration += acceleration;

        /// <summary>Rend le boulon à son pool (ou le désactive s'il n'en a pas).</summary>
        public void Release()
        {
            if (Pool != null) Pool.Release(this);
            else gameObject.SetActive(false);
        }

        void FixedUpdate()
        {
            if (extraAcceleration == Vector3.zero) return;
            Body.AddForce(extraAcceleration, ForceMode.Acceleration);
            extraAcceleration = Vector3.zero;
        }

        void OnDisable()
        {
            extraAcceleration = Vector3.zero;
        }
    }
}

using Harmont.Core;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Boulon lancé : Rigidbody léger en collision Continuous Dynamic, géré par <see cref="BoltPool"/>.
    /// <see cref="AddExtraAcceleration"/> cumule des accélérations (anomalies) appliquées au prochain pas physique.
    /// Immobile, il se ramasse (<see cref="IInteractable"/>) : +1 dans la <see cref="BoltPouch"/> de l'acteur,
    /// puis retour au pool ; refusé si la sacoche est pleine.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class BoltProjectile : MonoBehaviour, IInteractable
    {
        [SerializeField] string pickupPrompt = "Ramasser le boulon";
        [Tooltip("Vitesse (m/s) sous laquelle le boulon est considéré immobile.")]
        [SerializeField, Min(0f)] float restSpeed = 0.2f;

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

        /// <summary>Vrai si le boulon est actif et (quasi) immobile.</summary>
        public bool IsAtRest => isActiveAndEnabled
            && (Body.IsSleeping() || Body.linearVelocity.sqrMagnitude <= restSpeed * restSpeed);

        public string Prompt => pickupPrompt;

        public bool CanInteract(GameObject interactor)
        {
            if (!IsAtRest) return false;
            var pouch = FindPouch(interactor);
            return pouch != null && !pouch.IsFull;
        }

        /// <summary>Ajoute le boulon à la sacoche de l'acteur puis le rend au pool ; rien si la sacoche est pleine.</summary>
        public void Interact(GameObject interactor)
        {
            if (!IsAtRest) return;
            var pouch = FindPouch(interactor);
            if (pouch == null || pouch.Add(1) <= 0) return;
            Release();
        }

        static BoltPouch FindPouch(GameObject interactor) =>
            interactor != null ? interactor.GetComponentInParent<BoltPouch>() : null;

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

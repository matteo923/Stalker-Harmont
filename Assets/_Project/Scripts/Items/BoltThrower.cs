using System;
using Harmont.Player;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Lancer chargé de boulons : maintenir ThrowBolt charge la vitesse (BoltConfig min → max en chargeDuration),
    /// relâcher lance depuis la main vers le point visé au centre de l'écran. Aim annule la charge
    /// (relâcher ThrowBolt est alors nécessaire avant une nouvelle charge). Chaque lancer consomme un boulon.
    /// </summary>
    public sealed class BoltThrower : MonoBehaviour
    {
        [SerializeField] PlayerInputReader input;
        [SerializeField] BoltPouch pouch;
        [Tooltip("Point de départ des boulons.")]
        [SerializeField] Transform hand;
        [Tooltip("Caméra dont le centre d'écran donne la cible.")]
        [SerializeField] Camera viewCamera;
        [Tooltip("Pool de la scène ; cherché automatiquement si vide.")]
        [SerializeField] BoltPool pool;
        [Tooltip("Layers touchés par le rayon de visée.")]
        [SerializeField] LayerMask aimMask = ~0;

        Collider[] ownColliders;
        bool charging;
        bool blockedUntilRelease;
        float heldTime;

        /// <summary>Boulon lancé et sa vitesse initiale (m/s).</summary>
        public event Action<BoltProjectile, float> Thrown;

        public bool IsCharging => charging;
        /// <summary>Charge entre 0 et 1.</summary>
        public float Charge => Config != null ? Mathf.Clamp01(heldTime / Config.chargeDuration) : 0f;
        /// <summary>Vitesse qu'aurait un lancer maintenant, en m/s.</summary>
        public float CurrentSpeed => Config != null ? Mathf.Lerp(Config.minThrowSpeed, Config.maxThrowSpeed, Charge) : 0f;

        /// <summary>Réglages des boulons du pool de la scène (null sans pool).</summary>
        public BoltConfig Config => ResolvePool() != null ? pool.Config : null;

        void Awake()
        {
            ownColliders = GetComponentsInChildren<Collider>(true);
        }

        void OnEnable()
        {
            if (input != null) input.ThrowBoltReleased += OnThrowReleased;
        }

        void OnDisable()
        {
            if (input != null) input.ThrowBoltReleased -= OnThrowReleased;
            CancelCharge();
            blockedUntilRelease = false;
        }

        void Update()
        {
            if (input == null) return;

            if (!input.IsThrowHeld)
            {
                blockedUntilRelease = false;
                return;
            }

            if (input.IsAiming)
            {
                if (charging) CancelCharge();
                blockedUntilRelease = true;
                return;
            }

            if (blockedUntilRelease) return;

            if (!charging)
            {
                charging = true;
                heldTime = 0f;
                return; // la charge commence à compter à partir de la frame suivante
            }

            heldTime += Time.deltaTime;
        }

        void OnThrowReleased()
        {
            // Un appui et un relâchement dans la même frame donnent un lancer à vitesse minimale.
            if (blockedUntilRelease || input.IsAiming)
            {
                CancelCharge();
                return;
            }
            float speed = CurrentSpeed;
            CancelCharge();
            Throw(speed);
        }

        void CancelCharge()
        {
            charging = false;
            heldTime = 0f;
        }

        void Throw(float speed)
        {
            if (ResolvePool() == null || pool.Config == null || hand == null || viewCamera == null)
            {
                Debug.LogError("[Harmont] BoltThrower : pool configuré, main et caméra requis.", this);
                return;
            }
            if (pouch == null || !pouch.TryConsume()) return;

            TryGetLaunch(speed, out Vector3 start, out Vector3 velocity);
            Vector3 direction = velocity.sqrMagnitude > 0f ? velocity.normalized : hand.forward;
            Quaternion rotation = Quaternion.LookRotation(direction) * Quaternion.Euler(90f, 0f, 0f);
            Vector3 spin = UnityEngine.Random.insideUnitSphere * pool.Config.throwSpin;

            BoltProjectile bolt = pool.Launch(start, rotation, velocity, spin);
            if (bolt == null) return;
            if (bolt.TryGetComponent(out Collider boltCollider))
            {
                foreach (Collider own in ownColliders)
                    if (own != null) Physics.IgnoreCollision(boltCollider, own);
            }
            Thrown?.Invoke(bolt, speed);
        }

        /// <summary>Départ et vitesse initiale d'un lancer à <paramref name="speed"/> m/s ; faux sans pool, main ou caméra.</summary>
        public bool TryGetLaunch(float speed, out Vector3 start, out Vector3 velocity)
        {
            start = velocity = Vector3.zero;
            if (Config == null || hand == null || viewCamera == null) return false;
            start = hand.position;
            velocity = AimDirection(start) * speed;
            return true;
        }

        /// <summary>Direction main → point visé par le centre de l'écran (premier obstacle ou portée max).</summary>
        Vector3 AimDirection(Vector3 start)
        {
            Ray ray = viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            float distance = pool.Config.aimDistance;
            Vector3 target = Physics.Raycast(ray, out RaycastHit hit, distance, aimMask, QueryTriggerInteraction.Ignore)
                ? hit.point
                : ray.GetPoint(distance);

            Vector3 toTarget = target - start;
            return toTarget.sqrMagnitude > 0.01f ? toTarget.normalized : ray.direction;
        }

        BoltPool ResolvePool()
        {
            if (pool == null) pool = FindAnyObjectByType<BoltPool>();
            return pool;
        }
    }
}

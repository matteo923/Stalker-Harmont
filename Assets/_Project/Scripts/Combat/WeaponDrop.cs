using UnityEngine;

namespace Harmont.Combat
{
    /// <summary>Lâche un modèle d'arme : il quitte la main et tombe au sol, sans gêner ni joueur ni PNJ.</summary>
    public static class WeaponDrop
    {
        /// <summary>Masse (kg) de l'arme lâchée.</summary>
        const float Mass = 3.5f;

        public static void Release(Transform model, Vector3 velocity)
        {
            model.SetParent(null, true);
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null) continue;
                var box = filter.gameObject.AddComponent<BoxCollider>();
                box.center = filter.sharedMesh.bounds.center;
                box.size = filter.sharedMesh.bounds.size;
                box.excludeLayers = LayerMask.GetMask("Player", "NPC");
            }
            var body = model.gameObject.AddComponent<Rigidbody>();
            body.mass = Mass;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearVelocity = velocity;
        }

        /// <summary>Remet en main un modèle lâché par <see cref="Release"/>, sans sa physique.</summary>
        public static void Recover(Transform model, Transform hand, Vector3 localPosition, Quaternion localRotation)
        {
            foreach (BoxCollider box in model.GetComponentsInChildren<BoxCollider>())
            {
                box.enabled = false; // la destruction attend la fin de l'image
                Object.Destroy(box);
            }
            if (model.TryGetComponent(out Rigidbody body))
            {
                body.interpolation = RigidbodyInterpolation.None;
                body.isKinematic = true;
                Object.Destroy(body);
            }
            model.SetParent(hand, true);
            model.SetLocalPositionAndRotation(localPosition, localRotation);
        }
    }
}

using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Harmont.Core
{
    /// <summary>
    /// Zone sûre (le bar) : boîte orientée par ce transform. À l'intérieur, le WeaponController du joueur range
    /// l'arme et refuse d'en sortir une ou de tirer, et le VisitorDirector ne fait apparaître aucun Visiteur.
    /// Sans collider : elle ne gêne ni les raycasts ni les interactions.
    /// </summary>
    [NoAutoStaticsCleanup] // Active réinitialisé à la main par ResetStatics
    public sealed class SafeZone : MonoBehaviour
    {
        [Tooltip("Dimensions de la boîte, centrée sur ce transform (mètres).")]
        [SerializeField] Vector3 size = Vector3.one;

        static readonly List<SafeZone> Active = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Active.Clear();

        /// <summary>Vrai si cette position est dans une zone sûre active.</summary>
        public static bool Contains(Vector3 position)
        {
            foreach (SafeZone zone in Active)
                if (zone.Encloses(position)) return true;
            return false;
        }

        void OnEnable() => Active.Add(this);

        void OnDisable() => Active.Remove(this);

        bool Encloses(Vector3 position)
        {
            Vector3 local = transform.InverseTransformPoint(position);
            return Mathf.Abs(local.x) <= size.x * 0.5f
                && Mathf.Abs(local.y) <= size.y * 0.5f
                && Mathf.Abs(local.z) <= size.z * 0.5f;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = Color.green;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.zero, size);
        }
    }
}

using System.Collections.Generic;
using Harmont.Combat;
using UnityEngine;
using UnityEngine.AI;

namespace Harmont.AI
{
    /// <summary>
    /// Endroit où un PNJ debout s'abrite, à poser au sol de la NavMesh, derrière un mur ou un obstacle à hauteur d'homme.
    /// Il ne sert qu'à un PNJ à la fois. Il n'a pas d'orientation : <see cref="Hides"/> dit s'il cache d'un regard donné,
    /// <see cref="TryGetPeek"/> trouve le pas de côté qui découvre une cible.
    /// </summary>
    public sealed class CoverPoint : MonoBehaviour
    {
        /// <summary>Hauteurs (m) du corps à cacher : tibias, buste, tête.</summary>
        static readonly float[] BodyHeights = { 0.3f, 1.2f, 1.75f };
        /// <summary>Demi-largeur (m) du corps à cacher.</summary>
        const float BodyHalfWidth = 0.25f;
        const float PeekStep = 0.2f;
        /// <summary>Pas plus court pour qui se penche : il ne sort que la tête, l'épaule et l'arme.</summary>
        const float LeanPeekStep = 0.12f;

        static readonly List<CoverPoint> s_all = new();

        [Tooltip("Pas de côté maximal (m) pour se découvrir et tirer.")]
        [SerializeField, Min(0.2f)] float peekReach = 2.5f;

        Object _occupant;

        /// <summary>Couvertures actives des scènes chargées.</summary>
        public static IReadOnlyList<CoverPoint> All => s_all;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_all.Clear();

        void OnEnable() => s_all.Add(this);

        void OnDisable()
        {
            s_all.Remove(this);
            _occupant = null;
        }

        /// <summary>Vrai si personne d'autre que <paramref name="user"/> ne l'occupe (un occupant détruit ne compte plus).</summary>
        public bool IsFreeFor(Object user) => isActiveAndEnabled && (_occupant == null || _occupant == user);

        /// <summary>Réserve la couverture ; faux si elle est prise.</summary>
        public bool TryClaim(Object user)
        {
            if (!IsFreeFor(user)) return false;
            _occupant = user;
            return true;
        }

        public void Release(Object user)
        {
            if (_occupant == user) _occupant = null;
        }

        /// <summary>Vrai si un PNJ debout ici est entièrement caché d'un regard placé en <paramref name="eye"/>.</summary>
        public bool Hides(Vector3 eye, LayerMask occluders)
        {
            Vector3 side = SideOf(eye) * BodyHalfWidth;
            foreach (float height in BodyHeights)
            {
                Vector3 body = transform.position + Vector3.up * height;
                if (!IsBlocked(eye, body - side, occluders) || !IsBlocked(eye, body + side, occluders)) return false;
            }
            return true;
        }

        /// <summary>
        /// Plus court pas de côté, sur la NavMesh, d'où la cible est à découvert des yeux (<paramref name="eyeHeight"/>)
        /// comme de l'arme (<paramref name="shotHeight"/>), le buste penché vers elle selon <paramref name="lean"/> (null :
        /// debout). <paramref name="side"/> : 1 si elle est à sa droite face à la cible, -1 à sa gauche.
        /// </summary>
        public bool TryGetPeek(Vector3 target, float eyeHeight, float shotHeight, LayerMask occluders, LeanConfig lean,
            out Vector3 peek, out int side)
        {
            peek = default;
            side = 0;
            if (!NavMesh.SamplePosition(transform.position, out NavMeshHit start, 1f, NavMesh.AllAreas)) return false;
            Vector3 right = SideOf(target);
            float stride = lean != null ? LeanPeekStep : PeekStep;
            for (float step = stride; step <= peekReach + 0.01f; step += stride)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    // Encore dégagé un peu avant : la tête et l'arme ne rasent pas l'angle.
                    Vector3 inner = start.position + right * (sign * (step - stride));
                    Vector3 stand = start.position + right * (sign * step);
                    if (NavMesh.Raycast(start.position, stand, out NavMeshHit edge, NavMesh.AllAreas)) continue;
                    stand.y = edge.position.y;
                    inner.y = stand.y;
                    if (!IsClear(inner, target, eyeHeight, shotHeight, occluders, lean, right * sign)
                        || !IsClear(stand, target, eyeHeight, shotHeight, occluders, lean, right * sign)) continue;
                    peek = stand;
                    side = sign;
                    return true;
                }
            }
            return false;
        }

        bool IsClear(Vector3 feet, Vector3 target, float eyeHeight, float shotHeight, LayerMask occluders, LeanConfig lean,
            Vector3 side) =>
            !IsBlocked(lean != null ? lean.PointAt(feet, eyeHeight, side) : feet + Vector3.up * eyeHeight, target, occluders)
            && !IsBlocked(lean != null ? lean.PointAt(feet, shotHeight, side) : feet + Vector3.up * shotHeight, target, occluders);

        bool IsBlocked(Vector3 from, Vector3 to, LayerMask occluders)
        {
            Vector3 offset = to - from;
            return gameObject.scene.GetPhysicsScene().Raycast(from, offset.normalized, offset.magnitude, occluders,
                QueryTriggerInteraction.Ignore);
        }

        /// <summary>Direction horizontale, perpendiculaire à celle de <paramref name="point"/>.</summary>
        Vector3 SideOf(Vector3 point)
        {
            Vector3 side = Vector3.Cross(Vector3.up, point - transform.position);
            return side.sqrMagnitude > 1e-4f ? side.normalized : transform.right;
        }

#if UNITY_EDITOR
        /// <summary>Silhouette à cacher : bleue si la couverture est libre, orange si elle est prise.</summary>
        void OnDrawGizmos()
        {
            Gizmos.color = _occupant == null ? Color.cyan : new Color(1f, 0.5f, 0f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.9f, new Vector3(2f * BodyHalfWidth, 1.8f, 2f * BodyHalfWidth));
        }

        /// <summary>Pas de côté maximal, dans toutes les directions.</summary>
        void OnDrawGizmosSelected()
        {
            UnityEditor.Handles.color = Color.cyan;
            UnityEditor.Handles.DrawWireDisc(transform.position, Vector3.up, peekReach);
        }
#endif
    }
}

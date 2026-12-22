using UnityEngine;

namespace Harmont.Player
{
    /// <summary>IK analytique à deux os (bras) : poignet sur une cible, coude vers un indice. Sans état.</summary>
    public static class TwoBoneIK
    {
        /// <summary>
        /// Amène <paramref name="hand"/> sur <paramref name="target"/> (au plus près si hors de portée), coude vers
        /// <paramref name="elbowHint"/>, puis lui donne la rotation <paramref name="handRotation"/>. Tout en repère monde.
        /// </summary>
        public static void Solve(Transform upper, Transform lower, Transform hand, Vector3 target, Quaternion handRotation,
            Vector3 elbowHint)
        {
            Vector3 shoulder = upper.position;
            float a = Vector3.Distance(upper.position, lower.position);
            float b = Vector3.Distance(lower.position, hand.position);
            Vector3 toTarget = target - shoulder;
            float distance = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(a - b) + 1e-3f, a + b - 1e-3f);
            Vector3 axis = toTarget.normalized;
            float cos = Mathf.Clamp((a * a + distance * distance - b * b) / (2f * a * distance), -1f, 1f);
            Vector3 bend = Vector3.ProjectOnPlane(elbowHint - shoulder, axis).normalized;
            Vector3 elbow = shoulder + axis * (a * cos) + bend * (a * Mathf.Sqrt(1f - cos * cos));

            upper.rotation = Quaternion.FromToRotation(lower.position - shoulder, elbow - shoulder) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, target - lower.position) * lower.rotation;
            hand.rotation = handRotation;
        }
    }
}

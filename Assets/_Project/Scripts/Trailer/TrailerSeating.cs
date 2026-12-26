using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Harmont.Trailer
{
    /// <summary>
    /// Assoit des personnages du décor (debout en jeu) sur des tabourets, pour ce plan seulement : chacun est posé sur son
    /// siège dès le chargement du décor, puis sa pose est refaite à chaque image après l'Animator. Jambes et bras en IK à
    /// deux os ; le buste garde la respiration de l'Idle.
    /// </summary>
    public sealed class TrailerSeating : MonoBehaviour
    {
        [Serializable]
        public struct Seat
        {
            [Tooltip("Chemin du personnage dans le décor ; son Animator Humanoid est dans ses enfants.")]
            public string character;
            [Tooltip("Centre de l'assise, en monde.")]
            public Vector3 position;
            [Tooltip("Hauteur (monde) de la table ou du comptoir devant lui.")]
            public float surfaceHeight;
            [Tooltip("Main droite sur la cuisse au lieu de la table.")]
            public bool handOnThigh;
        }

        const float HipClearance = 0.1f;        // articulation de la hanche au-dessus de l'assise
        const float AnkleHeight = 0.09f;        // cheville, semelle au sol
        const float FootDrop = 0.38f;           // sous l'assise au plus : sur un siège haut, pieds sur le barreau
        const float FootForward = 0.36f;
        const float FootSide = 0.05f;           // écart ajouté à celui des hanches
        const float HandForward = 0.42f;
        const float HandSide = 0.12f;           // de l'axe du corps
        const float HandClearance = 0.05f;
        const float ThighHandForward = 0.27f;
        const float ThighHandHeight = 0.1f;
        const float PalmRoll = 80f;             // degrés, autour de l'avant-bras
        const float Lean = 7f;                  // degrés, buste vers la table

        [SerializeField] Seat[] seats = Array.Empty<Seat>();

        Animator[] _animators = Array.Empty<Animator>();

        void Awake() => SceneManager.sceneLoaded += OnSceneLoaded;

        void OnDestroy() => SceneManager.sceneLoaded -= OnSceneLoaded;

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene == gameObject.scene) return;
            _animators = new Animator[seats.Length];
            for (int i = 0; i < seats.Length; i++)
            {
                GameObject character = GameObject.Find(seats[i].character);
                Animator animator = character != null ? character.GetComponentInChildren<Animator>() : null;
                if (animator == null || !animator.isHuman)
                {
                    Debug.LogError($"[TrailerSeating] Personnage « {seats[i].character} » absent du décor ou sans Animator Humanoid.", this);
                    continue;
                }
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // la pose part toujours de l'Idle
                character.transform.position = new Vector3(seats[i].position.x, character.transform.position.y, seats[i].position.z);
                _animators[i] = animator;
            }
        }

        void LateUpdate()
        {
            for (int i = 0; i < _animators.Length; i++)
                if (_animators[i] != null) Pose(_animators[i], seats[i]);
        }

        static void Pose(Animator animator, in Seat seat)
        {
            Transform body = animator.transform;
            Vector3 forward = body.forward, right = body.right;

            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            Transform leftLeg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            Transform rightLeg = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            Vector3 pelvis = (leftLeg.position + rightLeg.position) * 0.5f;
            hips.position += seat.position + Vector3.up * HipClearance - pelvis;

            Transform spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            spine.rotation = Quaternion.AngleAxis(Lean, right) * spine.rotation;

            float ankle = Mathf.Max(AnkleHeight, seat.position.y - FootDrop);
            PoseLeg(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, -right, forward, ankle);
            PoseLeg(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, right, forward, ankle);

            Vector3 table = seat.position + forward * HandForward;
            table.y = seat.surfaceHeight + HandClearance;
            PoseArm(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
                table - right * HandSide, -right, forward);
            Vector3 rightHand = seat.handOnThigh
                ? rightLeg.position + forward * ThighHandForward + Vector3.up * ThighHandHeight
                : table + right * HandSide;
            PoseArm(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
                rightHand, right, forward);
        }

        static void PoseLeg(Animator animator, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones end,
            Vector3 side, Vector3 forward, float ankleHeight)
        {
            Transform thigh = animator.GetBoneTransform(upper), foot = animator.GetBoneTransform(end);
            Quaternion sole = foot.rotation; // à plat, comme debout
            Vector3 target = thigh.position + forward * FootForward + side * FootSide;
            target.y = ankleHeight;
            Solve(thigh, animator.GetBoneTransform(lower), foot, target, forward + Vector3.up + side * 0.15f);
            foot.rotation = sole;
        }

        static void PoseArm(Animator animator, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones end,
            Vector3 target, Vector3 side, Vector3 forward)
        {
            Transform forearm = animator.GetBoneTransform(lower), hand = animator.GetBoneTransform(end);
            Solve(animator.GetBoneTransform(upper), forearm, hand, target, Vector3.down + side * 0.6f - forward * 0.4f);
            // Debout, les paumes se font face : on les tourne vers la table.
            float roll = Vector3.Dot(side, animator.transform.right) > 0f ? PalmRoll : -PalmRoll;
            hand.rotation = Quaternion.AngleAxis(roll, hand.position - forearm.position) * hand.rotation;
        }

        /// <summary>IK à deux os : l'extrémité atteint la cible (ou s'en approche), l'articulation plie vers <paramref name="bend"/>.</summary>
        static void Solve(Transform root, Transform joint, Transform end, Vector3 target, Vector3 bend)
        {
            Vector3 origin = root.position, reach = target - origin;
            float first = Vector3.Distance(origin, joint.position), second = Vector3.Distance(joint.position, end.position);
            float distance = Mathf.Clamp(reach.magnitude, Mathf.Abs(first - second) + 0.001f, first + second - 0.001f);
            Vector3 direction = reach.normalized;
            float cos = Mathf.Clamp((first * first + distance * distance - second * second) / (2f * first * distance), -1f, 1f);
            Vector3 middle = origin + direction * (first * cos)
                + Vector3.ProjectOnPlane(bend, direction).normalized * (first * Mathf.Sqrt(1f - cos * cos));
            root.rotation = Quaternion.FromToRotation(joint.position - origin, middle - origin) * root.rotation;
            joint.rotation = Quaternion.FromToRotation(end.position - joint.position, origin + direction * distance - joint.position) * joint.rotation;
        }
    }
}

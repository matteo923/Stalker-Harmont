using UnityEngine;

namespace Harmont.Player
{
    /// <summary>
    /// Pas chassés face à la caméra : les clips de marche de côté tournent le bassin de 60 à 85° et emportent buste,
    /// épaules et tête. Le bassin revient en partie de face, pieds et genoux gardés où le clip les pose (aucun
    /// glissement) ; le buste se redresse et ne suit plus que légèrement le bassin ; la tête regarde le point visé.
    /// Appelé par WeaponAimRig sur la pose de l'Animator, avant le buste penché et les bras.
    /// </summary>
    public sealed class StrafeStance
    {
        readonly Transform _root, _hips, _spine, _chest, _head;
        readonly Transform[] _legs; // cuisse, tibia, pied : gauche puis droite
        readonly Quaternion _hipsRest; // bassin de face, dans le repère du modèle
        readonly Vector3 _headForward; // direction du visage dans l'os de la tête

        /// <summary>Os modifiés en plus du buste et de la tête : à rétablir si l'Animator ne les réécrit pas.</summary>
        public Transform[] LowerBones { get; }

        /// <summary>À créer au réveil, modèle en pose de liaison : bassin et visage droit devant.</summary>
        public StrafeStance(Animator animator)
        {
            _root = animator.transform;
            _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            _spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            _chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            _head = animator.GetBoneTransform(HumanBodyBones.Head);
            _legs = new[]
            {
                animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg), animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg),
                animator.GetBoneTransform(HumanBodyBones.LeftFoot),
                animator.GetBoneTransform(HumanBodyBones.RightUpperLeg), animator.GetBoneTransform(HumanBodyBones.RightLowerLeg),
                animator.GetBoneTransform(HumanBodyBones.RightFoot),
            };
            LowerBones = new[] { _hips, _legs[0], _legs[1], _legs[2], _legs[3], _legs[4], _legs[5] };
            _hipsRest = Quaternion.Inverse(_root.rotation) * _hips.rotation;
            _headForward = _head.InverseTransformDirection(_root.forward);
        }

        /// <param name="gaze">Point regardé ; null : la tête suit seulement le buste.</param>
        /// <param name="pelvisTurn">Part (0 à 1) de la rotation du bassin annulée.</param>
        /// <param name="torsoFollow">Part (0 à 1) de la rotation du bassin que le buste garde.</param>
        public void Apply(float weight, Vector3? gaze, float pelvisTurn, float torsoFollow)
        {
            if (weight <= 0f) return;
            Quaternion rest = _root.rotation * _hipsRest;
            Quaternion hips = _hips.rotation, spine = _spine.rotation, chest = _chest.rotation, head = _head.rotation;
            // Rotation du bassin due au clip, réduite à son lacet.
            Quaternion offset = hips * Quaternion.Inverse(rest);
            Vector3 up = _root.up;
            Vector3 facing = Vector3.ProjectOnPlane(offset * _root.forward, up);
            float yaw = Vector3.SignedAngle(_root.forward, facing, up);

            Quaternion turn = Quaternion.AngleAxis(-yaw * pelvisTurn * weight, up);
            TurnPelvis(turn);

            Quaternion upright = Quaternion.Slerp(Quaternion.identity,
                Quaternion.AngleAxis(yaw * torsoFollow, up) * Quaternion.Inverse(offset), weight);
            // Le dos fait la moitié du chemin entre bassin et poitrine : la torsion se répartit.
            _spine.rotation = Quaternion.Slerp(turn, upright, 0.5f) * spine;
            _chest.rotation = upright * chest;
            _head.rotation = upright * head;
            if (gaze is not Vector3 point) return;
            Vector3 look = point - _head.position;
            if (look.sqrMagnitude < 0.01f) return;
            _head.rotation = Quaternion.Slerp(Quaternion.identity,
                Quaternion.FromToRotation(_head.TransformDirection(_headForward), look), weight) * _head.rotation;
        }

        /// <summary>Tourne le bassin sur place, pieds et genoux laissés où le clip les met.</summary>
        void TurnPelvis(Quaternion turn)
        {
            Vector3 leftKnee = _legs[1].position, leftFoot = _legs[2].position;
            Vector3 rightKnee = _legs[4].position, rightFoot = _legs[5].position;
            Quaternion leftRotation = _legs[2].rotation, rightRotation = _legs[5].rotation;
            Quaternion leftThigh = _legs[0].rotation, rightThigh = _legs[3].rotation;
            _hips.rotation = turn * _hips.rotation;
            _legs[0].rotation = leftThigh;
            _legs[3].rotation = rightThigh;
            TwoBoneIK.Solve(_legs[0], _legs[1], _legs[2], leftFoot, leftRotation, leftKnee);
            TwoBoneIK.Solve(_legs[3], _legs[4], _legs[5], rightFoot, rightRotation, rightKnee);
        }
    }
}

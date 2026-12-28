using Harmont.Combat;
using Harmont.Player;
using UnityEngine;

namespace Harmont.AI
{
    /// <summary>
    /// Fusil visible d'un PNJ, posé sous l'os de la main droite par Build NPC Stalker. Après l'Animator et la torsion du
    /// buste (<see cref="NPCLocomotion"/>) : la main droite tourne pour que l'arme garde son orientation dans les clips
    /// Mixamo et que le canon pointe vers le point visé, la gauche reste sur sa prise. <see cref="PlayShot"/> (flash et son)
    /// et <see cref="PlayImpact"/> ne sont que des effets : les dégâts viennent de l'IA. <see cref="Drop"/> : l'arme tombe au
    /// sol ; <see cref="PickUp"/> la lui rend à une reprise.
    /// </summary>
    [DefaultExecutionOrder(-5)] // après NPCLocomotion
    [RequireComponent(typeof(NPCLocomotion), typeof(ShotEffects))]
    public sealed class NPCWeapon : MonoBehaviour
    {
        /// <summary>Rotation maximale (degrés) du poignet pour aligner le canon.</summary>
        const float MaxWristAngle = 35f;
        /// <summary>Vitesse (m/s) à laquelle l’arme lâchée quitte la main.</summary>
        const float DropSpeed = 1f;
        static readonly int CarryState = Animator.StringToHash(PlayerAnimator.RifleCarryState);

        [SerializeField] Animator animator;
        [SerializeField] WeaponData weapon;
        [Tooltip("Modèle de l'arme, sous l'os de la main droite.")]
        [SerializeField] Transform model;
        [Tooltip("Bout du canon, enfant du modèle.")]
        [SerializeField] Transform muzzle;
        [Tooltip("Son de tir, au bout du canon.")]
        [SerializeField] ShotAudio shotAudio;
        [Tooltip("Douilles éjectées.")]
        [SerializeField] CasingEjector casings;
        [Tooltip("Rotation de la main droite dans les clips Mixamo, écrite par Build NPC Stalker.")]
        [SerializeField] Quaternion clipCorrection = Quaternion.identity;
        [Tooltip("Repère de la main gauche dans l'os, écrit par Build NPC Stalker.")]
        [SerializeField] Quaternion leftHandFrame = Quaternion.identity;

        NPCLocomotion _locomotion;
        ShotEffects _effects;
        int _upperLayer;
        Transform _rightHand, _leftUpper, _leftLower, _leftHand;
        Transform[] _bones;
        Quaternion[] _animated, _written;
        bool _hasWritten;
        Transform _hand; // support et place du modèle, relevés au réveil
        Vector3 _heldPosition;
        Quaternion _heldRotation;

        public Transform Muzzle => muzzle;
        public ShotAudio ShotAudio => shotAudio;

        void Awake()
        {
            _locomotion = GetComponent<NPCLocomotion>();
            _effects = GetComponent<ShotEffects>();
            if (animator == null || weapon == null || model == null || muzzle == null || shotAudio == null || casings == null)
            {
                Debug.LogError("[NPCWeapon] Références manquantes (Tools/Harmont/Build NPC Stalker).", this);
                enabled = false;
                return;
            }
            _hand = model.parent;
            model.GetLocalPositionAndRotation(out _heldPosition, out _heldRotation);
            _upperLayer = animator.GetLayerIndex(PlayerAnimator.UpperBodyLayer);
            _rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            _leftUpper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            _leftLower = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            _leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            _bones = new[] { _rightHand, _leftUpper, _leftLower, _leftHand };
            _animated = new Quaternion[_bones.Length];
            _written = new Quaternion[_bones.Length];
        }

        void OnEnable() => _locomotion.CarriesWeapon = true;

        void OnDisable()
        {
            _locomotion.CarriesWeapon = false;
            _hasWritten = false;
        }

        /// <summary>Flash de bouche, son et douille d'un coup.</summary>
        public void PlayShot()
        {
            if (!isActiveAndEnabled) return;
            _effects.PlayFlash(muzzle, true); // pleine lumière : le brouillard éclairé cacherait le tireur
            shotAudio.Play(weapon);
            casings.Eject(weapon, model);
        }

        /// <summary>Étincelles et marque de la balle au point touché.</summary>
        public void PlayImpact(RaycastHit hit)
        {
            if (isActiveAndEnabled) _effects.PlayImpact(hit);
        }

        /// <summary>Lâche l'arme : elle quitte la main et tombe, sans gêner ni joueur ni PNJ. Sans effet la seconde fois.</summary>
        public void Drop()
        {
            if (!enabled || model == null) return;
            enabled = false;
            WeaponDrop.Release(model, _locomotion.Velocity + transform.right * DropSpeed);
        }

        /// <summary>Reprise : l'arme lâchée revient en main ; sans effet si elle y est.</summary>
        internal void PickUp()
        {
            if (!DroppedPose.HasValue) return;
            WeaponDrop.Recover(model, _hand, _heldPosition, _heldRotation);
            enabled = true;
        }

        /// <summary>Place de l'arme lâchée ; null si elle est encore en main.</summary>
        public Pose? DroppedPose => model != null && model.parent == null ? new Pose(model.position, model.rotation) : null;

        /// <summary>Pose l'arme lâchée à cette place, immobile.</summary>
        public void PlaceDropped(Pose pose)
        {
            if (!DroppedPose.HasValue) return;
            model.SetPositionAndRotation(pose.position, pose.rotation);
            if (!model.TryGetComponent(out Rigidbody body)) return;
            body.position = pose.position;
            body.rotation = pose.rotation;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
        }

        void LateUpdate()
        {
            // Hors champ, l'Animator n'écrit pas les os : repartir de sa dernière pose, sans cumuler.
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_hasWritten && _bones[i].localRotation == _written[i]) _bones[i].localRotation = _animated[i];
                _animated[i] = _bones[i].localRotation;
            }

            float clip = ClipWeight();
            _rightHand.localRotation *= Quaternion.Slerp(Quaternion.identity, clipCorrection, clip);
            Vector3 aim = _locomotion.AimPoint - model.position;
            if (_locomotion.AimWeight > 0f && aim.sqrMagnitude > 0.01f)
            {
                Quaternion align = Quaternion.RotateTowards(Quaternion.identity,
                    Quaternion.FromToRotation(model.forward, aim), MaxWristAngle);
                _rightHand.rotation = Quaternion.Slerp(Quaternion.identity, align, clip * _locomotion.AimWeight)
                    * _rightHand.rotation;
            }
            Quaternion support = model.rotation * weapon.SupportHandRotation * Quaternion.Inverse(leftHandFrame);
            float weight = animator.GetLayerWeight(_upperLayer);
            TwoBoneIK.Solve(_leftUpper, _leftLower, _leftHand,
                Vector3.Lerp(_leftHand.position, model.TransformPoint(weapon.SupportHandPosition), weight),
                Quaternion.Slerp(_leftHand.rotation, support, weight), _leftLower.position);

            for (int i = 0; i < _bones.Length; i++) _written[i] = _bones[i].localRotation;
            _hasWritten = true;
        }

        /// <summary>Part des clips Mixamo dans la pose ; la pose de port est construite avec la prise du modèle.</summary>
        float ClipWeight()
        {
            float weight = IsClip(animator.GetCurrentAnimatorStateInfo(_upperLayer));
            return animator.IsInTransition(_upperLayer)
                ? Mathf.Lerp(weight, IsClip(animator.GetNextAnimatorStateInfo(_upperLayer)),
                    animator.GetAnimatorTransitionInfo(_upperLayer).normalizedTime)
                : weight;
        }

        static float IsClip(AnimatorStateInfo state) => state.shortNameHash == CarryState ? 0f : 1f;
    }
}

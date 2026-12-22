using System.Collections.Generic;
using Harmont.Combat;
using Harmont.Items;
using UnityEngine;

namespace Harmont.Player
{
    /// <summary>
    /// Tenue de l'arme, après l'Animator et la caméra : en visée, le buste se penche et les bras pivotent autour de
    /// l'épaule droite pour que le canon pointe exactement vers le point visé, dessus vers le haut, au pistolet comme
    /// au fusil ; la main gauche reste sur sa prise (WeaponData.SupportHand…) en visée, au tir et au port. Relâché
    /// pendant un rechargement, un lancer ou un coup reçu, où l'animation mène les mains (<see cref="PlayerAnimator"/>) ;
    /// au rechargement, la main gauche change le chargeur (<see cref="MagazineSwap"/>).
    /// En visée ou penché, le buste reste de face dans les pas chassés (<see cref="StrafeStance"/>).
    /// Place aussi la bouche du WeaponController au bout du canon affiché.
    /// </summary>
    [DefaultExecutionOrder(200)] // après PlayerAnimator et le CinemachineBrain
    public sealed class WeaponAimRig : MonoBehaviour
    {
        [SerializeField] PlayerAnimator playerAnimator;
        [SerializeField] PlayerMotorConfig config;
        [SerializeField] Animator animator;
        [SerializeField] WeaponController weapon;
        [SerializeField] WeaponModels models;
        [SerializeField] BoltThrower thrower;
        [SerializeField] MagazineSwap magazineSwap;
        [Tooltip("Buste penché, appliqué avant la visée : les bras et l'arme le suivent.")]
        [SerializeField] BodyLean lean;
        [SerializeField, Tooltip("Repère de la main gauche (avant = doigts, haut = pouce) dans l'os, écrit par Build Player.")]
        Quaternion leftHandFrame = Quaternion.identity;

        Transform _spine, _chest, _head, _rightUpper, _rightLower, _rightHand, _leftUpper, _leftLower, _leftHand;
        Transform[] _bones;
        Quaternion[] _animated, _written;
        bool _hasWritten;
        float _aimWeight, _supportWeight, _stanceWeight, _kick;
        StrafeStance _stance;

        /// <summary>Poids courant de l'alignement du canon vers le point visé.</summary>
        public float AimWeight => _aimWeight;

        void Awake()
        {
            if (playerAnimator == null || config == null || animator == null || weapon == null || models == null || thrower == null || magazineSwap == null)
            {
                Debug.LogError("[WeaponAimRig] Références manquantes (Tools/Harmont/Build Player).", this);
                enabled = false;
                return;
            }
            _spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            _chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            _head = animator.GetBoneTransform(HumanBodyBones.Head);
            _rightUpper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            _rightLower = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            _rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            _leftUpper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            _leftLower = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            _leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            _stance = new StrafeStance(animator);
            var bones = new List<Transform> { _spine, _chest, _head, _rightUpper, _rightLower, _rightHand, _leftUpper, _leftLower, _leftHand };
            bones.AddRange(_stance.LowerBones);
            _bones = bones.ToArray();
            _animated = new Quaternion[_bones.Length];
            _written = new Quaternion[_bones.Length];
        }

        void OnEnable()
        {
            if (weapon != null) weapon.Fired += OnFired;
        }

        void OnFired() => _kick = weapon.Weapon.RecoilKick;

        void OnDisable()
        {
            if (weapon != null) weapon.Fired -= OnFired;
            _aimWeight = _supportWeight = _stanceWeight = _kick = 0f;
            _hasWritten = false;
        }

        void LateUpdate()
        {
            if (playerAnimator.IsDead)
            {
                // Os menés par le ragdoll : ne plus y toucher.
                _aimWeight = _supportWeight = _stanceWeight = _kick = 0f;
                _hasWritten = false;
                magazineSwap.Restore();
                return;
            }
            RestoreAnimatedPose();
            Transform model = models.Current != null ? models.Current.transform : null;
            WeaponHold hold = model != null ? playerAnimator.Hold : WeaponHold.None;
            float step = Time.deltaTime / config.upperBodyBlendTime;
            _aimWeight = Mathf.MoveTowards(_aimWeight, hold == WeaponHold.Aim ? 1f : 0f, step);
            _supportWeight = Mathf.MoveTowards(_supportWeight, hold != WeaponHold.None ? 1f : 0f, step);
            _stanceWeight = Mathf.MoveTowards(_stanceWeight, playerAnimator.FacesView ? 1f : 0f, step);
            if (_kick > 0f)
                _kick *= Mathf.Exp(-Time.deltaTime / Mathf.Max(0.01f, weapon.HasWeapon ? weapon.Weapon.RecoilRecoveryTime : 0.01f));
            for (int i = 0; i < _bones.Length; i++) _animated[i] = _bones[i].localRotation;
            _stance.Apply(Mathf.SmoothStep(0f, 1f, _stanceWeight), thrower.TryGetAimPoint(out Vector3 gaze) ? gaze : (Vector3?)null,
                config.strafePelvisTurn, config.strafeTorsoFollow);
            if (lean != null) lean.ApplyPose(_spine, _chest, _head);
            if (model == null)
            {
                magazineSwap.Restore();
                RememberPose();
                return;
            }

            // Clips Mixamo : la main y tient l'arme autrement ; elle tourne pour que l'arme garde son orientation.
            float clip = playerAnimator.ClipGripWeight;
            if (clip > 0f)
                _rightHand.localRotation *= Quaternion.Slerp(Quaternion.identity, models.CurrentClipCorrection, clip);
            if (_aimWeight > 0f) AimWeapon(model, Mathf.SmoothStep(0f, 1f, _aimWeight));
            if (_supportWeight > 0f) HoldSupport(model, _supportWeight * playerAnimator.UpperBodyWeight);
            ChangeMagazine();
            RememberPose();
            if (weapon.Muzzle != weapon.transform)
                weapon.Muzzle.SetPositionAndRotation(model.TransformPoint(models.CurrentMuzzle), model.rotation);
        }

        void AimWeapon(Transform model, float weight)
        {
            if (!TryGetAimDirection(model.position, out Vector3 direction)) return;
            Transform body = weapon.transform;
            Vector3 right = body.right;
            float pitch = Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) * Mathf.Rad2Deg;

            // Prise de l'arme par rapport à l'épaule, regard à l'horizontale, puis levée de tout l'angle de visée.
            Vector3 fromShoulder = body.TransformVector(weapon.Weapon.AimPosition);
            Vector3 startPosition = model.position;
            Quaternion startRotation = model.rotation;

            // Le buste prend une partie de l'angle, la tête garde son regard (OnAnimatorIK).
            Quaternion head = _head.rotation;
            Quaternion bend = Quaternion.AngleAxis(-pitch * config.aimTorsoShare * 0.5f * weight, right);
            _spine.rotation = bend * _spine.rotation;
            _chest.rotation = bend * _chest.rotation;
            _head.rotation = head;

            Vector3 grip = _rightUpper.position + Quaternion.AngleAxis(-pitch, right) * fromShoulder;
            // Depuis la position finale : le canon passe par le point visé, pas seulement à sa parallèle.
            if (TryGetAimDirection(grip, out Vector3 final)) direction = final;
            grip -= direction * _kick;
            Quaternion rotation = Quaternion.Slerp(startRotation, Quaternion.LookRotation(direction, Vector3.up), weight);
            Vector3 position = Vector3.Lerp(startPosition, grip, weight);

            Quaternion hand = rotation * Quaternion.Inverse(model.localRotation);
            Vector3 wrist = position - hand * Vector3.Scale(model.localPosition, _rightHand.lossyScale);
            TwoBoneIK.Solve(_rightUpper, _rightLower, _rightHand, wrist, hand, _rightLower.position);
        }

        /// <summary>Direction de <paramref name="from"/> vers le point visé ; jamais plus près que aimMinDistance, pour ne pas loucher.</summary>
        bool TryGetAimDirection(Vector3 from, out Vector3 direction)
        {
            direction = Vector3.forward;
            Camera view = weapon.ViewCamera;
            if (view == null) return false;
            Transform eye = view.transform;
            if (!thrower.TryGetAimPoint(out Vector3 point)) point = eye.position + eye.forward * weapon.Weapon.Range;
            float shortfall = config.aimMinDistance - Vector3.Dot(point - from, eye.forward);
            if (shortfall > 0f) point += eye.forward * shortfall;
            direction = (point - from).normalized;
            return true;
        }

        void HoldSupport(Transform model, float weight)
        {
            WeaponData data = weapon.Weapon;
            if (data == null || weight <= 0f) return;
            Vector3 target = model.TransformPoint(data.SupportHandPosition);
            Quaternion rotation = model.rotation * data.SupportHandRotation * Quaternion.Inverse(leftHandFrame);
            TwoBoneIK.Solve(_leftUpper, _leftLower, _leftHand, Vector3.Lerp(_leftHand.position, target, weight),
                Quaternion.Slerp(_leftHand.rotation, rotation, weight), _leftLower.position);
        }

        void ChangeMagazine()
        {
            if (!playerAnimator.TryGetReloadTime(out float time))
            {
                magazineSwap.Restore();
                return;
            }
            if (!magazineSwap.Apply(models.CurrentMagazine, weapon.Weapon.MagazineChange, time, out Vector3 wrist,
                    out Quaternion hand, out float weight)) return;
            weight *= playerAnimator.UpperBodyWeight;
            TwoBoneIK.Solve(_leftUpper, _leftLower, _leftHand, Vector3.Lerp(_leftHand.position, wrist, weight),
                Quaternion.Slerp(_leftHand.rotation, hand * Quaternion.Inverse(leftHandFrame), weight), _leftLower.position);
            magazineSwap.FollowHand(_leftHand.position - wrist);
        }

        /// <summary>L'Animator n'a pas réécrit un os (hors champ, jeu figé) : reprend la pose d'avant la correction, sans la cumuler.</summary>
        void RestoreAnimatedPose()
        {
            if (!_hasWritten) return;
            for (int i = 0; i < _bones.Length; i++)
                if (_bones[i].localRotation == _written[i]) _bones[i].localRotation = _animated[i];
            _hasWritten = false;
        }

        void RememberPose()
        {
            for (int i = 0; i < _bones.Length; i++) _written[i] = _bones[i].localRotation;
            _hasWritten = true;
        }
    }
}

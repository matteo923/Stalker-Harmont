using System;
using System.Collections.Generic;
using Harmont.Core;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Harmont.Combat
{
    /// <summary>Pose figée d'un corps effondré (os dans le repère de leur parent).</summary>
    public sealed class RagdollPose
    {
        public Vector3[] positions;
        public Quaternion[] rotations;
        /// <summary>Faux si le corps tombait encore.</summary>
        public bool settled;
    }

    /// <summary>
    /// Effondrement physique d'un personnage, joueur ou PNJ. <see cref="Collapse"/> remplace l'Animator par des corps
    /// rigides articulés, créés à cet instant dans la pose affichée et avec la vitesse de chaque membre. Les muscles
    /// gardent un reste de tonus qui s'éteint vite : les genoux cèdent, le buste se plie, puis tout devient inerte.
    /// <see cref="StandUp"/> retire la physique et rend le corps à l'Animator. Membres mesurés sur le modèle par Build
    /// Player et Build NPC Stalker (RagdollBuilder).
    /// </summary>
    [DefaultExecutionOrder(300)] // relève la pose finale, après l'Animator, le tir et la visée
    public sealed class Ragdoll : MonoBehaviour
    {
        public enum Shape { Box, CapsuleX, CapsuleY }

        /// <summary>
        /// Membre : collider et axes dans le repère du personnage en pose en T (x droite, y haut, z avant), que
        /// <see cref="frame"/> exprime dans celui de l'os. Angles positifs autour de <see cref="hinge"/> : flexion.
        /// </summary>
        [Serializable]
        public struct Part
        {
            public Transform bone;
            [Tooltip("Indice du membre qui le porte ; -1 : bassin.")]
            public int parent;
            public Quaternion frame;
            public Shape shape;
            public Vector3 center, size;
            public float mass;
            public Vector3 hinge, twist;
            public float minFlex, maxFlex, maxTwist, maxSwing;
            [Tooltip("Raideur du tonus (N·m/rad).")]
            public float tone;
            [Tooltip("Flexion ajoutée quand le membre cède, en part de RagdollConfig.kneeBuckle.")]
            public float buckle;
            public bool leg;
            [Tooltip("Rotule (épaule) : cône autour d’une position de repos, au milieu de la flexion et abaissée de cet angle ; 0 : charnière.")]
            public float ballDrop;
        }

        /// <summary>Indice du buste dans <see cref="Parts"/> (ordre de RagdollBuilder).</summary>
        public const int ChestPart = 2;

        const float MaxStep = 0.01f;            // s, pas de la physique en temps réel
        const float MaxFrame = 0.05f;           // s, image longue : la chute ralentit au lieu de sauter
        const float MinFallDuration = 0.8f;     // s, avant de pouvoir être immobile
        const float MinCutDuration = 1.5f;      // s simulées avant de pouvoir écourter la chute : le corps est au sol
        const float SettleTime = 0.25f;         // s d'immobilité
        const float MaxInheritedSpeed = 8f;     // m/s ; au-delà : téléportation, sans élan
        const float MaxInheritedSpin = 8f;      // rad/s
        const float ShoulderHeight = 1.4f;      // m, d'où part une balle
        const int SolverIterations = 16;
        const float LegFriction = 0.25f;

        [SerializeField] RagdollConfig config;
        [SerializeField] Animator animator;
        [Tooltip("Tous les os du modèle.")]
        [SerializeField] Transform[] skeleton = Array.Empty<Transform>();
        [SerializeField] Part[] parts = Array.Empty<Part>();

        Vector3[] _bindPositions;
        Quaternion[] _bindRotations;
        Vector3[] _lastPositions, _velocities;
        Quaternion[] _lastRotations;
        Vector3[] _spins;
        bool _hasPose;

        Rigidbody[] _bodies;
        ConfigurableJoint[] _joints;
        GameObject[] _colliders;
        float[] _toneDurations;
        SkinnedMeshRenderer[] _skins;
        PhysicsMaterial _legMaterial; // jambes peu adhérentes : les pieds glissent au lieu de rester plantés sous le corps
        bool _realtime, _ownsSimulation;
        SimulationMode _simulationMode;
        float _time, _realTime, _still;

        /// <summary>Vrai de <see cref="Collapse"/> à <see cref="StandUp"/>.</summary>
        public bool IsActive { get; private set; }
        /// <summary>Vrai une fois le corps immobile au sol, ou la durée maximale de chute passée.</summary>
        public bool IsSettled { get; private set; }
        public IReadOnlyList<Part> Parts => parts;
        /// <summary>Corps rigide d'un membre pendant l'effondrement ; null sinon.</summary>
        public Rigidbody BodyOf(int part) => IsActive ? _bodies[part] : null;

        void Awake()
        {
            if (config == null || animator == null || parts.Length == 0)
            {
                Debug.LogError("[Ragdoll] Réglages, Animator ou membres manquants (Build Player, Build NPC Stalker).", this);
                enabled = false;
                return;
            }
            // Au réveil, le modèle est en pose en T : référence des angles des articulations.
            _bindPositions = Array.ConvertAll(skeleton, b => b.localPosition);
            _bindRotations = Array.ConvertAll(skeleton, b => b.localRotation);
            _lastPositions = new Vector3[parts.Length];
            _velocities = new Vector3[parts.Length];
            _spins = new Vector3[parts.Length];
            _lastRotations = new Quaternion[parts.Length];
            _bodies = new Rigidbody[parts.Length];
            _joints = new ConfigurableJoint[parts.Length];
            _colliders = new GameObject[parts.Length];
            _toneDurations = new float[parts.Length];
            _legMaterial = new PhysicsMaterial("RagdollLeg")
            {
                dynamicFriction = LegFriction, staticFriction = LegFriction, frictionCombine = PhysicsMaterialCombine.Minimum,
            };
            _skins = animator.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        }

        void OnDisable() => ReleaseSimulation();

        void OnDestroy()
        {
            if (_legMaterial != null) Destroy(_legMaterial);
        }

        /// <summary>
        /// Le corps s'effondre. <paramref name="hit"/> : coup mortel, qui le pousse s'il s'agit d'une balle.
        /// <paramref name="realtime"/> : la chute continue quand le jeu est figé (mort du joueur).
        /// </summary>
        public void Collapse(in DamageInfo hit, bool realtime = false)
        {
            if (IsActive || !isActiveAndEnabled) return;
            IsActive = true;
            IsSettled = false;
            _realtime = realtime;
            _time = _realTime = _still = 0f;
            animator.enabled = false;
            foreach (SkinnedMeshRenderer skin in _skins) skin.updateWhenOffscreen = true; // le corps quitte ses limites

            // Articulations créées en pose en T, d'où se mesurent leurs limites, puis retour à la pose affichée.
            var positions = Array.ConvertAll(skeleton, b => b.localPosition);
            var rotations = Array.ConvertAll(skeleton, b => b.localRotation);
            SetPose(_bindPositions, _bindRotations);
            SetNeutralShoulders();
            var bind = new Quaternion[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                CreateBody(i);
                bind[i] = RelativeToParent(i);
            }
            IgnoreNeighbours();
            SetPose(positions, rotations);
            Physics.SyncTransforms();

            float spread = config.variation;
            float left = 1f + Random.Range(-spread, spread), right = 1f + Random.Range(-spread, spread);
            for (int i = 0; i < parts.Length; i++)
            {
                Part part = parts[i];
                _bodies[i].linearVelocity = _velocities[i] * config.inheritedVelocity;
                _bodies[i].angularVelocity = _spins[i] * config.inheritedVelocity;
                if (part.parent < 0) continue;
                float side = part.leg ? animator.transform.InverseTransformPoint(part.bone.position).x < 0f ? left : right : 1f;
                _toneDurations[i] = (part.leg ? config.legToneDuration : config.bodyToneDuration) * side;
                Quaternion target = RelativeToParent(i)
                    * Quaternion.AngleAxis(part.buckle * config.kneeBuckle * side, part.frame * part.hinge);
                _joints[i].targetRotation = JointTarget(_joints[i], target, bind[i]);
            }
            UpdateTone();
            Push(hit);
        }

        /// <summary>Retire la physique et rend le corps à l'Animator, à remettre dans la pose voulue par l'appelant.</summary>
        public void StandUp()
        {
            if (!IsActive) return;
            IsActive = IsSettled = _hasPose = false;
            ReleaseSimulation();
            for (int i = parts.Length - 1; i >= 0; i--) // une articulation part avant les corps qu'elle relie
            {
                if (_joints[i] != null) Destroy(_joints[i]);
                _colliders[i].SetActive(false);
                Destroy(_colliders[i]);
                _bodies[i].isKinematic = true;
                Destroy(_bodies[i]);
            }
            Array.Clear(_velocities, 0, _velocities.Length);
            Array.Clear(_spins, 0, _spins.Length);
            SetPose(_bindPositions, _bindRotations);
            foreach (SkinnedMeshRenderer skin in _skins) skin.updateWhenOffscreen = false;
            animator.enabled = true;
        }

        public RagdollPose CapturePose() => new()
        {
            positions = Array.ConvertAll(skeleton, b => b.localPosition),
            rotations = Array.ConvertAll(skeleton, b => b.localRotation),
            settled = IsSettled,
        };

        /// <summary>Affiche cette pose, d'où partira <see cref="Collapse"/>.</summary>
        public void SetPose(RagdollPose pose) => SetPose(pose.positions, pose.rotations);

        /// <summary>Termine la chute : le corps effondré est inerte, sans reste de tonus.</summary>
        public void Settle()
        {
            if (!IsActive) return;
            _time = Mathf.Max(_time, config.maxFallDuration);
            UpdateTone();
            IsSettled = true;
        }

        /// <summary>Bras de la pose en T ramenés au centre de leur cône de mouvement : vers l’avant et le bas.</summary>
        void SetNeutralShoulders()
        {
            Quaternion body = animator.transform.rotation;
            foreach (Part part in parts)
            {
                if (part.ballDrop <= 0f) continue;
                Quaternion turn = Quaternion.AngleAxis((part.minFlex + part.maxFlex) * 0.5f, part.hinge)
                    * Quaternion.AngleAxis(part.ballDrop, Vector3.Cross(part.twist, Vector3.down));
                part.bone.rotation = body * turn * Quaternion.Inverse(body) * part.bone.rotation;
            }
        }

        void CreateBody(int index)
        {
            Part part = parts[index];
            var shape = new GameObject("RagdollCollider") { layer = gameObject.layer };
            shape.transform.SetPositionAndRotation(part.bone.position, part.bone.rotation * part.frame);
            shape.transform.SetParent(part.bone, true);
            if (part.shape == Shape.Box)
            {
                var box = shape.AddComponent<BoxCollider>();
                box.center = part.center;
                box.size = part.size;
            }
            else
            {
                var capsule = shape.AddComponent<CapsuleCollider>();
                bool alongX = part.shape == Shape.CapsuleX;
                capsule.direction = alongX ? 0 : 1;
                capsule.center = part.center;
                capsule.height = alongX ? part.size.x : part.size.y;
                capsule.radius = part.size.z * 0.5f;
            }
            if (part.leg) shape.GetComponent<Collider>().sharedMaterial = _legMaterial;
            _colliders[index] = shape;

            var body = part.bone.gameObject.AddComponent<Rigidbody>();
            body.mass = part.mass;
            body.linearDamping = config.linearDamping;
            body.angularDamping = config.angularDamping;
            body.maxDepenetrationVelocity = 1.5f; // membres déjà en contact : se dégagent sans exploser
            body.solverIterations = SolverIterations;
            body.solverVelocityIterations = 4;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.interpolation = _realtime ? RigidbodyInterpolation.None : RigidbodyInterpolation.Interpolate;
            body.excludeLayers = LayerMask.GetMask("Player", "NPC") & ~(1 << gameObject.layer); // un cadavre ne bloque personne
            _bodies[index] = body;
            _joints[index] = null;
            if (part.parent < 0) return;

            var joint = part.bone.gameObject.AddComponent<ConfigurableJoint>();
            bool ball = part.ballDrop > 0f;
            joint.axis = part.frame * (ball ? part.twist : part.hinge);
            joint.secondaryAxis = part.frame * (ball ? part.hinge : part.twist);
            joint.connectedBody = _bodies[part.parent];
            joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
            joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Limited;
            // Limites souples : la pose animée peut les dépasser un peu sans que le corps sursaute.
            var spring = new SoftJointLimitSpring { spring = 40f * part.mass + 150f, damper = 4f * part.mass + 5f };
            joint.angularXLimitSpring = joint.angularYZLimitSpring = spring;
            // Angle de l'articulation : opposé à celui de la rotation de l'os.
            joint.lowAngularXLimit = new SoftJointLimit { limit = ball ? -part.maxTwist : -part.maxFlex };
            joint.highAngularXLimit = new SoftJointLimit { limit = ball ? part.maxTwist : -part.minFlex };
            joint.angularYLimit = new SoftJointLimit { limit = ball ? (part.maxFlex - part.minFlex) * 0.5f : part.maxTwist };
            joint.angularZLimit = new SoftJointLimit { limit = part.maxSwing };
            joint.rotationDriveMode = RotationDriveMode.Slerp;
            joint.projectionMode = JointProjectionMode.PositionAndRotation;
            joint.projectionDistance = 0.03f;
            joint.projectionAngle = 30f;
            joint.enablePreprocessing = false;
            _joints[index] = joint;
        }

        /// <summary>Membres voisins (deux articulations d'écart au plus) : ils se chevauchent, sans se repousser ; les cuisses, si.</summary>
        void IgnoreNeighbours()
        {
            for (int i = 0; i < parts.Length; i++)
                for (int j = i + 1; j < parts.Length; j++)
                {
                    int a = parts[i].parent, b = parts[j].parent;
                    bool siblings = a == b && !(parts[i].leg && parts[j].leg);
                    bool grandparent = b >= 0 && parts[b].parent == i;
                    if (siblings || grandparent || b == i)
                        Physics.IgnoreCollision(_colliders[i].GetComponent<Collider>(), _colliders[j].GetComponent<Collider>());
                }
        }

        void SetPose(Vector3[] positions, Quaternion[] rotations)
        {
            // Une pose relue d'une sauvegarde peut être plus courte que le squelette : les autres os ne bougent pas.
            int count = Mathf.Min(skeleton.Length, positions.Length, rotations.Length);
            for (int i = 0; i < count; i++)
                skeleton[i].SetLocalPositionAndRotation(positions[i], rotations[i]);
        }

        Quaternion RelativeToParent(int part) => parts[part].parent < 0 ? Quaternion.identity
            : Quaternion.Inverse(parts[parts[part].parent].bone.rotation) * parts[part].bone.rotation;

        /// <summary>Orientation voulue, relative au membre porteur, dans le repère de l'articulation.</summary>
        static Quaternion JointTarget(ConfigurableJoint joint, Quaternion target, Quaternion start)
        {
            Vector3 forward = Vector3.Cross(joint.axis, joint.secondaryAxis).normalized;
            Quaternion space = Quaternion.LookRotation(forward, Vector3.Cross(forward, joint.axis).normalized);
            return Quaternion.Inverse(space) * Quaternion.Inverse(target) * start * space;
        }

        /// <summary>Trajet d’une balle, de son tireur au point touché ; faux pour tout autre coup.</summary>
        public static bool TryGetShotDirection(in DamageInfo hit, out Vector3 direction)
        {
            direction = Vector3.zero;
            if (hit.type != DamageType.Physical || hit.source == null) return false;
            direction = hit.point - (hit.source.transform.position + Vector3.up * ShoulderHeight);
            if (direction.sqrMagnitude < 0.01f) return false;
            direction.Normalize();
            return true;
        }

        /// <summary>Os du membre le plus proche d’un point, physique active ou non.</summary>
        public Transform NearestBone(Vector3 point)
        {
            Transform nearest = transform;
            float best = float.PositiveInfinity;
            foreach (Part part in parts)
            {
                float distance = (part.bone.position + part.bone.rotation * part.frame * part.center - point).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                nearest = part.bone;
            }
            return nearest;
        }

        /// <summary>Balle : pousse le membre touché, le buste pour ce que ce membre ne peut encaisser.</summary>
        void Push(in DamageInfo hit)
        {
            if (config.hitImpulse <= 0f || !TryGetShotDirection(hit, out Vector3 direction)) return;

            int struck = 0;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < parts.Length; i++)
            {
                float distance = (_colliders[i].GetComponent<Collider>().ClosestPoint(hit.point) - hit.point).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                struck = i;
            }
            float taken = Mathf.Min(config.hitImpulse, parts[struck].mass * config.maxHitSpeed);
            _bodies[struck].AddForceAtPosition(direction * taken, hit.point, ForceMode.Impulse);
            float rest = config.hitImpulse - taken;
            for (int i = struck; rest > 0f && parts[i].parent >= 0;)
            {
                i = parts[i].parent;
                float share = Mathf.Min(rest, parts[i].mass * config.maxHitSpeed);
                _bodies[i].AddForce(direction * share, ForceMode.Impulse);
                rest -= share;
            }
        }

        /// <summary>Tonus restant de chaque articulation ; ensuite, seul le frottement reste.</summary>
        void UpdateTone()
        {
            for (int i = 0; i < parts.Length; i++)
            {
                if (_joints[i] == null) continue;
                float left = Mathf.Clamp01(1f - _time / Mathf.Max(0.01f, _toneDurations[i]));
                float spring = parts[i].tone * config.toneStrength * left * left;
                _joints[i].slerpDrive = new JointDrive
                {
                    positionSpring = spring,
                    positionDamper = config.jointDamping * parts[i].tone * 0.01f + spring * 0.08f,
                    maximumForce = float.MaxValue,
                };
            }
        }

        void FixedUpdate()
        {
            if (IsActive) Advance(Time.fixedDeltaTime);
        }

        void Update()
        {
            if (!IsActive || !_realtime) return;
            if (Time.timeScale > 0f || IsSettled)
            {
                ReleaseSimulation();
                return;
            }
            // Jeu figé : la physique ne tourne plus d'elle-même.
            if (!_ownsSimulation)
            {
                _ownsSimulation = true;
                _simulationMode = Physics.simulationMode;
                Physics.simulationMode = SimulationMode.Script;
            }
            _realTime += Time.unscaledDeltaTime; // l’écran de mort, lui, n’attend pas les images longues
            float frame = Mathf.Min(Time.unscaledDeltaTime, MaxFrame);
            int steps = Mathf.Max(1, Mathf.CeilToInt(frame / MaxStep));
            for (int i = 0; i < steps && frame > 0f; i++)
            {
                Advance(frame / steps);
                Physics.Simulate(frame / steps);
            }
        }

        void ReleaseSimulation()
        {
            if (!_ownsSimulation) return;
            _ownsSimulation = false;
            Physics.simulationMode = _simulationMode;
        }

        void Advance(float step)
        {
            if (IsSettled) return;
            _time += step;
            UpdateTone();
            float fastest = 0f;
            foreach (Rigidbody body in _bodies) fastest = Mathf.Max(fastest, body.linearVelocity.magnitude);
            _still = fastest < config.settleSpeed ? _still + step : 0f;
            IsSettled = _time >= MinFallDuration && _still >= SettleTime || _time >= config.maxFallDuration
                || _realTime >= config.maxFallDuration && _time >= MinCutDuration;
        }

        /// <summary>Vitesse de chaque membre, relevée sur la pose affichée.</summary>
        void LateUpdate()
        {
            if (IsActive || Time.deltaTime <= 0f) return;
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i].bone.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
                if (_hasPose)
                {
                    Vector3 velocity = (position - _lastPositions[i]) / Time.deltaTime;
                    _velocities[i] = velocity.sqrMagnitude < MaxInheritedSpeed * MaxInheritedSpeed ? velocity : Vector3.zero;
                    (rotation * Quaternion.Inverse(_lastRotations[i])).ToAngleAxis(out float angle, out Vector3 axis);
                    if (angle > 180f) angle -= 360f;
                    _spins[i] = float.IsFinite(axis.x)
                        ? Vector3.ClampMagnitude(axis * (angle * Mathf.Deg2Rad / Time.deltaTime), MaxInheritedSpin) : Vector3.zero;
                }
                _lastPositions[i] = position;
                _lastRotations[i] = rotation;
            }
            _hasPose = true;
        }
    }
}

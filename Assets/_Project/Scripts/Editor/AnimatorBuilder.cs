using System.Collections.Generic;
using System.Linq;
using Harmont.Player;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Art/Animations/AC_Player.controller : état « Idle » (clip d'idle) et état « Locomotion », un blend
    /// tree 2D Freeform Directional (MoveX, MoveY = vitesse locale en m/s) : pose d'idle fixe au centre, marche et
    /// course dans 4 directions ; transitions sur un seuil de MoveX/MoveY. Les clips Mixamo (Art/Animations/Mixamo, FBX sans skin) sont importés en
    /// Humanoid (avatar propre, bouclés, avancée retirée de la pose : « In Place » ou non) ; chaque clip est
    /// placé à sa vitesse naturelle,
    /// mesurée sur SK_Stalker (vitesse du pied d'appui), pour limiter le glissement des pieds.
    /// Couche « UpperBody » (AvatarMask du haut du corps, passe IK) : poses de visée et de charge, geste Throw dont
    /// l'Animation Event ReleaseBolt lâche le boulon ; clips générés en courbes de muscles Humanoid.
    /// Réexécutable : le controller est vidé puis reconstruit sans changer de GUID.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class AnimatorBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Animator";
        public const string ClipsFolder = "Assets/_Project/Art/Animations/Mixamo";
        public const string ControllerPath = "Assets/_Project/Art/Animations/AC_Player.controller";
        public const string ModelPath = "Assets/_Project/Art/Models/Characters/SK_Stalker.fbx";
        public const string MoveXParameter = "MoveX";
        public const string MoveYParameter = "MoveY";
        public const string MoveSpeedParameter = "MoveSpeed"; // multiplicateur de cadence de Locomotion
        public const string LocomotionState = "Locomotion";
        public const string IdleState = "Idle";
        public const string IdleClip = "Idle";
        const string PoseClip = "Idle_Pose";
        const float MoveThreshold = 0.05f; // m/s, sur MoveX/MoveY amortis
        const float StartBlend = 0.15f;
        const float StopBlend = 0.25f;

        // ---------- Haut du corps (visée, lancer) ----------
        public const string UpperBodyLayer = PlayerAnimator.UpperBodyLayer;
        public const string AimParameter = "Aim";
        public const string ChargeParameter = "Charge";
        public const string ThrowParameter = "Throw";
        public const string AimState = "Aim";
        public const string WindUpState = "WindUp";
        public const string ThrowState = PlayerAnimator.ThrowState;
        public const string ThrowClip = "Throw";
        public const string ReleaseBoltEvent = nameof(AnimatorEventRelay.ReleaseBolt);
        const string AimClip = "Aim_Pose";
        const string WindUpClip = "WindUp_Pose";
        const float PoseLength = 1f;
        const float UpperBlend = 0.12f;
        public const float ThrowLength = 0.75f;
        /// <summary>Instant du lâcher dans le clip Throw (bras passé devant l'épaule), en s.</summary>
        public const float ReleaseTime = 0.26f;

        // Muscles Humanoid modifiés par rapport à la première image de l'idle (valeurs −1 à 1), réglés sur SK_Stalker
        // (main droite mesurée, repère du joueur) : Arm Front-Back 0 = bras devant, 1 = bras en arrière ;
        // Spine/Chest Twist positif = épaule droite en arrière.

        /// <summary>Visée : deux mains devant la poitrine (main droite ≈ (0,17 ; 1,22 ; 0,39) m).</summary>
        static readonly (string muscle, float value)[] AimPose =
        {
            ("Right Shoulder Down-Up", 0f), ("Right Arm Down-Up", -0.1f), ("Right Arm Front-Back", -0.1f),
            ("Right Forearm Stretch", 0f),
            ("Left Arm Down-Up", -0.5f), ("Left Arm Front-Back", -0.1f), ("Left Forearm Stretch", 0f),
        };

        /// <summary>Charge : bras droit armé au-dessus et en arrière de l'épaule, bras gauche tendu vers la cible.</summary>
        static readonly (string muscle, float value)[] WindUpPose =
        {
            ("Spine Twist Left-Right", 0.6f), ("Chest Twist Left-Right", 0.6f), ("Spine Front-Back", -0.2f),
            ("Right Shoulder Down-Up", 0.5f), ("Right Arm Down-Up", 0.9f), ("Right Arm Front-Back", 1f),
            ("Right Forearm Stretch", -0.4f),
            ("Left Arm Down-Up", 0.2f), ("Left Arm Front-Back", 0f), ("Left Forearm Stretch", 0f),
        };

        static readonly (string muscle, float value)[] CockedPose =
        {
            ("Spine Twist Left-Right", 0.7f), ("Chest Twist Left-Right", 0.7f), ("Spine Front-Back", -0.25f),
            ("Right Shoulder Down-Up", 0.6f), ("Right Arm Down-Up", 0.9f), ("Right Arm Front-Back", 1f),
            ("Right Forearm Stretch", -0.7f),
            ("Left Arm Down-Up", 0.2f), ("Left Arm Front-Back", 0f), ("Left Forearm Stretch", 0f),
        };

        /// <summary>Lâcher : main droite devant l'épaule, au point de départ des boulons (≈ (0,27 ; 1,44 ; 0,45) m).</summary>
        static readonly (string muscle, float value)[] ReleasePose =
        {
            ("Spine Twist Left-Right", -0.3f), ("Chest Twist Left-Right", -0.3f), ("Spine Front-Back", 0.25f),
            ("Right Shoulder Down-Up", 0.4f), ("Right Arm Down-Up", 0.3f), ("Right Arm Front-Back", 0f),
            ("Right Forearm Stretch", 0f),
            ("Left Arm Down-Up", -0.6f), ("Left Arm Front-Back", 0.3f), ("Left Forearm Stretch", 0.2f),
        };

        /// <summary>Accompagnement : bras droit descendu devant le corps, en travers.</summary>
        static readonly (string muscle, float value)[] FollowThroughPose =
        {
            ("Spine Twist Left-Right", -0.6f), ("Chest Twist Left-Right", -0.5f), ("Spine Front-Back", 0.4f),
            ("Right Shoulder Down-Up", 0f), ("Right Arm Down-Up", -0.6f), ("Right Arm Front-Back", -0.3f),
            ("Right Forearm Stretch", 0.6f),
            ("Left Arm Down-Up", -0.6f), ("Left Arm Front-Back", 0.6f), ("Left Forearm Stretch", 0.2f),
        };

        /// <summary>Images clés du clip Throw : armé, armé plus loin, lâcher, accompagnement, retour.</summary>
        static readonly (float time, (string muscle, float value)[] pose)[] ThrowKeys =
        {
            (0f, WindUpPose), (0.12f, CockedPose), (ReleaseTime, ReleasePose), (0.45f, FollowThroughPose),
            (ThrowLength, AimPose),
        };

        /// <summary>Clips de déplacement attendus et leur direction locale (x = droite, y = avant).</summary>
        public static readonly (string name, Vector2 direction)[] MoveClips =
        {
            ("Walk_Forward", Vector2.up), ("Walk_Backward", Vector2.down),
            ("Walk_Left", Vector2.left), ("Walk_Right", Vector2.right),
            ("Run_Forward", Vector2.up), ("Run_Backward", Vector2.down),
            ("Run_Left", Vector2.left), ("Run_Right", Vector2.right),
        };

        const float SampleRate = 60f;
        const float StanceHeightTolerance = 0.03f; // pied à moins de 3 cm de son point le plus bas = appui
        const float MinNaturalSpeed = 0.2f;

        public static IEnumerable<string> ExpectedClips => new[] { IdleClip }.Concat(MoveClips.Select(c => c.name));

        public static string ClipPath(string name) => $"{ClipsFolder}/{name}.fbx";

        [MenuItem(MenuPath)]
        public static void Run()
        {
            if (Build() != null)
                Debug.Log($"[Harmont] Build Animator : {ControllerPath} généré.");
        }

        /// <summary>Importe les clips, mesure leurs vitesses et (ré)écrit le controller. Null en cas d'échec.</summary>
        public static AnimatorController Build()
        {
            var missing = ExpectedClips.Where(n => AssetImporter.GetAtPath(ClipPath(n)) == null).ToList();
            if (missing.Count > 0)
            {
                Debug.LogError($"[Harmont] Build Animator : clips absents de {ClipsFolder} : {string.Join(", ", missing)}.");
                return null;
            }

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(ModelPath);
            if (model == null || avatar == null || !avatar.isHuman)
            {
                Debug.LogError($"[Harmont] Build Animator : {ModelPath} absent ou avatar non Humanoid.");
                return null;
            }

            foreach (string name in ExpectedClips)
                ConfigureImporter(name, (ModelImporter)AssetImporter.GetAtPath(ModelPath));

            var clips = new Dictionary<string, AnimationClip>();
            foreach (string name in ExpectedClips)
            {
                AnimationClip clip = LoadClip(name);
                if (clip == null || !clip.isHumanMotion)
                {
                    Debug.LogError($"[Harmont] Build Animator : {ClipPath(name)} sans clip Humanoid.");
                    return null;
                }
                clips[name] = clip;
            }

            var positions = new Dictionary<string, Vector2>();
            foreach ((string name, Vector2 direction) in MoveClips)
            {
                Vector2 velocity = MeasureNaturalVelocity(clips[name], model, avatar);
                float speed = Vector2.Dot(velocity, direction);
                if (speed < MinNaturalSpeed)
                {
                    Debug.LogError($"[Harmont] Build Animator : {name} avance à {speed:0.00} m/s dans sa direction "
                        + $"(vitesse mesurée {velocity}) : clip inadapté.");
                    return null;
                }
                positions[name] = direction * speed;
            }

            var curves = new HashSet<string>(AnimationUtility.GetCurveBindings(clips[IdleClip]).Select(b => b.propertyName));
            var missingMuscles = ThrowKeys.SelectMany(k => k.pose).Concat(AimPose).Select(m => m.muscle)
                .Where(m => !curves.Contains(m)).Distinct().ToList();
            if (missingMuscles.Count > 0)
            {
                Debug.LogError($"[Harmont] Build Animator : muscles absents de {IdleClip} : {string.Join(", ", missingMuscles)}.");
                return null;
            }

            AnimatorController controller = LoadOrCreateController();
            Rebuild(controller, clips, positions);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            Debug.Log("[Harmont] Build Animator : vitesses naturelles (m/s) "
                + string.Join(", ", positions.Select(p => $"{p.Key} {p.Value.magnitude:0.00}")));
            return controller;
        }

        // ---------- Import ----------

        /// <summary>
        /// Humanoid à avatar propre, un clip nommé comme le fichier, bouclé, rotation et hauteur cuites dans la pose,
        /// translation XZ extraite (centre de masse) donc retirée de la pose. Un clip exporté sur
        /// le squelette de SK_Stalker (os aux noms HumanBodyBones) est mappé par nom, comme SK_Stalker
        /// (le mappage automatique omet Chest) ; un clip au rig Mixamo garde le mappage automatique.
        /// </summary>
        static void ConfigureImporter(string name, ModelImporter stalkerImporter)
        {
            string path = ClipPath(name);
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            bool changed = false;
            if (importer.animationType != ModelImporterAnimationType.Human
                || importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.sourceAvatar = null;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                changed = true;
            }
            if (!importer.importAnimation || importer.materialImportMode != ModelImporterMaterialImportMode.None)
            {
                importer.importAnimation = true;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                changed = true;
            }
            if (changed)
                importer.SaveAndReimport();
            ApplyStalkerPose(importer, path, stalkerImporter);

            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips.Length == 0)
                clips = importer.defaultClipAnimations;
            if (clips.Length == 0)
                return;

            ModelImporterClipAnimation clip = clips[0];
            bool clipChanged = clips.Length != 1 || clip.name != name || !clip.loopTime || clip.loopPose
                || !clip.lockRootRotation || !clip.lockRootHeightY || clip.lockRootPositionXZ
                || !clip.keepOriginalOrientation || !clip.keepOriginalPositionY || clip.keepOriginalPositionXZ;
            if (!clipChanged)
                return;

            clip.name = name;
            clip.loopTime = true;
            clip.loopPose = false; // garde les appuis tels quels
            clip.lockRootRotation = true;
            clip.lockRootHeightY = true;
            // Translation XZ extraite du centre de masse, jamais cuite dans la pose : l'avancée d'un clip
            // qui n'est pas « In Place » part dans le root motion, ignoré (PlayerMotor déplace le joueur).
            clip.lockRootPositionXZ = false;
            clip.keepOriginalOrientation = true;
            clip.keepOriginalPositionY = true;
            clip.keepOriginalPositionXZ = false;
            importer.clipAnimations = new[] { clip };
            importer.SaveAndReimport();
        }

        /// <summary>
        /// Clip exporté sur le squelette de SK_Stalker : sa pose de repos est la première image de l'animation et
        /// le nœud d'armature est fusionné dans la racine du fichier. L'avatar reprend donc le mappage et la pose
        /// en T de SK_Stalker (os de mêmes noms), la racine du fichier prenant la place du nœud d'armature.
        /// Réimporte une fois si la description diffère, rien sinon ; sans effet sur un rig Mixamo.
        /// </summary>
        static void ApplyStalkerPose(ModelImporter importer, string path, ModelImporter stalkerImporter)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            HumanDescription stalker = stalkerImporter.humanDescription;
            var names = new HashSet<string>(source.GetComponentsInChildren<Transform>(true).Select(t => t.name));
            if (!names.Contains(nameof(HumanBodyBones.Hips)))
                return;

            // Hiérarchie de SK_Stalker : racine, nœud racine du modèle, armature, puis Hips.
            SkeletonBone[] reference = stalker.skeleton;
            int hipsIndex = System.Array.FindIndex(reference, b => b.name == nameof(HumanBodyBones.Hips));
            if (hipsIndex < 1)
                return;
            SkeletonBone armature = reference[hipsIndex - 1];

            // La racine du fichier (nommée « <nom>(Clone) » dans la description) porte la pose de l'armature.
            var skeleton = new List<SkeletonBone>
            {
                new SkeletonBone
                {
                    name = source.name + "(Clone)", position = armature.position, rotation = armature.rotation,
                    scale = armature.scale,
                },
            };
            // Copie sans le parent enregistré (celui de SK_Stalker) : Unity le reprend de la hiérarchie du fichier.
            skeleton.AddRange(reference.Skip(hipsIndex).Where(b => names.Contains(b.name)).Select(b =>
                new SkeletonBone { name = b.name, position = b.position, rotation = b.rotation, scale = b.scale }));
            HumanBone[] human = stalker.human.Where(b => names.Contains(b.boneName)).ToArray();

            HumanDescription description = importer.humanDescription;
            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(path);
            if (avatar != null && avatar.isValid && avatar.isHuman && SameDescription(description, skeleton, human))
                return;
            description.skeleton = skeleton.ToArray();
            description.human = human;
            importer.humanDescription = description;
            importer.SaveAndReimport();
        }

        static bool SameDescription(HumanDescription description, List<SkeletonBone> skeleton, HumanBone[] human)
        {
            if (description.skeleton.Length != skeleton.Count || description.human.Length != human.Length)
                return false;
            for (int i = 0; i < skeleton.Count; i++)
            {
                SkeletonBone a = description.skeleton[i], b = skeleton[i];
                if (a.name != b.name || Vector3.Distance(a.position, b.position) > 1e-4f
                    || Quaternion.Angle(a.rotation, b.rotation) > 0.01f)
                    return false;
            }
            var current = new HashSet<string>(description.human.Select(h => h.humanName + ">" + h.boneName));
            return human.All(h => current.Contains(h.humanName + ">" + h.boneName));
        }

        public static AnimationClip LoadClip(string name) =>
            AssetDatabase.LoadAllAssetsAtPath(ClipPath(name)).OfType<AnimationClip>()
                .FirstOrDefault(c => !c.name.StartsWith("__preview__"));

        // ---------- Mesure ----------

        /// <summary>
        /// Vitesse au sol (x = droite, y = avant, m/s) du clip joué sur le modèle : déplacement moyen des hanches
        /// moins la vitesse du pied d'appui (pied à moins de 3 cm de son point le plus bas), médiane des deux pieds.
        /// Un clip « In Place » donne la vitesse du sol qui défile sous le pied.
        /// </summary>
        public static Vector2 MeasureNaturalVelocity(AnimationClip clip, GameObject model, Avatar avatar)
        {
            var go = Object.Instantiate(model);
            go.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var animator = go.GetComponent<Animator>();
                if (animator == null)
                    animator = go.AddComponent<Animator>();
                animator.avatar = avatar;
                animator.applyRootMotion = false;
                Transform root = go.transform;
                Transform[] feet = { animator.GetBoneTransform(HumanBodyBones.LeftFoot),
                    animator.GetBoneTransform(HumanBodyBones.RightFoot) };
                Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);

                int frames = Mathf.Max(2, Mathf.RoundToInt(clip.length * SampleRate));
                float dt = clip.length / frames;
                var footPos = new Vector3[2, frames + 1];
                var hipsPos = new Vector3[frames + 1];
                for (int i = 0; i <= frames; i++)
                {
                    root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    clip.SampleAnimation(go, i * dt);
                    for (int f = 0; f < 2; f++)
                        footPos[f, i] = root.InverseTransformPoint(feet[f].position);
                    hipsPos[i] = root.InverseTransformPoint(hips.position);
                }

                Vector3 drift = hipsPos[frames] - hipsPos[0];
                Vector2 bodyVelocity = new Vector2(drift.x, drift.z) / clip.length;

                var stance = new List<Vector2>();
                for (int f = 0; f < 2; f++)
                {
                    float minY = float.MaxValue;
                    for (int i = 0; i <= frames; i++)
                        minY = Mathf.Min(minY, footPos[f, i].y);
                    for (int i = 0; i < frames; i++)
                    {
                        if (footPos[f, i].y > minY + StanceHeightTolerance
                            || footPos[f, i + 1].y > minY + StanceHeightTolerance)
                            continue;
                        Vector3 d = footPos[f, i + 1] - footPos[f, i];
                        stance.Add(new Vector2(d.x, d.z) / dt);
                    }
                }
                if (stance.Count == 0)
                    return bodyVelocity;

                Vector2 footVelocity = new Vector2(Median(stance.Select(v => v.x)), Median(stance.Select(v => v.y)));
                return bodyVelocity - footVelocity;
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        static float Median(IEnumerable<float> values)
        {
            var sorted = values.OrderBy(v => v).ToList();
            int n = sorted.Count;
            return n % 2 == 1 ? sorted[n / 2] : 0.5f * (sorted[n / 2 - 1] + sorted[n / 2]);
        }

        // ---------- Controller ----------

        static AnimatorController LoadOrCreateController()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            return controller != null ? controller : AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        }

        static void Rebuild(AnimatorController controller, Dictionary<string, AnimationClip> clips,
            Dictionary<string, Vector2> positions)
        {
            // Vide le controller (paramètres, couches, blend trees et machines à états en sous-assets).
            foreach (AnimatorControllerParameter p in controller.parameters)
                controller.RemoveParameter(p);
            foreach (Object sub in AssetDatabase.LoadAllAssetsAtPath(ControllerPath))
                if (sub != controller && sub != null)
                    AssetDatabase.RemoveObjectFromAsset(sub);
            controller.layers = new AnimatorControllerLayer[0];
            controller.AddLayer("Base Layer");

            controller.AddParameter(MoveXParameter, AnimatorControllerParameterType.Float);
            controller.AddParameter(MoveYParameter, AnimatorControllerParameterType.Float);
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = MoveSpeedParameter, type = AnimatorControllerParameterType.Float, defaultFloat = 1f,
            });
            AnimatorStateMachine machine = controller.layers[0].stateMachine;

            // Arrêt : l'idle à sa vraie cadence (cycle long), hors du blend tree.
            AnimatorState idle = machine.AddState(IdleState);
            idle.motion = clips[IdleClip];
            idle.writeDefaultValues = true;

            // Déplacement : un blend tree synchronise ses clips sur une durée moyenne pondérée ; l'idle (8 s) y
            // ralentirait la foulée. Son centre est donc une pose fixe de l'idle, d'une durée proche d'un pas.
            float stepLength = MoveClips.Average(c => clips[c.name].length);
            AnimationClip pose = CreatePoseClip(clips[IdleClip], stepLength);
            AssetDatabase.AddObjectToAsset(pose, controller);

            AnimatorState locomotion = controller.CreateBlendTreeInController(LocomotionState, out BlendTree tree, 0);
            tree.name = LocomotionState;
            tree.blendType = BlendTreeType.FreeformDirectional2D;
            tree.blendParameter = MoveXParameter;
            tree.blendParameterY = MoveYParameter;
            tree.useAutomaticThresholds = false;
            tree.AddChild(pose, Vector2.zero);
            foreach ((string name, _) in MoveClips)
                tree.AddChild(clips[name], positions[name]);
            locomotion.writeDefaultValues = true;
            locomotion.iKOnFeet = false;
            locomotion.speedParameter = MoveSpeedParameter; // PlayerAnimator ralentit la marche sous sa vitesse
            locomotion.speedParameterActive = true;
            machine.defaultState = idle;

            // Départ dès qu'une composante dépasse le seuil (une transition par sens = OU) ;
            // retour à l'idle quand les deux sont sous le seuil (conditions cumulées = ET).
            foreach ((string parameter, AnimatorConditionMode mode, float threshold) in new[]
                     {
                         (MoveXParameter, AnimatorConditionMode.Greater, MoveThreshold),
                         (MoveXParameter, AnimatorConditionMode.Less, -MoveThreshold),
                         (MoveYParameter, AnimatorConditionMode.Greater, MoveThreshold),
                         (MoveYParameter, AnimatorConditionMode.Less, -MoveThreshold),
                     })
            {
                AnimatorStateTransition start = idle.AddTransition(locomotion);
                ConfigureTransition(start, StartBlend);
                start.AddCondition(mode, threshold, parameter);
            }
            AnimatorStateTransition stop = locomotion.AddTransition(idle);
            ConfigureTransition(stop, StopBlend);
            stop.AddCondition(AnimatorConditionMode.Less, MoveThreshold, MoveXParameter);
            stop.AddCondition(AnimatorConditionMode.Greater, -MoveThreshold, MoveXParameter);
            stop.AddCondition(AnimatorConditionMode.Less, MoveThreshold, MoveYParameter);
            stop.AddCondition(AnimatorConditionMode.Greater, -MoveThreshold, MoveYParameter);

            AddUpperBodyLayer(controller, clips[IdleClip]);
        }

        /// <summary>
        /// Couche « UpperBody » (Override, poids piloté par PlayerAnimator, passe IK pour l'orientation du buste) :
        /// masque bras, buste et tête ; états Aim (pose de visée, par défaut), WindUp (bras armé pendant la charge)
        /// et Throw (geste, depuis n'importe quel état sur le trigger Throw) dont l'Animation Event ReleaseBolt
        /// lâche le boulon. Les poses sont des courbes de muscles Humanoid générées sur la première image de l'idle.
        /// </summary>
        static void AddUpperBodyLayer(AnimatorController controller, AnimationClip idle)
        {
            controller.AddParameter(AimParameter, AnimatorControllerParameterType.Bool);
            controller.AddParameter(ChargeParameter, AnimatorControllerParameterType.Bool);
            controller.AddParameter(ThrowParameter, AnimatorControllerParameterType.Trigger);

            AvatarMask mask = CreateUpperBodyMask();
            AssetDatabase.AddObjectToAsset(mask, controller);

            AnimationClip aimClip = CreateMuscleClip(idle, AimClip, new[] { (0f, AimPose), (PoseLength, AimPose) }, true);
            AnimationClip windUpClip = CreateMuscleClip(idle, WindUpClip,
                new[] { (0f, WindUpPose), (PoseLength, WindUpPose) }, true);
            AnimationClip throwClip = CreateMuscleClip(idle, ThrowClip, ThrowKeys, false);
            AnimationUtility.SetAnimationEvents(throwClip, new[]
            {
                new AnimationEvent { functionName = ReleaseBoltEvent, time = ReleaseTime },
            });
            foreach (AnimationClip clip in new[] { aimClip, windUpClip, throwClip })
                AssetDatabase.AddObjectToAsset(clip, controller);

            var machine = new AnimatorStateMachine { name = UpperBodyLayer, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(machine, controller);
            controller.AddLayer(new AnimatorControllerLayer
            {
                name = UpperBodyLayer, stateMachine = machine, avatarMask = mask,
                blendingMode = AnimatorLayerBlendingMode.Override, defaultWeight = 0f, iKPass = true,
            });

            AnimatorState aim = machine.AddState(AimState);
            aim.motion = aimClip;
            AnimatorState windUp = machine.AddState(WindUpState);
            windUp.motion = windUpClip;
            AnimatorState throwState = machine.AddState(ThrowState);
            throwState.motion = throwClip;
            foreach (AnimatorState state in new[] { aim, windUp, throwState })
            {
                state.writeDefaultValues = true;
                state.iKOnFeet = false;
            }
            machine.defaultState = aim;

            AnimatorStateTransition toWindUp = aim.AddTransition(windUp);
            ConfigureTransition(toWindUp, UpperBlend);
            toWindUp.AddCondition(AnimatorConditionMode.If, 0f, ChargeParameter);
            AnimatorStateTransition cancel = windUp.AddTransition(aim);
            ConfigureTransition(cancel, UpperBlend);
            cancel.AddCondition(AnimatorConditionMode.IfNot, 0f, ChargeParameter);

            // Any State est évalué avant les transitions de l'état courant : le relâchement (Charge faux et
            // Throw dans la même image) part en geste, pas en retour à la visée.
            AnimatorStateTransition throwIn = machine.AddAnyStateTransition(throwState);
            ConfigureTransition(throwIn, 0.05f);
            throwIn.canTransitionToSelf = false;
            throwIn.AddCondition(AnimatorConditionMode.If, 0f, ThrowParameter);
            AnimatorStateTransition throwOut = throwState.AddTransition(aim);
            throwOut.hasExitTime = true;
            throwOut.exitTime = 1f;
            throwOut.hasFixedDuration = true;
            throwOut.duration = UpperBlend;
        }

        /// <summary>Masque Humanoid du haut du corps : buste, tête, bras et doigts ; jambes et racine exclues.</summary>
        static AvatarMask CreateUpperBodyMask()
        {
            var mask = new AvatarMask { name = "AM_UpperBody" };
            for (var part = AvatarMaskBodyPart.Root; part < AvatarMaskBodyPart.LastBodyPart; part++)
            {
                bool upper = part == AvatarMaskBodyPart.Body || part == AvatarMaskBodyPart.Head
                    || part == AvatarMaskBodyPart.LeftArm || part == AvatarMaskBodyPart.RightArm
                    || part == AvatarMaskBodyPart.LeftFingers || part == AvatarMaskBodyPart.RightFingers
                    || part == AvatarMaskBodyPart.LeftHandIK || part == AvatarMaskBodyPart.RightHandIK;
                mask.SetHumanoidBodyPartActive(part, upper);
            }
            return mask;
        }

        /// <summary>
        /// Clip Humanoid à images clés : chaque courbe de <paramref name="source"/> prend sa valeur de la première
        /// image, sauf les muscles listés par la pose de chaque clé. Tangentes lissées.
        /// </summary>
        static AnimationClip CreateMuscleClip(AnimationClip source, string name,
            (float time, (string muscle, float value)[] pose)[] keys, bool loop)
        {
            var clip = new AnimationClip { name = name, frameRate = source.frameRate };
            EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(source); // muscles vérifiés par Build
            foreach (EditorCurveBinding binding in bindings)
            {
                float rest = AnimationUtility.GetEditorCurve(source, binding).Evaluate(0f);
                var curve = new AnimationCurve(keys.Select(k =>
                {
                    int i = System.Array.FindIndex(k.pose, m => m.muscle == binding.propertyName);
                    return new Keyframe(k.time, i >= 0 ? k.pose[i].value : rest);
                }).ToArray());
                for (int i = 0; i < curve.length; i++)
                    curve.SmoothTangents(i, 0f);
                AnimationUtility.SetEditorCurve(clip, binding, curve);
            }
            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            return clip;
        }

        /// <summary>
        /// Vitesses naturelles (m/s) des marches et des courses lues dans le blend tree de
        /// <paramref name="controller"/> : x = droite, y = gauche, z = avant, w = arrière.
        /// Faux si le controller n'a pas la structure attendue.
        /// </summary>
        public static bool TryReadNaturalSpeeds(AnimatorController controller, out Vector4 walk, out Vector4 run)
        {
            walk = run = Vector4.zero;
            AnimatorState state = controller.layers.Length == 0 ? null : controller.layers[0].stateMachine.states
                .Select(s => s.state).FirstOrDefault(s => s.name == LocomotionState);
            if (!(state?.motion is BlendTree tree))
                return false;
            float Speed(string clip)
            {
                ChildMotion child = tree.children.FirstOrDefault(c => c.motion != null && c.motion.name == clip);
                return child.motion != null ? child.position.magnitude : 0f;
            }
            Vector4 Read(string prefix) => new Vector4(Speed(prefix + "_Right"), Speed(prefix + "_Left"),
                Speed(prefix + "_Forward"), Speed(prefix + "_Backward"));
            walk = Read("Walk");
            run = Read("Run");
            for (int i = 0; i < 4; i++)
                if (walk[i] <= 0f || run[i] <= walk[i])
                    return false;
            return true;
        }

        static void ConfigureTransition(AnimatorStateTransition transition, float duration)
        {
            transition.hasExitTime = false;
            transition.hasFixedDuration = true;
            transition.duration = duration;
            transition.interruptionSource = TransitionInterruptionSource.Destination;
        }

        /// <summary>Clip Humanoid constant : la première image de <paramref name="source"/>, sur <paramref name="length"/> s.</summary>
        static AnimationClip CreatePoseClip(AnimationClip source, float length)
        {
            var pose = new AnimationClip { name = PoseClip, frameRate = source.frameRate };
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(source))
            {
                float value = AnimationUtility.GetEditorCurve(source, binding).Evaluate(0f);
                AnimationUtility.SetEditorCurve(pose, binding, AnimationCurve.Constant(0f, length, value));
            }
            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(pose);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(pose, settings);
            return pose;
        }
    }
}

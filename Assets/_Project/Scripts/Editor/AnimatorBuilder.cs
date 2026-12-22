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
    /// Coup reçu : état « Hit » de la couche UpperBody (trigger Hit, depuis n'importe quel état). Mort : état « Die »
    /// de la couche de base (booléen Dead, depuis n'importe quel état ; Dead faux ramène à l'idle), chute
    /// (effondrement à genoux puis face au sol) générée en muscles et en position du corps (RootT/RootQ) cuites dans la pose.
    /// Armes (couche UpperBody, paramètre entier Weapon = WeaponAnimationSet de l'arme en main) : visée, tir
    /// (trigger Fire) et rechargement (trigger Reload) au pistolet et au fusil, clips Mixamo et rechargement du
    /// pistolet fait dans Blender (gen_anim_pistol_reload.py) ; l'Animation Event ReloadMagazine des rechargements
    /// marque l'arme prête (WeaponController remplit alors le chargeur). Les clips du fusil sont recopiés buste tourné
    /// (torsion du dos et de la poitrine) pour que l'arme, de la main droite vers la main gauche, pointe vers l'avant. Fusil en main sans viser : pose de port
    /// (RifleCarry) en travers de la poitrine, crosse à l'épaule droite, canon vers le bas à gauche, mains placées
    /// sur l'arme comme en visée (IK à deux os puis courbes de muscles Humanoid), à l'arrêt comme en déplacement.
    /// Pistolet en main sans viser : pose de port (PistolCarry) arme levée près de l'épaule droite, canon vers le
    /// haut, main gauche en soutien, construite de la même façon depuis la visée au pistolet.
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
        // (main droite mesurée, repère du joueur) : Arm Front-Back négatif = bras vers l'avant, positif = en arrière ;
        // Arm Twist In-Out positif = rotation externe (avant-bras plié vers le haut) ; Forearm Stretch négatif = coude
        // plié ; Spine/Chest Twist positif = épaule droite en arrière. Lancer par-dessus l'épaule à amplitude humaine :
        // coude à hauteur d'épaule, jamais plus de 0,7 en arrière, l'avant-bras se lève par la rotation du bras.

        /// <summary>Visée : deux mains devant la poitrine (main droite ≈ (0,17 ; 1,22 ; 0,39) m).</summary>
        static readonly (string muscle, float value)[] AimPose =
        {
            ("Right Shoulder Down-Up", 0f), ("Right Arm Down-Up", -0.1f), ("Right Arm Front-Back", -0.1f),
            ("Right Forearm Stretch", 0f),
            ("Left Arm Down-Up", -0.5f), ("Left Arm Front-Back", -0.1f), ("Left Forearm Stretch", 0f),
        };

        /// <summary>
        /// Charge : bras droit levé sur le côté, coude à hauteur d'épaule un peu en arrière, avant-bras dressé, main
        /// au-dessus et derrière l'épaule ; buste tourné (épaule droite en arrière), bras gauche tendu vers la cible.
        /// </summary>
        static readonly (string muscle, float value)[] WindUpPose =
        {
            ("Spine Twist Left-Right", 0.45f), ("Chest Twist Left-Right", 0.45f), ("Spine Front-Back", -0.1f),
            ("Right Shoulder Down-Up", 0.3f), ("Right Arm Down-Up", 0.4f), ("Right Arm Front-Back", 0.65f),
            ("Right Arm Twist In-Out", 0.7f), ("Right Forearm Stretch", -0.45f),
            ("Left Arm Down-Up", 0.15f), ("Left Arm Front-Back", -0.6f), ("Left Forearm Stretch", 0.6f),
        };

        /// <summary>Armé : la même pose poussée un peu plus loin juste avant le départ du bras.</summary>
        static readonly (string muscle, float value)[] CockedPose =
        {
            ("Spine Twist Left-Right", 0.5f), ("Chest Twist Left-Right", 0.5f), ("Spine Front-Back", -0.12f),
            ("Right Shoulder Down-Up", 0.3f), ("Right Arm Down-Up", 0.42f), ("Right Arm Front-Back", 0.7f),
            ("Right Arm Twist In-Out", 0.8f), ("Right Forearm Stretch", -0.55f),
            ("Left Arm Down-Up", 0.1f), ("Left Arm Front-Back", -0.55f), ("Left Forearm Stretch", 0.6f),
        };

        /// <summary>Lâcher : bras droit lancé devant l'épaule, coude presque tendu, au point de départ des boulons (≈ (0,27 ; 1,44 ; 0,45) m).</summary>
        static readonly (string muscle, float value)[] ReleasePose =
        {
            ("Spine Twist Left-Right", -0.1f), ("Chest Twist Left-Right", -0.1f), ("Spine Front-Back", 0.15f),
            ("Right Shoulder Down-Up", 0.3f), ("Right Arm Down-Up", 0.25f), ("Right Arm Front-Back", -0.3f),
            ("Right Arm Twist In-Out", 0.2f), ("Right Forearm Stretch", 0.6f),
            ("Left Arm Down-Up", -0.4f), ("Left Arm Front-Back", 0.1f), ("Left Forearm Stretch", 0.3f),
        };

        /// <summary>Accompagnement : bras droit descendu devant le corps vers la hanche gauche, buste penché.</summary>
        static readonly (string muscle, float value)[] FollowThroughPose =
        {
            ("Spine Twist Left-Right", -0.35f), ("Chest Twist Left-Right", -0.3f), ("Spine Front-Back", 0.3f),
            ("Right Shoulder Down-Up", 0f), ("Right Arm Down-Up", -0.55f), ("Right Arm Front-Back", -0.6f),
            ("Right Arm Twist In-Out", 0f), ("Right Forearm Stretch", 0.8f),
            ("Left Arm Down-Up", -0.6f), ("Left Arm Front-Back", 0.25f), ("Left Forearm Stretch", 0.3f),
        };

        /// <summary>Images clés du clip Throw : armé, armé plus loin, lâcher, accompagnement, retour.</summary>
        static readonly (float time, (string muscle, float value)[] pose)[] ThrowKeys =
        {
            (0f, WindUpPose), (0.12f, CockedPose), (ReleaseTime, ReleasePose), (0.45f, FollowThroughPose),
            (ThrowLength, AimPose),
        };

        // ---------- Coup reçu et mort ----------
        public const string HitParameter = "Hit";
        public const string DeadParameter = "Dead";
        public const string HitState = PlayerAnimator.HitState;
        public const string DieState = PlayerAnimator.DieState;
        public const string HitClip = "Hit";
        public const string DieClip = "Die";
        public const float HitLength = 0.45f;
        const float HitPeak = 0.08f;
        /// <summary>Chute : effondrement à genoux (0 → KneelTime), bascule en avant (→ LandTime), tassement, maintien.</summary>
        const float KneelTime = 0.35f, LandTime = 0.95f, SettleTime = 1.1f;
        public const float DieLength = 1.4f;
        const float DieSampleStep = 0.05f;
        const float KneelHeight = 0.55f;    // m, centre du corps à genoux
        const float KneeHeight = 0.1f;      // m, genoux au sol : pivot de la bascule
        const float LyingHeight = 0.26f;    // m, centre du corps allongé face au sol (masque compris)
        const float FallAngle = 90f;        // degrés, bascule en avant autour des genoux
        const float FallLift = 0.08f;       // m, remontée du pivot en fin de bascule

        /// <summary>Coup reçu : buste et tête rejetés en arrière, épaules remontées, avant-bras pliés.</summary>
        static readonly (string muscle, float value)[] HitPose =
        {
            ("Spine Front-Back", -0.4f), ("Chest Front-Back", -0.35f), ("Spine Twist Left-Right", 0.2f),
            ("Head Nod Down-Up", -0.4f), ("Neck Nod Down-Up", -0.3f),
            ("Left Shoulder Down-Up", 0.4f), ("Right Shoulder Down-Up", 0.4f),
            ("Left Arm Down-Up", -0.4f), ("Right Arm Down-Up", -0.4f),
            ("Left Forearm Stretch", 0.3f), ("Right Forearm Stretch", 0.3f),
        };

        /// <summary>À genoux : cuisses droites, jambes repliées sous le corps, buste et tête tombés en avant.</summary>
        static readonly (string muscle, float value)[] KneelPose =
        {
            ("Left Upper Leg Front-Back", 0.65f), ("Right Upper Leg Front-Back", 0.65f),
            ("Left Lower Leg Stretch", -1f), ("Right Lower Leg Stretch", -1f),
            ("Left Foot Up-Down", -1f), ("Right Foot Up-Down", -1f),
            ("Spine Front-Back", 0.3f), ("Chest Front-Back", 0.2f), ("Head Nod Down-Up", 0.4f),
            ("Left Arm Down-Up", -0.7f), ("Right Arm Down-Up", -0.7f),
            ("Left Forearm Stretch", 0.6f), ("Right Forearm Stretch", 0.6f),
        };

        /// <summary>Allongé face au sol : jambes presque tendues, bras écartés, tête relevée et tournée sur le côté.</summary>
        static readonly (string muscle, float value)[] LyingPose =
        {
            ("Left Upper Leg Front-Back", 0.42f), ("Right Upper Leg Front-Back", 0.45f),
            ("Left Upper Leg In-Out", 0.2f), ("Right Upper Leg In-Out", 0.15f),
            ("Left Lower Leg Stretch", 0.9f), ("Right Lower Leg Stretch", 0.8f),
            ("Left Foot Up-Down", -1f), ("Right Foot Up-Down", -1f),
            ("Spine Front-Back", 0f), ("Chest Front-Back", 0f), ("Head Nod Down-Up", -0.4f),
            ("Head Turn Left-Right", 0.7f),
            ("Left Arm Down-Up", -0.1f), ("Right Arm Down-Up", 0.1f),
            ("Left Arm Front-Back", 0.3f), ("Right Arm Front-Back", 0.5f),
            ("Left Forearm Stretch", 0.5f), ("Right Forearm Stretch", 0.2f),
        };

        // ---------- Armes ----------
        public const string WeaponParameter = "Weapon";   // WeaponAnimationSet de l'arme en main (0 : rangée)
        public const string FireParameter = "Fire";
        public const string ReloadParameter = "Reload";
        public const string PistolAimState = "PistolAim";
        public const string PistolFireState = PlayerAnimator.PistolFireState;
        public const string PistolReloadState = PlayerAnimator.PistolReloadState;
        public const string RifleAimState = "RifleAim";
        public const string RifleFireState = PlayerAnimator.RifleFireState;
        public const string RifleReloadState = PlayerAnimator.RifleReloadState;
        public const string RifleCarryState = PlayerAnimator.RifleCarryState;
        public const string PistolCarryState = PlayerAnimator.PistolCarryState;

        /// <summary>
        /// Pose de port d'une arme (repère du personnage, m) : main droite (origine de l'arme), direction du canon,
        /// dessus de l'arme, indices des coudes droit et gauche.
        /// </summary>
        readonly struct CarrySpec
        {
            public readonly string State, Clip;
            public readonly Vector3 Grip, Barrel, Top, RightElbow, LeftElbow;

            public CarrySpec(string state, string clip, Vector3 grip, Vector3 barrel, Vector3 top, Vector3 rightElbow,
                Vector3 leftElbow)
            {
                State = state; Clip = clip; Grip = grip; Barrel = barrel; Top = top;
                RightElbow = rightElbow; LeftElbow = leftElbow;
            }
        }

        /// <summary>Fusil en travers de la poitrine : poignée devant le buste à droite, canon vers le bas à gauche, dessus vers l'avant.</summary>
        static readonly CarrySpec RifleCarry = new CarrySpec(RifleCarryState, "RifleCarry_Pose",
            new Vector3(0.16f, 1.16f, 0.2f), new Vector3(-0.75f, -0.5f, 0.42f), new Vector3(0.15f, 0.35f, 1f),
            new Vector3(0.45f, 0.85f, -0.05f), new Vector3(-0.4f, 0.75f, 0.05f));

        /// <summary>Pistolet levé près de l'épaule droite : main à hauteur du menton, canon vers le haut, dessus vers le visage.</summary>
        static readonly CarrySpec PistolCarry = new CarrySpec(PistolCarryState, "PistolCarry_Pose",
            new Vector3(0.2f, 1.36f, 0.3f), new Vector3(-0.08f, 1f, 0.1f), new Vector3(0.05f, 0.1f, -1f),
            new Vector3(0.45f, 0.95f, 0.05f), new Vector3(-0.15f, 0.95f, 0.3f));
        const float CarryReachTolerance = 0.03f;   // m
        public const string WeaponActionTag = PlayerAnimator.WeaponActionTag;
        public const string ReloadMagazineEvent = nameof(AnimatorEventRelay.ReloadMagazine);
        public const string PistolFireClip = "Shooting";
        public const string PistolReloadClip = "Pistol_Reload";      // Blender : gen_anim_pistol_reload.py
        public const string RifleAimClip = "Rifle_Aiming_Idle";
        public const string RifleFireClip = "Firing_Rifle";
        public const string RifleReloadClip = "Reloading";
        const string PistolAimClip = "PistolAim_Pose";
        /// <summary>Début du tir au pistolet dans Shooting (image) : le recul part aussitôt.</summary>
        const float PistolFireFirstFrame = 8f;
        /// <summary>Arme prête dans Pistol_Reload (glissière lâchée, READY_TIME de gen_anim_pistol_reload.py), en s.</summary>
        public const float PistolReadyTime = 1.55f;
        /// <summary>Arme prête dans Reloading (levier armé, mains revenues en visée), en s.</summary>
        public const float RifleReadyTime = 2.45f;
        const float WeaponBlend = 0.12f;
        const float AlignTolerance = 2f;   // degrés

        /// <summary>Clips d'armes : bouclé, première image (-1 : celle du fichier), arme prête (s, -1 : aucune).</summary>
        static readonly (string name, bool loop, float firstFrame, float readyTime)[] WeaponClips =
        {
            (PistolFireClip, false, PistolFireFirstFrame, -1f),
            (PistolReloadClip, false, -1f, PistolReadyTime),
            (RifleAimClip, true, -1f, -1f),
            (RifleFireClip, false, -1f, -1f),
            (RifleReloadClip, false, -1f, RifleReadyTime),
        };

        /// <summary>Clips du fusil, recopiés buste tourné d'une même torsion (même pose de départ).</summary>
        static readonly string[] RifleClips = { RifleAimClip, RifleFireClip, RifleReloadClip };
        static readonly string[] TwistMuscles = { "Spine Twist Left-Right", "Chest Twist Left-Right" };

        static readonly string[] RootCurves = { "RootT.x", "RootT.y", "RootT.z", "RootQ.x", "RootQ.y", "RootQ.z", "RootQ.w" };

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

        public static IEnumerable<string> ExpectedClips =>
            new[] { IdleClip }.Concat(MoveClips.Select(c => c.name)).Concat(WeaponClips.Select(c => c.name));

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

            var stalkerImporter = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            foreach (string name in ExpectedClips)
                ConfigureImporter(name, stalkerImporter);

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
            var missingMuscles = ThrowKeys.SelectMany(k => k.pose).Concat(AimPose).Concat(HitPose).Concat(KneelPose)
                .Concat(LyingPose).Select(m => m.muscle).Concat(RootCurves).Concat(TwistMuscles)
                .Where(m => !curves.Contains(m)).Distinct().ToList();
            if (missingMuscles.Count > 0)
            {
                Debug.LogError($"[Harmont] Build Animator : muscles absents de {IdleClip} : {string.Join(", ", missingMuscles)}.");
                return null;
            }

            if (!TryRifleTwist(clips[RifleAimClip], model, avatar, out float twist))
                return null;

            AnimatorController controller = LoadOrCreateController();
            AnimationClip rifleAim = CreateTwistedClip(clips[RifleAimClip], RifleAimClip, twist);
            // Armes portées hors visée : fusil (canon de la main droite vers la main gauche) et pistolet (prise de
            // Build Player : canon dans l'axe de l'avant-bras en pose en T, dessus vers le pouce).
            Quaternion pistolInHand = PistolInHand(model, avatar);
            AnimationClip pistolAim = CreatePoseClip(clips[PistolFireClip], PistolAimClip, PoseLength);
            var carries = new Dictionary<int, AnimationClip>
            {
                [(int)Combat.WeaponAnimationSet.Rifle] = CreateCarryClip(RifleCarry, clips[IdleClip], rifleAim, model, avatar,
                    a => Quaternion.LookRotation(Vector3.ProjectOnPlane(a.GetBoneTransform(HumanBodyBones.LeftHand).position
                        - a.GetBoneTransform(HumanBodyBones.RightHand).position, Vector3.up).normalized, Vector3.up)),
                [(int)Combat.WeaponAnimationSet.Pistol] = CreateCarryClip(PistolCarry, clips[IdleClip], pistolAim, model, avatar,
                    a => a.GetBoneTransform(HumanBodyBones.RightHand).rotation * pistolInHand),
            };
            Object.DestroyImmediate(rifleAim);
            Object.DestroyImmediate(pistolAim);
            if (carries.Values.Any(c => c == null))
                return null;

            Rebuild(controller, clips, positions, HumanScale(model, avatar), twist, carries);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            Debug.Log("[Harmont] Build Animator : vitesses naturelles (m/s) "
                + string.Join(", ", positions.Select(p => $"{p.Key} {p.Value.magnitude:0.00}"))
                + $" ; torsion du buste au fusil {twist:0.000}");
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

            // Clips d'armes : boucle, début et Animation Event ReloadMagazine (temps normalisé) propres à chacun.
            int weaponIndex = System.Array.FindIndex(WeaponClips, c => c.name == name);
            bool loop = weaponIndex < 0 || WeaponClips[weaponIndex].loop;
            // Plage d'images : celle du fichier pour les clips d'armes (début imposé au besoin), inchangée sinon.
            ModelImporterClipAnimation source = weaponIndex >= 0 ? importer.defaultClipAnimations[0] : clips[0];
            float firstFrame = weaponIndex >= 0 && WeaponClips[weaponIndex].firstFrame >= 0f
                ? WeaponClips[weaponIndex].firstFrame : source.firstFrame;
            float lastFrame = source.lastFrame;
            AnimationEvent[] events = System.Array.Empty<AnimationEvent>();
            if (weaponIndex >= 0 && WeaponClips[weaponIndex].readyTime >= 0f)
            {
                float fps = LoadClip(name) is AnimationClip loaded && loaded.frameRate > 0f ? loaded.frameRate : 30f;
                float length = (lastFrame - firstFrame) / fps;
                events = new[]
                {
                    new AnimationEvent
                    {
                        functionName = ReloadMagazineEvent, time = Mathf.Clamp01(WeaponClips[weaponIndex].readyTime / length),
                    },
                };
            }

            ModelImporterClipAnimation clip = clips[0];
            bool clipChanged = clips.Length != 1 || clip.name != name || clip.loopTime != loop || clip.loopPose
                || !clip.lockRootRotation || !clip.lockRootHeightY || clip.lockRootPositionXZ
                || !clip.keepOriginalOrientation || !clip.keepOriginalPositionY || clip.keepOriginalPositionXZ
                || !Mathf.Approximately(clip.firstFrame, firstFrame) || !Mathf.Approximately(clip.lastFrame, lastFrame)
                || clip.rotationOffset != 0f || !SameEvents(clip.events, events);
            if (!clipChanged)
                return;

            clip.name = name;
            clip.loopTime = loop;
            clip.firstFrame = firstFrame;
            clip.lastFrame = lastFrame;
            clip.rotationOffset = 0f;
            clip.events = events;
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

        static bool SameEvents(AnimationEvent[] a, AnimationEvent[] b) =>
            (a?.Length ?? 0) == b.Length && b.Select((e, i) => a[i].functionName == e.functionName
                && Mathf.Abs(a[i].time - e.time) < 1e-4f).All(same => same);

        /// <summary>
        /// Torsion (ajoutée aux muscles Spine et Chest Twist) qui tourne le buste du clip de visée au fusil pour que
        /// l'arme pointe vers l'avant du personnage : les clips Mixamo visent buste de trois quarts, arme vers la gauche.
        /// Méthode de la sécante sur l'angle mesuré.
        /// </summary>
        static bool TryRifleTwist(AnimationClip aim, GameObject model, Avatar avatar, out float twist)
        {
            float Measure(float t)
            {
                AnimationClip copy = CreateTwistedClip(aim, aim.name, t);
                try { return MeasureRifleYaw(copy, model, avatar); }
                finally { Object.DestroyImmediate(copy); }
            }

            twist = 0f;
            float yaw = Measure(0f);
            var tried = new List<string> { $"0 → {yaw:0.0}°" };
            float previousTwist = 0f, previousYaw = yaw;
            for (int i = 0; i < 8 && Mathf.Abs(yaw) > AlignTolerance; i++)
            {
                float slope = i == 0 ? 40f : (yaw - previousYaw) / (twist - previousTwist); // degrés par unité de muscle
                if (Mathf.Abs(slope) < 1f)
                    break;
                previousTwist = twist;
                previousYaw = yaw;
                twist = Mathf.Clamp(twist - yaw / slope, -0.8f, 0.8f);
                yaw = Measure(twist);
                tried.Add($"{twist:0.000} → {yaw:0.0}°");
            }
            if (Mathf.Abs(yaw) <= AlignTolerance)
                return true;
            Debug.LogError($"[Harmont] Build Animator : {aim.name} non aligné (torsion → écart : {string.Join(", ", tried)}).");
            return false;
        }

        /// <summary>
        /// Copie de <paramref name="source"/> (courbes, réglages, Animation Events) dont les muscles de torsion du dos
        /// et de la poitrine sont augmentés de <paramref name="twist"/> (bornés à ±1).
        /// </summary>
        static AnimationClip CreateTwistedClip(AnimationClip source, string name, float twist)
        {
            var clip = new AnimationClip { name = name, frameRate = source.frameRate };
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(source))
            {
                AnimationCurve curve = AnimationUtility.GetEditorCurve(source, binding);
                if (System.Array.IndexOf(TwistMuscles, binding.propertyName) >= 0)
                {
                    Keyframe[] keys = curve.keys;
                    for (int i = 0; i < keys.Length; i++)
                        keys[i].value = Mathf.Clamp(keys[i].value + twist, -1f, 1f);
                    curve.keys = keys;
                }
                AnimationUtility.SetEditorCurve(clip, binding, curve);
            }
            AnimationUtility.SetAnimationClipSettings(clip, AnimationUtility.GetAnimationClipSettings(source));
            AnimationUtility.SetAnimationEvents(clip, AnimationUtility.GetAnimationEvents(source));
            return clip;
        }

        /// <summary>
        /// Angle horizontal (degrés, positif vers la droite) entre l'avant du personnage et l'arme (main droite vers
        /// main gauche) sur la première image du clip joué sur le modèle.
        /// </summary>
        public static float MeasureRifleYaw(AnimationClip clip, GameObject model, Avatar avatar)
        {
            var go = Object.Instantiate(model);
            go.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var animator = go.GetComponent<Animator>();
                if (animator == null)
                    animator = go.AddComponent<Animator>();
                animator.avatar = avatar;
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                clip.SampleAnimation(go, 0f);
                Vector3 d = animator.GetBoneTransform(HumanBodyBones.LeftHand).position
                    - animator.GetBoneTransform(HumanBodyBones.RightHand).position;
                d.y = 0f;
                return Vector3.SignedAngle(Vector3.forward, d, Vector3.up);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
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

        /// <summary>Échelle humaine de l'avatar sur le modèle : RootT est exprimé dans cette unité.</summary>
        static float HumanScale(GameObject model, Avatar avatar)
        {
            var go = Object.Instantiate(model);
            go.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var animator = go.GetComponent<Animator>();
                if (animator == null)
                    animator = go.AddComponent<Animator>();
                animator.avatar = avatar;
                return Mathf.Max(animator.humanScale, 1e-3f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        static void Rebuild(AnimatorController controller, Dictionary<string, AnimationClip> clips,
            Dictionary<string, Vector2> positions, float humanScale, float rifleTwist, Dictionary<int, AnimationClip> carries)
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
            AnimationClip pose = CreatePoseClip(clips[IdleClip], PoseClip, stepLength);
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

            AddDieState(controller, machine, idle, clips[IdleClip], humanScale);
            AddUpperBodyLayer(controller, clips, rifleTwist, carries);
        }

        /// <summary>
        /// État « Die » de la couche de base : depuis n'importe quel état quand Dead devient vrai (sans se relancer),
        /// retour à l'idle quand Dead redevient faux (PlayerAnimator remet aussi l'idle d'un coup à la reprise).
        /// </summary>
        static void AddDieState(AnimatorController controller, AnimatorStateMachine machine, AnimatorState idle,
            AnimationClip idleClip, float humanScale)
        {
            controller.AddParameter(DeadParameter, AnimatorControllerParameterType.Bool);
            AnimationClip dieClip = CreateDieClip(idleClip, humanScale);
            AssetDatabase.AddObjectToAsset(dieClip, controller);

            AnimatorState die = machine.AddState(DieState);
            die.motion = dieClip;
            die.writeDefaultValues = true;
            die.iKOnFeet = false;

            AnimatorStateTransition dieIn = machine.AddAnyStateTransition(die);
            ConfigureTransition(dieIn, 0.1f);
            dieIn.canTransitionToSelf = false;
            dieIn.AddCondition(AnimatorConditionMode.If, 0f, DeadParameter);
            AnimatorStateTransition standUp = die.AddTransition(idle);
            ConfigureTransition(standUp, StopBlend);
            standUp.AddCondition(AnimatorConditionMode.IfNot, 0f, DeadParameter);
        }

        /// <summary>
        /// Chute : effondrement à genoux, bascule en avant autour des genoux (angle en t², comme une chute), tassement
        /// au sol puis maintien. Muscles interpolés entre les poses Kneel et Lying ; RootT/RootQ (centre et
        /// orientation du corps, en unités humaines) cuits dans la pose, le root motion étant coupé.
        /// </summary>
        static AnimationClip CreateDieClip(AnimationClip source, float humanScale)
        {
            var clip = new AnimationClip { name = DieClip, frameRate = source.frameRate };
            var times = new List<float>();
            for (int i = 0; i * DieSampleStep < DieLength - 1e-4f; i++)
                times.Add(i * DieSampleStep);
            times.Add(DieLength);

            EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(source); // courbes vérifiées par Build
            float restHeight = AnimationUtility.GetEditorCurve(source, bindings.First(b => b.propertyName == "RootT.y"))
                .Evaluate(0f) * humanScale;
            float radius = KneelHeight - KneeHeight; // du pivot (genoux) au centre du corps

            foreach (EditorCurveBinding binding in bindings)
            {
                float rest = AnimationUtility.GetEditorCurve(source, binding).Evaluate(0f);
                string property = binding.propertyName;
                float Muscle((string muscle, float value)[] pose)
                {
                    int i = System.Array.FindIndex(pose, m => m.muscle == property);
                    return i >= 0 ? pose[i].value : rest;
                }
                float kneel = Muscle(KneelPose), lying = Muscle(LyingPose);

                var curve = new AnimationCurve(times.Select(t =>
                {
                    // Corps : hauteur et avancée (m), bascule en avant (degrés) autour des genoux ; la chute
                    // s'accélère (angle en s²), le corps se pose puis se tasse de 5 cm.
                    float angle = 0f, height, forward = 0f;
                    if (t <= KneelTime)
                        height = Mathf.Lerp(restHeight, KneelHeight, t / KneelTime * (t / KneelTime));
                    else
                    {
                        float s = Mathf.Clamp01((t - KneelTime) / (LandTime - KneelTime));
                        float settle = Mathf.Clamp01((t - LandTime) / (SettleTime - LandTime));
                        angle = FallAngle * s * s;
                        float a = angle * Mathf.Deg2Rad;
                        // Les jambes se déplient en fin de bascule : le pivot remonte pour garder les pieds hors du sol.
                        height = Mathf.Max(KneeHeight + FallLift * s + radius * Mathf.Cos(a), LyingHeight + 0.05f * (1f - settle));
                        forward = radius * Mathf.Sin(a);
                    }
                    Quaternion q = Quaternion.Euler(angle, 0f, 0f);

                    float value;
                    switch (property)
                    {
                        case "RootT.y": value = height / humanScale; break;
                        case "RootT.z": value = rest + forward / humanScale; break;
                        case "RootQ.x": value = q.x; break;
                        case "RootQ.y": value = q.y; break;
                        case "RootQ.z": value = q.z; break;
                        case "RootQ.w": value = q.w; break;
                        default:
                            value = t <= KneelTime
                                ? Mathf.Lerp(rest, kneel, Mathf.SmoothStep(0f, 1f, t / KneelTime))
                                : Mathf.Lerp(kneel, lying, Mathf.SmoothStep(0f, 1f, (t - KneelTime) / (SettleTime - KneelTime)));
                            break;
                    }
                    return new Keyframe(t, value);
                }).ToArray());
                for (int i = 0; i < curve.length; i++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                    AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                }
                AnimationUtility.SetEditorCurve(clip, binding, curve);
            }

            // Pas de boucle ; orientation et position du corps cuites dans la pose, à leurs valeurs du clip.
            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = false;
            settings.loopBlendOrientation = true;
            settings.loopBlendPositionY = true;
            settings.loopBlendPositionXZ = true;
            settings.keepOriginalOrientation = true;
            settings.keepOriginalPositionY = true;
            settings.keepOriginalPositionXZ = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            return clip;
        }

        /// <summary>
        /// Couche « UpperBody » (Override, poids piloté par PlayerAnimator, passe IK pour l'orientation du buste) :
        /// masque bras, buste et tête ; états Aim (pose de visée, par défaut), WindUp (bras armé pendant la charge)
        /// et Throw (geste, depuis n'importe quel état sur le trigger Throw) dont l'Animation Event ReleaseBolt
        /// lâche le boulon. Les poses sont des courbes de muscles Humanoid générées sur la première image de l'idle.
        /// </summary>
        static void AddUpperBodyLayer(AnimatorController controller, Dictionary<string, AnimationClip> clips,
            float rifleTwist, Dictionary<int, AnimationClip> carries)
        {
            AnimationClip idle = clips[IdleClip];
            controller.AddParameter(AimParameter, AnimatorControllerParameterType.Bool);
            controller.AddParameter(ChargeParameter, AnimatorControllerParameterType.Bool);
            controller.AddParameter(ThrowParameter, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(HitParameter, AnimatorControllerParameterType.Trigger);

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
            var rest = System.Array.Empty<(string, float)>();
            AnimationClip hitClip = CreateMuscleClip(idle, HitClip,
                new[] { (0f, rest), (HitPeak, HitPose), (HitLength, rest) }, false);
            foreach (AnimationClip clip in new[] { aimClip, windUpClip, throwClip, hitClip })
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
            AnimatorState hit = machine.AddState(HitState);
            hit.motion = hitClip;
            foreach (AnimatorState state in new[] { aim, windUp, throwState, hit })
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

            // Coup reçu : sursaut du haut du corps depuis n'importe quel état (PlayerAnimator limite la cadence et
            // n'interrompt pas un geste de lancer), puis retour à la visée.
            AnimatorStateTransition hitIn = machine.AddAnyStateTransition(hit);
            ConfigureTransition(hitIn, 0.05f);
            hitIn.canTransitionToSelf = false;
            hitIn.AddCondition(AnimatorConditionMode.If, 0f, HitParameter);
            AnimatorStateTransition hitOut = hit.AddTransition(aim);
            hitOut.hasExitTime = true;
            hitOut.exitTime = 1f;
            hitOut.hasFixedDuration = true;
            hitOut.duration = UpperBlend;

            AddWeaponStates(controller, machine, aim, clips, rifleTwist, carries);
        }

        /// <summary>
        /// Armes : pour chaque jeu (pistolet = 1, fusil = 2, valeur de Weapon), une visée (depuis Aim tant que Weapon
        /// vaut le jeu hors charge de boulon, retour à Aim sinon), un tir (trigger Fire, depuis n'importe quel état, relancé à chaque coup)
        /// et un rechargement (trigger Reload) qui reviennent à la visée à leur fin ; changer d'arme interrompt le
        /// rechargement. Tir et rechargement portent le tag WeaponAction (couche pleine pendant le geste).
        /// </summary>
        static void AddWeaponStates(AnimatorController controller, AnimatorStateMachine machine, AnimatorState aim,
            Dictionary<string, AnimationClip> clips, float rifleTwist, Dictionary<int, AnimationClip> carries)
        {
            controller.AddParameter(WeaponParameter, AnimatorControllerParameterType.Int);
            controller.AddParameter(FireParameter, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(ReloadParameter, AnimatorControllerParameterType.Trigger);

            // Visée au pistolet : pose fixe, la première image du tir (bras tendus, arme dans l'axe).
            AnimationClip pistolAim = CreatePoseClip(clips[PistolFireClip], PistolAimClip, PoseLength);
            AssetDatabase.AddObjectToAsset(pistolAim, controller);
            // Fusil : copies buste tourné (arme vers l'avant), en sous-assets ; Animation Events recopiés.
            var motions = new Dictionary<string, AnimationClip>(clips);
            foreach (string name in RifleClips)
            {
                motions[name] = CreateTwistedClip(clips[name], name + "_Aligned", rifleTwist);
                AssetDatabase.AddObjectToAsset(motions[name], controller);
            }

            foreach ((int set, string aimName, Motion aimMotion, string fireName, string fireClip, string reloadName,
                         string reloadClip) in new[]
                     {
                         ((int)Combat.WeaponAnimationSet.Pistol, PistolAimState, (Motion)pistolAim, PistolFireState,
                             PistolFireClip, PistolReloadState, PistolReloadClip),
                         ((int)Combat.WeaponAnimationSet.Rifle, RifleAimState, (Motion)motions[RifleAimClip], RifleFireState,
                             RifleFireClip, RifleReloadState, RifleReloadClip),
                     })
            {
                AnimatorState weaponAim = machine.AddState(aimName);
                weaponAim.motion = aimMotion;
                AnimatorState fire = machine.AddState(fireName);
                fire.motion = motions[fireClip];
                fire.tag = WeaponActionTag;
                AnimatorState reload = machine.AddState(reloadName);
                reload.motion = motions[reloadClip];
                reload.tag = WeaponActionTag;
                foreach (AnimatorState state in new[] { weaponAim, fire, reload })
                {
                    state.writeDefaultValues = true;
                    state.iKOnFeet = false;
                }

                AnimatorStateTransition toAim = aim.AddTransition(weaponAim);
                ConfigureTransition(toAim, WeaponBlend);
                toAim.AddCondition(AnimatorConditionMode.Equals, set, WeaponParameter);
                toAim.AddCondition(AnimatorConditionMode.IfNot, 0f, ChargeParameter);
                toAim.AddCondition(AnimatorConditionMode.If, 0f, AimParameter);
                AddCarry(controller, machine, aim, weaponAim, carries[set],
                    set == (int)Combat.WeaponAnimationSet.Rifle ? RifleCarryState : PistolCarryState, set);
                AnimatorStateTransition fromAim = weaponAim.AddTransition(aim);
                ConfigureTransition(fromAim, WeaponBlend);
                fromAim.AddCondition(AnimatorConditionMode.NotEqual, set, WeaponParameter);
                // Charge d'un boulon arme en main : retour à Aim, d'où part WindUp.
                AnimatorStateTransition toCharge = weaponAim.AddTransition(aim);
                ConfigureTransition(toCharge, WeaponBlend);
                toCharge.AddCondition(AnimatorConditionMode.If, 0f, ChargeParameter);

                // Chaque coup relance le tir, même en cours.
                AnimatorStateTransition fireIn = machine.AddAnyStateTransition(fire);
                ConfigureTransition(fireIn, 0.05f);
                fireIn.canTransitionToSelf = true;
                fireIn.AddCondition(AnimatorConditionMode.If, 0f, FireParameter);
                fireIn.AddCondition(AnimatorConditionMode.Equals, set, WeaponParameter);
                AnimatorStateTransition fireOut = fire.AddTransition(weaponAim);
                fireOut.hasExitTime = true;
                fireOut.exitTime = 1f;
                fireOut.hasFixedDuration = true;
                fireOut.duration = WeaponBlend;

                AnimatorStateTransition reloadIn = machine.AddAnyStateTransition(reload);
                ConfigureTransition(reloadIn, WeaponBlend);
                reloadIn.canTransitionToSelf = false;
                reloadIn.AddCondition(AnimatorConditionMode.If, 0f, ReloadParameter);
                reloadIn.AddCondition(AnimatorConditionMode.Equals, set, WeaponParameter);
                AnimatorStateTransition reloadOut = reload.AddTransition(weaponAim);
                reloadOut.hasExitTime = true;
                reloadOut.exitTime = 1f;
                reloadOut.hasFixedDuration = true;
                reloadOut.duration = WeaponBlend;
                AnimatorStateTransition reloadCancel = reload.AddTransition(aim);
                ConfigureTransition(reloadCancel, WeaponBlend);
                reloadCancel.AddCondition(AnimatorConditionMode.NotEqual, set, WeaponParameter);
                AnimatorStateTransition fireCancel = fire.AddTransition(aim);
                ConfigureTransition(fireCancel, WeaponBlend);
                fireCancel.AddCondition(AnimatorConditionMode.NotEqual, set, WeaponParameter);
            }
        }

        /// <summary>
        /// Port de l'arme sans viser : depuis Aim (arme en main, ni visée ni charge), vers sa visée quand la visée
        /// commence et retour quand elle cesse ; retour à Aim si l'arme change ou pour charger un boulon. Le tir et
        /// le rechargement, qui reviennent à la visée de l'arme, rejoignent ensuite le port hors visée.
        /// </summary>
        static void AddCarry(AnimatorController controller, AnimatorStateMachine machine, AnimatorState aim,
            AnimatorState rifleAim, AnimationClip clip, string stateName, int set)
        {
            AssetDatabase.AddObjectToAsset(clip, controller);
            AnimatorState carry = machine.AddState(stateName);
            carry.motion = clip;
            carry.writeDefaultValues = true;
            carry.iKOnFeet = false;

            AnimatorStateTransition fromRest = aim.AddTransition(carry);
            ConfigureTransition(fromRest, WeaponBlend);
            fromRest.AddCondition(AnimatorConditionMode.Equals, set, WeaponParameter);
            fromRest.AddCondition(AnimatorConditionMode.IfNot, 0f, ChargeParameter);
            fromRest.AddCondition(AnimatorConditionMode.IfNot, 0f, AimParameter);
            AnimatorStateTransition raise = carry.AddTransition(rifleAim);
            ConfigureTransition(raise, WeaponBlend);
            raise.AddCondition(AnimatorConditionMode.If, 0f, AimParameter);
            AnimatorStateTransition lower = rifleAim.AddTransition(carry);
            ConfigureTransition(lower, WeaponBlend * 2f);
            lower.AddCondition(AnimatorConditionMode.IfNot, 0f, AimParameter);
            AnimatorStateTransition away = carry.AddTransition(aim);
            ConfigureTransition(away, WeaponBlend);
            away.AddCondition(AnimatorConditionMode.NotEqual, set, WeaponParameter);
            AnimatorStateTransition charge = carry.AddTransition(aim);
            ConfigureTransition(charge, WeaponBlend);
            charge.AddCondition(AnimatorConditionMode.If, 0f, ChargeParameter);
        }

        /// <summary>
        /// Pose de port d'une arme (clip Humanoid fixe) : sur la pose de visée, les mains sont relevées dans le repère
        /// de l'arme (origine à la main droite, orientation donnée par <paramref name="weaponRotation"/>) ; l'arme est
        /// ensuite placée selon <paramref name="spec"/> sur la première image de l'idle, chaque bras est amené sur sa
        /// main par une IK à deux os (coude vers son indice) et la main prend son orientation sur l'arme ; la pose est
        /// relue en muscles (HumanPoseHandler). Null si une main reste à plus de 3 cm de sa place.
        /// </summary>
        static AnimationClip CreateCarryClip(CarrySpec spec, AnimationClip idle, AnimationClip aimPose, GameObject model,
            Avatar avatar, System.Func<Animator, Quaternion> weaponRotation)
        {
            var go = Object.Instantiate(model);
            go.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var animator = go.GetComponent<Animator>();
                if (animator == null)
                    animator = go.AddComponent<Animator>();
                animator.avatar = avatar;
                Transform root = go.transform;
                root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Transform Bone(HumanBodyBones b) => animator.GetBoneTransform(b);

                // Mains dans le repère de l'arme, en visée.
                aimPose.SampleAnimation(go, 0f);
                Transform rightHand = Bone(HumanBodyBones.RightHand), leftHand = Bone(HumanBodyBones.LeftHand);
                var aimFrame = Matrix4x4.TRS(rightHand.position, weaponRotation(animator), Vector3.one);
                Matrix4x4 toAim = aimFrame.inverse;
                (Vector3 pos, Quaternion rot) Local(Transform t) =>
                    (toAim.MultiplyPoint3x4(t.position), Quaternion.Inverse(aimFrame.rotation) * t.rotation);
                var right = Local(rightHand);
                var left = Local(leftHand);

                // Arme portée.
                Quaternion carryRotation = Quaternion.LookRotation(spec.Barrel.normalized, spec.Top);
                var carryFrame = Matrix4x4.TRS(spec.Grip, carryRotation, Vector3.one);
                Vector3 rightTarget = carryFrame.MultiplyPoint3x4(right.pos), leftTarget = carryFrame.MultiplyPoint3x4(left.pos);
                Quaternion rightRotation = carryRotation * right.rot, leftRotation = carryRotation * left.rot;

                idle.SampleAnimation(go, 0f);
                SolveArm(Bone(HumanBodyBones.RightUpperArm), Bone(HumanBodyBones.RightLowerArm), rightHand, rightTarget,
                    rightRotation, spec.RightElbow);
                SolveArm(Bone(HumanBodyBones.LeftUpperArm), Bone(HumanBodyBones.LeftLowerArm), leftHand, leftTarget,
                    leftRotation, spec.LeftElbow);

                var handler = new HumanPoseHandler(avatar, root);
                var pose = new HumanPose();
                handler.GetHumanPose(ref pose);
                var muscles = new Dictionary<string, float>();
                for (int i = 0; i < HumanTrait.MuscleCount; i++)
                    muscles[HumanTrait.MuscleName[i]] = pose.muscles[i];

                var clip = new AnimationClip { name = spec.Clip, frameRate = idle.frameRate };
                foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(idle))
                {
                    float value = AnimationUtility.GetEditorCurve(idle, binding).Evaluate(0f);
                    if (muscles.TryGetValue(binding.propertyName, out float muscle))
                        value = muscle;
                    AnimationUtility.SetEditorCurve(clip, binding, AnimationCurve.Constant(0f, PoseLength, value));
                }
                AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = true;
                AnimationUtility.SetAnimationClipSettings(clip, settings);

                // Contrôle : la pose relue garde les mains sur l'arme (limites des muscles comprises).
                root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                clip.SampleAnimation(go, 0f);
                float rightError = Vector3.Distance(rightHand.position, rightTarget);
                float leftError = Vector3.Distance(leftHand.position, leftTarget);
                if (rightError > CarryReachTolerance || leftError > CarryReachTolerance)
                {
                    Debug.LogError($"[Harmont] Build Animator : {spec.State}, mains à {rightError * 100f:0.0} cm (droite) et "
                        + $"{leftError * 100f:0.0} cm (gauche) de l'arme.");
                    Object.DestroyImmediate(clip);
                    return null;
                }
                return clip;
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>
        /// Orientation du pistolet dans le repère de la main droite, comme Build Player le pose : en pose en T, canon
        /// dans l'axe de l'avant-bras, dessus vers l'avant du personnage (le pouce).
        /// </summary>
        static Quaternion PistolInHand(GameObject model, Avatar avatar)
        {
            var go = Object.Instantiate(model);
            go.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var animator = go.GetComponent<Animator>();
                if (animator == null)
                    animator = go.AddComponent<Animator>();
                animator.avatar = avatar;
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                Vector3 along = (hand.position - animator.GetBoneTransform(HumanBodyBones.RightLowerArm).position).normalized;
                Quaternion grip = Quaternion.LookRotation(along, Vector3.ProjectOnPlane(go.transform.forward, along).normalized);
                return Quaternion.Inverse(hand.rotation) * grip;
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>IK analytique à deux os : poignet sur <paramref name="target"/>, coude vers l'indice (repère du personnage).</summary>
        static void SolveArm(Transform upper, Transform lower, Transform hand, Vector3 target, Quaternion handRotation,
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
        static AnimationClip CreatePoseClip(AnimationClip source, string name, float length)
        {
            var pose = new AnimationClip { name = name, frameRate = source.frameRate };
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

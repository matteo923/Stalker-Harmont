using System.Linq;
using Harmont.Combat;
using Harmont.Items;
using Harmont.Player;
using Harmont.Quests;
using Harmont.Save;
using Unity.Cinemachine;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Prefabs/Player.prefab (modèle riggé SK_Stalker + Animator Humanoid AC_Player piloté par PlayerAnimator, haut du corps relayé par AnimatorEventRelay, mouvement, caméras TPS Cinemachine Explore/Aim, lampe torche, sacoche, lancer de boulons et tir)
    /// et crée les ScriptableObjects de réglages manquants. Réexécutable : écrase le prefab sans doublon.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class PlayerPrefabBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Player";
        const string PrefabFolder = "Assets/_Project/Prefabs";
        const string PrefabPath = PrefabFolder + "/Player.prefab";
        const string ConfigFolder = "Assets/_Project/ScriptableObjects/Player";
        const string MotorConfigPath = ConfigFolder + "/PlayerMotorConfig.asset";
        const string CameraConfigPath = ConfigFolder + "/CameraConfig.asset";
        const string ItemsConfigFolder = "Assets/_Project/ScriptableObjects/Items";
        const string BoltPackPath = ItemsConfigFolder + "/Item_Bolts.asset";
        const string ItemDatabasePath = ItemsConfigFolder + "/ItemDatabase.asset";
        const string FlashlightConfigPath = ItemsConfigFolder + "/FlashlightConfig.asset";
        const string ModelPath = "Assets/_Project/Art/Models/Characters/SK_Stalker.fbx";
        const string ModelName = "Model";
        const string DefaultWeaponPath = "Assets/_Project/ScriptableObjects/Weapons/Weapon_Pistol.asset";
        const string SecondWeaponPath = "Assets/_Project/ScriptableObjects/Weapons/Weapon_AssaultRifle.asset";

        const string PlayerLayer = "Player";
        const string EnvironmentLayer = "Environment";
        const float ShoulderHeight = 1.5f;
        const float StaminaBarWidth = 160f;
        const float StaminaBarHeight = 6f;
        const float StaminaBarBottomMargin = 60f;
        static readonly Vector2 OverloadIconSize = new Vector2(34f, 22f);
        const float OverloadIconGap = 14f;
        const int OverloadIconFontSize = 16;
        const float FlashlightSide = 0.3f;
        const float FlashlightHeight = 1.35f;
        const float FlashlightForward = 0.35f;
        const float HandSide = 0.25f;
        const float HandHeight = 1.4f;
        const float HandForward = 0.45f;
        const float MuzzleForward = 0.25f;
        const string PistolModelPath = "Assets/_Project/Art/Models/Weapons/SM_Weapon_Pistol.fbx";
        internal const string RifleModelPath = "Assets/_Project/Art/Models/Weapons/SM_Weapon_AssaultRifle.fbx";
        const string WeaponMaterialPath = "Assets/_Project/Art/Materials/M_Weapon.mat";
        const string RetroLitShader = "Harmont/RetroLit";

        [MenuItem(MenuPath)]
        public static void Run()
        {
            int playerLayer = LayerMask.NameToLayer(PlayerLayer);
            int environmentLayer = LayerMask.NameToLayer(EnvironmentLayer);
            if (playerLayer < 0 || environmentLayer < 0)
            {
                Debug.LogError("[Harmont] Build Player : layers manquants (Tools/Harmont/Setup Project).");
                return;
            }

            EnsureFolder(PrefabFolder);
            EnsureFolder(ConfigFolder);
            EnsureFolder(ItemsConfigFolder);

            var motorConfig = LoadOrCreate<PlayerMotorConfig>(MotorConfigPath, null);
            var cameraConfig = LoadOrCreate<CameraConfig>(CameraConfigPath,
                c => c.obstacleLayers = 1 << environmentLayer);
            var flashlightConfig = LoadOrCreate<FlashlightConfig>(FlashlightConfigPath, null);

            GameObject root = BuildHierarchy(playerLayer, motorConfig, cameraConfig, flashlightConfig);
            if (root == null)
                return;
            try
            {
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool success);
                if (!success)
                {
                    Debug.LogError($"[Harmont] Build Player : échec de l'enregistrement de {PrefabPath}.");
                    return;
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[Harmont] Build Player : {PrefabPath} généré.");
        }

        static GameObject BuildHierarchy(int playerLayer, PlayerMotorConfig motorConfig, CameraConfig cameraConfig,
            FlashlightConfig flashlightConfig)
        {
            var root = new GameObject("Player") { layer = playerLayer };

            var controller = root.AddComponent<CharacterController>();
            controller.height = motorConfig.height;
            controller.radius = motorConfig.radius;
            controller.center = new Vector3(0f, motorConfig.height * 0.5f, 0f);

            // Visuel : modèle riggé SK_Stalker (Humanoid) à la place de la capsule, animé par AC_Player.
            Animator animator = CreateModel(root.transform, playerLayer);
            if (animator == null)
            {
                Object.DestroyImmediate(root);
                return null;
            }

            var cameraTarget = new GameObject("CameraTarget").transform;
            cameraTarget.SetParent(root.transform, false);
            cameraTarget.localPosition = new Vector3(0f, ShoulderHeight, 0f);

            // Caméra Unity pilotée par Cinemachine.
            var cameraGo = new GameObject("Main Camera") { tag = "MainCamera" };
            cameraGo.transform.SetParent(root.transform, false);
            cameraGo.transform.localPosition = new Vector3(cameraConfig.shoulderOffset.x, ShoulderHeight, -cameraConfig.distance);
            cameraGo.AddComponent<Camera>().fieldOfView = cameraConfig.fieldOfView;
            cameraGo.AddComponent<AudioListener>();
            var brain = cameraGo.AddComponent<CinemachineBrain>();

            CinemachineCamera vcam = CreateVirtualCamera("VCam_Explore", root.transform,
                cameraGo.transform.localPosition, cameraTarget);
            CinemachineCamera aimVcam = CreateVirtualCamera("VCam_Aim", root.transform,
                new Vector3(cameraConfig.aimShoulderOffset.x, ShoulderHeight, -cameraConfig.aimDistance), cameraTarget);
            aimVcam.enabled = false; // activée par PlayerCameraController tant que Aim est maintenu

            var input = root.AddComponent<PlayerInputReader>();

            var stamina = root.AddComponent<PlayerStamina>();
            (GameObject barRoot, RectTransform barFill) = CreateStaminaBar(root.transform);
            SetReferences(stamina,
                ("config", motorConfig),
                ("barRoot", barRoot),
                ("barFill", barFill));

            // Buste penché (LeanLeft, LeanRight) et sa capsule de tir.
            BodyLean lean = LeanBuilder.Add(root, motorConfig.height);
            var motor = root.AddComponent<PlayerMotor>();
            SetReferences(motor,
                ("lean", lean),
                ("input", input),
                ("config", motorConfig),
                ("viewReference", cameraGo.transform),
                ("stamina", stamina),
                ("overloadIcon", CreateOverloadIcon(barRoot.transform.parent)));

            // Blend tree de locomotion piloté par la vitesse locale du moteur (sans root motion).
            var playerAnimator = root.AddComponent<PlayerAnimator>();
            SetReferences(playerAnimator,
                ("motor", motor),
                ("config", motorConfig),
                ("animator", animator));
            if (!AnimatorBuilder.TryReadNaturalSpeeds(
                    (UnityEditor.Animations.AnimatorController)animator.runtimeAnimatorController,
                    out Vector4 walkSpeeds, out Vector4 runSpeeds))
            {
                Debug.LogError("[Harmont] Build Player : vitesses naturelles illisibles dans AC_Player (Tools/Harmont/Build Animator).");
                Object.DestroyImmediate(root);
                return null;
            }
            var animatorSo = new SerializedObject(playerAnimator);
            animatorSo.FindProperty("walkSpeeds").vector4Value = walkSpeeds;
            animatorSo.FindProperty("runSpeeds").vector4Value = runSpeeds;
            animatorSo.ApplyModifiedPropertiesWithoutUndo();

            var cameraController = root.AddComponent<PlayerCameraController>();
            SetReferences(cameraController,
                ("input", input),
                ("config", cameraConfig),
                ("cameraTarget", cameraTarget),
                ("exploreCamera", vcam),
                ("aimCamera", aimVcam),
                ("lean", lean),
                ("brain", brain));

            // Lampe torche à l'épaule droite, orientée par script vers le point visé.
            var flashlightGo = new GameObject("Flashlight") { layer = playerLayer };
            flashlightGo.transform.SetParent(root.transform, false);
            flashlightGo.transform.localPosition = new Vector3(FlashlightSide, FlashlightHeight, FlashlightForward);
            var light = flashlightGo.AddComponent<Light>();
            light.type = LightType.Spot;
            light.shadows = LightShadows.Soft;
            light.enabled = false; // allumée par l'action Flashlight
            var flashlight = flashlightGo.AddComponent<Flashlight>();
            SetReferences(flashlight,
                ("input", input),
                ("config", flashlightConfig),
                ("viewReference", cameraGo.transform));
            var flashlightSo = new SerializedObject(flashlight);
            flashlightSo.FindProperty("aimMask").intValue = ~(1 << playerLayer);
            flashlightSo.FindProperty("occluderMask").intValue = ~(1 << playerLayer);
            flashlightSo.ApplyModifiedPropertiesWithoutUndo();

            // Indices de proximité des anomalies : bourdonnement 2D et vacillement de la lampe.
            var proximity = root.AddComponent<Harmont.Anomalies.AnomalyProximity>();
            SetReferences(proximity, ("flashlight", flashlight));

            // Interaction : SphereCast depuis l'épaule selon le regard caméra.
            var interactor = root.AddComponent<PlayerInteractor>();
            SetReferences(interactor,
                ("input", input),
                ("origin", cameraTarget),
                ("viewReference", cameraGo.transform));
            var interactorSo = new SerializedObject(interactor);
            interactorSo.FindProperty("mask").intValue = ~(1 << playerLayer);
            interactorSo.ApplyModifiedPropertiesWithoutUndo();

            // Sacoche de boulons (20 au départ, 30 max).
            var pouch = root.AddComponent<BoltPouch>();
            // Paquets de boulons utilisés depuis l'inventaire : versés dans la sacoche.
            SetReferences(root.AddComponent<BoltPackUser>(),
                ("pouch", pouch),
                ("pack", AssetDatabase.LoadAssetAtPath<ItemData>(BoltPackPath)));

            // Portefeuille : argent de départ d'EconomyConfig, puis récompenses de quête et ventes.
            var wallet = root.AddComponent<PlayerWallet>();
            SetReferences(wallet, ("economy", ShopsBuilder.LoadOrCreateEconomy()));

            // Sauvegarde : catalogues qui retrouvent objets, quêtes et notes par identifiant.
            var save = root.AddComponent<SaveManager>();
            SetReferences(save, ("items", AssetDatabase.LoadAssetAtPath<ItemDatabase>(ItemDatabasePath)));
            SetCatalog<QuestData>(save, "quests");
            SetCatalog<NoteData>(save, "notes");

            // Objets qui contiennent des notes ou des enregistrements : versés dans l'onglet Notes du PDA.
            root.AddComponent<ItemNoteArchiver>();

            // Points de vie (100, sans régénération).
            // PlayerAnimator la suit : la reprise après la mort remet le personnage debout.
            var health = root.AddComponent<PlayerHealth>();
            SetReferences(playerAnimator, ("health", health));

            // Objets à effet (soins) utilisés depuis l'inventaire, ou par le soin rapide (QuickHeal).
            var effectUser = root.AddComponent<ItemEffectUser>();
            SetReferences(effectUser, ("input", input));

            // Artefact porté (un seul) : effets sur la charge, les PV et résistances, l'endurance, la lampe,
            // le bruit des pas et la vitesse. L'inventaire est ajouté par la scène : cherché sur le joueur à l'exécution.
            var artifactEquip = root.AddComponent<ArtifactEquip>();
            SetReferences(artifactEquip,
                ("motor", motor),
                ("flashlight", flashlight),
                ("health", health),
                ("stamina", stamina));

            // Artefacts répulsifs (Éclat) : flash et décharge sur les IRepellable proches, charges limitées.
            // L'action UseArtifact (X / LB) décharge l'artefact porté.
            var repulsor = root.AddComponent<ArtifactRepulsor>();
            SetReferences(repulsor, ("input", input), ("equip", artifactEquip));

            // Lancer chargé depuis la main droite ; le BoltPool est cherché dans la scène.
            var hand = new GameObject("ThrowHand") { layer = playerLayer }.transform;
            hand.SetParent(root.transform, false);
            hand.localPosition = new Vector3(HandSide, HandHeight, HandForward);
            var thrower = root.AddComponent<BoltThrower>();
            SetReferences(thrower,
                ("input", input),
                ("pouch", pouch),
                ("hand", hand),
                ("viewCamera", cameraGo.GetComponent<Camera>()));
            var throwerSo = new SerializedObject(thrower);
            throwerSo.FindProperty("aimMask").intValue = ~(1 << playerLayer);
            throwerSo.FindProperty("releaseOnAnimationEvent").boolValue = true; // geste Throw de AC_Player
            throwerSo.ApplyModifiedPropertiesWithoutUndo();

            // Haut du corps : visée, charge et geste de lancer (couche UpperBody), Animation Event et
            // OnAnimatorIK relayés depuis l'objet de l'Animator.
            var relay = animator.gameObject.AddComponent<AnimatorEventRelay>();
            SetReferences(playerAnimator,
                ("input", input),
                ("thrower", thrower),
                ("relay", relay));

            // Tir en visée depuis le centre de l'écran (arme par défaut : Weapon_Pistol, Tools/Harmont/Build Weapons).
            var weaponData = AssetDatabase.LoadAssetAtPath<WeaponData>(DefaultWeaponPath);
            if (weaponData == null)
                Debug.LogWarning($"[Harmont] Build Player : {DefaultWeaponPath} absent (Tools/Harmont/Build Weapons) ; arme non assignée.");
            // Bouche de l'arme (devant la main droite, puis placée au bout du canon par WeaponAimRig) : origine du bruit, de GunshotFired et du flash.
            var muzzle = new GameObject("Muzzle") { layer = playerLayer }.transform;
            muzzle.SetParent(root.transform, false);
            muzzle.localPosition = new Vector3(HandSide, HandHeight, HandForward + MuzzleForward);
            var weaponController = root.AddComponent<WeaponController>();
            SetReferences(weaponController,
                ("input", input),
                ("weapon", weaponData),
                ("viewCamera", cameraGo.GetComponent<Camera>()),
                ("cameraController", cameraController),
                ("muzzle", muzzle));
            var weaponSo = new SerializedObject(weaponController);
            weaponSo.FindProperty("hitMask").intValue = ~(1 << playerLayer);
            weaponSo.FindProperty("reloadOnAnimationEvent").boolValue = true; // rechargements animés de AC_Player
            // Emplacements Weapon1 (pistolet) et Weapon2 (fusil).
            var secondWeapon = AssetDatabase.LoadAssetAtPath<WeaponData>(SecondWeaponPath);
            if (secondWeapon == null)
                Debug.LogWarning($"[Harmont] Build Player : {SecondWeaponPath} absent (Tools/Harmont/Build Weapons) ; emplacement 2 vide.");
            var slotsProp = weaponSo.FindProperty("slots");
            slotsProp.arraySize = 2;
            slotsProp.GetArrayElementAtIndex(0).objectReferenceValue = weaponData;
            slotsProp.GetArrayElementAtIndex(1).objectReferenceValue = secondWeapon;
            weaponSo.ApplyModifiedPropertiesWithoutUndo();
            // Visée, tir et rechargement animés (couche UpperBody) ; chargeur rempli à l'Animation Event.
            SetReferences(playerAnimator, ("weapon", weaponController));

            // Flash de bouche, étincelles et marques d'impact en pool (Tools/Harmont/Build Shot Effects).
            var shotEffects = root.AddComponent<ShotEffects>();
            SetReferences(shotEffects,
                ("weapon", weaponController),
                ("config", ShotEffectsBuilder.Build()));
            var shotConfig = AssetDatabase.LoadAssetAtPath<ShotEffectsConfig>(ShotEffectsBuilder.ConfigPath);

            // Son de tir ; volume réduit : la bouche est près de l'oreille et une rafale superpose ses coups.
            SetReferences(AddShotAudio(muzzle, 0.6f), ("weapon", weaponController));

            // Modèles d'armes (gen_weapons.py) dans la main droite ; seul celui de l'arme en main est affiché.
            var weaponModels = root.AddComponent<WeaponModels>();
            // Douilles éjectées par la fenêtre du modèle affiché.
            SetReferences(root.AddComponent<CasingEjector>(),
                ("weapon", weaponController), ("models", weaponModels), ("config", shotConfig));
            // Clic à vide et bruits du rechargement, sur l'arme.
            var handlingGo = new GameObject("WeaponHandling") { layer = playerLayer };
            handlingGo.transform.SetParent(muzzle, false);
            var handlingSource = handlingGo.AddComponent<AudioSource>();
            handlingSource.playOnAwake = false;
            handlingSource.spatialBlend = 1f;
            handlingSource.volume = 0.6f;
            handlingSource.minDistance = 3f; // caméra d'épaule
            handlingSource.maxDistance = 25f;
            handlingSource.dopplerLevel = 0f;
            SetReferences(handlingGo.AddComponent<WeaponHandlingAudio>(),
                ("weapon", weaponController), ("playerAnimator", playerAnimator));
            // Canon aligné sur le point visé et main gauche sur l'arme, après l'Animator.
            var aimRig = root.AddComponent<WeaponAimRig>();
            // Chargeur retiré, rangé et remplacé pendant le rechargement.
            var magazineSwap = root.AddComponent<MagazineSwap>();
            SetReferences(magazineSwap, ("animator", animator));
            SetReferences(aimRig,
                ("magazineSwap", magazineSwap),
                ("lean", lean),
                ("playerAnimator", playerAnimator),
                ("config", motorConfig),
                ("animator", animator),
                ("weapon", weaponController),
                ("models", weaponModels),
                ("thrower", thrower));
            CreateWeaponModels(weaponModels, aimRig, weaponController, animator, playerLayer,
                (weaponData, PistolModelPath), (secondWeapon, RifleModelPath));

            // Mort : le corps s’effondre et lâche une copie de l’arme.
            SetReferences(playerAnimator, ("ragdoll", RagdollBuilder.Add(root, animator)), ("weaponModels", weaponModels));
            SetReferences(root.AddComponent<BloodEffects>(), ("config", BloodBuilder.Build()));

            // Ramassage des boulons immobiles en marchant dessus (F reste possible).
            var autoPickup = root.AddComponent<BoltAutoPickup>();
            SetReferences(autoPickup, ("pouch", pouch), ("thrower", thrower));

            // Aperçu de trajectoire pendant la charge (LineRenderer en coordonnées monde).
            var previewGo = new GameObject("TrajectoryPreview", typeof(LineRenderer));
            previewGo.transform.SetParent(root.transform, false);
            var preview = previewGo.AddComponent<TrajectoryPreview>();
            SetReferences(preview, ("thrower", thrower));
            var previewSo = new SerializedObject(preview);
            previewSo.FindProperty("mask").intValue = ~(1 << playerLayer);
            previewSo.ApplyModifiedPropertiesWithoutUndo();

            return root;
        }

        static CinemachineCamera CreateVirtualCamera(string name, Transform parent, Vector3 localPosition, Transform follow)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var vcam = go.AddComponent<CinemachineCamera>();
            vcam.Follow = follow;
            go.AddComponent<CinemachineThirdPersonFollow>();
            return vcam;
        }

        /// <summary>Petite barre d'endurance en bas de l'écran (Canvas overlay), masquée par défaut.</summary>
        static (GameObject root, RectTransform fill) CreateStaminaBar(Transform parent)
        {
            var canvasGo = new GameObject("StaminaHUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(parent, false);
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var bg = CreateUiRect("StaminaBar", canvasGo.transform, new Color(0f, 0f, 0f, 0.5f));
            bg.anchorMin = bg.anchorMax = new Vector2(0.5f, 0f);
            bg.pivot = new Vector2(0.5f, 0f);
            bg.sizeDelta = new Vector2(StaminaBarWidth, StaminaBarHeight);
            bg.anchoredPosition = new Vector2(0f, StaminaBarBottomMargin);

            var fill = CreateUiRect("Fill", bg, new Color(0.85f, 0.8f, 0.6f, 0.9f));
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = fill.offsetMax = Vector2.zero;

            bg.gameObject.SetActive(false);
            return (bg.gameObject, fill);
        }

        /// <summary>Petite icône « kg » à droite de la barre d'endurance, affichée par PlayerMotor en surcharge.</summary>
        static GameObject CreateOverloadIcon(Transform canvas)
        {
            var icon = CreateUiRect("OverloadIcon", canvas, new Color(0f, 0f, 0f, 0.5f));
            icon.anchorMin = icon.anchorMax = new Vector2(0.5f, 0f);
            icon.pivot = new Vector2(0f, 0.5f);
            icon.sizeDelta = OverloadIconSize;
            icon.anchoredPosition = new Vector2(StaminaBarWidth * 0.5f + OverloadIconGap,
                StaminaBarBottomMargin + StaminaBarHeight * 0.5f);

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(icon, false);
            var labelRect = (RectTransform)labelGo.transform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
            var label = labelGo.GetComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = OverloadIconFontSize;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = new Color(0.85f, 0.65f, 0.35f, 0.9f);
            label.text = "kg";
            label.raycastTarget = false;

            icon.gameObject.SetActive(false);
            return icon.gameObject;
        }

        static RectTransform CreateUiRect(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return (RectTransform)go.transform;
        }

        /// <summary>
        /// Instancie SK_Stalker (prefab de modèle imbriqué) avec son Animator, son avatar Humanoid et AC_Player
        /// (construit par Build Animator s'il manque). Null en cas d'échec.
        /// </summary>
        static Animator CreateModel(Transform parent, int layer)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(ModelPath);
            if (model == null || avatar == null || !avatar.isValid || !avatar.isHuman)
            {
                Debug.LogError($"[Harmont] Build Player : {ModelPath} absent ou avatar Humanoid invalide (gen_stalker.py).");
                return null;
            }

            var controller = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(
                AnimatorBuilder.ControllerPath);
            if (controller == null)
                controller = AnimatorBuilder.Build();
            if (controller == null)
            {
                Debug.LogError($"[Harmont] Build Player : {AnimatorBuilder.ControllerPath} absent (Tools/Harmont/Build Animator).");
                return null;
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
            go.name = ModelName;
            go.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = layer;

            var animator = go.GetComponent<Animator>();
            if (animator == null)
                animator = go.AddComponent<Animator>();
            animator.avatar = avatar;
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false; // déplacement par PlayerMotor
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            return animator;
        }

        /// <summary>
        /// Pose chaque modèle d'arme sous l'os de la main droite, origine (poignée) au creux de la paume :
        /// en pose en T, canon dans l'axe de l'avant-bras, dessus de l'arme vers le pouce (avant du personnage),
        /// flanc droit contre la paume (AnimatorBuilder.HandGrip), au pistolet comme au fusil ; les mains du modèle sont
        /// sculptées sur cette prise. Note le bout du canon et la correction des clips Mixamo du fusil. Matériau M_Weapon (couleurs de sommet), couche du joueur.
        /// </summary>
        static void CreateWeaponModels(WeaponModels target, WeaponAimRig rig, WeaponController controller, Animator animator, int layer,
            params (WeaponData weapon, string modelPath)[] weapons)
        {
            Transform hand = FindBone(animator, HumanBodyBones.RightHand);
            Transform forearm = FindBone(animator, HumanBodyBones.RightLowerArm);
            if (hand == null || forearm == null)
            {
                Debug.LogError("[Harmont] Build Player : os RightHand / RightLowerArm introuvables ; armes non posées.");
                return;
            }

            var grip = new AnimatorBuilder.HandGrip(hand, forearm, FindBone(animator, HumanBodyBones.LeftHand),
                FindBone(animator, HumanBodyBones.LeftLowerArm));
            Material material = LoadOrUpdateWeaponMaterial();

            var so = new SerializedObject(target);
            so.FindProperty("controller").objectReferenceValue = controller;
            var entries = so.FindProperty("models");
            entries.arraySize = 0;
            foreach ((WeaponData weapon, string modelPath) in weapons)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
                if (weapon == null || prefab == null)
                {
                    Debug.LogWarning($"[Harmont] Build Player : {modelPath} ou son arme absent (gen_weapons.py, Build Weapons) ; modèle non posé.");
                    continue;
                }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, hand);
                go.name = prefab.name;
                go.transform.SetLocalPositionAndRotation(grip.WeaponPosition, grip.WeaponRotation);
                Quaternion clipCorrection = Quaternion.identity;
                if (weapon.AnimationSet == WeaponAnimationSet.Rifle && TryRifleClipGrip(animator, out Quaternion clipGrip))
                    clipCorrection = clipGrip * Quaternion.Inverse(grip.WeaponRotation);
                foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
                    t.gameObject.layer = layer;
                foreach (var renderer in go.GetComponentsInChildren<Renderer>(true))
                    renderer.sharedMaterial = material;
                go.SetActive(weapon == controller.Weapon);

                int index = entries.arraySize++;
                var entry = entries.GetArrayElementAtIndex(index);
                entry.FindPropertyRelative("weapon").objectReferenceValue = weapon;
                entry.FindPropertyRelative("model").objectReferenceValue = go;
                entry.FindPropertyRelative("muzzle").vector3Value = MuzzleOf(go);
                entry.FindPropertyRelative("clipCorrection").quaternionValue = clipCorrection;
                Transform magazine = go.transform.Find(prefab.name + "_Magazine");
                if (magazine == null)
                    Debug.LogError($"[Harmont] Build Player : chargeur absent de {modelPath} (relancer gen_weapons.py).");
                entry.FindPropertyRelative("magazine").objectReferenceValue = magazine;
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            var rigSo = new SerializedObject(rig);
            rigSo.FindProperty("leftHandFrame").quaternionValue = grip.LeftHandFrame;
            rigSo.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Son de tir 3D à la bouche d'une arme (joueur et PNJ).</summary>
        internal static ShotAudio AddShotAudio(Transform muzzle, float volume)
        {
            var source = muzzle.gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.volume = volume;
            source.minDistance = 8f; // un coup de feu porte plus loin qu'un cri
            source.maxDistance = 150f;
            source.dopplerLevel = 0f;
            return muzzle.gameObject.AddComponent<ShotAudio>();
        }

        /// <summary>Bout du canon dans le repère du modèle : centre des sommets les plus avancés.</summary>
        internal static Vector3 MuzzleOf(GameObject model)
        {
            var points = model.GetComponentsInChildren<MeshFilter>(true).SelectMany(f => f.sharedMesh.vertices
                .Select(v => model.transform.InverseTransformPoint(f.transform.TransformPoint(v)))).ToArray();
            float tip = points.Max(p => p.z);
            var end = new Bounds();
            bool first = true;
            foreach (Vector3 p in points.Where(p => p.z > tip - 0.002f))
            {
                if (first) end = new Bounds(p, Vector3.zero);
                else end.Encapsulate(p);
                first = false;
            }
            return end.center;
        }

        /// <summary>
        /// Orientation du fusil dans le repère de la main droite pour les clips Mixamo (visée, tir, rechargement), relevée sur la pose de visée au fusil (état RifleAim de
        /// AC_Player) : canon à l'horizontale dans la direction de la main droite vers la
        /// main gauche (garde-main), dessus vers le haut. Faux si l'état ou les os manquent.
        /// </summary>
        internal static bool TryRifleClipGrip(Animator animator, out Quaternion localRotation)
        {
            localRotation = Quaternion.identity;
            var controller = animator.runtimeAnimatorController as UnityEditor.Animations.AnimatorController;
            AnimationClip aim = controller == null ? null : controller.layers
                .Where(l => l.name == AnimatorBuilder.UpperBodyLayer)
                .SelectMany(l => l.stateMachine.states).Select(s => s.state)
                .FirstOrDefault(s => s.name == AnimatorBuilder.RifleAimState)?.motion as AnimationClip;
            if (aim == null)
            {
                Debug.LogWarning("[Harmont] Build Player : état RifleAim absent de AC_Player ; clips du fusil non corrigés.");
                return false;
            }

            var clone = Object.Instantiate(animator.gameObject);
            clone.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var cloneAnimator = clone.GetComponent<Animator>();
                clone.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                aim.SampleAnimation(clone, 0f);
                Transform hand = FindBone(cloneAnimator, HumanBodyBones.RightHand);
                Transform support = FindBone(cloneAnimator, HumanBodyBones.LeftHand);
                if (hand == null || support == null)
                    return false;

                Vector3 barrel = Vector3.ProjectOnPlane(support.position - hand.position, Vector3.up);
                if (barrel.sqrMagnitude < 1e-4f)
                    return false;
                Quaternion rotation = Quaternion.LookRotation(barrel.normalized, Vector3.up);
                localRotation = Quaternion.Inverse(hand.rotation) * rotation;
                return true;
            }
            finally
            {
                Object.DestroyImmediate(clone);
            }
        }

        internal static Transform FindBone(Animator animator, HumanBodyBones bone)
        {
            Transform t = animator.GetBoneTransform(bone);
            if (t != null) return t;
            string name = bone.ToString();
            foreach (Transform child in animator.GetComponentsInChildren<Transform>(true))
                if (child.name == name) return child;
            return null;
        }

        internal static Material LoadOrUpdateWeaponMaterial()
        {
            var shader = Shader.Find(RetroLitShader);
            var material = AssetDatabase.LoadAssetAtPath<Material>(WeaponMaterialPath);
            if (material == null)
            {
                material = new Material(shader != null ? shader : Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, WeaponMaterialPath);
            }
            else if (shader != null) material.shader = shader;
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_UseVertexColor", 1f);
            EditorUtility.SetDirty(material);
            return material;
        }

        static void SetReferences(Object target, params (string field, Object value)[] refs)
        {
            var so = new SerializedObject(target);
            foreach ((string field, Object value) in refs)
            {
                SerializedProperty prop = so.FindProperty(field);
                if (prop == null)
                {
                    Debug.LogError($"[Harmont] Build Player : champ « {field} » introuvable sur {target.GetType().Name}.");
                    continue;
                }
                prop.objectReferenceValue = value;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Remplit un tableau de tous les assets de ce type du projet, triés par chemin.</summary>
        static void SetCatalog<T>(Object target, string field) where T : ScriptableObject
        {
            string[] paths = AssetDatabase.FindAssets($"t:{typeof(T).Name}", new[] { "Assets/_Project" })
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(path => path, System.StringComparer.Ordinal).ToArray();
            var so = new SerializedObject(target);
            SerializedProperty array = so.FindProperty(field);
            array.arraySize = paths.Length;
            for (int i = 0; i < paths.Length; i++)
                array.GetArrayElementAtIndex(i).objectReferenceValue = AssetDatabase.LoadAssetAtPath<T>(paths[i]);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static T LoadOrCreate<T>(string path, System.Action<T> initialize) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;

            asset = ScriptableObject.CreateInstance<T>();
            initialize?.Invoke(asset);
            AssetDatabase.CreateAsset(asset, path);
            Debug.Log($"[Harmont] Build Player : {path} créé.");
            return asset;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            string parent = path.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
        }
    }
}

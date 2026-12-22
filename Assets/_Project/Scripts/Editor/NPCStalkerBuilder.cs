using Harmont.AI;
using Harmont.Combat;
using Harmont.Items;
using Harmont.Morale;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Prefabs/NPC_Stalker.prefab : NavMeshAgent, NPCLocomotion, NPCHealth (capsule du corps, sphère de tête
    /// sur l'os Head), NPCPerception (yeux sous l'os Head), HostileStalkerAI (ronde vide, voix 3D sous l'os Head), NPCWeapon (AK-74 dans la main droite, son de tir) et ShotEffects (flash), Model SK_Stalker_NPC animé par AC_Player ; crée les réglages ScriptableObjects/AI manquants.
    /// Réexécutable : écrase le prefab sans doublon, garde les réglages.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class NPCStalkerBuilder
    {
        const string MenuPath = "Tools/Harmont/Build NPC Stalker";
        public const string PrefabPath = "Assets/_Project/Prefabs/NPC_Stalker.prefab";
        const string ModelPath = "Assets/_Project/Art/Models/Characters/SK_Stalker_NPC.fbx";
        const string ConfigParent = "Assets/_Project/ScriptableObjects";
        const string ConfigFolder = ConfigParent + "/AI";
        const string LocomotionConfigPath = ConfigFolder + "/NPCLocomotionConfig.asset";
        const string HealthConfigPath = ConfigFolder + "/NPCHealthConfig.asset";
        const string PerceptionConfigPath = ConfigFolder + "/NPCPerceptionConfig.asset";
        const string HostileConfigPath = ConfigFolder + "/HostileStalkerConfig.asset";
        const string WeaponPath = "Assets/_Project/ScriptableObjects/Weapons/Weapon_AssaultRifle.asset";
        const string LootTablePath = "Assets/_Project/ScriptableObjects/Items/Loot/LootTable_Vautour.asset";
        const string LootConfigPath = "Assets/_Project/ScriptableObjects/Items/InventoryConfig_Crate.asset";
        const string CorpseName = "Vautour"; // « Fouiller Vautour »
        const string NpcLayer = "NPC";
        static readonly string[] OccluderLayers = { "Default", "Environment", "Interactable" }; // Interactable : portes

        static readonly string[] ShotLayers = { "Default", "Environment", "Interactable", "Player" };

        const float Height = 1.8f;
        const float Radius = 0.3f;
        const float BodyHeight = 1.5f;    // capsule du corps, sous la tête
        const float BodyRadius = 0.25f;
        const float HeadRadius = 0.13f;
        const float HeadCenter = 0.1f;    // m, centre de la tête au-dessus de l'os Head
        const float EyeForward = 0.1f;    // m, yeux devant le centre de la tête

        [MenuItem(MenuPath)]
        public static void Run()
        {
            int layer = LayerMask.NameToLayer(NpcLayer);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(ModelPath);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(AnimatorBuilder.ControllerPath);
            if (layer < 0 || model == null || avatar == null || !avatar.isHuman || controller == null)
            {
                Debug.LogError($"[Harmont] Build NPC Stalker : layer {NpcLayer} (Setup Project), {ModelPath} (gen_stalker.py) "
                    + $"ou {AnimatorBuilder.ControllerPath} (Build Animator) manquant.");
                return;
            }
            if (!AnimatorBuilder.TryReadNaturalSpeeds(controller, out Vector4 walkSpeeds, out Vector4 runSpeeds))
            {
                Debug.LogError("[Harmont] Build NPC Stalker : vitesses naturelles illisibles dans AC_Player (Build Animator).");
                return;
            }

            if (!AssetDatabase.IsValidFolder(ConfigFolder))
                AssetDatabase.CreateFolder(ConfigParent, "AI");
            var locomotionConfig = LoadOrCreate<NPCLocomotionConfig>(LocomotionConfigPath);
            var healthConfig = LoadOrCreate<NPCHealthConfig>(HealthConfigPath);
            var perceptionConfig = LoadOrCreate<NPCPerceptionConfig>(PerceptionConfigPath,
                c => c.occluders = LayerMask.GetMask(OccluderLayers));
            var hostileConfig = LoadOrCreate<HostileStalkerConfig>(HostileConfigPath);
            if (hostileConfig.weapon == null)
            {
                hostileConfig.weapon = AssetDatabase.LoadAssetAtPath<WeaponData>(WeaponPath);
                hostileConfig.shotMask = LayerMask.GetMask(ShotLayers);
                EditorUtility.SetDirty(hostileConfig);
                AssetDatabase.SaveAssetIfDirty(hostileConfig);
            }
            if (hostileConfig.weapon == null)
            {
                Debug.LogError($"[Harmont] Build NPC Stalker : {WeaponPath} manquant (Build Weapons).");
                return;
            }

            var root = new GameObject("NPC_Stalker");
            try
            {
                var agent = root.AddComponent<NavMeshAgent>();
                agent.radius = Radius;
                agent.height = Height;
                agent.baseOffset = 0f;

                var go = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                go.name = "Model";
                go.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                if (!go.TryGetComponent(out Animator animator))
                    animator = go.AddComponent<Animator>();
                animator.avatar = avatar;
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false; // déplacement par NavMeshAgent
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

                var body = root.AddComponent<CapsuleCollider>();
                body.center = new Vector3(0f, BodyHeight * 0.5f, 0f);
                body.height = BodyHeight;
                body.radius = BodyRadius;

                Transform headBone = animator.GetBoneTransform(HumanBodyBones.Head);
                if (headBone == null)
                {
                    Debug.LogError($"[Harmont] Build NPC Stalker : os Head introuvable dans {ModelPath}.");
                    return;
                }
                var headGo = new GameObject("HeadHitbox");
                headGo.transform.SetParent(headBone, false);
                headGo.transform.position = headBone.position + Vector3.up * HeadCenter;
                var head = headGo.AddComponent<SphereCollider>();
                head.radius = HeadRadius / headGo.transform.lossyScale.x;

                var health = root.AddComponent<NPCHealth>();
                health.Config = healthConfig;
                health.HeadCollider = head;

                var so = new SerializedObject(root.AddComponent<NPCLocomotion>());
                so.FindProperty("config").objectReferenceValue = locomotionConfig;
                so.FindProperty("animator").objectReferenceValue = animator;
                so.FindProperty("walkSpeeds").vector4Value = walkSpeeds;
                so.FindProperty("runSpeeds").vector4Value = runSpeeds;
                so.FindProperty("lean").objectReferenceValue = LeanBuilder.Add(root, BodyHeight);
                so.ApplyModifiedPropertiesWithoutUndo();

                // Pose de liaison : le PNJ regarde droit devant, les yeux aussi ; ils suivent ensuite la tête animée.
                var eyes = new GameObject("Eyes").transform;
                eyes.SetParent(headBone, false);
                eyes.SetPositionAndRotation(headGo.transform.position + root.transform.forward * EyeForward,
                    root.transform.rotation);
                var perceptionSo = new SerializedObject(root.AddComponent<NPCPerception>());
                perceptionSo.FindProperty("config").objectReferenceValue = perceptionConfig;
                perceptionSo.FindProperty("eyes").objectReferenceValue = eyes;
                perceptionSo.ApplyModifiedPropertiesWithoutUndo();

                var voiceGo = new GameObject("Voice");
                voiceGo.transform.SetParent(headBone, false);
                voiceGo.transform.position = eyes.position;
                var voice = voiceGo.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.spatialBlend = 1f;
                voice.minDistance = 5f; // un cri porte
                voice.maxDistance = 60f;
                voice.dopplerLevel = 0f;

                if (!AddWeapon(root, animator, hostileConfig.weapon)) return;

                // Ronde vide : à remplir dans la scène.
                var hostileSo = new SerializedObject(root.AddComponent<HostileStalkerAI>());
                hostileSo.FindProperty("config").objectReferenceValue = hostileConfig;
                hostileSo.FindProperty("voice").objectReferenceValue = voice;
                hostileSo.ApplyModifiedPropertiesWithoutUndo();

                // Mort : arme lâchée, corps qui s’effondre.
                if (RagdollBuilder.Add(root, animator) == null) return;
                root.AddComponent<NPCDeath>();
                SetBlood(root);
                if (!AddLoot(root)) return;
                root.AddComponent<MoralWitness>();
                var barksSo = new SerializedObject(root.AddComponent<NPCBarks>());
                barksSo.FindProperty("set").objectReferenceValue = BarksBuilder.LoadOrCreateVulture();
                barksSo.ApplyModifiedPropertiesWithoutUndo();

                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    t.gameObject.layer = layer;

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool success);
                if (success)
                    Debug.Log($"[Harmont] Build NPC Stalker : {PrefabPath} généré (tête à {headGo.transform.position.y:0.00} m).");
                else
                    Debug.LogError($"[Harmont] Build NPC Stalker : échec de l'enregistrement de {PrefabPath}.");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>Pose l'AK-74 sous la main droite comme Build Player (modèle en pose en T, à l'origine) ; faux s'il manque.</summary>
        static void SetBlood(GameObject root)
        {
            var so = new SerializedObject(root.AddComponent<BloodEffects>());
            so.FindProperty("config").objectReferenceValue = BloodBuilder.Build();
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Cadavre fouillable : cases d'une caisse, butin de la table des Vautours ; faux si un asset manque.</summary>
        static bool AddLoot(GameObject root)
        {
            var table = AssetDatabase.LoadAssetAtPath<LootTable>(LootTablePath);
            var config = AssetDatabase.LoadAssetAtPath<InventoryConfig>(LootConfigPath);
            if (table == null || config == null)
            {
                Debug.LogError($"[Harmont] Build NPC Stalker : {LootTablePath} (Build Loot Tables) ou {LootConfigPath} (Build Test Room) manquant.");
                return false;
            }
            var inventorySo = new SerializedObject(root.AddComponent<InventoryManager>());
            inventorySo.FindProperty("config").objectReferenceValue = config;
            inventorySo.ApplyModifiedPropertiesWithoutUndo();
            var containerSo = new SerializedObject(root.AddComponent<LootContainer>());
            containerSo.FindProperty("displayName").stringValue = CorpseName;
            containerSo.ApplyModifiedPropertiesWithoutUndo();
            var corpseSo = new SerializedObject(root.AddComponent<LootableCorpse>());
            corpseSo.FindProperty("table").objectReferenceValue = table;
            corpseSo.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        static bool AddWeapon(GameObject root, Animator animator, WeaponData weapon)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabBuilder.RifleModelPath);
            Transform hand = PlayerPrefabBuilder.FindBone(animator, HumanBodyBones.RightHand);
            if (prefab == null || hand == null
                || !PlayerPrefabBuilder.TryRifleClipGrip(animator, out Quaternion clipGrip))
            {
                Debug.LogError($"[Harmont] Build NPC Stalker : {PlayerPrefabBuilder.RifleModelPath} (gen_weapons.py), main droite ou état RifleAim (Build Animator) manquant.");
                return false;
            }
            var grip = new AnimatorBuilder.HandGrip(hand,
                PlayerPrefabBuilder.FindBone(animator, HumanBodyBones.RightLowerArm),
                PlayerPrefabBuilder.FindBone(animator, HumanBodyBones.LeftHand),
                PlayerPrefabBuilder.FindBone(animator, HumanBodyBones.LeftLowerArm));

            var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, hand);
            model.name = prefab.name;
            model.transform.SetLocalPositionAndRotation(grip.WeaponPosition, grip.WeaponRotation);
            Material material = PlayerPrefabBuilder.LoadOrUpdateWeaponMaterial();
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true)) renderer.sharedMaterial = material;

            var muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(model.transform, false);
            muzzle.localPosition = PlayerPrefabBuilder.MuzzleOf(model);
            ShotAudio audio = PlayerPrefabBuilder.AddShotAudio(muzzle, 1f);

            var effectsSo = new SerializedObject(root.AddComponent<ShotEffects>());
            ShotEffectsConfig shotConfig = ShotEffectsBuilder.Build();
            effectsSo.FindProperty("config").objectReferenceValue = shotConfig;
            effectsSo.ApplyModifiedPropertiesWithoutUndo();
            var casings = root.AddComponent<CasingEjector>();
            var casingsSo = new SerializedObject(casings);
            casingsSo.FindProperty("config").objectReferenceValue = shotConfig;
            casingsSo.ApplyModifiedPropertiesWithoutUndo();

            var so = new SerializedObject(root.AddComponent<NPCWeapon>());
            so.FindProperty("animator").objectReferenceValue = animator;
            so.FindProperty("weapon").objectReferenceValue = weapon;
            so.FindProperty("model").objectReferenceValue = model.transform;
            so.FindProperty("muzzle").objectReferenceValue = muzzle;
            so.FindProperty("shotAudio").objectReferenceValue = audio;
            so.FindProperty("casings").objectReferenceValue = casings;
            so.FindProperty("clipCorrection").quaternionValue = clipGrip * Quaternion.Inverse(grip.WeaponRotation);
            so.FindProperty("leftHandFrame").quaternionValue = grip.LeftHandFrame;
            so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        static T LoadOrCreate<T>(string path, System.Action<T> init = null) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            init?.Invoke(asset);
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}

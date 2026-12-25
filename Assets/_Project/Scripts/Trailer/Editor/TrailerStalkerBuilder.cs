using Harmont.Editor;
using Harmont.Items;
using Harmont.Player;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Harmont.Trailer.Editor
{
    /// <summary>
    /// (Ré)écrit Prefabs/Trailer/TrailerStalker.prefab : SK_Stalker animé par AC_Player et mené par
    /// <see cref="TrailerPuppet"/>, sans PlayerMotor, entrée ni collider, avec la lampe du joueur à la main droite
    /// (éteinte sauf lampOn). Lancé par Tools/Harmont/Trailer/Build All ; GUID conservé.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class TrailerStalkerBuilder
    {
        public const string PrefabPath = PrefabFolder + "/TrailerStalker.prefab";
        const string PrefabFolder = "Assets/_Project/Prefabs/Trailer";
        const string MotorConfigPath = "Assets/_Project/ScriptableObjects/Player/PlayerMotorConfig.asset";
        const string FlashlightConfigPath = "Assets/_Project/ScriptableObjects/Items/FlashlightConfig.asset";

        const float LampForward = 0.12f;     // m, du poignet au verre, le long de la main
        const float LampAimHeight = 1.4f;    // m, départ du regard que suit la lampe
        const float LampAimPitch = 6f;       // degrés vers le sol

        public static bool Build()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(AnimatorBuilder.ModelPath);
            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(AnimatorBuilder.ModelPath);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(AnimatorBuilder.ControllerPath);
            var motorConfig = AssetDatabase.LoadAssetAtPath<PlayerMotorConfig>(MotorConfigPath);
            var flashlightConfig = AssetDatabase.LoadAssetAtPath<FlashlightConfig>(FlashlightConfigPath);
            if (model == null || avatar == null || controller == null || motorConfig == null || flashlightConfig == null)
            {
                Debug.LogError("[Harmont] Trailer : SK_Stalker, AC_Player ou réglages du joueur absents (Tools/Harmont/Build Player).");
                return false;
            }
            if (!AnimatorBuilder.TryReadNaturalSpeeds(controller, out Vector4 walk, out Vector4 run))
            {
                Debug.LogError("[Harmont] Trailer : vitesses naturelles illisibles dans AC_Player (Tools/Harmont/Build Animator).");
                return false;
            }

            var root = new GameObject("TrailerStalker");
            try
            {
                var body = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                body.name = "Model";
                body.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                if (!body.TryGetComponent(out Animator animator)) animator = body.AddComponent<Animator>();
                animator.avatar = avatar;
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false; // déplacement par TrailerPuppet
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // foulée en place avant d'entrer dans le champ

                Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                Transform forearm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                if (hand == null || forearm == null)
                {
                    Debug.LogError("[Harmont] Trailer : main droite de SK_Stalker introuvable.");
                    return false;
                }

                var puppet = new SerializedObject(root.AddComponent<TrailerPuppet>());
                puppet.FindProperty("animator").objectReferenceValue = animator;
                puppet.FindProperty("config").objectReferenceValue = motorConfig;
                puppet.FindProperty("lamp").objectReferenceValue = AddLamp(root.transform, hand, forearm, flashlightConfig);
                puppet.FindProperty("walkSpeeds").vector4Value = walk;
                puppet.FindProperty("runSpeeds").vector4Value = run;
                puppet.ApplyModifiedPropertiesWithoutUndo();

                if (!AssetDatabase.IsValidFolder(PrefabFolder))
                    AssetDatabase.CreateFolder("Assets/_Project/Prefabs", "Trailer");
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool saved);
                if (!saved) Debug.LogError($"[Harmont] Trailer : échec de l'enregistrement de {PrefabPath}.");
                return saved;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>Lampe du joueur, sans entrée : au bout de la main, elle éclaire devant le corps et non selon le bras qui balance.</summary>
        static Flashlight AddLamp(Transform root, Transform hand, Transform forearm, FlashlightConfig config)
        {
            Transform aim = new GameObject("LampAim").transform;
            aim.SetParent(root, false);
            aim.SetLocalPositionAndRotation(new Vector3(0f, LampAimHeight, 0f), Quaternion.Euler(LampAimPitch, 0f, 0f));

            var go = new GameObject("Flashlight");
            go.transform.SetParent(hand, false);
            go.transform.SetPositionAndRotation(
                hand.position + (hand.position - forearm.position).normalized * LampForward, aim.rotation);
            var light = go.AddComponent<Light>();
            light.type = LightType.Spot;
            light.shadows = LightShadows.Soft;

            var flashlight = go.AddComponent<Flashlight>();
            var so = new SerializedObject(flashlight);
            so.FindProperty("config").objectReferenceValue = config;
            so.FindProperty("viewReference").objectReferenceValue = aim;
            so.FindProperty("startOn").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            go.SetActive(false); // TrailerPuppet l'active selon lampOn
            return flashlight;
        }
    }
}

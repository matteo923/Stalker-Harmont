using Harmont.Visitors;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace Harmont.Editor
{
    /// <summary>
    /// Crée ou met à jour Art/Materials/M_VisitorDust.mat (URP Particles/Unlit additif, lueur
    /// grise légèrement HDR pour accrocher le bloom) et (ré)écrit Prefabs/Visitor_Entity.prefab :
    /// ParticleSystem de fines poussières en nuage ellipsoïdal à hauteur d'homme, lente rotation
    /// orbitale, turbulence, scintillement par l'alpha, sans ombre ; VisitorVisualController ;
    /// NavMeshAgent désactivé (activé par l'IA une fois posé sur le NavMesh), VisitorWorldTrigger, VisitorAudioPresence et VisitorAI relié à
    /// ScriptableObjects/Visitors/VisitorConfig.asset (créé s'il est absent).
    /// Le matériau existant garde son GUID. Réexécutable.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class VisitorEntityBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Visitor Entity";
        const string PrefabFolder = "Assets/_Project/Prefabs";
        public const string PrefabPath = PrefabFolder + "/Visitor_Entity.prefab";
        const string MaterialsFolder = "Assets/_Project/Art/Materials";
        public const string MaterialPath = MaterialsFolder + "/M_VisitorDust.mat";
        const string ShaderName = "Universal Render Pipeline/Particles/Unlit";
        const string ParticleTextureName = "Default-Particle.psd";
        const string TargetModelPath = "Assets/_Project/Art/Models/SM_Visitor_Target.fbx";
        const string ConfigFolder = "Assets/_Project/ScriptableObjects/Visitors";
        public const string ConfigPath = ConfigFolder + "/VisitorConfig.asset";

        // Agent : gabarit d'un homme, sans évitement (il ne croise personne au loin).
        const float AgentRadius = 0.35f;
        const float AgentHeight = 1.8f;

        // Lueur du matériau : gris froid au-dessus de 1 pour un léger bloom en additif.
        static readonly Color DustGlow = new Color(2.6f, 2.7f, 2.8f, 1f);

        // Nuage : ellipsoïde ~1,9 m de haut centré à 1 m du sol.
        const float CloudCenterHeight = 1f;
        static readonly Vector3 CloudScale = new Vector3(0.9f, 1.9f, 0.9f);
        const float CloudRadius = 0.5f;

        const float BaseRate = 380f;
        const int BaseMaxParticles = 2000;
        const float BaseNoiseStrength = 0.12f;

        [MenuItem(MenuPath)]
        public static void Run()
        {
            Material material = LoadOrUpdateMaterial();
            if (material == null) return;
            VisitorConfig config = LoadOrCreateConfig();

            TestRoomBuilder.EnsureFolder(PrefabFolder);
            var root = new GameObject("Visitor_Entity");
            try
            {
                var particles = root.AddComponent<ParticleSystem>();
                ConfigureParticles(particles, material);

                var controller = root.AddComponent<VisitorVisualController>();
                var so = new SerializedObject(controller);
                so.FindProperty("baseRate").floatValue = BaseRate;
                so.FindProperty("baseMaxParticles").intValue = BaseMaxParticles;
                so.FindProperty("baseNoiseStrength").floatValue = BaseNoiseStrength;
                so.ApplyModifiedPropertiesWithoutUndo();
                BakeSilhouette(controller);
                controller.Apply();

                var agent = root.AddComponent<NavMeshAgent>();
                agent.radius = AgentRadius;
                agent.height = AgentHeight;
                agent.baseOffset = 0f;
                agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
                agent.autoBraking = true;
                agent.enabled = false;

                root.AddComponent<VisitorAI>().Initialize(config);
                root.AddComponent<VisitorWorldTrigger>();
                root.AddComponent<VisitorAudioPresence>();

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool success);
                if (success)
                    Debug.Log($"[Harmont] Build Visitor Entity : {PrefabPath} écrit.");
                else
                    Debug.LogError($"[Harmont] Build Visitor Entity : échec de l'écriture de {PrefabPath}.");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>Échantillonne la surface de SM_Visitor_Target (pieds à l'origine) dans le contrôleur.</summary>
        static void BakeSilhouette(VisitorVisualController controller)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(TargetModelPath);
            MeshFilter filter = model != null ? model.GetComponentInChildren<MeshFilter>() : null;
            if (filter == null || filter.sharedMesh == null)
            {
                Debug.LogError($"[Harmont] Build Visitor Entity : silhouette {TargetModelPath} introuvable ; condensation désactivée.");
                controller.BakeTargetPoints(null, Matrix4x4.identity);
                return;
            }

            Matrix4x4 meshToLocal = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            controller.BakeTargetPoints(filter.sharedMesh, meshToLocal);
            Debug.Log($"[Harmont] Build Visitor Entity : {controller.TargetPointCount} points de silhouette échantillonnés.");
        }

        static void ConfigureParticles(ParticleSystem particles, Material material)
        {
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = particles.main;
            main.duration = 6f;
            main.loop = true;
            main.prewarm = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.01f, 0.05f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.055f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = -0.004f; // dérive très légèrement vers le haut
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = BaseMaxParticles;

            var emission = particles.emission;
            emission.enabled = true;
            emission.rateOverTime = BaseRate;

            var shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = CloudRadius;
            shape.radiusThickness = 1f;
            shape.position = new Vector3(0f, CloudCenterHeight, 0f);
            shape.scale = CloudScale;

            var velocity = particles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.x = new ParticleSystem.MinMaxCurve(0f);
            velocity.y = new ParticleSystem.MinMaxCurve(0f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f);
            velocity.orbitalX = new ParticleSystem.MinMaxCurve(0f, 0f); // même mode que Y (exigé)
            velocity.orbitalY = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
            velocity.orbitalZ = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.orbitalOffsetY = new ParticleSystem.MinMaxCurve(CloudCenterHeight);
            velocity.radial = new ParticleSystem.MinMaxCurve(-0.06f); // garde le nuage compact

            var noise = particles.noise;
            noise.enabled = true;
            noise.strength = BaseNoiseStrength;
            noise.frequency = 0.8f;
            noise.scrollSpeed = 0.25f;
            noise.octaveCount = 2;
            noise.quality = ParticleSystemNoiseQuality.Medium;
            noise.damping = true;

            // Apparition et extinction douces, avec un scintillement au milieu de vie.
            var colorOverLifetime = particles.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f),
                    new GradientAlphaKey(0.45f, 0.45f), new GradientAlphaKey(1f, 0.65f),
                    new GradientAlphaKey(0f, 1f),
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);

            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.sortMode = ParticleSystemSortMode.None;
            renderer.minParticleSize = 0.002f; // reste visible au loin
            renderer.maxParticleSize = 0.08f;
        }

        /// <summary>Crée ScriptableObjects/Visitors/VisitorConfig.asset s'il est absent (valeurs par défaut).</summary>
        static VisitorConfig LoadOrCreateConfig()
        {
            var config = AssetDatabase.LoadAssetAtPath<VisitorConfig>(ConfigPath);
            if (config != null) return config;
            TestRoomBuilder.EnsureFolder(ConfigFolder);
            config = ScriptableObject.CreateInstance<VisitorConfig>();
            AssetDatabase.CreateAsset(config, ConfigPath);
            AssetDatabase.SaveAssets();
            return config;
        }

        /// <summary>Particles/Unlit transparent additif, disque doux intégré, lueur grise HDR.</summary>
        static Material LoadOrUpdateMaterial()
        {
            var shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                Debug.LogError($"[Harmont] Build Visitor Entity : shader {ShaderName} introuvable.");
                return null;
            }

            TestRoomBuilder.EnsureFolder(MaterialsFolder);
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            bool created = material == null;
            if (created) material = new Material(shader) { name = "M_VisitorDust" };
            else if (material.shader != shader) material.shader = shader;

            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 2f); // Additive
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.One);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetTexture("_BaseMap", AssetDatabase.GetBuiltinExtraResource<Texture2D>(ParticleTextureName));
            material.SetColor("_BaseColor", DustGlow);

            if (created) AssetDatabase.CreateAsset(material, MaterialPath);
            else EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
            return material;
        }
    }
}

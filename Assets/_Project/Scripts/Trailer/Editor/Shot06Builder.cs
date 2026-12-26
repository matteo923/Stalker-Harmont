using System.Collections.Generic;
using System.Linq;
using Harmont.Combat;
using Harmont.Core.Rendering;
using Harmont.Editor;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Timeline;

namespace Harmont.Trailer.Editor
{
    /// <summary>
    /// Plan 6, la révélation du titre (10 s), sans décor de jeu : la pancarte russe se balance devant le noir ; à 2,5 s un
    /// coup de feu hors champ la décroche et dévoile le logo, éclairé en rouge ; accroche à 4 s, sa suite à 6 s,
    /// titre tenu     /// jusqu'au fondu au noir à 9,8 s.
    /// Repère du plan : centre de la pancarte à l'origine, caméra dans l'axe -Z regardant vers +Z.
    /// </summary>
    public sealed class Shot06Builder : TrailerShotBuilder
    {
        const string SignModelPath = "Assets/_Project/Art/Models/SM_SignRu.fbx";
        const string SignTexturePath = "Assets/_Project/Art/Textures/T_SignRu.png";
        const string LogoModelPath = "Assets/_Project/Art/Models/SM_TitleLogo.fbx";
        const string LogoTexturePath = "Assets/_Project/Art/Textures/T_TitleLogo.png";
        const string LitShader = "Harmont/RetroLit";
        const string MistShader = "Universal Render Pipeline/Particles/Simple Lit";
        const string ParticleTexture = "Default-Particle.psd";
        const string ActionName = "Title Sign";

        // Chronologie (s de plan).
        internal const float FadeInDuration = 0.3f;
        internal const double WindEndTime = 1.5d; // silence jusqu'au tir
        internal const double ShotTime = 2.5d;
        internal const double FallTime = 2.55d;
        internal const double SlowStart = 2.6d;
        const double SlowEnd = 3.4d;
        const float SlowScale = 0.3f;
        const double TaglineTime = 4d;
        const double TaglineEndTime = 6d;
        internal const double FadeOutTime = 9.8d;
        const float ShakeForce = 0.12f;
        const float ShakeDuration = 0.2f;

        // Cadre : 3,1 m de large au niveau de la pancarte (2,2 m).
        static readonly Vector3 CameraPosition = new Vector3(0f, 0f, -4f);
        const float FieldOfView = 18.5f;

        // Anneaux : milieu, sous le haut du modèle (rayon + épaisseur, voir RING de gen_trailer_sign.py).
        const float RingCenterDrop = 0.049f;
        const float RingSlice = 0.03f;          // sommets retenus pour situer l'anneau en X

        // Chaînes : maillons ovales le long de Y, du haut de l'anneau jusqu'au-dessus du cadre.
        const float RingHook = 0.035f;          // du centre de l'anneau au contact avec le dernier maillon
        const int ChainLinks = 15;
        const float LinkPitch = 0.05f;
        const float LinkWidth = 0.038f;         // entre les axes du fil
        const float WireRadius = 0.0075f;
        const int LinkArc = 8;                  // segments par demi-tour
        const int WireSides = 8;
        const string ChainTexturePath = "Assets/_Project/Art/Textures/T_Concrete.png"; // grain neutre : teinté, acier terni
        static readonly Color ChainColor = new Color(0.85f, 0.83f, 0.8f);
        // Une lampe étroite par chaîne, de face : la lampe chaude ne les atteint pas.
        static readonly Vector3 ChainLampOffset = new Vector3(0f, 0.3f, -1.3f); // du milieu visible de la chaîne
        const float ChainLampHeight = 0.5f;
        const float ChainLampIntensity = 7f;
        const float ChainLampAngle = 26f;

        // Logo : caché en entier par les planches.
        const float LogoWidth = 2.1f;
        const float LogoDepth = 0.3f;           // m derrière la pancarte

        // Lumières.
        static readonly Color WarmColor = new Color(1f, 0.7f, 0.38f);
        static readonly Vector3 WarmPosition = new Vector3(-0.9f, 1.7f, -2f);
        const float WarmIntensity = 14f;
        const float WarmAngle = 50f;
        static readonly Color RedColor = new Color(1f, 0.09f, 0.05f);
        static readonly Vector3 RedPosition = new Vector3(-0.7f, -1.5f, -0.08f); // presque dans le plan de la pancarte : son avant reste chaud
        const float RedIntensity = 60f;
        const float RedAngle = 90f;
        const float LightRange = 8f;

        // Tir, venu de la droite.
        static readonly Vector3 ShotOrigin = new Vector3(3f, 0.6f, -2.5f);
        static readonly Vector3 Impact = new Vector3(0.95f, 0.17f, 0f);
        static readonly Vector3 FlashPosition = new Vector3(1.9f, 0.3f, -1f);
        const float FlashIntensity = 30f;
        static readonly Vector3 GlowPosition = new Vector3(1.45f, 0.2f, -0.4f);
        const float GlowSize = 2.2f;

        // Particules.
        static readonly Color MistColor = new Color(0.62f, 0.62f, 0.62f, 0.05f);
        static readonly Color DustColor = new Color(0.6f, 0.5f, 0.38f, 0.35f);
        const uint MistSeed = 6;
        const uint DustSeed = 16;

        static readonly Vector3 TaglinePosition = new Vector3(0f, -0.42f, LogoDepth);

        const float FogPriority = 20f;

        public override string ShotId => "P06_Revelation";
        protected override double Duration => 10d;
        protected override string DecorScenePath => null;

        protected override void BuildContent(TimelineAsset timeline, PlayableDirector director, CinemachineBrain brain)
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom; // aucun reflet : fond noir
            RenderSettings.reflectionIntensity = 0f;
            DisableFog();

            CreateVirtualCamera("VCam_Title", CameraPosition, Quaternion.identity, FieldOfView);
            Light warm = BuildSpot("Warm Lamp", WarmPosition, Vector3.zero, WarmColor, WarmIntensity, WarmAngle);
            warm.innerSpotAngle = WarmAngle * 0.3f;
            Light red = BuildSpot("Red Logo Light", RedPosition, Vector3.forward * LogoDepth, RedColor, RedIntensity, RedAngle);
            red.enabled = false;
            BuildLogo();

            Material mist = BuildMistMaterial();
            BuildMist(mist);
            BuildSign(director, red, mist);
            AddEvents(timeline);
        }

        static void AddEvents(TimelineAsset timeline)
        {
            float frame = 1f / (float)timeline.editorSettings.frameRate;
            AddEvent(timeline, 0d, TrailerEventType.Fade, 1f);
            AddEvent(timeline, frame, TrailerEventType.Fade, 0f, FadeInDuration - frame);
            AddEvent(timeline, ShotTime, TrailerEventType.Action, target: ActionName, argument: TrailerRevealAction.ShotArgument);
            AddEvent(timeline, ShotTime, TrailerEventType.Shake, ShakeForce, ShakeDuration);
            AddEvent(timeline, FallTime, TrailerEventType.Action, target: ActionName, argument: TrailerRevealAction.FallArgument);
            AddEvent(timeline, SlowStart, TrailerEventType.SlowMo, SlowScale, (float)(SlowEnd - SlowStart));
            AddEvent(timeline, TaglineTime, TrailerEventType.Action, target: ActionName, argument: TrailerRevealAction.TaglineArgument);
            AddEvent(timeline, TaglineEndTime, TrailerEventType.Action, target: ActionName, argument: TrailerRevealAction.TaglineEndArgument);
            // Une image de moins : la dernière du plan est tout à fait noire.
            AddEvent(timeline, FadeOutTime, TrailerEventType.Fade, 1f, (float)(timeline.fixedDuration - FadeOutTime) - frame);
        }

        // --- Pancarte et logo -------------------------------------------------------------------------

        static void BuildSign(PlayableDirector director, Light red, Material dustMaterial)
        {
            var root = new GameObject(ActionName);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SignModelPath));
            Mesh mesh = model.GetComponentInChildren<MeshFilter>().sharedMesh;
            Vector3 ring = RingCenter(mesh); // anneau de gauche à l'image, celui qui tient

            var hinge = new GameObject("Hinge");
            hinge.transform.SetParent(root.transform, false);
            hinge.transform.localPosition = ring;
            hinge.AddComponent<Rigidbody>().isKinematic = true; // corps mobile : ShotEffects n'y colle pas de marque

            model.transform.SetParent(hinge.transform, false);
            model.transform.SetLocalPositionAndRotation(-ring, Quaternion.Euler(0f, 180f, 0f)); // l'avant du modèle est +Z
            var renderer = model.GetComponentInChildren<MeshRenderer>();
            renderer.sharedMaterial = CreateMaterial("M_P06_SignRu", SignTexturePath);
            var collider = renderer.gameObject.AddComponent<BoxCollider>(); // seulement visé par le tir du plan
            collider.center = mesh.bounds.center;
            collider.size = mesh.bounds.size;

            var effects = root.AddComponent<ShotEffects>();
            var effectsData = new SerializedObject(effects);
            effectsData.FindProperty("config").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<ShotEffectsConfig>(ShotEffectsBuilder.ConfigPath);
            effectsData.ApplyModifiedPropertiesWithoutUndo();

            var flash = new GameObject("Shot Flash").AddComponent<Light>();
            flash.transform.SetParent(root.transform, false);
            flash.transform.localPosition = FlashPosition;
            flash.type = LightType.Point;
            flash.color = Color.white;
            flash.intensity = FlashIntensity;
            flash.range = LightRange;
            flash.shadows = LightShadows.None;
            flash.enabled = false;

            var action = new SerializedObject(root.AddComponent<TrailerRevealAction>());
            action.FindProperty("settings").objectReferenceValue =
                new SerializedObject(director.GetComponent<TrailerShotLoader>()).FindProperty("settings").objectReferenceValue;
            action.FindProperty("director").objectReferenceValue = director;
            action.FindProperty("hinge").objectReferenceValue = hinge.transform;
            action.FindProperty("effects").objectReferenceValue = effects;
            action.FindProperty("signCollider").objectReferenceValue = collider;
            action.FindProperty("shotOrigin").objectReferenceValue = BuildPoint("Shot Origin", root.transform, ShotOrigin);
            action.FindProperty("impactPoint").objectReferenceValue = BuildPoint("Impact Point", root.transform, Impact);
            action.FindProperty("flashLight").objectReferenceValue = flash;
            action.FindProperty("flashGlow").objectReferenceValue = BuildGlow(root.transform);
            action.FindProperty("logoLight").objectReferenceValue = red;
            action.FindProperty("dust").objectReferenceValue = BuildDust(root.transform, mesh.bounds.size, dustMaterial);
            Material steel = CreateMaterial("M_P06_Chain", ChainTexturePath);
            steel.SetColor("_BaseColor", ChainColor);
            Mesh link = BuildLinkMesh();
            action.FindProperty("heldChain").objectReferenceValue =
                BuildChain("Left Chain", root.transform, hinge.transform, Vector3.up * RingHook, link, steel);
            action.FindProperty("brokenChain").objectReferenceValue =
                BuildChain("Right Chain", root.transform, hinge.transform, new Vector3(-2f * ring.x, RingHook, 0f), link, steel);
            action.FindProperty("taglineAnchor").objectReferenceValue = BuildPoint("Tagline Anchor", root.transform, TaglinePosition);
            action.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Centre de l'anneau de gauche à l'image, modèle retourné vers la caméra (X inversé).</summary>
        static Vector3 RingCenter(Mesh mesh)
        {
            float top = mesh.bounds.max.y;
            float x = mesh.vertices.Where(v => v.x > 0f && v.y > top - RingSlice).Average(v => v.x);
            return new Vector3(-x, top - RingCenterDrop, 0f);
        }

        static TrailerChain BuildChain(string name, Transform parent, Transform sign, Vector3 hook, Mesh mesh, Material material)
        {
            var chain = new GameObject(name).AddComponent<TrailerChain>();
            chain.transform.SetParent(parent, false);
            Transform anchor = BuildPoint(name + " Hook", sign, hook);
            var data = new SerializedObject(chain);
            data.FindProperty("pitch").floatValue = LinkPitch;
            data.FindProperty("lowerAnchor").objectReferenceValue = anchor;
            SerializedProperty links = data.FindProperty("links");
            links.arraySize = ChainLinks;
            for (int i = 0; i < ChainLinks; i++)
            {
                var link = new GameObject($"Link_{i + 1:00}");
                link.transform.SetParent(chain.transform, false);
                link.transform.position = anchor.position + Vector3.up * (LinkPitch * (ChainLinks - i - 0.5f));
                link.AddComponent<MeshFilter>().sharedMesh = mesh;
                link.AddComponent<MeshRenderer>().sharedMaterial = material;
                links.GetArrayElementAtIndex(i).objectReferenceValue = link.transform;
            }
            data.ApplyModifiedPropertiesWithoutUndo();

            var aim = new Vector3(anchor.position.x, ChainLampHeight, 0f);
            Light lamp = BuildSpot(name + " Lamp", aim + ChainLampOffset, aim, WarmColor, ChainLampIntensity, ChainLampAngle);
            lamp.innerSpotAngle = 0f;
            lamp.shadows = LightShadows.None;
            return chain;
        }

        /// <summary>Fil rond le long d'un ovale, dans le plan XY : deux demi-tours reliés par deux brins droits.</summary>
        static Mesh BuildLinkMesh()
        {
            float radius = LinkWidth * 0.5f;
            float half = (LinkPitch + 2f * WireRadius) * 0.5f - radius; // du centre à celui d'un demi-tour
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            int rings = 2 * (LinkArc + 1);
            for (int i = 0; i <= rings; i++)
            {
                int k = i % rings;
                bool top = k <= LinkArc;
                float angle = Mathf.PI * (top ? k : k - 1) / LinkArc;
                var outward = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                Vector3 center = outward * radius + Vector3.up * (top ? half : -half);
                for (int side = 0; side <= WireSides; side++)
                {
                    float around = side * 2f * Mathf.PI / WireSides;
                    Vector3 normal = outward * Mathf.Cos(around) + Vector3.forward * Mathf.Sin(around);
                    vertices.Add(center + normal * WireRadius);
                    normals.Add(normal);
                    uvs.Add(new Vector2((float)i / rings, (float)side / WireSides * 0.25f));
                }
            }
            for (int i = 0; i < rings; i++)
                for (int side = 0; side < WireSides; side++)
                {
                    int a = i * (WireSides + 1) + side, b = a + WireSides + 1;
                    triangles.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
                }
            var mesh = new Mesh { name = "Mesh_P06_ChainLink" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        static Transform BuildPoint(string name, Transform parent, Vector3 position)
        {
            var point = new GameObject(name).transform;
            point.SetParent(parent, false);
            point.localPosition = position;
            return point;
        }

        static void BuildLogo()
        {
            var logo = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(LogoModelPath));
            Bounds bounds = logo.GetComponentInChildren<MeshFilter>().sharedMesh.bounds;
            float scale = LogoWidth / bounds.size.x;
            logo.transform.localScale = Vector3.one * scale;
            logo.transform.SetPositionAndRotation(new Vector3(0f, -bounds.center.y * scale, LogoDepth), Quaternion.Euler(0f, 180f, 0f));
            logo.GetComponentInChildren<MeshRenderer>().sharedMaterial = CreateMaterial("M_P06_TitleLogo", LogoTexturePath);
        }

        static Material CreateMaterial(string name, string texturePath)
        {
            var material = new Material(Shader.Find(LitShader)) { name = name };
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
            material.SetFloat("_AffineAmount", 0f); // en gros plan, la texture affine se tordrait
            return material;
        }

        // --- Lumières ---------------------------------------------------------------------------------

        static Light BuildSpot(string name, Vector3 position, Vector3 aim, Color color, float intensity, float angle)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetPositionAndRotation(position, Quaternion.LookRotation(aim - position));
            light.type = LightType.Spot;
            light.color = color;
            light.intensity = intensity;
            light.range = LightRange;
            light.spotAngle = angle;
            light.innerSpotAngle = angle * 0.6f;
            light.shadows = LightShadows.Soft;
            return light;
        }

        /// <summary>Halo de l'éclair, coupé par le bord droit du cadre.</summary>
        static Renderer BuildGlow(Transform parent)
        {
            GameObject glow = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(glow.GetComponent<Collider>());
            glow.name = "Shot Glow";
            glow.transform.SetParent(parent, false);
            glow.transform.localPosition = GlowPosition;
            glow.transform.localScale = Vector3.one * GlowSize;
            var renderer = glow.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<ShotEffectsConfig>(ShotEffectsBuilder.ConfigPath).flashMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.enabled = false;
            return renderer;
        }

        /// <summary>Le brouillard du profil par défaut griserait le fond : la brume de ce plan est en particules.</summary>
        static void DisableFog()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Volume_P06_NoFog";
            var fog = profile.Add<VolumetricFogVolume>();
            fog.name = nameof(VolumetricFogVolume);
            fog.density.Override(0f);
            var volume = new GameObject("ShotFogVolume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = FogPriority;
            volume.sharedProfile = profile;
        }

        // --- Particules -------------------------------------------------------------------------------

        /// <summary>Particule éclairée : invisible dans le noir, elle prend la teinte de chaque lampe.</summary>
        static Material BuildMistMaterial()
        {
            var material = new Material(Shader.Find(MistShader)) { name = "M_P06_Mist" };
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_SpecularHighlights", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetTexture("_BaseMap", AssetDatabase.GetBuiltinExtraResource<Texture2D>(ParticleTexture));
            return material;
        }

        static void BuildMist(Material material)
        {
            ParticleSystem system = CreateParticles("Mist", null, material, MistSeed);
            ParticleSystem.MainModule main = system.main;
            main.duration = 10f;
            main.loop = true;
            main.prewarm = true;
            main.playOnAwake = true;
            main.startLifetime = 10f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(1.6f, 2.8f);
            main.startColor = MistColor;
            main.maxParticles = 160;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 14f;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.position = new Vector3(0f, 0f, 0.3f);
            shape.scale = new Vector3(4.5f, 1.8f, 1.6f);
            ParticleSystem.VelocityOverLifetimeModule velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.x = new ParticleSystem.MinMaxCurve(0.03f, 0.1f);
            velocity.y = new ParticleSystem.MinMaxCurve(-0.01f, 0.03f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            FadeInAndOut(system);
        }

        /// <summary>Poussière tombée de la pancarte, sur toute sa largeur, au moment où elle se décroche.</summary>
        static ParticleSystem BuildDust(Transform parent, Vector3 signSize, Material material)
        {
            ParticleSystem system = CreateParticles("Sign Dust", parent, material, DustSeed);
            ParticleSystem.MainModule main = system.main;
            main.duration = 1f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.16f);
            main.startColor = DustColor;
            main.gravityModifier = 0.04f;
            main.maxParticles = 60;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 45) });
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(signSize.x, signSize.y * 0.8f, signSize.z);
            ParticleSystem.VelocityOverLifetimeModule velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
            velocity.y = new ParticleSystem.MinMaxCurve(-0.2f, 0.08f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.3f, 0f);
            FadeInAndOut(system);
            return system;
        }

        /// <summary>Graine fixe : mêmes particules à chaque lecture.</summary>
        static ParticleSystem CreateParticles(string name, Transform parent, Material material, uint seed)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            system.useAutoRandomSeed = false;
            system.randomSeed = seed;
            ParticleSystem.MainModule main = system.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return system;
        }

        static void FadeInAndOut(ParticleSystem system)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            ParticleSystem.ColorOverLifetimeModule color = system.colorOverLifetime;
            color.enabled = true;
            color.color = gradient;
        }
    }
}

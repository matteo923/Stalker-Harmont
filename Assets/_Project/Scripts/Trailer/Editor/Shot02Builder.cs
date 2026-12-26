using System.Collections.Generic;
using Harmont.Core.Rendering;
using Harmont.Items;
using Unity.Cinemachine;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;

namespace Harmont.Trailer.Editor
{
    /// <summary>
    /// Plan 2, le bar (5 s). De 0 à 2,5 s : la porte s'ouvre vers la salle sur le Stalker à contre-jour ; un projecteur froid
    /// derrière lui traverse les vitres dès la première image, face aux suspensions ambrées. De 2,5 à 5 s : gros plan sur
    /// le boulon couché dans un petit bol de métal sur le comptoir, la caméra tourne lentement autour, porte ouverte au fond.
    /// Les clients, debout en jeu, sont assis pour ce plan (TrailerSeating) ; le barman reste debout.
    /// La porte et les vitres du décor, opaques et sans Door, sont remplacées par des copies (TrailerDoorAction).
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public sealed class Shot02Builder : TrailerShotBuilder
    {
        const string DoorName = "SM_Bar_Door";
        const string DoorGlassName = "SM_Bar_DoorGlass";
        const string WindowGlassName = "SM_Bar_Glass";
        const string CounterName = "SM_Bar_Counter";
        const string GroundMaterialPath = "Assets/_Project/Art/Materials/M_Asphalt.mat";
        const string ActionName = "Shot Door";

        internal const double CutTime = 2.5d;

        // Porte.
        internal const double OpenTime = 0.3d;
        const float OpenSpeed = 70f;            // degrés/s : ouverte vers 1,7 s
        const float OpenAngle = 100f;

        // Écarts au seuil : x monde, y hauteur, z vers la rue (négatif : dans la salle).
        static readonly Vector3 DoorCamera = new Vector3(-0.35f, 1.35f, -4.7f);
        static readonly Vector3 DoorAim = new Vector3(0f, 1.2f, 0f);
        const float DoorFieldOfView = 36f;      // clients assis près des tables compris
        static readonly Vector3 StalkerOffset = new Vector3(0f, 0f, 0.95f);
        static readonly Vector3 ProjectorOffset = new Vector3(0.25f, 2.6f, 4.5f);
        static readonly Vector3 ProjectorAim = new Vector3(0f, 1f, -1f);
        static readonly Vector2 GroundSize = new Vector2(24f, 14f);
        const float GroundDrop = 0.02f;         // m sous le sol du bar

        // Clients assis : personnage, tabouret le plus proche côté allée, meuble devant lui.
        const string BarParts = "SM_Bar_";
        static readonly (string character, string stool, string surface, bool handOnThigh)[] Seats =
        {
            ("Tomas", "Stool_04", "Table_02", true),
            ("Client1", "Stool_02", "Table_01", false),
            ("Receleur", "Stool_08", "Table_03", true),
            ("Client3", "Stool_10", "Table_04", false),
            ("Client2", "BarStool_05", "Counter", false),
        };

        // Lumière froide.
        static readonly Color ColdLight = new Color(0.32f, 0.6f, 1f);
        const float ProjectorIntensity = 70f;
        const float ProjectorRange = 22f;
        const float ProjectorAngle = 75f;
        static readonly Color GlassTint = new Color(0.12f, 0.3f, 0.75f, 0.35f);
        const float GlassSmoothness = 0.9f;

        // Boulon : sur le comptoir, entre la radio et le barman ; la porte est dans l'axe au fond.
        static readonly Vector2 BoltOffset = new Vector2(-0.5f, 0.1f); // du centre du comptoir (x, z)
        const float BoltTilt = 58f;             // degrés depuis la verticale : la tête repose au-delà du bord
        const float BoltRadius = 0.0065f;       // tige filetée
        const float BoltLeanYaw = 65f;          // degrés, de l'axe de la porte vers la droite de l'image
        const float BowlShift = 0.018f;         // bol décalé : c'est le boulon qui est au centre du cadre

        // Bol, tourné autour de Y : (rayon, hauteur) en mètres, dessous puis dedans.
        const string BowlTexturePath = "Assets/_Project/Art/Textures/T_Concrete.png"; // grain neutre : teinté, étain terni
        static readonly Color BowlColor = new Color(0.5f, 0.52f, 0.52f);
        const float BowlTiling = 10f;           // répétitions par mètre
        const int BowlSides = 40;
        static readonly Vector2[] BowlOutside =
        {
            new Vector2(0f, 0f), new Vector2(0.024f, 0f), new Vector2(0.031f, 0.003f), new Vector2(0.037f, 0.009f),
            new Vector2(0.041f, 0.016f), new Vector2(0.043f, 0.0195f),
        };
        static readonly Vector2[] BowlInside =
        {
            new Vector2(0.041f, 0.0195f), new Vector2(0.039f, 0.016f), new Vector2(0.035f, 0.01f), new Vector2(0.03f, 0.005f),
            new Vector2(0.023f, 0.0025f), new Vector2(0f, 0.0025f),
        };
        const float BoltAimHeight = 0.026f;
        const float BoltDistance = 0.18f;
        const float BoltPitch = 10f;             // assez haut pour voir dans le bol
        const float BoltFieldOfView = 30f;
        const float OrbitStart = 24f;           // degrés, depuis l'axe boulon-porte
        const float OrbitEnd = 4f;

        // Éclairage du boulon, depuis le boulon dans l'axe de la porte (x droite, y haut, z vers la porte).
        static readonly Color AmberLight = new Color(1f, 0.74f, 0.44f); // celle des suspensions du bar
        static readonly Vector3 KeyOffset = new Vector3(-0.35f, 0.4f, -0.4f);
        const float KeyIntensity = 0.9f;
        static readonly Vector3 RimOffset = new Vector3(-0.3f, 0.3f, 0.5f);
        const float RimIntensity = 1.6f;
        const float BoltLightRange = 1.5f;
        const float BoltLightAngle = 24f;

        // Flou d'arrière-plan du gros plan (mètres depuis la caméra).
        const float BlurStart = 0.3f;
        const float BlurEnd = 2.5f;

        // Brume de ce plan seul, prioritaire sur celle du bar (10).
        const float FogDensity = 0.022f;
        const int FogSteps = 64;                // 32 au plus en jeu : trame visible dans les faisceaux
        const float FogLampScattering = 1f;
        static readonly Color FogColor = new Color(0.45f, 0.45f, 0.45f); // neutre : chaque lampe garde sa teinte
        const float FogPriority = 20f;

        public override string ShotId => "P02_Bar";
        protected override double Duration => 5d;
        protected override string DecorScenePath => "Assets/_Project/Scenes/Hub_BarBorscht.unity";

        protected override void BuildContent(TimelineAsset timeline, PlayableDirector director, CinemachineBrain brain)
        {
            Vector3 threshold, bolt;
            string[] replaced;
            Door door;
            Scene decor = EditorSceneManager.OpenPreviewScene(DecorScenePath);
            try
            {
                Transform leaf = Find(decor, DoorName);
                Transform leafGlass = Find(decor, DoorGlassName);
                Transform windows = Find(decor, WindowGlassName);
                Bounds leafBounds = leaf.GetComponent<MeshRenderer>().bounds;
                Bounds counter = Find(decor, CounterName).GetComponent<MeshRenderer>().bounds;

                threshold = new Vector3(leafBounds.center.x, leaf.position.y, leaf.position.z);
                bolt = new Vector3(counter.center.x + BoltOffset.x, counter.max.y, counter.center.z + BoltOffset.y);
                replaced = new[] { HierarchyPath(leaf), HierarchyPath(windows) };

                Material glass = BuildGlassMaterial();
                door = BuildDoor(leaf, leafGlass, leafBounds, glass);
                CopyRenderer(windows, null, glass);
                BuildSeating(decor);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(decor);
            }

            GameObject stalker = BuildStalker(threshold + StalkerOffset, threshold);
            BuildDoorAction(door, stalker, replaced);
            BuildOutside(threshold);
            BuildBolt(bolt, threshold);
            BuildFog();
            BuildCameras(timeline, director, brain, threshold, bolt);

            AddEvent(timeline, OpenTime, TrailerEventType.Action, target: ActionName);
        }

        // --- Porte ----------------------------------------------------------------------------------

        /// <summary>Copie de la porte du décor sur une charnière : le battant s'étend selon +X, comme l'attend Door.</summary>
        static Door BuildDoor(Transform leaf, Transform leafGlass, Bounds bounds, Material glass)
        {
            var root = new GameObject("Door");
            var hinge = new GameObject("Hinge");
            hinge.transform.SetParent(root.transform, false);
            bool towardMinusX = bounds.center.x < leaf.position.x;
            hinge.transform.SetPositionAndRotation(leaf.position, Quaternion.Euler(0f, towardMinusX ? 180f : 0f, 0f));
            hinge.AddComponent<Rigidbody>().isKinematic = true;
            CopyRenderer(leaf, hinge.transform);
            CopyRenderer(leafGlass, hinge.transform, glass);

            var door = root.AddComponent<Door>();
            var data = new SerializedObject(door);
            data.FindProperty("hinge").objectReferenceValue = hinge.transform;
            data.FindProperty("openAngle").floatValue = OpenAngle;
            data.FindProperty("speed").floatValue = OpenSpeed;
            data.ApplyModifiedPropertiesWithoutUndo();
            return door;
        }

        /// <summary>Maillage du décor à la même place, sans ses colliders ni ses composants de jeu.</summary>
        static void CopyRenderer(Transform source, Transform parent, Material material = null)
        {
            var copy = new GameObject(source.name) { layer = source.gameObject.layer };
            copy.transform.SetPositionAndRotation(source.position, source.rotation);
            copy.transform.localScale = source.lossyScale;
            copy.transform.SetParent(parent, true);
            copy.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            var from = source.GetComponent<MeshRenderer>();
            var renderer = copy.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = from.sharedMaterials;
            renderer.shadowCastingMode = from.shadowCastingMode;
            if (material != null) renderer.sharedMaterial = material;
        }

        /// <summary>Vitre transparente : celle du bar est opaque et cacherait le projecteur.</summary>
        static Material BuildGlassMaterial()
        {
            var glass = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "M_P02_Glass" };
            glass.SetFloat("_Surface", 1f);
            glass.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            glass.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            glass.SetFloat("_ZWrite", 0f);
            glass.SetOverrideTag("RenderType", "Transparent");
            glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            glass.renderQueue = (int)RenderQueue.Transparent;
            glass.SetColor("_BaseColor", GlassTint);
            glass.SetFloat("_Smoothness", GlassSmoothness);
            return glass;
        }

        static void BuildDoorAction(Door door, GameObject opener, string[] replaced)
        {
            var action = new SerializedObject(new GameObject(ActionName).AddComponent<TrailerDoorAction>());
            action.FindProperty("door").objectReferenceValue = door;
            action.FindProperty("opener").objectReferenceValue = opener;
            SerializedProperty paths = action.FindProperty("replacedDecor");
            paths.arraySize = replaced.Length;
            for (int i = 0; i < replaced.Length; i++) paths.GetArrayElementAtIndex(i).stringValue = replaced[i];
            action.ApplyModifiedPropertiesWithoutUndo();
        }

        // --- Clients --------------------------------------------------------------------------------

        static void BuildSeating(Scene decor)
        {
            var seating = new SerializedObject(new GameObject("Shot Seating").AddComponent<TrailerSeating>());
            SerializedProperty seats = seating.FindProperty("seats");
            seats.arraySize = Seats.Length;
            for (int i = 0; i < Seats.Length; i++)
            {
                (string character, string stool, string surface, bool handOnThigh) = Seats[i];
                Bounds seat = Find(decor, BarParts + stool).GetComponent<MeshRenderer>().bounds;
                SerializedProperty data = seats.GetArrayElementAtIndex(i);
                data.FindPropertyRelative("character").stringValue = HierarchyPath(Find(decor, character));
                data.FindPropertyRelative("position").vector3Value = new Vector3(seat.center.x, seat.max.y, seat.center.z);
                data.FindPropertyRelative("surfaceHeight").floatValue =
                    Find(decor, BarParts + surface).GetComponent<MeshRenderer>().bounds.max.y;
                data.FindPropertyRelative("handOnThigh").boolValue = handOnThigh;
            }
            seating.ApplyModifiedPropertiesWithoutUndo();
        }

        // --- Dehors ---------------------------------------------------------------------------------

        /// <summary>Un seul point de trajet : la marionnette reste sur place, à l'idle, lampe éteinte.</summary>
        static GameObject BuildStalker(Vector3 position, Vector3 lookAt)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TrailerStalkerBuilder.PrefabPath);
            var stalker = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            stalker.transform.SetPositionAndRotation(position, Quaternion.LookRotation(lookAt - position));
            var puppet = new SerializedObject(stalker.GetComponent<TrailerPuppet>());
            SerializedProperty points = puppet.FindProperty("points");
            points.arraySize = 1;
            points.GetArrayElementAtIndex(0).vector3Value = position;
            puppet.ApplyModifiedPropertiesWithoutUndo();
            return stalker;
        }

        /// <summary>Projecteur froid derrière le Stalker, et le sol qu'il éclaire : le décor s'arrête aux murs du bar.</summary>
        static void BuildOutside(Vector3 threshold)
        {
            Vector3 position = threshold + ProjectorOffset;
            var projector = new GameObject("Cold Projector").AddComponent<Light>();
            projector.transform.SetPositionAndRotation(position, Quaternion.LookRotation(threshold + ProjectorAim - position));
            projector.type = LightType.Spot;
            projector.color = ColdLight;
            projector.intensity = ProjectorIntensity;
            projector.range = ProjectorRange;
            projector.spotAngle = ProjectorAngle;
            projector.innerSpotAngle = ProjectorAngle * 0.6f;
            projector.shadows = LightShadows.Soft;

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane); // 10 × 10 m
            Object.DestroyImmediate(ground.GetComponent<Collider>());
            ground.name = "Outside Ground";
            ground.transform.position = threshold + new Vector3(0f, -GroundDrop, GroundSize.y * 0.5f);
            ground.transform.localScale = new Vector3(GroundSize.x * 0.1f, 1f, GroundSize.y * 0.1f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(GroundMaterialPath);
        }

        // --- Boulon ---------------------------------------------------------------------------------

        static void BuildBolt(Vector3 position, Vector3 threshold)
        {
            var bolt = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(BoltModelPath));
            var renderer = bolt.GetComponentInChildren<MeshRenderer>();
            renderer.sharedMaterial = CreateBoltMaterial("M_P02_BoltHero");

            Vector3 toDoor = threshold - position;
            toDoor.y = 0f;
            Quaternion axis = Quaternion.LookRotation(toDoor);
            Vector3 lean = axis * Quaternion.Euler(0f, BoltLeanYaw, 0f) * Vector3.forward;
            Vector3 bowl = position - lean * BowlShift;
            BuildBowl(bowl);

            // Le bas de la tige touche le fond, son dessous repose sur le bord ; le nœud (+Z du modèle) est au-dessus.
            float tilt = BoltTilt * Mathf.Deg2Rad, floor = BowlInside[^1].y;
            Vector2 rim = BowlInside[0];
            float foot = rim.x - (rim.y - floor) * Mathf.Tan(tilt) - BoltRadius * Mathf.Cos(tilt);
            bolt.transform.SetPositionAndRotation(bowl + lean * foot + Vector3.up * (floor + BoltRadius * Mathf.Sin(tilt)),
                Quaternion.LookRotation(-lean) * Quaternion.Euler(-BoltTilt, 0f, 0f));
            BuildBoltLight("Bolt Key", position, axis * KeyOffset, AmberLight, KeyIntensity);
            BuildBoltLight("Bolt Rim", position, axis * RimOffset, ColdLight, RimIntensity);
        }

        static void BuildBowl(Vector3 position)
        {
            var bowl = new GameObject("Bolt Bowl");
            bowl.transform.position = position;
            bowl.AddComponent<MeshFilter>().sharedMesh = BuildBowlMesh();
            var material = new Material(Shader.Find("Harmont/RetroLit")) { name = "M_P02_Bowl" };
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(BowlTexturePath));
            material.SetColor("_BaseColor", BowlColor);
            material.SetFloat("_AffineAmount", 0f); // en gros plan, la texture affine se tordrait
            bowl.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        /// <summary>Dessous, bord et dedans ont leurs propres sommets : arête nette au bord, parois lisses.</summary>
        static Mesh BuildBowlMesh()
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            void Revolve(Vector2[] profile)
            {
                int first = vertices.Count;
                foreach (Vector2 point in profile)
                    for (int side = 0; side <= BowlSides; side++)
                    {
                        float angle = side * 2f * Mathf.PI / BowlSides;
                        var vertex = new Vector3(Mathf.Cos(angle) * point.x, point.y, Mathf.Sin(angle) * point.x);
                        vertices.Add(vertex);
                        uvs.Add(new Vector2(vertex.x, vertex.z) * BowlTiling);
                    }
                for (int ring = 0; ring < profile.Length - 1; ring++)
                    for (int side = 0; side < BowlSides; side++)
                    {
                        int a = first + ring * (BowlSides + 1) + side, b = a + BowlSides + 1;
                        triangles.AddRange(new[] { a, b, a + 1, b, b + 1, a + 1 });
                    }
            }
            Revolve(BowlOutside);
            Revolve(new[] { BowlOutside[^1], BowlInside[0] });
            Revolve(BowlInside);

            var mesh = new Mesh { name = "Mesh_P02_Bowl" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        static void BuildBoltLight(string name, Vector3 bolt, Vector3 offset, Color color, float intensity)
        {
            var light = new GameObject(name).AddComponent<Light>();
            Vector3 aim = Vector3.up * BoltAimHeight - offset;
            light.transform.SetPositionAndRotation(bolt + offset, Quaternion.LookRotation(aim));
            light.type = LightType.Spot;
            light.color = color;
            light.intensity = intensity;
            light.range = BoltLightRange;
            light.spotAngle = BoltLightAngle;
            light.innerSpotAngle = 0f; // halo fondu sur le comptoir
            // Biais réduits : ceux du pipeline décolleraient l'ombre d'un objet de 5 cm.
            light.shadows = LightShadows.Soft;
            light.shadowNearPlane = 0.1f;
            light.shadowBias = 0.05f;
            light.shadowNormalBias = 0.05f;
            light.GetUniversalAdditionalLightData().usePipelineSettings = false;
        }

        // --- Caméras et brume -----------------------------------------------------------------------

        static void BuildCameras(TimelineAsset timeline, PlayableDirector director, CinemachineBrain brain, Vector3 threshold, Vector3 bolt)
        {
            Vector3 position = threshold + DoorCamera;
            CinemachineCamera doorCamera = CreateVirtualCamera("VCam_Door", position,
                Quaternion.LookRotation(threshold + DoorAim - position), DoorFieldOfView);
            doorCamera.Priority = 1; // déjà en place si le Brain s'évalue avant la Timeline

            // Le support porte l'Animator, le pivot tourne, la caméra regarde le pivot.
            var orbit = new GameObject("Bolt Orbit");
            orbit.transform.position = bolt + Vector3.up * BoltAimHeight;
            var pivot = new GameObject("Pivot");
            pivot.transform.SetParent(orbit.transform, false);
            Vector3 toDoor = threshold - bolt;
            float doorYaw = Mathf.Atan2(toDoor.x, toDoor.z) * Mathf.Rad2Deg;
            pivot.transform.localRotation = Quaternion.Euler(0f, doorYaw + OrbitStart, 0f);
            CinemachineCamera boltCamera = CreateVirtualCamera("VCam_Bolt", Vector3.zero, Quaternion.identity, BoltFieldOfView);
            Quaternion pitch = Quaternion.Euler(BoltPitch, 0f, 0f);
            boltCamera.transform.SetParent(pivot.transform, false);
            boltCamera.transform.SetLocalPositionAndRotation(pitch * Vector3.back * BoltDistance, pitch);
            boltCamera.gameObject.AddComponent<CinemachineVolumeSettings>().Profile = BuildBlur();

            var track = timeline.CreateTrack<AnimationTrack>("Bolt Orbit");
            track.CreateInfiniteClip("Bolt Orbit");
            float end = (float)timeline.fixedDuration;
            SetCurve(track.infiniteClip, pivot.name, "localEulerAnglesRaw.x", AnimationCurve.Constant(0f, end, 0f));
            SetCurve(track.infiniteClip, pivot.name, "localEulerAnglesRaw.y",
                AnimationCurve.Linear((float)CutTime, doorYaw + OrbitStart, end, doorYaw + OrbitEnd));
            SetCurve(track.infiniteClip, pivot.name, "localEulerAnglesRaw.z", AnimationCurve.Constant(0f, end, 0f));
            EditorUtility.SetDirty(track.infiniteClip);
            director.SetGenericBinding(track, orbit.AddComponent<Animator>());

            var cameras = timeline.CreateTrack<CinemachineTrack>("Cameras");
            director.SetGenericBinding(cameras, brain);
            AddCamera(cameras, director, doorCamera, 0d, CutTime);
            AddCamera(cameras, director, boltCamera, CutTime, timeline.fixedDuration - CutTime);
        }

        static VolumeProfile BuildBlur()
        {
            VolumeProfile profile = CreateProfile("Volume_P02_Blur");
            var blur = AddOverride<DepthOfField>(profile);
            blur.mode.Override(DepthOfFieldMode.Gaussian);
            blur.gaussianStart.Override(BlurStart);
            blur.gaussianEnd.Override(BlurEnd);
            blur.gaussianMaxRadius.Override(1.5f);
            return profile;
        }

        static void BuildFog()
        {
            VolumeProfile profile = CreateProfile("Volume_P02_Fog");
            var fog = AddOverride<VolumetricFogVolume>(profile);
            fog.density.Override(FogDensity);
            fog.steps.Override(FogSteps);
            fog.color.Override(FogColor);
            fog.additionalLightsScattering.Override(FogLampScattering);

            var volume = new GameObject("ShotFogVolume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = FogPriority;
            volume.sharedProfile = profile;
        }

        static VolumeProfile CreateProfile(string name)
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = name;
            return profile;
        }

        static T AddOverride<T>(VolumeProfile profile) where T : VolumeComponent
        {
            T component = profile.Add<T>();
            component.name = typeof(T).Name;
            return component;
        }
    }
}

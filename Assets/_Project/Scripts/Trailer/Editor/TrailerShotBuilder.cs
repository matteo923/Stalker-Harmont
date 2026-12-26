using System.Linq;
using Harmont.Core.Rendering;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using UnityEngine.UI;

namespace Harmont.Trailer.Editor
{
    /// <summary>
    /// Base d'un plan du trailer : (ré)écrit Scenes/Trailer/Trailer_&lt;ShotId&gt;.unity et sa Timeline .playable de même nom
    /// (GUID conservé), avec caméra du plan (CinemachineBrain), caméra noire et bandes, PlayableDirector, chargeur de décor et
    /// récepteur d'événements (voile noir, source de secousses).
    /// Un plan dérive de cette classe et ajoute son contenu dans <see cref="BuildContent"/> ; TrailerBuilder trouve seul
    /// les classes dérivées.
    /// </summary>
    public abstract class TrailerShotBuilder
    {
        public const string SceneFolder = "Assets/_Project/Scenes/Trailer";
        const string ScenePrefix = "Trailer_";
        protected const string BoltModelPath = "Assets/_Project/Art/Models/SM_BoltHero.fbx";
        const string BoltTexturePath = "Assets/_Project/Art/Textures/T_BoltHero.png";
        const string RetroLitShader = "Harmont/RetroLit";

        const float BackgroundDepth = -100f;
        const int BackgroundLayer = 1; // TransparentFX : seule la caméra noire y lit les Volumes
        const float NearClip = 0.05f;
        const int VeilSortingOrder = 1000; // au-dessus de toute interface du plan
        const float DefaultScreenAspect = 16f / 9f;

        /// <summary>Identifiant du plan, repris dans le nom des fichiers (« P00_Test »).</summary>
        public abstract string ShotId { get; }
        /// <summary>Durée du plan, en secondes.</summary>
        protected abstract double Duration { get; }
        /// <summary>Chemin de la scène de décor chargée en additif ; null si le plan n'en a pas.</summary>
        protected abstract string DecorScenePath { get; }
        /// <summary>Objets du décor (nom ou chemin) masqués dans ce plan seulement.</summary>
        protected virtual string[] HiddenDecor => System.Array.Empty<string>();

        public string ScenePath => $"{SceneFolder}/{ScenePrefix}{ShotId}.unity";
        string TimelinePath => $"{SceneFolder}/{ScenePrefix}{ShotId}.playable";

        /// <summary>Contenu propre au plan : caméras Cinemachine, objets, pistes. La Timeline reçue est vide, à la bonne durée.</summary>
        protected abstract void BuildContent(TimelineAsset timeline, PlayableDirector director, CinemachineBrain brain);

        /// <summary>Remplace la scène ouverte : l'appelant a déjà proposé de l'enregistrer.</summary>
        public bool Build(string settingsPath)
        {
            if (!string.IsNullOrEmpty(DecorScenePath) && AssetDatabase.LoadAssetAtPath<SceneAsset>(DecorScenePath) == null)
            {
                Debug.LogError($"[Harmont] Trailer {ShotId} : décor {DecorScenePath} introuvable.");
                return false;
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = null;
            // Chargé ici : l'ouverture d'une scène décharge les assets que rien n'utilise encore.
            var settings = AssetDatabase.LoadAssetAtPath<TrailerSettings>(settingsPath);

            TimelineAsset timeline = LoadOrCreateTimeline(settings);
            Camera shotCamera = BuildShotCamera(settings);
            Camera background = BuildBackgroundCamera();

            var shot = new GameObject("Shot");
            var director = shot.AddComponent<PlayableDirector>();
            director.playableAsset = timeline;
            director.playOnAwake = false; // lancé par le chargeur, décor en place
            director.extrapolationMode = DirectorWrapMode.None;

            var loader = new SerializedObject(shot.AddComponent<TrailerShotLoader>());
            loader.FindProperty("settings").objectReferenceValue = settings;
            loader.FindProperty("director").objectReferenceValue = director;
            loader.FindProperty("shotCamera").objectReferenceValue = shotCamera;
            loader.FindProperty("decorScenePath").stringValue = DecorScenePath ?? string.Empty;
            SerializedProperty hidden = loader.FindProperty("hiddenDecor");
            hidden.arraySize = HiddenDecor.Length;
            for (int i = 0; i < HiddenDecor.Length; i++) hidden.GetArrayElementAtIndex(i).stringValue = HiddenDecor[i];
            loader.ApplyModifiedPropertiesWithoutUndo();

            var letterbox = new SerializedObject(shot.AddComponent<TrailerLetterbox>());
            letterbox.FindProperty("settings").objectReferenceValue = settings;
            letterbox.FindProperty("shotCamera").objectReferenceValue = shotCamera;
            letterbox.FindProperty("backgroundCamera").objectReferenceValue = background;
            letterbox.ApplyModifiedPropertiesWithoutUndo();

            var receiver = new SerializedObject(shot.AddComponent<TrailerEventReceiver>());
            receiver.FindProperty("director").objectReferenceValue = director;
            receiver.FindProperty("veil").objectReferenceValue = BuildVeil();
            receiver.FindProperty("impulseSource").objectReferenceValue = BuildImpulseSource(shot);
            receiver.ApplyModifiedPropertiesWithoutUndo();

            BuildContent(timeline, director, shotCamera.GetComponent<CinemachineBrain>());
            TrailerAudioBuilder.AddAudio(ShotId, timeline, director);
            EditorUtility.SetDirty(timeline);

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                Debug.LogError($"[Harmont] Trailer {ShotId} : échec de l'enregistrement de {ScenePath}.");
                return false;
            }
            AssetDatabase.SaveAssets();
            return true;
        }

        TimelineAsset LoadOrCreateTimeline(TrailerSettings settings)
        {
            var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(TimelinePath);
            if (timeline == null)
            {
                timeline = ScriptableObject.CreateInstance<TimelineAsset>();
                AssetDatabase.CreateAsset(timeline, TimelinePath);
            }
            foreach (TrackAsset track in timeline.GetRootTracks().ToArray()) timeline.DeleteTrack(track);
            if (timeline.markerTrack == null) timeline.CreateMarkerTrack();
            foreach (IMarker marker in timeline.markerTrack.GetMarkers().ToArray()) timeline.markerTrack.DeleteMarker(marker);
            // DeleteMarker laisse le marqueur dans le fichier .playable.
            foreach (Marker marker in AssetDatabase.LoadAllAssetsAtPath(TimelinePath).OfType<Marker>()) Object.DestroyImmediate(marker, true);

            timeline.editorSettings.frameRate = settings.FrameRate;
            timeline.durationMode = TimelineAsset.DurationMode.FixedLength; // une Timeline vide durerait 0 s
            timeline.fixedDuration = Duration;
            return timeline;
        }

        static Camera BuildShotCamera(TrailerSettings settings)
        {
            var go = new GameObject("Shot Camera") { tag = "MainCamera" };
            var camera = go.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.nearClipPlane = NearClip;
            camera.rect = TrailerLetterbox.ComputeRect(DefaultScreenAspect, settings.AspectRatio);
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            go.AddComponent<AudioListener>();
            go.AddComponent<RetroResolution>(); // celle du jeu est dans le HUD, éteint avec lui
            var brain = go.AddComponent<CinemachineBrain>();
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);
            return camera;
        }

        static Camera BuildBackgroundCamera()
        {
            var go = new GameObject("Black Background") { layer = BackgroundLayer };
            var camera = go.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.cullingMask = 0;
            camera.depth = BackgroundDepth;
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            data.volumeLayerMask = 1 << BackgroundLayer;
            return camera;
        }

        /// <summary>Voile noir plein écran des événements Fade, transparent au départ.</summary>
        static Graphic BuildVeil()
        {
            var go = new GameObject("Fade Veil");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = VeilSortingOrder;

            var image = new GameObject("Black").AddComponent<Image>();
            image.transform.SetParent(go.transform, false);
            image.rectTransform.anchorMin = Vector2.zero;
            image.rectTransform.anchorMax = Vector2.one;
            image.rectTransform.sizeDelta = Vector2.zero;
            image.color = Color.clear;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>Même secousse partout dans le plan, quelle que soit la distance ; force et durée viennent du marqueur.</summary>
        static CinemachineImpulseSource BuildImpulseSource(GameObject shot)
        {
            var source = shot.AddComponent<CinemachineImpulseSource>();
            source.ImpulseDefinition.ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Uniform;
            source.ImpulseDefinition.ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Rumble;
            source.DefaultVelocity = Vector3.down;
            return source;
        }

        /// <summary>Pose un événement sur la Timeline ; sens des champs : voir <see cref="TrailerEventMarker"/>.</summary>
        protected static void AddEvent(TimelineAsset timeline, double time, TrailerEventType type, float value = 1f,
            float duration = 0f, string target = "", string argument = "")
        {
            var marker = timeline.markerTrack.CreateMarker<TrailerEventMarker>(time);
            marker.name = type.ToString();
            marker.Configure(type, value, duration, target, argument);
            EditorUtility.SetDirty(marker);
        }

        /// <summary>Premier objet de ce nom dans le décor ; exception s'il manque.</summary>
        protected static Transform Find(Scene decor, string name) =>
            decor.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>())
                .FirstOrDefault(transform => transform.name == name)
            ?? throw new System.InvalidOperationException($"[Harmont] Trailer : objet « {name} » absent de {decor.path}.");

        protected static string HierarchyPath(Transform transform) =>
            (transform.parent != null ? HierarchyPath(transform.parent) : string.Empty) + "/" + transform.name;

        /// <summary>Hauteur du sol du décor sous un point ; exception s'il n'y en a pas.</summary>
        protected static float GroundHeight(Scene scene, Vector3 position)
        {
            Physics.SyncTransforms();
            if (scene.GetPhysicsScene().Raycast(new Vector3(position.x, 10f, position.z), Vector3.down, out RaycastHit hit, 20f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return hit.point.y;
            throw new System.InvalidOperationException($"[Harmont] Trailer : pas de sol en {position} dans {scene.path}.");
        }

        /// <summary>Courbe d'un Transform ; le chemin part de l'Animator lié à la piste.</summary>
        protected static void SetCurve(AnimationClip clip, string path, string property, AnimationCurve curve) =>
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), property), curve);

        /// <summary>Caméra Cinemachine fixe, sensible aux Shake, prête à être animée ou pilotée par une piste.</summary>
        protected static CinemachineCamera CreateVirtualCamera(string name, Vector3 position, Quaternion rotation, float fieldOfView)
        {
            var go = new GameObject(name);
            go.transform.SetPositionAndRotation(position, rotation);
            var vcam = go.AddComponent<CinemachineCamera>();
            LensSettings lens = vcam.Lens;
            lens.FieldOfView = fieldOfView;
            lens.NearClipPlane = NearClip;
            vcam.Lens = lens;
            go.AddComponent<CinemachineImpulseListener>();
            return vcam;
        }

        /// <summary>Plan de caméra sur la piste Cinemachine.</summary>
        protected static void AddCamera(CinemachineTrack track, PlayableDirector director, CinemachineCamera camera, double start, double duration)
        {
            TimelineClip clip = track.CreateClip<CinemachineShot>();
            clip.displayName = camera.name;
            clip.start = start;
            clip.duration = duration;
            var shot = (CinemachineShot)clip.asset;
            shot.VirtualCamera.exposedName = camera.name; // nom fixe : même fichier à chaque construction
            director.SetReferenceValue(shot.VirtualCamera.exposedName, camera);
            EditorUtility.SetDirty(shot);
        }

        /// <summary>Matériau de SM_BoltHero, enregistré dans la scène du plan.</summary>
        protected static Material CreateBoltMaterial(string name)
        {
            var material = new Material(Shader.Find(RetroLitShader)) { name = name };
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(BoltTexturePath));
            material.SetFloat("_AffineAmount", 0f); // en gros plan, la texture affine se tordrait
            return material;
        }
    }
}

using System;
using System.Linq;
using Harmont.Core.Rendering;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;

namespace Harmont.Trailer.Editor
{
    /// <summary>
    /// Plan 1, la rue (5 s) : travelling de 10 m à 1,6 m du sol vers la façade du bar, cadrée à la fin ; brouillard plus
    /// dense que celui de la rue, Stalker immobile au loin, lampe allumée ; l'enseigne grésille à 3 s ; fondu depuis le noir.
    /// Caméra et Stalker sont placés d'après BarFacade, NeonSign et le lampadaire du fond, lus dans la scène de décor.
    /// </summary>
    public sealed class Shot01Builder : TrailerShotBuilder
    {
        const string BarName = "BarFacade";
        const string SignName = "NeonSign";
        const string FarLampName = "StreetLamp_4";

        // Caméra ; les écarts à la façade sont dans le repère du bar (x vers le nord, z vers la chaussée).
        const float CameraHeight = 1.6f;
        const float TravelDistance = 10f;
        static readonly Vector2 EndOffset = new Vector2(-6f, 8f);
        const float StartDrift = 1.5f;      // m, départ plus près des façades d'en face
        const float FieldOfView = 40f;
        const float StartYaw = 12f;         // degrés, dans l'axe de la rue
        const float EndYaw = 48f;           // le bar, Stalker encore au bord gauche
        const float StartPitch = -2f;
        const float EndPitch = -5f;         // enseigne de toit comprise

        // Stalker, par rapport au lampadaire du fond (monde) : au milieu de la chaussée, à contre-jour, face à la caméra.
        static readonly Vector2 StalkerOffset = new Vector2(-3.6f, -2f);

        // Brouillard de ce plan seul : profil enregistré dans la scène du plan, prioritaire sur celui de la rue (10).
        const float FogDensity = 0.085f;
        const float FogHeightFalloff = 0.2f;
        const float FogLampScattering = 1.8f;  // 6 dans la rue : plus dense, il blanchirait l'image et noierait la silhouette
        const float FogMainScattering = 0.5f;
        const float FogPriority = 20f;

        const float FadeDuration = 0.5f;

        /// <summary>Grésillement : (instant, durée) de chaque coupure de l'enseigne.</summary>
        static readonly (double time, float duration)[] SignCuts =
        {
            (3d, 0.1f), (3.2d, 0.07f), (3.37d, 0.3f), (3.77d, 0.07f),
        };

        public override string ShotId => "P01_Rue";
        protected override double Duration => 5d;
        protected override string DecorScenePath => "Assets/_Project/Scenes/Harmont_Street.unity";

        protected override void BuildContent(TimelineAsset timeline, PlayableDirector director, CinemachineBrain brain)
        {
            Layout layout = ReadDecor();
            BuildCamera(timeline, director, layout);
            BuildStalker(layout);
            BuildFog();

            // Noir dès la première image ; le fondu part une image plus tard, pour un ordre certain.
            double frame = 1d / timeline.editorSettings.frameRate;
            AddEvent(timeline, 0d, TrailerEventType.Fade, 1f);
            AddEvent(timeline, frame, TrailerEventType.Fade, 0f, FadeDuration - (float)frame);
            foreach ((double time, float duration) in SignCuts)
                AddEvent(timeline, time, TrailerEventType.Lights, duration: duration, target: layout.SignPath);
        }

        struct Layout
        {
            public Vector3 CameraStart, CameraEnd, Stalker;
            public string SignPath;
        }

        /// <summary>Lit les objets nommés du décor dans une scène d'aperçu, sans toucher à la scène du plan.</summary>
        Layout ReadDecor()
        {
            Scene decor = EditorSceneManager.OpenPreviewScene(DecorScenePath);
            try
            {
                Transform bar = Find(decor, BarName);
                Transform sign = Find(decor, SignName);
                Vector3 lamp = Find(decor, FarLampName).position;

                Vector3 end = bar.TransformPoint(new Vector3(EndOffset.x, 0f, EndOffset.y));
                // Recul le long de la façade, avec un léger écart latéral : la droite fait TravelDistance.
                float along = Mathf.Sqrt(TravelDistance * TravelDistance - StartDrift * StartDrift);
                Vector3 start = end - bar.right * along + bar.forward * StartDrift;
                float cameraY = GroundHeight(decor, end) + CameraHeight;
                start.y = end.y = cameraY;

                var stalker = new Vector3(lamp.x + StalkerOffset.x, 0f, lamp.z + StalkerOffset.y);
                stalker.y = GroundHeight(decor, stalker);

                return new Layout { CameraStart = start, CameraEnd = end, Stalker = stalker, SignPath = HierarchyPath(sign) };
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(decor);
            }
        }

        static Transform Find(Scene scene, string name) =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>())
                .FirstOrDefault(transform => transform.name == name)
            ?? throw new InvalidOperationException($"[Harmont] Trailer P01_Rue : objet « {name} » absent du décor.");

        static string HierarchyPath(Transform transform) =>
            (transform.parent != null ? HierarchyPath(transform.parent) : string.Empty) + "/" + transform.name;

        static float GroundHeight(Scene scene, Vector3 position)
        {
            Physics.SyncTransforms();
            if (scene.GetPhysicsScene().Raycast(new Vector3(position.x, 10f, position.z), Vector3.down, out RaycastHit hit, 20f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return hit.point.y;
            throw new InvalidOperationException($"[Harmont] Trailer P01_Rue : pas de sol en {position}.");
        }

        /// <summary>Le chariot porte l'Animator, la caméra est son enfant : ses courbes restent en coordonnées du monde.</summary>
        static void BuildCamera(TimelineAsset timeline, PlayableDirector director, Layout layout)
        {
            CinemachineCamera vcam = CreateVirtualCamera("VCam_Dolly", layout.CameraStart,
                Quaternion.Euler(StartPitch, StartYaw, 0f), FieldOfView);
            var dolly = new GameObject("Dolly");
            vcam.transform.SetParent(dolly.transform, true);

            var track = timeline.CreateTrack<AnimationTrack>("Dolly");
            track.CreateInfiniteClip("Dolly");
            AnimationClip clip = track.infiniteClip;
            float duration = (float)timeline.fixedDuration;
            for (int axis = 0; axis < 3; axis++)
                SetCurve(clip, vcam.name, $"m_LocalPosition.{"xyz"[axis]}",
                    AnimationCurve.Linear(0f, layout.CameraStart[axis], duration, layout.CameraEnd[axis]));
            SetCurve(clip, vcam.name, "localEulerAnglesRaw.x", AnimationCurve.EaseInOut(0f, StartPitch, duration, EndPitch));
            SetCurve(clip, vcam.name, "localEulerAnglesRaw.y", AnimationCurve.EaseInOut(0f, StartYaw, duration, EndYaw));
            SetCurve(clip, vcam.name, "localEulerAnglesRaw.z", AnimationCurve.Constant(0f, duration, 0f));
            EditorUtility.SetDirty(clip);

            director.SetGenericBinding(track, dolly.AddComponent<Animator>());
        }

        static void SetCurve(AnimationClip clip, string path, string property, AnimationCurve curve) =>
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), property), curve);

        /// <summary>Un seul point de trajet : la marionnette reste sur place, à l'idle.</summary>
        static void BuildStalker(Layout layout)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TrailerStalkerBuilder.PrefabPath);
            var stalker = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Vector3 toCamera = layout.CameraEnd - layout.Stalker;
            toCamera.y = 0f;
            stalker.transform.SetPositionAndRotation(layout.Stalker, Quaternion.LookRotation(toCamera));

            var puppet = new SerializedObject(stalker.GetComponent<TrailerPuppet>());
            SerializedProperty points = puppet.FindProperty("points");
            points.arraySize = 1;
            points.GetArrayElementAtIndex(0).vector3Value = layout.Stalker;
            puppet.FindProperty("lampOn").boolValue = true;
            puppet.ApplyModifiedPropertiesWithoutUndo();
        }

        static void BuildFog()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Volume_P01_Fog";
            var fog = profile.Add<VolumetricFogVolume>();
            fog.name = nameof(VolumetricFogVolume);
            fog.density.Override(FogDensity);
            fog.heightFalloff.Override(FogHeightFalloff);
            fog.additionalLightsScattering.Override(FogLampScattering);
            fog.mainLightScattering.Override(FogMainScattering);

            var volume = new GameObject("ShotFogVolume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = FogPriority;
            volume.sharedProfile = profile;
        }
    }
}

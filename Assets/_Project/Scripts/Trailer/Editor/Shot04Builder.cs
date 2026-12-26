using Harmont.Anomalies;
using Harmont.Items;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;

namespace Harmont.Trailer.Editor
{
    /// <summary>
    /// Plan 4, les cheveux d'ange (3 s) : le Stalker, de dos, avance en balayant le champ de sa lampe et s'arrête quand le
    /// faisceau révèle les fils de l'anomalie AngelHair_2 du décor ; caméra par-dessus l'épaule, lente.
    /// Tout est placé par rapport à l'anomalie, abordée par l'ouest : le champ sombre derrière elle détache les fils.
    /// </summary>
    public sealed class Shot04Builder : TrailerShotBuilder
    {
        const string AnomalyName = "AngelHair_2";
        const string LampAimName = "LampAim"; // enfant de TrailerStalker, suivi par la lampe

        // Écarts à l'anomalie (monde) : le Stalker marche vers +X, sa droite est vers -Z.
        static readonly Vector3 StalkerStart = new Vector3(-4.9f, 0f, 0.7f);
        static readonly Vector3 StalkerEnd = new Vector3(-3.2f, 0f, 0.7f);
        const float StalkerSpeed = 1f;
        // Le cookie de Flashlight ne laisse passer qu’un dixième de la lumière : à 25 (jeu), le faisceau ne se lirait pas.
        const float LampIntensity = 200f;

        // Par-dessus l'épaule droite, côté lampe.
        static readonly Vector3 CameraStart = new Vector3(-6.2f, 1.75f, 0.1f);
        static readonly Vector3 CameraEnd = new Vector3(-4.7f, 1.7f, 0f);
        static readonly Vector3 LookStart = new Vector3(0f, 1.2f, 0f);
        static readonly Vector3 LookEnd = new Vector3(0f, 1.1f, -0.3f);
        const float FieldOfView = 40f;

        /// <summary>
        /// Balayage : cap de la lampe (degrés, positif vers la droite) selon l'instant. Les fils n'entrent dans le faisceau
        /// qu'après 1 s : l'anomalie cherche une lampe une fois par seconde, elle a alors trouvé celle du plan.
        /// </summary>
        static readonly Keyframe[] Sweep =
        {
            new Keyframe(0f, -45f, 0f, 0f), new Keyframe(0.7f, -36f, 30f, 30f),
            new Keyframe(2f, 30f, 0f, 0f), new Keyframe(3f, 22f, 0f, 0f),
        };

        public override string ShotId => "P04_Fils";
        protected override double Duration => 3d;
        protected override string DecorScenePath => "Assets/_Project/Scenes/AnomalyField.unity";
        protected override string[] HiddenDecor => new[] { "ArtifactSpawner" }; // lueurs des artefacts, plus vives que les fils

        protected override void BuildContent(TimelineAsset timeline, PlayableDirector director, CinemachineBrain brain)
        {
            Vector3 anomaly = ReadAnomaly();
            BuildStalker(timeline, director, anomaly);
            BuildCamera(timeline, director, anomaly);
        }

        Vector3 ReadAnomaly()
        {
            Scene decor = EditorSceneManager.OpenPreviewScene(DecorScenePath);
            try
            {
                Transform anomaly = Find(decor, AnomalyName);
                if (!anomaly.TryGetComponent(out AngelHairAnomaly _))
                    throw new System.InvalidOperationException($"[Harmont] Trailer : {AnomalyName} n'est pas une AngelHairAnomaly.");
                return anomaly.position;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(decor);
            }
        }

        /// <summary>Inactif dans la scène : la piste Activation fait partir la marche avec le plan.</summary>
        static void BuildStalker(TimelineAsset timeline, PlayableDirector director, Vector3 anomaly)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TrailerStalkerBuilder.PrefabPath);
            var stalker = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Vector3 start = anomaly + StalkerStart, end = anomaly + StalkerEnd;
            stalker.transform.SetPositionAndRotation(start, Quaternion.LookRotation(end - start));

            var puppet = new SerializedObject(stalker.GetComponent<TrailerPuppet>());
            SerializedProperty points = puppet.FindProperty("points");
            points.arraySize = 2;
            points.GetArrayElementAtIndex(0).vector3Value = start;
            points.GetArrayElementAtIndex(1).vector3Value = end;
            puppet.FindProperty("speed").floatValue = StalkerSpeed;
            puppet.FindProperty("lampOn").boolValue = true;
            puppet.ApplyModifiedPropertiesWithoutUndo();

            var lamp = new SerializedObject(stalker.GetComponentInChildren<Flashlight>(true));
            lamp.FindProperty("intensity").floatValue = LampIntensity;
            lamp.ApplyModifiedPropertiesWithoutUndo();

            var activation = timeline.CreateTrack<ActivationTrack>("Stalker");
            activation.postPlaybackState = ActivationTrack.PostPlaybackState.LeaveAsIs;
            TimelineClip clip = activation.CreateDefaultClip();
            clip.displayName = "Stalker";
            clip.start = 0d;
            clip.duration = timeline.fixedDuration;
            director.SetGenericBinding(activation, stalker);

            AnimateLamp(timeline, director, stalker);
            stalker.SetActive(false);
        }

        /// <summary>Seul le repère visé par la lampe tourne ; l'Animator de la racine n'a aucune courbe sur le corps.</summary>
        static void AnimateLamp(TimelineAsset timeline, PlayableDirector director, GameObject stalker)
        {
            float duration = (float)timeline.fixedDuration;
            Vector3 rest = stalker.transform.Find(LampAimName).localEulerAngles;
            var track = timeline.CreateTrack<AnimationTrack>("Lamp Sweep");
            track.CreateInfiniteClip("Lamp Sweep");
            SetCurve(track.infiniteClip, LampAimName, "localEulerAnglesRaw.x", AnimationCurve.Constant(0f, duration, rest.x));
            SetCurve(track.infiniteClip, LampAimName, "localEulerAnglesRaw.y", new AnimationCurve(Sweep));
            SetCurve(track.infiniteClip, LampAimName, "localEulerAnglesRaw.z", AnimationCurve.Constant(0f, duration, 0f));
            EditorUtility.SetDirty(track.infiniteClip);
            director.SetGenericBinding(track, stalker.AddComponent<Animator>());
        }

        /// <summary>Le chariot porte l'Animator, la caméra est son enfant : ses courbes restent en coordonnées du monde.</summary>
        static void BuildCamera(TimelineAsset timeline, PlayableDirector director, Vector3 anomaly)
        {
            Quaternion from = Quaternion.LookRotation(LookStart - CameraStart);
            Quaternion to = Quaternion.LookRotation(LookEnd - CameraEnd);
            CinemachineCamera vcam = CreateVirtualCamera("VCam_Shoulder", anomaly + CameraStart, from, FieldOfView);
            var dolly = new GameObject("Dolly");
            vcam.transform.SetParent(dolly.transform, true);

            var track = timeline.CreateTrack<AnimationTrack>("Dolly");
            track.CreateInfiniteClip("Dolly");
            AnimationClip clip = track.infiniteClip;
            float duration = (float)timeline.fixedDuration;
            for (int axis = 0; axis < 3; axis++)
            {
                char name = "xyz"[axis];
                SetCurve(clip, vcam.name, $"m_LocalPosition.{name}", AnimationCurve.EaseInOut(0f,
                    anomaly[axis] + CameraStart[axis], duration, anomaly[axis] + CameraEnd[axis]));
                float angle = from.eulerAngles[axis];
                SetCurve(clip, vcam.name, $"localEulerAnglesRaw.{name}", AnimationCurve.EaseInOut(0f,
                    angle, duration, angle + Mathf.DeltaAngle(angle, to.eulerAngles[axis])));
            }
            EditorUtility.SetDirty(clip);
            director.SetGenericBinding(track, dolly.AddComponent<Animator>());
        }
    }
}

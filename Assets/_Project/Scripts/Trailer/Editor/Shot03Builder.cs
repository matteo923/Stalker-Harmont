using System.Linq;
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
    /// Plan 3, le boulon et la gravité (6 s) : travelling latéral au ras du sol qui accélère, le boulon lancé à 2 s le
    /// rattrape ; à 3,5 s il entre dans l'anomalie Gravity_2 du décor : gros plan et ralenti à 0,2 pendant 1,5 s, il est
    /// arraché à sa course et plaqué au centre. La vitesse de lancer est calculée d'après le volume de l'anomalie et
    /// l'amortissement du BoltPool, lus dans la scène de décor.
    /// </summary>
    public sealed class Shot03Builder : TrailerShotBuilder
    {
        const string AnomalyName = "Gravity_2";     // couloir sud, dégagé sur 20 m vers l'est
        const string ActionName = "Shot Bolt";

        internal const double LaunchTime = 2d;
        internal const double EntryTime = 3.5d;
        const float SlowMoScale = 0.2f;
        const float SlowMoDuration = 1.5f;

        // Trajectoire, vers -X (l'anomalie est à l'ouest du lancer).
        const float ThrowDistance = 11.5f;          // m, du lancer au bord du volume
        const float LaunchHeight = 1.4f;
        const float EntryHeight = 2.1f;             // sous le plafond du volume (2,5 m)
        static readonly Vector3 LaunchRotation = new Vector3(20f, 0f, 60f);
        static readonly Vector3 Spin = new Vector3(1.5f, 1f, 6f);

        // Travelling latéral : le repère accélère jusqu'à la vitesse du boulon, avec de l'avance, puis se laisse rattraper.
        static readonly Vector3 SideOffset = new Vector3(0f, 0.05f, 1.3f); // caméra au nord du boulon
        const float SideFieldOfView = 30f;
        const float Lead = 1.3f;
        const float CatchUpDuration = 0.6f;
        const float LiftDuration = 0.3f;

        // Gros plan : en légère plongée, la caméra tombe avec le boulon et le gravier monte vers eux.
        static readonly Vector3 CloseOffset = new Vector3(-0.2f, 0.2f, 0.4f);
        const float CloseFieldOfView = 30f;

        // Éclairage du gros plan, attaché au boulon : tout près, pour un faisceau invisible dans la brume.
        static readonly Color KeyLight = new Color(1f, 0.74f, 0.44f);
        static readonly Vector3 KeyOffset = new Vector3(-0.1f, 0.35f, 0.3f);
        const float KeyIntensity = 0.8f;
        const float KeyRange = 1f;
        const float KeyAngle = 18f;

        // Contre-jour froid du début : il détache les caisses que longe le travelling (monde).
        static readonly Color ColdLight = new Color(0.32f, 0.6f, 1f);
        static readonly Vector3 ColdPosition = new Vector3(12.5f, 4.5f, -19f);
        static readonly Vector3 ColdAim = new Vector3(10f, 0f, -13f);
        const float ColdIntensity = 40f;
        const float ColdRange = 14f;
        const float ColdAngle = 60f;

        public override string ShotId => "P03_Boulon";
        protected override double Duration => 6d;
        protected override string DecorScenePath => "Assets/_Project/Scenes/AnomalyField.unity";
        protected override string[] HiddenDecor => new[] { "SceneExit_Street" }; // dalle de jeu dans le champ du travelling

        protected override void BuildContent(TimelineAsset timeline, PlayableDirector director, CinemachineBrain brain)
        {
            Vector3 center;
            float edge, damping;
            Scene decor = EditorSceneManager.OpenPreviewScene(DecorScenePath);
            try
            {
                Transform anomaly = Find(decor, AnomalyName);
                if (!anomaly.TryGetComponent(out GravityAnomaly _))
                    throw new System.InvalidOperationException($"[Harmont] Trailer : {AnomalyName} n'est pas une GravityAnomaly.");
                center = anomaly.position;
                edge = anomaly.GetComponent<BoxCollider>().size.x * 0.5f;
                BoltPool pool = decor.GetRootGameObjects().Select(root => root.GetComponentInChildren<BoltPool>()).First(found => found != null);
                damping = pool.Config.linearDamping;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(decor);
            }

            Vector3 entry = center + new Vector3(edge, EntryHeight, 0f);
            Vector3 launch = new Vector3(entry.x + ThrowDistance, center.y + LaunchHeight, center.z);
            float step = Time.fixedDeltaTime * SlowMoScale; // celui du ralenti, dès le lancer
            Vector3 velocity = SolveVelocity(launch, entry, (float)(EntryTime - LaunchTime), step, damping);

            var tracker = new GameObject("Bolt Tracker");
            tracker.transform.position = launch;
            var aim = new GameObject("Aim");
            aim.transform.SetParent(tracker.transform, false);
            Light key = CreateSpot("Bolt Key", launch + KeyOffset, launch, KeyLight, KeyIntensity, KeyRange, KeyAngle);
            key.transform.SetParent(tracker.transform, true);
            ShowDuringCloseUp(timeline, director, key.gameObject);
            CreateSpot("Cold Backlight", ColdPosition, ColdAim, ColdLight, ColdIntensity, ColdRange, ColdAngle).shadows = LightShadows.Soft;
            AnimateAim(timeline, director, tracker, aim.name, velocity);

            BuildAction(launch, velocity, step, tracker.transform);
            BuildCameras(timeline, director, brain, aim.transform);

            AddEvent(timeline, LaunchTime, TrailerEventType.Action, target: ActionName);
            AddEvent(timeline, EntryTime, TrailerEventType.SlowMo, SlowMoScale, SlowMoDuration);
        }

        /// <summary>
        /// Vitesse qui mène d'un point à l'autre dans le temps donné, avec l'intégration de PhysX (gravité, amortissement,
        /// position) au pas donné. La position finale est affine en la vitesse initiale.
        /// </summary>
        static Vector3 SolveVelocity(Vector3 from, Vector3 to, float duration, float step, float damping)
        {
            int steps = Mathf.RoundToInt(duration / step);
            float keep = 1f - damping * step;
            float gain = 0f, factor = 1f;
            Vector3 fall = Vector3.zero, fallSpeed = Vector3.zero;
            for (int i = 0; i < steps; i++)
            {
                factor *= keep;
                gain += factor * step;
                fallSpeed = (fallSpeed + Physics.gravity * step) * keep;
                fall += fallSpeed * step;
            }
            return (to - from - fall) / gain;
        }

        static void BuildAction(Vector3 launch, Vector3 velocity, float step, Transform tracker)
        {
            var action = new SerializedObject(new GameObject(ActionName).AddComponent<TrailerBoltAction>());
            action.FindProperty("launchPosition").vector3Value = launch;
            action.FindProperty("launchVelocity").vector3Value = velocity;
            action.FindProperty("launchRotation").vector3Value = LaunchRotation;
            action.FindProperty("angularVelocity").vector3Value = Spin;
            action.FindProperty("physicsStep").floatValue = step;
            action.FindProperty("tracker").objectReferenceValue = tracker;
            action.FindProperty("visualPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(BoltModelPath);
            action.FindProperty("visualMaterial").objectReferenceValue = CreateBoltMaterial("M_P03_BoltHero");
            action.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Écart du point visé au repère, qui est au point de lancer puis sur le boulon : vitesse continue au lancer.
        /// </summary>
        static void AnimateAim(TimelineAsset timeline, PlayableDirector director, GameObject tracker, string aim, Vector3 velocity)
        {
            float launch = (float)LaunchTime;
            float lead = Mathf.Sign(velocity.x) * Lead;
            var track = timeline.CreateTrack<AnimationTrack>("Bolt Aim");
            track.CreateInfiniteClip("Bolt Aim");
            SetCurve(track.infiniteClip, aim, "m_LocalPosition.x", new AnimationCurve(
                new Keyframe(0f, lead - velocity.x * launch * 0.5f, 0f, 0f),
                new Keyframe(launch, lead, velocity.x, 0f),
                new Keyframe(launch + CatchUpDuration, 0f, 0f, 0f)));
            SetCurve(track.infiniteClip, aim, "m_LocalPosition.y", new AnimationCurve(
                new Keyframe(launch - LiftDuration, -velocity.y * LiftDuration * 0.5f, 0f, 0f),
                new Keyframe(launch, 0f, velocity.y, 0f)));
            SetCurve(track.infiniteClip, aim, "m_LocalPosition.z", AnimationCurve.Constant(0f, (float)timeline.fixedDuration, 0f));
            EditorUtility.SetDirty(track.infiniteClip);
            director.SetGenericBinding(track, tracker.AddComponent<Animator>());
        }

        static void BuildCameras(TimelineAsset timeline, PlayableDirector director, CinemachineBrain brain, Transform aim)
        {
            CinemachineCamera side = CreateFollowCamera("VCam_Side", aim, SideOffset, SideFieldOfView);
            side.Priority = 1; // déjà en place si le Brain s'évalue avant la Timeline
            CinemachineCamera close = CreateFollowCamera("VCam_Close", aim, CloseOffset, CloseFieldOfView);

            var cameras = timeline.CreateTrack<CinemachineTrack>("Cameras");
            director.SetGenericBinding(cameras, brain);
            AddCamera(cameras, director, side, 0d, EntryTime);
            AddCamera(cameras, director, close, EntryTime, timeline.fixedDuration - EntryTime);
        }

        /// <summary>Caméra à écart fixe (monde) de la cible, tournée vers elle, sans retard.</summary>
        static CinemachineCamera CreateFollowCamera(string name, Transform target, Vector3 offset, float fieldOfView)
        {
            CinemachineCamera camera = CreateVirtualCamera(name, target.position + offset, Quaternion.LookRotation(-offset), fieldOfView);
            camera.Follow = target;
            var follow = camera.gameObject.AddComponent<CinemachineFollow>();
            follow.FollowOffset = offset;
            follow.TrackerSettings.BindingMode = Unity.Cinemachine.TargetTracking.BindingMode.WorldSpace;
            follow.TrackerSettings.PositionDamping = Vector3.zero;
            return camera;
        }

        /// <summary>De loin, le boulon reste une silhouette : son faisceau se verrait contre le ciel.</summary>
        static void ShowDuringCloseUp(TimelineAsset timeline, PlayableDirector director, GameObject target)
        {
            var track = timeline.CreateTrack<ActivationTrack>(target.name);
            track.postPlaybackState = ActivationTrack.PostPlaybackState.LeaveAsIs;
            TimelineClip clip = track.CreateDefaultClip();
            clip.displayName = target.name;
            clip.start = EntryTime;
            clip.duration = timeline.fixedDuration - EntryTime;
            director.SetGenericBinding(track, target);
        }

        static Light CreateSpot(string name, Vector3 position, Vector3 aim, Color color, float intensity, float range, float angle)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetPositionAndRotation(position, Quaternion.LookRotation(aim - position));
            light.type = LightType.Spot;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.spotAngle = angle;
            light.innerSpotAngle = 0f; // halo fondu sur le sol
            return light;
        }
    }
}

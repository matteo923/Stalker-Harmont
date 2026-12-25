using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Harmont.Trailer.Editor
{
    /// <summary>
    /// Plan d'essai des événements, 6 s de la rue : Lights à 1 s (0,5 s), SlowMo à 2 s (× 0,25, 1 s), Shake à 3,5 s,
    /// Action à 4 s (Console), Fade au noir de 4,5 à 5,5 s. Hors montage.
    /// </summary>
    public sealed class TrailerP00Events : TrailerShotBuilder
    {
        const string ActionName = "Test Action";

        public override string ShotId => "P00_Events";
        protected override double Duration => 6d;
        protected override string DecorScenePath => "Assets/_Project/Scenes/Harmont_Street.unity";

        protected override void BuildContent(TimelineAsset timeline, PlayableDirector director, CinemachineBrain brain)
        {
            CreateVirtualCamera("VCam_Street", new Vector3(0.8f, 1.7f, -27f), Quaternion.Euler(-2f, -3f, 0f), 45f);

            var action = new SerializedObject(new GameObject(ActionName).AddComponent<TrailerLogAction>());
            action.FindProperty("director").objectReferenceValue = director;
            action.ApplyModifiedPropertiesWithoutUndo();

            AddEvent(timeline, 1d, TrailerEventType.Lights, duration: 0.5f, target: "StreetLamps");
            AddEvent(timeline, 2d, TrailerEventType.SlowMo, 0.25f, 1f);
            AddEvent(timeline, 3.5d, TrailerEventType.Shake, 0.3f, 0.4f);
            AddEvent(timeline, 4d, TrailerEventType.Action, target: ActionName, argument: "essai");
            AddEvent(timeline, 4.5d, TrailerEventType.Fade, 1f, 1f);
        }
    }
}

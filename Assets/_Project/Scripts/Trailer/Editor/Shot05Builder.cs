using Harmont.Editor;
using Unity.Cinemachine;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;

namespace Harmont.Trailer.Editor
{
    /// <summary>
    /// Plan 5, le Visiteur (6 s) : caméra fixe dans l'axe de la rue, Stalker de dos au loin, immobile ; les lampadaires
    /// vacillent à 2 s, puis deux s'éteignent ; un nuage se forme derrière lui, resserré en silhouette à 3 s ; fondu au noir
    /// à 5,5 s.
    /// Tout est placé par rapport au lampadaire StreetLamp_4 du décor.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public sealed class Shot05Builder : TrailerShotBuilder
    {
        const string AnchorLampName = "StreetLamp_4";
        const string VisitorName = "Visitor";

        // Écarts au lampadaire (monde, x et z) ; la rue suit Z, la caméra regarde vers le nord (+Z), comme le Stalker.
        static readonly Vector2 StalkerOffset = new Vector2(-3.2f, -3f);
        static readonly Vector2 VisitorOffset = new Vector2(-4.4f, -8f);
        static readonly Vector2 CameraOffset = new Vector2(-3.9f, -17f);
        static readonly Vector2 LookOffset = new Vector2(-3.9f, -5f);
        const float CameraHeight = 1.5f;
        const float LookHeight = 1.3f;
        const float FieldOfView = 26f;

        internal const double HeartbeatTime = 1d; // silence avant
        internal const double CloudTime = 2d;
        internal const double SilhouetteTime = 3d;
        internal const double FadeTime = 5.5d;

        const float UntilEnd = 0f; // durée d'une coupure qui tient jusqu'à la fin du plan

        /// <summary>
        /// Vacillement : (lampadaire, instant, durée) de chaque coupure. À la fin, seul le lampadaire du Stalker reste
        /// allumé : la silhouette se détache sur le noir.
        /// </summary>
        static readonly (string lamp, double time, float duration)[] LampCuts =
        {
            ("StreetLamp_4", 2d, 0.1f), ("StreetLamp_4", 2.2d, 0.07f), ("StreetLamp_4", 2.47d, 0.27f), ("StreetLamp_4", 2.9d, 0.1f),
            ("StreetLamp_3", 2.07d, 0.13f), ("StreetLamp_3", 2.33d, 0.1f), ("StreetLamp_3", 2.7d, 0.2f), ("StreetLamp_3", 3d, UntilEnd),
            ("StreetLamp_5", 2.13d, 0.07f), ("StreetLamp_5", 2.4d, 0.2f), ("StreetLamp_5", 2.8d, 0.07f), ("StreetLamp_5", 2.93d, UntilEnd),
        };

        public override string ShotId => "P05_Visiteur";
        protected override double Duration => 6d;
        protected override string DecorScenePath => "Assets/_Project/Scenes/Harmont_Street.unity";

        protected override void BuildContent(TimelineAsset timeline, PlayableDirector director, CinemachineBrain brain)
        {
            Vector3 stalker, visitor, camera, look;
            Scene decor = EditorSceneManager.OpenPreviewScene(DecorScenePath);
            try
            {
                Vector3 lamp = Find(decor, AnchorLampName).position;
                stalker = OnGround(decor, lamp, StalkerOffset);
                visitor = OnGround(decor, lamp, VisitorOffset);
                camera = OnGround(decor, lamp, CameraOffset) + Vector3.up * CameraHeight;
                look = OnGround(decor, lamp, LookOffset) + Vector3.up * LookHeight;
                foreach ((string name, double time, float duration) in LampCuts)
                    AddEvent(timeline, time, TrailerEventType.Lights, duration: duration, target: HierarchyPath(Find(decor, name)));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(decor);
            }

            CreateVirtualCamera("VCam_Street", camera, Quaternion.LookRotation(look - camera), FieldOfView);
            BuildStalker(stalker);
            BuildVisitor(visitor, stalker);

            AddEvent(timeline, CloudTime, TrailerEventType.Action, target: VisitorName, argument: TrailerVisitorAction.CloudArgument);
            AddEvent(timeline, SilhouetteTime, TrailerEventType.Action, target: VisitorName, argument: TrailerVisitorAction.SilhouetteArgument);
            // Une image de moins : la dernière du plan est tout à fait noire.
            float frame = 1f / (float)timeline.editorSettings.frameRate;
            AddEvent(timeline, FadeTime, TrailerEventType.Fade, 1f, (float)(Duration - FadeTime) - frame);
        }

        static Vector3 OnGround(Scene decor, Vector3 anchor, Vector2 offset)
        {
            var position = new Vector3(anchor.x + offset.x, 0f, anchor.z + offset.y);
            position.y = GroundHeight(decor, position);
            return position;
        }

        /// <summary>Un seul point de trajet : la marionnette reste sur place, à l'idle, dos à la caméra.</summary>
        static void BuildStalker(Vector3 position)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TrailerStalkerBuilder.PrefabPath);
            var stalker = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            stalker.transform.SetPositionAndRotation(position, Quaternion.identity);

            var puppet = new SerializedObject(stalker.GetComponent<TrailerPuppet>());
            SerializedProperty points = puppet.FindProperty("points");
            points.arraySize = 1;
            points.GetArrayElementAtIndex(0).vector3Value = position;
            puppet.FindProperty("lampOn").boolValue = true;
            puppet.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>La silhouette fait face au dos du Stalker.</summary>
        static void BuildVisitor(Vector3 position, Vector3 stalker)
        {
            var action = new SerializedObject(new GameObject(VisitorName).AddComponent<TrailerVisitorAction>());
            action.FindProperty("visitorPrefab").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>(VisitorEntityBuilder.PrefabPath);
            action.FindProperty("position").vector3Value = position;
            action.FindProperty("yaw").floatValue = Quaternion.LookRotation(stalker - position).eulerAngles.y;
            action.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}

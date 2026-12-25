using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Harmont.Trailer.Editor
{
    /// <summary>Plan d'essai du gabarit : 2 s de la rue, caméra fixe à hauteur d'homme vers le nord. Hors montage.</summary>
    public sealed class TrailerP00Test : TrailerShotBuilder
    {
        public override string ShotId => "P00_Test";
        protected override double Duration => 2d;
        protected override string DecorScenePath => "Assets/_Project/Scenes/Harmont_Street.unity";

        protected override void BuildContent(TimelineAsset timeline, PlayableDirector director, CinemachineBrain brain) =>
            CreateVirtualCamera("VCam_Street", new Vector3(0.8f, 1.7f, -27f), Quaternion.Euler(-2f, -3f, 0f), 45f);
    }
}

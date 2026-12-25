using System;
using System.Collections.Generic;
using UnityEngine;

namespace Harmont.Trailer
{
    /// <summary>
    /// Réglages communs aux plans du trailer : ce qui est éteint dans un décor de jeu, cadence et format d'image.
    /// </summary>
    [CreateAssetMenu(menuName = "Harmont/Trailer/Trailer Settings", fileName = "TrailerSettings")]
    public sealed class TrailerSettings : ScriptableObject
    {
        [Tooltip("Noms (sans namespace) des composants dont l'objet est désactivé dans le décor : joueur, HUD, IA, directeurs.")]
        [SerializeField] string[] disabledTypes =
        {
            "PlayerMotor",          // joueur, sa caméra et ses VCam
            "GameStateController",  // GameState et son HUD
            "HostileStalkerAI", "FriendlyStalkerAI", "Squad",
            "VisitorAI", "VisitorDirector",
        };
        [Tooltip("Images par seconde des Timelines du trailer.")]
        [SerializeField, Min(1)] int frameRate = 30;
        [Tooltip("Format de l'image utile (largeur / hauteur) ; le reste est noir.")]
        [SerializeField, Min(0.1f)] float aspectRatio = 2.39f;

        public IReadOnlyList<string> DisabledTypes => disabledTypes ?? Array.Empty<string>();
        public int FrameRate => frameRate;
        public float AspectRatio => aspectRatio;
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Harmont.Trailer
{
    /// <summary>
    /// Réglages communs aux plans du trailer : ce qui est éteint dans un décor de jeu, cadence, format d'image et accroche du titre.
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
        [Tooltip("Accroche sous le logo du titre (plan 6), affichée par TextMeshPro ; vide : aucune.")]
        [SerializeField] string taglineText = "";
        [Tooltip("Suite de l'accroche, sur la même ligne, affichée plus tard ; vide : aucune.")]
        [SerializeField] string taglineEndText = "";

        public IReadOnlyList<string> DisabledTypes => disabledTypes ?? Array.Empty<string>();
        public int FrameRate => frameRate;
        public float AspectRatio => aspectRatio;
        public string TaglineText => taglineText;
        public string TaglineEndText => taglineEndText;
    }
}

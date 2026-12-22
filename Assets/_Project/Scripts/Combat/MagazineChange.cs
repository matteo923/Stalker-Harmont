using System;
using UnityEngine;

namespace Harmont.Combat
{
    /// <summary>
    /// Échange de chargeur d'une arme : instants (secondes du clip de rechargement) et prise de la main gauche.
    /// Joué par MagazineSwap.
    /// </summary>
    [Serializable]
    public struct MagazineChange
    {
        [Tooltip("La main gauche tient le chargeur en place.")]
        public float grab;
        [Tooltip("Chargeur vide sorti de l'arme.")]
        public float pulled;
        [Tooltip("Chargeur vide rangé dans la poche.")]
        public float stowed;
        [Tooltip("Chargeur plein saisi dans la poche d'à côté.")]
        public float taken;
        [Tooltip("Chargeur plein présenté sous l'arme.")]
        public float presented;
        [Tooltip("Chargeur plein engagé.")]
        public float seated;
        [Tooltip("La main gauche est rendue au clip (armement).")]
        public float released;
        [Tooltip("Poignet gauche dans le repère du chargeur (origine au point tenu, axes de l'arme), en mètres.")]
        public Vector3 handPosition;
        [Tooltip("Orientation de la main gauche dans le repère du chargeur (avant = doigts, haut = pouce), en degrés.")]
        public Vector3 handEuler;
        [Tooltip("Déplacement du chargeur pour sortir de l'arme, dans le repère de l'arme, en mètres.")]
        public Vector3 pullOffset;
        [Tooltip("Rotation du chargeur sorti, dans le repère de l'arme, en degrés.")]
        public Vector3 pullEuler;

        /// <summary>Vrai si les instants sont renseignés, dans l'ordre.</summary>
        public bool IsValid => grab > 0f && pulled > grab && stowed > pulled && taken > stowed && presented > taken
            && seated > presented && released > seated;
    }
}

using System;
using UnityEngine;

namespace Harmont.Player
{
    /// <summary>
    /// Sur l'objet de l'Animator (Model) : Unity n'y appelle OnAnimatorIK et les Animation Events que sur ses propres
    /// composants. Les relaie à PlayerAnimator, posé sur la racine du joueur.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class AnimatorEventRelay : MonoBehaviour
    {
        /// <summary>Passe IK d'une couche (index de couche).</summary>
        public event Action<int> AnimatorIK;
        /// <summary>Animation Event « ReleaseBolt » du clip de lancer.</summary>
        public event Action BoltReleased;
        /// <summary>Animation Event « ReloadMagazine » des clips de rechargement : l'arme est prête.</summary>
        public event Action MagazineLoaded;

        void OnAnimatorIK(int layerIndex) => AnimatorIK?.Invoke(layerIndex);

        /// <summary>Appelée par l'Animation Event du clip Throw, au moment où la main lâche le boulon.</summary>
        public void ReleaseBolt() => BoltReleased?.Invoke();

        /// <summary>Appelée par l'Animation Event des clips de rechargement, quand l'arme est de nouveau prête.</summary>
        public void ReloadMagazine() => MagazineLoaded?.Invoke();
    }
}

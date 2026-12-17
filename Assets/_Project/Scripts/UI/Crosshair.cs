using Harmont.Player;
using UnityEngine;
using UnityEngine.UI;

namespace Harmont.UI
{
    /// <summary>
    /// Réticule : point central discret, affiché seulement pendant la visée (Aim maintenu).
    /// En pause la map Player est coupée, donc IsAiming est faux et le point disparaît.
    /// </summary>
    [RequireComponent(typeof(Graphic))]
    public sealed class Crosshair : MonoBehaviour
    {
        [Tooltip("Lecteur d'entrées du joueur ; cherché dans la scène s'il est vide.")]
        [SerializeField] PlayerInputReader input;

        Graphic _graphic;

        void Awake()
        {
            _graphic = GetComponent<Graphic>();
            _graphic.enabled = false;
        }

        void Start()
        {
            if (input == null) input = FindAnyObjectByType<PlayerInputReader>();
        }

        void LateUpdate()
        {
            bool visible = input != null && input.isActiveAndEnabled && input.IsAiming;
            if (_graphic.enabled != visible) _graphic.enabled = visible;
        }
    }
}

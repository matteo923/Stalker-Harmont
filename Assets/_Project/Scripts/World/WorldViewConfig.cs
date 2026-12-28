using UnityEngine;

namespace Harmont.World
{
    /// <summary>
    /// Portée de la vue dans le monde ouvert. Le brouillard est opaque avant le plan lointain, et le plan lointain, coins
    /// de l'écran compris, reste en deçà des cellules qui arrivent ou partent (500 m au plus près) : rien n'apparaît ni
    /// ne disparaît à vue. Vérifié par WorldViewPlayModeTests.
    /// </summary>
    [CreateAssetMenu(menuName = "Harmont/World/World View Config", fileName = "WorldViewConfig")]
    public sealed class WorldViewConfig : ScriptableObject
    {
        [Tooltip("Plan lointain de la caméra, en mètres. Aux coins d'un écran large, il porte 1,5 à 2 fois plus loin.")]
        [Min(1f)] public float farClip = 250f;
        [Tooltip("Extinction du brouillard par mètre. À fogDistance, il doit rester moins de 1/255 de l'image.")]
        [Range(0f, 1f)] public float fogDensity = 0.03f;
        [Tooltip("Distance où le brouillard s'arrête et où le ciel est placé, en mètres ; avant le plan lointain.")]
        [Min(1f)] public float fogDistance = 230f;
        [Tooltip("Hauteur sous laquelle la densité est pleine, en mètres : au-dessus du relief et de la caméra.")]
        public float fogBaseHeight = 6f;
        [Tooltip("Décroissance de la densité au-dessus (1/m). Trop forte, le haut des grands objets sortirait du brouillard.")]
        [Min(0f)] public float fogHeightFalloff = 0.05f;
    }
}

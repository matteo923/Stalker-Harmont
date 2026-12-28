using UnityEngine;

namespace Harmont.World
{
    /// <summary>
    /// Racine d'un lieu construit autour de l'origine puis posé à sa place dans le monde (WorldAttachBuilder) : ses
    /// enfants gardent en local les coordonnées de leur script de construction. <see cref="ResetToOrigin"/> le ramène à
    /// l'origine pour les plans du trailer, réglés dans ces coordonnées.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WorldPlacement : MonoBehaviour
    {
        public void ResetToOrigin() => transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
    }
}

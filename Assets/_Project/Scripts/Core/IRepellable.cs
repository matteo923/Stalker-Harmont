namespace Harmont.Core
{
    /// <summary>
    /// Cible qu'une décharge d'artefact répulsif (ArtifactRepulsor) peut repousser : la cible choisit sa réaction
    /// (fuite, recul, étourdissement) d'après la force et la durée reçues.
    /// </summary>
    public interface IRepellable
    {
        /// <summary>Repousse la cible avec <paramref name="force"/> pendant <paramref name="duration"/> s.</summary>
        void RepelByArtifact(float force, float duration);
    }
}

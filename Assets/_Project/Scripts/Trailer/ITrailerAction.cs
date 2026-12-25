namespace Harmont.Trailer
{
    /// <summary>Action propre à un plan, appelée par un marqueur Action sur l'objet nommé.</summary>
    public interface ITrailerAction
    {
        /// <param name="argument">Texte du marqueur ; vide s'il n'en a pas.</param>
        void Trigger(string argument);
    }
}

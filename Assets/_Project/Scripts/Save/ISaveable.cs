using Harmont.Items;
using Harmont.Quests;

namespace Harmont.Save
{
    /// <summary>
    /// Système dont l'état va dans une sauvegarde. Chacun n'écrit et ne relit que sa partie de <see cref="SaveData"/>.
    /// Composants du joueur : à chercher sur lui seul (<c>GetComponents</c>), car les caisses et les cadavres ont aussi un
    /// InventoryManager, enregistré par le WorldState. Systèmes statiques (quêtes, drapeaux, notes, monde) :
    /// leur propriété <c>Saveable</c>.
    /// </summary>
    public interface ISaveable
    {
        /// <summary>Rang de relecture, croissant : l'artefact porté se relit après l'inventaire qui le contient.</summary>
        int LoadOrder => 0;

        /// <summary>Écrit l'état actuel dans <paramref name="data"/>.</summary>
        void SaveTo(SaveData data);

        /// <summary>
        /// Remplace l'état actuel par celui de <paramref name="data"/>. Ce que <paramref name="assets"/> ne connaît
        /// plus est ignoré et signalé en avertissement.
        /// </summary>
        void LoadFrom(SaveData data, ISaveAssets assets);
    }

    /// <summary>Retrouve les assets du jeu, que la sauvegarde ne désigne que par leur identifiant ; null si inconnu.</summary>
    public interface ISaveAssets
    {
        ItemData FindItem(string id);
        QuestData FindQuest(string id);
        /// <summary>Note par nom d'asset : NoteData n'a pas d'id.</summary>
        NoteData FindNote(string assetName);
    }
}

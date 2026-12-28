using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.Quests;
using Harmont.UI;
using Harmont.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Harmont.Save
{
    /// <summary>
    /// Sauvegarde et chargement de la partie dans <see cref="SlotCount"/> emplacements : un fichier JSON
    /// (<see cref="SaveData"/>) chacun. L'écriture est atomique : fichier temporaire, puis remplacement ; interrompue,
    /// elle laisse l'ancienne sauvegarde intacte.
    /// Charger recrée la scène et les objets conservés (<see cref="SceneTransitionManager.LoadSave"/>) : ce composant,
    /// posé sur le joueur, est alors détruit et remplacé par celui du nouveau joueur.
    /// Les catalogues sont remplis par Build Player, à relancer après l'ajout d'une quête ou d'une note.
    /// </summary>
    public sealed class SaveManager : MonoBehaviour, ISaveAssets
    {
        public const int SlotCount = 3;

        [SerializeField] ItemDatabase items;
        [SerializeField] QuestData[] quests = Array.Empty<QuestData>();
        [SerializeField] NoteData[] notes = Array.Empty<NoteData>();
        [SerializeField, Min(0f)] float fadeDuration = 0.5f;
        [SerializeField] Color fadeColor = Color.black;

        string _folder;

        /// <summary>Dossier des sauvegardes : « Saves » dans persistentDataPath, sauf pour les tests.</summary>
        public string Folder
        {
            get => _folder ??= Path.Combine(Application.persistentDataPath, "Saves");
            set => _folder = value;
        }

        /// <summary>Durée de la partie en secondes, jeu figé exclu ; une reprise au point de contrôle ne la recule pas.</summary>
        public double PlayTime { get; private set; }

        void Update() => PlayTime += Time.deltaTime;

        /// <summary>Vrai si l'emplacement (0 à <see cref="SlotCount"/> - 1) contient un fichier, lisible ou non.</summary>
        public bool HasSave(int slot) => File.Exists(PathOf(slot));

        /// <summary>
        /// Écrit la partie en cours dans l'emplacement. Faux, l'ancienne sauvegarde restant intacte, si le joueur est
        /// absent ou mort, pendant un changement de scène, dans une scène hors du build ou si le disque refuse.
        /// </summary>
        public bool Save(int slot)
        {
            string path = PathOf(slot);
            PlayerHealth player = FindPlayer();
            if (SceneTransitionManager.IsTransitioning || player == null || player.IsDead) return false;

            string scene = SceneManager.GetActiveScene().path;
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                Debug.LogError($"[Save] Scène « {scene} » absente de la liste des scènes du build : partie non sauvegardée.", this);
                return false;
            }

            SaveData data = Capture(player);
            WorldState.Saveable.SaveTo(data);
            var bridge = FindAnyObjectByType<WorldSaveBridge>();
            if (bridge != null) bridge.Write(data);
            data.savedAt = DateTime.UtcNow.ToString("o");
            data.playTime = PlayTime;
            try
            {
                WriteAtomic(path, data.ToJson());
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Debug.LogError($"[Save] Écriture de {path} impossible : {e.Message}", this);
                return false;
            }
        }

        /// <summary>Lit un emplacement sans le charger ; faux s'il est vide, ou illisible (signalé en erreur).</summary>
        public bool TryRead(int slot, out SaveData data) => TryRead(slot, out data, out _);

        /// <summary>Comme <see cref="TryRead(int, out SaveData)"/>, avec la raison d'un refus.</summary>
        public bool TryRead(int slot, out SaveData data, out SaveProblem problem)
        {
            data = null;
            problem = SaveProblem.Missing;
            string path = PathOf(slot);
            if (!File.Exists(path)) return false;
            try
            {
                data = SaveData.FromJson(File.ReadAllText(path));
                problem = SaveProblem.None;
                return true;
            }
            catch (Exception e) when (e is SaveFormatException or IOException or UnauthorizedAccessException)
            {
                problem = e is SaveFormatException refused ? refused.Problem : SaveProblem.Inaccessible;
                Debug.LogError($"[Save] Lecture de {path} impossible : {e.Message}", this);
                return false;
            }
        }

        /// <summary>
        /// Remplace la partie en cours, même joueur mort, par celle de l'emplacement. Faux, sans rien changer, si elle
        /// est absente ou illisible, si sa scène n'existe plus ou pendant un changement de scène. L'état est en place
        /// à la fin du passage (<see cref="SceneTransitionManager.IsTransitioning"/>). Dans le monde ouvert, la cellule du
        /// joueur est chargée d'abord, puis ses voisines, sous le voile, puis le joueur y est posé (<see cref="WorldSaveBridge"/>).
        /// </summary>
        public bool Load(int slot)
        {
            if (SceneTransitionManager.IsTransitioning || !TryRead(slot, out SaveData data)) return false;
            // Le composant sera détruit avant l'arrivée : seuls ses catalogues servent encore.
            return SceneTransitionManager.LoadSave(data.scene, fadeDuration, fadeColor,
                () => WorldState.Saveable.LoadFrom(data, this),
                player => Arrive(data, player, this));
        }

        /// <summary>Rend l'état avant les Start ; la suite renvoyée, s'il y en a une, est à dérouler sous le voile.</summary>
        static IEnumerator Arrive(SaveData data, PlayerHealth player, ISaveAssets assets)
        {
            var bridge = FindAnyObjectByType<WorldSaveBridge>();
            Apply(data, player, assets, place: bridge == null);
            if (player.TryGetComponent(out SaveManager manager)) manager.PlayTime = data.playTime;
            return bridge != null ? bridge.Arrive(data, player) : null;
        }

        /// <summary>Relève la partie en cours, sauf le <see cref="WorldState"/> ; aussi utilisé par le CheckpointSystem.</summary>
        internal static SaveData Capture(PlayerHealth player)
        {
            var data = new SaveData();
            foreach (ISaveable system in Systems(player)) system.SaveTo(data);
            return data;
        }

        /// <summary>
        /// Rend l'état relevé par <see cref="Capture"/>, dans l'ordre des <see cref="ISaveable.LoadOrder"/>.
        /// <paramref name="place"/> faux : tout sauf la position du joueur, à poser plus tard.
        /// </summary>
        internal static void Apply(SaveData data, PlayerHealth player, ISaveAssets assets, bool place = true)
        {
            List<ISaveable> systems = Systems(player);
            if (!place) systems.RemoveAll(system => system is PlayerMotor);
            var ranks = new SortedSet<int>();
            foreach (ISaveable system in systems) ranks.Add(system.LoadOrder);
            foreach (int rank in ranks)
                foreach (ISaveable system in systems)
                    if (system.LoadOrder == rank) system.LoadFrom(data, assets);
        }

        ItemData ISaveAssets.FindItem(string id) => items != null ? items.Get(id) : null;
        QuestData ISaveAssets.FindQuest(string id) => Array.Find(quests, quest => quest != null && quest.id == id);
        NoteData ISaveAssets.FindNote(string assetName) => Array.Find(notes, note => note != null && note.name == assetName);

        /// <summary>Tout ce qui se sauvegarde, sauf le <see cref="WorldState"/>, relu avant la scène.</summary>
        static List<ISaveable> Systems(PlayerHealth player)
        {
            var systems = new List<ISaveable>(player.GetComponentsInChildren<ISaveable>(true))
            {
                QuestManager.Saveable, DialogueFlags.Saveable, NoteArchive.Saveable, VisitedCells.Saveable,
                MapMarker.Saveable, WorldClock.Saveable,
            };
            if (MoralManager.Instance != null) systems.Add(MoralManager.Instance);
            return systems;
        }

        static PlayerHealth FindPlayer() =>
            PersistentRoot.Current != null ? PersistentRoot.Current.Player : FindAnyObjectByType<PlayerHealth>();

        string PathOf(int slot)
        {
            if (slot < 0 || slot >= SlotCount) throw new ArgumentOutOfRangeException(nameof(slot), slot, null);
            return Path.Combine(Folder, $"save_{slot + 1}.json");
        }

        static void WriteAtomic(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp"; // même dossier, donc même disque : le remplacement est un simple renommage
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true); // sur le disque avant de toucher à l'ancienne sauvegarde
            }
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }
}

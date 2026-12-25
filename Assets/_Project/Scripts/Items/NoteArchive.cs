using System;
using System.Collections.Generic;
using Harmont.Save;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Notes déjà lues, dans l'ordre de première lecture, conservées entre les scènes et vidées au lancement du jeu.
    /// Le point de contrôle les enregistre avec les quêtes : une note lue après lui est à relire.
    /// </summary>
    [NoAutoStaticsCleanup] // vidé à la main par ResetOnLoad
    public static class NoteArchive
    {
        static readonly List<NoteData> s_notes = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnLoad() => Clear();

        public static IReadOnlyList<NoteData> Notes => s_notes;

        /// <summary>Archive la note ; sans effet si elle l'est déjà.</summary>
        public static void Add(NoteData note)
        {
            if (note != null && !s_notes.Contains(note)) s_notes.Add(note);
        }

        public static void Clear() => s_notes.Clear();

        /// <summary>Copie des notes lues, dans l'ordre, pour le point de contrôle.</summary>
        public static NoteData[] CaptureSnapshot() => s_notes.ToArray();

        /// <summary>Remplace toutes les notes par celles de <paramref name="snapshot"/>, dans le même ordre.</summary>
        public static void RestoreSnapshot(NoteData[] snapshot)
        {
            s_notes.Clear();
            s_notes.AddRange(snapshot);
        }

        /// <summary>Accès de la sauvegarde aux notes lues.</summary>
        public static ISaveable Saveable { get; } = new Adapter();

        sealed class Adapter : ISaveable
        {
            public void SaveTo(SaveData data) => data.notes = Array.ConvertAll(CaptureSnapshot(), n => n.name);

            public void LoadFrom(SaveData data, ISaveAssets assets)
            {
                Clear();
                foreach (string id in data.notes)
                {
                    NoteData note = assets.FindNote(id);
                    if (note != null) Add(note);
                    else Debug.LogWarning($"[Save] Note « {id} » inconnue : ignorée.");
                }
            }
        }
    }
}

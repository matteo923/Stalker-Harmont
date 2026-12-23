using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Notes déjà lues, dans l'ordre de première lecture, conservées entre les scènes et vidées au lancement du jeu.
    /// Hors point de contrôle : mourir ne fait pas oublier ce qui a été lu.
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
    }
}

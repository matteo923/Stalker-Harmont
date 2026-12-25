using System;
using System.Collections.Generic;
using Harmont.Save;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Harmont.Dialogue
{
    /// <summary>
    /// Drapeaux posés par les dialogues, conservés entre les scènes et vidés au lancement du jeu.
    /// Le point de contrôle les enregistre avec l'inventaire et la morale.
    /// </summary>
    [NoAutoStaticsCleanup] // vidé à la main par ResetOnLoad
    public static class DialogueFlags
    {
        static readonly HashSet<string> s_flags = new(StringComparer.Ordinal);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnLoad() => Clear();

        public static bool IsSet(string flag) => !string.IsNullOrEmpty(flag) && s_flags.Contains(flag);

        public static void Set(string flag)
        {
            if (!string.IsNullOrEmpty(flag)) s_flags.Add(flag);
        }

        public static void Clear() => s_flags.Clear();

        /// <summary>Copie des drapeaux posés, pour le point de contrôle.</summary>
        public static string[] CaptureSnapshot()
        {
            var snapshot = new string[s_flags.Count];
            s_flags.CopyTo(snapshot);
            return snapshot;
        }

        /// <summary>Remplace tous les drapeaux par ceux de <paramref name="snapshot"/>.</summary>
        public static void RestoreSnapshot(string[] snapshot)
        {
            s_flags.Clear();
            s_flags.UnionWith(snapshot);
        }

        /// <summary>Accès de la sauvegarde aux drapeaux.</summary>
        public static ISaveable Saveable { get; } = new Adapter();

        sealed class Adapter : ISaveable
        {
            public void SaveTo(SaveData data) => data.flags = CaptureSnapshot();
            public void LoadFrom(SaveData data, ISaveAssets assets) => RestoreSnapshot(data.flags);
        }
    }
}

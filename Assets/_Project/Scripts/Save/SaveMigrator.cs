using System;
using System.Collections.Generic;
using Harmont.Quests;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Harmont.Save
{
    /// <summary>Raison pour laquelle une sauvegarde ne peut pas être lue.</summary>
    public enum SaveProblem
    {
        None,
        /// <summary>Emplacement vide.</summary>
        Missing,
        /// <summary>Fichier que le système refuse d'ouvrir ; son contenu est peut-être bon.</summary>
        Inaccessible,
        /// <summary>Texte vide, tronqué ou étranger au jeu.</summary>
        Damaged,
        /// <summary>Il manque une donnée sans laquelle la partie ne peut pas reprendre.</summary>
        Incomplete,
        /// <summary>Version trop ancienne pour être convertie.</summary>
        TooOld,
        /// <summary>Écrite par une version plus récente du jeu.</summary>
        TooRecent,
    }

    /// <summary>Sauvegarde refusée ; <see cref="Problem"/> donne la raison à afficher.</summary>
    public sealed class SaveFormatException : FormatException
    {
        public SaveProblem Problem { get; }

        public SaveFormatException(SaveProblem problem, string message, Exception inner = null) : base(message, inner) =>
            Problem = problem;
    }

    /// <summary>
    /// Fait d'un texte de sauvegarde un <see cref="SaveData"/> sûr à charger : convertit les versions anciennes, refuse
    /// ce qui est illisible ou privé de scène, de position ou de PV, et remplace le reste, s'il manque, par une valeur vide.
    /// Quand <see cref="SaveData.CurrentVersion"/> augmente, ajouter à <see cref="Steps"/> la conversion depuis la
    /// version précédente.
    /// </summary>
    [NoAutoStaticsCleanup] // Steps ne change jamais
    public static class SaveMigrator
    {
        /// <summary>
        /// Conversion d'une version à la suivante. Un champ supprimé ou renommé se relit dans <paramref name="json"/>, le
        /// texte d'origine, avec une classe qui ne déclare que lui.
        /// </summary>
        public delegate void Step(SaveData data, string json);

        /// <summary>Durée de jeu au-delà de laquelle la valeur est forcément fausse (s).</summary>
        const double MaxPlayTime = 1e9;

        /// <summary>Conversions par version de départ. La version 1 est la première : rien à convertir pour l'instant.</summary>
        static readonly IReadOnlyDictionary<int, Step> Steps = new Dictionary<int, Step>();

        /// <exception cref="SaveFormatException">Sauvegarde impossible à charger.</exception>
        public static SaveData Read(string json) => Read(json, SaveData.CurrentVersion, Steps);

        /// <summary>Comme <see cref="Read(string)"/>, vers une version et avec des conversions données (tests).</summary>
        public static SaveData Read(string json, int currentVersion, IReadOnlyDictionary<int, Step> steps)
        {
            SaveData data = Parse(json);
            if (data.version < 0) throw new SaveFormatException(SaveProblem.Damaged, "Numéro de version absent ou faux.");
            if (data.version > currentVersion)
                throw new SaveFormatException(SaveProblem.TooRecent, $"Version {data.version} plus récente que celle du jeu ({currentVersion}).");
            while (data.version < currentVersion)
            {
                if (!steps.TryGetValue(data.version, out Step step))
                    throw new SaveFormatException(SaveProblem.TooOld, $"Version {data.version} trop ancienne (actuelle : {currentVersion}).");
                step(data, json);
                data.version++;
            }
            RequireEssentials(data);
            Repair(data);
            return data;
        }

        static SaveData Parse(string json)
        {
            // Valeurs impossibles, qui restent en place si le texte ne donne pas le champ.
            var data = new SaveData { version = -1, health = float.NaN, position = new Vector3(float.NaN, float.NaN, float.NaN) };
            try
            {
                JsonUtility.FromJsonOverwrite(json, data);
            }
            catch (ArgumentException e)
            {
                throw new SaveFormatException(SaveProblem.Damaged, $"Texte illisible ({e.Message}).", e);
            }
            return data;
        }

        static void RequireEssentials(SaveData data)
        {
            var missing = new List<string>();
            if (string.IsNullOrEmpty(data.scene)) missing.Add(nameof(data.scene));
            if (!IsFinite(data.position)) missing.Add(nameof(data.position));
            if (!float.IsFinite(data.health)) missing.Add(nameof(data.health));
            if (missing.Count > 0)
                throw new SaveFormatException(SaveProblem.Incomplete, $"Champ absent ou faux : {string.Join(", ", missing)}.");
        }

        /// <summary>Ôte tout ce qui ferait échouer la relecture par les systèmes (<see cref="ISaveable.LoadFrom"/>).</summary>
        static void Repair(SaveData data)
        {
            data.savedAt ??= "";
            data.worn ??= "";
            if (!(data.playTime >= 0d && data.playTime <= MaxPlayTime)) data.playTime = 0d;
            if (!(data.worldHour >= 0d && data.worldHour < 24d)) data.worldHour = -1d;
            Repair(ref data.rotation);

            Repair(ref data.inventory);
            Repair(ref data.charges);
            Repair(ref data.notes);
            Repair(ref data.flags);
            Repair(ref data.visited);
            if (!IsFinite(data.mapMarker)) (data.mapMarker, data.hasMapMarker) = (Vector3.zero, false);
            data.quests = ValidQuests(data.quests);

            data.moral ??= new SavedMoral();
            if (!float.IsFinite(data.moral.score)) data.moral.score = 0f;
            Repair(ref data.moral.history);

            Repair(ref data.world);
            data.world = Array.FindAll(data.world, scene => scene != null && !string.IsNullOrEmpty(scene.path));
            foreach (SavedScene scene in data.world) Repair(scene);
        }

        static void Repair(SavedScene scene)
        {
            Repair(ref scene.seen);
            Repair(ref scene.taken);
            Repair(ref scene.resolved);
            scene.resolved = Array.FindAll(scene.resolved, id => !string.IsNullOrEmpty(id));
            scene.containers = WithId(scene.containers, container => container.id);
            scene.doors = WithId(scene.doors, door => door.id);
            scene.corpses = WithId(scene.corpses, corpse => corpse.id);
            scene.artifacts = WithId(scene.artifacts, spawner => spawner.id);
            scene.shops = WithId(scene.shops, shop => shop.id);

            for (int i = 0; i < scene.containers.Length; i++) Repair(ref scene.containers[i].stacks);
            for (int i = 0; i < scene.artifacts.Length; i++) Repair(ref scene.artifacts[i].taken);
            for (int i = 0; i < scene.shops.Length; i++) Repair(ref scene.shops[i].stock);
            for (int i = 0; i < scene.corpses.Length; i++)
            {
                ref SavedCorpse corpse = ref scene.corpses[i];
                Repair(ref corpse.rotation);
                Repair(ref corpse.weaponRotation);
                Repair(ref corpse.bonePositions);
                Repair(ref corpse.boneRotations);
                for (int bone = 0; bone < corpse.boneRotations.Length; bone++) Repair(ref corpse.boneRotations[bone]);
            }
        }

        /// <summary>Une seule entrée par quête, à l'état connu et à l'étape positive.</summary>
        static SavedQuest[] ValidQuests(SavedQuest[] quests)
        {
            var ids = new HashSet<string>();
            return Array.FindAll(quests ?? Array.Empty<SavedQuest>(), quest => !string.IsNullOrEmpty(quest.id)
                && Enum.IsDefined(typeof(QuestStatus), quest.status) && quest.step >= 0 && ids.Add(quest.id));
        }

        static T[] WithId<T>(T[] entries, Func<T, string> idOf) =>
            Array.FindAll(entries ?? Array.Empty<T>(), entry => !string.IsNullOrEmpty(idOf(entry)));

        static void Repair<T>(ref T[] list) => list ??= Array.Empty<T>();

        /// <summary>Une rotation absente vaut (0, 0, 0, 0), qu'un Transform refuse.</summary>
        static void Repair(ref Quaternion rotation)
        {
            float length = Quaternion.Dot(rotation, rotation);
            if (!float.IsFinite(length) || length < 0.5f) rotation = Quaternion.identity;
        }

        static bool IsFinite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
    }
}

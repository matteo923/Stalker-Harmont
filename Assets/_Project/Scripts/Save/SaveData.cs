using System;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Quests;
using UnityEngine;

namespace Harmont.Save
{
    /// <summary>
    /// Contenu d'une sauvegarde, écrit en JSON par JsonUtility : champs publics, ni dictionnaire ni valeur nulle
    /// (liste vide ou texte vide à la place). Les assets y figurent par identifiant (<see cref="ISaveAssets"/>).
    /// Tout changement incompatible de ces champs augmente <see cref="CurrentVersion"/> et ajoute
    /// une conversion à <see cref="SaveMigrator"/>.
    /// </summary>
    [Serializable]
    public sealed class SaveData
    {
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;
        /// <summary>Date UTC de la sauvegarde (ISO 8601) ; vide dans un point de contrôle ou un fichier plus ancien que ce champ.</summary>
        public string savedAt = "";
        /// <summary>Durée de jeu en secondes, hors pause.</summary>
        public double playTime;
        /// <summary>Chemin de la scène où se trouve le joueur.</summary>
        public string scene = "";
        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
        /// <summary>Partie sauvegardée dans le monde ouvert (WorldSaveBridge) ; faux dans un fichier plus ancien que ce champ.</summary>
        public bool openWorld;
        /// <summary>Cellule du joueur dans le monde ouvert (WorldGrid), chargée avant de l'y poser.</summary>
        public Vector2Int cell;
        public float health;
        public int money;

        public SavedStack[] inventory = Array.Empty<SavedStack>();
        public int bolts;
        /// <summary>Id de l'artefact porté ; vide si aucun.</summary>
        public string worn = "";
        public SavedCharges[] charges = Array.Empty<SavedCharges>();

        public SavedQuest[] quests = Array.Empty<SavedQuest>();
        /// <summary>Notes lues (noms d'asset), dans l'ordre de lecture.</summary>
        public string[] notes = Array.Empty<string>();
        public string[] flags = Array.Empty<string>();
        public SavedMoral moral = new();
        /// <summary>Cellules du monde ouvert où le joueur est entré (VisitedCells) ; vide dans un fichier plus ancien que ce champ.</summary>
        public Vector2Int[] visited = Array.Empty<Vector2Int>();
        /// <summary>Repère placé par le joueur sur la carte (MapMarker), si <see cref="hasMapMarker"/> ; absent d'un fichier plus ancien.</summary>
        public Vector3 mapMarker;
        public bool hasMapMarker;
        /// <summary>Heure du monde (WorldClock), de 0 à 24 exclu ; -1 si l'horloge n'a pas tourné ou si le fichier est plus ancien que ce champ.</summary>
        public double worldHour = -1d;
        /// <summary>État de chaque scène visitée, donc de chaque cellule du monde ouvert.</summary>
        public SavedScene[] world = Array.Empty<SavedScene>();

        public string ToJson(bool prettyPrint = false) => JsonUtility.ToJson(this, prettyPrint);

        /// <summary>Relit une sauvegarde, convertie et réparée au besoin par <see cref="SaveMigrator"/>.</summary>
        /// <exception cref="SaveFormatException">Sauvegarde impossible à charger.</exception>
        public static SaveData FromJson(string json) => SaveMigrator.Read(json);
    }

    /// <summary>Pile d'un inventaire (joueur ou conteneur).</summary>
    [Serializable]
    public struct SavedStack
    {
        public string item;
        public int slot;
        public int amount;

        internal static SavedStack[] From(InventorySnapshot snapshot)
        {
            var stacks = new List<SavedStack>(snapshot.Entries.Count);
            foreach (InventorySnapshot.Entry entry in snapshot.Entries)
            {
                if (string.IsNullOrEmpty(entry.Item.Id))
                    Debug.LogError($"[Save] « {entry.Item.name} » n'a pas d'id : objet non sauvegardé.", entry.Item);
                else stacks.Add(new SavedStack { item = entry.Item.Id, slot = entry.Slot, amount = entry.Amount });
            }
            return stacks.ToArray();
        }

        internal static InventorySnapshot ToSnapshot(SavedStack[] stacks, ISaveAssets assets)
        {
            var entries = new List<InventorySnapshot.Entry>(stacks.Length);
            foreach (SavedStack stack in stacks)
            {
                ItemData item = assets.FindItem(stack.item);
                if (item != null) entries.Add(new InventorySnapshot.Entry(item, stack.slot, stack.amount));
                else Debug.LogWarning($"[Save] Objet « {stack.item} » inconnu : ignoré.");
            }
            return new InventorySnapshot(entries);
        }
    }

    /// <summary>Charges dépensées d'un artefact répulsif.</summary>
    [Serializable]
    public struct SavedCharges
    {
        public string artifact;
        public int used;
    }

    [Serializable]
    public struct SavedQuest
    {
        public string id;
        public QuestStatus status;
        /// <summary>Nombre d'étapes franchies.</summary>
        public int step;
    }

    [Serializable]
    public sealed class SavedMoral
    {
        public float score;
        public SavedMoralChange[] history = Array.Empty<SavedMoralChange>();

        internal MoralSnapshot ToSnapshot() =>
            new(score, Array.ConvertAll(history, change => new MoralChange(change.reason, change.delta)));
    }

    [Serializable]
    public struct SavedMoralChange
    {
        public string reason;
        public float delta;
    }

    /// <summary>Mémoire d'une scène (WorldState) : chaque objet y est désigné par son UniqueId.</summary>
    [Serializable]
    public sealed class SavedScene
    {
        public string path = "";
        /// <summary>Objets vus éveillés au moins une fois.</summary>
        public string[] seen = Array.Empty<string>();
        /// <summary>Objets ramassés.</summary>
        public string[] taken = Array.Empty<string>();
        public SavedContainer[] containers = Array.Empty<SavedContainer>();
        public SavedDoor[] doors = Array.Empty<SavedDoor>();
        public SavedCorpse[] corpses = Array.Empty<SavedCorpse>();
        public SavedArtifacts[] artifacts = Array.Empty<SavedArtifacts>();
        public SavedShop[] shops = Array.Empty<SavedShop>();
        /// <summary>Rencontres jouées et anomalies déjouées (CellStateTag) ; vide dans un fichier plus ancien que ce champ.</summary>
        public string[] resolved = Array.Empty<string>();
    }

    [Serializable]
    public struct SavedContainer
    {
        public string id;
        public SavedStack[] stacks;
    }

    [Serializable]
    public struct SavedDoor
    {
        public string id;
        public bool open, locked;
        public float angle;
    }

    /// <summary>PNJ mort ; un vivant n'est pas enregistré.</summary>
    [Serializable]
    public struct SavedCorpse
    {
        public string id;
        public Vector3 position;
        public Quaternion rotation;
        public Faction faction;
        public bool penalized;
        public Vector3[] bonePositions;
        public Quaternion[] boneRotations;
        public bool settled;
        public bool hasWeapon;
        public Vector3 weaponPosition;
        public Quaternion weaponRotation;
    }

    [Serializable]
    public struct SavedArtifacts
    {
        public string id;
        public int seed;
        public bool[] taken;
    }

    [Serializable]
    public struct SavedShop
    {
        public string id;
        public int[] stock;
    }
}

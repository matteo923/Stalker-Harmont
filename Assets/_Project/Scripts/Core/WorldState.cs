using System;
using System.Collections.Generic;
using System.Linq;
using Harmont.AI;
using Harmont.Anomalies;
using Harmont.Combat;
using Harmont.Items;
using Harmont.Save;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Harmont.Core
{
    /// <summary>
    /// Mémoire du monde, par scène : objets ramassés, contenu des conteneurs, portes, PNJ morts, artefacts pris,
    /// stock des boutiques, rencontres jouées et anomalies déjouées (<see cref="CellStateTag"/>).
    /// Une cellule du monde est une scène : elle a donc son propre état, que le <see cref="World.CellStreamer"/> relève
    /// avant de la décharger et lui rend quand elle revient.
    /// Le <see cref="SceneTransitionManager"/> relève la scène quittée (<see cref="Capture"/>) et rétablit la scène
    /// retrouvée (<see cref="Restore"/>). L'état est lu sur les objets au moment du départ : une reprise au point de
    /// contrôle, qui rend un artefact ou un contenu, est donc prise en compte. Seuls comptent les objets qui portent un
    /// <see cref="UniqueId"/>. Oubliée avec les objets conservés (<see cref="PersistentRoot.Clear"/>).
    /// </summary>
    [NoAutoStaticsCleanup] // Scenes vidé à la main par ResetStatics
    public static class WorldState
    {
        sealed class SceneRecord
        {
            /// <summary>Objets vus éveillés : un absent au départ a été ramassé.</summary>
            public readonly HashSet<string> seen = new();
            public readonly HashSet<string> taken = new();
            public readonly Dictionary<string, ObjectRecord> objects = new();
        }

        sealed class ObjectRecord
        {
            public InventorySnapshot contents;
            public DoorState? door;
            public CorpseState corpse;
            public ArtifactSpawnerState artifacts;
            public int[] shopStock;
            public bool resolved;
        }

        static readonly Dictionary<string, SceneRecord> Scenes = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Clear();

        /// <summary>Oublie toutes les scènes.</summary>
        public static void Clear() => Scenes.Clear();

        internal static void Register(UniqueId identity)
        {
            if (!string.IsNullOrEmpty(identity.Id)) RecordOf(identity.gameObject.scene).seen.Add(identity.Id);
        }

        /// <summary>Relève la scène active et les autres scènes chargées : les cellules autour du joueur.</summary>
        public static void CaptureLoaded()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded) Capture(scene); // une scène en cours de déchargement est déjà relevée
            }
        }

        /// <summary>Relève l'état de la scène, juste avant de la quitter. Rien n'est gardé d'une scène sans objet à mémoriser.</summary>
        public static void Capture(Scene scene)
        {
            if (!Scenes.ContainsKey(scene.path) && !Identities(scene).Any()) return;
            SceneRecord record = RecordOf(scene);
            record.objects.Clear();
            foreach (UniqueId identity in Identities(scene))
                if (identity.TryGetComponent(out WorldItem item) && item.IsTaken) continue; // éteint, mais ramassé
                else if (!record.objects.TryAdd(identity.Id, CaptureObject(identity)))
                    Debug.LogError($"[WorldState] Identifiant « {identity.Id} » en double dans {scene.name}.", identity);

            record.taken.Clear();
            foreach (string id in record.seen)
                if (!record.objects.ContainsKey(id)) record.taken.Add(id);
        }

        /// <summary>
        /// Rend à la scène l'état de son dernier départ ; sans effet à la première visite. À appeler entre les Awake
        /// et les Start de la scène (<see cref="SceneManager.sceneLoaded"/>).
        /// </summary>
        public static void Restore(Scene scene)
        {
            if (!Scenes.TryGetValue(scene.path, out SceneRecord record)) return;
            var checkpoints = record.taken.Count > 0 ? Object.FindAnyObjectByType<CheckpointSystem>() : null;
            foreach (UniqueId identity in Identities(scene))
            {
                if (record.taken.Contains(identity.Id))
                {
                    if (checkpoints != null && identity.TryGetComponent(out WorldItem item) && checkpoints.Remembers(item))
                    {
                        item.Withdraw(); // ramassé depuis le point de contrôle : une reprise le rendra
                        continue;
                    }
                    identity.gameObject.SetActive(false); // la destruction attend la fin de l'image
                    Object.Destroy(identity.gameObject);
                }
                else if (record.objects.TryGetValue(identity.Id, out ObjectRecord state)) RestoreObject(identity, state);
            }
        }

        /// <summary>
        /// Rend un butin enregistré à un objet dont la cellule a été déchargée depuis : dans la mémoire de sa scène et, si
        /// elle est revenue, sur l'objet lui-même. Ce qui est null reste tel quel. Pour le <see cref="CheckpointSystem"/>.
        /// </summary>
        internal static void RestoreLoot(string scenePath, string id, InventorySnapshot contents = null,
            bool[] artifactsTaken = null, int[] shopStock = null)
        {
            if (Scenes.TryGetValue(scenePath, out SceneRecord record) && record.objects.TryGetValue(id, out ObjectRecord state))
            {
                if (contents != null) state.contents = contents;
                if (artifactsTaken != null && state.artifacts != null)
                    state.artifacts = new ArtifactSpawnerState { seed = state.artifacts.seed, taken = artifactsTaken };
                if (shopStock != null) state.shopStock = shopStock;
            }

            Scene scene = SceneManager.GetSceneByPath(scenePath);
            if (!scene.isLoaded) return;
            foreach (UniqueId identity in Identities(scene))
            {
                if (identity.Id != id) continue;
                if (contents != null && identity.TryGetComponent(out LootContainer container))
                    container.Inventory.RestoreSnapshot(contents);
                if (artifactsTaken != null && identity.TryGetComponent(out ArtifactSpawner spawner))
                    spawner.RestoreTaken(artifactsTaken);
                if (shopStock != null && identity.TryGetComponent(out ShopManager shop)) shop.RestoreStock(shopStock);
                return;
            }
        }

        /// <summary>
        /// Rend à une porte, ou à un PNJ mort depuis (<paramref name="living"/>), son état du point de contrôle alors que sa
        /// cellule a été déchargée : dans la mémoire de la scène et, si elle est revenue, sur l'objet. Un PNJ encore
        /// déchargé reviendra vivant à sa place de départ, comme tout PNJ d'une cellule qui se charge.
        /// </summary>
        internal static void Rewind(string scenePath, string id, DoorState? door = null, LivingState living = null)
        {
            if (Scenes.TryGetValue(scenePath, out SceneRecord record) && record.objects.TryGetValue(id, out ObjectRecord state))
            {
                if (door.HasValue) state.door = door;
                if (living != null) state.corpse = null;
            }

            Scene scene = SceneManager.GetSceneByPath(scenePath);
            if (!scene.isLoaded) return;
            foreach (UniqueId identity in Identities(scene))
            {
                if (identity.Id != id) continue;
                if (door.HasValue && identity.TryGetComponent(out Door live)) live.RestoreState(door.Value);
                if (living != null && identity.TryGetComponent(out NPCDeath death)) death.Revive(living);
                return;
            }
        }

        /// <summary>
        /// Oublie le ramassage d'un objet au sol dont la cellule a été déchargée depuis et, si elle est revenue, remet
        /// l'objet à sa place. Pour le <see cref="CheckpointSystem"/>.
        /// </summary>
        internal static void PutBack(string scenePath, string id)
        {
            if (Scenes.TryGetValue(scenePath, out SceneRecord record)) record.taken.Remove(id);
            Scene scene = SceneManager.GetSceneByPath(scenePath);
            if (!scene.isLoaded) return;
            foreach (UniqueId identity in Identities(scene))
                if (identity.Id == id && identity.TryGetComponent(out WorldItem item)) item.PutBack();
        }

        static ObjectRecord CaptureObject(UniqueId identity)
        {
            var state = new ObjectRecord();
            if (identity.TryGetComponent(out LootContainer container)) state.contents = container.Inventory.CaptureSnapshot();
            if (identity.TryGetComponent(out Door door)) state.door = door.CaptureState();
            if (identity.TryGetComponent(out NPCDeath death)) state.corpse = death.CaptureCorpse();
            if (identity.TryGetComponent(out ArtifactSpawner spawner)) state.artifacts = spawner.CaptureState();
            if (identity.TryGetComponent(out ShopManager shop)) state.shopStock = shop.CaptureStock();
            if (identity.TryGetComponent(out CellStateTag tag)) state.resolved = tag.IsResolved;
            return state;
        }

        static void RestoreObject(UniqueId identity, ObjectRecord state)
        {
            if (state.resolved && identity.TryGetComponent(out CellStateTag tag)) tag.Resolve();
            // Contenu avant la mort : le butin retiré d'un vivant n'est pas un vol sur un cadavre.
            if (state.contents != null && identity.TryGetComponent(out LootContainer container))
                container.Inventory.RestoreSnapshot(state.contents);
            if (state.artifacts != null && identity.TryGetComponent(out ArtifactSpawner spawner))
                spawner.RestoreState(state.artifacts);
            if (state.shopStock != null && identity.TryGetComponent(out ShopManager shop)) shop.RestoreStock(state.shopStock);
            if (!identity.gameObject.activeInHierarchy) return; // porte et PNJ pas encore éveillés
            if (state.door.HasValue && identity.TryGetComponent(out Door door)) door.RestoreState(state.door.Value);
            if (state.corpse != null && identity.TryGetComponent(out NPCDeath death)) death.RestoreCorpse(state.corpse);
        }

        /// <summary>
        /// Accès de la sauvegarde à la mémoire du monde et aux scènes chargées, relevées à cet instant. À relire avant de
        /// charger la scène sauvegardée : <see cref="Restore"/> lui rend ensuite son état, comme à un retour du joueur.
        /// </summary>
        public static ISaveable Saveable { get; } = new Adapter();

        sealed class Adapter : ISaveable
        {
            public void SaveTo(SaveData data)
            {
                CaptureLoaded();
                data.scene = SceneManager.GetActiveScene().path;
                var world = new List<SavedScene>(Scenes.Count);
                foreach (var pair in Scenes) world.Add(ToSaved(pair.Key, pair.Value));
                data.world = world.ToArray();
            }

            public void LoadFrom(SaveData data, ISaveAssets assets)
            {
                Clear();
                foreach (SavedScene saved in data.world) Scenes[saved.path] = FromSaved(saved, assets);
            }
        }

        static SavedScene ToSaved(string path, SceneRecord record)
        {
            var containers = new List<SavedContainer>();
            var doors = new List<SavedDoor>();
            var corpses = new List<SavedCorpse>();
            var artifacts = new List<SavedArtifacts>();
            var shops = new List<SavedShop>();
            var resolved = new List<string>();
            // Triés : le même monde donne toujours le même texte.
            foreach (var pair in new SortedDictionary<string, ObjectRecord>(record.objects, StringComparer.Ordinal))
            {
                string id = pair.Key;
                ObjectRecord state = pair.Value;
                if (state.contents != null) containers.Add(new SavedContainer { id = id, stacks = SavedStack.From(state.contents) });
                if (state.door is { } door)
                    doors.Add(new SavedDoor { id = id, open = door.open, locked = door.locked, angle = door.angle });
                if (state.corpse != null) corpses.Add(ToSaved(id, state.corpse));
                if (state.artifacts != null)
                    artifacts.Add(new SavedArtifacts { id = id, seed = state.artifacts.seed, taken = state.artifacts.taken });
                if (state.shopStock != null) shops.Add(new SavedShop { id = id, stock = state.shopStock });
                if (state.resolved) resolved.Add(id);
            }
            return new SavedScene
            {
                path = path,
                seen = Sorted(record.seen),
                taken = Sorted(record.taken),
                containers = containers.ToArray(),
                doors = doors.ToArray(),
                corpses = corpses.ToArray(),
                artifacts = artifacts.ToArray(),
                shops = shops.ToArray(),
                resolved = resolved.ToArray(),
            };
        }

        static SavedCorpse ToSaved(string id, CorpseState corpse)
        {
            Pose weapon = corpse.weapon ?? Pose.identity;
            return new SavedCorpse
            {
                id = id,
                position = corpse.position,
                rotation = corpse.rotation,
                faction = corpse.faction,
                penalized = corpse.penalized,
                bonePositions = corpse.pose.positions,
                boneRotations = corpse.pose.rotations,
                settled = corpse.pose.settled,
                hasWeapon = corpse.weapon.HasValue,
                weaponPosition = weapon.position,
                weaponRotation = weapon.rotation,
            };
        }

        static SceneRecord FromSaved(SavedScene saved, ISaveAssets assets)
        {
            var record = new SceneRecord();
            record.seen.UnionWith(saved.seen);
            record.taken.UnionWith(saved.taken);
            foreach (SavedContainer container in saved.containers)
                ObjectOf(container.id).contents = SavedStack.ToSnapshot(container.stacks, assets);
            foreach (SavedDoor door in saved.doors)
                ObjectOf(door.id).door = new DoorState(door.open, door.locked, door.angle);
            foreach (SavedCorpse corpse in saved.corpses)
                ObjectOf(corpse.id).corpse = new CorpseState
                {
                    position = corpse.position,
                    rotation = corpse.rotation,
                    faction = corpse.faction,
                    penalized = corpse.penalized,
                    pose = new RagdollPose
                    {
                        positions = corpse.bonePositions,
                        rotations = corpse.boneRotations,
                        settled = corpse.settled,
                    },
                    weapon = corpse.hasWeapon ? new Pose(corpse.weaponPosition, corpse.weaponRotation) : null,
                };
            foreach (SavedArtifacts spawner in saved.artifacts)
                ObjectOf(spawner.id).artifacts = new ArtifactSpawnerState { seed = spawner.seed, taken = spawner.taken };
            foreach (SavedShop shop in saved.shops) ObjectOf(shop.id).shopStock = shop.stock;
            foreach (string id in saved.resolved) ObjectOf(id).resolved = true;
            return record;

            ObjectRecord ObjectOf(string id)
            {
                if (!record.objects.TryGetValue(id, out ObjectRecord state)) record.objects[id] = state = new ObjectRecord();
                return state;
            }
        }

        static string[] Sorted(HashSet<string> ids)
        {
            var sorted = new string[ids.Count];
            ids.CopyTo(sorted);
            Array.Sort(sorted, StringComparer.Ordinal);
            return sorted;
        }

        static SceneRecord RecordOf(Scene scene)
        {
            if (!Scenes.TryGetValue(scene.path, out SceneRecord record)) Scenes[scene.path] = record = new SceneRecord();
            return record;
        }

        static IEnumerable<UniqueId> Identities(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (UniqueId identity in root.GetComponentsInChildren<UniqueId>(true))
                    if (!string.IsNullOrEmpty(identity.Id)) yield return identity;
        }
    }
}

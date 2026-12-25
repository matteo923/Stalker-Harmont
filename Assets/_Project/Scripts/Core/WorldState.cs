using System.Collections.Generic;
using Harmont.AI;
using Harmont.Anomalies;
using Harmont.Items;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Harmont.Core
{
    /// <summary>
    /// Mémoire du monde, par scène : objets ramassés, contenu des conteneurs, portes, PNJ morts, artefacts pris
    /// et stock des boutiques.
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

        /// <summary>Relève l'état de la scène, juste avant de la quitter.</summary>
        public static void Capture(Scene scene)
        {
            SceneRecord record = RecordOf(scene);
            record.objects.Clear();
            foreach (UniqueId identity in Identities(scene))
                if (!record.objects.TryAdd(identity.Id, CaptureObject(identity)))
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
            foreach (UniqueId identity in Identities(scene))
            {
                if (record.taken.Contains(identity.Id))
                {
                    identity.gameObject.SetActive(false); // la destruction attend la fin de l'image
                    Object.Destroy(identity.gameObject);
                }
                else if (record.objects.TryGetValue(identity.Id, out ObjectRecord state)) RestoreObject(identity, state);
            }
        }

        static ObjectRecord CaptureObject(UniqueId identity)
        {
            var state = new ObjectRecord();
            if (identity.TryGetComponent(out LootContainer container)) state.contents = container.Inventory.CaptureSnapshot();
            if (identity.TryGetComponent(out Door door)) state.door = door.CaptureState();
            if (identity.TryGetComponent(out NPCDeath death)) state.corpse = death.CaptureCorpse();
            if (identity.TryGetComponent(out ArtifactSpawner spawner)) state.artifacts = spawner.CaptureState();
            if (identity.TryGetComponent(out ShopManager shop)) state.shopStock = shop.CaptureStock();
            return state;
        }

        static void RestoreObject(UniqueId identity, ObjectRecord state)
        {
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

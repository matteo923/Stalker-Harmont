#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Harmont.Anomalies;
using Harmont.Core;
using Harmont.Items;
using Harmont.Quests;
using Harmont.Save;
using Harmont.World;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// État par cellule (<see cref="WorldState"/>, <see cref="CellStateTag"/>) avec le vrai <see cref="CellStreamer"/>.
    /// Les cellules n'ont encore que leur terrain : le test y pose ses objets à chaque chargement, avant que le streamer
    /// ne rende l'état, comme s'ils étaient enregistrés dans la scène.
    /// </summary>
    public sealed class CellStatePlayModeTests
    {
        const float LoadTimeout = 30f;
        static readonly Vector2Int Home = new(3, 1);

        readonly List<Object> _created = new();
        Scene _scene;
        Transform _target;
        CellStreamer _streamer;
        InventoryManager _inventory;
        ItemData _item;
        int _populated;

        [SetUp]
        public void SetUp()
        {
            WorldState.Clear();
            _populated = 0;
            _scene = SceneManager.CreateScene($"CellStateTests_{Time.frameCount}");
            SceneManager.SetActiveScene(_scene);

            var config = ScriptableObject.CreateInstance<InventoryConfig>();
            _created.Add(config);
            _item = ScriptableObject.CreateInstance<ItemData>();
            _created.Add(_item);
            SetString(_item, "id", "cell_state_test");

            var player = new GameObject("Player");
            _target = player.transform;
            _target.position = WorldGrid.CenterOf(Home);
            _inventory = player.AddComponent<InventoryManager>();
            _inventory.Initialize(config);

            SceneManager.sceneLoaded += Populate; // avant l'abonnement du streamer
            _streamer = new GameObject("CellStreamer").AddComponent<CellStreamer>();
            _streamer.Target = _target;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            SceneManager.sceneLoaded -= Populate;
            Object.DestroyImmediate(_streamer.gameObject);
            yield return null;
            SceneManager.SetActiveScene(SceneManager.CreateScene($"CellStateTests_Empty_{Time.frameCount}"));
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene != _scene && !scene.name.StartsWith("Cell_")) continue;
                while (!scene.isLoaded) yield return null;
                yield return SceneManager.UnloadSceneAsync(scene, UnloadSceneOptions.UnloadAllEmbeddedSceneObjects);
            }
            foreach (Object item in _created) Object.Destroy(item);
            _created.Clear();
            WorldState.Clear();
        }

        /// <summary>À 3 cellules, le streamer garde la cellule ; à 4, il la décharge puis la recharge.</summary>
        [UnityTest]
        [Timeout(120000)]
        public IEnumerator PickedUpItem_StaysGone_AfterLeavingAndReturning([Values(3, 4)] int distance)
        {
            yield return ChangeHome();
            yield return MoveTo(Home + Vector2Int.up * distance);
            Assert.AreEqual(distance <= CellStreamer.UnloadDistance, _streamer.IsLoaded(Home), "Cellule de départ.");
            yield return MoveTo(Home);
            Assert.AreEqual(distance > CellStreamer.UnloadDistance ? 2 : 1, _populated, "Chargements de la cellule.");
            AssertHomeChanged();
        }

        /// <summary>Sauvegarde faite au loin, partie oubliée, sauvegarde relue : la cellule revient dans le même état.</summary>
        [UnityTest]
        [Timeout(120000)]
        public IEnumerator SaveMadeFarAway_GivesTheCellBack()
        {
            yield return ChangeHome();
            yield return MoveTo(Home + Vector2Int.up * 4);
            var data = new SaveData();
            WorldState.Saveable.SaveTo(data);
            Assert.AreEqual(1, data.world.Length, "Seule la cellule qui a des objets est gardée.");
            WorldState.Clear();
            WorldState.Saveable.LoadFrom(data, new Assets(_item));
            yield return MoveTo(Home);
            AssertHomeChanged();
        }

        IEnumerator ChangeHome()
        {
            yield return MoveTo(Home);
            Assert.AreEqual(PickupResult.PickedUp, Find("Taken").GetComponent<WorldItem>().TryPickup(_inventory));
            Assert.IsTrue(Find("Crate").GetComponent<LootContainer>().Inventory.Remove(_item));
            Find("Door").GetComponent<Door>().Open();
            Find("Anomaly").GetComponent<CellStateTag>().Resolve();
            yield return null;
        }

        void AssertHomeChanged()
        {
            Assert.IsNull(Find("Taken"), "Objet ramassé réapparu.");
            Assert.IsNotNull(Find("Left"), "Objet laissé perdu.");
            Assert.IsTrue(Find("Crate").GetComponent<LootContainer>().IsEmpty, "Caisse remplie.");
            Assert.IsTrue(Find("Door").GetComponent<Door>().IsOpen, "Porte refermée.");
            Assert.IsTrue(Find("Anomaly").GetComponent<CellStateTag>().IsResolved, "Anomalie à déjouer de nouveau.");
            Assert.IsFalse(Find("OtherAnomaly").GetComponent<CellStateTag>().IsResolved, "Anomalie jamais déjouée.");
        }

        /// <summary>
        /// Déplace le joueur et attend une seconde sans chargement ni déchargement. Une sauvegarde à chaque image : elle
        /// ne doit pas prendre une cellule en train de partir pour une cellule vidée.
        /// </summary>
        IEnumerator MoveTo(Vector2Int cell)
        {
            _target.position = WorldGrid.CenterOf(cell);
            float timeout = Time.realtimeSinceStartup + LoadTimeout, quiet = Time.realtimeSinceStartup;
            int changes = 0, seen = 0;
            void Count(Vector2Int _) => changes++;
            _streamer.CellLoaded += Count;
            _streamer.CellUnloaded += Count;
            while (!_streamer.IsLoaded(cell) || Time.realtimeSinceStartup - quiet < 1f)
            {
                Assert.Less(Time.realtimeSinceStartup, timeout, "Chargement trop long.");
                if (seen != changes)
                {
                    seen = changes;
                    quiet = Time.realtimeSinceStartup;
                }
                WorldState.Saveable.SaveTo(new SaveData());
                yield return null;
            }
            _streamer.CellLoaded -= Count;
            _streamer.CellUnloaded -= Count;
        }

        void Populate(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != WorldGrid.SceneNameOf(Home)) return;
            _populated++;
            Place(scene, "Taken", go => go.AddComponent<WorldItem>().Setup(_item, 1));
            Place(scene, "Left", go => go.AddComponent<WorldItem>().Setup(_item, 1));
            Place(scene, "Crate", go =>
            {
                var crate = go.AddComponent<LootContainer>();
                go.GetComponent<InventoryManager>().Initialize(_inventory.Config);
                crate.SetContents(new[] { new LootEntry(_item, 1) });
            });
            Place(scene, "Door", go => go.AddComponent<Door>());
            Place(scene, "Anomaly", go => go.AddComponent<GravityAnomaly>());
            Place(scene, "OtherAnomaly", go => go.AddComponent<GravityAnomaly>());
        }

        /// <summary>Éteint jusqu'à ce que l'identifiant soit écrit : l'Awake l'enregistre.</summary>
        static void Place(Scene scene, string name, System.Action<GameObject> build)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.position = WorldGrid.CenterOf(Home) + Vector3.up * 20f;
            go.AddComponent<CellStateTag>();
            SetString(go.GetComponent<UniqueId>(), "id", name);
            build(go);
            go.SetActive(true);
        }

        static GameObject Find(string name) => SceneManager.GetSceneByName(WorldGrid.SceneNameOf(Home))
            .GetRootGameObjects().FirstOrDefault(go => go.name == name);

        static void SetString(Object target, string field, string value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).stringValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        sealed class Assets : ISaveAssets
        {
            readonly ItemData _item;
            public Assets(ItemData item) => _item = item;
            public ItemData FindItem(string id) => id == _item.Id ? _item : null;
            public QuestData FindQuest(string id) => null;
            public NoteData FindNote(string assetName) => null;
        }
    }
}
#endif

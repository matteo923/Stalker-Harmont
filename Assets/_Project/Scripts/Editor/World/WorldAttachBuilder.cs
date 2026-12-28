using System.Collections.Generic;
using System.Linq;
using Harmont.Anomalies;
using Harmont.Core;
using Harmont.Items;
using Harmont.World;
using Unity.AI.Navigation;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Harmont.Editor
{
    /// <summary>
    /// Pose dans la grille (Docs/world_plan.md) les lieux bâtis autour de l'origine par leurs propres scripts, tournés d'un
    /// quart de tour : l'axe nord de leur scène regarde l'est, dans le sens du trajet de l'Acte I.
    /// Rue Harmont, cellule (0, 3) : Harmont_Street.unity est la scène de base du monde, toujours chargée, avec le joueur et le
    /// <see cref="CellStreamer"/> ; sa cellule apporte le terrain et la NavMesh. Le bar y ramène, comme avant.
    /// Décharge, cellule (7, 3) : le contenu de S1_IndustrialDump.unity est copié dans la scène de la cellule, sans ce que la
    /// rue porte déjà (joueur, HUD, morale, lumière du jour, volume de nuit), mur sud ouvert, brouillard limité à l'enceinte.
    /// Les NavMesh des deux cellules sont recuites avec ces décors en place, puis contrôlées : la porte de la rue, puis l'entrée
    /// et chaque point d'apparition de la décharge sont reliés au bord de leur cellule.
    /// À relancer après Build Sector 1 ; Build World l'appelle, et Build Harmont Street pose lui-même la rue. Réexécutable : de la
    /// cellule (7, 3), seul l'objet S1_IndustrialDump est remplacé.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class WorldAttachBuilder
    {
        const string MenuPath = "Tools/Harmont/Build World Attach";
        const string LogPrefix = "[Harmont] Build World Attach : ";
        const string NpcPrefabPath = "Assets/_Project/Prefabs/NPC_Stalker.prefab";
        const string EnvironmentLayer = "Environment";
        const string WorldName = "World";

        internal static readonly Vector2Int StreetCell = new(0, 3), DumpCell = new(7, 3);

        /// <summary>Route de la friche, dans l'axe de la porte de la rue et de l'entrée de la décharge.</summary>
        const float RoadZ = 875f;
        static readonly Quaternion Facing = Quaternion.Euler(0f, 90f, 0f);
        static readonly Pose StreetPose = new(new Vector3(125f, 0f, RoadZ), Facing);
        /// <summary>L'arrivée de la décharge tombe sur l'entrée du plan ; le reste suit.</summary>
        static readonly Pose DumpPose = new(new Vector3(1760f, 0f, RoadZ) - Facing * Sector1Builder.EntrancePosition, Facing);

        /// <summary>Emprises au sol des lieux posés, en mètres monde (X, Z) : le terrain s'y aplanit.</summary>
        internal static readonly Rect[] Pads =
        {
            FootprintOf(HarmontStreetBuilder.Footprint, StreetPose),
            FootprintOf(new Rect(-Sector1Builder.HalfSize, Sector1Builder.HalfSize * 2f), DumpPose),
        };

        // Brouillard et teinte de la décharge : au-dessus de ceux de la rue (10), sous ceux du monde (100).
        const string DumpFogName = "SectorFogVolume";
        const float DumpFogPriority = 20f;
        const float DumpFogBlend = 20f;
        const float DumpFogHeight = 20f;

        const float SnapDistance = 1f;

        [MenuItem(MenuPath)]
        public static void Run()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            SceneSetup[] openScenes = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                Attach();
            }
            finally
            {
                if (openScenes.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(openScenes);
                else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        /// <summary>Remplace les scènes ouvertes : à l'appelant de les enregistrer et de les rouvrir.</summary>
        internal static bool Attach()
        {
            int layer = LayerMask.NameToLayer(EnvironmentLayer);
            var npc = AssetDatabase.LoadAssetAtPath<GameObject>(NpcPrefabPath);
            if (layer < 0 || npc == null || !npc.TryGetComponent(out NavMeshAgent agent))
            {
                Debug.LogError(LogPrefix + $"layer {EnvironmentLayer} (Setup Project) ou {NpcPrefabPath} (Build NPC Stalker) manquant.");
                return false;
            }
            foreach (string path in new[] { HarmontStreetBuilder.ScenePath, Sector1Builder.ScenePath,
                         WorldTerrainBuilder.ScenePathOf(StreetCell), WorldTerrainBuilder.ScenePathOf(DumpCell) })
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) != null) continue;
                Debug.LogError(LogPrefix + $"{path} introuvable (Build World, Build Sector 1 ou Build Harmont Street).");
                return false;
            }

            int agentType = agent.agentTypeID;
            if (!AttachStreet() || !AttachDump(layer)) return false;
            if (!Bake(StreetCell, layer, agentType, HarmontStreetBuilder.ScenePath) || !Bake(DumpCell, layer, agentType)) return false;
            AssetDatabase.SaveAssets();
            Debug.Log(LogPrefix + $"rue Harmont en {StreetPose.position}, décharge en {DumpPose.position}, NavMesh recuites et reliées à la friche.");
            return true;
        }

        // --- Rue ----------------------------------------------------------------------------------

        static bool AttachStreet()
        {
            Scene scene = EditorSceneManager.OpenScene(HarmontStreetBuilder.ScenePath, OpenSceneMode.Single);
            if (scene.GetRootGameObjects().Any(root => root.TryGetComponent(out WorldPlacement _))) return true;
            if (GameObject.Find(HarmontStreetBuilder.GateName) != null) return PlaceStreet(scene) && Save(scene);
            Debug.LogError(LogPrefix + $"{HarmontStreetBuilder.GateName} absente : relancer Tools/Harmont/Build Harmont Street.");
            return false;
        }

        /// <summary>
        /// Pose la rue tout juste bâtie autour de l'origine et y ajoute l'objet World, qui charge les cellules. Les objets
        /// conservés d'une scène à l'autre doivent rester à la racine ; le joueur suit la rue.
        /// </summary>
        internal static bool PlaceStreet(Scene scene)
        {
            var view = AssetDatabase.LoadAssetAtPath<WorldViewConfig>(WorldViewBuilder.ConfigPath);
            if (view == null)
            {
                Debug.LogError(LogPrefix + $"{WorldViewBuilder.ConfigPath} introuvable (Tools/Harmont/Build World View).");
                return false;
            }

            HashSet<GameObject> kept = PersistentObjects(scene);
            foreach (GameObject root in kept)
                if (root.GetComponentInChildren<Player.PlayerHealth>(true) != null)
                    root.transform.SetPositionAndRotation(StreetPose.position + StreetPose.rotation * root.transform.position,
                        StreetPose.rotation * root.transform.rotation);
            Place(scene, HarmontStreetBuilder.SceneName, StreetPose, kept);

            var world = new GameObject(WorldName);
            SceneManager.MoveGameObjectToScene(world, scene);
            world.AddComponent<CellStreamer>();
            world.AddComponent<WorldSaveBridge>();
            var so = new SerializedObject(world.AddComponent<WorldViewDistance>());
            so.FindProperty("config").objectReferenceValue = view;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            return true;
        }

        // --- Décharge -----------------------------------------------------------------------------

        static bool AttachDump(int layer)
        {
            Scene cell = EditorSceneManager.OpenScene(WorldTerrainBuilder.ScenePathOf(DumpCell), OpenSceneMode.Single);
            foreach (GameObject root in cell.GetRootGameObjects())
                if (root.name == Sector1Builder.SceneName) Object.DestroyImmediate(root);
            var kept = new HashSet<GameObject>(cell.GetRootGameObjects());

            Scene source = EditorSceneManager.OpenScene(Sector1Builder.ScenePath, OpenSceneMode.Additive);
            foreach (GameObject root in PersistentObjects(source)) Object.DestroyImmediate(root);
            Transform environment = null;
            Volume fog = null;
            foreach (GameObject root in source.GetRootGameObjects())
            {
                // Lumière et volume globaux : la rue, toujours chargée, porte déjà les siens.
                bool isSun = root.TryGetComponent(out Light light) && light.type == LightType.Directional;
                bool isFog = root.name == DumpFogName;
                if (isSun || !isFog && root.TryGetComponent(out Volume _))
                {
                    Object.DestroyImmediate(root);
                    continue;
                }
                if (isFog) fog = root.GetComponent<Volume>();
                if (root.TryGetComponent(out NavMeshSurface surface)) // celle de la cellule la remplace
                {
                    environment = root.transform;
                    Object.DestroyImmediate(surface);
                }
                SceneManager.MoveGameObjectToScene(root, cell);
            }
            if (environment == null || fog == null || !Sector1Builder.OpenSouthWall(environment, layer))
            {
                Debug.LogError(LogPrefix + $"décor incomplet dans {Sector1Builder.ScenePath} : relancer Tools/Harmont/Build Sector 1.");
                return false;
            }

            fog.isGlobal = false;
            fog.priority = DumpFogPriority;
            fog.blendDistance = DumpFogBlend;
            var area = fog.gameObject.AddComponent<BoxCollider>();
            area.isTrigger = true;
            area.size = new Vector3(Sector1Builder.HalfSize.x * 2f, DumpFogHeight, Sector1Builder.HalfSize.y * 2f);

            Place(cell, Sector1Builder.SceneName, DumpPose, kept);
            foreach (SafePath path in Object.FindObjectsByType<SafePath>())
            {
                // Seules coordonnées du monde écrites dans un composant de la décharge.
                var so = new SerializedObject(path);
                SerializedProperty points = so.FindProperty("points");
                for (int i = 0; i < points.arraySize; i++)
                {
                    SerializedProperty point = points.GetArrayElementAtIndex(i);
                    point.vector3Value = DumpPose.position + DumpPose.rotation * point.vector3Value;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            // Avant de fermer la source : ses maillages, stockés dans la scène, passent dans la cellule.
            if (!Save(cell)) return false;
            EditorSceneManager.CloseScene(source, true);
            return true;
        }

        // --- Commun -------------------------------------------------------------------------------

        /// <summary>Joueur, GameState, morale et réserve de boulons : un seul exemplaire pour tout le monde.</summary>
        static HashSet<GameObject> PersistentObjects(Scene scene)
        {
            var result = new HashSet<GameObject>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.TryGetComponent(out BoltPool _)) result.Add(root);
                if (!root.TryGetComponent(out PersistentRoot persistent)) continue;
                result.Add(root);
                SerializedProperty objects = new SerializedObject(persistent).FindProperty("objects");
                for (int i = 0; i < objects.arraySize; i++)
                    if (objects.GetArrayElementAtIndex(i).objectReferenceValue is GameObject item) result.Add(item);
            }
            return result;
        }

        /// <summary>Range les racines de la scène, sauf celles gardées, sous un objet posé à cet endroit du monde.</summary>
        static void Place(Scene scene, string name, Pose pose, HashSet<GameObject> kept)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            var place = new GameObject(name);
            SceneManager.MoveGameObjectToScene(place, scene);
            place.AddComponent<WorldPlacement>();
            foreach (GameObject root in roots)
                if (!kept.Contains(root)) root.transform.SetParent(place.transform, false);
            place.transform.SetPositionAndRotation(pose.position, pose.rotation);
            EditorSceneManager.MarkSceneDirty(scene);
        }

        /// <summary>Rectangle au sol d'une emprise locale, tournée d'un multiple de 90°.</summary>
        static Rect FootprintOf(Rect local, Pose pose)
        {
            Vector3 a = pose.position + pose.rotation * new Vector3(local.xMin, 0f, local.yMin);
            Vector3 b = pose.position + pose.rotation * new Vector3(local.xMax, 0f, local.yMax);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.z, b.z), Mathf.Max(a.x, b.x), Mathf.Max(a.z, b.z));
        }

        static bool Save(Scene scene)
        {
            if (EditorSceneManager.SaveScene(scene)) return true;
            Debug.LogError(LogPrefix + $"échec de l'enregistrement de {scene.path}.");
            return false;
        }

        // --- NavMesh ------------------------------------------------------------------------------

        /// <summary>Recuit la cellule à sa place, voisines et décor ouverts, puis contrôle que le lieu est relié à la friche.</summary>
        static bool Bake(Vector2Int cell, int layer, int agentType, string decorPath = null)
        {
            Scene own = EditorSceneManager.OpenScene(WorldTerrainBuilder.ScenePathOf(cell), OpenSceneMode.Single);
            var neighbours = new List<Vector2Int>();
            WorldGrid.GetNeighbours(cell, neighbours);
            foreach (Vector2Int neighbour in neighbours)
                if (WorldTerrainBuilder.IsInBlock(neighbour))
                    EditorSceneManager.OpenScene(WorldTerrainBuilder.ScenePathOf(neighbour), OpenSceneMode.Additive);
            if (decorPath != null) EditorSceneManager.OpenScene(decorPath, OpenSceneMode.Additive);
            foreach (NavMeshSurface surface in Object.FindObjectsByType<NavMeshSurface>()) surface.RemoveData();
            Physics.SyncTransforms();

            GameObject terrain = own.GetRootGameObjects().First(root => root.name == WorldTerrainBuilder.TerrainName);
            // Fermées, la porte de la rue et la grille de la décharge découpent la NavMesh : écartées le temps du contrôle.
            NavMeshObstacle[] leaves = Object.FindObjectsByType<NavMeshObstacle>().Where(leaf => leaf.enabled).ToArray();
            foreach (NavMeshObstacle leaf in leaves) leaf.enabled = false;
            bool linked = false;
            WorldTerrainBuilder.BuildNavMesh(terrain, cell, layer, agentType, fine: true, () => linked = CheckLinks(cell, agentType));
            foreach (NavMeshObstacle leaf in leaves) leaf.enabled = true;
            EditorSceneManager.MarkSceneDirty(own);
            return Save(own) && linked;
        }

        /// <summary>Du bord de la cellule côté friche, sur la route, à chaque point du lieu : un chemin complet.</summary>
        static bool CheckLinks(Vector2Int cell, int agentType)
        {
            var targets = new List<Transform>();
            bool isStreet = cell == StreetCell;
            if (isStreet) targets.Add(GameObject.Find("Arrival_North").transform);
            else targets.AddRange(GameObject.Find("SpawnPoints").transform.Cast<Transform>());

            Vector3 origin = WorldGrid.OriginOf(cell);
            var border = new Vector3(isStreet ? origin.x + WorldGrid.CellSize - SnapDistance : origin.x + SnapDistance, 0f, RoadZ);
            var filter = new NavMeshQueryFilter { agentTypeID = agentType, areaMask = NavMesh.AllAreas };
            bool ok = NavMesh.SamplePosition(border, out NavMeshHit start, 5f, filter);
            if (!ok) Debug.LogError(LogPrefix + $"pas de NavMesh sur la route au bord de {cell}.");
            var path = new NavMeshPath();
            foreach (Transform target in targets)
            {
                if (!ok) break;
                if (NavMesh.SamplePosition(target.position, out NavMeshHit end, SnapDistance, filter)
                    && NavMesh.CalculatePath(start.position, end.position, filter, path) && path.status == NavMeshPathStatus.PathComplete) continue;
                Debug.LogError(LogPrefix + $"{target.name} ({target.position}) n'est pas relié à la friche par la NavMesh : départ "
                    + $"{start.position}, chemin {path.status} jusqu'en {(path.corners.Length > 0 ? path.corners[^1] : start.position)}.");
                return false;
            }
            return ok;
        }
    }
}

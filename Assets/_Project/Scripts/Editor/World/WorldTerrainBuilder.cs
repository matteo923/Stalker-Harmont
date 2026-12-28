using System.Collections.Generic;
using System.IO;
using Harmont.World;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Harmont.Editor
{
    /// <summary>
    /// Construit le terrain du bloc de l'Acte I (Docs/world_plan.md) : une scène Scenes/World/Cell_X_Y.unity par
    /// cellule de <see cref="WorldGrid"/>, avec un maillage de 250 m au pas de 5 m, son MeshCollider et M_Terrain
    /// (copie de M_Earth avec couleur de sommet). Hauteur, normale et couleur ne dépendent que de la position dans le
    /// monde : deux cellules voisines ont les mêmes sommets sur leur bord commun, ce que le builder contrôle à la fin.
    /// Les cellules sont inscrites dans la liste des scènes du build.
    /// Réexécutable : seul l'objet Terrain est refait, sur place ; le reste de la scène est conservé.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class WorldTerrainBuilder
    {
        const string MenuPath = "Tools/Harmont/Build World";
        const string SceneFolder = "Assets/_Project/Scenes/World";
        const string SourceMaterialPath = "Assets/_Project/Art/Materials/M_Earth.mat";
        const string MaterialPath = "Assets/_Project/Art/Materials/M_Terrain.mat";
        const string EnvironmentLayer = "Environment";
        const string TerrainName = "Terrain";

        /// <summary>Acte I : cellules 0 à 7 sur chaque axe.</summary>
        const int BlockSide = 8;

        const float Step = 5f;
        const int Quads = (int)(WorldGrid.CellSize / Step);
        const int Stride = Quads + 1;

        /// <summary>Une répétition de texture tous les 2 m : 125 par cellule, nombre entier, donc sans raccord visible.</summary>
        const float MetersPerRepeat = 2f;

        // Le glissement affine croît avec la taille des triangles : 0,1 du décor à 2 m, ramené au pas de 5 m.
        const float AffineAmount = 0.04f;

        // Relief : deux octaves de bruit de Perlin (amplitude crête à crête et longueur d'onde, en mètres).
        const float HillHeight = 4f, HillLength = 120f;
        const float BumpHeight = 0.8f, BumpLength = 35f;
        // Décalages du bruit : évitent les coordonnées négatives (où il est en miroir) et ses nœuds, toujours à 0,5.
        const float HillOffset = 10.37f, BumpOffset = 50.71f;
        const float NormalSample = 1f;

        // Couleurs de sommet, multipliées à la texture de terre (valeurs linéaires).
        static readonly Color Wasteland = new(0.95f, 0.9f, 0.62f);
        static readonly Color Marsh = new(0.34f, 0.5f, 0.3f);
        static readonly Color Railway = new(0.55f, 0.55f, 0.6f);

        // Zones du plan, en cellules ; tout le reste du bloc prend la couleur de la friche.
        static readonly RectInt MarshCells = new(3, 1, 3, 2);
        static readonly RectInt RailwayCells = new(3, 4, 3, 1);

        /// <summary>Largeur du fondu de couleur, à cheval sur le bord des cellules, en mètres.</summary>
        const float BlendWidth = 60f;

        static readonly int AffineId = Shader.PropertyToID("_AffineAmount");
        static readonly int VertexColorId = Shader.PropertyToID("_UseVertexColor");

        [MenuItem(MenuPath)]
        public static void Run()
        {
            int layer = LayerMask.NameToLayer(EnvironmentLayer);
            if (layer < 0)
            {
                Debug.LogError("[Harmont] Build World : layer Environment manquant (Tools/Harmont/Setup Project).");
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Material material = LoadOrCreateMaterial();
            if (material == null) return;
            TestRoomBuilder.EnsureFolder(SceneFolder);

            SceneSetup[] openScenes = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                if (BuildCells(layer, material) && CheckSeams())
                {
                    AddToBuildSettings();
                    Debug.Log($"[Harmont] Build World : {BlockSide * BlockSide} cellules dans {SceneFolder}, raccords exacts, "
                        + "inscrites dans la liste des scènes du build.");
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                // Vide si seule une scène jamais enregistrée était ouverte.
                if (openScenes.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(openScenes);
                else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        static bool BuildCells(int layer, Material material)
        {
            foreach (Vector2Int cell in Cells())
            {
                string path = ScenePathOf(cell);
                ShowProgress("Terrain", cell);
                Scene scene = File.Exists(path)
                    ? EditorSceneManager.OpenScene(path, OpenSceneMode.Single)
                    : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                BuildTerrain(scene, cell, layer, material);
                if (EditorSceneManager.SaveScene(scene, path)) continue;
                Debug.LogError($"[Harmont] Build World : échec de l'enregistrement de {path}.");
                return false;
            }
            return true;
        }

        /// <summary>Crée ou met à jour l'unique Terrain de la scène ; le maillage est stocké dans la scène.</summary>
        static void BuildTerrain(Scene scene, Vector2Int cell, int layer, Material material)
        {
            GameObject terrain = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name != TerrainName) continue;
                if (terrain == null) terrain = root;
                else Object.DestroyImmediate(root);
            }
            if (terrain == null) terrain = new GameObject(TerrainName);

            terrain.layer = layer;
            terrain.isStatic = true;
            terrain.transform.SetPositionAndRotation(WorldGrid.OriginOf(cell), Quaternion.identity);
            terrain.transform.localScale = Vector3.one;

            var filter = GetOrAdd<MeshFilter>(terrain);
            Mesh mesh = filter.sharedMesh;
            if (mesh == null) mesh = new Mesh();
            FillMesh(mesh, cell);
            filter.sharedMesh = mesh;
            GetOrAdd<MeshRenderer>(terrain).sharedMaterial = material;

            var collider = GetOrAdd<MeshCollider>(terrain);
            collider.sharedMesh = null; // force la prise en compte du maillage modifié
            collider.sharedMesh = mesh;
            EditorSceneManager.MarkSceneDirty(scene);
        }

        static void FillMesh(Mesh mesh, Vector2Int cell)
        {
            Vector3 origin = WorldGrid.OriginOf(cell);
            var vertices = new Vector3[Stride * Stride];
            var normals = new Vector3[vertices.Length];
            var uvs = new Vector2[vertices.Length];
            var colors = new Color32[vertices.Length];
            for (int row = 0; row < Stride; row++)
            for (int column = 0; column < Stride; column++)
            {
                int i = row * Stride + column;
                float localX = column * Step, localZ = row * Step;
                float x = origin.x + localX, z = origin.z + localZ;
                vertices[i] = new Vector3(localX, HeightAt(x, z), localZ);
                normals[i] = NormalAt(x, z);
                uvs[i] = new Vector2(localX, localZ) / MetersPerRepeat;
                colors[i] = ColorAt(x, z);
            }

            var triangles = new int[Quads * Quads * 6];
            int t = 0;
            for (int row = 0; row < Quads; row++)
            for (int column = 0; column < Quads; column++)
            {
                int corner = row * Stride + column;
                triangles[t++] = corner;
                triangles[t++] = corner + Stride;
                triangles[t++] = corner + 1;
                triangles[t++] = corner + Stride;
                triangles[t++] = corner + Stride + 1;
                triangles[t++] = corner + 1;
            }

            mesh.Clear();
            mesh.name = $"{WorldGrid.SceneNameOf(cell)}_Terrain";
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
        }

        /// <summary>Hauteur du terrain, en mètres, à une position du monde ; 0 en moyenne.</summary>
        static float HeightAt(float x, float z) =>
            Noise(x, z, HillLength, HillOffset) * HillHeight + Noise(x, z, BumpLength, BumpOffset) * BumpHeight;

        static float Noise(float x, float z, float length, float offset) =>
            Mathf.PerlinNoise(x / length + offset, z / length + offset) - 0.5f;

        /// <summary>Pente du relief lui-même et non du maillage : la même des deux côtés d'un bord de cellule.</summary>
        static Vector3 NormalAt(float x, float z) => new Vector3(
            HeightAt(x - NormalSample, z) - HeightAt(x + NormalSample, z),
            2f * NormalSample,
            HeightAt(x, z - NormalSample) - HeightAt(x, z + NormalSample)).normalized;

        /// <summary>Couleur de la zone, fondue avec celle des cellules voisines près des bords.</summary>
        static Color ColorAt(float x, float z)
        {
            // Repère des centres de cellule : la partie entière désigne le centre au sud-ouest, 0,5 tombe sur un bord.
            float cellX = x / WorldGrid.CellSize - 0.5f, cellZ = z / WorldGrid.CellSize - 0.5f;
            int west = Mathf.FloorToInt(cellX), south = Mathf.FloorToInt(cellZ);
            float east = Blend(cellX - west), north = Blend(cellZ - south);
            return Color.Lerp(
                Color.Lerp(ZoneColor(west, south), ZoneColor(west + 1, south), east),
                Color.Lerp(ZoneColor(west, south + 1), ZoneColor(west + 1, south + 1), east),
                north);
        }

        static float Blend(float fraction) =>
            Mathf.SmoothStep(0f, 1f, (fraction - 0.5f) * WorldGrid.CellSize / BlendWidth + 0.5f);

        static Color ZoneColor(int x, int y)
        {
            var cell = new Vector2Int(x, y);
            if (MarshCells.Contains(cell)) return Marsh;
            return RailwayCells.Contains(cell) ? Railway : Wasteland;
        }

        /// <summary>Relit les scènes enregistrées et compare, en coordonnées du monde, les bords communs des cellules.</summary>
        static bool CheckSeams()
        {
            var meshes = new Dictionary<Vector2Int, (Vector3[] positions, Vector3[] normals, Color32[] colors)>();
            foreach (Vector2Int cell in Cells())
            {
                ShowProgress("Contrôle des raccords", cell);
                Scene scene = EditorSceneManager.OpenScene(ScenePathOf(cell), OpenSceneMode.Single);
                int terrains = 0;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (root.name != TerrainName) continue;
                    terrains++;
                    Mesh mesh = root.GetComponent<MeshCollider>().sharedMesh;
                    Vector3[] positions = mesh.vertices;
                    for (int i = 0; i < positions.Length; i++) positions[i] = root.transform.TransformPoint(positions[i]);
                    meshes[cell] = (positions, mesh.normals, mesh.colors32);
                }
                if (terrains == 1) continue;
                Debug.LogError($"[Harmont] Build World : {terrains} terrain(s) dans {scene.path}, 1 attendu.");
                return false;
            }

            int gaps = 0;
            foreach (Vector2Int cell in Cells())
            {
                for (int i = 0; i < Stride; i++)
                {
                    int eastEdge = i * Stride + Quads, westEdge = i * Stride;
                    int northEdge = Quads * Stride + i, southEdge = i;
                    if (!Matches(cell, eastEdge, cell + Vector2Int.right, westEdge)) gaps++;
                    if (!Matches(cell, northEdge, cell + Vector2Int.up, southEdge)) gaps++;
                }
            }
            if (gaps > 0) Debug.LogError($"[Harmont] Build World : {gaps} sommet(s) de bord sans raccord exact.");
            return gaps == 0;

            // Comparaison exacte, sans la tolérance de Vector3 ==. Vrai si la voisine est hors du bloc.
            bool Matches(Vector2Int a, int indexA, Vector2Int b, int indexB)
            {
                if (!meshes.TryGetValue(b, out var other)) return true;
                var own = meshes[a];
                return own.positions[indexA].Equals(other.positions[indexB])
                    && own.normals[indexA].Equals(other.normals[indexB])
                    && own.colors[indexA].Equals(other.colors[indexB]);
            }
        }

        /// <summary>Le CellStreamer ne charge dans un build que les scènes de la liste ; ajoutées à la fin, les autres gardent leur rang.</summary>
        static void AddToBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            bool changed = false;
            foreach (Vector2Int cell in Cells())
            {
                string path = ScenePathOf(cell);
                if (scenes.Exists(scene => scene.path == path)) continue;
                scenes.Add(new EditorBuildSettingsScene(path, true));
                changed = true;
            }
            if (changed) EditorBuildSettings.scenes = scenes.ToArray();
        }

        /// <summary>M_Terrain reprend M_Earth à chaque lancement, avec la couleur de sommet en plus.</summary>
        static Material LoadOrCreateMaterial()
        {
            var source = AssetDatabase.LoadAssetAtPath<Material>(SourceMaterialPath);
            if (source == null)
            {
                Debug.LogError($"[Harmont] Build World : {SourceMaterialPath} introuvable (Tools/Harmont/Build Materials).");
                return null;
            }

            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            bool isNew = material == null;
            if (isNew) material = new Material(source);
            else
            {
                material.shader = source.shader;
                material.CopyPropertiesFromMaterial(source);
            }
            material.SetFloat(VertexColorId, 1f);
            material.SetFloat(AffineId, AffineAmount);

            if (isNew) AssetDatabase.CreateAsset(material, MaterialPath);
            else EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        static IEnumerable<Vector2Int> Cells()
        {
            for (int y = 0; y < BlockSide; y++)
                for (int x = 0; x < BlockSide; x++)
                    yield return new Vector2Int(x, y);
        }

        static string ScenePathOf(Vector2Int cell) => $"{SceneFolder}/{WorldGrid.SceneNameOf(cell)}.unity";

        static void ShowProgress(string step, Vector2Int cell) =>
            EditorUtility.DisplayProgressBar("Build World", $"{step} : {WorldGrid.SceneNameOf(cell)}",
                (cell.y * BlockSide + cell.x) / (float)(BlockSide * BlockSide));

        static T GetOrAdd<T>(GameObject go) where T : Component =>
            go.TryGetComponent(out T component) ? component : go.AddComponent<T>();
    }
}

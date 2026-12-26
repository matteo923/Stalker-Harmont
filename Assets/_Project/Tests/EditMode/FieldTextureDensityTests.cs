using System.Collections.Generic;
using Harmont.Editor;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Harmont.Tests
{
    /// <summary>
    /// Mesure dans les scènes générées (AnomalyField, Dev_TextureLab) la densité de texture de chaque sol et mur, sur
    /// chaque triangle et dans les deux directions de la texture : à ±5 % de la cible du matériau. Vérifie aussi que
    /// chaque collider a la taille de son maillage, que les cellules ne dépassent pas _MaxCellSize (2 m), que les sols et
    /// murs du champ tiennent dans leur budget de triangles, et que SurfaceMeshFactory décale les UV de pixels entiers, à graine fixe.
    /// </summary>
    public class FieldTextureDensityTests
    {
        const float Tolerance = 0.05f;
        const string FieldPath = "Assets/_Project/Scenes/AnomalyField.unity";
        const string LabPath = "Assets/_Project/Scenes/Dev_TextureLab.unity";
        static readonly string[] SurfacePrefixes = { "Floor", "Wall_", "Barrier_" };

        // Sol + 4 murs d'enceinte + 3 murets de 2 segments ; sol + 2 murs.
        [TestCase(FieldPath, 11)]
        [TestCase(LabPath, 3)]
        public void EveryFloorAndWall_MatchesTargetDensity(string scenePath, int expectedCount)
        {
            Scene scene = SceneManager.GetSceneByPath(scenePath);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            try
            {
                List<MeshRenderer> surfaces = FindSurfaces(scene);
                Assert.AreEqual(expectedCount, surfaces.Count, $"Sols et murs trouvés dans {scenePath}.");
                int triangles = 0;
                foreach (MeshRenderer surface in surfaces)
                {
                    CheckDensity(surface);
                    CheckCollider(surface);
                    CheckCells(surface);
                    triangles += (int)surface.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0) / 3;
                }
                if (scenePath == FieldPath)
                    Assert.LessOrEqual(triangles, AnomalyFieldBuilder.MaxSurfaceTriangles, "Triangles des sols et murs du champ.");
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [TestCase(SurfaceTurns.Quarter)]
        [TestCase(SurfaceTurns.Half)]
        public void Mesh_IsRepeatable_WithWholePixelOffsets(SurfaceTurns turns)
        {
            const int textureSize = 256;
            const float density = SurfaceMeshFactory.DefaultTexelsPerMeter;
            var size = new Vector3(3f, 2f, 0.5f); // multiples du pixel : tous les sommets tombent sur un pixel
            var layouts = new HashSet<Vector2>();
            for (int seed = 0; seed < 16; seed++)
            {
                Mesh a = SurfaceMeshFactory.CreateMesh("A", size, Vector2Int.one * textureSize, density, turns, seed);
                Mesh b = SurfaceMeshFactory.CreateMesh("B", size, Vector2Int.one * textureSize, density, turns, seed);
                try
                {
                    CollectionAssert.AreEqual(a.uv, b.uv, "Même graine, mêmes UV.");
                    Assert.That(Vector3.Distance(a.bounds.size, size), Is.LessThan(1e-4f));
                    foreach (Vector2 uv in a.uv)
                    {
                        Vector2 texels = uv * textureSize;
                        Assert.AreEqual(Mathf.Round(texels.x), texels.x, 1e-3f, "Décalage en pixels entiers.");
                        Assert.AreEqual(Mathf.Round(texels.y), texels.y, 1e-3f, "Décalage en pixels entiers.");
                    }
                    CheckOutwardFaces(a);
                    layouts.Add(a.uv[0]);
                }
                finally
                {
                    Object.DestroyImmediate(a);
                    Object.DestroyImmediate(b);
                }
            }
            Assert.Greater(layouts.Count, 1, "Le décalage doit varier avec la graine.");
        }

        static List<MeshRenderer> FindSurfaces(Scene scene)
        {
            var result = new List<MeshRenderer>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name != "Environment") continue;
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                    if (System.Array.Exists(SurfacePrefixes, prefix => renderer.name.StartsWith(prefix))) result.Add(renderer);
            }
            return result;
        }

        internal static void CheckDensity(MeshRenderer surface)
        {
            Material material = surface.sharedMaterial;
            Texture texture = material.GetTexture("_BaseMap");
            var texelScale = Vector2.Scale(new Vector2(texture.width, texture.height), material.GetTextureScale("_BaseMap"));
            float target = SurfaceMeshFactory.TexelsPerMeter(material);

            Mesh mesh = surface.GetComponent<MeshFilter>().sharedMesh;
            Matrix4x4 toWorld = surface.transform.localToWorldMatrix;
            Vector3[] vertices = mesh.vertices;
            Vector2[] uvs = mesh.uv;
            int[] triangles = mesh.triangles;
            Assert.IsNotEmpty(triangles, surface.name);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                Vector3 e1 = toWorld.MultiplyVector(vertices[b] - vertices[a]);
                Vector3 e2 = toWorld.MultiplyVector(vertices[c] - vertices[a]);
                Vector2 t1 = Vector2.Scale(uvs[b] - uvs[a], texelScale);
                Vector2 t2 = Vector2.Scale(uvs[c] - uvs[a], texelScale);

                // Déplacement sur la surface, en mètres, pour un pixel de texture dans chaque direction.
                float det = t1.x * t2.y - t2.x * t1.y;
                Assert.Greater(Mathf.Abs(det), 0f, $"{surface.name} : UV dégénérées.");
                float densityU = 1f / ((e1 * t2.y - e2 * t1.y) / det).magnitude;
                float densityV = 1f / ((e2 * t1.x - e1 * t2.x) / det).magnitude;
                Assert.AreEqual(target, densityU, target * Tolerance, $"{surface.name}, triangle {i / 3}, pixels/m en U.");
                Assert.AreEqual(target, densityV, target * Tolerance, $"{surface.name}, triangle {i / 3}, pixels/m en V.");
            }
        }

        static void CheckCollider(MeshRenderer surface)
        {
            var box = surface.GetComponent<BoxCollider>();
            Assert.IsNotNull(box, $"{surface.name} sans BoxCollider.");
            Bounds mesh = surface.GetComponent<MeshFilter>().sharedMesh.bounds;
            Assert.That(Vector3.Distance(mesh.size, box.size), Is.LessThan(1e-3f), $"{surface.name} : taille du collider.");
            Assert.That(Vector3.Distance(mesh.center, box.center), Is.LessThan(1e-3f), $"{surface.name} : centre du collider.");
        }

        /// <summary>Côtés des cellules, le long des axes du pavé : au plus 2 m. La diagonale d'une cellule peut les dépasser.</summary>
        internal static void CheckCells(MeshRenderer surface)
        {
            Assert.AreEqual(2f, SurfaceMeshFactory.MaxCellSize(surface.sharedMaterial), $"{surface.name} : _MaxCellSize.");
            Mesh mesh = surface.GetComponent<MeshFilter>().sharedMesh;
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.triangles;
            for (int i = 0; i < triangles.Length; i++)
            {
                Vector3 edge = vertices[triangles[i]] - vertices[triangles[i % 3 == 2 ? i - 2 : i + 1]];
                for (int axis = 0; axis < 3; axis++)
                    Assert.LessOrEqual(Mathf.Abs(edge[axis]), 2f + 1e-3f, $"{surface.name}, triangle {i / 3} : cellule trop grande.");
            }
        }

        static void CheckOutwardFaces(Mesh mesh)
        {
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            int[] triangles = mesh.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]];
                Vector3 facing = Vector3.Cross(vertices[triangles[i + 1]] - a, vertices[triangles[i + 2]] - a);
                Assert.Greater(Vector3.Dot(facing, normals[triangles[i]]), 0f, "Triangle à l'envers.");
                Assert.Greater(Vector3.Dot(a, normals[triangles[i]]), 0f, "Normale vers l'intérieur.");
            }
        }
    }
}

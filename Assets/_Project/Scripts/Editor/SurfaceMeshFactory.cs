using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

namespace Harmont.Editor
{
    /// <summary>Rotations permises de la texture d'une surface.</summary>
    public enum SurfaceTurns
    {
        /// <summary>Quarts de tour : sols et matières sans sens.</summary>
        Quarter,
        /// <summary>Demi-tours : murs, dont les rangs de briques ou les ondulations doivent garder leur sens.</summary>
        Half
    }

    /// <summary>
    /// Crée les sols et les murs : pavés à l'échelle 1 dont le maillage a la vraie taille et des UV en mètres.
    /// La densité (pixels par mètre) vient de _TexelsPerMeter dans le matériau, 128 par défaut. Le décalage
    /// (nombre entier de pixels) et la rotation des UV sont tirés de la graine et du nom de la surface : relancer
    /// un builder redonne la même scène. Les quatre côtés se suivent en bande : la texture continue aux angles.
    /// Chaque face est découpée en cellules de _MaxCellSize mètres au plus (matériau, 2 par défaut) : le mappage affine
    /// et l'accrochage des sommets restent discrets sur les grandes surfaces.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class SurfaceMeshFactory
    {
        public const float DefaultTexelsPerMeter = 128f;
        public const float DefaultMaxCellSize = 2f;

        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        static readonly int TexelsPerMeterId = Shader.PropertyToID("_TexelsPerMeter");
        static readonly int MaxCellSizeId = Shader.PropertyToID("_MaxCellSize");

        /// <summary>Densité voulue pour ce matériau, en pixels de texture par mètre.</summary>
        public static float TexelsPerMeter(Material material)
        {
            float value = material.HasFloat(TexelsPerMeterId) ? material.GetFloat(TexelsPerMeterId) : 0f;
            return value > 0f ? value : DefaultTexelsPerMeter;
        }

        /// <summary>Côté maximal d'une cellule pour ce matériau, en mètres.</summary>
        public static float MaxCellSize(Material material)
        {
            float value = material.HasFloat(MaxCellSizeId) ? material.GetFloat(MaxCellSizeId) : 0f;
            return value > 0f ? value : DefaultMaxCellSize;
        }

        /// <summary>Surface statique centrée sur <paramref name="position"/>, avec un BoxCollider de même taille.</summary>
        public static GameObject Create(string name, Transform parent, int layer, Material material,
            Vector3 position, Vector3 size, SurfaceTurns turns, int seed)
        {
            Texture texture = material.GetTexture(BaseMapId);
            if (texture == null) throw new ArgumentException($"[Harmont] {name} : {material.name} n'a pas de texture _BaseMap.");

            var go = new GameObject(name) { layer = layer, isStatic = true };
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.AddComponent<MeshFilter>().sharedMesh = CreateMesh($"{name}_Surface", size,
                new Vector2Int(texture.width, texture.height), TexelsPerMeter(material), turns, seed ^ StableHash(name),
                MaxCellSize(material));
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            go.AddComponent<BoxCollider>().size = size;
            return go;
        }

        /// <summary>Pavé sans dessous centré sur l'origine, en cellules de <paramref name="maxCellSize"/> mètres au plus.</summary>
        public static Mesh CreateMesh(string name, Vector3 size, Vector2Int textureSize, float texelsPerMeter,
            SurfaceTurns turns, int seed, float maxCellSize = DefaultMaxCellSize)
        {
            var random = new Random(seed);
            var offset = new Vector2Int(random.Next(textureSize.x), random.Next(textureSize.y));
            int quarterTurns = turns == SurfaceTurns.Quarter ? random.Next(4) : random.Next(2) * 2;

            Vector3Int cells = Vector3Int.Max(Vector3Int.one, new Vector3Int(
                CellCount(size.x, maxCellSize), CellCount(size.y, maxCellSize), CellCount(size.z, maxCellSize)));
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            // Côtés, de gauche à droite vus de l'extérieur. Pas de dessous : posé au sol ou enterré, il n'est jamais vu.
            float along = 0f;
            foreach (Vector3 normal in new[] { Vector3.back, Vector3.right, Vector3.forward, Vector3.left })
                along += AddFace(normal, Vector3.up, along);
            AddFace(Vector3.up, Vector3.forward, 0f);

            var mesh = new Mesh { name = name };
            if (vertices.Count > ushort.MaxValue) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;

            // Grille de cellules aux sommets partagés. Le découpage suit les axes du pavé : deux faces voisines ont les
            // mêmes sommets sur leur arête commune, donc aucune fente avec l'accrochage. Renvoie la largeur, en mètres.
            float AddFace(Vector3 normal, Vector3 up, float start)
            {
                Vector3 right = Vector3.Cross(normal, up);
                float width = Mathf.Abs(Vector3.Dot(right, size));
                float height = Mathf.Abs(Vector3.Dot(up, size));
                int columns = Mathf.RoundToInt(Mathf.Abs(Vector3.Dot(right, cells)));
                int rows = Mathf.RoundToInt(Mathf.Abs(Vector3.Dot(up, cells)));
                Vector3 center = Vector3.Scale(normal, size) * 0.5f;
                int first = vertices.Count;
                for (int row = 0; row <= rows; row++)
                for (int column = 0; column <= columns; column++)
                {
                    float u = (float)column / columns, v = (float)row / rows;
                    vertices.Add(center + right * ((u - 0.5f) * width) + up * ((v - 0.5f) * height));
                    normals.Add(normal);
                    Vector2 texels = Turn(new Vector2(start + u * width, v * height) * texelsPerMeter, quarterTurns) + offset;
                    uvs.Add(new Vector2(texels.x / textureSize.x, texels.y / textureSize.y));
                }

                int stride = columns + 1;
                for (int row = 0; row < rows; row++)
                for (int column = 0; column < columns; column++)
                {
                    int corner = first + row * stride + column;
                    triangles.Add(corner);
                    triangles.Add(corner + stride);
                    triangles.Add(corner + 1);
                    triangles.Add(corner + stride);
                    triangles.Add(corner + stride + 1);
                    triangles.Add(corner + 1);
                }
                return width;
            }
        }

        /// <summary>Cellules nécessaires pour couvrir une longueur ; tolère l'arrondi des longueurs multiples de la cellule.</summary>
        static int CellCount(float length, float maxCellSize) => Mathf.CeilToInt(length / maxCellSize - 1e-4f);

        static Vector2 Turn(Vector2 p, int quarterTurns) => quarterTurns switch
        {
            1 => new Vector2(-p.y, p.x),
            2 => -p,
            3 => new Vector2(p.y, -p.x),
            _ => p
        };

        /// <summary>FNV-1a : string.GetHashCode n'est pas garanti stable d'une session à l'autre.</summary>
        static int StableHash(string text)
        {
            unchecked
            {
                uint hash = 2166136261;
                foreach (char c in text) hash = (hash ^ c) * 16777619;
                return (int)hash;
            }
        }
    }
}

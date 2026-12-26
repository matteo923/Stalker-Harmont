using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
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
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class SurfaceMeshFactory
    {
        public const float DefaultTexelsPerMeter = 128f;

        const int FaceCount = 6;
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        static readonly int TexelsPerMeterId = Shader.PropertyToID("_TexelsPerMeter");

        /// <summary>Densité voulue pour ce matériau, en pixels de texture par mètre.</summary>
        public static float TexelsPerMeter(Material material)
        {
            float value = material.HasFloat(TexelsPerMeterId) ? material.GetFloat(TexelsPerMeterId) : 0f;
            return value > 0f ? value : DefaultTexelsPerMeter;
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
                new Vector2Int(texture.width, texture.height), TexelsPerMeter(material), turns, seed ^ StableHash(name));
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            go.AddComponent<BoxCollider>().size = size;
            return go;
        }

        /// <summary>Pavé centré sur l'origine, 4 sommets par face.</summary>
        public static Mesh CreateMesh(string name, Vector3 size, Vector2Int textureSize, float texelsPerMeter,
            SurfaceTurns turns, int seed)
        {
            var random = new Random(seed);
            var offset = new Vector2Int(random.Next(textureSize.x), random.Next(textureSize.y));
            int quarterTurns = turns == SurfaceTurns.Quarter ? random.Next(4) : random.Next(2) * 2;

            var vertices = new Vector3[FaceCount * 4];
            var normals = new Vector3[FaceCount * 4];
            var uvs = new Vector2[FaceCount * 4];
            var triangles = new int[FaceCount * 6];
            int face = 0;

            // Côtés, de gauche à droite vus de l'extérieur.
            float along = 0f;
            foreach (Vector3 normal in new[] { Vector3.back, Vector3.right, Vector3.forward, Vector3.left })
                along += AddFace(normal, Vector3.up, along);
            AddFace(Vector3.up, Vector3.forward, 0f);
            AddFace(Vector3.down, Vector3.forward, 0f);

            var mesh = new Mesh { name = name, vertices = vertices, normals = normals, uv = uvs, triangles = triangles };
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;

            // Renvoie la largeur de la face, en mètres.
            float AddFace(Vector3 normal, Vector3 up, float start)
            {
                Vector3 right = Vector3.Cross(normal, up);
                float width = Mathf.Abs(Vector3.Dot(right, size));
                float height = Mathf.Abs(Vector3.Dot(up, size));
                Vector3 center = Vector3.Scale(normal, size) * 0.5f;
                int first = face * 4;
                for (int i = 0; i < 4; i++)
                {
                    float u = i % 2, v = i / 2;
                    vertices[first + i] = center + right * ((u - 0.5f) * width) + up * ((v - 0.5f) * height);
                    normals[first + i] = normal;
                    Vector2 texels = Turn(new Vector2(start + u * width, v * height) * texelsPerMeter, quarterTurns) + offset;
                    uvs[first + i] = new Vector2(texels.x / textureSize.x, texels.y / textureSize.y);
                }

                int t = face * 6;
                triangles[t] = first;
                triangles[t + 1] = first + 2;
                triangles[t + 2] = first + 1;
                triangles[t + 3] = first + 2;
                triangles[t + 4] = first + 3;
                triangles[t + 5] = first + 1;
                face++;
                return width;
            }
        }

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

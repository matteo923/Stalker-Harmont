using System.Collections.Generic;
using Harmont.Items;
using Harmont.Quests;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Q13 dans le secteur 1, posée par Build Sector 1 : la clé rouillée (WorldItem_RustyKey) au bord d'une bâche qui couvre le
    /// pendu, déjà décroché, sa corde lovée à côté ; et sa cachette (Locker_HangedStash), un casier de vestiaire qui contient
    /// l'enveloppe et ne s'ouvre qu'avec la clé. Le ramassage de la clé démarre la quête (QuestCollect_HangedStash).
    /// Rien n'est montré du mort. Volumes simples, matériaux existants.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class Sector1StashBuilder
    {
        const string LogPrefix = "[Harmont] Build Sector 1 : ";
        const string MaterialFolder = "Assets/_Project/Art/Materials";
        const string InteractableLayer = "Interactable";
        const string LockerName = "Locker_HangedStash";
        const string LockerTitle = "Casier rouillé";

        // Clé et corde, dans le repère de la bâche (longueur sur Z).
        static readonly Vector3 KeyOffset = new(0.75f, 0f, 0.3f);
        const float KeyYaw = 35f;
        static readonly Vector3 KeyReach = new(0.34f, 0.16f, 0.34f); // plus large que la clé, pour la viser
        static readonly Vector3 RopeOffset = new(0.1f, 0f, 1.45f);
        const float RopeScale = 0.8f;

        // Bâche : drap posé sur une forme allongée.
        const float TarpHalfWidth = 0.55f;
        const float TarpHalfLength = 1.08f;
        const float TarpHeight = 0.27f;
        const float TarpFold = 0.012f;
        const int TarpColumns = 14;
        const int TarpRows = 26;

        // Casier : assez bas pour tenir sous le fût. Porte vers +Z.
        static readonly Vector3 LockerSize = new(0.5f, 1f, 0.45f);

        /// <summary>
        /// Pose la bâche en <paramref name="tarp"/> et le casier en <paramref name="locker"/> (au sol, caps en degrés).
        /// Renvoie la clé et le casier ; null, erreur signalée, s'il manque un prérequis.
        /// </summary>
        public static List<Transform> Build(int environmentLayer, Vector3 tarp, float tarpYaw, Vector3 locker, float lockerYaw)
        {
            int layer = LayerMask.NameToLayer(InteractableLayer);
            Material metal = LoadMaterial("M_RustedMetal"), sheet = LoadMaterial("M_CorrugatedSheet");
            Material canvas = LoadMaterial("M_Canvas"), paint = LoadMaterial("M_PlainPaint");
            if (layer < 0 || metal == null || sheet == null || canvas == null || paint == null)
            {
                Debug.LogError(LogPrefix + $"Q13 : layer {InteractableLayer} (Setup Project) ou matériau M_RustedMetal, M_CorrugatedSheet, "
                    + "M_Canvas, M_PlainPaint manquant.");
                return null;
            }
            QuestData quest = HangedStashBuilder.Save();
            ItemData key = HangedStashBuilder.LoadKey(), envelope = HangedStashBuilder.LoadEnvelope();
            if (quest == null || key == null || envelope == null) return null; // erreur déjà signalée

            Quaternion turn = Quaternion.Euler(0f, tarpYaw, 0f);
            Drape("Tarp_Hanged", environmentLayer, TarpMesh(), canvas, tarp, turn);
            Drape("Rope_Hanged", environmentLayer, Sector1YouriBuilder.RopeMesh(), paint, tarp + turn * RopeOffset, turn)
                .localScale = Vector3.one * RopeScale;
            Transform item = BuildKey(layer, metal, key, tarp + turn * KeyOffset, tarpYaw + KeyYaw);
            Transform stash = BuildLocker(layer, metal, sheet, key, envelope, locker, lockerYaw);

            // Pas sur la clé, détruite au ramassage.
            new GameObject("QuestCollect_HangedStash").AddComponent<QuestTrigger>().Setup(quest, QuestStepType.Collect, newStartsQuest: true);
            return new List<Transform> { item, stash };
        }

        static Material LoadMaterial(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/{name}.mat");

        static Transform Drape(string name, int layer, Mesh mesh, Material material, Vector3 position, Quaternion rotation)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetPositionAndRotation(position, rotation);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go.transform;
        }

        static Transform BuildKey(int layer, Material metal, ItemData key, Vector3 position, float yaw)
        {
            var root = new GameObject("WorldItem_RustyKey") { layer = layer };
            root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            var box = root.AddComponent<BoxCollider>();
            box.center = Vector3.up * (KeyReach.y * 0.5f);
            box.size = KeyReach;
            const float y = 0.012f, thick = 0.014f;
            Part("Shaft", root.transform, metal, new Vector3(0f, y, 0.03f), new Vector3(thick, thick, 0.12f));
            Part("Tooth_1", root.transform, metal, new Vector3(0.02f, y, 0.08f), new Vector3(0.03f, thick, 0.014f));
            Part("Tooth_2", root.transform, metal, new Vector3(0.016f, y, 0.055f), new Vector3(0.022f, thick, 0.012f));
            for (int i = 0; i < 6; i++) // anneau
            {
                Quaternion around = Quaternion.Euler(0f, i * 60f, 0f);
                Part($"Bow_{i + 1}", root.transform, metal, new Vector3(0f, y, -0.062f) + around * (Vector3.forward * 0.03f),
                    new Vector3(0.038f, thick, 0.012f)).localRotation = around;
            }
            root.AddComponent<WorldItem>().Setup(key, 1);
            return root.transform;
        }

        static Transform BuildLocker(int layer, Material metal, Material sheet, ItemData key, ItemData envelope, Vector3 position, float yaw)
        {
            var root = new GameObject(LockerName) { layer = layer };
            root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            var box = root.AddComponent<BoxCollider>();
            box.center = Vector3.up * (LockerSize.y * 0.5f);
            box.size = LockerSize;
            float middle = LockerSize.y * 0.5f, front = LockerSize.z * 0.5f;
            Part("Case", root.transform, metal, Vector3.up * middle, LockerSize);
            Part("Door", root.transform, sheet, new Vector3(0f, middle, front), new Vector3(LockerSize.x - 0.06f, LockerSize.y - 0.08f, 0.024f));
            for (int i = 0; i < 3; i++) // ouïes
                Part($"Vent_{i + 1}", root.transform, metal, new Vector3(0f, LockerSize.y - 0.14f - i * 0.05f, front + 0.014f), new Vector3(0.22f, 0.018f, 0.012f));
            Part("Hasp", root.transform, metal, new Vector3(0.17f, middle + 0.03f, front + 0.018f), new Vector3(0.05f, 0.03f, 0.02f));
            Part("Lock", root.transform, metal, new Vector3(0.17f, middle - 0.03f, front + 0.03f), new Vector3(0.06f, 0.07f, 0.03f));

            TestRoomBuilder.AddLootContainer(root, new[] { (envelope.name, 1) }, LockerTitle)
                .LockUntil(HangedStashBuilder.LockerOpenFlag, key);
            return root.transform;
        }

        /// <summary>Drap sur une forme allongée, bords au sol ; plis légers et déterministes.</summary>
        static Mesh TarpMesh()
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            for (int r = 0; r <= TarpRows; r++)
                for (int c = 0; c <= TarpColumns; c++)
                {
                    float u = c * 2f / TarpColumns - 1f, v = r * 2f / TarpRows - 1f;
                    float across = Mathf.SmoothStep(1f, 0f, Mathf.Abs(u) / 0.85f), along = Mathf.SmoothStep(1f, 0f, (Mathf.Abs(v) - 0.6f) / 0.35f);
                    float fold = TarpFold * (1f + Mathf.Sin(u * 9f + v * 5f) * Mathf.Cos(v * 13f - u * 3f));
                    float edge = 1f + 0.04f * Mathf.Sin(v * 11f + u * 7f); // bord irrégulier
                    vertices.Add(new Vector3(u * TarpHalfWidth * edge, 0.006f + fold + TarpHeight * across * along * (0.85f + 0.15f * Mathf.Cos(v * 4f)),
                        v * TarpHalfLength * edge));
                    uvs.Add(new Vector2(u * TarpHalfWidth, v * TarpHalfLength));
                    colors.Add(Color.white);
                }
            const int stride = TarpColumns + 1;
            for (int r = 0; r < TarpRows; r++)
                for (int c = 0; c < TarpColumns; c++)
                {
                    int a = r * stride + c;
                    triangles.AddRange(new[] { a, a + stride, a + stride + 1, a, a + stride + 1, a + 1 });
                }
            var mesh = new Mesh { name = "Tarp" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Transform Part(string name, Transform parent, Material material, Vector3 position, Vector3 scale)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go.transform;
        }
    }
}

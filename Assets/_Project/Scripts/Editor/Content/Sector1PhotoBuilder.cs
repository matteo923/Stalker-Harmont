using System.Collections.Generic;
using Harmont.Items;
using Harmont.Quests;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Q09 dans le secteur 1, posée par Build Sector 1 : les deux moitiés de la photo, Micha sur la banquette d'un break sans
    /// portes droites (WorldItem_TornPhoto_Wreck), Anya sur le banc du campement (WorldItem_TornPhoto_Camp).
    /// Le corps de Micha (Body_Micha) est au sol devant ce flanc. C'est le même
    /// objet en deux exemplaires : n'importe laquelle, ramassée la première, démarre la quête (QuestCollect_TornPhoto).
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class Sector1PhotoBuilder
    {
        const string LogPrefix = "[Harmont] Build Sector 1 : ";
        const string PaintMaterialPath = "Assets/_Project/Art/Materials/M_PlainPaint.mat";
        const string InteractableLayer = "Interactable";

        // Banquette de SM_Sector1_CarWagon, côté sans portes (+X), dans le repère de la carcasse penchée vers l'avant.
        static readonly Vector3 SeatPoint = new(0.85f, 0.541f, -0.6f);
        const float SeatPitch = 3.4f;
        // Le collider de la carcasse est plein : celui de la photo dépasse du flanc (x = 1,09), dans l'ouverture des portes.
        static readonly Vector3 DoorwayCenter = new(0.89f, 0.6f, -0.5f);
        static readonly Vector3 DoorwaySize = new(0.6f, 0.5f, 0.6f);

        // Corps de Micha, repère de la carcasse : devant l'ouverture avant, sans couvrir l'accès à la banquette.
        static readonly Vector3 BodyOffset = new(2.25f, 0f, 1.3f);
        const float BodyYaw = 20f;

        static readonly Vector3 BenchReach = new(0.34f, 0.14f, 0.34f); // plus large que la photo, pour la viser
        const float BenchYaw = 70f;
        const float BenchMinHeight = 0.3f;
        const float BenchMaxHeight = 0.6f;

        // Moitié : tirage de 13 × 18 cm coupé en deux dans la largeur, x vers la déchirure.
        const float HalfWidth = 0.09f;
        const float HalfDepth = 0.09f; // demi-hauteur du tirage
        const float Margin = 0.01f;
        const int Teeth = 9;
        const float ToothDepth = 0.008f;
        static readonly Color Paper = new(0.87f, 0.84f, 0.75f);
        static readonly Color Sky = new(0.59f, 0.56f, 0.46f);
        static readonly Color Building = new(0.41f, 0.38f, 0.31f);
        static readonly Color Skin = new(0.77f, 0.69f, 0.55f);
        static readonly Color Coat = new(0.2f, 0.18f, 0.16f);
        static readonly Color Dress = new(0.5f, 0.24f, 0.2f);

        /// <summary>
        /// Pose une moitié dans le break en <paramref name="wreck"/>, de cap <paramref name="wreckYaw"/>, l'autre sur le banc en
        /// <paramref name="bench"/> (x, z ; hauteur relevée sur le décor). Renvoie les deux ; null, erreur signalée, s'il manque un prérequis.
        /// </summary>
        public static List<Transform> Build(int environmentLayer, Vector3 wreck, float wreckYaw, Vector3 bench)
        {
            int layer = LayerMask.NameToLayer(InteractableLayer);
            var paint = AssetDatabase.LoadAssetAtPath<Material>(PaintMaterialPath);
            if (layer < 0 || paint == null)
            {
                Debug.LogError(LogPrefix + $"Q09 : layer {InteractableLayer} (Setup Project) ou {PaintMaterialPath} manquant.");
                return null;
            }
            QuestData quest = TornPhotoBuilder.Save();
            ItemData photo = TornPhotoBuilder.LoadPhoto();
            if (quest == null || photo == null) return null; // erreur déjà signalée

            Physics.SyncTransforms();
            if (!Physics.Raycast(bench + Vector3.up * 2f, Vector3.down, out RaycastHit seat, 3f, ~0, QueryTriggerInteraction.Ignore)
                || seat.point.y < BenchMinHeight || seat.point.y > BenchMaxHeight)
            {
                Debug.LogError(LogPrefix + $"Q09 : aucun banc sous la photo en ({bench.x}, {bench.z}).");
                return null;
            }

            Quaternion car = Quaternion.Euler(0f, wreckYaw, 0f);
            if (!Sector1SignalBuilder.BuildBody("Body_Micha", environmentLayer, wreck + car * BodyOffset, wreckYaw + BodyYaw)) return null;
            Transform man = BuildHalf("WorldItem_TornPhoto_Wreck", layer, paint, photo, wreck + car * SeatPoint, car,
                Quaternion.Euler(SeatPitch, 0f, 0f) * Quaternion.Euler(0f, 100f, 0f), Coat, 1f, DoorwayCenter - SeatPoint, DoorwaySize);
            Transform woman = BuildHalf("WorldItem_TornPhoto_Camp", layer, paint, photo, seat.point, Quaternion.Euler(0f, BenchYaw, 0f),
                Quaternion.identity, Dress, -1f, Vector3.up * (BenchReach.y * 0.5f), BenchReach);

            // Pas sur une moitié, détruite au ramassage.
            new GameObject("QuestCollect_TornPhoto").AddComponent<QuestTrigger>().Setup(quest, QuestStepType.Collect, newStartsQuest: true);
            return new List<Transform> { man, woman };
        }

        static Transform BuildHalf(string name, int layer, Material material, ItemData photo, Vector3 position, Quaternion rotation,
            Quaternion sheetTurn, Color clothes, float tear, Vector3 reachCenter, Vector3 reach)
        {
            var root = new GameObject(name) { layer = layer };
            root.transform.SetPositionAndRotation(position, rotation);
            var box = root.AddComponent<BoxCollider>();
            box.center = reachCenter;
            box.size = reach;
            var sheet = new GameObject("Sheet") { layer = layer };
            sheet.transform.SetParent(root.transform, false);
            sheet.transform.localRotation = sheetTurn;
            sheet.AddComponent<MeshFilter>().sharedMesh = HalfMesh(name, clothes, tear);
            sheet.AddComponent<MeshRenderer>().sharedMaterial = material;
            root.AddComponent<WorldItem>().Setup(photo, 1);
            return root.transform;
        }

        /// <summary>Tirage à plat, image vers +Y, haut vers +Z ; bord déchiré du côté <paramref name="tear"/> (±1), main tendue vers lui.</summary>
        static Mesh HalfMesh(string name, Color clothes, float tear)
        {
            var vertices = new List<Vector3>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            const float left = -HalfWidth * 0.5f, right = HalfWidth * 0.5f;

            float step = HalfDepth * 2f / Teeth;
            for (int i = 0; i < Teeth; i++)
            {
                float from = -HalfDepth + i * step;
                Quad(0.003f, left, from, Edge(i), from + step, Paper, Edge(i + 1));
            }
            Quad(0.004f, left + Margin, -HalfDepth + Margin, right - ToothDepth, HalfDepth - Margin, Sky);
            Quad(0.005f, left + Margin, -HalfDepth + Margin, right - ToothDepth, 0.045f, Building);
            Quad(0.006f, -0.018f, -HalfDepth + Margin, 0.012f, 0.012f, clothes);        // corps
            Quad(0.006f, 0.012f, -0.022f, right - ToothDepth, -0.012f, clothes);        // bras tendu
            Quad(0.007f, -0.013f, 0.012f, 0.007f, 0.036f, Skin);                        // visage

            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, new Vector2[vertices.Count]);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;

            static float Edge(int i) => right - (i % 2 == 0 ? 0f : ToothDepth);

            // Le bord droit va de x1 (en bas) à x1Top (en haut).
            void Quad(float y, float x0, float z0, float x1, float z1, Color color, float? x1Top = null)
            {
                int first = vertices.Count;
                vertices.AddRange(new[]
                {
                    new Vector3(x0 * tear, y, z0), new Vector3(x0 * tear, y, z1), new Vector3((x1Top ?? x1) * tear, y, z1), new Vector3(x1 * tear, y, z0),
                });
                for (int i = 0; i < 4; i++) colors.Add(color);
                int[] order = tear > 0f ? new[] { 0, 1, 2, 0, 2, 3 } : new[] { 0, 2, 1, 0, 3, 2 }; // toujours vu du dessus
                foreach (int corner in order) triangles.Add(first + corner);
            }
        }
    }
}

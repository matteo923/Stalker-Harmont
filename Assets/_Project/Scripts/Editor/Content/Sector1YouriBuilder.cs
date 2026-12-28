using System.Collections.Generic;
using Harmont.Anomalies;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Quests;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Q04 dans le secteur 1, posée par Build Sector 1 : Youri, les jambes dans sa gelée (dialogues, étape « appel »,
    /// tiré au sec par RescuedNPC), et la corde (WorldItem_Rope) au fond d'une benne ouverte.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class Sector1YouriBuilder
    {
        const string LogPrefix = "[Harmont] Build Sector 1 : ";
        const string ModelPath = "Assets/_Project/Art/Models/Characters/SK_Stalker_NPC.fbx";
        const string RopeMaterialPath = "Assets/_Project/Art/Materials/M_PlainPaint.mat";
        const string JellyConfigPath = "Assets/_Project/ScriptableObjects/Anomalies/AnomalyConfig_WitchJelly.asset";
        const string YouriJellyConfigPath = "Assets/_Project/ScriptableObjects/Anomalies/AnomalyConfig_WitchJelly_Youri.asset";
        const string InteractableLayer = "Interactable";
        const string PlayerLayer = "Player";
        const string YouriName = "Youri";

        const float SunkDepth = 0.35f; // jambes prises jusqu'aux genoux

        // Corde lovée : tours empilés, rayons en m.
        static readonly (float radius, float height)[] Coils = { (0.2f, 0.03f), (0.17f, 0.075f), (0.21f, 0.115f), (0.18f, 0.16f) };
        const float RopeThickness = 0.028f;
        const int CoilSides = 18;
        const int StrandSides = 6;
        static readonly Vector3 RopeReach = new(0.5f, 0.24f, 0.5f);
        static readonly Color Hemp = new(0.7f, 0.56f, 0.35f);
        static readonly Color HempDark = new(0.46f, 0.35f, 0.2f);

        /// <summary>
        /// Pose Youri en <paramref name="stuck"/>, au bord de <paramref name="jelly"/>, tourné vers <paramref name="yaw"/>, son
        /// arrivée au sec en <paramref name="dry"/>, et la corde dans la benne en <paramref name="ropeAt"/> (x, z ; hauteur
        /// relevée sur le décor). Renvoie la corde ; null, erreur signalée, s'il manque un prérequis.
        /// </summary>
        public static Transform Build(WitchJellyAnomaly jelly, Vector3 stuck, float yaw, Vector3 dry, Vector3 ropeAt)
        {
            int interactable = LayerMask.NameToLayer(InteractableLayer), player = LayerMask.NameToLayer(PlayerLayer);
            var paint = AssetDatabase.LoadAssetAtPath<Material>(RopeMaterialPath);
            if (interactable < 0 || player < 0 || paint == null)
            {
                Debug.LogError(LogPrefix + $"Q04 : layers {InteractableLayer} et {PlayerLayer} (Setup Project) ou {RopeMaterialPath} manquant.");
                return null;
            }
            QuestData slime = ManInSlimeBuilder.Save();
            ItemData rope = ManInSlimeBuilder.LoadRope();
            DialogueOption[] dialogues = slime != null ? ManInSlimeBuilder.SaveYouri(slime) : null;
            if (rope == null || dialogues == null || !SetOwnConfig(jelly)) return null; // erreur déjà signalée

            var safePoint = new GameObject("Youri_SafePoint").transform;
            safePoint.position = dry;
            // La pose de départ sert de repère à BuildPatron ; elle ne reste pas dans la scène.
            var pose = new GameObject("Youri_Pose").transform;
            pose.SetPositionAndRotation(stuck + Vector3.down * SunkDepth, Quaternion.Euler(0f, yaw, 0f));
            GameObject youri = HubBuilder.BuildPatron(YouriName, ModelPath, pose, dialogues[0].dialogue);
            Object.DestroyImmediate(pose.gameObject);
            if (youri == null) return null;
            youri.GetComponent<DialogueNPC>().Setup(dialogues);
            youri.AddComponent<QuestTrigger>().Setup(slime, QuestStepType.Talk, ManInSlimeBuilder.YouriTarget);
            youri.AddComponent<RescuedNPC>().Setup(ManInSlimeBuilder.YouriSavedFlag, safePoint, 1 << player);

            return BuildRope(interactable, paint, rope, ropeAt);
        }

        /// <summary>
        /// Config propre, copie de la commune : la Braise de cette gelée est déjà dans le sac de Youri, et l'ArtifactSpawner
        /// n'en pose que pour les configs qu'il connaît (le tirage des autres anomalies reste le même).
        /// </summary>
        static bool SetOwnConfig(WitchJellyAnomaly jelly)
        {
            var common = AssetDatabase.LoadAssetAtPath<AnomalyConfig>(JellyConfigPath);
            if (common == null)
            {
                Debug.LogError(LogPrefix + $"{JellyConfigPath} introuvable.");
                return false;
            }
            var config = AssetDatabase.LoadAssetAtPath<AnomalyConfig>(YouriJellyConfigPath);
            if (config == null)
            {
                config = Object.Instantiate(common);
                AssetDatabase.CreateAsset(config, YouriJellyConfigPath);
            }
            else
            {
                string name = config.name;
                EditorUtility.CopySerialized(common, config);
                config.name = name;
                EditorUtility.SetDirty(config);
            }
            jelly.SetConfig(config);
            return true;
        }

        static Transform BuildRope(int layer, Material material, ItemData rope, Vector3 position)
        {
            Physics.SyncTransforms();
            if (Physics.Raycast(position + Vector3.up * 2f, Vector3.down, out RaycastHit floor, 3f, ~0, QueryTriggerInteraction.Ignore))
                position = floor.point;
            var root = new GameObject("WorldItem_Rope") { layer = layer };
            root.transform.position = position;
            var box = root.AddComponent<BoxCollider>();
            box.center = Vector3.up * (RopeReach.y * 0.5f);
            box.size = RopeReach;
            root.AddComponent<MeshFilter>().sharedMesh = RopeMesh();
            root.AddComponent<MeshRenderer>().sharedMaterial = material;
            root.AddComponent<WorldItem>().Setup(rope, 1);
            return root.transform;
        }

        /// <summary>Tores empilés, couleurs de sommet alternées comme des torons.</summary>
        internal static Mesh RopeMesh()
        {
            var vertices = new List<Vector3>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            foreach (var (radius, height) in Coils)
            {
                int first = vertices.Count;
                for (int i = 0; i < CoilSides; i++)
                {
                    float around = i * Mathf.PI * 2f / CoilSides;
                    var outward = new Vector3(Mathf.Cos(around), 0f, Mathf.Sin(around));
                    for (int j = 0; j < StrandSides; j++)
                    {
                        float strand = j * Mathf.PI * 2f / StrandSides;
                        vertices.Add(outward * (radius + Mathf.Cos(strand) * RopeThickness)
                            + Vector3.up * (height + Mathf.Sin(strand) * RopeThickness));
                        colors.Add((i + j) % 3 == 0 ? HempDark : Hemp);
                        int next = (i + 1) % CoilSides, side = (j + 1) % StrandSides;
                        int a = first + i * StrandSides + j, b = first + i * StrandSides + side;
                        int c = first + next * StrandSides + side, d = first + next * StrandSides + j;
                        triangles.AddRange(new[] { a, b, c, a, c, d });
                    }
                }
            }
            var mesh = new Mesh { name = "Rope" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, new Vector2[vertices.Count]);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}

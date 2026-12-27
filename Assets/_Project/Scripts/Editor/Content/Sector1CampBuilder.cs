using System;
using System.Collections.Generic;
using System.IO;
using Harmont.Items;
using Harmont.Quests;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
#if HARMONT_URP
using UnityEngine.Rendering.Universal;
#endif

namespace Harmont.Editor
{
    /// <summary>
    /// Campement abandonné du secteur 1, posé par Build Sector 1 : tente de toile ouverte vers le feu, réchaud éteint
    /// sur une caisse, symbole gravé (décalque) sur le mur de briques et trois notes qui se suivent de l'un à l'autre
    /// (ScriptableObjects/Items/Notes/Note_S1_Camp_*). Étapes « campement » (zone QuestZone_Camp), « indice » (note de la
    /// tente) et « carnet » de la quête principale : l'indice mène au carnet (Item_KowalskiLog), posé au centre d'une anomalie. Crée ou met à jour les notes, la toile, le papier et la gravure
    /// (Art/Textures, Art/Materials) ; les GUID sont conservés et le script fait foi. Après l'ajout d'une note, relancer
    /// Build Player : la sauvegarde ne retrouve que les notes de son catalogue.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class Sector1CampBuilder
    {
        const string LogPrefix = "[Harmont] Build Sector 1 : ";
        public const string NoteFolder = "Assets/_Project/ScriptableObjects/Items/Notes";
        const string TextureFolder = "Assets/_Project/Art/Textures";
        const string MaterialFolder = "Assets/_Project/Art/Materials";
        const string RetroLitShader = "Harmont/RetroLit";
        const string DecalShaderPath = "Packages/com.unity.render-pipelines.universal/Shaders/Decal.shadergraph";
        const string InteractableLayer = "Interactable";

        // Notes, dans l'ordre où le joueur les trouve : tente, réchaud, symbole.
        static readonly (string asset, string title, string text)[] Notes =
        {
            ("Note_S1_Camp_1_Tente", "Page de carnet",
                "Troisième nuit à la décharge.\n\n"
                + "Je n'allume plus le réchaud. La flamme se voit de trop loin.\n\n"
                + "Hier, tous les bruits se sont éteints d'un coup. Il y avait une silhouette près du pylône. Grise, "
                + "sans visage. Elle ne bougeait pas. Elle me regardait.\n\n"
                + "Ce soir, elle est plus près.\n\n"
                + "J'ai caché le carnet derrière le mur, entre les carcasses, là où le gravier est aplati en rond. "
                + "Lance un boulon, tends le bras, recule."),
            ("Note_S1_Camp_2_Rechaud", "Page arrachée",
                "Quelqu'un a gravé un signe sur le mur de briques, au sud du camp. Un cercle ouvert, deux traits. "
                + "Ce n'est pas moi.\n\n"
                + "J'ai déjà vu le même à la gare, avant que les trains s'arrêtent.\n\n"
                + "La gare a des murs épais et des portes qui ferment. Ici, je n'ai que de la toile.\n\n"
                + "Je pars avant la nuit.\n\n"
                + "Kowalski"),
            ("Note_S1_Camp_3_Symbole", "À celui qui passe",
                "Je laisse la tente. Trop lourde pour courir.\n\n"
                + "Je vais à la gare. Si tu me cherches, trouve les rails et suis ce signe.\n\n"
                + "Si tu ne me cherches pas, ne dors pas ici. Elle a passé le grillage.\n\n"
                + "Kowalski"),
        };

        // Tente : au fond du camp, entre les deux abris, ouverte (+Z) vers le feu.
        static readonly Vector3 TentPosition = new(-19.3f, 0f, 26.7f);
        const float TentYaw = 146f;
        const float TentHalfWidth = 0.95f;
        const float TentHalfLength = 1.2f;
        const float TentHeight = 1.35f;
        const float TentSag = 0.09f;
        const int TentSegments = 6;
        const float CanvasTile = 1f;                                      // mètres par répétition de la toile
        static readonly Vector3 TentNote = new(0.42f, 0f, 1.05f);         // sur le seuil, repère de la tente

        // Caisse du camp (Sector1Builder.Props) qui porte le réchaud et la deuxième note.
        static readonly Vector2 StoveCrate = new(-17f, 23.4f);
        static readonly Vector2 StoveOffset = new(-0.14f, 0.12f);
        static readonly Vector2 StoveNoteOffset = new(0.14f, -0.12f);

        // Symbole : face nord du mur de briques, éclairée par le feu ; la troisième note est à côté.
        const float SymbolX = -15.6f;
        const float SymbolHeight = 1.5f;
        const float SymbolSize = 0.95f;
        const float SymbolDepth = 0.3f;
        const float SymbolDrawDistance = 40f;
        const float WallNoteX = SymbolX - 0.8f;
        const float WallNoteHeight = 1.35f;

        static readonly Vector3 PaperSize = new(0.21f, 0.004f, 0.297f);
        static readonly Vector3 PaperReach = new(0.4f, 0.14f, 0.45f);     // collider plus large que la feuille, pour la viser

        // Carnet : couverture de toile, pages un peu en retrait.
        static readonly Vector3 LogSize = new(0.17f, 0.035f, 0.24f);
        static readonly Vector3 LogReach = new(0.3f, 0.1f, 0.35f);
        const float LogYaw = 25f;

        // Étape « campement » : couvre la tente, le réchaud, le feu et le mur gravé, sans déborder derrière ce mur.
        static readonly Vector3 QuestZoneCenter = new(-17f, 0.9f, 22f);
        const float QuestZoneRadius = 7.4f;
        const int IgnoreRaycastLayer = 2;

        const int TextureSize = 128;
        const int SymbolTextureSize = 256;

        /// <summary>
        /// Pose le campement sous <paramref name="parent"/> ; <paramref name="wallZ"/> est la face du mur gravé,
        /// <paramref name="logPosition"/> le centre au sol de l'anomalie qui garde le carnet.
        /// Renvoie les trois notes posées ; null, erreur signalée, s'il manque un prérequis.
        /// </summary>
        public static List<Transform> Build(Transform parent, int layer, float wallZ, Vector3 logPosition)
        {
            int interactable = LayerMask.NameToLayer(InteractableLayer);
            var retroLit = Shader.Find(RetroLitShader);
            var decalShader = AssetDatabase.LoadAssetAtPath<Shader>(DecalShaderPath);
            var metal = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/M_RustedMetal.mat");
            var wood = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/M_Wood.mat");
            if (interactable < 0 || retroLit == null || decalShader == null || metal == null || wood == null)
            {
                Debug.LogError(LogPrefix + $"campement : layer {InteractableLayer}, shader {RetroLitShader} ou {DecalShaderPath}, "
                    + "M_RustedMetal ou M_Wood manquant.");
                return null;
            }

            Material canvas = SaveMaterial("M_Canvas", retroLit, "_BaseMap", Draw("T_Canvas", TextureSize, CanvasPixel));
            Material paper = SaveMaterial("M_NotePaper", retroLit, "_BaseMap", Draw("T_NotePaper", TextureSize, PaperPixel));
            Material carving = SaveMaterial("M_CarvedSymbol", decalShader, "Base_Map",
                Draw("T_CarvedSymbol", SymbolTextureSize, SymbolPixel));
            carving.SetFloat("Normal_Blend", 0f);

            var camp = new GameObject("AbandonedCamp") { layer = layer }.transform;
            camp.SetParent(parent, false);
            Transform tent = BuildTent(camp, layer, canvas, wood);

            Physics.SyncTransforms();
            var above = new Vector3(StoveCrate.x, 2f, StoveCrate.y);
            if (!Physics.Raycast(above, Vector3.down, out RaycastHit top, 2f, 1 << layer) || top.point.y < 0.1f)
            {
                Debug.LogError(LogPrefix + $"campement : aucune caisse sous le réchaud en {StoveCrate}.");
                return null;
            }
            BuildStove(camp, layer, top.point + OnGround(StoveOffset), metal, canvas);
            BuildSymbol(camp, layer, carving, wallZ);

            var places = new[]
            {
                (position: tent.TransformPoint(TentNote), rotation: Quaternion.Euler(0f, TentYaw + 12f, 0f)),
                (position: top.point + OnGround(StoveNoteOffset), rotation: Quaternion.Euler(0f, 35f, 0f)),
                (position: new Vector3(WallNoteX, WallNoteHeight, wallZ), rotation: Quaternion.Euler(90f, 0f, 4f)),
            };
            var result = new List<Transform>();
            for (int i = 0; i < Notes.Length; i++)
            {
                var (asset, title, text) = Notes[i];
                NoteData data = QuestBuilderUtil.SaveNote($"{NoteFolder}/{asset}.asset", title, text);
                if (data == null) return null;
                result.Add(BuildNote(asset, camp, interactable, paper, data, places[i].position, places[i].rotation));
            }
            QuestData contract = MainQuestBuilder.SaveAct1();
            if (contract == null) return null; // erreur déjà signalée
            ItemData log = MainQuestBuilder.LoadLog();
            if (log == null) return null;
            BuildLog(camp, interactable, canvas, paper, log, logPosition);
            BuildQuestTriggers(contract, result[0].gameObject);
            return result;
        }

        /// <summary>Quête principale : arrivée au campement, lecture de l'indice laissé dans la tente, puis carnet en poche.</summary>
        static void BuildQuestTriggers(QuestData contract, GameObject clue)
        {
            var zone = new GameObject("QuestZone_Camp") { layer = IgnoreRaycastLayer };
            zone.transform.position = QuestZoneCenter;
            var area = zone.AddComponent<SphereCollider>();
            area.isTrigger = true;
            area.radius = QuestZoneRadius;
            zone.AddComponent<QuestTrigger>().Setup(contract, QuestStepType.Reach, MainQuestBuilder.CampTarget);
            clue.AddComponent<QuestTrigger>().Setup(contract, QuestStepType.Interact, MainQuestBuilder.ClueTarget);
            // Pas sur le carnet, détruit au ramassage.
            new GameObject("QuestCollect_KowalskiLog").AddComponent<QuestTrigger>().Setup(contract, QuestStepType.Collect);
        }

        static Vector3 OnGround(Vector2 offset) => new(offset.x, 0f, offset.y);

        // --- Objets -------------------------------------------------------------------------------

        /// <summary>Feuille posée, dessus vers +Y local, avec un collider plus large qu'elle.</summary>
        static Transform BuildNote(string name, Transform parent, int layer, Material paper, NoteData data,
            Vector3 position, Quaternion rotation)
        {
            var root = new GameObject(name) { layer = layer };
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(position, rotation);
            var box = root.AddComponent<BoxCollider>();
            box.center = Vector3.up * (PaperReach.y * 0.5f);
            box.size = PaperReach;
            Part("Sheet", root.transform, layer, PrimitiveType.Cube, paper, Vector3.up * (PaperSize.y * 0.5f), PaperSize);

            var so = new SerializedObject(root.AddComponent<ReadableNote>());
            so.FindProperty("note").objectReferenceValue = data;
            so.ApplyModifiedPropertiesWithoutUndo();
            return root.transform;
        }

        /// <summary>Carnet à ramasser, posé à plat.</summary>
        static void BuildLog(Transform parent, int layer, Material cover, Material paper, ItemData log, Vector3 position)
        {
            var root = new GameObject("WorldItem_KowalskiLog") { layer = layer };
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, LogYaw, 0f));
            var box = root.AddComponent<BoxCollider>();
            box.center = Vector3.up * (LogReach.y * 0.5f);
            box.size = LogReach;
            const float board = 0.005f;
            Part("Cover_Bottom", root.transform, layer, PrimitiveType.Cube, cover, Vector3.up * (board * 0.5f),
                new Vector3(LogSize.x, board, LogSize.z));
            Part("Pages", root.transform, layer, PrimitiveType.Cube, paper, Vector3.up * (LogSize.y * 0.5f),
                new Vector3(LogSize.x - 0.012f, LogSize.y - board * 2f, LogSize.z - 0.012f));
            Part("Cover_Top", root.transform, layer, PrimitiveType.Cube, cover, Vector3.up * (LogSize.y - board * 0.5f),
                new Vector3(LogSize.x, board, LogSize.z));

            var so = new SerializedObject(root.AddComponent<WorldItem>());
            so.FindProperty("item").objectReferenceValue = log;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static Transform BuildTent(Transform parent, int layer, Material canvas, Material wood)
        {
            var tent = new GameObject("Tent") { layer = layer, isStatic = true };
            tent.transform.SetParent(parent, false);
            tent.transform.SetPositionAndRotation(TentPosition, Quaternion.Euler(0f, TentYaw, 0f));
            Mesh mesh = TentMesh();
            tent.AddComponent<MeshFilter>().sharedMesh = mesh;
            tent.AddComponent<MeshRenderer>().sharedMaterial = canvas;
            tent.AddComponent<MeshCollider>().sharedMesh = mesh;

            // Le cylindre de Unity fait 2 m de haut et 1 m de diamètre.
            foreach (int end in new[] { -1, 1 })
            {
                float z = end * (TentHalfLength - 0.03f);
                Part(end < 0 ? "Pole_Back" : "Pole_Front", tent.transform, layer, PrimitiveType.Cylinder, wood,
                    new Vector3(0f, TentHeight * 0.5f, z), new Vector3(0.035f, TentHeight * 0.5f + 0.02f, 0.035f));
                // Hauban du sommet au piquet.
                Vector3 from = new(0f, TentHeight, end * TentHalfLength), to = new(0f, 0.04f, end * (TentHalfLength + 0.85f));
                Part(end < 0 ? "Rope_Back" : "Rope_Front", tent.transform, layer, PrimitiveType.Cylinder, canvas,
                    (from + to) * 0.5f, new Vector3(0.012f, Vector3.Distance(from, to) * 0.5f, 0.012f))
                    .localRotation = Quaternion.FromToRotation(Vector3.up, from - to);
                Part(end < 0 ? "Peg_Back" : "Peg_Front", tent.transform, layer, PrimitiveType.Cube, wood,
                    to, new Vector3(0.03f, 0.14f, 0.03f));
            }
            // Couchage laissé en place : tapis et couverture roulée au fond.
            Part("Mat", tent.transform, layer, PrimitiveType.Cube, canvas, new Vector3(-0.35f, 0.015f, -0.1f), new Vector3(0.6f, 0.03f, 1.8f));
            Part("Blanket", tent.transform, layer, PrimitiveType.Cylinder, canvas, new Vector3(-0.35f, 0.14f, -0.85f),
                new Vector3(0.24f, 0.28f, 0.24f)).localRotation = Quaternion.Euler(0f, 0f, 90f);
            return tent.transform;
        }

        /// <summary>Réchaud à gaz sans flamme ni lumière : cartouche, brûleur, trois bras, gamelle vide renversée à côté.</summary>
        static void BuildStove(Transform parent, int layer, Vector3 position, Material metal, Material canvas)
        {
            var stove = new GameObject("Stove_Unlit") { layer = layer, isStatic = true }.transform;
            stove.SetParent(parent, false);
            stove.position = position;
            Part("Canister", stove, layer, PrimitiveType.Cylinder, metal, Vector3.up * 0.05f, new Vector3(0.13f, 0.05f, 0.13f));
            Part("Valve", stove, layer, PrimitiveType.Cylinder, metal, Vector3.up * 0.125f, new Vector3(0.03f, 0.03f, 0.03f));
            Part("Burner", stove, layer, PrimitiveType.Cylinder, metal, Vector3.up * 0.16f, new Vector3(0.08f, 0.01f, 0.08f));
            Part("Knob", stove, layer, PrimitiveType.Cube, metal, new Vector3(0.04f, 0.125f, 0f), new Vector3(0.05f, 0.012f, 0.02f));
            for (int i = 0; i < 3; i++)
            {
                Quaternion turn = Quaternion.Euler(0f, i * 120f + 20f, 0f);
                Part($"Arm_{i + 1}", stove, layer, PrimitiveType.Cube, metal, turn * new Vector3(0f, 0.18f, 0.05f),
                    new Vector3(0.008f, 0.03f, 0.08f)).localRotation = turn;
            }
            var body = stove.gameObject.AddComponent<BoxCollider>();
            body.center = Vector3.up * 0.1f;
            body.size = new Vector3(0.14f, 0.2f, 0.14f);
        }

        static void BuildSymbol(Transform parent, int layer, Material carving, float wallZ)
        {
#if HARMONT_URP
            var go = new GameObject("CarvedSymbol") { layer = layer };
            go.transform.SetParent(parent, false);
            // Projeté vers le sud, dans la face nord du mur.
            go.transform.SetPositionAndRotation(new Vector3(SymbolX, SymbolHeight, wallZ), Quaternion.Euler(0f, 180f, 0f));
            var decal = go.AddComponent<DecalProjector>();
            decal.material = carving;
            decal.pivot = Vector3.zero;
            decal.size = new Vector3(SymbolSize, SymbolSize, SymbolDepth);
            decal.drawDistance = SymbolDrawDistance;
#endif
        }

        static Transform Part(string name, Transform parent, int layer, PrimitiveType type, Material material,
            Vector3 position, Vector3 scale)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.layer = layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go.transform;
        }

        // --- Toile --------------------------------------------------------------------------------

        /// <summary>Tente canadienne détendue, en toile à deux faces : pans, fond, un rabat fermé et l'autre ouvert.</summary>
        static Mesh TentMesh()
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            foreach (int side in new[] { -1, 1 })
                for (int i = 0; i < TentSegments; i++)
                for (int j = 0; j < TentSegments; j++)
                {
                    Vector3 a = Slope(side, i, j), b = Slope(side, i + 1, j), c = Slope(side, i + 1, j + 1), d = Slope(side, i, j + 1);
                    Triangle(a, b, c);
                    Triangle(a, c, d);
                }

            Vector3 back = new(0f, TentHeight, -TentHalfLength), front = new(0f, TentHeight, TentHalfLength);
            Triangle(back, new Vector3(-TentHalfWidth, 0f, -TentHalfLength), new Vector3(TentHalfWidth, 0f, -TentHalfLength));
            Triangle(front, new Vector3(-TentHalfWidth, 0f, TentHalfLength), new Vector3(-0.08f, 0f, TentHalfLength + 0.05f));
            Triangle(front, new Vector3(TentHalfWidth, 0f, TentHalfLength), new Vector3(TentHalfWidth + 0.12f, 0f, TentHalfLength + 0.5f));

            var mesh = new Mesh { name = "Tent_Canvas" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;

            // Pan : creusé entre les mâts et entre le sol et le faîte ; bords droits aux deux bouts, contre le fond et les rabats.
            Vector3 Slope(int side, int i, int j)
            {
                float along = (float)i / TentSegments, up = (float)j / TentSegments;
                float slack = Mathf.Sin(along * Mathf.PI) * TentSag;
                float x = Mathf.Lerp(TentHalfWidth, 0f, up) - Mathf.Sin(up * Mathf.PI) * slack;
                return new Vector3(side * x, up * (TentHeight - slack), Mathf.Lerp(-TentHalfLength, TentHalfLength, along));
            }

            // Sommets propres à chaque face : facettes franches, comme le reste du décor.
            void Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                foreach (Vector3[] face in new[] { new[] { a, b, c }, new[] { a, c, b } })
                    foreach (Vector3 p in face)
                    {
                        triangles.Add(vertices.Count);
                        vertices.Add(p);
                        // Pans dépliés selon Z et la hauteur, bouts selon X et la hauteur.
                        bool end = Mathf.Approximately(a.x * b.x, 0f) && Mathf.Abs(a.z - b.z) < 1e-4f;
                        uvs.Add(new Vector2(end ? p.x : p.z, p.y * 1.2f) / CanvasTile);
                    }
            }
        }

        // --- Textures -----------------------------------------------------------------------------

        /// <summary>Toile kaki : trame, taches périodiques et bas sali.</summary>
        static Color CanvasPixel(float u, float v, Func<float> noise)
        {
            float weave = Mathf.RoundToInt((u + v) * TextureSize) % 2 == 0 ? 0.03f : -0.03f;
            const float turn = Mathf.PI * 2f; // périodes entières : la texture se répète sans couture
            float stain = Mathf.Sin(u * turn + Mathf.Sin(v * turn) * 1.7f) * Mathf.Sin(v * turn * 2f + Mathf.Sin(u * turn) * 1.3f);
            float light = 0.85f + weave + stain * 0.12f + (noise() - 0.5f) * 0.12f;
            return new Color(0.4f * light, 0.38f * light, 0.25f * light, 1f);
        }

        /// <summary>Papier jauni, lignes d'écriture illisibles à cette taille.</summary>
        static Color PaperPixel(float u, float v, Func<float> noise)
        {
            float grain = 0.95f + (noise() - 0.5f) * 0.08f;
            var color = new Color(0.78f * grain, 0.72f * grain, 0.56f * grain, 1f);
            const int lines = 12;
            float row = v * lines;
            int line = Mathf.FloorToInt(row);
            float end = 0.72f + 0.16f * Mathf.Sin(line * 2.3f);
            bool written = line is > 0 and < lines - 1 && line % 5 != 0 && u > 0.12f && u < end;
            float stroke = Mathf.Abs(row - line - 0.5f - 0.18f * Mathf.Sin(u * 95f + line * 1.9f));
            bool gap = Mathf.Sin(u * 31f + line * 4.1f) > 0.82f; // entre deux mots
            return written && !gap && stroke < 0.16f ? Color.Lerp(color, new Color(0.13f, 0.13f, 0.2f), 0.8f) : color;
        }

        /// <summary>Signe gravé : cercle ouvert en haut, traversé de deux traits verticaux ; creux sombre, bords éclatés clairs.</summary>
        static Color SymbolPixel(float u, float v, Func<float> noise)
        {
            var p = new Vector2(u * 2f - 1f, v * 2f - 1f);
            // Main hésitante : le tracé ondule.
            p += new Vector2(Mathf.Sin(p.y * 9f + 1f), Mathf.Sin(p.x * 8f)) * 0.014f;

            float angle = Mathf.Atan2(p.x, p.y) * Mathf.Rad2Deg; // 0 en haut
            const float opening = 32f, radius = 0.62f;
            float distance = Mathf.Abs(angle) > opening ? Mathf.Abs(p.magnitude - radius) : float.MaxValue;
            foreach (float x in new[] { -0.14f, 0.15f })
                distance = Mathf.Min(distance, Segment(p, new Vector2(x, 0.86f), new Vector2(x * 1.1f, -0.88f)));

            float rough = (noise() - 0.5f) * 0.02f;
            float groove = distance + rough;
            if (groove < 0.032f) return new Color(0.05f, 0.035f, 0.03f, 0.95f);
            if (groove < 0.055f) return new Color(0.74f, 0.55f, 0.42f, 0.85f);
            return new Color(0.74f, 0.55f, 0.42f, 0f);
        }

        static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            return Vector2.Distance(p, a + ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude));
        }

        /// <summary>PNG dessiné pixel par pixel, à graine fixe ; réécrit seulement s'il change.</summary>
        static Texture2D Draw(string name, int size, Func<float, float, Func<float>, Color> pixel)
        {
            string path = $"{TextureFolder}/{name}.png";
            var random = new System.Random(size);
            float Noise() => (float)random.NextDouble();
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                texture.SetPixel(x, y, pixel((x + 0.5f) / size, (y + 0.5f) / size, Noise));
            byte[] png = texture.EncodeToPNG();
            Object.DestroyImmediate(texture);
            if (!File.Exists(path) || !MemoryExtensions.SequenceEqual<byte>(File.ReadAllBytes(path), png))
            {
                File.WriteAllBytes(path, png);
                AssetDatabase.ImportAsset(path);
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material SaveMaterial(string name, Shader shader, string textureProperty, Texture2D texture)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader) material.shader = shader;
            material.SetTexture(textureProperty, texture);
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}

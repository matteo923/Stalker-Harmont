using System.Collections.Generic;
using Harmont.Items;
using Harmont.Quests;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Ambulance renversée du secteur 1, posée par Build Sector 1 pour Q01 : fourgon couché sur le flanc droit, arrière
    /// ouvert sur une anomalie gravitationnelle, et la boîte de médicaments (WorldItem_MedicineBox) au centre de celle-ci,
    /// juste passé le seuil. Étape « medicament » de la quête franchie sur place (QuestCollect_MedicineBox). Maillage
    /// généré, en BarRustedMetal comme les autres épaves (teintes en couleurs de sommet) ; croix, bande et gyrophare en peinture unie, que la rouille ne masque pas ; crée M_PlainPaint.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class Sector1AmbulanceBuilder
    {
        const string LogPrefix = "[Harmont] Build Sector 1 : ";
        const string BodyMaterialPath = "Assets/_Project/Art/Materials/BarRustedMetal.mat";
        const string PaintMaterialPath = "Assets/_Project/Art/Materials/M_PlainPaint.mat";
        const string RetroLitShader = "Harmont/RetroLit";
        const string InteractableLayer = "Interactable";
        const float TexelsPerMeter = 64f; // comme les pièces SM_Sector1_*

        // Fourgon debout sur ses roues, avant vers +Z ; il est couché ensuite.
        const float Half = 0.95f;
        const float Floor = 0.4f;
        const float Roof = 2.25f;
        const float StripeLow = 1.15f, StripeHigh = 1.35f, SideTop = 1.95f, RoofInset = 0.2f;
        const float Rear = -2.3f, Bulkhead = 0.9f, CabTop = 1.5f, Front = 2.3f;
        const float Shell = 0.05f;
        const float DoorWidth = 0.95f;
        const float DoorAngle = 24f; // vantail du haut, bloqué au-dessus de l'horizontale

        const float Threshold = 0.4f; // du seuil au centre de l'anomalie, à l'intérieur
        const float BoxYaw = 28f;

        static readonly Color Paint = new(0.86f, 0.85f, 0.78f);
        static readonly Color Red = new(0.72f, 0.1f, 0.08f);
        static readonly Color Glass = new(0.1f, 0.12f, 0.13f);
        static readonly Color Dark = new(0.2f, 0.19f, 0.18f);
        static readonly Color Rubber = new(0.09f, 0.09f, 0.09f);
        static readonly Color Lining = new(0.52f, 0.56f, 0.5f);
        static readonly Color Beacon = new(0.12f, 0.25f, 0.62f);

        static readonly Vector3 CartonSize = new(0.24f, 0.09f, 0.16f);
        static readonly Vector3 CartonReach = new(0.36f, 0.16f, 0.3f); // collider plus large, pour la viser
        static readonly Color Carton = new(0.87f, 0.86f, 0.81f);
        static readonly Color CartonStripe = new(0.23f, 0.48f, 0.44f);

        /// <summary>
        /// Couche l'ambulance sous <paramref name="parent"/>, cap <paramref name="yaw"/>, le seuil arrière devant
        /// <paramref name="guard"/> (centre au sol de l'anomalie). Renvoie la boîte ; null, erreur signalée, s'il manque un prérequis.
        /// </summary>
        public static Transform Build(Transform parent, int layer, Vector3 guard, float yaw)
        {
            int interactable = LayerMask.NameToLayer(InteractableLayer);
            var metal = AssetDatabase.LoadAssetAtPath<Material>(BodyMaterialPath);
            var retroLit = Shader.Find(RetroLitShader);
            if (interactable < 0 || metal == null || metal.mainTexture == null || retroLit == null)
            {
                Debug.LogError(LogPrefix + $"ambulance : layer {InteractableLayer}, {BodyMaterialPath} ou shader {RetroLitShader} manquant.");
                return null;
            }
            QuestData milk = PriceOfMilkBuilder.Save();
            ItemData medicine = PriceOfMilkBuilder.LoadMedicine();
            if (milk == null || medicine == null) return null; // erreur déjà signalée

            Material paint = LoadPaint(retroLit);
            BuildVan(parent, layer, metal, paint, guard, yaw);
            Transform box = BuildMedicine(interactable, paint, medicine, guard + Vector3.up * Shell, yaw + BoxYaw);
            // Pas sur la boîte, détruite au ramassage.
            new GameObject("QuestCollect_MedicineBox").AddComponent<QuestTrigger>().Setup(milk, QuestStepType.Collect);
            return box;
        }

        static void BuildVan(Transform parent, int layer, Material metal, Material paint, Vector3 guard, float yaw)
        {
            var van = new GameObject("Ambulance") { layer = layer, isStatic = true };
            van.transform.SetParent(parent, false);
            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 0f, -90f); // flanc droit au sol
            var threshold = new Vector3(Half, (Floor + Roof) * 0.5f, Rear + Threshold);
            van.transform.SetPositionAndRotation(guard - rotation * threshold, rotation);
            van.AddComponent<MeshFilter>().sharedMesh = VanMesh(TexelsPerMeter / metal.mainTexture.width);
            van.AddComponent<MeshRenderer>().sharedMaterial = metal;
            var markings = new GameObject("Markings") { layer = layer, isStatic = true };
            markings.transform.SetParent(van.transform, false);
            markings.AddComponent<MeshFilter>().sharedMesh = MarkingsMesh();
            markings.AddComponent<MeshRenderer>().sharedMaterial = paint;

            // Coque creuse jusqu'à la cloison, cabine et châssis pleins.
            Collide(new Vector3(Half - Shell, Floor, Rear), new Vector3(Half, Roof, Bulkhead));
            Collide(new Vector3(-Half, Floor, Rear), new Vector3(-Half + Shell, Roof, Bulkhead));
            Collide(new Vector3(-Half, Roof - Shell, Rear), new Vector3(Half, Roof, Bulkhead));
            Collide(new Vector3(-Half, Floor, Rear), new Vector3(Half, Floor + Shell, Bulkhead));
            Collide(new Vector3(-Half, Floor, Bulkhead), new Vector3(Half, Roof, Front));
            Collide(new Vector3(-Half, -0.24f, -1.75f), new Vector3(Half, Floor, 1.65f));

            void Collide(Vector3 min, Vector3 max)
            {
                var box = van.AddComponent<BoxCollider>();
                box.center = (min + max) * 0.5f;
                box.size = max - min;
            }
        }

        static Transform BuildMedicine(int layer, Material material, ItemData medicine, Vector3 position, float yaw)
        {
            var root = new GameObject("WorldItem_MedicineBox") { layer = layer };
            root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            var box = root.AddComponent<BoxCollider>();
            box.center = Vector3.up * (CartonReach.y * 0.5f);
            box.size = CartonReach;

            // Même dessin que son icône : carton clair, bande verte, croix rouge.
            var draft = new Draft(1f);
            float top = CartonSize.y;
            draft.Box(Vector3.up * (top * 0.5f), CartonSize, Quaternion.identity, Carton);
            draft.Box(new Vector3(0f, top * 0.5f, -0.065f), new Vector3(CartonSize.x + 0.002f, top + 0.002f, 0.024f), Quaternion.identity, CartonStripe);
            draft.Box(new Vector3(-0.05f, top, 0.015f), new Vector3(0.08f, 0.004f, 0.026f), Quaternion.identity, Red);
            draft.Box(new Vector3(-0.05f, top, 0.015f), new Vector3(0.026f, 0.004f, 0.08f), Quaternion.identity, Red);
            root.AddComponent<MeshFilter>().sharedMesh = draft.ToMesh("MedicineBox");
            root.AddComponent<MeshRenderer>().sharedMaterial = material;

            var so = new SerializedObject(root.AddComponent<WorldItem>());
            so.FindProperty("item").objectReferenceValue = medicine;
            so.ApplyModifiedPropertiesWithoutUndo();
            return root.transform;
        }

        static Material LoadPaint(Shader shader)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(PaintMaterialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, PaintMaterialPath);
            }
            material.shader = shader;
            material.SetFloat("_UseVertexColor", 1f);
            EditorUtility.SetDirty(material);
            return material;
        }

        // --- Maillage -----------------------------------------------------------------------------

        static Mesh VanMesh(float uvPerMeter)
        {
            var draft = new Draft(uvPerMeter);
            Quaternion straight = Quaternion.identity;

            // Coque : la même coupe d'arrière en avant, puis le pare-brise qui descend vers la calandre.
            float[] rings = { Rear, -1.6f, -0.9f, -0.2f, 0.5f, 1f, CabTop };
            Vector2[] section = Section(0f);
            for (int r = 0; r + 1 < rings.Length; r++)
                Band(section, rings[r], section, rings[r + 1], false, i => i == 9 ? Dark : i is 1 or 7 ? Red : Paint);
            var nose = new Vector2[section.Length];
            for (int i = 0; i < nose.Length; i++) nose[i] = new Vector2(section[i].x, Mathf.Min(section[i].y, StripeHigh));
            Band(section, CabTop, nose, Front, false, i => i == 9 ? Dark : i is 1 or 7 ? Red : i is >= 2 and <= 6 ? Glass : Paint);
            for (int i = 0; i < 2; i++)
                draft.Quad(At(nose[i], Front), At(nose[i + 1], Front), At(nose[8 - i], Front), At(nose[9 - i], Front),
                    Vector3.forward, i == 1 ? Red : Paint);

            // Intérieur, cloison de la cabine et tranche de l'ouverture.
            Vector2[] inner = Section(Shell);
            float[] cells = { Rear, -1.5f, -0.7f, 0.1f, Bulkhead };
            for (int r = 0; r + 1 < cells.Length; r++) Band(inner, cells[r], inner, cells[r + 1], true, _ => Lining);
            for (int i = 0; i < 4; i++)
                draft.Quad(At(inner[i], Bulkhead), At(inner[i + 1], Bulkhead), At(inner[8 - i], Bulkhead), At(inner[9 - i], Bulkhead),
                    Vector3.back, Lining);
            for (int i = 0; i < section.Length; i++)
            {
                int j = (i + 1) % section.Length;
                draft.Quad(At(section[i], Rear), At(section[j], Rear), At(inner[j], Rear), At(inner[i], Rear), Vector3.back, Dark);
            }

            // Vitres latérales, phares, longerons, calandre.
            foreach (int side in new[] { -1, 1 })
            {
                draft.Box(new Vector3(side * Half, 1.65f, -0.9f), new Vector3(0.02f, 0.4f, 1.1f), straight, Glass);
                draft.Box(new Vector3(side * 0.68f, 0.85f, Front), new Vector3(0.24f, 0.2f, 0.06f), straight, Lining);
                draft.Box(new Vector3(side * 0.4f, 0.34f, 0f), new Vector3(0.1f, 0.12f, 4.2f), straight, Dark);
            }
            draft.Box(new Vector3(0f, 0.82f, Front), new Vector3(0.9f, 0.3f, 0.04f), straight, Dark);
            draft.Box(new Vector3(0f, 0.46f, Front + 0.05f), new Vector3(1.9f, 0.16f, 0.1f), straight, Dark);

            // Essieux pendants et roues.
            foreach (float z in new[] { -1.35f, 1.25f })
            {
                draft.Box(new Vector3(0f, 0.1f, z), new Vector3(1.5f, 0.1f, 0.1f), straight, Dark);
                foreach (int side in new[] { -1, 1 }) draft.Wheel(new Vector3(side * 0.8f, 0.1f, z), 0.34f, 0.2f, Rubber, Dark);
            }

            // Vantail resté accroché en haut (flanc gauche) ; l'autre est arraché.
            Quaternion swing = DoorPose(out Vector3 hinge, out Vector3 along);
            DoorPart(Floor, StripeLow, 0f, DoorWidth, Shell, Paint);
            DoorPart(StripeLow, StripeHigh, 0f, DoorWidth, Shell, Red);
            DoorPart(StripeHigh, SideTop + 0.1f, 0f, DoorWidth, Shell, Paint);
            DoorPart(1.45f, 1.85f, 0.2f, 0.75f, Shell + 0.02f, Glass);

            // Dedans : brancard tombé sur le flanc, armoire arrachée contre la cloison.
            draft.Box(new Vector3(0.8f, 1.72f, 0f), new Vector3(0.07f, 0.56f, 1.6f), Quaternion.Euler(0f, 0f, 5f), Lining * 1.2f);
            foreach (int side in new[] { -1, 1 })
                draft.Box(new Vector3(0.74f, 1.72f + side * 0.29f, 0f), new Vector3(0.05f, 0.04f, 1.75f), straight, Dark);
            draft.Box(new Vector3(0.62f, 0.85f, 0.55f), new Vector3(0.5f, 0.6f, 0.4f), Quaternion.Euler(0f, 0f, 12f), Paint * 0.8f);
            return draft.ToMesh("Ambulance");

            void DoorPart(float low, float high, float from, float to, float thickness, Color color) =>
                draft.Box(hinge + along * ((from + to) * 0.5f) + Vector3.up * ((low + high) * 0.5f),
                    new Vector3(to - from, high - low, thickness), swing, color);

            void Band(Vector2[] from, float fromZ, Vector2[] to, float toZ, bool inward, System.Func<int, Color> color)
            {
                for (int i = 0; i < from.Length; i++)
                {
                    int j = (i + 1) % from.Length;
                    Vector2 middle = (from[i] + from[j]) * 0.5f - new Vector2(0f, (Floor + Roof) * 0.5f);
                    // Au milieu des grands côtés, la normale suit X ; ailleurs, Y.
                    bool flank = Mathf.Approximately(from[i].x, from[j].x);
                    Vector3 outward = flank ? new Vector3(middle.x, 0f, 0f) : new Vector3(0f, middle.y, 0f);
                    draft.Quad(At(from[i], fromZ), At(from[j], fromZ), At(to[j], toZ), At(to[i], toZ),
                        inward ? -outward : outward, color(i));
                }
            }

            static Vector3 At(Vector2 p, float z) => new(p.x, p.y, z);
        }

        /// <summary>Vantail ouvert : charnière au coin arrière du flanc gauche, <paramref name="along"/> vers son bord libre.</summary>
        static Quaternion DoorPose(out Vector3 hinge, out Vector3 along)
        {
            hinge = new Vector3(-Half, 0f, Rear);
            float angle = DoorAngle * Mathf.Deg2Rad;
            along = new Vector3(-Mathf.Sin(angle), 0f, -Mathf.Cos(angle));
            return Quaternion.LookRotation(Vector3.Cross(along, Vector3.up), Vector3.up); // X local : along
        }

        /// <summary>Peinture encore lisible : croix rouge sur fond blanc (toit, flanc du haut, vantail), bande et gyrophare.</summary>
        static Mesh MarkingsMesh()
        {
            var draft = new Draft(1f);
            Quaternion straight = Quaternion.identity;
            Emblem(new Vector3(0f, Roof, -0.9f), Quaternion.identity, 1.05f);
            Emblem(new Vector3(-Half, 0.8f, -0.9f), Quaternion.Euler(0f, 0f, 90f), 0.55f);
            foreach (int side in new[] { -1, 1 })
                draft.Box(new Vector3(side * 0.68f, Roof, -0.4f), new Vector3(0.1f, 0.02f, 3.6f), straight, Red);
            draft.Box(new Vector3(0f, Roof + 0.07f, 1f), new Vector3(0.7f, 0.14f, 0.22f), straight, Beacon);

            Quaternion swing = DoorPose(out Vector3 hinge, out Vector3 along);
            Vector3 door = hinge + along * (DoorWidth * 0.5f) + Vector3.up * 0.85f;
            Emblem(door + swing * Vector3.back * (Shell * 0.5f), swing * Quaternion.Euler(-90f, 0f, 0f), 0.6f); // face extérieure
            return draft.ToMesh("Ambulance_Markings");

            // Plaque et croix en saillie de 1 cm, face vers +Y local.
            void Emblem(Vector3 center, Quaternion rotation, float size)
            {
                draft.Box(center, new Vector3(size, 0.02f, size), rotation, Paint * 0.85f);
                draft.Box(center, new Vector3(size * 0.8f, 0.032f, size * 0.25f), rotation, Red);
                draft.Box(center, new Vector3(size * 0.25f, 0.03f, size * 0.8f), rotation, Red);
            }
        }

        /// <summary>Coupe du fourgon, du bas du flanc gauche au bas du flanc droit par le toit, rentrée de <paramref name="inset"/>.</summary>
        static Vector2[] Section(float inset)
        {
            float x = Half - inset, floor = Floor + inset, roof = Roof - inset;
            return new Vector2[]
            {
                new(-x, floor), new(-x, StripeLow), new(-x, StripeHigh), new(-x, SideTop), new(-x + RoofInset, roof),
                new(x - RoofInset, roof), new(x, SideTop), new(x, StripeHigh), new(x, StripeLow), new(x, floor),
            };
        }

        /// <summary>Maillage à facettes franches, en couleurs de sommet, UV en mètres selon l'axe dominant de chaque face.</summary>
        sealed class Draft
        {
            readonly float _uvPerMeter;
            readonly List<Vector3> _vertices = new(), _normals = new();
            readonly List<Vector2> _uvs = new();
            readonly List<Color> _colors = new();
            readonly List<int> _triangles = new();

            public Draft(float uvPerMeter) => _uvPerMeter = uvPerMeter;

            /// <summary>Face à une orientation, tournée du côté de <paramref name="outward"/> ; un bord peut être réduit à un point.</summary>
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Color color)
            {
                Vector3 normal = Vector3.Cross(c - a, d - b).normalized;
                if (Vector3.Dot(normal, outward) < 0f)
                {
                    (b, d) = (d, b);
                    normal = -normal;
                }
                int first = _vertices.Count;
                color.a = 1f;
                foreach (Vector3 p in new[] { a, b, c, d })
                {
                    _vertices.Add(p);
                    _normals.Add(normal);
                    _colors.Add(color);
                    float x = Mathf.Abs(normal.x), y = Mathf.Abs(normal.y), z = Mathf.Abs(normal.z);
                    _uvs.Add((x >= y && x >= z ? new Vector2(p.z, p.y) : y >= z ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y)) * _uvPerMeter);
                }
                foreach (int i in new[] { 0, 1, 2, 0, 2, 3 }) _triangles.Add(first + i);
            }

            public void Box(Vector3 center, Vector3 size, Quaternion rotation, Color color)
            {
                for (int axis = 0; axis < 3; axis++)
                    foreach (int side in new[] { -1, 1 })
                    {
                        Vector3 n = Vector3.zero, u = Vector3.zero, v = Vector3.zero;
                        n[axis] = side * size[axis] * 0.5f;
                        u[(axis + 1) % 3] = size[(axis + 1) % 3] * 0.5f;
                        v[(axis + 2) % 3] = size[(axis + 2) % 3] * 0.5f;
                        Quad(P(n - u - v), P(n + u - v), P(n + u + v), P(n - u + v), rotation * n, color);
                    }
                Vector3 P(Vector3 local) => center + rotation * local;
            }

            /// <summary>Roue d'axe X à dix pans, jante sur les deux faces.</summary>
            public void Wheel(Vector3 center, float radius, float width, Color tyre, Color rim)
            {
                const int sides = 10;
                Vector3 half = Vector3.right * (width * 0.5f);
                for (int i = 0; i < sides; i++)
                {
                    Vector3 from = Spoke(i), to = Spoke(i + 1), middle = from + to;
                    Quad(center + from * radius - half, center + to * radius - half, center + to * radius + half,
                        center + from * radius + half, middle, tyre);
                    foreach (int side in new[] { -1, 1 })
                    {
                        Vector3 face = center + half * side;
                        Quad(face + from * radius, face + to * radius, face + to * (radius * 0.55f), face + from * (radius * 0.55f), half * side, tyre);
                        Quad(face + from * (radius * 0.55f), face + to * (radius * 0.55f), face, face, half * side, rim);
                    }
                }
                static Vector3 Spoke(int i)
                {
                    float angle = i * Mathf.PI * 2f / sides;
                    return new Vector3(0f, Mathf.Cos(angle), Mathf.Sin(angle));
                }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_vertices);
                mesh.SetNormals(_normals);
                mesh.SetUVs(0, _uvs);
                mesh.SetColors(_colors);
                mesh.SetTriangles(_triangles, 0);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}

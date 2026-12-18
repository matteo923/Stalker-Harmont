using System.Collections.Generic;
using System.Text;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Harmont.Places
{
    /// <summary>
    /// Enseigne néon : génère des tubes lumineux (police NeonStrokeFont) qui écrivent le texte d'un
    /// PlaceNameData, une gaine de lueur tramée autour des tubes, et règle les lumières projetées
    /// sur la façade et la rue (couleur du néon, réparties sur la largeur du texte). Le texte se lit
    /// depuis l'avant (+Z local), centré sur l'origine. Se reconstruit dès que le texte ou les réglages
    /// changent, en Editor comme en jeu. En jeu : grésillement et coupures brèves (NeonSignConfig).
    /// </summary>
    [ExecuteAlways]
    [NoAutoStaticsCleanup] // identifiants de propriétés uniquement : constants
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class NeonSign : MonoBehaviour
    {
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int GlowColorId = Shader.PropertyToID("_Color");
        static readonly int GlowFalloffId = Shader.PropertyToID("_Falloff");

        /// <summary>Au-delà de cet angle de virage, le tube est coupé (deux bouts qui se chevauchent).</summary>
        const float SharpTurnDegrees = 100f;
        const float MaxMiterScale = 2f;
        const int GlowSides = 6;

        [SerializeField] PlaceNameData placeName;
        [SerializeField] NeonSignConfig config;
        [Tooltip("Gaine de lueur tramée (matériau Harmont/NeonGlow).")]
        [SerializeField] MeshRenderer glowRenderer;
        [Tooltip("Lumières ponctuelles teintées par le néon, réparties sur la largeur du texte.")]
        [SerializeField] Light[] spillLights = new Light[0];

        Mesh tubeMesh;
        Mesh glowMesh;
        MaterialPropertyBlock block;
        string builtText;
        int builtRevision = -1;
        float textWidth;
        float appliedLevel = -1f;
        float flickerStart = -1f;
        PlaceNameData subscribedName;
        NeonSignConfig subscribedConfig;

        public PlaceNameData PlaceName => placeName;
        public NeonSignConfig Config => config;
        /// <summary>Texte affiché (tel que lu dans PlaceNameData à la dernière reconstruction).</summary>
        public string BuiltText => builtText;
        /// <summary>Largeur du texte en mètres.</summary>
        public float TextWidth => textWidth;
        /// <summary>Niveau d'allumage courant (1 = plein, plus bas pendant une coupure).</summary>
        public float Level => appliedLevel;

        void OnEnable()
        {
            Subscribe();
            Rebuild();
        }

        void OnDisable()
        {
            Unsubscribe();
            DestroyMesh(ref tubeMesh);
            DestroyMesh(ref glowMesh);
            builtText = null;
            builtRevision = -1;
        }

        // Un asset modifié en mode Edit ne déclenche pas Update : on écoute ses changements.
        void Subscribe()
        {
            Unsubscribe();
            subscribedName = placeName;
            subscribedConfig = config;
            if (subscribedName != null) subscribedName.Changed += OnSourceChanged;
            if (subscribedConfig != null) subscribedConfig.Changed += OnSourceChanged;
        }

        void Unsubscribe()
        {
            if (subscribedName != null) subscribedName.Changed -= OnSourceChanged;
            if (subscribedConfig != null) subscribedConfig.Changed -= OnSourceChanged;
            subscribedName = null;
            subscribedConfig = null;
        }

        void OnValidate()
        {
            if (isActiveAndEnabled && (placeName != subscribedName || config != subscribedConfig))
            {
                Subscribe();
                OnSourceChanged();
            }
        }

        /// <summary>Reconstruction différée : pas de changement de rendu pendant un OnValidate.</summary>
        void OnSourceChanged()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                UnityEditor.EditorApplication.delayCall += RebuildIfAlive;
                return;
            }
#endif
            Rebuild();
        }

        void RebuildIfAlive()
        {
            if (this != null && isActiveAndEnabled)
                Rebuild();
        }

        void Update()
        {
            if (placeName == null || config == null)
                return;
            if (tubeMesh == null || placeName.DisplayName != builtText || config.Revision != builtRevision)
                Rebuild();
            else if (!LightsPlaced())
                PlaceLights(); // l'instanciation d'un prefab dans l'Editor peut rétablir les positions enregistrées

            float level = Application.isPlaying ? ComputeLevel(Time.time) : 1f;
            if (!Mathf.Approximately(level, appliedLevel))
                Apply(level);
        }

        /// <summary>Régénère tubes, lueur et lumières depuis PlaceNameData et NeonSignConfig.</summary>
        public void Rebuild()
        {
            if (placeName == null || config == null)
                return;

            builtText = placeName.DisplayName;
            builtRevision = config.Revision;
            List<Vector3[]> strokes = LayoutStrokes(builtText, config, out textWidth, out var missing);
            if (missing.Length > 0)
                Debug.LogWarning($"[Harmont] NeonSign '{name}' : caractères sans glyphe ignorés « {missing} ».", this);

            tubeMesh = BuildTubes(tubeMesh, "NeonTubes", strokes, config.tubeRadius, config.tubeSides);
            GetComponent<MeshFilter>().sharedMesh = tubeMesh;
            var tubeRenderer = GetComponent<MeshRenderer>();
            tubeRenderer.shadowCastingMode = ShadowCastingMode.Off;

            if (glowRenderer != null)
            {
                glowMesh = BuildTubes(glowMesh, "NeonGlow", strokes, config.glowRadius, GlowSides);
                glowRenderer.GetComponent<MeshFilter>().sharedMesh = glowMesh;
                glowRenderer.shadowCastingMode = ShadowCastingMode.Off;
                glowRenderer.receiveShadows = false;
            }

            PlaceLights();
            for (int i = 0; i < spillLights.Length; i++)
            {
                if (spillLights[i] == null) continue;
                spillLights[i].type = LightType.Point;
                spillLights[i].range = config.lightRange;
                spillLights[i].shadows = LightShadows.None;
            }

            Apply(1f);
        }

        Vector3 LightPosition(int i) => LightLocalPosition(i, spillLights.Length, textWidth, config);

        /// <summary>Position locale de la lumière i sur count : répartie sur la largeur du texte, un peu devant les tubes.</summary>
        public static Vector3 LightLocalPosition(int i, int count, float width, NeonSignConfig settings)
        {
            float t = (i + 0.5f) / count;
            // Le texte se lit de +X local (gauche) à -X local (droite) vu de l'avant.
            return new Vector3(Mathf.Lerp(width * 0.5f, -width * 0.5f, t) * 0.8f, 0f, settings.lightForward);
        }

        void PlaceLights()
        {
            for (int i = 0; i < spillLights.Length; i++)
                if (spillLights[i] != null)
                    spillLights[i].transform.localPosition = LightPosition(i);
        }

        bool LightsPlaced()
        {
            for (int i = 0; i < spillLights.Length; i++)
                if (spillLights[i] != null && (spillLights[i].transform.localPosition - LightPosition(i)).sqrMagnitude > 1e-6f)
                    return false;
            return true;
        }

        float ComputeLevel(float time)
        {
            float buzz = 1f - config.buzzAmount * (0.5f + 0.5f * Mathf.Sin(time * config.buzzSpeed * 2f * Mathf.PI)
                                                    * (0.6f + 0.4f * Mathf.PerlinNoise1D(time * 3f)));
            if (flickerStart < 0f || time - flickerStart > config.flickerDuration)
            {
                flickerStart = -1f;
                if (Random.value < config.flickerChancePerSecond * Time.deltaTime)
                    flickerStart = time;
            }

            if (flickerStart < 0f)
                return buzz;

            // Coupure : chutes et reprises rapides, pas une simple rampe.
            float phase = (time - flickerStart) / config.flickerDuration;
            float stutter = Mathf.PerlinNoise1D(time * 40f) > 0.45f ? 1f : 0f;
            float dip = Mathf.Lerp(config.flickerMinLevel, 1f, stutter * phase);
            return buzz * dip;
        }

        void Apply(float level)
        {
            appliedLevel = level;
            block ??= new MaterialPropertyBlock();
            Color color = config.color;

            var tubeRenderer = GetComponent<MeshRenderer>();
            tubeRenderer.GetPropertyBlock(block);
            // Couleurs HDR passées en linéaire (SetVector) : SetColor convertirait du gamma et
            // fausserait la teinte au-delà de 1. Coeur du tube plus blanc que sa lueur, comme un vrai néon.
            Color core = Color.Lerp(color, Color.white, config.coreWhiteness).linear;
            block.SetColor(BaseColorId, Color.Lerp(new Color(0.35f, 0.33f, 0.33f), color, level));
            block.SetVector(EmissionColorId, (Vector4)(core * (config.emissionIntensity * level)));
            tubeRenderer.SetPropertyBlock(block);

            if (glowRenderer != null)
            {
                glowRenderer.GetPropertyBlock(block);
                block.Clear();
                block.SetVector(GlowColorId, (Vector4)(color.linear * (config.glowIntensity * level)));
                block.SetFloat(GlowFalloffId, config.glowFalloff);
                glowRenderer.SetPropertyBlock(block);
            }
            block.Clear();

            foreach (Light light in spillLights)
            {
                if (light == null) continue;
                light.color = color;
                light.intensity = config.lightIntensity * level;
            }
        }

        // ---------- Mise en page ----------

        /// <summary>Lignes brisées des lettres en coordonnées locales (mètres), texte centré, lu depuis +Z.</summary>
        public static List<Vector3[]> LayoutStrokes(string text, NeonSignConfig settings, out float width, out string missing)
        {
            var glyphs = new List<(Vector2[][] strokes, float width)>();
            var missingChars = new StringBuilder();
            float total = 0f;
            foreach (char c in text ?? string.Empty)
            {
                if (!NeonStrokeFont.TryGetGlyph(c, out var strokes, out float w))
                {
                    if (missingChars.ToString().IndexOf(c) < 0) missingChars.Append(c);
                    continue;
                }
                if (glyphs.Count > 0) total += settings.letterSpacing;
                glyphs.Add((strokes, w));
                total += w;
            }
            missing = missingChars.ToString();

            float unit = settings.letterHeight / NeonStrokeFont.CellHeight;
            if (total * unit > settings.maxWidth && total > 0f)
                unit = settings.maxWidth / total;
            width = total * unit;
            float height = NeonStrokeFont.CellHeight * unit;

            var result = new List<Vector3[]>();
            float pen = 0f;
            foreach (var (strokes, w) in glyphs)
            {
                foreach (Vector2[] stroke in strokes)
                {
                    var points = new Vector3[stroke.Length];
                    for (int i = 0; i < stroke.Length; i++)
                    {
                        float x = (pen + stroke[i].x) * unit - width * 0.5f;
                        float y = stroke[i].y * unit - height * 0.5f;
                        points[i] = new Vector3(-x, y, 0f); // vu de +Z, la droite du lecteur est -X
                    }
                    result.Add(points);
                }
                pen += w + settings.letterSpacing;
            }
            return result;
        }

        // ---------- Tubes ----------

        static Mesh BuildTubes(Mesh mesh, string meshName, List<Vector3[]> strokes, float radius, int sides)
        {
            if (mesh == null)
                mesh = new Mesh { name = meshName, hideFlags = HideFlags.DontSave };
            mesh.Clear();

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            foreach (Vector3[] stroke in strokes)
                foreach (var (run, closed) in SplitAtSharpTurns(stroke))
                    AddTube(run, closed, radius, sides, vertices, normals, triangles);

            mesh.indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Coupe un trait aux virages serrés ; un trait fermé sans virage serré reste une boucle.</summary>
        static IEnumerable<(List<Vector3> run, bool closed)> SplitAtSharpTurns(Vector3[] stroke)
        {
            var pts = new List<Vector3>(stroke);
            bool closed = pts.Count > 3 && (pts[0] - pts[pts.Count - 1]).sqrMagnitude < 1e-8f;
            if (closed) pts.RemoveAt(pts.Count - 1);
            int n = pts.Count;
            if (n < 2) yield break;

            bool Sharp(int i)
            {
                Vector3 a = pts[(i - 1 + n) % n], b = pts[i], c = pts[(i + 1) % n];
                return Vector3.Angle(b - a, c - b) > SharpTurnDegrees;
            }

            if (closed)
            {
                int start = -1;
                for (int i = 0; i < n && start < 0; i++)
                    if (Sharp(i)) start = i;
                if (start < 0)
                {
                    yield return (pts, true);
                    yield break;
                }
                // Ouvre la boucle sur un virage serré.
                var open = new List<Vector3>(n + 1);
                for (int i = 0; i <= n; i++) open.Add(pts[(start + i) % n]);
                pts = open;
                n = pts.Count;
            }

            var run = new List<Vector3> { pts[0] };
            for (int i = 1; i < n; i++)
            {
                run.Add(pts[i]);
                bool sharp = i < n - 1 && Vector3.Angle(pts[i] - pts[i - 1], pts[i + 1] - pts[i]) > SharpTurnDegrees;
                if (sharp)
                {
                    yield return (run, false);
                    run = new List<Vector3> { pts[i] };
                }
            }
            if (run.Count > 1) yield return (run, false);
        }

        static void AddTube(List<Vector3> pts, bool closed, float radius, int sides,
            List<Vector3> vertices, List<Vector3> normals, List<int> triangles)
        {
            int n = pts.Count;
            int ringStart = vertices.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 prev = closed || i > 0 ? pts[(i - 1 + n) % n] : pts[i];
                Vector3 next = closed || i < n - 1 ? pts[(i + 1) % n] : pts[i];
                Vector3 dIn = (pts[i] - prev).normalized;
                Vector3 dOut = (next - pts[i]).normalized;
                if (dIn == Vector3.zero) dIn = dOut;
                if (dOut == Vector3.zero) dOut = dIn;
                Vector3 tangent = (dIn + dOut).normalized;
                if (tangent == Vector3.zero) tangent = dOut;

                Vector3 side = Vector3.Cross(Vector3.forward, tangent).normalized;
                Vector3 up = Vector3.forward;
                float miter = Mathf.Min(MaxMiterScale, 1f / Mathf.Max(0.01f, Vector3.Dot(tangent, dOut)));
                for (int k = 0; k < sides; k++)
                {
                    float a = k * Mathf.PI * 2f / sides;
                    Vector3 radial = Mathf.Cos(a) * side + Mathf.Sin(a) * up;
                    vertices.Add(pts[i] + radius * (Mathf.Cos(a) * miter * side + Mathf.Sin(a) * up));
                    normals.Add(radial);
                }
            }

            int segments = closed ? n : n - 1;
            for (int i = 0; i < segments; i++)
            {
                int r0 = ringStart + i * sides;
                int r1 = ringStart + ((i + 1) % n) * sides;
                for (int k = 0; k < sides; k++)
                {
                    int k1 = (k + 1) % sides;
                    AddQuad(triangles, vertices, normals, r0 + k, r0 + k1, r1 + k1, r1 + k);
                }
            }

            if (!closed)
            {
                AddCap(pts[0], (pts[0] - pts[1]).normalized, ringStart, sides, vertices, normals, triangles);
                AddCap(pts[n - 1], (pts[n - 1] - pts[n - 2]).normalized, ringStart + (n - 1) * sides, sides,
                    vertices, normals, triangles);
            }
        }

        /// <summary>Deux triangles, orientés pour que leur face visible suive la normale des sommets.</summary>
        static void AddQuad(List<int> tris, List<Vector3> v, List<Vector3> nrm, int a, int b, int c, int d)
        {
            Vector3 face = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            if (Vector3.Dot(face, nrm[a] + nrm[b] + nrm[c]) < 0f)
                (b, d) = (d, b);
            tris.Add(a); tris.Add(b); tris.Add(c);
            tris.Add(a); tris.Add(c); tris.Add(d);
        }

        static void AddCap(Vector3 center, Vector3 outward, int ring, int sides,
            List<Vector3> vertices, List<Vector3> normals, List<int> triangles)
        {
            int start = vertices.Count;
            for (int k = 0; k < sides; k++)
            {
                vertices.Add(vertices[ring + k]);
                normals.Add(outward);
            }
            int c = vertices.Count;
            vertices.Add(center);
            normals.Add(outward);
            for (int k = 0; k < sides; k++)
            {
                int a = start + k, b = start + (k + 1) % sides;
                if (Vector3.Dot(Vector3.Cross(vertices[a] - vertices[c], vertices[b] - vertices[c]), outward) < 0f)
                    (a, b) = (b, a);
                triangles.Add(c); triangles.Add(a); triangles.Add(b);
            }
        }

        static void DestroyMesh(ref Mesh mesh)
        {
            if (mesh == null) return;
            if (Application.isPlaying) Destroy(mesh);
            else DestroyImmediate(mesh);
            mesh = null;
        }
    }
}

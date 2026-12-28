using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Harmont.Items;
using Harmont.Player;
using Harmont.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Harmont.Diagnostics
{
    /// <summary>
    /// Traversée de l'Acte I en courant, de la rue Harmont à la décharge ou l'inverse, par un clavier virtuel : le joueur
    /// passe par son vrai déplacement. Posé dans Test_World. Avec <c>-worldbench 3 [-benchout fichier]</c>, enchaîne autant
    /// de traversées (aller, retour, aller…), écrit les mesures de chacune et quitte ; sinon, ne fait rien tout seul.
    /// </summary>
    public sealed class WorldCrossing : MonoBehaviour
    {
        const string BenchArgument = "-worldbench", OutputArgument = "-benchout", SpeedArgument = "-benchspeed";
        /// <summary>Durée (s) au-delà de laquelle une image est notée une par une dans le rapport.</summary>
        const float SlowFrame = 0.03f;
        const float StuckTime = 5f, StuckDistance = 1f;
        const float LookAhead = 8f;
        const float SettleSeconds = 5f;
        const int ReportFrames = 10;

        [Tooltip("Extrémités de la course (X) et axe de la route (Z), en mètres monde.")]
        [SerializeField] float westX, eastX, roadZ;
        [Tooltip("Porte de la rue, ouverte au départ d'une traversée.")]
        [SerializeField] Door gate;

        readonly List<float> _frames = new();
        CellStreamer _streamer;
        WorldPerfProbe _probe;
        bool _recording;
        float _peakMemory, _worstLoad;
        int _loads;
        readonly List<string> _slow = new();
        /// <summary>Dernier mouvement de cellule et son image, pour situer une image lente.</summary>
        string _lastMove = "aucun";
        int _lastMoveFrame, _collections;
        float _recordStart;
        Transform _player;

        /// <summary>Raison de l'échec de la dernière traversée ; null si elle est allée au bout.</summary>
        public string Failure { get; private set; }

        /// <summary>Cellules traversées par la dernière traversée, dans l'ordre.</summary>
        public List<Vector2Int> Crossed { get; } = new();

        void Start()
        {
            string count = Argument(BenchArgument);
            if (int.TryParse(count, out int crossings)) StartCoroutine(Bench(crossings));
        }

        void Update()
        {
            if (!_recording) return;
            float seconds = Time.unscaledDeltaTime;
            _frames.Add(seconds);
            int collections = GC.CollectionCount(0);
            if (seconds > SlowFrame)
                _slow.Add(string.Format(CultureInfo.InvariantCulture,
                    "  image {0} à {1:0.0} s : {2:0} ms, x {3:0}, {4} GC, dernière cellule {5} il y a {6} images",
                    _frames.Count, Time.realtimeSinceStartup - _recordStart, seconds * 1000f, _player.position.x,
                    collections - _collections, _lastMove, Time.frameCount - _lastMoveFrame));
            _collections = collections;
            _peakMemory = Mathf.Max(_peakMemory, _probe.MemoryMegabytes);
        }

        /// <summary>Court jusqu'à la décharge (est) ou à la rue (ouest). Résultat dans <see cref="Failure"/>.</summary>
        public IEnumerator Cross(bool east)
        {
            Failure = null;
            Crossed.Clear();
            Transform player = FindAnyObjectByType<PlayerHealth>().transform;
            var health = player.GetComponent<PlayerHealth>();
            Transform view = player.Find("CameraTarget");
            var look = player.GetComponent<PlayerCameraController>();
            look.enabled = false; // regard tenu dans l'axe
            if (!gate.IsOpen) gate.Open();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            float direction = east ? 1f : -1f, end = east ? eastX : westX;
            float checkAt = Time.time + StuckTime, lastX = player.position.x;
            try
            {
                while ((end - player.position.x) * direction > 0f)
                {
                    Vector3 p = player.position;
                    Vector2Int cell = WorldGrid.CellAt(p);
                    if (Crossed.Count == 0 || Crossed[^1] != cell) Crossed.Add(cell);
                    if (health.IsDead) Failure = $"Mort en {p}.";
                    else if (p.y < -10f) Failure = $"Tombé en {p}.";
                    else if (Time.time > checkAt)
                    {
                        if ((p.x - lastX) * direction < StuckDistance) Failure = $"Bloqué en {p}.";
                        (checkAt, lastX) = (Time.time + StuckTime, p.x);
                    }
                    if (Failure != null) yield break;
                    view.rotation = Quaternion.LookRotation(new Vector3(LookAhead * direction, 0f, roadZ - p.z));
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftShift));
                    yield return null;
                }
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                if (look != null) look.enabled = true;
            }
        }

        IEnumerator Bench(int crossings)
        {
            // La fenêtre peut perdre le focus pendant la mesure.
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            _probe = gameObject.AddComponent<WorldPerfProbe>();
            _streamer = FindAnyObjectByType<CellStreamer>();
            _streamer.CellLoaded += OnCellLoaded;
            _streamer.CellUnloaded += OnCellUnloaded;
            _player = FindAnyObjectByType<PlayerHealth>().transform;
            string output = Argument(OutputArgument) ?? Path.Combine(Application.persistentDataPath, "world_bench.txt");
            Write(output, $"{SystemInfo.processorType} ; {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}) ; "
                + $"{SystemInfo.systemMemorySize} Mo ; {Screen.width}x{Screen.height} ; vSync {QualitySettings.vSyncCount} ; "
                + $"dev {Debug.isDebugBuild}");
            yield return new WaitForSecondsRealtime(SettleSeconds); // premières cellules, avant de mesurer
            if (float.TryParse(Argument(SpeedArgument), NumberStyles.Float, CultureInfo.InvariantCulture, out float speed))
                Time.timeScale = speed; // pour chercher un à-coup, pas pour mesurer

            bool ok = true;
            for (int i = 0; ok && i < crossings; i++)
            {
                _frames.Clear();
                _peakMemory = _worstLoad = 0f;
                _loads = 0;
                _slow.Clear();
                _collections = GC.CollectionCount(0);
                float start = _recordStart = Time.realtimeSinceStartup;
                _recording = true;
                yield return Cross(i % 2 == 0);
                _recording = false;
                ok = Failure == null;
                Write(output, Report(i + 1, Time.realtimeSinceStartup - start));
                foreach (string slow in _slow) Write(output, slow);
                // Le tri des durées et l'écriture ralentissent l'image en cours : elle ne doit pas compter dans la suivante.
                for (int frame = 0; frame < ReportFrames; frame++) yield return null;
            }
            Application.Quit(ok ? 0 : 1);
        }

        string Report(int index, float seconds)
        {
            float[] frames = _frames.ToArray();
            float total = 0f, worst = 0f;
            foreach (float frame in frames)
            {
                total += frame;
                worst = Mathf.Max(worst, frame);
            }
            float low = WorldPerfProbe.OnePercentLow(frames, frames.Length);
            return string.Format(CultureInfo.InvariantCulture,
                "traversée {0} : {1} ; {2} cellules ; {3:0} s ; {4} images ; moyenne {5:0.0} ; 1 % bas {6:0.0} ; pire image {7:0.0} ms ; "
                + "mémoire max {8:0} Mo ; {9} chargements, le plus long {10:0} ms",
                index, Failure ?? "complète", Crossed.Count, seconds, frames.Length, total > 0f ? frames.Length / total : 0f, low,
                worst * 1000f, _peakMemory, _loads, _worstLoad * 1000f);
        }

        void OnCellLoaded(Vector2Int cell)
        {
            _loads++;
            (_lastMove, _lastMoveFrame) = ($"+{cell}", Time.frameCount);
            _worstLoad = Mathf.Max(_worstLoad, _streamer.LastLoadSeconds);
        }

        void OnCellUnloaded(Vector2Int cell) => (_lastMove, _lastMoveFrame) = ($"-{cell}", Time.frameCount);

        void OnDestroy()
        {
            if (_streamer == null) return;
            _streamer.CellLoaded -= OnCellLoaded;
            _streamer.CellUnloaded -= OnCellUnloaded;
        }

        static void Write(string path, string line)
        {
            Debug.Log($"[WorldBench] {line}");
            File.AppendAllText(path, line + Environment.NewLine);
        }

        static string Argument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }
    }
}

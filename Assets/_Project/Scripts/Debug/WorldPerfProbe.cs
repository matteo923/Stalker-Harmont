using System;
using Harmont.World;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;

namespace Harmont.Diagnostics // pas Harmont.Debug : ce nom masquerait UnityEngine.Debug dans tout le projet
{
    /// <summary>
    /// Mesures du monde ouvert, sur les dernières secondes : images par seconde (moyenne et 1 % bas), cellules chargées,
    /// durée du dernier chargement de cellule, mémoire. Ajoutée à l'exécution par l'overlay F1 ; tourne aussi quand il
    /// est masqué. Les valeurs dérivées sont calculées à la demande.
    /// </summary>
    public sealed class WorldPerfProbe : MonoBehaviour
    {
        const float WindowSeconds = 10f;
        /// <summary>Images gardées au plus : dix secondes jusqu'à 800 images par seconde.</summary>
        const int Capacity = 8192;
        const float WorstShare = 0.01f;
        const float StreamerSearchInterval = 1f;
        const float BytesPerMegabyte = 1024f * 1024f;

        readonly float[] _frames = new float[Capacity];
        readonly float[] _sorted = new float[Capacity];
        int _next, _count;
        float _total;
        CellStreamer _streamer;
        float _nextSearch;
        ProfilerRecorder _memory;

        /// <summary>Images par seconde sur la fenêtre : nombre d'images / durée ; 0 sans mesure.</summary>
        public float AverageFps => _total > 0f ? _count / _total : 0f;

        /// <summary>Streamer mesuré ; null hors du monde ouvert.</summary>
        public CellStreamer Streamer => _streamer;

        /// <summary>Mémoire du processus vue par le système, en Mo ; à défaut, celle réservée par Unity.</summary>
        public float MemoryMegabytes
        {
            get
            {
                long bytes = _memory.Valid ? _memory.CurrentValue : 0L;
                if (bytes <= 0L) bytes = Profiler.GetTotalReservedMemoryLong();
                return bytes / BytesPerMegabyte;
            }
        }

        void OnEnable()
        {
            _memory = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "System Used Memory");
            Clear();
        }

        void OnDisable() => _memory.Dispose();

        void Update()
        {
            Record(Time.unscaledDeltaTime);
            if (_streamer != null || Time.unscaledTime < _nextSearch) return;
            _nextSearch = Time.unscaledTime + StreamerSearchInterval;
            _streamer = FindAnyObjectByType<CellStreamer>();
        }

        /// <summary>Oublie les images mesurées.</summary>
        public void Clear()
        {
            _next = _count = 0;
            _total = 0f;
        }

        /// <summary>Ajoute une image et retire celles sorties de la fenêtre.</summary>
        public void Record(float seconds)
        {
            if (_count == Capacity) RemoveOldest();
            _frames[_next] = seconds;
            _next = (_next + 1) % Capacity;
            _count++;
            _total += seconds;
            while (_count > 1 && _total > WindowSeconds) RemoveOldest();
        }

        /// <summary>Images par seconde moyennes du centième d'images le plus lent (une au moins) ; 0 sans mesure.</summary>
        public float OnePercentLowFps()
        {
            for (int i = 0; i < _count; i++) _sorted[i] = _frames[(_next - _count + i + Capacity) % Capacity];
            return OnePercentLow(_sorted, _count);
        }

        /// <summary>Même calcul sur les <paramref name="count"/> premières durées d'image du tableau, qu'il trie sur place.</summary>
        public static float OnePercentLow(float[] seconds, int count)
        {
            if (count == 0) return 0f;
            Array.Sort(seconds, 0, count);
            int worst = Mathf.Max(1, Mathf.CeilToInt(count * WorstShare));
            float total = 0f;
            for (int i = count - worst; i < count; i++) total += seconds[i];
            return total > 0f ? worst / total : 0f;
        }

        void RemoveOldest()
        {
            _total -= _frames[(_next - _count + Capacity) % Capacity];
            _count--;
        }
    }
}

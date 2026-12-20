using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Harmont.Audio
{
    /// <summary>Sons provisoires générés par code.</summary>
    public enum PlaceholderSound
    {
        MetalImpact,
        Hum,
        Heartbeat,
        Static,
        Drone,
    }

    /// <summary>
    /// Génère des sons courts avec AudioClip.Create, sans fichier externe.
    /// Les clips sont mis en cache et détruits à chaque entrée en Play.
    /// </summary>
    [NoAutoStaticsCleanup] // cache vidé à la main par ResetStatics
    public static class PlaceholderAudio
    {
        const int SampleRate = 44100;
        const float TwoPi = Mathf.PI * 2f;

        static readonly Dictionary<PlaceholderSound, AudioClip> Cache = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            foreach (var clip in Cache.Values)
            {
                if (clip != null)
                    Object.Destroy(clip);
            }
            Cache.Clear();
        }

        /// <summary>Clip du son demandé (généré au premier appel).</summary>
        public static AudioClip Get(PlaceholderSound sound)
        {
            if (Cache.TryGetValue(sound, out var cached) && cached != null)
                return cached;

            float[] samples = sound switch
            {
                PlaceholderSound.MetalImpact => MetalImpact(),
                PlaceholderSound.Hum => Hum(),
                PlaceholderSound.Heartbeat => Heartbeat(),
                PlaceholderSound.Static => Static(),
                PlaceholderSound.Drone => Drone(),
                _ => new float[1],
            };

            var clip = AudioClip.Create("Placeholder_" + sound, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            Cache[sound] = clip;
            return clip;
        }

        /// <summary>Joue le son en 2D sur une source temporaire ; renvoie la source.</summary>
        public static AudioSource Play2D(PlaceholderSound sound, float volume = 1f)
        {
            var clip = Get(sound);
            var go = new GameObject("PlaceholderAudio_" + sound);
            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.volume = volume;
            source.spatialBlend = 0f;
            source.playOnAwake = false;
            source.Play();
            Object.Destroy(go, clip.length + 0.1f);
            return source;
        }

        // Impact métallique : partiels inharmoniques à décroissance rapide + claquement de bruit.
        static float[] MetalImpact()
        {
            var data = Buffer(0.8f);
            var rng = new System.Random(11);
            float[] freqs = { 523f, 1187f, 1934f, 2861f, 4120f, 5470f };
            float[] decays = { 4f, 6f, 8f, 11f, 15f, 20f };
            float[] gains = { 0.5f, 0.35f, 0.3f, 0.2f, 0.15f, 0.1f };
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / SampleRate;
                float v = 0f;
                for (int p = 0; p < freqs.Length; p++)
                    v += gains[p] * Mathf.Exp(-decays[p] * t) * Mathf.Sin(TwoPi * freqs[p] * t);
                v += Noise(rng) * 0.6f * Mathf.Exp(-120f * t);
                data[i] = v;
            }
            return Normalize(data, 0.9f);
        }

        // Bourdonnement électrique 50 Hz et harmoniques, bouclable (2 s, périodes entières).
        static float[] Hum()
        {
            var data = Buffer(2f);
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / SampleRate;
                float wobble = 1f + 0.15f * Mathf.Sin(TwoPi * 0.5f * t);
                float v = 0.6f * Mathf.Sin(TwoPi * 50f * t)
                        + 0.35f * Mathf.Sin(TwoPi * 100f * t)
                        + 0.25f * Mathf.Sin(TwoPi * 150f * t)
                        + 0.12f * Mathf.Sin(TwoPi * 250f * t);
                data[i] = v * wobble;
            }
            return Normalize(data, 0.6f);
        }

        // Battement de coeur « boum-boum » à 60 bpm, bouclable (1 s).
        static float[] Heartbeat()
        {
            var data = Buffer(1f);
            AddThump(data, 0f, 1f);
            AddThump(data, 0.28f, 0.7f);
            return Normalize(data, 0.9f);
        }

        static void AddThump(float[] data, float start, float gain)
        {
            int from = Mathf.RoundToInt(start * SampleRate);
            int length = Mathf.Min(Mathf.RoundToInt(0.18f * SampleRate), data.Length - from);
            float phase = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / SampleRate;
                float freq = Mathf.Lerp(70f, 40f, t / 0.18f);
                phase += TwoPi * freq / SampleRate;
                float attack = Mathf.Clamp01(t / 0.005f);
                data[from + i] += gain * attack * Mathf.Exp(-22f * t) * Mathf.Sin(phase);
            }
        }

        // Grésillement radio : souffle filtré, rafales et craquements aléatoires (1 s).
        static float[] Static()
        {
            var data = Buffer(1f);
            var rng = new System.Random(23);
            float low = 0f;
            float burst = 0.5f;
            for (int i = 0; i < data.Length; i++)
            {
                if (i % 2205 == 0)
                    burst = 0.25f + (float)rng.NextDouble() * 0.75f;
                float n = Noise(rng);
                low += 0.35f * (n - low);
                float v = (n - low) * 0.5f * burst + low * 0.3f;
                if (rng.NextDouble() < 0.0008)
                    v += Noise(rng) > 0f ? 0.9f : -0.9f;
                data[i] = v;
            }
            return Normalize(data, 0.7f);
        }

        // Bourdonnement grave et statique : fondamentale 36 Hz battant contre 36,5 Hz, harmoniques pour
        // rester audible sur de petits haut-parleurs, souffle sourd grésillant ; bouclable (4 s, périodes
        // entières, souffle fondu de sa suite vers le début).
        static float[] Drone()
        {
            var data = Buffer(4f);
            int length = data.Length;
            int overlap = SampleRate / 2;
            var rng = new System.Random(37);
            var noise = new float[length + overlap];
            float low = 0f, lower = 0f;
            for (int i = 0; i < noise.Length; i++)
            {
                low += 0.02f * (Noise(rng) - low);
                lower += 0.05f * (low - lower);
                float crackle = rng.NextDouble() < 0.0004 ? Noise(rng) * 0.25f : 0f;
                noise[i] = lower * 6f + crackle;
            }

            for (int i = 0; i < length; i++)
            {
                float t = (float)i / SampleRate;
                float n = noise[i];
                if (i < overlap)
                {
                    float w = (float)i / overlap;
                    n = noise[i] * w + noise[length + i] * (1f - w);
                }

                float swell = 1f + 0.2f * Mathf.Sin(TwoPi * 0.25f * t);
                float v = 0.55f * Mathf.Sin(TwoPi * 36f * t)
                        + 0.45f * Mathf.Sin(TwoPi * 36.5f * t)
                        + 0.35f * Mathf.Sin(TwoPi * 72f * t)
                        + 0.2f * Mathf.Sin(TwoPi * 108.25f * t)
                        + 0.12f * Mathf.Sin(TwoPi * 144f * t)
                        + 0.06f * Mathf.Sin(TwoPi * 217f * t);
                data[i] = v * swell + n * 0.35f;
            }
            return Normalize(data, 0.8f);
        }

        static float[] Buffer(float seconds) => new float[Mathf.CeilToInt(seconds * SampleRate)];

        static float Noise(System.Random rng) => (float)(rng.NextDouble() * 2.0 - 1.0);

        static float[] Normalize(float[] data, float peak)
        {
            float max = 0f;
            foreach (float s in data)
                max = Mathf.Max(max, Mathf.Abs(s));
            if (max > 0f)
            {
                float k = peak / max;
                for (int i = 0; i < data.Length; i++)
                    data[i] *= k;
            }
            return data;
        }

#if UNITY_EDITOR
        // Menu de test : actif seulement en Play.
        const string MenuRoot = "Tools/Harmont/Test Audio/";

        [UnityEditor.MenuItem(MenuRoot + "Metal Impact")]
        static void TestMetalImpact() => Play2D(PlaceholderSound.MetalImpact);

        [UnityEditor.MenuItem(MenuRoot + "Hum")]
        static void TestHum() => Play2D(PlaceholderSound.Hum);

        [UnityEditor.MenuItem(MenuRoot + "Heartbeat")]
        static void TestHeartbeat() => Play2D(PlaceholderSound.Heartbeat);

        [UnityEditor.MenuItem(MenuRoot + "Static")]
        static void TestStatic() => Play2D(PlaceholderSound.Static);

        [UnityEditor.MenuItem(MenuRoot + "Drone")]
        static void TestDrone() => Play2D(PlaceholderSound.Drone);

        [UnityEditor.MenuItem(MenuRoot + "Metal Impact", true)]
        [UnityEditor.MenuItem(MenuRoot + "Hum", true)]
        [UnityEditor.MenuItem(MenuRoot + "Heartbeat", true)]
        [UnityEditor.MenuItem(MenuRoot + "Static", true)]
        [UnityEditor.MenuItem(MenuRoot + "Drone", true)]
        static bool ValidateTest() => Application.isPlaying;
#endif
    }
}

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
        Shout,
        Gunshot,
        BulletImpact,
        DryFire,
        MagazineOut,
        MagazineIn,
        Chamber,
        CasingDrop,
        TapeBeep,
        TapeHiss,
        BarMusic,
        BarMurmur,
        BarGlasses,
        BarRadio,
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
                PlaceholderSound.Shout => Shout(),
                PlaceholderSound.Gunshot => Gunshot(),
                PlaceholderSound.BulletImpact => BulletImpact(),
                PlaceholderSound.CasingDrop => CasingDrop(),
                PlaceholderSound.TapeBeep => TapeBeep(),
                PlaceholderSound.TapeHiss => TapeHiss(),
                PlaceholderSound.BarMusic => BarMusic(),
                PlaceholderSound.BarMurmur => BarMurmur(),
                PlaceholderSound.BarGlasses => BarGlasses(),
                PlaceholderSound.BarRadio => BarRadio(),
                PlaceholderSound.DryFire => Mechanism(0.12f, (0f, 2600f, 0.8f)),
                PlaceholderSound.MagazineOut => Mechanism(0.25f, (0f, 1900f, 0.6f), (0.07f, 900f, 0.45f)),
                PlaceholderSound.MagazineIn => Mechanism(0.25f, (0f, 750f, 0.6f), (0.05f, 1500f, 1f)),
                PlaceholderSound.Chamber => Mechanism(0.35f, (0f, 1300f, 0.7f), (0.13f, 1000f, 1f)),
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

        // Cri d'homme bref (« Hé ! ») : source glottale qui monte puis retombe, deux formants, souffle rauque.
        static float[] Shout()
        {
            const float length = 0.6f;
            var data = Buffer(length);
            var rng = new System.Random(53);
            float phase = 0f;
            float a1 = 0f, a2 = 0f, b1 = 0f, b2 = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / SampleRate;
                float u = t / length;
                phase = Mathf.Repeat(phase + (190f + 90f * Mathf.Sin(Mathf.PI * Mathf.Sqrt(u))) / SampleRate, 1f);
                float source = 1f - 2f * phase + Noise(rng) * 0.35f;
                float v = Resonate(source, Mathf.Lerp(480f, 650f, u), 90f, ref a1, ref a2)
                        + 0.7f * Resonate(source, Mathf.Lerp(1900f, 1500f, u), 140f, ref b1, ref b2);
                float envelope = Mathf.Clamp01(t / 0.03f) * Mathf.Clamp01((length - t) / 0.25f);
                data[i] = (float)System.Math.Tanh(v * 1.5f) * envelope;
            }
            return Normalize(data, 0.9f);
        }

        // Coup de feu : claquement de bruit très bref, corps grave qui descend, traîne étouffée.
        static float[] Gunshot()
        {
            var data = Buffer(0.7f);
            var rng = new System.Random(71);
            float phase = 0f, low = 0f, tail = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / SampleRate;
                float n = Noise(rng);
                low += 0.25f * (n - low);
                tail += 0.05f * (n - tail);
                phase += TwoPi * Mathf.Lerp(150f, 50f, t / 0.12f) / SampleRate;
                float v = n * Mathf.Exp(-180f * t)
                        + 1.6f * low * Mathf.Exp(-28f * t)
                        + 0.8f * Mathf.Sin(phase) * Mathf.Exp(-22f * t)
                        + 1.5f * tail * Mathf.Exp(-7f * t);
                data[i] = (float)System.Math.Tanh(v * 1.8f) * Mathf.Clamp01((0.7f - t) / 0.1f);
            }
            return Normalize(data, 0.95f);
        }

        // Balle dans un mur : claquement sec, choc sourd, puis quelques éclats qui retombent.
        static float[] BulletImpact()
        {
            var data = Buffer(0.35f);
            var rng = new System.Random(89);
            float low = 0f, debris = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / SampleRate;
                float n = Noise(rng);
                low += 0.2f * (n - low);
                if (t > 0.03f && rng.NextDouble() < 0.004) debris = 1f;
                debris *= 0.99f;
                data[i] = n * Mathf.Exp(-250f * t)
                        + 1.4f * low * Mathf.Exp(-45f * t)
                        + 0.6f * Mathf.Sin(TwoPi * 170f * t) * Mathf.Exp(-50f * t)
                        + 0.15f * n * debris * Mathf.Exp(-10f * t);
            }
            return Normalize(data, 0.9f);
        }

        // Douille de laiton : tintement clair, puis rebonds de plus en plus rapprochés et faibles.
        static float[] CasingDrop()
        {
            var data = Buffer(0.6f);
            float[] times = { 0f, 0.16f, 0.27f, 0.34f, 0.385f };
            for (int b = 0; b < times.Length; b++)
            {
                float gain = Mathf.Pow(0.6f, b), detune = 1f + 0.03f * b;
                for (int i = Mathf.RoundToInt(times[b] * SampleRate); i < data.Length; i++)
                {
                    float t = (float)i / SampleRate - times[b];
                    data[i] += gain * Mathf.Clamp01(t / 0.0005f)
                        * (0.6f * Mathf.Sin(TwoPi * 4300f * detune * t) * Mathf.Exp(-40f * t)
                         + 0.4f * Mathf.Sin(TwoPi * 6900f * detune * t) * Mathf.Exp(-60f * t)
                         + 0.2f * Mathf.Sin(TwoPi * 9700f * detune * t) * Mathf.Exp(-90f * t));
                }
            }
            return Normalize(data, 0.8f);
        }

        // Bip de magnétophone : 1 kHz un peu voilé, bords adoucis.
        static float[] TapeBeep()
        {
            const float length = 0.4f;
            var data = Buffer(length);
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / SampleRate;
                float envelope = Mathf.Clamp01(t / 0.01f) * Mathf.Clamp01((length - t) / 0.03f);
                data[i] = envelope * (Mathf.Sin(TwoPi * 1000f * t) + 0.2f * Mathf.Sin(TwoPi * 3000f * t));
            }
            return Normalize(data, 0.4f);
        }

        // Souffle de bande, discret ; bouclable (2 s, fin fondue vers le début).
        static float[] TapeHiss()
        {
            var data = Buffer(2f);
            int overlap = SampleRate / 4;
            var rng = new System.Random(113);
            var noise = new float[data.Length + overlap];
            float low = 0f, rumble = 0f;
            for (int i = 0; i < noise.Length; i++)
            {
                low += 0.4f * (Noise(rng) - low);
                rumble += 0.03f * (low - rumble);
                noise[i] = low - rumble;
            }
            for (int i = 0; i < data.Length; i++)
            {
                float w = Mathf.Clamp01((float)i / overlap);
                // Bruits indépendants : fondu à puissance constante, sinon le niveau creuse à chaque boucle.
                data[i] = w < 1f ? noise[i] * Mathf.Sqrt(w) + noise[data.Length + i] * Mathf.Sqrt(1f - w) : noise[i];
            }
            return Normalize(data, 0.15f);
        }

        // Valse lente en la mineur pour le bar (provisoire) : basse, accords pincés et mélodie ; bouclable
        // (16 mesures à 90 à la noire, 32 s : les résonances de la fin se prolongent au début).
        static float[] BarMusic()
        {
            const float beat = 60f / 90f;
            // Par mesure, en notes MIDI : basse, puis les trois notes de l'accord.
            int[] am = { 45, 57, 60, 64 }, dm = { 50, 57, 62, 65 }, e7 = { 40, 56, 62, 64 };
            int[] f = { 41, 57, 60, 65 }, c = { 48, 55, 60, 64 };
            int[][] chords = { am, am, dm, dm, e7, e7, am, am, f, f, c, c, dm, e7, am, am };
            // Une note par temps ; 0 : la précédente résonne.
            int[] melody =
            {
                69, 72, 76, 76, 0, 74, 74, 77, 76, 74, 0, 69, 71, 74, 72, 71, 0, 68, 69, 72, 71, 69, 0, 0,
                72, 77, 76, 72, 0, 69, 67, 72, 76, 79, 0, 76, 77, 76, 74, 71, 68, 71, 69, 0, 0, 69, 0, 64,
            };

            var data = Buffer(melody.Length * beat);
            for (int bar = 0; bar < chords.Length; bar++)
            {
                float start = bar * 3 * beat;
                AddPluck(data, start, chords[bar][0], 0.6f, 2.2f);
                for (int hit = 1; hit <= 2; hit++)
                    for (int note = 1; note <= 3; note++)
                        AddPluck(data, start + hit * beat + note * 0.012f, chords[bar][note], 0.13f, 5f);
            }
            for (int i = 0; i < melody.Length; i++)
                if (melody[i] > 0) AddPluck(data, i * beat, melody[i], 0.42f, 2.4f);
            return Normalize(data, 0.6f);
        }

        /// <summary>Corde pincée : partiels amortis (récurrence, sans sinus par échantillon), repliés au début du tampon.</summary>
        static void AddPluck(float[] data, float start, int midiNote, float gain, float decay)
        {
            float frequency = 440f * Mathf.Pow(2f, (midiNote - 69) / 12f);
            for (int partial = 1; partial <= 3; partial++)
                AddPartial(data, start, frequency * partial, gain / (partial * partial), decay * (0.6f + 0.4f * partial), 180);
        }

        /// <summary>Partiel amorti (attaque en échantillons), replié au début du tampon.</summary>
        static void AddPartial(float[] data, float start, float frequency, float gain, float damping, int attack)
        {
            int length = Mathf.RoundToInt(5f / damping * SampleRate); // éteint à -43 dB, fondu final compris
            double w = 2.0 * System.Math.PI * frequency / SampleRate;
            double r = System.Math.Exp(-damping / SampleRate);
            double k = 2.0 * r * System.Math.Cos(w), r2 = r * r;
            double previous = 0.0, current = System.Math.Sin(w) * r * gain;
            int index = Mathf.RoundToInt(start * SampleRate) % data.Length, release = length - 2000;
            for (int i = 0; i < length; i++)
            {
                float sample = (float)previous;
                if (i < attack) sample *= (float)i / attack;
                else if (i > release) sample *= (length - i) / 2000f;
                data[index] += sample;
                if (++index == data.Length) index = 0;
                double next = k * current - r2 * previous;
                previous = current;
                current = next;
            }
        }

        // Murmures de la salle : six voix sans paroles qui se répondent, étouffées ; bouclable (13 s).
        static float[] BarMurmur()
        {
            var data = Buffer(13f);
            var rng = new System.Random(131);
            float[] pitches = { 98f, 112f, 124f, 138f, 185f, 205f };
            float[] gains = { 1f, 0.8f, 0.9f, 0.6f, 0.6f, 0.45f };
            for (int voice = 0; voice < pitches.Length; voice++)
                AddConversation(data, rng, pitches[voice], gains[voice], 0.4f, 2.2f);
            BandPass(data, 120f, 900f);
            return Normalize(data, 0.6f);
        }

        // Verres : tintements isolés ou trinqués, à intervalles irréguliers ; bouclable (17 s).
        static float[] BarGlasses()
        {
            const float length = 17f;
            var data = Buffer(length);
            var rng = new System.Random(149);
            for (float time = 0.8f; time < length; time += Range(rng, 0.9f, 3.2f))
            {
                int hits = rng.Next(1, 4);
                float gain = Range(rng, 0.35f, 1f), start = time;
                for (int hit = 0; hit < hits; hit++)
                {
                    float pitch = Range(rng, 1900f, 3300f);
                    AddPartial(data, start, pitch, gain, 14f, 20);
                    AddPartial(data, start, pitch * 2.32f, gain * 0.5f, 22f, 20);
                    AddPartial(data, start, pitch * 3.85f, gain * 0.25f, 35f, 20);
                    gain *= 0.7f;
                    start += Range(rng, 0.06f, 0.16f);
                }
            }
            return Normalize(data, 0.6f);
        }

        // Vieille radio : un speaker inintelligible dans une bande étroite, souffle et craquements ; bouclable (15 s).
        static float[] BarRadio()
        {
            var data = Buffer(15f);
            var rng = new System.Random(167);
            AddConversation(data, rng, 128f, 1f, 0.25f, 0.8f);
            Normalize(data, 1f);
            for (int i = 0; i < data.Length; i++)
            {
                float crackle = rng.NextDouble() < 0.0001 ? Noise(rng) * 2f : 0f;
                data[i] = (float)System.Math.Tanh(data[i] * 3f) + Noise(rng) * 0.12f + crackle;
            }
            BandPass(data, 600f, 2400f);
            return Normalize(data, 0.6f);
        }

        /// <summary>Phrases sans paroles d'une voix (hauteur en Hz), séparées de pauses (s), sur tout le tampon.</summary>
        static void AddConversation(float[] data, System.Random rng, float pitch, float gain, float minPause, float maxPause)
        {
            float length = (float)data.Length / SampleRate;
            float offset = Range(rng, 0f, length); // la boucle ne reprend pas au même point pour toutes les voix
            for (float time = 0f; time < length - 0.5f;)
            {
                float phrase = Mathf.Min(Range(rng, 1f, 3.2f), length - time);
                AddPhrase(data, rng, offset + time, phrase, pitch * Range(rng, 0.94f, 1.08f), gain * Range(rng, 0.7f, 1f));
                time += phrase + Range(rng, minPause, maxPause);
            }
        }

        /// <summary>Phrase : syllabes à deux formants tirés au hasard, hauteur qui retombe ; repliée au début du tampon.</summary>
        static void AddPhrase(float[] data, System.Random rng, float start, float length, float pitch, float gain)
        {
            int index = Mathf.RoundToInt(start * SampleRate) % data.Length;
            int total = Mathf.RoundToInt(length * SampleRate);
            float phase = 0f;
            for (int done = 0; done < total;)
            {
                int count = Mathf.Min(Mathf.RoundToInt(Range(rng, 0.11f, 0.24f) * SampleRate), total - done);
                float accent = gain * Range(rng, 0.5f, 1f);
                float step = pitch * Range(rng, 0.93f, 1.1f) * (1.08f - 0.16f * done / total) / SampleRate;
                (float gain, float k, float r2) low = Formant(Range(rng, 300f, 720f), 90f);
                (float gain, float k, float r2) high = Formant(Range(rng, 900f, 2000f), 140f);
                float a1 = 0f, a2 = 0f, b1 = 0f, b2 = 0f;
                for (int i = 0; i < count; i++)
                {
                    phase += step;
                    if (phase >= 1f) phase -= 1f;
                    float source = 1f - 2f * phase + Noise(rng) * 0.2f;
                    float a = low.gain * source + low.k * a1 - low.r2 * a2;
                    a2 = a1;
                    a1 = a;
                    float b = high.gain * source + high.k * b1 - high.r2 * b2;
                    b2 = b1;
                    b1 = b;
                    // Nulle aux deux bouts de la syllabe : ni claquement, ni saut de formant audible.
                    float envelope = Mathf.Min(1f, 1.6f * Mathf.Sin(Mathf.PI * i / count));
                    data[index] += accent * envelope * (a + 0.6f * b);
                    if (++index == data.Length) index = 0;
                }
                done += count;
            }
        }

        /// <summary>Coefficients de <see cref="Resonate"/> pour une fréquence fixe (Hz).</summary>
        static (float gain, float k, float r2) Formant(float frequency, float bandwidth)
        {
            float r = Mathf.Exp(-Mathf.PI * bandwidth / SampleRate);
            float w = TwoPi * frequency / SampleRate;
            return ((1f - r) * 2f * Mathf.Sin(w), 2f * r * Mathf.Cos(w), r * r);
        }

        /// <summary>Passe-bande doux (Hz). Un premier tour établit le filtre : la boucle reste sans couture.</summary>
        static void BandPass(float[] data, float lowCut, float highCut)
        {
            float kLow = 1f - Mathf.Exp(-TwoPi * lowCut / SampleRate);
            float kHigh = 1f - Mathf.Exp(-TwoPi * highCut / SampleRate);
            float bass = 0f, first = 0f, second = 0f;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < data.Length; i++)
                {
                    bass += kLow * (data[i] - bass);
                    first += kHigh * (data[i] - bass - first);
                    second += kHigh * (first - second);
                    if (pass == 1) data[i] = second;
                }
        }

        /// <summary>Déclics d'un mécanisme d'acier : à chaque instant (s), choc bref et partiels à cette hauteur (Hz) et cette force.</summary>
        static float[] Mechanism(float length, params (float time, float pitch, float gain)[] clicks)
        {
            var data = Buffer(length);
            var rng = new System.Random(97);
            foreach ((float time, float pitch, float gain) in clicks)
                for (int i = Mathf.RoundToInt(time * SampleRate); i < data.Length; i++)
                {
                    float t = (float)i / SampleRate - time;
                    data[i] += gain * (0.8f * Noise(rng) * Mathf.Exp(-350f * t)
                        + 0.4f * Mathf.Sin(TwoPi * pitch * t) * Mathf.Exp(-70f * t)
                        + 0.25f * Mathf.Sin(TwoPi * pitch * 2.37f * t) * Mathf.Exp(-110f * t));
                }
            return Normalize(data, 0.8f);
        }

        /// <summary>Filtre résonant à deux pôles, gain proche de 1 à la fréquence centrale (Hz).</summary>
        static float Resonate(float input, float frequency, float bandwidth, ref float y1, ref float y2)
        {
            float r = Mathf.Exp(-Mathf.PI * bandwidth / SampleRate);
            float w = TwoPi * frequency / SampleRate;
            float y = (1f - r) * 2f * Mathf.Sin(w) * input + 2f * r * Mathf.Cos(w) * y1 - r * r * y2;
            y2 = y1;
            y1 = y;
            return y;
        }

        static float[] Buffer(float seconds) => new float[Mathf.CeilToInt(seconds * SampleRate)];

        static float Range(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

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

        [UnityEditor.MenuItem(MenuRoot + "Shout")]
        static void TestShout() => Play2D(PlaceholderSound.Shout);

        [UnityEditor.MenuItem(MenuRoot + "Gunshot")]
        static void TestGunshot() => Play2D(PlaceholderSound.Gunshot);

        [UnityEditor.MenuItem(MenuRoot + "Bullet Impact")]
        static void TestBulletImpact() => Play2D(PlaceholderSound.BulletImpact);

        [UnityEditor.MenuItem(MenuRoot + "Dry Fire")]
        static void TestDryFire() => Play2D(PlaceholderSound.DryFire);

        [UnityEditor.MenuItem(MenuRoot + "Magazine Out")]
        static void TestMagazineOut() => Play2D(PlaceholderSound.MagazineOut);

        [UnityEditor.MenuItem(MenuRoot + "Magazine In")]
        static void TestMagazineIn() => Play2D(PlaceholderSound.MagazineIn);

        [UnityEditor.MenuItem(MenuRoot + "Chamber")]
        static void TestChamber() => Play2D(PlaceholderSound.Chamber);

        [UnityEditor.MenuItem(MenuRoot + "Casing Drop")]
        static void TestCasingDrop() => Play2D(PlaceholderSound.CasingDrop);

        [UnityEditor.MenuItem(MenuRoot + "Tape Beep")]
        static void TestTapeBeep() => Play2D(PlaceholderSound.TapeBeep);

        [UnityEditor.MenuItem(MenuRoot + "Tape Hiss")]
        static void TestTapeHiss() => Play2D(PlaceholderSound.TapeHiss);

        [UnityEditor.MenuItem(MenuRoot + "Bar Music")]
        static void TestBarMusic() => Play2D(PlaceholderSound.BarMusic);

        [UnityEditor.MenuItem(MenuRoot + "Bar Murmur")]
        static void TestBarMurmur() => Play2D(PlaceholderSound.BarMurmur);

        [UnityEditor.MenuItem(MenuRoot + "Bar Glasses")]
        static void TestBarGlasses() => Play2D(PlaceholderSound.BarGlasses);

        [UnityEditor.MenuItem(MenuRoot + "Bar Radio")]
        static void TestBarRadio() => Play2D(PlaceholderSound.BarRadio);

        [UnityEditor.MenuItem(MenuRoot + "Metal Impact", true)]
        [UnityEditor.MenuItem(MenuRoot + "Hum", true)]
        [UnityEditor.MenuItem(MenuRoot + "Heartbeat", true)]
        [UnityEditor.MenuItem(MenuRoot + "Static", true)]
        [UnityEditor.MenuItem(MenuRoot + "Drone", true)]
        [UnityEditor.MenuItem(MenuRoot + "Shout", true)]
        [UnityEditor.MenuItem(MenuRoot + "Gunshot", true)]
        [UnityEditor.MenuItem(MenuRoot + "Bullet Impact", true)]
        [UnityEditor.MenuItem(MenuRoot + "Dry Fire", true)]
        [UnityEditor.MenuItem(MenuRoot + "Magazine Out", true)]
        [UnityEditor.MenuItem(MenuRoot + "Magazine In", true)]
        [UnityEditor.MenuItem(MenuRoot + "Chamber", true)]
        [UnityEditor.MenuItem(MenuRoot + "Casing Drop", true)]
        [UnityEditor.MenuItem(MenuRoot + "Tape Beep", true)]
        [UnityEditor.MenuItem(MenuRoot + "Tape Hiss", true)]
        [UnityEditor.MenuItem(MenuRoot + "Bar Music", true)]
        [UnityEditor.MenuItem(MenuRoot + "Bar Murmur", true)]
        [UnityEditor.MenuItem(MenuRoot + "Bar Glasses", true)]
        [UnityEditor.MenuItem(MenuRoot + "Bar Radio", true)]
        static bool ValidateTest() => Application.isPlaying;
#endif
    }
}

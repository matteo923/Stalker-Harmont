using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using Random = System.Random;

namespace Harmont.Trailer.Editor
{
    /// <summary>
    /// Sons du trailer, lancé par Build All. <see cref="CreateMissingSounds"/> génère dans Audio/Trailer/ les WAV absents
    /// (44,1 kHz, mono, 16 bits) : un fichier déjà là n'est jamais réécrit, il peut donc être remplacé par un vrai son du
    /// même nom ; le supprimer rend le son généré. Un son de même nom dans Audio/Trailer/Private/ (hors git : licence qui
    /// interdit de le redistribuer) passe avant ; dans un clone sans ce dossier, relancer Build All pose les sons du dépôt. <see cref="AddAudio"/> pose sur la Timeline d'un plan une piste Audio par
    /// son (deux clips qui se chevauchent sur une même piste se fondraient l'un dans l'autre), et la piste Music, remplie
    /// par Audio/Trailer/Music/Music_P01 à Music_P06 (.wav, .ogg, .mp3, .aif), s'ils existent.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class TrailerAudioBuilder
    {
        public const string Folder = "Assets/_Project/Audio/Trailer";
        public const string MusicFolder = Folder + "/Music";
        public const string PrivateFolder = Folder + "/Private";

        const string Wind = "Trailer_Wind";
        const string Geiger = "Trailer_Geiger";
        const string Heartbeat = "Trailer_Heartbeat";
        const string Drone = "Trailer_Drone";
        const string Gunshot = "Trailer_Gunshot";
        const string Impact = "Trailer_Impact";
        const string WoodCrack = "Trailer_WoodCrack";
        const string DoorCreak = "Trailer_DoorCreak";
        const string NeonSpark = "Trailer_NeonSpark";

        const int SampleRate = 44100;
        const double TwoPi = Math.PI * 2d;
        const double EdgeFade = 0.05d;          // s, contre le claquement d'un son coupé
        const float MusicVolume = 0.6f;

        static readonly string[] MusicExtensions = { ".wav", ".ogg", ".mp3", ".aif" };

        static readonly (string name, Func<float[]> generate)[] Sounds =
        {
            (Wind, GenerateWind), (Geiger, GenerateGeiger), (Heartbeat, GenerateHeartbeat), (Drone, GenerateDrone),
            (Gunshot, GenerateGunshot), (Impact, GenerateImpact), (WoodCrack, GenerateWoodCrack),
        };

        /// <summary>Sons sans version générée : remplacés par un autre s'ils manquent.</summary>
        static string Substitute(string name) => name switch
        {
            DoorCreak => WoodCrack,
            NeonSpark => Geiger,
            _ => name,
        };

        /// <summary>Un son sur la Timeline : bouclé jusqu'à sa fin, ou joué une fois (fin au plus tard à celle du plan).</summary>
        readonly struct Cue
        {
            public readonly string Sound;
            public readonly double Start, End, FadeIn, FadeOut;
            public readonly float Volume;
            public readonly bool Loop;

            Cue(string sound, float volume, double start, double end, double fadeIn, double fadeOut, bool loop)
            {
                (Sound, Volume, Start, End) = (sound, volume, start, end);
                (FadeIn, FadeOut, Loop) = (fadeIn, fadeOut, loop);
            }

            public static Cue Once(string sound, float volume, double start) =>
                new Cue(sound, volume, start, double.PositiveInfinity, 0d, EdgeFade, false);

            public static Cue Between(string sound, float volume, double start, double end,
                double fadeIn = EdgeFade, double fadeOut = EdgeFade) =>
                new Cue(sound, volume, start, end, fadeIn, fadeOut, true);
        }

        // --- Placement ------------------------------------------------------------------------------

        /// <summary>Bande son d'un plan, calée sur les instants de son constructeur ; vide pour les plans d'essai.</summary>
        static IEnumerable<Cue> Cues(string shot, double end)
        {
            switch (shot)
            {
                case "P01": // rue : vent, l'enseigne crépite à chaque coupure
                    yield return Cue.Between(Wind, 0.7f, 0d, end, 0.5d);
                    foreach ((double time, float duration) in Shot01Builder.SignCuts)
                        yield return Cue.Between(NeonSpark, 1f, time, time + duration, 0d, 0.02d);
                    break;

                case "P02": // bar : la porte grince et laisse entrer le vent, puis drone sur le boulon
                    yield return Cue.Between(Wind, 0.5f, 0d, Shot02Builder.CutTime + 0.3d, 1.5d, 0.3d);
                    yield return Cue.Once(DoorCreak, 0.5f, Shot02Builder.OpenTime);
                    yield return Cue.Between(Drone, 0.5f, Shot02Builder.CutTime, end, 1d);
                    break;

                case "P03": // boulon : muet en vol, le compteur s'affole, drone dans l'anomalie (chocs au sol muets, voir TrailerBoltAction)
                    yield return Cue.Between(Wind, 0.5f, 0d, Shot03Builder.EntryTime, 0.3d, 0.2d);
                    yield return Cue.Between(Geiger, 0.7f, Shot03Builder.LaunchTime, end, 1.5d, 0.2d);
                    yield return Cue.Between(Drone, 0.8f, Shot03Builder.EntryTime, end, 0.3d, 0.2d);
                    break;

                case "P04": // fils : le compteur monte quand la lampe les révèle
                    yield return Cue.Between(Wind, 0.4f, 0d, end, 0.2d, 0.2d);
                    yield return Cue.Between(Geiger, 0.8f, Shot04Builder.RevealTime - 0.5d, end, 1d);
                    yield return Cue.Between(Drone, 0.4f, Shot04Builder.RevealTime, end, 1d);
                    break;

                case "P05": // Visiteur : silence, coeur, puis drone avec le nuage et crépitement des lampadaires
                    yield return Cue.Between(Heartbeat, 1f, Shot05Builder.HeartbeatTime, end, 0d, end - Shot05Builder.FadeTime);
                    yield return Cue.Between(NeonSpark, 0.4f, Shot05Builder.CloudTime, Shot05Builder.SilhouetteTime);
                    yield return Cue.Between(Drone, 0.7f, Shot05Builder.CloudTime, end, 1.5d, end - Shot05Builder.FadeTime);
                    break;

                case "P06": // titre : vent, silence, tir, puis la pancarte
                    yield return Cue.Between(Wind, 0.7f, 0d, Shot06Builder.WindEndTime, Shot06Builder.FadeInDuration, 0.2d);
                    yield return Cue.Once(Gunshot, 1f, Shot06Builder.ShotTime);
                    yield return Cue.Once(Impact, 0.9f, Shot06Builder.FallTime);
                    yield return Cue.Once(WoodCrack, 0.9f, Shot06Builder.SlowStart);
                    yield return Cue.Between(Drone, 0.9f, Shot06Builder.FallTime, end, 0.5d, end - Shot06Builder.FadeOutTime);
                    break;
            }
        }

        /// <summary>Départ de la musique : après le silence des plans qui en ont un.</summary>
        static double MusicStart(string shot) => shot switch
        {
            "P05" => Shot05Builder.HeartbeatTime,
            "P06" => Shot06Builder.ShotTime,
            _ => 0d,
        };

        /// <summary>Pose les pistes du plan ; la Timeline vient d'être vidée par TrailerShotBuilder.</summary>
        public static void AddAudio(string shotId, TimelineAsset timeline, PlayableDirector director)
        {
            string shot = shotId.Substring(0, 3);
            double end = timeline.fixedDuration;
            List<Cue> cues = Cues(shot, end).ToList();
            if (cues.Count == 0) return;

            var root = new GameObject("Trailer Audio");
            foreach (IGrouping<string, Cue> sound in cues.GroupBy(cue => cue.Sound))
            {
                AudioTrack track = AddTrack(sound.Key, root.transform, timeline, director);
                string path = UsedPath(sound.Key);
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) throw new InvalidOperationException($"[Harmont] Trailer : {path} illisible.");
                foreach (Cue cue in sound)
                {
                    double cueEnd = Math.Min(end, cue.Loop ? cue.End : cue.Start + clip.length);
                    AddClip(track, clip, cue.Start, cueEnd, cue.Volume, cue.FadeIn, cue.FadeOut, cue.Loop);
                }
            }

            AudioTrack musicTrack = AddTrack("Music", root.transform, timeline, director);
            AudioClip music = MusicExtensions.Select(extension => $"{MusicFolder}/Music_{shot}{extension}")
                .Select(AssetDatabase.LoadAssetAtPath<AudioClip>).FirstOrDefault(found => found != null);
            if (music == null) return;
            double start = MusicStart(shot);
            AddClip(musicTrack, music, start, Math.Min(end, start + music.length), MusicVolume, EdgeFade, EdgeFade, false);
        }

        /// <summary>Une source 2D par piste : le volume et le mixeur se règlent aussi dans la scène.</summary>
        static AudioTrack AddTrack(string name, Transform parent, TimelineAsset timeline, PlayableDirector director)
        {
            var source = new GameObject(name).AddComponent<AudioSource>();
            source.transform.SetParent(parent, false);
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            var track = timeline.CreateTrack<AudioTrack>(name);
            director.SetGenericBinding(track, source);
            return track;
        }

        static void AddClip(AudioTrack track, AudioClip sound, double start, double end, float volume,
            double fadeIn, double fadeOut, bool loop)
        {
            TimelineClip clip = track.CreateClip(sound);
            clip.start = start;
            clip.duration = end - start;
            clip.easeInDuration = fadeIn;
            clip.easeOutDuration = fadeOut;
            var asset = (AudioPlayableAsset)clip.asset;
            asset.loop = loop;
            var data = new SerializedObject(asset);
            data.FindProperty("m_ClipProperties.volume").floatValue = volume; // non public
            // 0,1 s par défaut : à l'enregistrement, le son partirait d'autant avant l'image.
            data.FindProperty("m_bufferingTime").floatValue = 0f;
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        // --- Fichiers -------------------------------------------------------------------------------

        static string SoundPath(string name) => $"{Folder}/{name}.wav";

        /// <summary>Le fichier posé : celui du dossier Private, sinon celui du dépôt, sinon le son de remplacement.</summary>
        static string UsedPath(string name)
        {
            string path = $"{PrivateFolder}/{name}.wav";
            if (File.Exists(path)) return path;
            path = SoundPath(name);
            return File.Exists(path) ? path : SoundPath(Substitute(name));
        }

        /// <summary>Génère les WAV absents et les dossiers hors git (musique, sons privés) ; ne réécrit aucun fichier.</summary>
        public static void CreateMissingSounds()
        {
            Directory.CreateDirectory(MusicFolder);
            Directory.CreateDirectory(PrivateFolder);
            List<string> imported = Directory.GetFiles(PrivateFolder, "*.wav").Select(path => path.Replace('\\', '/')).ToList();
            foreach ((string name, Func<float[]> generate) in Sounds)
            {
                string path = SoundPath(name);
                if (File.Exists(path)) continue;
                WriteWav(path, generate());
                imported.Add(path);
            }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach (string path in imported)
            {
                var importer = (AudioImporter)AssetImporter.GetAtPath(path);
                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                if (settings.compressionFormat == AudioCompressionFormat.PCM && settings.loadType == AudioClipLoadType.DecompressOnLoad) continue;
                settings.loadType = AudioClipLoadType.DecompressOnLoad; // départ immédiat, à l'image près
                settings.compressionFormat = AudioCompressionFormat.PCM;
                importer.defaultSampleSettings = settings;
                importer.SaveAndReimport();
            }
        }

        static void WriteWav(string path, float[] samples)
        {
            const short channels = 1, bits = 16;
            const short blockAlign = channels * bits / 8;
            int size = samples.Length * blockAlign;
            using var writer = new BinaryWriter(File.Create(path));
            writer.Write("RIFF".ToCharArray());
            writer.Write(36 + size);
            writer.Write("WAVEfmt ".ToCharArray());
            writer.Write(16);
            writer.Write((short)1); // PCM
            writer.Write(channels);
            writer.Write(SampleRate);
            writer.Write(SampleRate * blockAlign);
            writer.Write(blockAlign);
            writer.Write(bits);
            writer.Write("data".ToCharArray());
            writer.Write(size);
            foreach (float sample in samples) writer.Write((short)Math.Round(Math.Clamp(sample, -1f, 1f) * short.MaxValue));
        }

        // --- Synthèse (graines fixes : mêmes fichiers à chaque génération) -----------------------------

        /// <summary>Vent : bruit filtré dont le souffle et la hauteur ondulent, sifflement ténu ; bouclable (8 s).</summary>
        static float[] GenerateWind()
        {
            const double length = 8d;
            var random = new Random(3);
            double low = 0d, body = 0d, rumble = 0d, y1 = 0d, y2 = 0d;
            return Loop(length, 1d, t =>
            {
                // Rafales : périodes entières sur la boucle.
                double gust = 0.55d + 0.25d * Math.Sin(TwoPi * 2d * t / length) + 0.2d * Math.Sin(TwoPi * 5d * t / length + 1.3d);
                double noise = Noise(random);
                double cutoff = 0.02d + 0.05d * gust;
                low += cutoff * (noise - low);
                body += cutoff * (low - body);
                rumble += 0.004d * (body - rumble);
                double whistle = Resonate(noise, 420d + 260d * gust, 45d, ref y1, ref y2);
                return ((body - rumble) * 5d + whistle * 0.35d * gust) * (0.35d + 0.65d * gust);
            }, 0.8f);
        }

        /// <summary>Compteur : claquements secs à intervalles aléatoires, par bouffées ; bouclable (4 s).</summary>
        static float[] GenerateGeiger()
        {
            const double length = 4d;
            var random = new Random(7);
            var data = Buffer(length);
            for (double time = 0d; time < length;)
            {
                double pitch = 2600d + 900d * random.NextDouble(), gain = 0.5d + 0.5d * random.NextDouble();
                int from = (int)(time * SampleRate), count = SampleRate / 100;
                for (int i = 0; i < count; i++)
                {
                    double t = (double)i / SampleRate;
                    data[(from + i) % data.Length] += (float)(gain * Math.Exp(-700d * t) * (Math.Sin(TwoPi * pitch * t) + 0.6d * Noise(random)));
                }
                double rate = 22d + 14d * Math.Sin(TwoPi * 2d * time / length); // claquements par seconde
                time += Math.Min(0.25d, -Math.Log(1d - random.NextDouble()) / rate);
            }
            return Normalize(data, 0.8f);
        }

        /// <summary>Coeur : « boum-boum » sourd à 60 battements par minute ; bouclable (1 s).</summary>
        static float[] GenerateHeartbeat()
        {
            var data = Buffer(1d);
            AddThump(data, 0d, 1d);
            AddThump(data, 0.27d, 0.7d);
            return Normalize(data, 0.95f);
        }

        static void AddThump(float[] data, double start, double gain)
        {
            const double length = 0.3d;
            int from = (int)(start * SampleRate);
            double phase = 0d;
            for (int i = 0; i < length * SampleRate; i++)
            {
                double t = (double)i / SampleRate;
                phase += TwoPi * (45d + 40d * Math.Exp(-25d * t)) / SampleRate;
                double envelope = Math.Min(1d, t / 0.006d) * Math.Exp(-14d * t) * Math.Min(1d, (length - t) / 0.05d);
                // Harmoniques : audible aussi sur de petits haut-parleurs.
                data[from + i] += (float)(gain * envelope * Math.Tanh(2d * Math.Sin(phase)));
            }
        }

        /// <summary>Drone : graves désaccordés qui battent, souffle sourd ; bouclable (8 s, périodes entières).</summary>
        static float[] GenerateDrone()
        {
            var random = new Random(13);
            (double frequency, double gain)[] partials =
            {
                (36d, 0.6d), (36.5d, 0.5d), (54.25d, 0.3d), (72d, 0.35d), (76.25d, 0.2d), (108.5d, 0.15d), (144.25d, 0.1d),
            };
            double low = 0d, lower = 0d;
            return Loop(8d, 0.5d, t =>
            {
                low += 0.03d * (Noise(random) - low);
                lower += 0.03d * (low - lower);
                double sum = lower * 3d;
                foreach ((double frequency, double gain) in partials) sum += gain * Math.Sin(TwoPi * frequency * t);
                return Math.Tanh(sum * (1d + 0.25d * Math.Sin(TwoPi * 0.25d * t)));
            }, 0.85f);
        }

        /// <summary>Coup de feu : claquement, corps grave, puis échos étouffés dans le vide (2 s).</summary>
        static float[] GenerateGunshot()
        {
            const double length = 2d;
            var random = new Random(23);
            double phase = 0d, low = 0d, tail = 0d;
            double[] dry = new double[(int)(length * SampleRate)];
            for (int i = 0; i < dry.Length; i++)
            {
                double t = (double)i / SampleRate, noise = Noise(random);
                low += 0.25d * (noise - low);
                tail += 0.04d * (noise - tail);
                phase += TwoPi * (45d + 110d * Math.Exp(-20d * t)) / SampleRate;
                dry[i] = Math.Tanh(1.8d * (noise * Math.Exp(-160d * t) + 1.7d * low * Math.Exp(-24d * t)
                    + Math.Sin(phase) * Math.Exp(-14d * t) + 1.4d * tail * Math.Exp(-4d * t)));
            }
            var data = new float[dry.Length];
            double echo = 0d;
            for (int i = 0; i < dry.Length; i++)
            {
                double back = Delayed(dry, i, 0.19d) * 0.35d + Delayed(dry, i, 0.43d) * 0.22d + Delayed(dry, i, 0.78d) * 0.12d;
                echo += 0.08d * (back - echo);
                data[i] = (float)((dry[i] + 2d * echo) * Math.Min(1d, (length - (double)i / SampleRate) / 0.4d));
            }
            return Normalize(data, 0.98f);
        }

        static double Delayed(double[] data, int index, double delay)
        {
            int from = index - (int)(delay * SampleRate);
            return from >= 0 ? data[from] : 0d;
        }

        /// <summary>Impact dans une planche : choc sec, coup sourd, éclats (0,6 s).</summary>
        static float[] GenerateImpact()
        {
            const double length = 0.6d;
            var random = new Random(29);
            double low = 0d, debris = 0d;
            return Render(length, t =>
            {
                double noise = Noise(random);
                low += 0.2d * (noise - low);
                if (t > 0.03d && random.NextDouble() < 0.0025d) debris = 1d;
                debris *= 0.992d;
                return (noise * Math.Exp(-220d * t) + 1.5d * low * Math.Exp(-40d * t)
                    + 0.9d * Math.Sin(TwoPi * 135d * t) * Math.Exp(-26d * t)
                    + 0.4d * Math.Sin(TwoPi * 410d * t) * Math.Exp(-45d * t)
                    + 0.25d * noise * debris * Math.Exp(-7d * t)) * Math.Min(1d, (length - t) / 0.1d);
            }, 0.9f);
        }

        /// <summary>
        /// Bois : rupture, grincement par saccades de plus en plus serrées, puis seconde rupture à 0,83 s, quand l'anneau de
        /// la pancarte du plan 6 lâche (1,3 s).
        /// </summary>
        static float[] GenerateWoodCrack()
        {
            const double release = 0.83d;
            var random = new Random(31);
            var data = Buffer(1.3d);
            AddSnap(data, random, 0d, 1d);
            AddSnap(data, random, 0.035d, 0.5d);
            for (double time = 0.12d; time < release - 0.03d;)
            {
                double u = time / release;
                AddSnap(data, random, time, 0.1d + 0.2d * u * random.NextDouble());
                time += (0.045d - 0.03d * u) * (0.6d + 0.8d * random.NextDouble());
            }
            AddSnap(data, random, release, 0.9d);
            AddSnap(data, random, release + 0.05d, 0.4d);
            AddSnap(data, random, release + 0.13d, 0.2d);
            return Normalize(data, 0.9f);
        }

        /// <summary>Fibre qui rompt : bruit très bref et résonances de planche.</summary>
        static void AddSnap(float[] data, Random random, double start, double gain)
        {
            double pitch = 380d + 260d * random.NextDouble();
            int from = (int)(start * SampleRate);
            int count = Math.Min((int)(0.16d * SampleRate), data.Length - from);
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / SampleRate;
                data[from + i] += (float)(gain * Math.Min(1d, (0.16d - t) / 0.02d)
                    * (0.9d * Noise(random) * Math.Exp(-130d * t)
                     + 0.5d * Math.Sin(TwoPi * pitch * t) * Math.Exp(-42d * t)
                     + 0.35d * Math.Sin(TwoPi * pitch * 2.63d * t) * Math.Exp(-75d * t)));
            }
        }

        // --- Outils ---------------------------------------------------------------------------------

        static float[] Buffer(double seconds) => new float[(int)Math.Round(seconds * SampleRate)];

        static double Noise(Random random) => random.NextDouble() * 2d - 1d;

        static float[] Render(double seconds, Func<double, double> sample, float peak)
        {
            var data = Buffer(seconds);
            for (int i = 0; i < data.Length; i++) data[i] = (float)sample((double)i / SampleRate);
            return Normalize(data, peak);
        }

        /// <summary>Comme Render, mais la suite du son est fondue dans son début, à puissance constante : boucle sans couture.</summary>
        static float[] Loop(double seconds, double overlap, Func<double, double> sample, float peak)
        {
            var data = Buffer(seconds);
            int blend = (int)(overlap * SampleRate);
            for (int i = 0; i < data.Length; i++) data[i] = (float)sample((double)i / SampleRate);
            for (int i = 0; i < blend; i++)
            {
                double w = (double)i / blend, next = sample(seconds + (double)i / SampleRate);
                data[i] = (float)(data[i] * Math.Sqrt(w) + next * Math.Sqrt(1d - w));
            }
            return Normalize(data, peak);
        }

        static float[] Normalize(float[] data, float peak)
        {
            float max = data.Max(Math.Abs);
            for (int i = 0; i < data.Length; i++) data[i] *= peak / max;
            return data;
        }

        /// <summary>Filtre résonant à deux pôles, gain proche de 1 à la fréquence centrale (Hz).</summary>
        static double Resonate(double input, double frequency, double bandwidth, ref double y1, ref double y2)
        {
            double r = Math.Exp(-Math.PI * bandwidth / SampleRate), w = TwoPi * frequency / SampleRate;
            double y = (1d - r) * 2d * Math.Sin(w) * input + 2d * r * Math.Cos(w) * y1 - r * r * y2;
            y2 = y1;
            y1 = y;
            return y;
        }
    }
}

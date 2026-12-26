using System;
using System.IO;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

namespace Harmont.Trailer.Editor
{
    /// <summary>
    /// Menu Record Trailer : lit en Play chaque scène Trailer_P0*.unity (hors P00) et l'enregistre dans Builds/Trailer/, son
    /// compris. L'enregistrement part à l'image où la Timeline démarre et compte exactement durée × 30 images.
    /// MP4 H.264, ou WebM VP8 si l'Éditeur n'a pas de H.264 (Linux) ; si l'encodeur échoue, le plan est rejoué en suite PNG + WAV.
    /// La file d'attente est dans SessionState : elle survit à l'entrée en Play, avec ou sans rechargement du domaine.
    /// </summary>
    [NoAutoStaticsCleanup] // état d'un Play, réinitialisé à la main par OnPlay
    public static class TrailerRecorder
    {
        const string MenuPath = "Tools/Harmont/Trailer/Record Trailer";
        const string OutputFolder = "Builds/Trailer";
        const string ScenePrefix = "Trailer_";
        const string TestShotPrefix = ScenePrefix + "P00";

        const string QueueKey = "Harmont.TrailerRecorder.Queue";
        const string PngKey = "Harmont.TrailerRecorder.Png";
        const string PreviousSceneKey = "Harmont.TrailerRecorder.PreviousScene";

        const int Width = 1920;
        const int Height = 1080;
        const int FrameRate = 30;
        const int WarmUpFrames = 5;       // la Game View prend sa nouvelle taille
        const double StartTimeout = 180d; // chargement du décor compris
        const float SilenceLevel = 0.001f; // -60 dB

        static TrailerShotLoader s_loader;
        static PlayableDirector s_director;
        static RecorderController s_controller;
        static int s_firstFrame, s_frameTotal;
        static double s_deadline;
        static DateTime s_startedAt;
        static float s_peak;
        static bool s_encoderFailed;
        static readonly float[] s_samples = new float[1024];

        static string[] Queue
        {
            get => SessionState.GetString(QueueKey, "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
            set => SessionState.SetString(QueueKey, string.Join("\n", value));
        }

        static bool UsePng
        {
            get => SessionState.GetBool(PngKey, false);
            set => SessionState.SetBool(PngKey, value);
        }

        static bool HasH264 => Application.platform != RuntimePlatform.LinuxEditor;

        [MenuItem(MenuPath)]
        public static void RecordAll()
        {
            string[] scenes = Directory.GetFiles(TrailerShotBuilder.SceneFolder, ScenePrefix + "P0*.unity")
                .Select(path => path.Replace('\\', '/'))
                .Where(path => !Path.GetFileName(path).StartsWith(TestShotPrefix, StringComparison.Ordinal))
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToArray();
            if (scenes.Length == 0)
            {
                Debug.LogError("[Harmont] Record Trailer : aucun plan (Tools/Harmont/Trailer/Build All).");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            SessionState.SetString(PreviousSceneKey, SceneManager.GetActiveScene().path);
            UsePng = false;
            Queue = scenes;
            PlayNext();
        }

        [MenuItem(MenuPath, true)]
        static bool NotPlaying() => !EditorApplication.isPlayingOrWillChangePlaymode;

        [InitializeOnLoadMethod]
        static void Register()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        static void PlayNext()
        {
            string[] queue = Queue;
            if (queue.Length == 0)
            {
                string previous = SessionState.GetString(PreviousSceneKey, "");
                if (File.Exists(previous)) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
                Debug.Log($"[Harmont] Record Trailer : terminé, clips dans {OutputFolder}.");
                return;
            }

            if (EditorUtility.audioMasterMute)
            {
                EditorUtility.audioMasterMute = false;
                Debug.LogWarning("[Harmont] Record Trailer : son de la Game View rétabli, il était coupé.");
            }
            EditorSceneManager.OpenScene(queue[0], OpenSceneMode.Single);
            PlayModeWindow.SetViewType(PlayModeWindow.PlayModeViewTypes.GameView);
            PlayModeWindow.SetCustomRenderingResolution(Width, Height, "Trailer");
            EditorApplication.EnterPlaymode();
        }

        /// <summary>Après les Awake et avant les Start : le chargeur est retenu, donc la Timeline ne peut pas partir sans nous.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void OnPlay()
        {
            Release();
            string[] queue = Queue;
            if (queue.Length == 0 || SceneManager.GetActiveScene().path != queue[0]) return;

            s_loader = UnityEngine.Object.FindAnyObjectByType<TrailerShotLoader>();
            s_director = s_loader != null ? s_loader.GetComponent<PlayableDirector>() : null;
            if (s_director == null)
            {
                Abort($"{queue[0]} n'a pas de TrailerShotLoader avec PlayableDirector.");
                return;
            }

            s_loader.enabled = false;
            s_director.played += OnDirectorPlayed;
            s_firstFrame = Time.frameCount + WarmUpFrames;
            s_deadline = EditorApplication.timeSinceStartup + StartTimeout;
            EditorApplication.update += Tick;
        }

        static void OnDirectorPlayed(PlayableDirector director)
        {
            if (s_controller != null) return;
            s_frameTotal = (int)Math.Round(director.duration * FrameRate);
            s_startedAt = DateTime.UtcNow;
            s_peak = 0f;
            s_encoderFailed = false;
            Application.logMessageReceived += OnLog;

            s_controller = new RecorderController(CreateSettings(ShotName(Queue[0]), s_frameTotal));
            s_controller.PrepareRecording();
            if (!s_controller.StartRecording()) s_encoderFailed = true;
        }

        static RecorderControllerSettings CreateSettings(string shot, int frames)
        {
            var settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
            settings.FrameRatePlayback = FrameRatePlayback.Constant;
            settings.FrameRate = FrameRate;
            settings.CapFrameRate = false;
            settings.SetRecordModeToFrameInterval(0, frames - 1);

            var image = new GameViewInputSettings { OutputWidth = Width, OutputHeight = Height };
            if (UsePng)
            {
                string folder = Path.GetFullPath($"{OutputFolder}/{shot}");
                var png = ScriptableObject.CreateInstance<ImageRecorderSettings>();
                png.name = shot + " PNG";
                png.OutputFormat = ImageRecorderSettings.ImageRecorderOutputFormat.PNG;
                png.imageInputSettings = image;
                png.OutputFile = $"{folder}/{shot}_{DefaultWildcard.Frame}";
                settings.AddRecorderSettings(png);

                var wav = ScriptableObject.CreateInstance<AudioRecorderSettings>();
                wav.name = shot + " WAV";
                wav.OutputFile = $"{folder}/{shot}";
                settings.AddRecorderSettings(wav);
                return settings;
            }

            var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
            movie.name = shot;
            movie.EncoderSettings = new CoreEncoderSettings
            {
                Codec = HasH264 ? CoreEncoderSettings.OutputCodec.MP4 : CoreEncoderSettings.OutputCodec.WEBM,
                EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High,
            };
            movie.ImageInputSettings = image;
            movie.CaptureAudio = true;
            movie.OutputFile = Path.GetFullPath($"{OutputFolder}/{shot}");
            settings.AddRecorderSettings(movie);
            return settings;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            if (s_controller == null)
            {
                if (s_loader != null && !s_loader.enabled && Time.frameCount >= s_firstFrame) s_loader.enabled = true;
                if (EditorApplication.timeSinceStartup > s_deadline) Abort($"{Queue[0]} n'a pas démarré en {StartTimeout:F0} s.");
                return;
            }

            if (!s_encoderFailed && s_controller.IsRecording())
            {
                for (int channel = 0; channel < 2; channel++)
                {
                    AudioListener.GetOutputData(s_samples, channel);
                    foreach (float sample in s_samples) s_peak = Mathf.Max(s_peak, Mathf.Abs(sample));
                }
                return;
            }
            FinishShot();
        }

        static void FinishShot()
        {
            string shot = ShotName(Queue[0]);
            s_controller.StopRecording(); // ferme le fichier s'il ne l'est pas déjà
            string file = OutputPath(shot);
            var info = new FileInfo(file);
            bool written = !s_encoderFailed && info.Exists && info.Length > 0 && info.LastWriteTimeUtc >= s_startedAt.AddSeconds(-2d);

            if (written)
            {
                Debug.Log($"[Harmont] Record Trailer {shot} : {s_frameTotal} images, {s_frameTotal / (float)FrameRate:F2} s, "
                    + $"pic audio {s_peak:F3}, {info.Length / 1024} Ko, {file}");
                if (s_peak < SilenceLevel) Debug.LogWarning($"[Harmont] Record Trailer {shot} : aucun son entendu.");
                UsePng = false;
                Queue = Queue.Skip(1).ToArray();
            }
            else if (!UsePng)
            {
                Debug.LogWarning($"[Harmont] Record Trailer {shot} : échec de l'encodeur vidéo, plan rejoué en suite PNG et WAV.");
                UsePng = true;
            }
            else
            {
                Abort($"{shot} : échec de la suite PNG.");
                return;
            }
            EditorApplication.update -= Tick;
            EditorApplication.ExitPlaymode();
        }

        static void Abort(string reason)
        {
            Debug.LogError($"[Harmont] Record Trailer : {reason}");
            Queue = Array.Empty<string>();
            EditorApplication.update -= Tick;
            EditorApplication.ExitPlaymode();
        }

        static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingPlayMode)
            {
                bool interrupted = Queue.Length > 0 && s_director != null && IsTicking();
                Release();
                if (!interrupted) return;
                Queue = Array.Empty<string>();
                Debug.LogWarning("[Harmont] Record Trailer : interrompu, le dernier clip est incomplet.");
            }
            else if (change == PlayModeStateChange.EnteredEditMode && SessionState.GetString(PreviousSceneKey, null) != null)
            {
                // Au prochain tour : l'Éditeur finit d'abord de rétablir la scène.
                EditorApplication.delayCall += () =>
                {
                    PlayNext();
                    if (Queue.Length == 0) SessionState.EraseString(PreviousSceneKey);
                };
            }
        }

        /// <summary>Tick est retiré à la fin normale d'un plan : encore présent, c'est l'utilisateur qui a quitté le Play.</summary>
        static bool IsTicking() =>
            EditorApplication.update != null && EditorApplication.update.GetInvocationList().Contains((EditorApplication.CallbackFunction)Tick);

        static void Release()
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            if (s_director != null) s_director.played -= OnDirectorPlayed;
            if (s_controller != null) s_controller.StopRecording();
            s_loader = null;
            s_director = null;
            s_controller = null;
        }

        /// <summary>Le Recorder ne signale un échec d'encodage en cours de route que par la Console.</summary>
        static void OnLog(string message, string stackTrace, LogType type)
        {
            if (type is LogType.Error or LogType.Exception
                && (message.Contains("Recorder") || message.Contains("Media Encoder") || stackTrace.Contains("UnityEditor.Recorder")))
                s_encoderFailed = true;
        }

        static string ShotName(string scenePath) => Path.GetFileNameWithoutExtension(scenePath).Substring(ScenePrefix.Length);

        static string OutputPath(string shot) =>
            UsePng ? $"{OutputFolder}/{shot}/{shot}.wav" : $"{OutputFolder}/{shot}.{(HasH264 ? "mp4" : "webm")}";
    }
}

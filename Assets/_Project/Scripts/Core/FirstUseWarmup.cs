using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Harmont.Audio;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Debug = UnityEngine.Debug;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Harmont.Core
{
    /// <summary>
    /// Paie au démarrage du jeu ce que la première utilisation coûte sinon en pleine partie, quand une cellule fournie
    /// s'éveille d'un bloc : compilation à la volée du code du jeu et des décalcomanies, ancienne interface d'Unity
    /// (préparée dès qu'un script a un OnGUI, même sans rien à dessiner), gestionnaire de décalcomanies et sons provisoires.
    /// Se crée seul dans un build, travaille par petites tranches puis disparaît.
    /// </summary>
    public sealed class FirstUseWarmup : MonoBehaviour
    {
        /// <summary>Temps pris au plus à chaque image, à une méthode ou un son près.</summary>
        const double BudgetMilliseconds = 2d;

        const BindingFlags Declared = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static
            | BindingFlags.Public | BindingFlags.NonPublic;

        bool _guiReady;

        /// <summary>Méthodes compilées.</summary>
        public int Prepared { get; private set; }

        /// <summary>Méthodes qui n'ont pas pu l'être : elles le seront à leur premier appel.</summary>
        public int Skipped { get; private set; }

        public bool IsDone { get; private set; }

#if !UNITY_EDITOR // dans l'éditeur, le code est déjà compilé d'un lancement à l'autre
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            var go = new GameObject(nameof(FirstUseWarmup));
            DontDestroyOnLoad(go);
            go.AddComponent<FirstUseWarmup>();
        }
#endif

        IEnumerator Start()
        {
            float start = Time.realtimeSinceStartup;
            var watch = Stopwatch.StartNew();
            foreach (PlaceholderSound sound in Enum.GetValues(typeof(PlaceholderSound)))
            {
                PlaceholderAudio.Get(sound);
                if (watch.Elapsed.TotalMilliseconds < BudgetMilliseconds) continue;
                yield return null;
                watch.Restart();
            }
            foreach (MethodBase method in Methods())
            {
                Prepare(method);
                if (watch.Elapsed.TotalMilliseconds < BudgetMilliseconds) continue;
                yield return null;
                watch.Restart();
            }
            // Une décalcomanie transparente, hors du monde : le gestionnaire du rendu garde ensuite ce qu'il a préparé.
            var decal = new GameObject("Decal").AddComponent<DecalProjector>();
            decal.transform.SetParent(transform);
            decal.transform.position = Vector3.down * 10000f;
            decal.fadeFactor = 0f;
            while (!_guiReady) yield return null;
            IsDone = true;
            Debug.Log($"[Harmont] Préchauffage : {Prepared} méthodes, {Skipped} ignorées, "
                + $"{Time.realtimeSinceStartup - start:0.0} s.");
            if (Application.isPlaying) Destroy(gameObject);
        }

        /// <summary>Vide : sa présence suffit à faire préparer l'ancienne interface.</summary>
        void OnGUI()
        {
            if (Event.current.type == EventType.Repaint) _guiReady = true;
        }

        static IEnumerable<MethodBase> Methods()
        {
            foreach (Type type in typeof(FirstUseWarmup).Assembly.GetTypes())
                foreach (MethodBase method in MethodsOf(type)) yield return method;
            foreach (Type type in typeof(DecalProjector).Assembly.GetTypes())
                if (type.FullName.Contains("Decal"))
                    foreach (MethodBase method in MethodsOf(type)) yield return method;
        }

        static IEnumerable<MethodBase> MethodsOf(Type type)
        {
            if (type.ContainsGenericParameters || type.IsInterface) yield break;
            foreach (MethodInfo method in type.GetMethods(Declared)) yield return method;
            foreach (ConstructorInfo constructor in type.GetConstructors(Declared))
                if (!constructor.IsStatic) yield return constructor;
        }

        void Prepare(MethodBase method)
        {
            if (method.IsAbstract || method.ContainsGenericParameters || method.GetMethodBody() == null) return;
            try
            {
                method.MethodHandle.GetFunctionPointer(); // compile sans appeler
                Prepared++;
            }
            catch (Exception)
            {
                Skipped++;
            }
        }
    }
}

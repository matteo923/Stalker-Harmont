using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Harmont.Core
{
    /// <summary>
    /// Bus d'événements global typé. Les événements sont des structs ; les abonnés reçoivent l'instance publiée.
    /// Vidé à chaque entrée en Play (SubsystemRegistration) pour supporter le Domain Reload désactivé.
    /// </summary>
    [NoAutoStaticsCleanup] // réinitialisé à la main par ResetOnLoad
    public static class EventBus
    {
        private static readonly Dictionary<Type, Delegate> Handlers = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnLoad() => Clear();

        public static void Subscribe<T>(Action<T> handler) where T : struct
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            Handlers.TryGetValue(typeof(T), out var existing);
            Handlers[typeof(T)] = Delegate.Combine(existing, handler);
        }

        public static void Unsubscribe<T>(Action<T> handler) where T : struct
        {
            if (handler == null || !Handlers.TryGetValue(typeof(T), out var existing)) return;
            var remaining = Delegate.Remove(existing, handler);
            if (remaining == null) Handlers.Remove(typeof(T));
            else Handlers[typeof(T)] = remaining;
        }

        /// <summary>Appelle chaque abonné ; une exception d'un abonné est journalisée sans bloquer les suivants.</summary>
        public static void Publish<T>(T evt) where T : struct
        {
            if (!Handlers.TryGetValue(typeof(T), out var existing)) return;
            foreach (var d in existing.GetInvocationList())
            {
                try { ((Action<T>)d).Invoke(evt); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        /// <summary>Retire tous les abonnés (tests, réinitialisation).</summary>
        public static void Clear() => Handlers.Clear();
    }
}

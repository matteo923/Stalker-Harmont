using System.Collections.Generic;
using Harmont.Core;
using Harmont.Places;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.UI;

namespace Harmont.Trailer
{
    /// <summary>
    /// Exécute les <see cref="TrailerEventMarker"/> du plan ; à placer sur l'objet du PlayableDirector.
    /// Le Director n'est pas en UnscaledGameTime : ce mode suit l'horloge réelle et ignore Time.captureFramerate, donc la
    /// Timeline se décalerait des images enregistrées. Il reste en GameTime, à la vitesse 1 / timeScale : exact en
    /// capture comme en lecture normale. Seul ce composant doit donc changer timeScale pendant un plan.
    /// </summary>
    public sealed class TrailerEventReceiver : MonoBehaviour, INotificationReceiver
    {
        const float MinTimeScale = 0.01f; // à 0, le Director en GameTime n'avancerait plus

        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] PlayableDirector director;
        [Tooltip("Voile noir plein écran des Fade.")]
        [SerializeField] Graphic veil;
        [Tooltip("Source des Shake ; les caméras Cinemachine du plan portent un CinemachineImpulseListener.")]
        [SerializeField] CinemachineImpulseSource impulseSource;

        readonly List<LightCut> _cuts = new List<LightCut>();
        float _fixedDeltaTime, _shakeDuration;
        double _slowEnd = double.PositiveInfinity;
        bool _fading;
        float _fadeFrom, _fadeTo, _fadeDuration;
        double _fadeStart;

        void Awake()
        {
            if (director == null || veil == null || impulseSource == null)
            {
                Debug.LogError("[TrailerEventReceiver] Références manquantes.", this);
                enabled = false;
                return;
            }
            _fixedDeltaTime = Time.fixedDeltaTime;
            _shakeDuration = impulseSource.ImpulseDefinition.ImpulseDuration;
            director.timeUpdateMode = DirectorUpdateMode.GameTime;
            SetVeil(0f);
            director.stopped += OnDirectorStopped;
        }

        void OnDestroy()
        {
            if (director == null) return;
            director.stopped -= OnDirectorStopped;
            if (_fixedDeltaTime > 0f) Restore();
        }

        public void OnNotify(Playable origin, INotification notification, object context)
        {
            if (!enabled || notification is not TrailerEventMarker marker) return;
            switch (marker.Type)
            {
                case TrailerEventType.SlowMo:
                    SetTimeScale(Mathf.Max(MinTimeScale, marker.Value));
                    _slowEnd = End(marker);
                    break;
                case TrailerEventType.Fade:
                    _fading = true;
                    _fadeFrom = veil.color.a;
                    _fadeTo = Mathf.Clamp01(marker.Value);
                    _fadeStart = marker.time;
                    _fadeDuration = marker.Duration;
                    if (_fadeDuration <= 0f) SetVeil(_fadeTo); // immédiat : un autre Fade peut suivre dans la même image
                    break;
                case TrailerEventType.Shake: Shake(marker); break;
                case TrailerEventType.Lights: CutLights(marker); break;
                case TrailerEventType.Action: CallAction(marker); break;
            }
        }

        /// <summary>Après le Director : son temps est celui de l'image en cours.</summary>
        void LateUpdate()
        {
            double time = director.time;
            if (time >= _slowEnd) EndSlowMo();
            for (int i = _cuts.Count - 1; i >= 0; i--)
            {
                if (time < _cuts[i].End) continue;
                _cuts[i].Restore();
                _cuts.RemoveAt(i);
            }

            if (!_fading) return;
            float t = _fadeDuration > 0f ? Mathf.Clamp01((float)(time - _fadeStart) / _fadeDuration) : 1f;
            SetVeil(Mathf.Lerp(_fadeFrom, _fadeTo, t));
            _fading = t < 1f;
        }

        /// <summary>Fin d'un effet, comptée depuis le marqueur et non depuis l'image qui le déclenche.</summary>
        static double End(TrailerEventMarker marker) =>
            marker.Duration > 0f ? marker.time + marker.Duration : double.PositiveInfinity;

        void OnDirectorStopped(PlayableDirector _) => Restore();

        void Restore()
        {
            EndSlowMo();
            foreach (LightCut cut in _cuts) cut.Restore();
            _cuts.Clear();
            _fading = false;
            SetVeil(0f); // l'image est déjà noire, caméra du plan éteinte
        }

        void EndSlowMo()
        {
            _slowEnd = double.PositiveInfinity;
            SetTimeScale(1f);
        }

        /// <summary>timeScale et vitesse prennent effet ensemble à l'image suivante. La physique garde sa cadence à l'écran.</summary>
        void SetTimeScale(float scale)
        {
            Time.timeScale = scale;
            Time.fixedDeltaTime = _fixedDeltaTime * scale;
            PlayableGraph graph = director.playableGraph;
            if (graph.IsValid() && graph.GetRootPlayableCount() > 0) graph.GetRootPlayable(0).SetSpeed(1d / scale);
        }

        void SetVeil(float alpha)
        {
            if (veil == null) return; // sortie du Play : le voile peut être détruit avant ce composant
            veil.color = new Color(0f, 0f, 0f, alpha);
            veil.enabled = alpha > 0f;
        }

        /// <summary>Cinemachine compte en temps ralenti : la durée est convertie pour rester celle du plan.</summary>
        void Shake(TrailerEventMarker marker)
        {
            float duration = marker.Duration > 0f ? marker.Duration : _shakeDuration;
            impulseSource.ImpulseDefinition.ImpulseDuration = duration * Time.timeScale;
            impulseSource.GenerateImpulseWithForce(marker.Value);
        }

        void CutLights(TrailerEventMarker marker)
        {
            if (!TryFind(marker, out GameObject group)) return;
            LightCut current = _cuts.Find(cut => cut.Group == group);
            if (current != null) current.End = End(marker); // déjà éteint : prolongé
            else _cuts.Add(new LightCut(group, End(marker)));
        }

        void CallAction(TrailerEventMarker marker)
        {
            if (!TryFind(marker, out GameObject found)) return;
            ITrailerAction[] actions = found.GetComponents<ITrailerAction>();
            if (actions.Length == 0)
                Debug.LogError($"[TrailerEventReceiver] Aucun ITrailerAction sur « {marker.Target} » ({marker.time:F2} s).", found);
            foreach (ITrailerAction action in actions) action.Trigger(marker.Argument);
        }

        /// <summary>Cherche dans toutes les scènes chargées : le décor est en additif.</summary>
        bool TryFind(TrailerEventMarker marker, out GameObject found)
        {
            found = string.IsNullOrEmpty(marker.Target) ? null : GameObject.Find(marker.Target);
            if (found != null) return true;
            Debug.LogError($"[TrailerEventReceiver] {marker.Type} à {marker.time:F2} s : objet « {marker.Target} » introuvable ou inactif.", this);
            return false;
        }

        /// <summary>
        /// Groupe éteint : lumières, vacillements, néons et émission des ampoules. Seul ce qui était allumé est rallumé.
        /// Un LightFlicker laissé actif réécrirait l'émission à chaque image ; un NeonSign éteint retire ses tubes.
        /// </summary>
        sealed class LightCut
        {
            public readonly GameObject Group;
            public double End;

            readonly List<Behaviour> _off = new List<Behaviour>();
            readonly List<(Renderer renderer, MaterialPropertyBlock block)> _bulbs = new List<(Renderer, MaterialPropertyBlock)>();

            public LightCut(GameObject group, double end)
            {
                Group = group;
                End = end;
                foreach (LightFlicker flicker in group.GetComponentsInChildren<LightFlicker>()) TurnOff(flicker);
                foreach (NeonSign neon in group.GetComponentsInChildren<NeonSign>()) TurnOff(neon);
                foreach (Light light in group.GetComponentsInChildren<Light>()) TurnOff(light);
                foreach (Renderer renderer in group.GetComponentsInChildren<Renderer>())
                {
                    if (!IsEmissive(renderer)) continue;
                    var before = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(before);
                    _bulbs.Add((renderer, before));

                    var dark = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(dark);
                    dark.SetColor(EmissionColorId, Color.black);
                    renderer.SetPropertyBlock(dark);
                }
            }

            public void Restore()
            {
                foreach ((Renderer renderer, MaterialPropertyBlock block) in _bulbs)
                    if (renderer != null) renderer.SetPropertyBlock(block.isEmpty ? null : block);
                foreach (Behaviour behaviour in _off)
                    if (behaviour != null) behaviour.enabled = true;
            }

            void TurnOff(Behaviour behaviour)
            {
                if (!behaviour.enabled) return;
                behaviour.enabled = false;
                _off.Add(behaviour);
            }

            static bool IsEmissive(Renderer renderer)
            {
                foreach (Material material in renderer.sharedMaterials)
                    if (material != null && material.HasProperty(EmissionColorId)
                        && material.GetColor(EmissionColorId).maxColorComponent > 0f) return true;
                return false;
            }
        }
    }
}

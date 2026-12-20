using System.Collections.Generic;
using Harmont.Core;
using Harmont.Items;
using UnityEngine;

namespace Harmont.Visitors
{
    /// <summary>
    /// Effets d'un Visiteur sur le monde, en état Passive ou Observing (<see cref="VisitorAI.State"/>) :
    /// il ferme la porte ouverte la plus proche à moins de <see cref="VisitorConfig.doorCloseRadius"/>,
    /// puis attend <see cref="VisitorConfig.doorCloseCooldown"/> avant d'en fermer une autre ;
    /// les lampadaires (<see cref="LightFlicker"/>) à moins de <see cref="VisitorConfig.lampFlickerRadius"/>
    /// faiblissent et vacillent, et reviennent à leur éclat en <see cref="VisitorConfig.lampFadeTime"/>
    /// quand il s'éloigne, change d'état ou disparaît.
    /// Le vacillement multiplie, en LateUpdate, l'intensité que LightFlicker vient d'écrire (lumières et
    /// émission de l'ampoule) : rien ne s'accumule et rien n'est à restaurer.
    /// Réglages lus dans le <see cref="VisitorConfig"/> du <see cref="VisitorAI"/>.
    /// </summary>
    [RequireComponent(typeof(VisitorAI))]
    [DisallowMultipleComponent]
    public sealed class VisitorWorldTrigger : MonoBehaviour
    {
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        sealed class Lamp
        {
            public LightFlicker flicker;
            public Light[] lights;
            public Renderer[] renderers;
            public float noiseRow;
            public float strength;
            public bool inRange;
        }

        readonly Collider[] _overlap = new Collider[32];
        readonly List<Lamp> _lamps = new();
        MaterialPropertyBlock _block;

        VisitorAI _ai;
        float _nextScan;
        float _cooldownEnd;

        /// <summary>Dernière porte fermée par ce Visiteur (vide si aucune).</summary>
        public Door LastClosedDoor { get; private set; }

        /// <summary>Vrai tant que le temps de recharge des portes court.</summary>
        public bool OnCooldown => Time.time < _cooldownEnd;

        /// <summary>Nombre de lampadaires qu'il fait vaciller en ce moment (vacillement en cours ou qui s'éteint).</summary>
        public int AffectedLampCount => _lamps.Count;

        /// <summary>Force du vacillement imposé à ce lampadaire, de 0 (aucun) à 1 (plein).</summary>
        public float LampStrength(LightFlicker flicker)
        {
            foreach (Lamp lamp in _lamps)
                if (lamp.flicker == flicker) return lamp.strength;
            return 0f;
        }

        void Awake() => _ai = GetComponent<VisitorAI>();

        void OnDisable() => _lamps.Clear(); // LightFlicker réécrit l'intensité à son prochain Update.

        void Update()
        {
            VisitorConfig config = _ai.Config;
            if (config == null || Time.time < _nextScan) return;
            _nextScan = Time.time + config.worldScanInterval;

            bool active = _ai.State == VisitorState.Passive || _ai.State == VisitorState.Observing;
            ScanLamps(active ? config.lampFlickerRadius : 0f);

            if (!active || OnCooldown) return;
            Door door = FindNearestOpenDoor(config.doorCloseRadius);
            if (door == null) return;
            door.Close();
            LastClosedDoor = door;
            _cooldownEnd = Time.time + config.doorCloseCooldown;
        }

        void LateUpdate()
        {
            VisitorConfig config = _ai.Config;
            if (config == null || _lamps.Count == 0) return;

            float step = Time.deltaTime / config.lampFadeTime;
            for (int i = _lamps.Count - 1; i >= 0; i--)
            {
                Lamp lamp = _lamps[i];
                if (lamp.flicker == null) { _lamps.RemoveAt(i); continue; }
                lamp.strength = Mathf.MoveTowards(lamp.strength, lamp.inRange ? 1f : 0f, step);
                if (lamp.strength <= 0f && !lamp.inRange) { _lamps.RemoveAt(i); continue; }
                // LightFlicker inactif : il ne réécrit plus l'intensité, la multiplier l'accumulerait.
                if (lamp.flicker.isActiveAndEnabled) Dim(lamp, config);
            }
        }

        /// <summary>Marque les lampadaires dans le rayon (0 = aucun) ; les autres s'apaisent puis sont oubliés.</summary>
        void ScanLamps(float radius)
        {
            foreach (Lamp lamp in _lamps) lamp.inRange = false;
            if (radius <= 0f) return;

            Vector3 origin = transform.position;
            int count = Physics.OverlapSphereNonAlloc(origin, radius, _overlap, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                LightFlicker flicker = _overlap[i].GetComponentInParent<LightFlicker>();
                if (flicker == null || !flicker.isActiveAndEnabled) continue;
                Lamp lamp = FindLamp(flicker);
                if (lamp == null)
                {
                    lamp = new Lamp
                    {
                        flicker = flicker,
                        lights = flicker.GetComponentsInChildren<Light>(true),
                        renderers = flicker.GetComponentsInChildren<Renderer>(true),
                        noiseRow = (LightFlicker.CombineSeed(0, flicker.transform.position) & 0xFFFF) * 0.01f + 7.3f,
                    };
                    _lamps.Add(lamp);
                }
                lamp.inRange = true;
            }
        }

        Lamp FindLamp(LightFlicker flicker)
        {
            foreach (Lamp lamp in _lamps)
                if (lamp.flicker == flicker) return lamp;
            return null;
        }

        /// <summary>Baisse l'éclat du lampadaire par un bruit rapide penché vers le faible, mêlé selon la force.</summary>
        void Dim(Lamp lamp, VisitorConfig config)
        {
            float raw = Mathf.PerlinNoise(Time.time * config.lampFlickerSpeed + lamp.noiseRow, lamp.noiseRow);
            float n = Mathf.Clamp01((raw - 0.5f) * 2.5f + 0.5f); // Perlin reste près de 0,5 : étiré pour des creux nets
            float weak = Mathf.Lerp(config.lampDimFactor, 1f, n * n);
            float factor = Mathf.Lerp(1f, weak, lamp.strength);

            foreach (Light light in lamp.lights)
                if (light != null) light.intensity *= factor;

            _block ??= new MaterialPropertyBlock();
            foreach (Renderer renderer in lamp.renderers)
            {
                if (renderer == null || !renderer.HasPropertyBlock()) continue;
                renderer.GetPropertyBlock(_block);
                if (!_block.HasColor(EmissionColorId)) continue;
                _block.SetColor(EmissionColorId, _block.GetColor(EmissionColorId) * factor);
                renderer.SetPropertyBlock(_block);
            }
        }

        /// <summary>Porte ouverte dont un collider est le plus proche, dans le rayon donné.</summary>
        Door FindNearestOpenDoor(float radius)
        {
            Vector3 origin = transform.position;
            int count = Physics.OverlapSphereNonAlloc(origin, radius, _overlap, ~0, QueryTriggerInteraction.Collide);
            Door best = null;
            float bestSq = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                Door door = _overlap[i].GetComponentInParent<Door>();
                if (door == null || !door.isActiveAndEnabled || !door.IsOpen) continue;
                float sq = (_overlap[i].ClosestPoint(origin) - origin).sqrMagnitude;
                if (sq >= bestSq) continue;
                best = door;
                bestSq = sq;
            }
            return best;
        }
    }
}

using System;
using UnityEngine;

namespace Harmont.Trailer
{
    /// <summary>
    /// Chaîne d'un plan, tendue entre un point fixe hors champ et un repère mobile. Immobile jusqu'à
    /// <see cref="Release"/>, puis simulée à pas fixe en temps de jeu (Verlet, sans moteur physique) : même mouvement à
    /// chaque lecture, SlowMo compris.
    /// </summary>
    public sealed class TrailerChain : MonoBehaviour
    {
        const double Step = 1d / 600d;          // s de jeu
        const int Iterations = 24;              // longueur des maillons tenue

        [Tooltip("Maillons, du haut vers le bas ; maillage le long de Y, centré.")]
        [SerializeField] Transform[] links = Array.Empty<Transform>();
        [Tooltip("Distance entre deux maillons (m).")]
        [SerializeField, Min(0.001f)] float pitch = 0.05f;
        [Tooltip("Point où s'accroche le dernier maillon.")]
        [SerializeField] Transform lowerAnchor;
        [SerializeField, Min(0f)] float damping = 0.9f;

        Vector3[] _nodes, _previous;
        Vector3 _anchor;
        double _time;
        bool _simulated, _topHeld = true, _bottomHeld = true;

        void Awake()
        {
            if (lowerAnchor == null || links.Length == 0)
            {
                Debug.LogError("[TrailerChain] Références manquantes.", this);
                enabled = false;
                return;
            }
            _nodes = new Vector3[links.Length + 1];
            _anchor = lowerAnchor.position;
            for (int i = 0; i < _nodes.Length; i++) _nodes[i] = _anchor + Vector3.up * (pitch * (links.Length - i));
            _previous = (Vector3[])_nodes.Clone();
            Place();
        }

        /// <summary>Lâche le haut ou le bas ; la vitesse (m/s) est donnée au bout libre et décroît jusqu'à l'autre.</summary>
        public void Release(bool top, Vector3 velocity)
        {
            if (!enabled) return;
            Simulate();
            if (top) _topHeld = false;
            else _bottomHeld = false;
            for (int i = 0; i < _nodes.Length; i++)
            {
                float weight = (float)i / links.Length;
                _previous[i] -= velocity * ((top ? 1f - weight : weight) * (float)Step);
            }
        }

        /// <summary>Commence la simulation, les deux bouts encore tenus.</summary>
        public void Simulate()
        {
            if (_simulated || !enabled) return;
            _simulated = true;
            _time = Time.timeAsDouble;
        }

        /// <summary>À appeler une fois le repère à sa place dans l'image en cours.</summary>
        public void Advance()
        {
            if (!_simulated) return;
            Vector3 from = _anchor, to = lowerAnchor.position;
            int steps = (int)((Time.timeAsDouble - _time) / Step);
            if (steps <= 0) return;
            _time += steps * Step;
            float keep = Mathf.Exp(-damping * (float)Step);
            Vector3 fall = Physics.gravity * (float)(Step * Step);
            for (int step = 1; step <= steps; step++)
            {
                for (int i = _topHeld ? 1 : 0; i < _nodes.Length; i++)
                {
                    Vector3 node = _nodes[i];
                    _nodes[i] = node + (node - _previous[i]) * keep + fall;
                    _previous[i] = node;
                }
                if (_bottomHeld) _nodes[^1] = Vector3.Lerp(from, to, (float)step / steps);
                for (int n = 0; n < Iterations; n++) Constrain();
            }
            _anchor = to;
            Place();
        }

        /// <summary>Un maillon tire mais ne pousse pas : la chaîne peut se replier.</summary>
        void Constrain()
        {
            for (int i = 0; i < links.Length; i++)
            {
                Vector3 gap = _nodes[i + 1] - _nodes[i];
                float length = gap.magnitude;
                if (length <= pitch) continue;
                bool firstHeld = i == 0 && _topHeld, secondHeld = i == links.Length - 1 && _bottomHeld;
                if (firstHeld && secondHeld) continue;
                Vector3 excess = gap * ((length - pitch) / length);
                if (firstHeld) _nodes[i + 1] -= excess;
                else if (secondHeld) _nodes[i] += excess;
                else
                {
                    _nodes[i] += excess * 0.5f;
                    _nodes[i + 1] -= excess * 0.5f;
                }
            }
        }

        /// <summary>Un maillon sur deux est tourné d'un quart de tour.</summary>
        void Place()
        {
            for (int i = 0; i < links.Length; i++)
            {
                Vector3 up = _nodes[i] - _nodes[i + 1];
                Quaternion along = up.sqrMagnitude > 1e-8f ? Quaternion.FromToRotation(Vector3.up, up) : links[i].rotation;
                float roll = (links.Length - 1 - i) % 2 == 0 ? 90f : 0f; // le dernier est en travers de l'anneau
                links[i].SetPositionAndRotation((_nodes[i] + _nodes[i + 1]) * 0.5f, along * Quaternion.Euler(0f, roll, 0f));
            }
        }
    }
}

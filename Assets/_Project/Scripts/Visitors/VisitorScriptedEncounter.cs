using System;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using UnityEngine;

namespace Harmont.Visitors
{
    /// <summary>
    /// Rencontre scriptée, jouée une seule fois : quand le joueur vivant entre dans la zone (collider trigger de cet
    /// objet), un Visiteur se forme au premier point, suit le trajet à <see cref="VisitorConfig.passiveSpeed"/>, ferme
    /// au passage une grille (<see cref="Door"/>, facultative), puis se dissipe au dernier point.
    /// Son <see cref="VisitorAI"/> reste éteinte : ni attaque, ni réaction au joueur, aux balles ou à la morale.
    /// Le déclencheur est détruit dès qu'il a servi. Comme il porte un <see cref="UniqueId"/>, le
    /// <see cref="WorldState"/> le compte parmi les objets pris : il ne revient ni au retour dans la scène, ni au
    /// chargement d'une sauvegarde faite ensuite, même si le joueur est parti avant la fin.
    /// Une variante facultative (<see cref="SetAlternative"/>) couvre un autre passage : jouer l'une retire l'autre.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VisitorScriptedEncounter : MonoBehaviour
    {
        [Tooltip("Prefab du Visiteur (Visitor_Entity).")]
        [SerializeField] GameObject visitorPrefab;

        [Tooltip("Trajet, points au sol suivis en ligne droite : apparition au premier, dissipation au dernier.")]
        [SerializeField] Transform[] path = Array.Empty<Transform>();

        [Header("Action (facultative)")]
        [Tooltip("Grille ou porte que le Visiteur ferme (vide = aucune).")]
        [SerializeField] Door gate;
        [Tooltip("Indice du point du trajet où il la ferme (0 = dès l'apparition).")]
        [SerializeField, Min(0)] int gatePoint;
        [Tooltip("Angle où la grille attend, ouverte et coincée, que le Visiteur la ferme ; elle reste ensuite coincée "
            + "(degrés, le signe donne le côté ; 0 = grille laissée telle quelle).")]
        [SerializeField, Range(-170f, 170f)] float gateOpenAngle;

        [Header("Variante (facultative)")]
        [Tooltip("Même rencontre sur un autre passage : la première jouée retire l'autre (à régler dans les deux sens).")]
        [SerializeField] VisitorScriptedEncounter alternative;

        bool _played;

        /// <summary>Configure la rencontre (scripts de construction, tests).</summary>
        public void Setup(GameObject prefab, Transform[] points, Door gateToClose = null, int gatePointIndex = 0,
            float gateAngle = 0f)
        {
            visitorPrefab = prefab;
            path = points ?? Array.Empty<Transform>();
            gate = gateToClose;
            gatePoint = gatePointIndex;
            gateOpenAngle = gateAngle;
        }

        /// <summary>Lie deux variantes d'une même rencontre : une seule des deux se joue.</summary>
        public void SetAlternative(VisitorScriptedEncounter other) => alternative = other;

        void Start()
        {
            string problem = FindProblem();
            if (problem != null) Debug.LogError($"[Visitors] VisitorScriptedEncounter {name} : {problem}.", this);

            // Rencontre déjà jouée : le WorldState a retiré le déclencheur avant ce Start, la grille garde son état.
            if (gate != null && gateOpenAngle != 0f) gate.RestoreState(new DoorState(true, true, gateOpenAngle));
        }

        /// <summary>Défaut de réglage, ou null si la rencontre peut se jouer.</summary>
        public string FindProblem()
        {
            if (!TryGetComponent(out UniqueId identity) || string.IsNullOrEmpty(identity.Id))
                return "aucun UniqueId, la rencontre se rejouerait";
            if (visitorPrefab == null || !visitorPrefab.TryGetComponent(out VisitorAI ai) || ai.Config == null)
                return "aucun prefab de Visiteur muni d'un VisitorAI et de son VisitorConfig";
            if (path.Length < 2) return "trajet de moins de deux points";
            foreach (Transform point in path)
                if (point == null) return "point vide dans le trajet";
            if (gate != null && gatePoint >= path.Length) return "point de fermeture de la grille hors du trajet";
            foreach (Collider zone in GetComponents<Collider>())
                if (zone.isTrigger) return null;
            return "aucun collider trigger pour la zone";
        }

        // Stay et non Enter : le joueur peut arriver dans la scène déjà dans la zone.
        void OnTriggerStay(Collider other)
        {
            if (_played || !isActiveAndEnabled) return;
            var health = other.GetComponentInParent<PlayerHealth>();
            if (health == null || health.IsDead || FindProblem() != null) return;
            Play();
        }

        void Play()
        {
            _played = true;

            // Copiés : les points sont souvent des enfants du déclencheur, détruits avec lui.
            var points = new Vector3[path.Length];
            for (int i = 0; i < points.Length; i++) points[i] = path[i].position;

            GameObject visitor = Instantiate(visitorPrefab, points[0], Walker.Heading(points[1] - points[0], Quaternion.identity));
            visitor.name = $"Visitor_{name}";
            visitor.AddComponent<Walker>().Begin(points, gate, gatePoint);

            if (alternative != null)
            {
                alternative._played = true; // les deux zones peuvent être touchées dans la même image
                Destroy(alternative.gameObject);
            }
            Destroy(gameObject);
        }

        /// <summary>Mène le Visiteur créé le long du trajet ; vit sur lui, donc au-delà du déclencheur.</summary>
        sealed class Walker : MonoBehaviour
        {
            VisitorConfig _config;
            ParticleSystem _particles;
            Vector3[] _points;
            Door _gate;
            int _gatePoint;
            int _next = 1;
            float _dissipateEnd;

            public void Begin(Vector3[] points, Door gate, int gatePoint)
            {
                _points = points;
                _gate = gate;
                _gatePoint = gatePoint;

                var ai = GetComponent<VisitorAI>();
                ai.enabled = false; // déjà le cas dans le prefab ; son Start ne doit jamais choisir un comportement
                _config = ai.Config;

                // Le nuage se forme sur place plutôt que d'apparaître déjà dense.
                _particles = GetComponent<ParticleSystem>();
                _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ParticleSystem.MainModule main = _particles.main;
                main.prewarm = false;
                _particles.Play(true);

                Reach(0);
            }

            void Update()
            {
                if (_next >= _points.Length)
                {
                    if (_particles.particleCount == 0 || Time.time >= _dissipateEnd) Destroy(gameObject);
                    return;
                }

                Vector3 target = _points[_next];
                transform.rotation = Quaternion.RotateTowards(transform.rotation,
                    Heading(target - transform.position, transform.rotation), _config.passiveAngularSpeed * Time.deltaTime);
                transform.position = Vector3.MoveTowards(transform.position, target, _config.passiveSpeed * Time.deltaTime);
                if (transform.position == target) Reach(_next++);
            }

            void Reach(int point)
            {
                if (point == _gatePoint && _gate != null) _gate.Close();
                if (point < _points.Length - 1) return;
                _particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                _dissipateEnd = Time.time + _config.dissipateTimeout;
            }

            /// <summary>Cap au sol vers cette direction, ou <paramref name="fallback"/> si elle est verticale ou nulle.</summary>
            public static Quaternion Heading(Vector3 direction, Quaternion fallback)
            {
                direction.y = 0f;
                return direction.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(direction, Vector3.up) : fallback;
            }
        }
    }
}

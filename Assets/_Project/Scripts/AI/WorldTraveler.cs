using Harmont.World;
using UnityEngine;
using UnityEngine.AI;

namespace Harmont.AI
{
    /// <summary>
    /// Fait aller et venir un PNJ entre deux points du monde ouvert, par étapes assez courtes pour rester dans les cellules
    /// chargées. Quand son sol n'est pas là, il s'arrête et son agent est coupé ; il repart au retour de la cellule.
    /// À poser agent et NPCLocomotion désactivés : aucune cellule n'est là au départ de la scène.
    /// </summary>
    [RequireComponent(typeof(NPCLocomotion))]
    public sealed class WorldTraveler : MonoBehaviour
    {
        const float StageLength = 60f;
        /// <summary>Distance (m) à l'étape sous laquelle la suivante est demandée, sans marquer d'arrêt.</summary>
        const float StageMargin = 5f;
        const float GroundSearch = 5f;
        const float RetryInterval = 0.5f;

        [Tooltip("Extrémités du trajet, en mètres monde ; la hauteur est prise sur la NavMesh.")]
        [SerializeField] Vector3 from, to;
        [SerializeField] NPCGait gait = NPCGait.Run;

        CellStreamer _streamer;
        NPCLocomotion _locomotion;
        NavMeshAgent _agent;
        Vector3 _stage;
        bool _back;
        float _nextTry;

        void Awake()
        {
            _locomotion = GetComponent<NPCLocomotion>();
            _agent = GetComponent<NavMeshAgent>();
        }

        void Update()
        {
            if (_streamer == null && (_streamer = FindAnyObjectByType<CellStreamer>()) == null) return;
            bool ground = _streamer.IsLoaded(WorldGrid.CellAt(transform.position));
            if (ground != _agent.enabled) SetActive(ground);
            if (!ground || _locomotion.IsMoving && Flat(_stage - transform.position) > StageMargin) return;
            if (Time.time < _nextTry) return;
            _nextTry = Time.time + RetryInterval;

            Vector3 end = _back ? from : to;
            if (Flat(end - transform.position) < StageMargin)
            {
                _back = !_back;
                end = _back ? from : to;
            }
            Vector3 next = Vector3.MoveTowards(transform.position, new Vector3(end.x, transform.position.y, end.z), StageLength);
            if (!_streamer.IsLoaded(WorldGrid.CellAt(next))) return;
            if (!NavMesh.SamplePosition(next, out NavMeshHit hit, GroundSearch, _agent.areaMask)) return;
            if (_locomotion.MoveTo(hit.position, gait)) _stage = hit.position;
        }

        void SetActive(bool active)
        {
            if (active && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, GroundSearch, _agent.areaMask))
                transform.position = hit.position;
            // La locomotion s'appuie sur l'agent : la dernière allumée, la première éteinte.
            if (!active) _locomotion.enabled = false;
            _agent.enabled = active;
            if (active) _locomotion.enabled = true;
        }

        static float Flat(Vector3 offset) => new Vector2(offset.x, offset.z).magnitude;
    }
}

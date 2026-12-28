using System.Collections;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Player;
using Harmont.Save;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Harmont.World
{
    /// <summary>
    /// Lien entre la sauvegarde et le <see cref="CellStreamer"/>, à poser à côté de lui. À l'écriture, note la cellule du
    /// joueur ; au chargement, la fait venir en premier, puis ses voisines, et ne pose le joueur qu'ensuite :
    /// le brouillard cache tout au-delà des voisines (<see cref="WorldViewConfig"/>), rien n'apparaît donc à vue.
    /// L'état des cellules passe par le <see cref="WorldState"/>, relu avant la scène.
    /// Sert aussi au <see cref="CheckpointSystem"/> : il lui signale les cellules qui arrivent et fait revenir celle du
    /// point de contrôle avant une reprise.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CellStreamer))]
    public sealed class WorldSaveBridge : MonoBehaviour
    {
        CellStreamer _streamer;
        CheckpointSystem _checkpoints;
        readonly List<Vector2Int> _neighbours = new();

        void Awake()
        {
            _streamer = GetComponent<CellStreamer>();
            _streamer.CellLoaded += OnCellLoaded;
        }

        void OnDestroy()
        {
            if (_streamer != null) _streamer.CellLoaded -= OnCellLoaded;
        }

        void OnCellLoaded(Vector2Int cell)
        {
            if (_checkpoints == null) _checkpoints = FindAnyObjectByType<CheckpointSystem>();
            if (_checkpoints != null) _checkpoints.Include(SceneManager.GetSceneByName(WorldGrid.SceneNameOf(cell)));
        }

        /// <summary>Vrai si le sol de cette position ou une cellule voisine doit encore être chargé.</summary>
        internal bool IsMissing(Vector3 position) => IsMissing(WorldGrid.CellAt(position));

        bool IsMissing(Vector2Int cell)
        {
            if (!_streamer.isActiveAndEnabled) return false;
            if (_streamer.IsPending(cell)) return true;
            WorldGrid.GetNeighbours(cell, _neighbours);
            foreach (Vector2Int neighbour in _neighbours)
                if (_streamer.IsPending(neighbour)) return true;
            return false;
        }

        /// <summary>
        /// Fait venir cette cellule avant les autres et l'attend, voisines comprises. Elle reste au centre du chargement jusqu'à
        /// <see cref="FollowPlayer"/>, à appeler une fois le joueur posé.
        /// </summary>
        internal IEnumerator Bring(Vector2Int cell)
        {
            _streamer.Focus = cell;
            return Wait();

            IEnumerator Wait()
            {
                while (this != null && IsMissing(cell)) yield return null;
            }
        }

        /// <summary>Le chargement suit de nouveau le joueur.</summary>
        internal void FollowPlayer() => _streamer.Focus = null;

        /// <summary>Note la cellule du joueur, d'après sa position déjà relevée.</summary>
        internal void Write(SaveData data)
        {
            data.openWorld = true;
            data.cell = WorldGrid.CellAt(data.position);
        }

        /// <summary>
        /// Immobilise aussitôt le joueur et demande la cellule sauvegardée. La suite, à dérouler sous le voile, attend
        /// cette cellule et ses voisines puis pose le joueur. Une cellule sans scène ou hors du monde n'est pas attendue.
        /// </summary>
        internal IEnumerator Arrive(SaveData data, PlayerHealth player)
        {
            Vector2Int cell = data.openWorld ? data.cell : WorldGrid.CellAt(data.position);
            IEnumerator arrival = Bring(cell);
            // Éteint, il ne tombe pas et ne déclenche aucune zone du point de départ de la scène.
            var controller = player.GetComponent<CharacterController>();
            bool wasEnabled = controller != null && controller.enabled;
            if (wasEnabled) controller.enabled = false;
            return Finish();

            IEnumerator Finish()
            {
                while (arrival.MoveNext()) yield return arrival.Current;
                if (player == null) yield break;

                SpawnPoint.Place(player.transform, data.position, data.rotation);
                if (wasEnabled) controller.enabled = true;
                if (this != null) FollowPlayer();

                // Son Start a enregistré le point de départ de la scène : une reprise y ramènerait le joueur.
                var checkpoints = FindAnyObjectByType<CheckpointSystem>();
                if (checkpoints == null) yield break;
                checkpoints.Forget();
                checkpoints.SaveStart();
            }
        }
    }
}

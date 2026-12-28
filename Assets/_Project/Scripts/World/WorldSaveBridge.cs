using System.Collections;
using Harmont.Core;
using Harmont.Player;
using Harmont.Save;
using UnityEngine;

namespace Harmont.World
{
    /// <summary>
    /// Lien entre la sauvegarde et le <see cref="CellStreamer"/>, à poser à côté de lui. À l'écriture, note la cellule du
    /// joueur ; au chargement, la fait venir en premier et ne pose le joueur qu'une fois son sol en place.
    /// L'état des cellules passe par le <see cref="WorldState"/>, relu avant la scène.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CellStreamer))]
    public sealed class WorldSaveBridge : MonoBehaviour
    {
        /// <summary>Note la cellule du joueur, d'après sa position déjà relevée.</summary>
        internal void Write(SaveData data)
        {
            data.openWorld = true;
            data.cell = WorldGrid.CellAt(data.position);
        }

        /// <summary>
        /// Immobilise aussitôt le joueur et demande la cellule sauvegardée. La suite, à dérouler sous le voile, attend
        /// cette cellule puis pose le joueur. Une cellule sans scène ou hors du monde n'est pas attendue.
        /// </summary>
        internal IEnumerator Arrive(SaveData data, PlayerHealth player)
        {
            var streamer = GetComponent<CellStreamer>();
            Vector2Int cell = data.openWorld ? data.cell : WorldGrid.CellAt(data.position);
            streamer.Focus = cell;
            // Éteint, il ne tombe pas et ne déclenche aucune zone du point de départ de la scène.
            var controller = player.GetComponent<CharacterController>();
            bool wasEnabled = controller != null && controller.enabled;
            if (wasEnabled) controller.enabled = false;
            return Finish();

            IEnumerator Finish()
            {
                while (streamer != null && streamer.isActiveAndEnabled && streamer.IsPending(cell)) yield return null;
                if (player == null) yield break;

                SpawnPoint.Place(player.transform, data.position, data.rotation);
                if (wasEnabled) controller.enabled = true;
                if (streamer != null) streamer.Focus = null;

                // Son Start a enregistré le point de départ de la scène : une reprise y ramènerait le joueur.
                var checkpoints = FindAnyObjectByType<CheckpointSystem>();
                if (checkpoints == null) yield break;
                checkpoints.Forget();
                checkpoints.SaveStart();
            }
        }
    }
}

using Harmont.Morale;
using UnityEngine;

namespace Harmont.Dialogue
{
    /// <summary>
    /// Client du bar dont l'accueil dépend de la morale du joueur : haute, rumeurs utiles ; moyenne, banalités ; basse,
    /// méfiance ou silence hostile. Donne au <see cref="DialogueNPC"/> du même objet un dialogue par état moral,
    /// choisi à chaque abord. Sans MoralManager : banalités. Dialogue absent : rien à dire dans cet état.
    /// </summary>
    [RequireComponent(typeof(DialogueNPC))]
    public sealed class BarPatronNPC : MonoBehaviour
    {
        [Tooltip("Morale haute : rumeurs utiles.")]
        [SerializeField] DialogueData highMoral;
        [Tooltip("Morale moyenne : banalités.")]
        [SerializeField] DialogueData mediumMoral;
        [Tooltip("Morale basse : méfiance ou silence hostile.")]
        [SerializeField] DialogueData lowMoral;

        /// <summary>Configure les trois dialogues (scripts de construction, tests).</summary>
        public void Setup(DialogueData high, DialogueData medium, DialogueData low)
        {
            highMoral = high;
            mediumMoral = medium;
            lowMoral = low;
            Apply();
        }

        void Awake() => Apply();

        void Apply() => GetComponent<DialogueNPC>().Setup(
            Option(highMoral, Moral(MoralState.High)),
            Option(lowMoral, Moral(MoralState.Low)),
            Option(mediumMoral, Moral(MoralState.High, negate: true), Moral(MoralState.Low, negate: true)));

        static DialogueOption Option(DialogueData dialogue, params DialogueCondition[] conditions) =>
            new DialogueOption { dialogue = dialogue, conditions = conditions };

        static DialogueCondition Moral(MoralState state, bool negate = false) =>
            new DialogueCondition { type = DialogueConditionType.MoralState, moralState = state, negate = negate };
    }
}

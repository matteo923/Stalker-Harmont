using Harmont.Items;
using Harmont.Player;
using UnityEngine;

namespace Harmont.Core
{
    /// <summary>
    /// Sortie (trigger) : à la première entrée du joueur vivant, affiche le temps écoulé depuis le chargement
    /// (pauses exclues), le nombre de boulons lancés (<see cref="BoltThrower.Thrown"/>) et les PV restants.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public sealed class LevelExit : MonoBehaviour
    {
        [Tooltip("Cherché dans la scène s'il est vide.")]
        [SerializeField] PlayerHealth health;
        [Tooltip("Cherché dans la scène s'il est vide.")]
        [SerializeField] BoltThrower thrower;
        [SerializeField] string title = "Sortie atteinte";
        [Tooltip("{0} = minutes, {1} = secondes, {2} = boulons lancés, {3} = PV, {4} = PV max.")]
        [SerializeField, TextArea] string resultFormat = "Temps : {0}:{1:00}\nBoulons utilisés : {2}\nPV : {3:0} / {4:0}";
        [SerializeField, Min(8)] int fontSize = 28;

        int _thrown;
        GUIStyle _style;

        public bool IsReached { get; private set; }
        public float ElapsedTime { get; private set; }
        public int BoltsUsed => _thrown;
        public float HealthAtExit { get; private set; }

        void Reset() => GetComponent<Collider>().isTrigger = true;

        void Awake()
        {
            GetComponent<Collider>().isTrigger = true;
            if (health == null) health = FindAnyObjectByType<PlayerHealth>();
            if (thrower == null) thrower = FindAnyObjectByType<BoltThrower>();
        }

        void OnEnable()
        {
            if (thrower != null) thrower.Thrown += OnThrown;
        }

        void OnDisable()
        {
            if (thrower != null) thrower.Thrown -= OnThrown;
        }

        void OnThrown(BoltProjectile bolt, float speed)
        {
            if (!IsReached) _thrown++;
        }

        void OnTriggerEnter(Collider other)
        {
            if (IsReached) return;
            var body = other.GetComponentInParent<PlayerHealth>();
            if (body == null || body.IsDead || (health != null && body != health)) return;

            IsReached = true;
            ElapsedTime = Time.timeSinceLevelLoad;
            HealthAtExit = body.Current;
            health = body;
        }

        void OnGUI()
        {
            if (!IsReached) return;
            _style ??= new GUIStyle(GUI.skin.box)
            {
                fontSize = fontSize,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true
            };

            int seconds = Mathf.FloorToInt(ElapsedTime);
            string text = title + "\n\n" + string.Format(resultFormat, seconds / 60, seconds % 60, _thrown,
                HealthAtExit, health != null ? health.Max : HealthAtExit);
            float w = fontSize * 16f, h = fontSize * 9f;
            GUI.Box(new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h), text, _style);
        }
    }
}

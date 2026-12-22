using Harmont.Combat;
using UnityEngine;

namespace Harmont.Player
{
    /// <summary>
    /// Échange de chargeur visible pendant le clip de rechargement (WeaponData.MagazineChange) : la main gauche saisit le
    /// chargeur, le sort de l'arme, le range dans une poche du ceinturon, en prend un plein dans la poche voisine et
    /// l'engage, puis est rendue au clip pour l'armement. Un seul modèle sert aux deux chargeurs : il disparaît dans la
    /// poche et en ressort. Appelé par WeaponAimRig ; rechargement interrompu : le chargeur revient dans l'arme.
    /// </summary>
    public sealed class MagazineSwap : MonoBehaviour
    {
        /// <summary>Où est le chargeur affiché.</summary>
        public enum Stage { InWeapon, OldInHand, InPouch, NewInHand }

        [SerializeField] Animator animator;
        [Header("Poches (repère du personnage, depuis le bassin)")]
        [SerializeField, Tooltip("Poignet gauche quand le chargeur vide entre dans sa poche, en mètres.")]
        Vector3 stowPosition = new Vector3(-0.2f, 0.09f, 0.08f);
        [SerializeField, Tooltip("Poignet gauche quand il saisit le chargeur plein, en mètres.")]
        Vector3 takePosition = new Vector3(-0.12f, 0.1f, 0.15f);
        [SerializeField, Tooltip("Orientation de la main à la poche (avant = doigts, haut = pouce), en degrés.")]
        Vector3 pouchEuler = new Vector3(65f, 20f, 0f);
        [SerializeField, Min(0.01f), Tooltip("Durée d'entrée et de sortie du chargeur dans une poche, en secondes.")]
        float pouchTime = 0.1f;

        Transform _hips, _magazine;
        Vector3 _homePosition;
        Quaternion _homeRotation;
        Vector3 _homeScale;

        /// <summary>Étape courante de l'échange.</summary>
        public Stage Current { get; private set; }

        void Awake()
        {
            if (animator != null) _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            if (_hips != null) return;
            Debug.LogError("[MagazineSwap] Références manquantes (Tools/Harmont/Build Player).", this);
            enabled = false;
        }

        void OnDisable() => Restore();

        /// <summary>Remet le chargeur dans l'arme.</summary>
        public void Restore()
        {
            Current = Stage.InWeapon;
            if (_magazine == null) return;
            _magazine.SetLocalPositionAndRotation(_homePosition, _homeRotation);
            _magazine.localScale = _homeScale;
            _magazine = null;
        }

        /// <summary>
        /// Place le chargeur à l'instant <paramref name="time"/> du clip et donne la pose voulue du poignet gauche
        /// (rotation : avant = doigts, haut = pouce) et son poids. Faux : la main suit le clip.
        /// </summary>
        public bool Apply(Transform magazine, in MagazineChange change, float time, out Vector3 wrist,
            out Quaternion handRotation, out float weight)
        {
            wrist = default;
            handRotation = Quaternion.identity;
            weight = 0f;
            if (!isActiveAndEnabled || magazine == null || !change.IsValid || time >= change.released)
            {
                Restore();
                return false;
            }
            if (_magazine != magazine)
            {
                Restore();
                _magazine = magazine;
                _homePosition = magazine.localPosition;
                _homeRotation = magazine.localRotation;
                _homeScale = magazine.localScale;
            }

            Transform gun = magazine.parent;
            Quaternion grip = Quaternion.Euler(change.handEuler);
            Quaternion body = transform.rotation;
            Quaternion pouchHand = body * Quaternion.Euler(pouchEuler);
            // Poses du chargeur (monde) : dans l'arme, sorti, à chaque poche.
            var home = new Pose(gun.TransformPoint(_homePosition), gun.rotation * _homeRotation);
            var pulled = new Pose(gun.TransformPoint(_homePosition + change.pullOffset),
                gun.rotation * Quaternion.Euler(change.pullEuler) * _homeRotation);
            Pose stow = Held(_hips.position + body * stowPosition, pouchHand, change.handPosition, grip);
            Pose take = Held(_hips.position + body * takePosition, pouchHand, change.handPosition, grip);

            Pose pose;
            float visible = 1f;
            if (time < change.pulled)
            {
                Current = time < change.grab ? Stage.InWeapon : Stage.OldInHand;
                pose = Blend(home, pulled, change.grab, change.pulled, time);
            }
            else if (time < change.stowed)
            {
                Current = Stage.OldInHand;
                pose = Blend(pulled, stow, change.pulled, change.stowed, time);
                visible = Mathf.Clamp01((change.stowed - time) / pouchTime);
            }
            else if (time < change.taken)
            {
                Current = Stage.InPouch;
                pose = Blend(stow, take, change.stowed, change.taken, time);
                visible = 0f;
            }
            else if (time < change.presented)
            {
                Current = Stage.NewInHand;
                pose = Blend(take, pulled, change.taken, change.presented, time);
                visible = Mathf.Clamp01((time - change.taken) / pouchTime);
            }
            else
            {
                Current = time < change.seated ? Stage.NewInHand : Stage.InWeapon;
                pose = Blend(pulled, home, change.presented, change.seated, time);
            }

            magazine.SetPositionAndRotation(pose.position, pose.rotation);
            magazine.localScale = _homeScale * visible; // origine au point tenu : il rentre dans la main, donc la poche
            wrist = pose.position + pose.rotation * change.handPosition;
            handRotation = pose.rotation * grip;
            weight = Mathf.SmoothStep(0f, 1f, time / change.grab)
                * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(change.seated, change.released, time)));
            return true;
        }

        /// <summary>
        /// Bras trop court pour la pose voulue : le chargeur tenu suit la main (<paramref name="offset"/> : poignet obtenu
        /// moins poignet voulu, monde). Sans effet quand il est dans l'arme ou dans la poche.
        /// </summary>
        public void FollowHand(Vector3 offset)
        {
            if (_magazine != null && Current is (Stage.OldInHand or Stage.NewInHand)) _magazine.position += offset;
        }

        /// <summary>Pose du chargeur tenu par une main placée en <paramref name="wrist"/>.</summary>
        static Pose Held(Vector3 wrist, Quaternion hand, Vector3 handPosition, Quaternion grip)
        {
            Quaternion rotation = hand * Quaternion.Inverse(grip);
            return new Pose(wrist - rotation * handPosition, rotation);
        }

        static Pose Blend(in Pose a, in Pose b, float from, float to, float time)
        {
            float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, time));
            return new Pose(Vector3.Lerp(a.position, b.position, t), Quaternion.Slerp(a.rotation, b.rotation, t));
        }
    }
}

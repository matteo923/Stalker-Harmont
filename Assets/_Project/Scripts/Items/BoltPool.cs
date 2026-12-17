using System.Collections.Generic;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Pool de boulons : au plus <see cref="BoltConfig.maxActive"/> actifs, le plus ancien est recyclé au-delà.
    /// Modèle provisoire : petit cylindre généré à la demande.
    /// </summary>
    public class BoltPool : MonoBehaviour
    {
        [SerializeField] BoltConfig config;

        readonly LinkedList<BoltProjectile> active = new();
        readonly Stack<BoltProjectile> inactive = new();
        PhysicsMaterial material;
        int created;

        public BoltConfig Config => config;
        public int ActiveCount => active.Count;

        void OnDestroy()
        {
            if (material != null) Destroy(material);
        }

        /// <summary>Lance un boulon ; recycle le plus ancien si le maximum d'actifs est atteint.</summary>
        public BoltProjectile Launch(Vector3 position, Quaternion rotation, Vector3 velocity, Vector3 angularVelocity = default)
        {
            if (config == null)
            {
                Debug.LogError("[Harmont] BoltPool : BoltConfig manquant.", this);
                return null;
            }

            BoltProjectile bolt;
            if (active.Count >= config.maxActive)
            {
                bolt = active.First.Value;
                active.RemoveFirst();
            }
            else
            {
                bolt = inactive.Count > 0 ? inactive.Pop() : Create();
            }

            active.AddLast(bolt);
            bolt.Launch(position, rotation, velocity, angularVelocity);
            return bolt;
        }

        /// <summary>Désactive le boulon et le remet en réserve.</summary>
        public void Release(BoltProjectile bolt)
        {
            if (bolt == null || !active.Remove(bolt)) return;
            bolt.gameObject.SetActive(false);
            inactive.Push(bolt);
        }

        BoltProjectile Create()
        {
            if (material == null)
            {
                material = new PhysicsMaterial("Bolt")
                {
                    bounciness = config.bounciness,
                    dynamicFriction = config.dynamicFriction,
                    staticFriction = config.staticFriction,
                    bounceCombine = PhysicsMaterialCombine.Maximum,
                };
            }

            // Cylindre primitif : 2 m de haut, 1 m de diamètre ; collider capsule conservé.
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.SetActive(false);
            go.name = $"Bolt_{created++:00}";
            go.transform.SetParent(transform, false);
            go.transform.localScale = new Vector3(config.radius * 2f, config.length * 0.5f, config.radius * 2f);
            int layer = LayerMask.NameToLayer(config.layerName);
            if (layer >= 0) go.layer = layer;
            else Debug.LogWarning($"[Harmont] BoltPool : layer {config.layerName} introuvable.", this);

            go.AddComponent<Rigidbody>();
            var bolt = go.AddComponent<BoltProjectile>();
            bolt.Configure(config, this, material);
            go.AddComponent<BoltImpact>().Configure(config);
            return bolt;
        }

#if UNITY_EDITOR
        // Menu de test : lance un boulon depuis la caméra principale (Play seulement).
        const string TestMenu = "Tools/Harmont/Test Bolt/Launch";

        [UnityEditor.MenuItem(TestMenu)]
        static void TestLaunch()
        {
            var pool = FindAnyObjectByType<BoltPool>();
            var cam = Camera.main;
            if (pool == null || pool.config == null || cam == null)
            {
                Debug.LogError("[Harmont] Test Bolt : BoltPool configuré et caméra principale requis.");
                return;
            }

            var cfg = pool.config;
            Transform t = cam.transform;
            Vector3 dir = Quaternion.AngleAxis(-cfg.testLaunchPitch, t.right) * t.forward;
            Vector3 start = t.position + t.forward * 0.5f;
            pool.Launch(start, Quaternion.LookRotation(dir) * Quaternion.Euler(90f, 0f, 0f),
                dir * cfg.testLaunchSpeed, Random.insideUnitSphere * cfg.testSpin);
        }

        [UnityEditor.MenuItem(TestMenu, true)]
        static bool ValidateTestLaunch() => Application.isPlaying;
#endif
    }
}

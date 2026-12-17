using Harmont.Audio;
using Harmont.Core;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Chocs d'un boulon : tintement 3D dont le volume et la hauteur suivent la vitesse d'impact,
    /// limité par un seuil de vitesse et un délai minimal (pas de rafale quand il roule ou rebondit vite) ;
    /// publie <see cref="NoiseEmitted"/> au premier choc de chaque lancer.
    /// Le rebond vient du PhysicsMaterial du pool (<see cref="BoltConfig.bounciness"/>).
    /// </summary>
    [RequireComponent(typeof(BoltProjectile))]
    public class BoltImpact : MonoBehaviour
    {
        BoltConfig config;
        BoltProjectile projectile;
        AudioSource source;
        float lastSoundTime = float.NegativeInfinity;
        float noisyLaunchTime = float.NaN;

        /// <summary>Nombre de sons joués depuis le dernier lancer (tests et débogage).</summary>
        public int SoundsThisThrow { get; private set; }

        /// <summary>Appelé par le pool à la création : prépare la source audio 3D.</summary>
        public void Configure(BoltConfig boltConfig)
        {
            config = boltConfig;
            projectile = GetComponent<BoltProjectile>();
            if (!TryGetComponent(out source)) source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = config.impactAudioMinDistance;
            source.maxDistance = config.impactAudioMaxDistance;
            source.clip = PlaceholderAudio.Get(PlaceholderSound.MetalImpact);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (config == null) return;

            // Nouveau lancer (y compris un boulon recyclé sans désactivation) : compteurs remis à zéro.
            bool firstHit = projectile.LaunchTime != noisyLaunchTime;
            if (firstHit)
            {
                noisyLaunchTime = projectile.LaunchTime;
                SoundsThisThrow = 0;
            }

            Vector3 point = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
            if (firstHit)
                EventBus.Publish(new NoiseEmitted(point, config.impactNoiseRadius));

            float speed = collision.relativeVelocity.magnitude;
            if (speed < config.impactMinSpeed) return;
            if (Time.time - lastSoundTime < config.impactSoundCooldown) return;

            float t = Mathf.InverseLerp(config.impactMinSpeed, config.impactFullSpeed, speed);
            source.volume = Mathf.Lerp(config.impactVolume.x, config.impactVolume.y, t);
            source.pitch = Mathf.Lerp(config.impactPitch.x, config.impactPitch.y, t)
                           * Random.Range(1f - config.impactPitchJitter, 1f + config.impactPitchJitter);
            source.Stop();
            source.Play();
            lastSoundTime = Time.time;
            SoundsThisThrow++;
        }

        void OnDisable()
        {
            if (source != null) source.Stop();
        }
    }
}

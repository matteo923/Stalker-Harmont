using UnityEngine;

namespace Harmont.Visitors
{
    /// <summary>
    /// Réglages du comportement d'un Visiteur (<see cref="VisitorAI"/>). État passif : il traverse
    /// le champ de vision au loin, perpendiculairement au regard, sans jamais approcher, puis se dissipe.
    /// État observation : il guette caché à distance, hors champ si possible ; un bruit le fait apparaître
    /// au loin, immobile, fixant le joueur.
    /// </summary>
    [CreateAssetMenu(fileName = "VisitorConfig", menuName = "Harmont/Visitors/Visitor Config")]
    public sealed class VisitorConfig : ScriptableObject
    {
        [Header("Passif : choix de la traversée")]
        [Tooltip("Distance minimale (m) entre l'observateur et le milieu de la traversée.")]
        [Min(1f)] public float passiveDistanceMin = 22f;
        [Tooltip("Distance maximale (m) entre l'observateur et le milieu de la traversée.")]
        [Min(1f)] public float passiveDistanceMax = 35f;
        [Tooltip("Écart angulaire maximal (°) du milieu de la traversée par rapport à l'axe du regard.")]
        [Range(0f, 60f)] public float passiveViewAngle = 20f;
        [Tooltip("Demi-longueur (m) de la traversée, de part et d'autre de son milieu.")]
        [Min(1f)] public float passiveHalfLength = 10f;
        [Tooltip("Le chemin entier doit rester au moins à cette distance (m, au sol) de l'observateur.")]
        [Min(0f)] public float passiveMinViewerDistance = 16f;
        [Tooltip("Rapport maximal longueur du chemin / ligne droite (évite les détours qui rapprocheraient).")]
        [Min(1f)] public float passiveMaxPathStretch = 1.4f;
        [Tooltip("Nombre de tirages pour trouver une traversée valide.")]
        [Min(1)] public int passivePlanAttempts = 32;

        [Header("Passif : marche")]
        [Tooltip("Vitesse de marche (m/s) : lente, presque une dérive.")]
        [Min(0.1f)] public float passiveSpeed = 1.1f;
        [Tooltip("Vitesse de rotation de l'agent (°/s).")]
        [Min(1f)] public float passiveAngularSpeed = 90f;
        [Tooltip("Accélération de l'agent (m/s²).")]
        [Min(0.1f)] public float passiveAcceleration = 1.5f;
        [Tooltip("Si l'observateur s'approche à moins de cette distance (m, au sol), le Visiteur se dissipe aussitôt.")]
        [Min(0f)] public float passiveRetreatDistance = 9f;

        [Header("Observation : guet")]
        [Tooltip("Distance minimale (m, au sol) entre l'observateur et le point de guet.")]
        [Min(1f)] public float observeDistanceMin = 24f;
        [Tooltip("Distance maximale (m, au sol) entre l'observateur et le point de guet.")]
        [Min(1f)] public float observeDistanceMax = 38f;
        [Tooltip("Demi-angle (°) du champ de l'observateur : le guet se tient hors de ce cône si possible.")]
        [Range(10f, 90f)] public float observeFieldHalfAngle = 55f;
        [Tooltip("Intervalle (s) entre deux vérifications du point de guet pendant qu'il est caché.")]
        [Min(0.1f)] public float observeRepositionInterval = 1f;
        [Tooltip("Nombre de tirages pour trouver un point de guet.")]
        [Min(1)] public int observePlanAttempts = 24;

        [Header("Observation : apparition")]
        [Tooltip("Portée (m) à laquelle il entend un bruit, au minimum ; un bruit plus fort porte jusqu'à son propre rayon.")]
        [Min(0f)] public float observeHearingRange = 45f;
        [Tooltip("Demi-angle (°) autour du regard où il apparaît après un bruit, pour être aperçu au loin.")]
        [Range(0f, 60f)] public float observeAppearViewAngle = 30f;
        [Tooltip("Durée (s) pendant laquelle il se tient immobile et fixe le joueur.")]
        [Min(0.5f)] public float observeStareDuration = 6f;
        [Tooltip("Délai (s) après une apparition avant qu'un nouveau bruit le fasse reparaître.")]
        [Min(0f)] public float observeCooldown = 4f;
        [Tooltip("Vitesse de rotation (°/s) quand il se tourne vers le joueur.")]
        [Min(1f)] public float observeTurnSpeed = 120f;
        [Tooltip("Si l'observateur s'approche à moins de cette distance (m, au sol), il s'efface aussitôt.")]
        [Min(0f)] public float observeRetreatDistance = 12f;

        [Header("Observation : coup de feu")]
        [Tooltip("Vitesse (m/s) à laquelle, après un coup de feu, il va à pied observer la scène de loin.")]
        [Min(0.1f)] public float investigateSpeed = 1.6f;

        [Header("Agressif : poursuite")]
        [Tooltip("Vitesse de poursuite (m/s) : plus vite que la marche du joueur, moins vite que sa course.")]
        [Min(0.1f)] public float chaseSpeed = 1.8f;
        [Tooltip("Vitesse de rotation de l'agent en poursuite (°/s).")]
        [Min(1f)] public float chaseAngularSpeed = 360f;
        [Tooltip("Accélération de l'agent en poursuite (m/s²).")]
        [Min(0.1f)] public float chaseAcceleration = 4f;
        [Tooltip("Durée (s) sans voir le joueur au bout de laquelle il est semé et se dissipe.")]
        [Min(0.1f)] public float chaseLoseSightTime = 8f;
        [Tooltip("Au-delà de cette distance (m), il ne voit plus le joueur, même à découvert.")]
        [Min(1f)] public float chaseSightRange = 30f;
        [Tooltip("Hauteur (m) de son regard au-dessus de sa position.")]
        [Min(0f)] public float chaseEyeHeight = 1.6f;
        [Tooltip("Hauteur (m) visée sur le joueur pour savoir s'il le voit.")]
        [Min(0f)] public float chaseTargetHeight = 1.2f;
        [Tooltip("Couches qui bloquent sa vue (le joueur doit en faire partie pour être vu).")]
        public LayerMask chaseSightMask = ~0;
        [Tooltip("Distance minimale (m, au sol) au joueur du point où il se forme pour la poursuite.")]
        [Min(1f)] public float chaseSpawnDistanceMin = 14f;
        [Tooltip("Distance maximale (m, au sol) au joueur du point où il se forme pour la poursuite.")]
        [Min(1f)] public float chaseSpawnDistanceMax = 20f;
        [Tooltip("Distance (m, au sol) à laquelle il a rattrapé le joueur et s'arrête contre lui.")]
        [Min(0.1f)] public float chaseCatchDistance = 1.2f;
        [Tooltip("Intervalle (s) entre deux recalculs du chemin vers le joueur.")]
        [Min(0.02f)] public float chaseRepathInterval = 0.2f;

        [Header("Agressif : contact")]
        [Tooltip("Au contact, la vitesse du joueur baisse de ce pourcentage (40 = 60 % de sa vitesse).")]
        [Range(0f, 100f)] public float contactSlowPercent = 40f;
        [Tooltip("Dégâts (PV/s, type Void) infligés au joueur tant qu'il est au contact.")]
        [Min(0f)] public float contactDamagePerSecond = 8f;
        [Tooltip("Fréquence de coupure (Hz) du filtre passe-bas posé sur l'auditeur au plus fort du contact (son assourdi).")]
        [Range(10f, 22000f)] public float contactMuffleCutoff = 700f;
        [Tooltip("Durée (s) pour que le son s'assourdisse au contact.")]
        [Min(0.01f)] public float contactMuffleFadeIn = 0.4f;
        [Tooltip("Durée (s) pour que le son revienne une fois dégagé.")]
        [Min(0.01f)] public float contactMuffleFadeOut = 1.2f;

        [Header("Agressif : barrage")]
        [Tooltip("Intervalle (s) entre deux tirages, en poursuite, pour aller barrer la sortie la plus proche.")]
        [Min(0.1f)] public float blockDecisionInterval = 4f;
        [Tooltip("Chance (0 à 1) qu'un tirage l'envoie barrer la route de la sortie, s'il voit le joueur.")]
        [Range(0f, 1f)] public float blockChance = 0.35f;
        [Tooltip("Distance (m, le long du chemin) devant le joueur, vers la sortie, où il se place.")]
        [Min(0.5f)] public float blockAheadDistance = 6f;
        [Tooltip("Distance minimale (m, le long du chemin) entre le point de barrage et la sortie.")]
        [Min(0f)] public float blockMinExitDistance = 3f;
        [Tooltip("Rayon (m, au sol) de la zone qu'il occupe : la route qui y passe est coupée.")]
        [Min(0.1f)] public float blockRadius = 2f;
        [Tooltip("Largeur (m) d'un passage praticable autour de la zone barrée ; sans un tel contournement, il ne barre pas.")]
        [Min(0.1f)] public float blockBypassWidth = 1.2f;
        [Tooltip("Durée (s) pendant laquelle il tient le barrage une fois arrivé, avant de reprendre la poursuite.")]
        [Min(0f)] public float blockHoldTime = 6f;

        [Header("Répulsion (Éclat)")]
        [Tooltip("Durée (s) du recul après une décharge : il part à la force reçue (m/s), freinée jusqu'à l'arrêt.")]
        [Min(0.05f)] public float repelRecoilTime = 0.5f;
        [Tooltip("Vitesse (m/s) par unité de force donnée aux poussières soufflées vers l'extérieur.")]
        [Min(0f)] public float repelScatterPerForce = 0.4f;
        [Tooltip("Rayon (m) et hauteur (m) de la zone de contact que la décharge touche (déclencheur créé au réveil).")]
        [Min(0.1f)] public float repelHitRadius = 0.6f;
        [Min(0.2f)] public float repelHitHeight = 1.9f;

        [Header("Balles")]
        [Tooltip("Durée (s) pendant laquelle une balle le disperse : arrêté, sans contact, insensible aux balles suivantes.")]
        [Min(0.05f)] public float bulletDisperseTime = 0.3f;
        [Tooltip("Durée (s) que mettent ensuite les poussières à revenir en place (il agit déjà).")]
        [Min(0.02f)] public float bulletReformTime = 0.25f;
        [Tooltip("Distance (m) dont les poussières s'écartent sous l'impact.")]
        [Min(0f)] public float bulletScatterDistance = 0.8f;
        [Tooltip("Rayon (m) de la zone que les balles touchent (même hauteur que celle de l'Éclat).")]
        [Min(0.1f)] public float bulletHitRadius = 0.4f;

        [Header("Directeur d'apparitions")]
        [Tooltip("Intervalle (s) entre deux décisions du directeur.")]
        [Min(0.1f)] public float directorTickInterval = 2f;
        [Tooltip("Repos (s) après chaque apparition, compté depuis l'apparition puis à nouveau depuis la disparition.")]
        [Min(0f)] public float directorRestTime = 90f;
        [Tooltip("Délai (s) avant la première apparition possible après le chargement de la scène.")]
        [Min(0f)] public float directorStartDelay = 45f;
        [Tooltip("Chances d'apparition par minute (hors repos) quand la morale est haute.")]
        [Range(0f, 5f)] public float directorChanceHigh = 0.12f;
        [Tooltip("Chances d'apparition par minute (hors repos) quand la morale est moyenne.")]
        [Range(0f, 5f)] public float directorChanceMedium = 0.3f;
        [Tooltip("Chances d'apparition par minute (hors repos) quand la morale est basse.")]
        [Range(0f, 5f)] public float directorChanceLow = 0.5f;
        [Tooltip("Chances par minute ajoutées quand le bruit récent est au plus fort.")]
        [Range(0f, 5f)] public float directorNoiseBonus = 0.6f;
        [Tooltip("Bruit récent ajouté par chaque NoiseEmitted entendu près du joueur (le total plafonne à 1).")]
        [Range(0f, 1f)] public float directorNoisePerEvent = 0.25f;
        [Tooltip("Durée (s) en laquelle un bruit récent au plus fort retombe à zéro.")]
        [Min(0.1f)] public float directorNoiseMemory = 30f;
        [Tooltip("Un bruit compte s'il est émis à moins de cette distance (m) du joueur.")]
        [Min(0f)] public float directorNoiseRange = 25f;
        [Tooltip("Un coup de feu attire le Visiteur en guet le plus proche, à moins de cette distance (m, au sol).")]
        [Min(0f)] public float directorGunshotRange = 60f;
        [Tooltip("Distance minimale (m, au sol) entre le joueur et le point d'apparition.")]
        [Min(0f)] public float directorSpawnDistanceMin = 16f;
        [Tooltip("Distance maximale (m, au sol) entre le joueur et le point d'apparition.")]
        [Min(1f)] public float directorSpawnDistanceMax = 45f;
        [Tooltip("Marge (fraction de l'écran) ajoutée autour du champ de la caméra : un point à peine hors cadre compte comme vu.")]
        [Range(0f, 0.5f)] public float directorViewMargin = 0.15f;
        [Tooltip("Délai (s) avant un nouvel essai quand une apparition est annulée parce qu'elle serait vue.")]
        [Min(0f)] public float directorRetryDelay = 5f;

        [Header("Monde : portes")]
        [Tooltip("En passif ou en observation, il ferme une porte ouverte à moins de cette distance (m).")]
        [Min(0f)] public float doorCloseRadius = 6f;
        [Tooltip("Délai (s) après une porte fermée avant qu'il en ferme une autre.")]
        [Min(0f)] public float doorCloseCooldown = 10f;
        [Tooltip("Intervalle (s) entre deux recherches de porte ouverte autour de lui.")]
        [Min(0.05f)] public float worldScanInterval = 0.25f;

        [Header("Monde : lampadaires")]
        [Tooltip("En passif ou en observation, les lampadaires à moins de cette distance (m) faiblissent et vacillent.")]
        [Min(0f)] public float lampFlickerRadius = 6f;
        [Tooltip("Intensité au plus faible d'un lampadaire touché, en fraction de son intensité (0,1 = 10 %).")]
        [Range(0f, 1f)] public float lampDimFactor = 0.1f;
        [Tooltip("Rythme du vacillement des lampadaires touchés, en variations par seconde.")]
        [Min(0f)] public float lampFlickerSpeed = 6f;
        [Tooltip("Durée (s) pour que le vacillement s'installe ou cesse quand il approche ou s'éloigne.")]
        [Min(0.01f)] public float lampFadeTime = 0.6f;

        [Header("Monde : silence")]
        [Tooltip("En passif ou en observation, les sons d'ambiance baissent quand l'auditeur est à moins de cette distance (m).")]
        [Min(0f)] public float ambientSilenceRadius = 10f;
        [Tooltip("Distance (m) à laquelle le silence est complet (volume au plancher).")]
        [Min(0f)] public float ambientSilenceInnerRadius = 3f;
        [Tooltip("Volume des sons d'ambiance au plus fort du silence, en fraction de leur volume (0 = muets).")]
        [Range(0f, 1f)] public float ambientSilenceFloor = 0.05f;
        [Tooltip("Durée (s) pour que le silence s'installe quand il approche.")]
        [Min(0.01f)] public float ambientSilenceFadeIn = 1.5f;
        [Tooltip("Durée (s) pour que les sons reviennent quand il s'éloigne ou disparaît.")]
        [Min(0.01f)] public float ambientSilenceFadeOut = 2.5f;

        [Header("Monde : bourdonnement")]
        [Tooltip("Volume du bourdonnement grave émis par le Visiteur au plus fort du silence (il suit le silence).")]
        [Range(0f, 1f)] public float droneVolume = 0.7f;
        [Tooltip("Hauteur du bourdonnement quand le silence s'installe à peine ; monte jusqu'à 1 au silence complet.")]
        [Range(0.5f, 1f)] public float droneLowPitch = 0.85f;
        [Tooltip("Part spatialisée du bourdonnement (0 = dans la tête, 1 = vient du Visiteur).")]
        [Range(0f, 1f)] public float droneSpatialBlend = 0.6f;
        [Tooltip("Distance (m) au-delà de laquelle la part spatialisée du bourdonnement s'éteint.")]
        [Min(0.1f)] public float droneMaxDistance = 15f;

        [Header("Navigation")]
        [Tooltip("Rayon (m) de recherche du NavMesh autour d'un point voulu.")]
        [Min(0.1f)] public float navMeshSampleRadius = 3f;
        [Tooltip("Distance restante (m) à laquelle la destination est considérée atteinte.")]
        [Min(0.05f)] public float arrivalTolerance = 0.6f;

        [Header("Dissipation")]
        [Tooltip("Durée maximale (s) de la dissipation : l'émission s'arrête, les poussières s'éteignent, puis l'objet est détruit.")]
        [Min(0.1f)] public float dissipateTimeout = 6f;

        void OnValidate()
        {
            passiveDistanceMax = Mathf.Max(passiveDistanceMin, passiveDistanceMax);
            passiveMinViewerDistance = Mathf.Min(passiveMinViewerDistance, passiveDistanceMin);
            passiveRetreatDistance = Mathf.Min(passiveRetreatDistance, passiveMinViewerDistance);
            observeDistanceMax = Mathf.Max(observeDistanceMin, observeDistanceMax);
            observeRetreatDistance = Mathf.Min(observeRetreatDistance, observeDistanceMin);
            chaseSpawnDistanceMax = Mathf.Max(chaseSpawnDistanceMin, chaseSpawnDistanceMax);
            blockMinExitDistance = Mathf.Max(blockMinExitDistance, blockRadius);
            directorSpawnDistanceMax = Mathf.Max(directorSpawnDistanceMin, directorSpawnDistanceMax);
        }
    }
}

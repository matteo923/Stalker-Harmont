using System;
using System.Collections.Generic;
using Harmont.Anomalies;
using Harmont.Core;
using Harmont.Items;
using Harmont.Visitors;
using Unity.AI.Navigation;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
#if HARMONT_URP
using Harmont.Core.Rendering;
using UnityEngine.Rendering.Universal;
#endif

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Scenes/S1_IndustrialDump.unity : décharge industrielle close de 58,5 × 60 m, du sud au nord :
    /// chemin d'arrivée, grillage et portail entrouvert, cour, puis carcasses (ouest) et pylône effondré (est),
    /// enfin campement (ouest) et extraction vers le bar (est, SceneExit vers la porte de derrière de Hub_BarBorscht).
    /// Un poste radio de sauvegarde (SaveRadio.prefab) attend sur une caisse, à l'arrivée. Huit passages
    /// relient les cinq zones en boucles. NavMesh cuite, points d'apparition (SpawnPoints) : arrivée, hôte du
    /// campement, hostiles par zone, devant l'extraction. Ciel gris rouillé, brouillard volumétrique (profil
    /// Volume_Harmont_Sector1Fog) et trois repères lumineux visibles de l'un à l'autre jusqu'au campement.
    /// Neuf anomalies des trois types gardent les passages et les pièces, campement exclu.
    /// Butin gardé d'une visite à l'autre (UniqueId) : trois artefacts au bord d'anomalies (ArtifactSpawner, le long
    /// du SafePath de l'arrivée à l'extraction), deux caisses de boulons et deux de munitions contre les murs.
    /// Campement abandonné (Sector1CampBuilder) : tente, réchaud éteint, symbole gravé et trois notes, dont l'indice qui
    /// mène au carnet de Kowalski, au centre de la gravité des carcasses.
    /// Photo déchirée de Q09 (Sector1PhotoBuilder) : une moitié dans un break des carcasses, l'autre sur le banc du campement.
    /// Ambulance renversée (Sector1AmbulanceBuilder), dans la zone d'extraction : la gravité y garde la boîte de médicaments de Q01.
    /// Q02 (Sector1SignalBuilder) : PDA de Marek au pied du grillage d'entrée, son corps et sa radio sous un transformateur, zone du pylône.
    /// Q04 (Sector1YouriBuilder) : Youri pris dans une gelée, dans le recoin entre la grande benne de la cour et le mur ; elle y laisse,
    /// avec celle du passage ouest, un chemin en S que les boulons révèlent. Corde dans la benne ouverte des carcasses, cache
    /// contre la voiture retournée, à l'est de la cour, du côté opposé au portail.
    /// Q13 (Sector1StashBuilder) : clé rouillée au bord d'une bâche, dans la cour, sous le premier repère ; casier sous le fût du
    /// pylône, à côté des cheveux d'ange, qui ne s'ouvre qu'avec elle.
    /// Deux rencontres scriptées (VisitorScriptedEncounter), jouées une fois : à l'entrée dans la cour, un Visiteur
    /// traverse au fond le passage du centre, sous le premier repère, d'un mur à l'autre ; puis, dans les carcasses, il
    /// ferme la grille du passage vers le campement, sous le deuxième repère. Le détour reste ouvert par les autres.
    /// Par le passage ouest, il coupe la route du campement à la place : l'une ou l'autre variante, jamais les deux.
    /// Contrôles à la construction : le joueur atteint chaque point sans sortir de l'enceinte, encore quand un
    /// passage quelconque est fermé (boucles), et la NavMesh relie tous les points ; chaque point est atteint et chaque
    /// passage franchi sans approcher une anomalie à moins de SafeClearance. Réexécutable : écrase la scène.
    /// Close et bâtie autour de l'origine, cette scène est le modèle de la décharge du monde, copiée dans sa cellule par
    /// WorldAttachBuilder : relancer Build World Attach ensuite.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class Sector1Builder
    {
        const string MenuPath = "Tools/Harmont/Build Sector 1";
        const string LogPrefix = "[Harmont] Build Sector 1 : ";
        const string SceneFolder = "Assets/_Project/Scenes";
        public const string SceneName = "S1_IndustrialDump";
        public const string ScenePath = SceneFolder + "/" + SceneName + ".unity";
        const string NavMeshFolder = SceneFolder + "/" + SceneName;
        const string NavMeshPath = NavMeshFolder + "/NavMesh-" + SceneName + ".asset";
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string MaterialFolder = "Assets/_Project/Art/Materials";
        const string SectorFolder = "Assets/_Project/Art/Models/Sector1/SM_Sector1_";
        const string PropFolder = "Assets/_Project/Art/Models/Props/SM_Prop_";
        const string EnvironmentLayer = "Environment";

        // Matériaux : les pièces du secteur ont leur ombrage et leurs teintes en couleurs de sommet.
        const string SectorSurface = "BarRustedMetal";
        const string FloorSurface = "M_Earth";
        const string EnclosureSurface = "M_CorrugatedSheet";
        const string BarrierSurface = "M_Brick";
        const string MetalSurface = "M_RustedMetal";
        const string WoodSurface = "M_Wood";
        const int SurfaceSeed = 17;

        // Enceinte : la demi-largeur vaut un demi-portail et neuf travées de grillage.
        const float FenceBay = 3f;
        const float GateHalf = 2.25f;
        const int EntranceBays = 9;
        const float HalfX = GateHalf + EntranceBays * FenceBay;
        const float HalfZ = 30f;
        /// <summary>Emprise au sol, murs compris, autour de l'origine.</summary>
        internal static readonly Vector2 HalfSize = new(HalfX + WallThickness, HalfZ + WallThickness);
        const float SouthOpening = 4f;          // dans le mur sud, devant l'arrivée, une fois la décharge dans le monde
        const float WallHeight = 3f;
        const float WallThickness = 0.2f;
        const float BarrierHeight = 2.5f;
        const float BarrierThickness = 0.4f;

        // Grillage d'entrée ; l'axe des poteaux du portail est devant son origine (gen_sector1_b.py).
        const float EntranceZ = -21f;
        const float GatePostOffset = 0.998f;
        const float GatePassageX = 0.95f;       // milieu du vantail ouvert, portail tourné vers le sud

        // Murs est-ouest (cour / milieu, milieu / fond) et grillages nord-sud (milieu, fond).
        const float SouthWallZ = -8f;
        const float NorthWallZ = 14f;
        const float MiddleFenceX = 4f;
        const float BackFenceX = 6f;

        /// <summary>Passages entre zones, au sol (x, z, largeur, profondeur). En fermer un ne doit isoler aucun point.</summary>
        static readonly (string name, Rect area)[] Passages =
        {
            ("cour – carcasses, ouest", Rect.MinMaxRect(-23f, SouthWallZ - 0.5f, -18f, SouthWallZ + 0.5f)),
            ("cour – carcasses, centre", Rect.MinMaxRect(-4f, SouthWallZ - 0.5f, 2f, SouthWallZ + 0.5f)),
            ("cour – pylône", Rect.MinMaxRect(15f, SouthWallZ - 0.5f, 20f, SouthWallZ + 0.5f)),
            ("carcasses – campement, ouest", Rect.MinMaxRect(-25f, NorthWallZ - 0.5f, -20f, NorthWallZ + 0.5f)),
            ("carcasses – campement, centre", Rect.MinMaxRect(-3f, NorthWallZ - 0.5f, 2f, NorthWallZ + 0.5f)),
            ("pylône – extraction", Rect.MinMaxRect(17f, NorthWallZ - 0.5f, 22f, NorthWallZ + 0.5f)),
            ("carcasses – pylône", Rect.MinMaxRect(MiddleFenceX - 0.5f, 1f, MiddleFenceX + 0.5f, 5f)),
            ("campement – extraction", Rect.MinMaxRect(BackFenceX - 0.5f, 20f, BackFenceX + 0.5f, 24f)),
        };

        /// <summary>Pièces de la décharge : (zone, modèle, x, z, cap en degrés). L'avant des modèles est +Z.</summary>
        static readonly (string zone, string piece, float x, float z, float yaw)[] SectorPieces =
        {
            ("Yard", "CarWagon", -10f, -14f, 60f),
            ("Yard", "SkipLarge", -25f, -14f, 90f),
            ("Yard", "SkipSmall", 12f, -14f, -30f),
            ("Yard", "CarFlipped", 24.5f, -15f, 15f),

            ("Wrecks", "CarWagon", -26.5f, 0.5f, 8f),
            ("Wrecks", "CarFlipped", -27f, 7f, -12f),
            ("Wrecks", "CarWagon", -15.5f, -4f, 95f),
            ("Wrecks", "CarFlipped", -15f, 1f, 80f),
            ("Wrecks", "CarFlipped", -18.5f, 10f, 30f),
            ("Wrecks", "SkipLarge", -9f, 9.5f, 90f),
            ("Wrecks", "SkipSmall", -8.5f, -4f, 15f),
            ("Wrecks", "CarWagon", -7.5f, 3f, -20f),
            ("Wrecks", "CarFlipped", 1.7f, 9f, 5f),

            ("Pylon", "Pylon", 16f, 3f, 90f),
            ("Pylon", "SkipSmall", 7.5f, -4f, 0f),
            ("Pylon", "SkipLarge", 26f, 7f, 180f),
            ("Pylon", "CarWagon", 25.5f, -3.5f, 20f),

            ("Camp", "Shelter", -14f, 26.5f, 180f),
            ("Camp", "Shelter", -22.5f, 21f, 90f),
            ("Camp", "SkipSmall", -4.5f, 26.5f, 75f),
            ("Camp", "CarWagon", 1.5f, 21f, 10f),

            ("Extraction", "SkipSmall", 10f, 17f, 90f),
            ("Extraction", "CarWagon", 13.5f, 27.7f, 100f),
        };

        // Anomalies au sol (x, z), volumes du champ : 3 × 3 m (gravité), 2,5 × 2,5 m (gelée, cheveux d'ange).
        // Dans un passage, elles sont poussées contre un bord et laissent l'autre libre.
        static readonly Vector2[] Gravities =
        {
            new(-2.3f, SouthWallZ), // passage cour – carcasses, centre, sous le premier repère
            new(-22.5f, 7.5f),      // entre les carcasses
            new(11.5f, 21.5f),      // à l'arrière de l'ambulance renversée de l'extraction
        };
        const int LogGravity = 1; // garde le carnet de Kowalski : la plus proche du campement
        const int AmbulanceGravity = 2;   // garde la boîte de médicaments de Q01
        const float AmbulanceYaw = 12f;   // arrière vers le sud, toit et sa croix vers le chemin sûr
        const float MedicineReach = 1.3f; // de l'axe du joueur à la boîte, dans l'anomalie

        // Q02 : PDA côté cour, à gauche du portail ; transformateur contre le mur sud, à l'est du passage cour – pylône.
        static readonly Vector3 PdaPosition = new(-4f, 0f, -20.35f);
        static readonly Vector3 SignalPosition = new(22.3f, 0f, -6.4f);

        static readonly Vector2[] Jellies =
        {
            new(-21.6f, SouthWallZ), // passage cour – carcasses, ouest, près de la grande benne
            new(8f, 3f),             // devant la tête du pylône, après le passage carcasses – pylône
            new(18.4f, NorthWallZ),  // passage pylône – extraction, au bout du tuyau
            new(-26f, -11.4f),       // recoin nord-ouest de la cour : Youri
        };
        const int YouriJelly = 3;

        // Q04 : Youri dans le bord ouest de sa flaque, hors de portée depuis la cour ; on lui parle du couloir le long du mur.
        static readonly Vector3 YouriPosition = new(-27f, 0f, -11.3f);
        static readonly Vector3 YouriDryPosition = new(-28.3f, 0f, -11.7f);
        const float YouriYaw = 50f;
        const float YouriReach = 1.7f;
        static readonly Vector3 RopePosition = new(-10.3f, 0f, 10f); // sur le plancher, dans l'axe du battant ouvert de la benne
        const string CacheName = "Cache_Youri";
        const string CacheTitle = "Cache de Youri";
        static readonly Vector3 CachePosition = new(25.56f, 0f, -15.28f);
        const float CacheYaw = 15f;
        static readonly (string asset, int amount)[] CacheItems =
        {
            ("Item_Medkit", 2), ("Item_Bolts", 2), ("Item_RifleAmmo", 30), ("Item_ShotgunShells", 8), ("Item_Conserve", 2),
        };
        // Q09 : une moitié dans le break au milieu des carcasses, l'autre au bout du banc, près du feu ; ordre libre.
        const int PhotoWreck = 11; // CarWagon de SectorPieces, flanc sans portes vers le passage du centre
        static readonly Vector3 PhotoBench = new(-12.38f, 0f, 21.1f);

        // Q13 : bâche au pied du mur sud, à l'est du premier repère ; casier sous le fût du pylône, porte vers le sud, d'où on l'atteint.
        static readonly Vector3 TarpPosition = new(5.3f, 0f, -9.3f);
        const float TarpYaw = 98f;
        static readonly Vector3 LockerPosition = new(15.2f, 0f, 2.75f);
        const float LockerYaw = 180f;

        static readonly Vector2[] AngelHairs =
        {
            new(17.6f, 3.2f),       // sous le fût du pylône, accrochés à son embase
            new(0.7f, NorthWallZ),  // passage carcasses – campement, centre, accrochés au bout du mur
        };

        // Butin : trois artefacts tirés à graine fixe au bord des anomalies que l'on rejoint en ligne droite du chemin sûr.
        const float ArtifactChance = 0.5f;
        const int ArtifactSeed = 34; // un par type d'anomalie, tous au sol (certaines graines en posent sur un mur)

        /// <summary>Chemin sûr de l'arrivée à l'extraction, par le passage du centre, le pylône et son passage nord.</summary>
        static readonly Vector3[] SafeRoute =
        {
            new(GatePassageX, 0f, -27.5f), new(GatePassageX, 0f, -18.5f), new(0.6f, 0f, -10.5f), new(0.6f, 0f, -5f),
            new(2f, 0f, 2.5f), new(5.3f, 0f, 3.3f), new(5.5f, 0f, 6f), new(13f, 0f, 9f), new(20.8f, 0f, 11f),
            new(20.8f, 0f, 17f), new(21f, 0f, 22f), new(24f, 0f, 25f), new(24f, 0f, 27.5f),
        };

        const string BoltCrate = "Caisse de boulons";
        const string AmmoCrate = "Caisse de munitions";
        /// <summary>Caisses fouillables, contre un mur : (nom, titre, x, z, cap, contenu).</summary>
        static readonly (string name, string title, float x, float z, float yaw, (string asset, int amount)[] items)[] LootCrates =
        {
            ("LootCrate_Yard_Bolts", BoltCrate, 10f, -20.3f, 5f, new[] { ("Item_Bolts", 2) }),
            ("LootCrate_Wrecks_Ammo", AmmoCrate, -28.5f, -7f, -8f, new[] { ("Item_PistolAmmo", 24), ("Item_ShotgunShells", 8) }),
            ("LootCrate_Pylon_Bolts", BoltCrate, 28.5f, -7f, 6f, new[] { ("Item_Bolts", 3) }),
            ("LootCrate_Extraction_Ammo", AmmoCrate, 28.5f, 15.1f, -5f, new[] { ("Item_RifleAmmo", 30), ("Item_ShotgunShells", 6) }),
        };
        const float CrateReach = 1.2f; // de l'axe du joueur au centre de la caisse, sous la portée d'interaction (2 m)
        const float NoteReach = 1.2f;  // de même, pour les notes du campement

        // Poste radio de sauvegarde, sur une caisse à droite de l'arrivée, façade vers elle.
        const float RadioX = 2.9f;
        const float RadioZ = -26.3f;
        const float RadioYaw = -120f;
        const float RadioReach = 1.2f;

        /// <summary>Petits objets : (zone, modèle, matériau, x, z, cap).</summary>
        static readonly (string zone, string piece, string surface, float x, float z, float yaw)[] Props =
        {
            ("Approach", "CarWreck", MetalSurface, -9f, -26f, 80f),
            ("Approach", "Barrel", MetalSurface, 4.5f, -22f, 0f),
            ("Approach", "Barrel", MetalSurface, 5.2f, -22.4f, 40f),
            ("Yard", "Crate", WoodSurface, 7.5f, -19.5f, 10f),
            ("Yard", "Barrel", MetalSurface, -5f, -9f, 0f),
            ("Wrecks", "CarWreck", MetalSurface, -21.5f, 3f, -15f),
            ("Wrecks", "Pipe", MetalSurface, -13f, 5.5f, 25f),
            ("Wrecks", "Barrel", MetalSurface, -11.5f, -6.8f, 0f),
            ("Pylon", "CarWreck", MetalSurface, 9f, 10.5f, 70f),
            ("Pylon", "Barrel", MetalSurface, 13.8f, -7f, 0f),
            ("Pylon", "Pipe", MetalSurface, 14f, 12.8f, 0f),
            ("Camp", "Barrel", MetalSurface, CampFireX, CampFireZ, 0f),
            ("Camp", "Bench", WoodSurface, -12.3f, 20.5f, -90f),
            ("Camp", "Crate", WoodSurface, -17f, 23.4f, 20f),
            ("Camp", "Crate", WoodSurface, -10.8f, 25.8f, -10f),
            ("Camp", "Crate", WoodSurface, -10.9f, 26.8f, 15f),
            ("Extraction", "Barrel", MetalSurface, 27.8f, 21f, 0f),
            ("Extraction", "Crate", WoodSurface, 20.5f, 28.5f, 15f),
            ("Approach", "Crate", WoodSurface, RadioX, RadioZ, RadioYaw),
        };

        /// <summary>
        /// Lampadaires repères (x, z, cap de la tête), chacun au-dessus d'une ouverture : passage cour – carcasses au
        /// centre, dans l'axe du portail, puis passage carcasses – campement. Le troisième repère est le feu du campement.
        /// </summary>
        static readonly Vector3[] GuideLamps = { new(2.6f, -9.6f, -90f), new(-3.6f, 13.2f, 90f) };

        // Lampadaire de l'extraction, atténué : il éclaire la sortie sans concurrencer les repères.
        static readonly Vector3 ExitLamp = new(27.8f, 26f, -90f);
        const float ExitLampIntensity = 5f;

        // Ciel couvert gris rouillé ; lumière du jour basse et diffuse. Couleurs du ciel procédural avant exposition.
        const string SkyMaterialPath = MaterialFolder + "/M_Sky_Sector1.mat";
        const string SkyShader = "Skybox/Procedural";
        static readonly Color SkyTint = new(0.62f, 0.4f, 0.2f);
        static readonly Color SkyGround = new(0.3f, 0.25f, 0.21f);
        const float SkyExposure = 1.2f;
        const float SkyAtmosphere = 0.6f;
        static readonly Color AmbientColor = new(0.2f, 0.17f, 0.145f);
        static readonly Color DaylightColor = new(0.86f, 0.74f, 0.62f);
        const float DaylightIntensity = 0.55f;
        static readonly Vector3 DaylightAngles = new(50f, -30f, 0f);

        // Brouillard : assez dense pour noyer le fond, assez clair pour qu'un repère se voie du précédent (23 m).
        const string NightProfilePath = "Assets/_Project/Settings/Volume_Harmont_Night.asset";
        const string FogProfilePath = "Assets/_Project/Settings/Volume_Harmont_Sector1Fog.asset";
        const float FogVolumePriority = 10f;
        const float FogDensity = 0.03f;
        const float FogHeightFalloff = 0.12f;
        const float FogNoiseStrength = 0.5f;
        const float FogLightScattering = 2.2f;
        const float FogDaylightScattering = 0.25f;
        static readonly Color FogColor = new(0.2f, 0.163f, 0.128f);
        const float WhiteTemperature = 14f;
        const float Saturation = -8f;

        // Feu du campement : lueur au-dessus d'un fût.
        const float CampFireX = -15f;
        const float CampFireZ = 20.5f;
        const float CampFireHeight = 1.3f;
        const float CampFireIntensity = 20f;
        const float CampFireRange = 13f;
        static readonly Color CampFireColor = new(1f, 0.55f, 0.22f);

        // Extraction : zone contre le mur nord.
        static readonly Vector3 ExitPosition = new(24f, 0f, 28.5f);
        static readonly Vector3 ExitSize = new(3f, 2.5f, 2f);

        // Dans ce brouillard, le nuage d'un Visiteur ne se distingue qu'à 6 ou 7 m : les zones sont près des trajets.
        // Première rencontre : zone passé le portail, bien plus large que lui ; trajet derrière le mur sud, d'est en
        // ouest. Le Visiteur se forme et se dissipe caché par le mur : la cour ne le voit que dans l'ouverture.
        static readonly Vector3 YardZone = new(0f, 1.25f, -16.1f);
        static readonly Vector3 YardZoneSize = new(18f, 2.5f, 2.2f);
        static readonly Vector3[] YardPath = { new(3.2f, 0f, -5.5f), new(-6f, 0f, -5.5f) };

        // Seconde rencontre : zone entre la benne et le grillage, 7 m avant la grille, le temps qu'elle se ferme même
        // devant un joueur qui court. Le Visiteur se forme derrière la grille, la ferme, puis longe le grillage jusqu'au mur.
        static readonly Vector3 GateZone = new(-1f, 1.25f, 7.5f);
        static readonly Vector3 GateZoneSize = new(9.6f, 2.5f, 2f);
        static readonly Vector3[] GatePath = { new(-2.6f, 0f, 15f), new(-2.2f, 0f, 15f), new(3.6f, 0f, 15f) };
        const int GateClosingPoint = 1;

        // Variante de la seconde rencontre pour qui prend le passage ouest : le Visiteur coupe la route du campement, derrière
        // le mur, d'ouest en est, assez loin pour rester devant le joueur d'où qu'il vienne. Sans grille à fermer ;
        // une seule des deux variantes se joue.
        static readonly Vector3 WestZone = new(-21.6f, 1.25f, 11.4f);
        static readonly Vector3 WestZoneSize = new(15.2f, 2.5f, 4.2f); // tous les abords, même le long du mur
        static readonly Vector3[] WestPath = { new(-23f, 0f, 17.5f), new(-12.5f, 0f, 17.5f) };

        // Grille du passage carcasses – campement, centre : vantail à l'ouest, qui s'ouvre vers le campement ; une travée
        // de grillage ferme le reste, sous les cheveux d'ange. Fermée, elle est coincée.
        const float GrilleWest = -3f;
        const float GrilleEast = 2f;
        const float GrilleHeight = 2.4f;
        const float GrilleGap = 0.06f;
        const float GrilleGround = 0.08f;
        const float GrilleBar = 0.05f;
        const float GrillePost = 0.1f;
        const int GrilleBars = 9;
        const float GrilleOpenAngle = -95f;
        const string GrillePrompt = "Grille coincée";
        const string InteractableLayer = "Interactable";

        public const string EntranceSpawnId = "S1_Entrance";
        public const string ExtractionSpawnId = "S1_Extraction";

        /// <summary>
        /// Points d'apparition (nom, x, z, cap), l'arrivée du joueur en premier. Les noms des deux points d'arrivée
        /// entre scènes sont ceux de leur composant SpawnPoint.
        /// </summary>
        internal static readonly Vector3 EntrancePosition = new(GatePassageX, 0f, -27.5f);

        static readonly (string name, float x, float z, float yaw)[] Spawns =
        {
            (EntranceSpawnId, EntrancePosition.x, EntrancePosition.z, 0f),
            (ExtractionSpawnId, 24f, 25f, 180f),
            ("Spawn_Camp_Host", -14f, 23.6f, 200f),
            ("Spawn_Hostile_Yard", 18f, -12f, 230f),
            ("Spawn_Hostile_Wrecks_1", -20f, -2f, 150f),
            ("Spawn_Hostile_Wrecks_2", -11.5f, 6.5f, 180f),
            ("Spawn_Hostile_Wrecks_3", -1f, 4f, 200f),
            ("Spawn_Hostile_Pylon_1", 13f, 9f, 180f),
            ("Spawn_Hostile_Pylon_2", 22f, 8.5f, 200f),
            ("Spawn_Hostile_Extraction_1", 16f, 22f, 180f),
            ("Spawn_Hostile_Extraction_2", 19.5f, 25.5f, 220f),
        };

        // NavMesh : contours précis ; écarte les toits et les dessus de bennes, inaccessibles.
        const float NavVoxelSize = 0.1f;
        const float NavMinRegionArea = 12f;

        // Contrôle du parcours : gabarit et marche du joueur (PlayerMotorConfig, Player.prefab).
        const float BodyRadius = 0.3f;
        const float BodyHeight = 1.8f;
        const float MaxStep = 0.3f;
        const float ProbeSkin = 0.02f;
        const float CellSize = 0.2f;
        const float ReachTolerance = 0.3f;

        // Contournement : distance gardée aux volumes d'anomalie (bande sûre de 1,5 m), zone de franchissement d'un passage.
        const float SafeClearance = 0.75f;
        const float CrossingReach = 3f;
        const float CrossingMargin = 1.5f;

        [MenuItem(MenuPath)]
        public static void Run()
        {
            int layer = LayerMask.NameToLayer(EnvironmentLayer);
            if (layer < 0)
            {
                Debug.LogError(LogPrefix + "layer Environment manquant (Tools/Harmont/Setup Project).");
                return;
            }
            if (!CheckAssets()) return;
            var jellyShader = Shader.Find(AnomalyFieldBuilder.JellyShaderName);
            if (jellyShader == null)
            {
                Debug.LogError(LogPrefix + $"shader {AnomalyFieldBuilder.JellyShaderName} introuvable.");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            TestRoomBuilder.EnsureFolder(NavMeshFolder);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!BuildSky() || !BuildVolumes()) return;

            var environment = new GameObject("Environment") { layer = layer }.transform;
            BuildGround(environment, layer);
            BuildBarriers(environment, layer);
            BuildFences(environment, layer);
            BuildPieces(environment, layer);
            BuildLights(environment);
            List<Transform> notes = Sector1CampBuilder.Build(environment, layer, NorthWallZ + BarrierThickness * 0.5f,
                new Vector3(Gravities[LogGravity].x, 0f, Gravities[LogGravity].y));
            if (notes == null) return;
            Transform medicine = Sector1AmbulanceBuilder.Build(environment, layer,
                new Vector3(Gravities[AmbulanceGravity].x, 0f, Gravities[AmbulanceGravity].y), AmbulanceYaw);
            if (medicine == null) return;
            List<Transform> signal = Sector1SignalBuilder.Build(environment, layer, PdaPosition, SignalPosition);
            if (signal == null) return;
            List<Transform> spawns = BuildSpawnPoints();
            BuildExtraction(spawns[1]);
            if (!BuildSaveRadio()) return;
            AnomalyFieldBuilder.BuildAnomalies(jellyShader, Gravities, Jellies, AngelHairs);
            Transform rope = Sector1YouriBuilder.Build(GameObject.Find($"WitchJelly_{YouriJelly + 1}").GetComponent<WitchJellyAnomaly>(),
                YouriPosition, YouriYaw, YouriDryPosition, RopePosition);
            if (rope == null) return;
            var photoWreck = SectorPieces[PhotoWreck];
            List<Transform> photos = Sector1PhotoBuilder.Build(layer, new Vector3(photoWreck.x, 0f, photoWreck.z), photoWreck.yaw, PhotoBench);
            if (photos == null) return;
            List<Transform> stash = Sector1StashBuilder.Build(layer, TarpPosition, TarpYaw, LockerPosition, LockerYaw);
            if (stash == null) return;
            AnomalyFieldBuilder.BuildSafePath(SafeRoute);
            if (!AnomalyFieldBuilder.BuildArtifactSpawner(layer, ArtifactChance, ArtifactSeed)) return;
            foreach (var (name, title, x, z, yaw, items) in LootCrates)
                TestRoomBuilder.BuildLootCrate(name, new Vector3(x, 0f, z), yaw, items, title);
            TestRoomBuilder.BuildLootCrate(CacheName, CachePosition, CacheYaw, CacheItems, CacheTitle).LockUntil(ManInSlimeBuilder.YouriSavedFlag);

            // Ouverte pour les contrôles ; le passage fermé, ils exigent déjà un détour vers chaque point.
            Door grille = BuildGrille(environment, layer, out Transform hinge);
            hinge.localRotation = Quaternion.Euler(0f, GrilleOpenAngle, 0f);
            var encounters = new[]
            {
                BuildEncounter("VisitorEncounter_Yard", YardZone, YardZoneSize, YardPath),
                BuildEncounter("VisitorEncounter_Gate", GateZone, GateZoneSize, GatePath, grille, GateClosingPoint, GrilleOpenAngle),
                BuildEncounter("VisitorEncounter_West", WestZone, WestZoneSize, WestPath),
            };
            encounters[1].SetAlternative(encounters[2]);
            encounters[2].SetAlternative(encounters[1]);

            Physics.SyncTransforms();
            BakeNavMesh(environment.gameObject, layer);
            bool walkable = CheckWalkable(spawns, notes, signal, medicine, rope, photos, stash) & CheckNavMesh(spawns);
            hinge.localRotation = Quaternion.identity; // Door prend la pose enregistrée pour la position fermée

            // Rechargé : NewScene a déchargé les assets sans référence. Posé après les contrôles, qu'il gênerait.
            var player = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(PlayerPrefabPath), scene);
            player.transform.SetPositionAndRotation(spawns[0].position, spawns[0].rotation);
            CheckpointSystem checkpoints = TestRoomBuilder.BuildPersistentRoot(player);
            TestRoomBuilder.BuildBoltPool();
            TestRoomBuilder.BuildCheckpoint(checkpoints, "Checkpoint_Start", spawns[0].position);

            TestRoomBuilder.AssignUniqueIds(scene);
            foreach (VisitorScriptedEncounter encounter in encounters)
            {
                if (encounter.FindProblem() is not { } problem) continue;
                Debug.LogError(LogPrefix + $"{encounter.name} : {problem}.");
                return;
            }
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                Debug.LogError(LogPrefix + $"échec de l'enregistrement de {ScenePath}.");
                return;
            }
            AddToBuildScenes();
            AssetDatabase.SaveAssets();
            Debug.Log(LogPrefix + "relancer Tools/Harmont/Build World Attach pour reporter la décharge dans le monde.");
            if (walkable)
                Debug.Log(LogPrefix + $"{ScenePath} généré, {spawns.Count} points atteints, {Passages.Length} passages en boucles, "
                    + $"{Gravities.Length + Jellies.Length + AngelHairs.Length} anomalies contournables, {LootCrates.Length} caisses, une cache et un casier, {notes.Count} notes.");
        }

        // --- Assets -------------------------------------------------------------------------------

        static T Load<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path);
        static Material Surface(string name) => Load<Material>($"{MaterialFolder}/{name}.mat");
        static string SectorPath(string piece) => $"{SectorFolder}{piece}.fbx";
        static string PropPath(string piece) => $"{PropFolder}{piece}.fbx";

        static bool CheckAssets()
        {
            if (Load<GameObject>(StreetLampBuilder.PrefabPath) == null) StreetLampBuilder.Run();

            var paths = new HashSet<string> { PlayerPrefabPath, VisitorEntityBuilder.PrefabPath, StreetLampBuilder.PrefabPath, SectorPath("Fence"), SectorPath("Gate") };
            foreach (var piece in SectorPieces) paths.Add(SectorPath(piece.piece));
            foreach (var prop in Props) paths.Add(PropPath(prop.piece));
            foreach (string surface in new[] { SectorSurface, FloorSurface, EnclosureSurface, BarrierSurface, MetalSurface, WoodSurface })
                paths.Add($"{MaterialFolder}/{surface}.mat");

            bool ok = true;
            foreach (string path in paths)
            {
                if (Load<Object>(path) != null) continue;
                Debug.LogError(LogPrefix + $"{path} introuvable (Build Player, Build Visitor Entity, Build Materials, Build Hub ou scripts Blender/Scripts/gen_*.py).");
                ok = false;
            }
            return ok;
        }

        // --- Décor --------------------------------------------------------------------------------

        static void BuildGround(Transform parent, int layer)
        {
            SurfaceMeshFactory.Create("Floor", parent, layer, Surface(FloorSurface), new Vector3(0f, -0.1f, 0f),
                new Vector3(HalfX * 2f, 0.2f, HalfZ * 2f), SurfaceTurns.Quarter, SurfaceSeed);

            Transform walls = Group("Enclosure", parent, layer);
            float x = HalfX + WallThickness * 0.5f, z = HalfZ + WallThickness * 0.5f;
            var alongX = new Vector3((HalfX + WallThickness) * 2f, WallHeight, WallThickness);
            var alongZ = new Vector3(WallThickness, WallHeight, HalfZ * 2f);
            Wall("Wall_North", walls, layer, EnclosureSurface, new Vector3(0f, WallHeight * 0.5f, z), alongX);
            Wall("Wall_South", walls, layer, EnclosureSurface, new Vector3(0f, WallHeight * 0.5f, -z), alongX);
            Wall("Wall_East", walls, layer, EnclosureSurface, new Vector3(x, WallHeight * 0.5f, 0f), alongZ);
            Wall("Wall_West", walls, layer, EnclosureSurface, new Vector3(-x, WallHeight * 0.5f, 0f), alongZ);
        }

        static void Wall(string name, Transform parent, int layer, string surface, Vector3 position, Vector3 size)
        {
            SurfaceMeshFactory.Create(name, parent, layer, Surface(surface), position, size, SurfaceTurns.Half, SurfaceSeed);
        }

        /// <summary>Ouvre le mur sud devant l'arrivée : on y entre à pied depuis le monde. Décor encore autour de l'origine.</summary>
        internal static bool OpenSouthWall(Transform environment, int layer)
        {
            Transform walls = environment.Find("Enclosure");
            Transform south = walls != null ? walls.Find("Wall_South") : null;
            if (south == null) return false;
            Object.DestroyImmediate(south.gameObject);
            Segment("Wall_South_West", -HalfX - WallThickness, GatePassageX - SouthOpening * 0.5f);
            Segment("Wall_South_East", GatePassageX + SouthOpening * 0.5f, HalfX + WallThickness);
            return true;

            void Segment(string name, float from, float to) => Wall(name, walls, layer, EnclosureSurface,
                new Vector3((from + to) * 0.5f, WallHeight * 0.5f, -HalfZ - WallThickness * 0.5f), new Vector3(to - from, WallHeight, WallThickness));
        }

        /// <summary>Deux murs est-ouest d'un bord à l'autre, interrompus par les passages qui les coupent.</summary>
        static void BuildBarriers(Transform parent, int layer)
        {
            Transform group = Group("Barriers", parent, layer);
            foreach (float z in new[] { SouthWallZ, NorthWallZ })
            {
                string side = z < 0f ? "South" : "North";
                float from = -HalfX;
                int index = 1;
                foreach (var (_, area) in Passages) // de l'ouest à l'est pour un même mur
                {
                    if (!Mathf.Approximately(area.center.y, z)) continue;
                    Segment(area.xMin);
                    from = area.xMax;
                }
                Segment(HalfX);

                void Segment(float to) => Wall($"Barrier_{side}_{index++}", group, layer, BarrierSurface,
                    new Vector3((from + to) * 0.5f, BarrierHeight * 0.5f, z), new Vector3(to - from, BarrierHeight, BarrierThickness));
            }
        }

        /// <summary>Grillage d'entrée et son portail, puis les deux grillages nord-sud ; leurs ouvertures sont des passages.</summary>
        static void BuildFences(Transform parent, int layer)
        {
            Transform entrance = Group("Entrance", parent, layer);
            // Avant du portail vers le sud : le vantail ouvert donne dans la cour.
            Place(SectorPath("Gate"), SectorSurface, "Gate", entrance, layer, 0f, EntranceZ + GatePostOffset, 180f);
            for (int i = 0; i < EntranceBays; i++)
            {
                float x = GateHalf + (i + 0.5f) * FenceBay;
                Place(SectorPath("Fence"), SectorSurface, $"Fence_W_{i + 1}", entrance, layer, -x, EntranceZ, 180f);
                Place(SectorPath("Fence"), SectorSurface, $"Fence_E_{i + 1}", entrance, layer, x, EntranceZ, 180f);
            }

            Transform inner = Group("InnerFences", parent, layer);
            FenceLine("Middle", MiddleFenceX, SouthWallZ, 1f);
            FenceLine("Middle", MiddleFenceX, 5f, NorthWallZ);
            FenceLine("Back", BackFenceX, NorthWallZ, 20f);
            FenceLine("Back", BackFenceX, 24f, HalfZ);

            void FenceLine(string name, float x, float from, float to)
            {
                for (float z = from + FenceBay * 0.5f; z < to; z += FenceBay)
                    Place(SectorPath("Fence"), SectorSurface, $"Fence_{name}_{z:0}", inner, layer, x, z, 90f);
            }
        }

        static void BuildPieces(Transform parent, int layer)
        {
            var zones = new Dictionary<string, Transform>();
            Transform Zone(string name)
            {
                if (!zones.TryGetValue(name, out Transform zone)) zones[name] = zone = Group("Zone_" + name, parent, layer);
                return zone;
            }
            for (int i = 0; i < SectorPieces.Length; i++)
            {
                var (zone, piece, x, z, yaw) = SectorPieces[i];
                Place(SectorPath(piece), SectorSurface, $"{piece}_{i + 1}", Zone(zone), layer, x, z, yaw);
            }
            for (int i = 0; i < Props.Length; i++)
            {
                var (zone, piece, surface, x, z, yaw) = Props[i];
                Place(PropPath(piece), surface, $"{piece}_{i + 1}", Zone(zone), layer, x, z, yaw);
            }
        }

        static void Place(string path, string surface, string name, Transform parent, int layer, float x, float z, float yaw)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(path), parent);
            go.name = name;
            go.transform.SetPositionAndRotation(new Vector3(x, 0f, z), Quaternion.Euler(0f, yaw, 0f));
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = layer;
                t.gameObject.isStatic = true;
            }
            Material material = Surface(surface);
            foreach (var renderer in go.GetComponentsInChildren<MeshRenderer>(true)) renderer.sharedMaterial = material;
        }

        // --- Lumière ------------------------------------------------------------------------------

        /// <summary>Ciel procédural sans disque solaire (matériau réécrit), ambiance et lumière du jour assorties.</summary>
        static bool BuildSky()
        {
            var shader = Shader.Find(SkyShader);
            if (shader == null)
            {
                Debug.LogError(LogPrefix + $"shader {SkyShader} introuvable.");
                return false;
            }
            var sky = Load<Material>(SkyMaterialPath);
            if (sky == null)
            {
                sky = new Material(shader);
                AssetDatabase.CreateAsset(sky, SkyMaterialPath);
            }
            sky.shader = shader;
            sky.SetFloat("_SunDisk", 0f);
            sky.EnableKeyword("_SUNDISK_NONE");
            sky.SetFloat("_AtmosphereThickness", SkyAtmosphere);
            sky.SetColor("_SkyTint", SkyTint);
            sky.SetColor("_GroundColor", SkyGround);
            sky.SetFloat("_Exposure", SkyExposure);
            EditorUtility.SetDirty(sky);

            var daylight = new GameObject("Daylight").AddComponent<Light>();
            daylight.transform.rotation = Quaternion.Euler(DaylightAngles);
            daylight.type = LightType.Directional;
            daylight.color = DaylightColor;
            daylight.intensity = DaylightIntensity;
            daylight.shadows = LightShadows.Soft;

            RenderSettings.skybox = sky;
            RenderSettings.sun = daylight;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = AmbientColor;
            return true;
        }

        /// <summary>Profil de nuit commun, corrigé par celui du secteur (réécrit) : brouillard et teinte rouille.</summary>
        static bool BuildVolumes()
        {
#if HARMONT_URP
            if (Load<VolumeProfile>(NightProfilePath) == null) NightVolumeBuilder.Run();
            var night = Load<VolumeProfile>(NightProfilePath);
            if (night == null)
            {
                Debug.LogError(LogPrefix + $"{NightProfilePath} introuvable.");
                return false;
            }
            AddVolume("NightVolume", night, 0f);
            AddVolume("SectorFogVolume", WriteFogProfile(), FogVolumePriority);
            return true;
#else
            Debug.LogError(LogPrefix + "le package com.unity.render-pipelines.universal est absent. Arrêt.");
            return false;
#endif
        }

#if HARMONT_URP
        static void AddVolume(string name, VolumeProfile profile, float priority)
        {
            var volume = new GameObject(name).AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = priority;
            volume.sharedProfile = profile;
        }

        static VolumeProfile WriteFogProfile()
        {
            var profile = Load<VolumeProfile>(FogProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, FogProfilePath);
            }

            // La nuit commune est froide et éteinte : elle effacerait la rouille.
            NightVolumeBuilder.GetOrAdd<WhiteBalance>(profile).temperature.Override(WhiteTemperature);
            NightVolumeBuilder.GetOrAdd<ColorAdjustments>(profile).saturation.Override(Saturation);
            var fog = NightVolumeBuilder.GetOrAdd<VolumetricFogVolume>(profile);
            fog.density.Override(FogDensity);
            fog.color.Override(FogColor);
            fog.heightFalloff.Override(FogHeightFalloff);
            fog.noiseStrength.Override(FogNoiseStrength);
            fog.mainLightScattering.Override(FogDaylightScattering);
            fog.additionalLightsScattering.Override(FogLightScattering);
            EditorUtility.SetDirty(profile);
            return profile;
        }
#endif

        /// <summary>Les trois repères : deux lampadaires au-dessus des passages, puis le feu du campement.</summary>
        static void BuildLights(Transform parent)
        {
            Transform guides = Group("GuideLights", parent, parent.gameObject.layer);
            for (int i = 0; i < GuideLamps.Length; i++) PlaceLamp($"Guide_{i + 1}_StreetLamp", guides, GuideLamps[i]);
            PlaceLamp("StreetLamp_Extraction", parent, ExitLamp).GetComponentInChildren<Light>().intensity = ExitLampIntensity;

            var fire = new GameObject($"Guide_{GuideLamps.Length + 1}_CampFire").AddComponent<Light>();
            fire.transform.SetParent(guides, false);
            fire.transform.position = new Vector3(CampFireX, CampFireHeight, CampFireZ);
            fire.type = LightType.Point;
            fire.color = CampFireColor;
            fire.intensity = CampFireIntensity;
            fire.range = CampFireRange;
            fire.shadows = LightShadows.None; // une lumière ponctuelle ombrée prendrait six cases de l'atlas
        }

        static GameObject PlaceLamp(string name, Transform parent, Vector3 place)
        {
            var lamp = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(StreetLampBuilder.PrefabPath), parent);
            lamp.name = name;
            lamp.transform.SetPositionAndRotation(new Vector3(place.x, 0f, place.y), Quaternion.Euler(0f, place.z, 0f));
            return lamp;
        }

        static Transform Group(string name, Transform parent, int layer)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        // --- Points d'apparition et extraction ----------------------------------------------------

        static List<Transform> BuildSpawnPoints()
        {
            var group = new GameObject("SpawnPoints").transform;
            var result = new List<Transform>();
            foreach (var (name, x, z, yaw) in Spawns)
            {
                var spawn = new GameObject(name).transform;
                spawn.SetParent(group, false);
                spawn.SetPositionAndRotation(new Vector3(x, 0f, z), Quaternion.Euler(0f, yaw, 0f));
                result.Add(spawn);
                if (name != EntranceSpawnId && name != ExtractionSpawnId) continue;
                var so = new SerializedObject(spawn.gameObject.AddComponent<SpawnPoint>());
                so.FindProperty("id").stringValue = name;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            return result;
        }

        /// <summary>Zone d'extraction : ramène au bar, devant la porte de derrière.</summary>
        static void BuildExtraction(Transform front)
        {
            var exit = AnomalyFieldBuilder.CreateExitZone("SceneExit_Bar", ExitPosition, ExitSize).AddComponent<SceneExit>();
            var so = new SerializedObject(exit);
            so.FindProperty("targetScene").stringValue = HubBuilder.SceneName;
            so.FindProperty("targetSpawnId").stringValue = HubBuilder.DumpSpawnId;
            so.FindProperty("mode").enumValueIndex = (int)SceneExitMode.Zone;
            so.FindProperty("spawnPoint").objectReferenceValue = front;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Poste radio de sauvegarde posé sur sa caisse (Props), à l'arrivée.</summary>
        static bool BuildSaveRadio()
        {
            GameObject prefab = SaveRadioBuilder.Build();
            if (prefab == null) return false; // erreur déjà signalée
            Physics.SyncTransforms();
            if (!Physics.Raycast(new Vector3(RadioX, WallHeight, RadioZ), Vector3.down, out RaycastHit top, WallHeight - MaxStep))
            {
                Debug.LogError(LogPrefix + "caisse du poste radio absente.");
                return false;
            }
            var radio = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            radio.transform.SetPositionAndRotation(top.point, Quaternion.Euler(0f, RadioYaw, 0f));
            return true;
        }

        /// <summary>Rencontre jouée quand le joueur entre dans la zone ; le Visiteur ferme la grille donnée, s'il y en a une.</summary>
        static VisitorScriptedEncounter BuildEncounter(string name, Vector3 center, Vector3 size, Vector3[] path,
            Door gate = null, int gatePoint = 0, float gateOpenAngle = 0f)
        {
            var go = new GameObject(name) { layer = LayerMask.NameToLayer("Ignore Raycast") };
            go.transform.position = center;
            var zone = go.AddComponent<BoxCollider>();
            zone.isTrigger = true;
            zone.size = size;

            var points = new Transform[path.Length];
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = new GameObject($"Point_{i + 1}").transform;
                points[i].SetParent(go.transform, false);
                points[i].position = path[i];
            }
            var encounter = go.AddComponent<VisitorScriptedEncounter>();
            encounter.Setup(Load<GameObject>(VisitorEntityBuilder.PrefabPath), points, gate, gatePoint, gateOpenAngle);
            return encounter;
        }

        /// <summary>
        /// Grille du passage du centre vers le campement : travée et poteau fixes dans le décor, vantail à barreaux (Door)
        /// hors du décor, pour rester absent de la NavMesh cuite ; il la découpe lui-même là où il se trouve.
        /// </summary>
        static Door BuildGrille(Transform environment, int layer, out Transform hinge)
        {
            Transform frame = Group("Grille", environment, layer);
            Place(SectorPath("Fence"), SectorSurface, "Fence_Grille", frame, layer, GrilleEast - FenceBay * 0.5f, NorthWallZ, 0f);
            const float postX = GrilleEast - FenceBay - GrillePost * 0.5f;
            Wall("Grille_Post", frame, layer, MetalSurface, new Vector3(postX, GrilleHeight * 0.5f, NorthWallZ),
                new Vector3(GrillePost, GrilleHeight, GrillePost));

            var root = new GameObject("Grille_Camp");
            root.transform.position = new Vector3(GrilleWest + GrilleGap, 0f, NorthWallZ);
            hinge = new GameObject("Hinge").transform;
            hinge.SetParent(root.transform, false);
            var body = hinge.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            const float width = postX - GrillePost * 0.5f - GrilleGap - (GrilleWest + GrilleGap);
            const float height = GrilleHeight - GrilleGround;
            var leaf = new GameObject("Leaf") { layer = LayerMask.NameToLayer(InteractableLayer) };
            leaf.transform.SetParent(hinge, false);
            leaf.transform.localPosition = new Vector3(width * 0.5f, GrilleGround + height * 0.5f, 0f);
            var box = leaf.AddComponent<BoxCollider>();
            box.size = new Vector3(width, height, GrilleBar);
            var obstacle = leaf.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.size = box.size;
            obstacle.carving = true;

            for (int i = 0; i < GrilleBars; i++)
                Bar($"Bar_{i + 1}", new Vector3(Mathf.Lerp(-0.5f, 0.5f, i / (GrilleBars - 1f)) * (width - GrilleBar), 0f, 0f),
                    new Vector3(GrilleBar, height, GrilleBar));
            for (int i = 0; i < 3; i++)
                Bar($"Rail_{i + 1}", new Vector3(0f, (i - 1) * 0.5f * (height - GrilleBar), 0f),
                    new Vector3(width, GrilleBar, GrilleBar * 0.8f));

            var door = root.AddComponent<Door>();
            var so = new SerializedObject(door);
            so.FindProperty("hinge").objectReferenceValue = hinge;
            so.FindProperty("leaf").objectReferenceValue = box;
            so.FindProperty("lockedPrompt").stringValue = GrillePrompt;
            so.ApplyModifiedPropertiesWithoutUndo();
            return door;

            // Barreau sans collider : celui du vantail suffit.
            void Bar(string name, Vector3 local, Vector3 size)
            {
                GameObject bar = SurfaceMeshFactory.Create(name, leaf.transform, leaf.layer, Surface(MetalSurface),
                    leaf.transform.TransformPoint(local), size, SurfaceTurns.Half, SurfaceSeed);
                bar.isStatic = false;
                Object.DestroyImmediate(bar.GetComponent<BoxCollider>());
            }
        }

        /// <summary>
        /// NavMesh des colliders du décor, à la hauteur de marche des personnages (0,3 m) : celle de l'agent du projet
        /// ferait passer les chemins sur les capots, les caisses et les bancs.
        /// </summary>
        static void BakeNavMesh(GameObject environment, int layer)
        {
            var surface = environment.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = 1 << layer;

            NavMeshBuildSettings settings = surface.GetBuildSettings();
            settings.agentClimb = MaxStep;
            settings.minRegionArea = NavMinRegionArea;
            settings.overrideVoxelSize = true;
            settings.voxelSize = NavVoxelSize;

            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(environment.transform, surface.layerMask, surface.useGeometry, 0,
                new List<NavMeshBuildMarkup>(), sources);
            var bounds = new Bounds(Vector3.up * WallHeight, new Vector3(HalfX * 2f, WallHeight * 2f + 1f, HalfZ * 2f));
            NavMeshData data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            data.name = "NavMesh-" + SceneName;

            AssetDatabase.DeleteAsset(NavMeshPath);
            AssetDatabase.CreateAsset(data, NavMeshPath);
            surface.navMeshData = data;
            surface.AddData();
        }

        // --- Contrôles ----------------------------------------------------------------------------

        /// <summary>
        /// Inonde le sol depuis l'arrivée avec la capsule du joueur, au-dessus de la hauteur de marche : chaque point
        /// et l'extraction sont atteints, l'enceinte est étanche, et fermer un passage quelconque n'isole aucun point.
        /// Puis à SafeClearance de toute anomalie : chaque point est encore atteint et chaque passage se franchit.
        /// </summary>
        static bool CheckWalkable(List<Transform> spawns, List<Transform> notes, List<Transform> signal, Transform medicine, Transform rope,
            List<Transform> photos, List<Transform> stash)
        {
            Vector3 start = spawns[0].position;
            var links = new Dictionary<Vector2Int, List<Vector2Int>>();
            Vector3 Cell(Vector2Int c) => start + new Vector3(c.x * CellSize, 0f, c.y * CellSize);

            var targets = new List<(string name, Vector3 position, float reach)> { ("Extraction", ExitPosition, ReachTolerance) };
            foreach (Transform spawn in spawns) targets.Add((spawn.name, spawn.position, ReachTolerance));
            foreach (var crate in LootCrates) targets.Add((crate.name, new Vector3(crate.x, 0f, crate.z), CrateReach));
            targets.Add(("SaveRadio", new Vector3(RadioX, 0f, RadioZ), RadioReach));
            foreach (Transform note in notes) targets.Add((note.name, new Vector3(note.position.x, 0f, note.position.z), NoteReach));
            foreach (Transform place in signal) targets.Add((place.name, new Vector3(place.position.x, 0f, place.position.z), NoteReach));
            targets.Add((rope.name, new Vector3(rope.position.x, 0f, rope.position.z), NoteReach));
            foreach (Transform photo in photos) targets.Add((photo.name, new Vector3(photo.position.x, 0f, photo.position.z), NoteReach));
            foreach (Transform place in stash) targets.Add((place.name, new Vector3(place.position.x, 0f, place.position.z), NoteReach));
            targets.Add(("Youri", YouriPosition, YouriReach));
            targets.Add((CacheName, CachePosition, CrateReach));
            targets.Add((medicine.name, new Vector3(medicine.position.x, 0f, medicine.position.z), MedicineReach));

            bool ok = true;
            HashSet<Vector2Int> reached = Flood(_ => false);
            foreach (Vector2Int cell in reached)
            {
                Vector3 p = Cell(cell);
                if (Mathf.Abs(p.x) <= HalfX && Mathf.Abs(p.z) <= HalfZ) continue;
                Debug.LogError(LogPrefix + $"le joueur sort de l'enceinte en ({p.x:0.0}, {p.z:0.0}).");
                ok = false;
                break;
            }
            ok &= CheckTargets(reached, "");
            foreach (var (name, area) in Passages)
            {
                bool open = false;
                foreach (Vector2Int cell in reached) open |= area.Contains(new Vector2(Cell(cell).x, Cell(cell).z));
                if (!open)
                {
                    Debug.LogError(LogPrefix + $"passage « {name} » obstrué.");
                    ok = false;
                }
                ok &= CheckTargets(Flood(p => area.Contains(new Vector2(p.x, p.z))), $" quand le passage « {name} » est fermé");
            }

            var anomalies = new List<Bounds>();
            foreach (var anomaly in Object.FindObjectsByType<AnomalyBase>())
                anomalies.Add(anomaly.GetComponent<BoxCollider>().bounds);
            bool Dangerous(Vector3 p) =>
                anomalies.Exists(b => b.SqrDistance(p + Vector3.up * SafeClearance) <= SafeClearance * SafeClearance);

            targets.RemoveAll(t => t.name == medicine.name); // gardée : hors d'atteinte sans entrer dans l'anomalie
            HashSet<Vector2Int> safe = Flood(Dangerous);
            ok &= CheckTargets(safe, " sans traverser d'anomalie");
            foreach (var (name, area) in Passages)
            {
                if (IsCrossable(area)) continue;
                Debug.LogError(LogPrefix + $"passage « {name} » infranchissable sans traverser d'anomalie.");
                ok = false;
            }
            return ok;

            // D'un côté à l'autre du mur sans quitter les abords du passage : un détour par un autre ne compte pas.
            bool IsCrossable(Rect area)
            {
                bool alongZ = area.width > area.height;
                Vector2 half = alongZ
                    ? new Vector2(area.width * 0.5f + CrossingMargin, CrossingReach)
                    : new Vector2(CrossingReach, area.height * 0.5f + CrossingMargin);
                var near = new Rect(area.center - half, half * 2f);
                float Side(Vector3 p) => alongZ ? p.z - area.center.y : p.x - area.center.x;
                const float far = CrossingReach - CellSize * 2f;

                var from = new List<Vector2Int>();
                foreach (Vector2Int cell in safe)
                    if (near.Contains(new Vector2(Cell(cell).x, Cell(cell).z)) && Side(Cell(cell)) < -far) from.Add(cell);
                foreach (Vector2Int cell in Flood(p => !near.Contains(new Vector2(p.x, p.z)) || Dangerous(p), from))
                    if (Side(Cell(cell)) > far) return true;
                return false;
            }

            HashSet<Vector2Int> Flood(Predicate<Vector3> closed, List<Vector2Int> from = null)
            {
                from ??= new List<Vector2Int> { Vector2Int.zero };
                var seen = new HashSet<Vector2Int>(from);
                var queue = new Queue<Vector2Int>(from);
                while (queue.Count > 0)
                {
                    Vector2Int cell = queue.Dequeue();
                    Vector3 at = Cell(cell);
                    // Hors de l'enceinte : fuite signalée, inutile d'aller plus loin.
                    if (Mathf.Abs(at.x) > HalfX + 1f || Mathf.Abs(at.z) > HalfZ + 1f) continue;
                    if (!links.TryGetValue(cell, out List<Vector2Int> next)) links[cell] = next = Neighbours(cell);
                    foreach (Vector2Int n in next)
                    {
                        if (closed(Cell(n))) continue;
                        if (seen.Add(n)) queue.Enqueue(n);
                    }
                }
                return seen;
            }

            List<Vector2Int> Neighbours(Vector2Int cell)
            {
                var result = new List<Vector2Int>(4);
                foreach (Vector2Int d in new[] { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down })
                    if (IsOpen(Cell(cell), Cell(cell + d))) result.Add(cell + d);
                return result;
            }

            bool CheckTargets(HashSet<Vector2Int> cells, string when)
            {
                bool all = true;
                foreach (var (name, position, reach) in targets)
                {
                    float nearest = float.MaxValue;
                    foreach (Vector2Int cell in cells) nearest = Mathf.Min(nearest, Vector3.Distance(Cell(cell), position));
                    if (nearest <= reach) continue;
                    Debug.LogError(LogPrefix + $"{name} inaccessible (à {nearest:0.0} m){when}.");
                    all = false;
                }
                return all;
            }
        }

        /// <summary>La capsule du joueur passe d'une case à l'autre ; les obstacles sous la hauteur de marche sont franchis.</summary>
        static bool IsOpen(Vector3 from, Vector3 to)
        {
            const QueryTriggerInteraction ignore = QueryTriggerInteraction.Ignore;
            Vector3 low = Vector3.up * (MaxStep + BodyRadius), high = Vector3.up * (BodyHeight - BodyRadius);
            return !Physics.CapsuleCast(from + low, from + high, BodyRadius, to - from, CellSize, ~0, ignore)
                && !Physics.CheckCapsule(to + low, to + high, BodyRadius, ~0, ignore);
        }

        /// <summary>Chaque point est dégagé, au sol, et relié à l'arrivée par un chemin complet de NavMesh.</summary>
        static bool CheckNavMesh(List<Transform> spawns)
        {
            bool ok = true;
            var path = new NavMeshPath();
            Vector3 low = Vector3.up * (BodyRadius + ProbeSkin), high = Vector3.up * (BodyHeight - BodyRadius);
            foreach (Transform spawn in spawns)
            {
                Vector3 p = spawn.position;
                if (Physics.CheckCapsule(p + low, p + high, BodyRadius, ~0, QueryTriggerInteraction.Ignore))
                {
                    Debug.LogError(LogPrefix + $"{spawn.name} obstrué.", spawn);
                    ok = false;
                }
                if (NavMesh.SamplePosition(p, out NavMeshHit hit, ReachTolerance, NavMesh.AllAreas)
                    && NavMesh.CalculatePath(spawns[0].position, hit.position, NavMesh.AllAreas, path)
                    && path.status == NavMeshPathStatus.PathComplete) continue;
                Debug.LogError(LogPrefix + $"{spawn.name} n'est pas relié à l'arrivée par la NavMesh.", spawn);
                ok = false;
            }
            return ok;
        }

        /// <summary>Ajoute la scène à la liste des scènes du build si elle en est absente.</summary>
        static void AddToBuildScenes()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (scenes.Exists(s => s.path == ScenePath)) return;
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}

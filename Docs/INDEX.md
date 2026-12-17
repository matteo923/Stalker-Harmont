# Index des fichiers

Une ligne par fichier : `chemin` — rôle. Chemins de code relatifs à `Assets/_Project/`.
À tenir à jour à chaque ajout, suppression ou renommage.

## Racine
- `CLAUDE.md` — règles du projet pour Claude Code
- `.claude/settings.json` — permissions (lectures interdites : Library, Temp, Builds)
- `Docs/INDEX.md` — cet index
- `Docs/textures_preview.png` — planche des textures générées, chacune répétée 3 × 3 (gen_textures.py)
- `.gitignore` — exclusions git (Library, Temp, Logs, UserSettings, projets IDE générés, .blend1, Builds)
- `.gitattributes` — Git LFS : fbx, blend, png, wav, ogg
- `**/.gitkeep` — garde les dossiers vides dans git (ignorés par Unity)

## Blender/
- `Blender/Scripts/harmont_common.py` — outils communs Blender : scène en mètres, transformations appliquées, origine au sol, préfixes SM_/SK_/T_/M_ et contrôle des noms, export_fbx (Unity : rotation 0, échelle 1, avant -Y Blender → +Z)
- `Blender/Scripts/make_test_cube.py` — cube de test 1 m + flèche avant, exporté en Art/Models/Test/SM_TestCube.fbx
- `Blender/Scripts/test_harmont_common.py` — test sans interface de harmont_common (code de sortie 0 = OK)
- `Blender/Scripts/gen_textures.py` — 8 textures raccordables 256 × 256 (T_Concrete, T_Brick, T_Wood, T_RustedMetal, T_Asphalt, T_Plaster, T_Earth, T_CorrugatedSheet), 32 couleurs, tramage Bayer 4 × 4, graine fixe, contrôle des raccords ; écrit Art/Textures/T_*.png et Docs/textures_preview.png
- `Blender/Source/` — fichiers .blend sources (vide)

## Assets/_Project/
Dossiers : Art/{Models,Textures,Materials,Animations,VFX}, Audio, Prefabs, Scenes, ScriptableObjects,
Settings, Shaders, Scripts/{Core,Player,Items,Anomalies,Combat,AI,Morale,Visitors,UI,Save,Audio,Editor},
Tests/{EditMode,PlayMode}.
- `Scripts/Harmont.Runtime.asmdef` — assembly runtime (réf. Unity.InputSystem, Unity.Cinemachine, Unity.AI.Navigation, Unity.VisualEffectGraph.Runtime, URP Core/Universal Runtime), couvre Scripts/ sauf Editor
- `Scripts/Editor/Harmont.Editor.asmdef` — assembly Editor seulement (réf. Harmont.Runtime, Unity.InputSystem, UnityEngine.UI, Unity.Cinemachine, Unity.AI.Navigation, URP Core/Universal ; define HARMONT_URP si URP présent)
- `Scripts/Editor/ProjectSettingsBuilder.cs` — menu Tools/Harmont/Setup Project : Linear, layers, matrice de collision (réexécutable)
- `Scripts/Editor/UrpSetupBuilder.cs` — menu Tools/Harmont/Setup URP : crée Harmont_URP + Renderer (Forward+, HDR, ombres douces, 40 m), assigne Graphics et Quality (réexécutable)
- `Scripts/Editor/InputSetupBuilder.cs` — menu Tools/Harmont/Setup Input : déclare HarmontControls comme actions project-wide de l'Input System (réexécutable)
- `Scripts/Editor/PlayerPrefabBuilder.cs` — menu Tools/Harmont/Build Player : crée les SO joueur manquants et (ré)écrit Prefabs/Player.prefab (capsule + repère, mouvement, endurance + barre, PV, caméra Cinemachine, lampe torche + FlashlightConfig, AnomalyProximity, PlayerInteractor, BoltPouch, BoltThrower, BoltAutoPickup, TrajectoryPreview)
- `Scripts/Editor/TestRoomBuilder.cs` — menu Tools/Harmont/Build Test Room : (ré)écrit Scenes/TestRoom.unity (sol 30 m, pièce à porte, couloir 1,2 m, escalier, rampe 30°, NavMeshSurface cuite, lumière faible, Player, GameState + prefab HUD relié au joueur, cube TestInteractable, porte Door dans l'ouverture de la pièce, note ReadableNote sur le mur nord + NoteData Note_TestRoom créé si absent, BoltPool relié à BoltConfig créé si absent, CheckpointSystem sur GameState, trigger Checkpoint entre spawn et couloir, DamageZone rouge 20 PV/s à l'ouest précédée de Checkpoint_DamageZone, matériau Art/Materials/DamageZone.mat créé si absent, couloir de lancer ThrowingLane de 20 m à x = 12 (ouvert au sud, ligne de départ StartLine) et ThrowingTargets sur poteau à 5, 10 et 15 m, matériaux ThrowingTarget.mat et ThrowingLine.mat créés si absents)
- `Scripts/Editor/AnomalyFieldBuilder.cs` — menu Tools/Harmont/Build Field : (ré)écrit Scenes/AnomalyField.unity (champ 40 × 40 m clos, 3 murets à brèche, 4 GravityAnomaly, 3 WitchJellyAnomaly avec flaque WitchJelly.mat, 3 AngelHairAnomaly, fumée WitchJellySmoke.mat assignée aux gelées, SafePath 1,5 m en zigzag, Checkpoint_Start, sortie LevelExit marquée Exit.mat, GameState + HUD + BoltPool via les aides internes de TestRoomBuilder) ; configs AnomalyConfig_* et matériaux créés si absents
- `Scripts/Editor/HudBuilder.cs` — menu Tools/Harmont/Build HUD : (ré)écrit Prefabs/HUD.prefab (Canvas 1920×1080 + GraphicRaycaster, réticule central, jauge de batterie de lampe, compteur de boulons + jauge de charge BoltCounter, prompt d'interaction, panneau de lecture NotePanel masqué, texte « Pause » masqué, écran de mort DeathScreen masqué, overlay de debug DebugOverlay masqué, retour des dégâts DamageFeedback + FeedbackConfig créé si absent, EventSystem + InputSystemUIInputModule)
- `Scripts/Editor/BuildScript.cs` — menus Tools/Harmont/Build Local et Build Local (Dev), `-executeMethod Harmont.Editor.BuildScript.BuildFromCommandLine [-sprint Sxx] [-development]` : build de l'OS courant dans Builds/Harmont_<sprint>/ (défaut S04), ou en BuildOptions.Development dans Builds/Harmont_<sprint>_Dev/, scènes listées dans le script (AnomalyField au démarrage, TestRoom)
- `Scripts/Editor/HarmontAssetPostprocessor.cs` — réglages d'import imposés : textures de Art/Textures en filtre Point, mipmaps, aniso 1, sans compression, 512 max (256 si le nom finit par _256), Repeat ; modèles de Art/Models : SM_ sans animation ni matériaux, SK_ en Humanoid, objets COL_ en MeshCollider, clips de locomotion bouclés à root motion figé
- `Scripts/Editor/MaterialBuilder.cs` — menu Tools/Harmont/Build Materials : un matériau M_<nom> en Harmont/RetroLit (_BaseMap = T_<nom>) par texture T_ de Art/Textures, dans Art/Materials ; matériau existant mis à jour sans changer de GUID (réexécutable)
- `Art/Materials/M_*.mat` — 8 matériaux Harmont/RetroLit des textures T_* (créés par Build Materials)
- `Art/Textures/T_*.png` — textures de base 256 × 256 générées par Blender/Scripts/gen_textures.py
- `Scripts/Core/EventBus.cs` — bus d'événements statique typé (Subscribe/Unsubscribe/Publish/Clear), vidé par SubsystemRegistration
- `Scripts/Core/GameEvents.cs` — événements de jeu (structs) : NoiseEmitted{position,radius}, DamageTaken{amount,type}, PlayerDied, RetryRequested
- `Scripts/Core/Damage.cs` — dégâts : enum DamageType {Physical, Gravity, Chemical, Web}, DamageInfo{amount,type,source,point}, interface IDamageable.TakeDamage(in DamageInfo)
- `Scripts/Core/GameStateController.cs` — états Playing/Paused/Inventory/Reading/Dead : timeScale (0 en pause, lecture, mort), curseur, map Player/UI (Interact reste actif en lecture), texte « Pause » ; Échap bascule la pause ou referme ; Revive() quitte Dead pour Playing ; publie GameStateChanged
- `Scripts/Core/CheckpointSystem.cs` — points de contrôle : enregistre position, orientation, PV et boulons du joueur (au départ puis à chaque Checkpoint atteint) ; sur RetryRequested restaure cet état et repasse en Playing (GameStateController.Revive)
- `Scripts/Core/Checkpoint.cs` — trigger de point de contrôle : première entrée du joueur vivant → CheckpointSystem.Reach ; réapparition sur spawnPoint ou son transform
- `Scripts/Core/LevelExit.cs` — sortie (trigger) : à la première entrée du joueur vivant, affiche (OnGUI) le temps depuis le chargement, les boulons lancés (BoltThrower.Thrown) et les PV
- `Scripts/Core/DamageZone.cs` — trigger de dégâts : inflige damagePerSecond (type réglable, Chemical par défaut) à chaque pas physique à tout IDamageable présent, une fois par cible
- `Scripts/Core/IInteractable.cs` — interface des objets interactifs : Prompt, CanInteract(acteur), Interact(acteur)
- `Scripts/Core/DebugInteractable.cs` — IInteractable de test : alterne la couleur du cube et l'écrit dans la console
- `Scripts/Player/PlayerInputReader.cs` — seul point d'accès aux entrées : Move, Look (+ IsLookFromPointer), IsRunning, IsAiming, IsThrowHeld + événements des actions ponctuelles de la map Player
- `Scripts/Player/PlayerMotorConfig.cs` — ScriptableObject déplacement : capsule 1,8 × 0,3, marche 1,6 m/s, course 3,6 m/s + bruit, endurance (5 s / 8 s / seuil 20 %), accél. 8, décél. 12, rotation 540°/s, gravité -20, force au sol -2
- `Scripts/Player/PlayerMotor.cs` — marche CharacterController relative à la caméra (pas de saut), modificateurs de vitesse nommés (Add/RemoveSpeedModifier), course bloquée par PlayerStamina
- `Scripts/Player/PlayerStamina.cs` — jauge d'endurance : vidée par la course, rechargée sinon, course bloquée après épuisement sous le seuil ; petite barre visible si non pleine
- `Scripts/Player/PlayerHealth.cs` — PV du joueur (100, sans régénération), IDamageable, Heal(), Restore(), publie DamageTaken et PlayerDied (une fois), ignoré une fois mort
- `Scripts/Player/CameraConfig.cs` — ScriptableObject caméra d'exploration : sensibilités souris/stick, pitch -35/+60, distance, épaule, FOV, layers d'obstacles, durée de changement d'épaule
- `Scripts/Player/PlayerCameraController.cs` — caméra TPS Cinemachine 3 : yaw/pitch de la cible suivie, curseur verrouillé, applique CameraConfig à VCam_Explore (ThirdPersonFollow + évitement) ; ShoulderSwap inverse le côté des deux VCam (transition douce, côté mémorisé)
- `Scripts/Player/PlayerInteractor.cs` — SphereCast 0,2 m / 2 m depuis l'épaule selon le regard caméra, premier obstacle seul (jamais à travers un mur) ; Current, FocusChanged ; Interact déclenche la cible
- `Scripts/Items/BoltPouch.cs` — sacoche de boulons : 20 au départ, 30 max, TryConsume(), Add(int) borné (renvoie l'ajout réel), Restore(int), événement Changed(total)
- `Scripts/Items/BoltConfig.cs` — ScriptableObject boulon : masse 0,05, amortissements, rebond/frottement (rebond 0,35), impact (bruit 6 m, seuil de vitesse, anti-rafale, volume/hauteur selon la vitesse, distances audio), layer Projectile, cylindre provisoire (rayon, longueur), 40 actifs max, lancer chargé (7 → 15 m/s en 1 s, portée de visée, rotation), marge de ramassage au contact (0,25 m), aperçu de trajectoire (showPreview, 2 s, largeur, couleur), réglages du lancer de test
- `Scripts/Items/BoltProjectile.cs` — boulon lancé : Rigidbody Continuous Dynamic interpolé, Launch(), AddExtraAcceleration(Vector3) appliquée au pas physique suivant (anomalies), Release() ; IInteractable « Ramasser le boulon » une fois immobile (< 0,2 m/s) : +1 dans la BoltPouch puis retour au pool, refusé sacoche pleine
- `Scripts/Items/BoltImpact.cs` — chocs du boulon : tintement 3D (MetalImpact) dont volume et hauteur suivent la vitesse, seuil de vitesse et délai minimal anti-rafale, NoiseEmitted (rayon BoltConfig, 6 m) au premier choc de chaque lancer ; SoundsThisThrow
- `Scripts/Items/BoltPool.cs` — pool de boulons (cylindres générés avec BoltImpact, PhysicsMaterial de BoltConfig) : Launch() recycle le plus ancien au-delà de maxActive, Release() ; menu Tools/Harmont/Test Bolt/Launch (en Play) lance depuis la caméra
- `Scripts/Items/BoltAutoPickup.cs` — ramassage au contact : chaque pas physique, les boulons immobiles touchant la capsule du joueur (élargie de BoltConfig.pickupMargin) entrent dans la BoltPouch, sauf sacoche pleine
- `Scripts/Items/BoltThrower.cs` — lancer chargé : maintenir ThrowBolt charge la vitesse (BoltConfig), relâcher lance depuis ThrowHand vers le centre de l'écran (consomme un boulon de BoltPouch), Aim annule ; TryGetLaunch(vitesse) ; événement Thrown(boulon, vitesse)
- `Scripts/Items/TrajectoryPreview.cs` — aperçu du lancer : pendant la charge, simule la trajectoire (pas fixedDeltaTime, gravité + amortissement, SphereCast au rayon du boulon, 2 s max, anomalies ignorées) et la trace au LineRenderer ; HasImpact/ImpactPoint ; option BoltConfig.showPreview
- `Scripts/Items/Door.cs` — porte battante IInteractable : pivot sur charnière latérale (Rigidbody cinématique), Open()/Close(), s'ouvre à l'opposé de l'interacteur, Lock()/Unlock(), prompt Ouvrir/Fermer/Verrouillée ; le battant attend au lieu d'entrer dans un CharacterController
- `Scripts/Items/Flashlight.cs` — lampe torche : spot 18 m 55°/35°, ombres douces, cookie 256 × 256 généré, suit le point visé par la caméra (slerp 12/s), action Flashlight ; Flicker(force, durée), Illuminates(point) ; batterie (FlashlightConfig) : faiblit et scintille sous le seuil, s'éteint à zéro, Recharge(secondes)
- `Scripts/Items/FlashlightConfig.cs` — ScriptableObject batterie de lampe : autonomie 600 s, seuil faible 15 %, intensité à vide 30 %, intervalles/force/durée du scintillement
- `Scripts/Items/NoteData.cs` — ScriptableObject de note : titre, texte
- `Scripts/Items/ReadableNote.cs` — note IInteractable (prompt « Lire ») : publie NoteReadRequested{note} sur l'EventBus
- `Scripts/Anomalies/AnomalyConfig.cs` — ScriptableObject de base des anomalies : volume trigger (taille ≥ 1 m par axe, centre), layer Anomaly, durées Triggered (1 s) et Recovering (3 s)
- `Scripts/Anomalies/AnomalyBase.cs` — base abstraite des anomalies : inscrite à l'AnomalyRegistry tant qu'active, gizmo plein + fil coloré selon l'état, BoxCollider trigger ≥ 1 m sur la layer de la config, états Idle/Triggered/Recovering (Trigger, BeginRecovery, StateChanged), distingue boulons (OnBoltEnter) et IDamageable (OnBodyEnter, OnBodyStay une fois par pas physique, OnBodyExit ; un corps à plusieurs colliders compté une fois ; sorti dès qu'aucun de ses colliders ne touche plus le volume, même sans OnTriggerExit après téléportation)
- `Scripts/Anomalies/AnomalyRegistry.cs` — registre statique des anomalies actives (All, IsDangerous/FindDangerous(position, rayon) contre la boîte orientée, couleur par état) ; AnomalyVolumeDisplay auto-créé (Editor et builds de dev), un seul par session et détruit en quittant le mode Jeu : contours LineRenderer des volumes basculés par F2
- `Scripts/Anomalies/GravityAnomaly.cs` — anomalie Gravité (diamètre 3 m) : boulon entrant capturé, attiré vers le centre au sol à 80 m/s² avec freinage horizontal, son sourd (battement grave coupé) à l'impact, non ramassable tant que capturé (BoltProjectile désactivé, rétabli au retour au pool ou relance) ; piège : corps entrant ralenti de 60 % jusqu'à la sortie (modificateur PlayerMotor), 0,6 s de grâce puis 35 PV/s (DamageType.Gravity) ; indice : disque de gravier aplati généré (mesh sans collider ni ombre)
- `Scripts/Anomalies/WitchJellyAnomaly.cs` — anomalie Gelée de sorcière (diamètre 2 à 4 m) : boulon entrant englué (vitesse freinée), dissous en 1 s (rétrécit, fumée de particules URP générée, grésillement Static aigu) puis rendu au pool ; non ramassable pendant la dissolution (BoltProjectile désactivé, échelle et composant rétablis)
- `Scripts/Anomalies/AngelHairAnomaly.cs` — anomalie Cheveux d'ange, visuel : 20 à 40 filaments LineRenderer sol → murs générés au Start avec une graine fixe (System.Random), bornés au volume élargi de boundsMargin (0,5 m : ancrage dépassant rejeté, AnchorAttempts essais, sinon repli court flottant dans la boîte), invisibles sauf les points éclairés par la lampe (Flashlight.Illuminates, fondu, scintillement), rayons seulement à portée de la lampe ; matériau Sprites/Default généré
- `Scripts/Anomalies/AnomalyProximity.cs` — indices de proximité (sur le joueur) : selon la distance à la surface d'anomalie la plus proche (8 m → 0,5 m), bourdonnement Hum 2D non spatialisé (volume, hauteur) et vacillements de lampe de plus en plus fréquents et forts ; niveau lissé et légèrement bruité, sans direction ; muet en pause, hors jeu et à la mort
- `Scripts/Anomalies/SafePath.cs` — chemin sûr (ligne brisée, largeur 1,5 m) : au Start, vérifie avec AnomalyRegistry.FindDangerous/IsDangerous qu'aucune anomalie ne touche la bande (log, erreur sinon) ; gizmo
- `Shaders/WitchJelly.shader` — shader HLSL URP transparent non éclairé « Harmont/Anomalies/WitchJelly » : flaque vert pâle à bord circulaire irrégulier (UV de plan), veines en bruit monde, pulsation lente (4,5 s), lueur propre faible sans éclairer la scène, visible surtout sous 3 m (plancher 12 % au-delà de 7 m), brouillard
- `Shaders/HarmontRetroLit.shader` — shader HLSL URP opaque éclairé « Harmont/RetroLit » : _BaseMap × _BaseColor, émission (_EmissionMap × _EmissionColor HDR), Lambert seul + ambiance SH, lumière principale et additionnelles ombrées (Forward+ via LIGHT_LOOP_BEGIN, cookies), brouillard ; effets rétro neutres à 0 : _SnapResolution (accrochage écran des sommets, aussi en DepthOnly/DepthNormals), _AffineAmount (UV affines, 0,3), _UseVertexColor ; passes ForwardLit, ShadowCaster, DepthOnly, DepthNormals ; compatible SRP Batcher
- `Scripts/Audio/PlaceholderAudio.cs` — sons provisoires générés par AudioClip.Create (enum PlaceholderSound : MetalImpact, Hum, Heartbeat, Static), Get/Play2D, cache vidé à l'entrée en Play ; menu Tools/Harmont/Test Audio/* (en Play seulement)
- `Scripts/UI/DebugOverlay.cs` — overlay de debug basculé par F1 (FPS, PV, vitesse, endurance, batterie, état du jeu) ; Editor et builds de développement seulement
- `Scripts/UI/Crosshair.cs` — réticule : point central discret affiché seulement tant que Aim est maintenu (PlayerInputReader.IsAiming)
- `Scripts/UI/FlashlightBatteryDisplay.cs` — jauge de batterie HUD : remplissage = charge, rouge sous le seuil, visible lampe allumée ou batterie faible, clignote à vide
- `Scripts/UI/BoltCounter.cs` — compteur HUD de boulons (BoltPouch.Changed, rouge à 0) et jauge de charge du lancer visible pendant le maintien de ThrowBolt (BoltThrower.Charge)
- `Scripts/UI/InteractionPrompt.cs` — texte HUD « E — <Prompt> » affiché tant que PlayerInteractor vise un objet utilisable
- `Scripts/UI/NotePanel.cs` — panneau de lecture : affiche la NoteData demandée et passe en état Reading (jeu figé) ; E ou Échap le ferme sans pause
- `Scripts/UI/DeathScreen.cs` — écran de mort : sur PlayerDied force l'état Dead (jeu figé, commandes coupées), fondu au noir en temps réel puis bouton « Reprendre » qui publie RetryRequested ; masqué dès la sortie de l’état Dead
- `Scripts/UI/DamageFeedback.cs` — retour des dégâts : Volume global dédié créé à l'exécution, vignette rouge cumulée à chaque DamageTaken, sous 35 PV désaturation + vignette + battement de coeur en boucle (PlaceholderAudio) croissants ; s'efface quand les PV remontent ; active le post-traitement de la caméra principale
- `Scripts/UI/FeedbackConfig.cs` — ScriptableObject du retour des dégâts : intensité globale, vignette de coup (20 PV = plein, décroissance), seuil PV bas 35, désaturation -70, volume/hauteur du battement, priorité du Volume
- `Prefabs/HUD.prefab` — HUD : Canvas, Crosshair, FlashlightBattery, BoltCounter, InteractionPrompt, NotePanel, PauseLabel, DeathScreen, EventSystem (généré par Build HUD)
- `Prefabs/Player.prefab` — joueur : CharacterController, PlayerInputReader, PlayerStamina + StaminaHUD, PlayerHealth, PlayerMotor, PlayerCameraController, Main Camera (CinemachineBrain), VCam_Explore, CameraTarget, Flashlight, AnomalyProximity, PlayerInteractor, BoltPouch, BoltThrower + ThrowHand, BoltAutoPickup, TrajectoryPreview (généré par Build Player)
- `Scenes/TestRoom.unity` — salle de test de déplacement (+ BoltPool), géométrie sur Environment (générée par Build Test Room)
- `Scenes/TestRoom/NavMesh-TestRoom.asset` — NavMesh cuite de la salle de test (générée par Build Test Room)
- `Scenes/AnomalyField.unity` — champ d'anomalies à traverser en sondant (généré par Build Field)
- `ScriptableObjects/Anomalies/AnomalyConfig_{Gravity,WitchJelly,AngelHair}.asset` — volumes des anomalies du champ (créés par Build Field si absents)
- `Art/Models/Test/SM_TestCube.fbx` — cube de test de l'export FBX (généré par make_test_cube.py)
- `Art/Materials/WitchJelly.mat`, `Art/Materials/WitchJellySmoke.mat`, `Art/Materials/Exit.mat` — flaque de gelée, fumée de dissolution (URP Particles/Unlit, garde le shader dans le build) et marquage de sortie (créés par Build Field si absents)
- `ScriptableObjects/Player/PlayerMotorConfig.asset` — réglages de déplacement (créé par Build Player si absent)
- `ScriptableObjects/Player/CameraConfig.asset` — réglages caméra d'exploration, obstacles = Environment (créé par Build Player si absent)
- `ScriptableObjects/Items/FlashlightConfig.asset` — réglages de batterie de la lampe (créé par Build Player si absent)
- `ScriptableObjects/Items/BoltConfig.asset` — réglages des boulons lancés (créé par Build Test Room si absent)
- `ScriptableObjects/UI/FeedbackConfig.asset` — réglages du retour des dégâts (créé par Build HUD si absent)
- `ScriptableObjects/Items/Notes/Note_TestRoom.asset` — note de la salle de test (créée par Build Test Room si absente)
- `Settings/Harmont_URP.asset` — asset URP du projet (généré par Setup URP)
- `Settings/Harmont_URP_Renderer.asset` — Universal Renderer Forward+ (généré par Setup URP)
- `Settings/HarmontControls.inputactions` — Input Actions : maps Player (Move, Look, Run, Aim, Fire, ThrowBolt maintenu, Flashlight, ShoulderSwap, Interact, Inventory, Reload, Pause) et UI ; schémas Keyboard&Mouse et Gamepad
- `Tests/EditMode/Harmont.Tests.EditMode.asmdef` — tests EditMode (contrainte UNITY_INCLUDE_TESTS)
- `Tests/EditMode/EventBusTests.cs` — tests EditMode du bus : abonnement/publication, désabonnement, isolation par type
- `Tests/EditMode/BoltPouchTests.cs` — tests EditMode de BoltPouch : départ 20 / max 30, consommation, vide, plafond, ajouts nuls ou négatifs
- `Tests/EditMode/FbxExportTests.cs` — tests EditMode de l'import de SM_TestCube.fbx : rotation 0, échelle 1, cube 1 m origine au sol, flèche vers +Z
- `Tests/EditMode/PlayerHealthTests.cs` — tests EditMode de PlayerHealth : départ 100, dégâts + DamageTaken, dégâts nuls ignorés, mort unique à 0 PV, soin plafonné, pas de soin mort
- `Tests/PlayMode/Harmont.Tests.PlayMode.asmdef` — tests PlayMode (réf. Harmont.Runtime, Unity.InputSystem ; contrainte UNITY_INCLUDE_TESTS)
- `Tests/PlayMode/PlayerPlayModeTests.cs` — tests PlayMode du prefab Player (clavier/souris virtuels) : pas de traversée de mur, vitesses marche/course/visée ±5 %, batterie de lampe qui baisse allumée, lancer de boulon court/long (distances différentes) et annulation par Aim, compteur HUD qui suit chaque lancer et jauge de charge, ramassage (refus sacoche pleine) puis relance, mort (écran, état Dead, commandes bloquées, RetryRequested), reprise au dernier point de contrôle (position, PV, boulons, Playing), zone de dégâts 20 PV/s qui tue en 5 s ±0,5 puis reprise hors zone
- `Tests/PlayMode/AnomalyPlayModeTests.cs` — test PlayMode d'AnomalyBase : anomalie de test (layer Anomaly, trigger ≥ 1 m) qui journalise le boulon puis le joueur qui entre, reste et sort
- `Tests/PlayMode/AnomalyRegistryPlayModeTests.cs` — test PlayMode d'AnomalyRegistry : inscription/désinscription automatique, IsDangerous, contour du volume affiché puis masqué par F2 ; exactement un AnomalyVolumeDisplay après chargement d'une scène
- `Tests/PlayMode/GravityAnomalyPlayModeTests.cs` — test PlayMode du piège de GravityAnomaly : ressortir pendant la grâce à vitesse ralentie ne coûte aucun PV et rend la vitesse ; rester ne blesse pas avant 0,6 s puis tue en ~Max/35 s
- `Tests/PlayMode/TrajectoryPreviewPlayModeTests.cs` — test PlayMode : impact réel du boulon à moins de 0,25 m de l’impact prévu par TrajectoryPreview
- `Tests/PlayMode/TestRoomPlayModeTests.cs` — tests PlayMode dans la scène TestRoom chargée : cibles du couloir de lancer à 5, 10 et 15 m (couloir de 20 m), lancer qui consomme un boulon puis ramassage qui le rend, mort puis « Reprendre » qui restaure PV, boulons et position du point de contrôle
- `Tests/PlayMode/AnomalyFieldPlayModeTests.cs` — tests PlayMode dans la scène AnomalyField chargée : gravité, gelée et cheveux d'ange réagissent au boulon (capture, dissolution, prise) et au joueur (ralenti puis blessé, brûlé y compris après la sortie, immobilisé) ; mort dans une gravité puis « Reprendre » au point de contrôle sans dégât résiduel ; chemin sûr vérifié et parcouru jusqu'à la sortie sans dégât, aucun point de filament de cheveux d'ange dans la bande du chemin sûr (0,05 à 2 m)

using System.Collections.Generic;
using Harmont.AI;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Quests;
using Unity.AI.Navigation;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
#if HARMONT_URP
using Harmont.Core.Rendering;
using UnityEngine.Rendering.Universal;
#endif

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Scenes/Hub_BarBorscht.unity : intérieur du bar (Bar_Interior.fbx, colliders COL_ du modèle),
    /// suspensions ambrées au-dessus des tables et du comptoir, ambiance chaude (Volume_Harmont_Bar), porte
    /// fermée, NavMesh à la taille des personnages, Player à l'entrée et points d'apparition (SpawnPoints :
    /// entrée, retour de la décharge, barman, un client par table, un au comptoir). Contrôle à la construction : le joueur atteint
    /// chaque point et ne sort de la salle nulle part, la NavMesh relie tous les points. La porte est une
    /// SceneExit vers Harmont_Street, devant la façade du bar ; une porte de derrière, au bout du comptoir, mène à la
    /// décharge (S1_IndustrialDump), verrouillée tant que le contrat du Receleur n'est pas pris. La salle entière est une
    /// SafeZone (armes rangées, pas de Visiteur). Le Barman attend derrière le comptoir (DialogueNPC,
    /// Dial_Barman, et Dial_Barman_Photo pour Q09_TornPhoto), le Receleur à sa table (Dial_Fence*, selon la quête Q_Main_Act1 dont
    /// il fait avancer les étapes « contrat » et « retour » ; ShopManager sur Shop_Fence), Tomas à la sienne
    /// (Dial_Tomas*, selon Q01_PriceOfMilk dont il fait avancer les étapes ; après la
    /// vente, il marche jusqu'à la porte et ne revient plus : QuestAftermathNPC), Irina au bout du comptoir côté mur
    /// (Dial_Irina*, selon Q02_LastFrequency), Ilya contre le mur, entre les tables 2 et 4 (Dial_Ilya*, selon Q13_HangedStash), trois clients aux autres tables et au comptoir, dont l'accueil suit la morale
    /// (BarPatronNPC), comme l'atmosphère de la salle (HubAtmosphereController), qui joue aussi la musique et les sons du
    /// bar : murmures, verres au comptoir, radio au meuble à bouteilles. Un poste radio posé sur le comptoir
    /// (SaveRadio.prefab) sauvegarde la partie. Réexécutable.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class HubBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Hub";
        const string LogPrefix = "[Harmont] Build Hub : ";
        const string SceneFolder = "Assets/_Project/Scenes";
        public const string SceneName = "Hub_BarBorscht";
        public const string ScenePath = SceneFolder + "/" + SceneName + ".unity";
        const string NavMeshFolder = SceneFolder + "/" + SceneName;
        const string NavMeshPath = NavMeshFolder + "/NavMesh-" + SceneName + ".asset";
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string ModelPath = "Assets/_Project/Art/Models/Hub/Bar_Interior.fbx";
        const string MaterialsFolder = "Assets/_Project/Art/Materials";
        const string NightProfilePath = "Assets/_Project/Settings/Volume_Harmont_Night.asset";
        const string BarProfilePath = "Assets/_Project/Settings/Volume_Harmont_Bar.asset";
        const string AtmosphereConfigPath = "Assets/_Project/ScriptableObjects/Morale/HubAtmosphereConfig.asset";
        const string RetroLitShader = "Harmont/RetroLit";
        const string EnvironmentLayer = "Environment";
        const string NpcLayer = "NPC";
        const string BarmanName = "Barman";
        const string BarmanModelPath = "Assets/_Project/Art/Models/Characters/SK_Civil_Barman.fbx";
        const string FenceName = "Receleur";
        const string FenceModelPath = "Assets/_Project/Art/Models/Characters/SK_Civil_Receleur.fbx";
        const int FenceTable = 3;               // au fond de la salle, loin de la porte
        const int IgnoreRaycastLayer = 2;
        const float TableZoneRadius = 2.5f;     // portée d'interaction ; l'entrée, à 3 m du Receleur, reste hors de sa zone
        const string TomasName = "Tomas";
        const string TomasModelPath = "Assets/_Project/Art/Models/Characters/SK_Civil_Tomas.fbx";
        const int TomasTable = 2;               // près de la porte, à l'écart du Receleur
        const string IrinaName = "Irina";
        const string IrinaModelPath = "Assets/_Project/Art/Models/Characters/SK_Civil_Client3.fbx"; // provisoire : pas encore de modèle à elle
        const string IrinaSpawnId = "Spawn_Irina";
        const string IlyaName = "Ilya";
        const string IlyaModelPath = "Assets/_Project/Art/Models/Characters/SK_Stalker_NPC.fbx"; // provisoire : pas encore de modèle à lui
        const string IlyaMaskPart = "SK_Stalker_NPC_GasMask";
        const string IlyaSpawnId = "Spawn_Ilya";
        const int IlyaTableA = 2, IlyaTableB = 4; // debout entre ces deux tables, à l'écart de l'entrée
        const float IlyaWallDistance = 0.7f;
        const float IrinaWallDistance = 0.9f;   // du mur au bout du comptoir, au-delà du dernier tabouret
        const string LocomotionConfigPath = "Assets/_Project/ScriptableObjects/AI/NPCLocomotionConfig.asset";
        const float DoorstepDistance = 0.55f;   // devant la porte, là où Tomas disparaît en partant
        const string ClientModelFormat = "Assets/_Project/Art/Models/Characters/SK_Civil_Client{0}.fbx";
        const string CounterPatronSpawnId = "Spawn_Patron_Counter";
        static readonly string[] ClientSpawns = { TableSpawnName(1), CounterPatronSpawnId, TableSpawnName(4) };

        // Objets du modèle (gen_bar.py).
        const string RoomPart = "SM_Bar_Interior";
        const string DoorPart = "SM_Bar_Door";
        const string CounterPart = "SM_Bar_Counter";
        const string ShelvesPart = "SM_Bar_Shelves";
        const string TablePrefix = "SM_Bar_Table_";
        const int TableCount = 4;

        // Salle : intérieur de 9,8 × 7,8 m centré sur l'origine, 3 m sous plafond (gen_bar.py).
        const float InnerX = 4.9f;
        const float InnerZ = 3.9f;
        const float CeilingHeight = 3f;
        const float SafeZoneMargin = 0.5f;      // débord de la zone sûre de chaque côté de la salle

        // Lumière ambrée : suspensions (spot ombré vers le bas) et deux lueurs d'appoint sans ombre.
        static readonly Color AmberLight = new Color(1f, 0.74f, 0.44f);
        static readonly Color AmberAmbient = new Color(0.17f, 0.135f, 0.1f);
        static readonly Color GlassColor = new Color(0.02f, 0.025f, 0.035f);
        const float GlassSmoothness = 0.9f;
        const float LampHeight = 2.1f;
        const float LampIntensity = 9f;
        const float LampRange = 6f;
        const float LampSpotAngle = 140f;
        const float LampInnerSpotAngle = 60f;
        const float FillHeight = 2.3f;
        const float FillIntensity = 2.4f;
        const float FillRange = 8f;
        const float FillX = 2.5f;
        static readonly float[] CounterLampOffsets = { -2.2f, 0f, 2.2f };
        static readonly Vector3 ShadeSize = new Vector3(0.34f, 0.03f, 0.34f);
        const float BulbDiameter = 0.1f;
        const float CordDiameter = 0.015f;

        const float SoundHeight = 1.2f;         // verres et radio, à hauteur de comptoir

        const float SaveRadioOffset = 1.15f;    // du milieu du comptoir vers le passage : ni devant le barman, ni devant le client

        // Points d'apparition.
        public const string PlayerSpawnId = "Spawn_Player_Entrance";
        /// <summary>Retour de la décharge, devant la porte de derrière.</summary>
        public const string DumpSpawnId = "Spawn_Player_Dump";
        const string BarmanSpawnId = "Spawn_Barman";
        const string ExitPrompt = "Sortir";
        const float EntranceDistance = 1.2f;    // devant la porte

        // Porte de derrière : copie du battant de l'entrée, plaquée au mur du fond, entre le meuble à bouteilles et le coin.
        const string DumpDoorName = "SceneExit_Dump";
        const string DumpPrompt = "Aller à la décharge";
        const string DumpLockedPrompt = "Verrouillée : aucun contrat";
        const float DumpDoorRelief = 0.07f;     // du mur à l'axe du battant, devant le lambris
        const float DumpFrameWidth = 0.09f;
        const float DumpFrameDepth = 0.14f;
        const int FrameSeed = 12;

        const float PatronDistance = 1.4f;      // du centre de la table, vers l'allée
        const float CounterPatronOffset = 0.75f; // du milieu du comptoir vers la salle : accoudé, il laisse l'allée libre
        const float CounterPatronInset = 1.45f; // du bout du comptoir : contre le dernier tabouret, sans creux où se coincer

        // Joueur (PlayerMotorConfig) et PNJ : même gabarit.
        const float BodyRadius = 0.3f;
        const float BodyHeight = 1.8f;
        const float MaxStep = 0.3f;
        const float PlayerStepOffset = 0.05f;   // sol plat : à 0,3 m, le joueur monterait sur les tabourets puis les tables
        const float NavVoxelSize = 0.05f;
        const float NavMaxHeight = 1f;          // rien de marchable au-dessus (plafond, meubles hauts)
        const float NavMinRegionArea = 2f;      // écarte les dessus de comptoir et de tables

        // Contrôle du parcours.
        const float CellSize = 0.1f;
        const float FloodMargin = 2f;
        const float ReachTolerance = 0.15f;
        const float ProbeSkin = 0.02f;

        [MenuItem(MenuPath)]
        public static void Run()
        {
            int layer = LayerMask.NameToLayer(EnvironmentLayer);
            if (layer < 0)
            {
                Debug.LogError(LogPrefix + "layer Environment manquant (Tools/Harmont/Setup Project).");
                return;
            }
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (playerPrefab == null)
            {
                Debug.LogError(LogPrefix + $"{PlayerPrefabPath} introuvable (Tools/Harmont/Build Player).");
                return;
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null)
            {
                Debug.LogError(LogPrefix + $"{ModelPath} introuvable (Blender/Scripts/gen_bar.py).");
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            TestRoomBuilder.EnsureFolder(SceneFolder);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = AmberAmbient;
            RenderSettings.skybox = null;

            var environment = new GameObject("Environment") { layer = layer }.transform;
            Transform bar = BuildBar(model, environment, layer);
            if (bar == null) return;
            BuildLights(bar, environment, layer);
            if (!BuildVolumes()) return;
            BuildAtmosphere(bar);
            BuildSafeZone();

            QuestData contract = MainQuestBuilder.SaveAct1();
            if (contract == null) return; // erreur déjà signalée
            QuestData milk = PriceOfMilkBuilder.Save();
            if (milk == null) return;
            QuestData frequency = LastFrequencyBuilder.Save();
            if (frequency == null) return;
            QuestData photo = TornPhotoBuilder.Save();
            if (photo == null) return;
            QuestData stash = HangedStashBuilder.Save();
            if (stash == null) return;
            Transform dumpDoor = BuildDumpDoor(bar, environment, layer);
            Physics.SyncTransforms();
            List<Transform> spawns = BuildSpawnPoints(bar, dumpDoor);
            if (!BuildExit(bar, spawns[0])) return;
            BuildDumpExit(dumpDoor, spawns.Find(s => s.name == DumpSpawnId), contract);
            BakeNavMesh(environment.gameObject, layer);
            bool walkable = CheckWalkable(spawns) & CheckNavMesh(spawns);
            // Après les contrôles : leurs colliders occupent leurs points d'apparition.
            DialogueOption[] barmanDialogues = TornPhotoBuilder.SaveBarman(photo);
            if (barmanDialogues == null) return;
            GameObject barman = BuildPatron(BarmanName, BarmanModelPath, spawns.Find(s => s.name == BarmanSpawnId),
                barmanDialogues[0].dialogue);
            if (!barman) return;
            barman.GetComponent<DialogueNPC>().Setup(barmanDialogues);
            BuildPhotoTriggers(barman, photo);
            ShopData fenceShop = ShopsBuilder.LoadOrCreateFence();
            DialogueOption[] fenceDialogues = BarDialoguesBuilder.SaveFence(contract);
            if (fenceShop == null || fenceDialogues == null) return; // erreur déjà signalée
            GameObject fence = BuildPatron(FenceName, FenceModelPath, spawns.Find(s => s.name == TableSpawnName(FenceTable)),
                fenceDialogues[0].dialogue);
            if (!fence) return;
            fence.GetComponent<DialogueNPC>().Setup(fenceDialogues);
            BuildContractTriggers(fence, contract);
            fence.AddComponent<ShopManager>().Initialize(fenceShop);
            DialogueOption[] tomasDialogues = BarDialoguesBuilder.SaveTomas(milk);
            if (tomasDialogues == null) return;
            GameObject tomas = BuildPatron(TomasName, TomasModelPath, spawns.Find(s => s.name == TableSpawnName(TomasTable)),
                tomasDialogues[0].dialogue);
            if (!tomas) return;
            tomas.GetComponent<DialogueNPC>().Setup(tomasDialogues);
            BuildMilkTriggers(tomas, milk);
            if (!BuildMilkAftermath(tomas, bar)) return;
            DialogueOption[] irinaDialogues = BarDialoguesBuilder.SaveIrina(frequency);
            if (irinaDialogues == null) return;
            GameObject irina = BuildPatron(IrinaName, IrinaModelPath, spawns.Find(s => s.name == IrinaSpawnId), irinaDialogues[0].dialogue);
            if (!irina) return;
            irina.GetComponent<DialogueNPC>().Setup(irinaDialogues);
            BuildFrequencyTriggers(irina, frequency);
            DialogueOption[] ilyaDialogues = HangedStashBuilder.SaveIlya(stash);
            if (ilyaDialogues == null) return;
            GameObject ilya = BuildPatron(IlyaName, IlyaModelPath, spawns.Find(s => s.name == IlyaSpawnId), ilyaDialogues[0].dialogue);
            if (!ilya) return;
            ilya.GetComponent<DialogueNPC>().Setup(ilyaDialogues);
            Transform mask = Find(ilya.transform, IlyaMaskPart);
            if (mask != null) mask.gameObject.SetActive(false); // à visage découvert au bar
            BuildTableZone("QuestZone_Ilya", ilya, stash, HangedStashBuilder.IlyaPlaceTarget);
            if (!BuildClients(spawns)) return;
            if (!BuildSaveRadio(bar)) return;

            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab, scene);
            player.transform.SetPositionAndRotation(spawns[0].position, spawns[0].rotation);
            player.GetComponent<CharacterController>().stepOffset = PlayerStepOffset;
            TestRoomBuilder.BuildPersistentRoot(player);
            TestRoomBuilder.BuildBoltPool();

            TestRoomBuilder.AssignUniqueIds(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                Debug.LogError(LogPrefix + $"échec de l'enregistrement de {ScenePath}.");
                return;
            }
            AddToBuildScenes();
            AssetDatabase.SaveAssets();
            if (walkable) Debug.Log(LogPrefix + $"{ScenePath} généré, {spawns.Count} points d'apparition atteints, salle close.");
        }

        // --- Bar ----------------------------------------------------------------------------------

        /// <summary>Instance du modèle, matériaux par partie ; seul le décor fixe est statique. Null si incomplet.</summary>
        static Transform BuildBar(GameObject model, Transform parent, int layer)
        {
            Material plaster = BarSurface("Plaster");
            Material wood = BarSurface("Wood");
            Material metal = BarSurface("RustedMetal");
            if (plaster == null || wood == null || metal == null) return null;
            Material bottles = LoadOrCreate("BarBottles", () => VertexColored(new Material(Shader.Find(RetroLitShader))));
            Material glass = LoadOrCreate("BarInteriorGlass", () =>
            {
                var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                material.SetColor("_BaseColor", GlassColor);
                material.SetFloat("_Smoothness", GlassSmoothness);
                return material;
            });

            var bar = ((GameObject)PrefabUtility.InstantiatePrefab(model, parent)).transform;
            foreach (string part in new[] { RoomPart, DoorPart, CounterPart, ShelvesPart })
            {
                if (Find(bar, part) != null) continue;
                Debug.LogError(LogPrefix + $"objet {part} absent de {ModelPath}.");
                return null;
            }
            for (int i = 1; i <= TableCount; i++)
            {
                if (Find(bar, TableName(i)) != null) continue;
                Debug.LogError(LogPrefix + $"objet {TableName(i)} absent de {ModelPath}.");
                return null;
            }

            foreach (Transform t in bar.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            foreach (Transform t in Find(bar, RoomPart).GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            foreach (var renderer in bar.GetComponentsInChildren<MeshRenderer>(true))
            {
                string part = renderer.name;
                bool isGlass = part.EndsWith("Glass");
                renderer.sharedMaterial = isGlass ? glass
                    : part.EndsWith("Bottles") ? bottles
                    : part.EndsWith("Metal") ? metal
                    : part == RoomPart || part.EndsWith("Ceiling") ? plaster
                    : wood;
                if (isGlass) renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            return bar;
        }

        static string TableName(int index) => $"{TablePrefix}{index:00}";

        static string TableSpawnName(int index) => $"Spawn_Patron_Table_{index:00}";

        static Transform Find(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        static Bounds PartBounds(Transform bar, string name) => Find(bar, name).GetComponent<MeshRenderer>().bounds;

        /// <summary>Copie de M_&lt;nom&gt; avec l'ombrage ambiant et les teintes du modèle (couleurs de sommet).</summary>
        static Material BarSurface(string name)
        {
            var source = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/M_{name}.mat");
            if (source != null) return LoadOrCreate("Bar" + name, () => VertexColored(new Material(source)));
            Debug.LogError(LogPrefix + $"M_{name} manquant (Tools/Harmont/Build Materials).");
            return null;
        }

        static Material VertexColored(Material material)
        {
            material.SetFloat("_UseVertexColor", 1f);
            return material;
        }

        static Material LoadOrCreate(string name, System.Func<Material> create)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = create();
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        // --- Lumière ------------------------------------------------------------------------------

        /// <summary>Une suspension par table, trois au-dessus du comptoir, deux lueurs d'appoint pour les murs.</summary>
        static void BuildLights(Transform bar, Transform parent, int layer)
        {
            var group = new GameObject("Lights") { layer = layer }.transform;
            group.SetParent(parent, false);
            Material shade = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/M_RustedMetal.mat");
            Material bulb = LoadOrCreate("BarLampBulb", () =>
            {
                var material = new Material(Shader.Find(RetroLitShader));
                material.SetColor("_BaseColor", AmberLight);
                material.SetColor("_EmissionColor", AmberLight * 3f);
                return material;
            });

            for (int i = 1; i <= TableCount; i++)
                BuildLamp($"Lamp_Table_{i:00}", group, layer, Find(bar, TableName(i)).position, shade, bulb);

            Vector3 counter = PartBounds(bar, CounterPart).center;
            for (int i = 0; i < CounterLampOffsets.Length; i++)
                BuildLamp($"Lamp_Counter_{i + 1:00}", group, layer, counter + Vector3.right * CounterLampOffsets[i], shade, bulb);

            foreach (int side in new[] { -1, 1 })
            {
                Light fill = CreateLight(side < 0 ? "Fill_West" : "Fill_East", group, new Vector3(side * FillX, FillHeight, 0f));
                fill.type = LightType.Point;
                fill.intensity = FillIntensity;
                fill.range = FillRange;
                fill.shadows = LightShadows.None;
            }
        }

        static void BuildLamp(string name, Transform parent, int layer, Vector3 above, Material shade, Material bulb)
        {
            var lamp = new GameObject(name) { layer = layer }.transform;
            lamp.SetParent(parent, false);
            lamp.position = new Vector3(above.x, LampHeight, above.z);

            float cord = CeilingHeight - LampHeight;
            // Le cylindre de Unity fait 2 m de haut : échelle Y = demi-hauteur.
            LampPart("Cord", PrimitiveType.Cylinder, lamp, layer, shade, cord * 0.5f, new Vector3(CordDiameter, cord * 0.5f, CordDiameter));
            LampPart("Shade", PrimitiveType.Cylinder, lamp, layer, shade, 0f, ShadeSize);
            LampPart("Bulb", PrimitiveType.Sphere, lamp, layer, bulb, -ShadeSize.y - BulbDiameter * 0.4f, Vector3.one * BulbDiameter);

            Light light = CreateLight("Light", lamp, lamp.position + Vector3.down * (ShadeSize.y + BulbDiameter));
            light.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            light.type = LightType.Spot;
            light.spotAngle = LampSpotAngle;
            light.innerSpotAngle = LampInnerSpotAngle;
            light.intensity = LampIntensity;
            light.range = LampRange;
            light.shadows = LightShadows.Soft;
#if HARMONT_URP
            // Résolution moyenne : les ombres des sept suspensions tiennent dans l'atlas.
            var data = new SerializedObject(light.GetUniversalAdditionalLightData());
            data.FindProperty("m_AdditionalLightsShadowResolutionTier").intValue =
                UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierMedium;
            data.ApplyModifiedPropertiesWithoutUndo();
#endif
        }

        static void LampPart(string name, PrimitiveType type, Transform lamp, int layer, Material material, float height, Vector3 scale)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>()); // hors de portée du joueur
            go.name = name;
            go.layer = layer;
            go.isStatic = true;
            go.transform.SetParent(lamp, false);
            go.transform.localPosition = Vector3.up * height;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        static Light CreateLight(string name, Transform parent, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            var light = go.AddComponent<Light>();
            light.color = AmberLight;
            return light;
        }

        /// <summary>Profil de nuit, corrigé pour l'intérieur par le profil du bar (créé si absent).</summary>
        static bool BuildVolumes()
        {
#if HARMONT_URP
            var night = AssetDatabase.LoadAssetAtPath<VolumeProfile>(NightProfilePath);
            if (night == null)
            {
                NightVolumeBuilder.Run();
                night = AssetDatabase.LoadAssetAtPath<VolumeProfile>(NightProfilePath);
            }
            if (night == null)
            {
                Debug.LogError(LogPrefix + $"{NightProfilePath} introuvable.");
                return false;
            }
            AddVolume("NightVolume", night, 0f);
            AddVolume("BarVolume", LoadOrCreateBarProfile(), 10f);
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

        /// <summary>Balance chaude, couleurs moins éteintes que dehors, fumée légère.</summary>
        static VolumeProfile LoadOrCreateBarProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(BarProfilePath);
            if (profile != null) return profile;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, BarProfilePath);

            var white = AddOverride<WhiteBalance>(profile);
            white.temperature.Override(0f);
            white.tint.Override(0f);
            var color = AddOverride<ColorAdjustments>(profile);
            color.saturation.Override(-8f);
            var fog = AddOverride<VolumetricFogVolume>(profile);
            fog.density.Override(0.006f);
            fog.color.Override(new Color(0.5f, 0.42f, 0.32f));
            fog.additionalLightsScattering.Override(0.35f);
            fog.heightFalloff.Override(0f);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        static T AddOverride<T>(VolumeProfile profile) where T : VolumeComponent
        {
            // Rien n'est surchargé par défaut : seules les valeurs posées ci-dessus priment sur la nuit.
            T component = profile.Add<T>();
            component.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(component, profile);
            return component;
        }
#endif

        /// <summary>Teinte et musique du bar selon la morale ; réglages créés s'ils sont absents.</summary>
        static void BuildAtmosphere(Transform bar)
        {
            var config = AssetDatabase.LoadAssetAtPath<HubAtmosphereConfig>(AtmosphereConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<HubAtmosphereConfig>();
                AssetDatabase.CreateAsset(config, AtmosphereConfigPath);
            }
            EditorUtility.SetDirty(config); // écrit dans l'asset les réglages ajoutés depuis sa création
            Transform atmosphere = new GameObject("HubAtmosphere").transform;
            Transform AddPoint(string name, string part)
            {
                Transform point = new GameObject(name).transform;
                point.SetParent(atmosphere, false);
                Bounds bounds = PartBounds(bar, part);
                point.position = new Vector3(bounds.center.x, SoundHeight, bounds.center.z);
                return point;
            }
            var data = new SerializedObject(atmosphere.gameObject.AddComponent<HubAtmosphereController>());
            data.FindProperty("config").objectReferenceValue = config;
            data.FindProperty("glassesPoint").objectReferenceValue = AddPoint("Sound_Glasses", CounterPart);
            data.FindProperty("radioPoint").objectReferenceValue = AddPoint("Sound_Radio", ShelvesPart);
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Zone sûre couvrant toute la salle, avec un débord dans les murs, le sol et le plafond.</summary>
        static void BuildSafeZone()
        {
            var zone = new GameObject("SafeZone").AddComponent<SafeZone>();
            zone.transform.position = Vector3.up * (CeilingHeight * 0.5f);
            var data = new SerializedObject(zone);
            data.FindProperty("size").vector3Value =
                new Vector3(InnerX * 2f, CeilingHeight, InnerZ * 2f) + Vector3.one * (SafeZoneMargin * 2f);
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        // --- Points d'apparition et NavMesh -------------------------------------------------------

        /// <summary>Repères au sol, orientés, déduits des portes, du comptoir et des tables ; l'entrée en premier.</summary>
        static List<Transform> BuildSpawnPoints(Transform bar, Transform dumpDoor)
        {
            var group = new GameObject("SpawnPoints").transform;
            var spawns = new List<Transform>();
            void Add(string name, Vector3 position, Vector3 lookAt)
            {
                var spawn = new GameObject(name).transform;
                spawn.SetParent(group, false);
                position.y = 0f;
                lookAt.y = 0f;
                spawn.SetPositionAndRotation(position, Quaternion.LookRotation(lookAt - position));
                spawns.Add(spawn);
            }

            Vector3 door = PartBounds(bar, DoorPart).center;
            Bounds counter = PartBounds(bar, CounterPart);
            Bounds shelves = PartBounds(bar, ShelvesPart);
            float roomSide = Mathf.Sign(door.z - counter.center.z); // la salle est entre la porte et le comptoir

            Add(PlayerSpawnId, door - Vector3.forward * (roomSide * EntranceDistance), counter.center);
            Vector3 back = dumpDoor.position + Vector3.forward * (roomSide * EntranceDistance);
            Add(DumpSpawnId, back, back + Vector3.forward * roomSide);
            // Arrivées du joueur depuis une autre scène (SceneTransitionManager).
            foreach (Transform arrival in spawns)
            {
                var point = new SerializedObject(arrival.gameObject.AddComponent<SpawnPoint>());
                point.FindProperty("id").stringValue = arrival.name;
                point.ApplyModifiedPropertiesWithoutUndo();
            }

            // Barman : au milieu du passage entre le comptoir et le meuble à bouteilles.
            float counterBack = counter.center.z - roomSide * counter.extents.z;
            float shelvesFront = shelves.center.z + roomSide * shelves.extents.z;
            var barman = new Vector3(counter.center.x, 0f, (counterBack + shelvesFront) * 0.5f);
            Add(BarmanSpawnId, barman, barman + Vector3.forward * roomSide);

            // Client debout au bout du comptoir côté passage, là où il n'y a pas de tabouret.
            float openSide = Mathf.Sign(-counter.center.x);
            var atCounter = new Vector3(counter.center.x + openSide * (counter.extents.x - CounterPatronInset), 0f,
                counter.center.z + roomSide * CounterPatronOffset);
            Add(CounterPatronSpawnId, atCounter, atCounter - Vector3.forward * roomSide);

            // Irina : à l'autre bout, entre le dernier tabouret et le mur.
            var atWall = new Vector3(-openSide * (InnerX - IrinaWallDistance), 0f, atCounter.z);
            Add(IrinaSpawnId, atWall, atWall - Vector3.forward * roomSide);

            // Ilya : adossé au mur, entre deux tables, face à la salle.
            Vector3 between = (Find(bar, TableName(IlyaTableA)).position + Find(bar, TableName(IlyaTableB)).position) * 0.5f;
            var aside = new Vector3(Mathf.Sign(between.x) * (InnerX - IlyaWallDistance), 0f, between.z);
            Add(IlyaSpawnId, aside, aside - Vector3.right * Mathf.Sign(aside.x));

            for (int i = 1; i <= TableCount; i++)
            {
                Vector3 table = Find(bar, TableName(i)).position;
                Add(TableSpawnName(i), table - Vector3.right * (Mathf.Sign(table.x) * PatronDistance), table);
            }
            return spawns;
        }

        /// <summary>Habitué debout à son point d'apparition, au repos (AC_Player), qui ouvre son dialogue ; null si incomplet.</summary>
        internal static GameObject BuildPatron(string name, string modelPath, Transform spawn, DialogueData dialogue)
        {
            int layer = LayerMask.NameToLayer(NpcLayer);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(modelPath);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(AnimatorBuilder.ControllerPath);
            if (layer < 0 || model == null || avatar == null || controller == null || dialogue == null)
            {
                Debug.LogError(LogPrefix + $"{name} : layer {NpcLayer} (Setup Project), {modelPath} (gen_stalker.py), "
                    + $"{AnimatorBuilder.ControllerPath} (Build Animator) ou dialogue manquant.");
                return null;
            }

            var root = new GameObject(name);
            root.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
            var body = root.AddComponent<CapsuleCollider>();
            body.center = Vector3.up * (BodyHeight * 0.5f);
            body.height = BodyHeight;
            body.radius = BodyRadius;
            root.AddComponent<DialogueNPC>().Setup(QuestBuilderUtil.Option(dialogue, 0));

            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            go.name = "Model";
            go.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            if (!go.TryGetComponent(out Animator animator)) animator = go.AddComponent<Animator>();
            animator.avatar = avatar;
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;

            foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            return root;
        }

        /// <summary>Étapes de la quête principale au bar : dialogue conclu avec le Receleur, puis retour à sa table.</summary>
        static void BuildContractTriggers(GameObject fence, QuestData contract)
        {
            fence.AddComponent<QuestTrigger>().Setup(contract, QuestStepType.Talk, MainQuestBuilder.FenceTarget);

            BuildTableZone("QuestZone_Fence", fence, contract, MainQuestBuilder.FenceTableTarget);
        }

        /// <summary>
        /// Étapes de Q01 au bar : promesse à Tomas, boîte en poche (où qu'elle ait été trouvée), puis retour à sa table.
        /// </summary>
        static void BuildMilkTriggers(GameObject tomas, QuestData milk)
        {
            tomas.AddComponent<QuestTrigger>().Setup(milk, QuestStepType.Talk, PriceOfMilkBuilder.TomasTarget);
            new GameObject("QuestCollect_MedicineBox").AddComponent<QuestTrigger>().Setup(milk, QuestStepType.Collect);
            BuildTableZone("QuestZone_Tomas", tomas, milk, PriceOfMilkBuilder.TomasTableTarget);
        }

        /// <summary>Étapes de Q02 au bar : PDA en poche (il démarre aussi la quête), puis retour près d'Irina ; le signal est à la décharge.</summary>
        static void BuildFrequencyTriggers(GameObject irina, QuestData frequency)
        {
            new GameObject("QuestCollect_PDA_Marek").AddComponent<QuestTrigger>().Setup(frequency, QuestStepType.Collect, newStartsQuest: true);
            BuildTableZone("QuestZone_Irina", irina, frequency, LastFrequencyBuilder.IrinaPlaceTarget);
        }

        /// <summary>Étapes de Q09 au bar : moitiés en poche (la première démarre aussi la quête), puis photo montrée au Barman.</summary>
        static void BuildPhotoTriggers(GameObject barman, QuestData photo)
        {
            new GameObject("QuestCollect_TornPhoto").AddComponent<QuestTrigger>().Setup(photo, QuestStepType.Collect, newStartsQuest: true);
            barman.AddComponent<QuestTrigger>().Setup(photo, QuestStepType.Talk, TornPhotoBuilder.BarmanTarget);
        }

        /// <summary>Suites de Q01 : boîte vendue, Tomas sort par la porte ; donnée, il a des nouvelles de Léna à la visite suivante.</summary>
        static bool BuildMilkAftermath(GameObject tomas, Transform bar)
        {
            var config = AssetDatabase.LoadAssetAtPath<NPCLocomotionConfig>(LocomotionConfigPath);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(AnimatorBuilder.ControllerPath);
            if (config == null || !AnimatorBuilder.TryReadNaturalSpeeds(controller, out Vector4 walkSpeeds, out Vector4 runSpeeds))
            {
                Debug.LogError(LogPrefix + $"{LocomotionConfigPath} (Build NPC Stalker) ou vitesses d'AC_Player (Build Animator) manquants.");
                return false;
            }

            // Marche coupée jusqu'au départ : attablé, il ne bouge pas.
            var agent = tomas.AddComponent<NavMeshAgent>();
            agent.radius = BodyRadius;
            agent.height = BodyHeight;
            agent.baseOffset = 0f;
            agent.enabled = false;
            var locomotion = tomas.AddComponent<NPCLocomotion>();
            var walk = new SerializedObject(locomotion);
            walk.FindProperty("config").objectReferenceValue = config;
            walk.FindProperty("animator").objectReferenceValue = tomas.GetComponentInChildren<Animator>();
            walk.FindProperty("walkSpeeds").vector4Value = walkSpeeds;
            walk.FindProperty("runSpeeds").vector4Value = runSpeeds;
            walk.ApplyModifiedPropertiesWithoutUndo();
            locomotion.enabled = false;

            Vector3 door = PartBounds(bar, DoorPart).center;
            Transform exit = new GameObject("Exit_Tomas").transform;
            exit.position = new Vector3(door.x, 0f, door.z - Mathf.Sign(door.z) * DoorstepDistance);
            var aftermath = new SerializedObject(tomas.AddComponent<QuestAftermathNPC>());
            aftermath.FindProperty("leaveFlag").stringValue = BarDialoguesBuilder.MedicineSoldFlag;
            aftermath.FindProperty("waitFlag").stringValue = BarDialoguesBuilder.MedicineGivenFlag;
            aftermath.FindProperty("laterFlag").stringValue = BarDialoguesBuilder.DaughterBetterFlag;
            aftermath.FindProperty("exit").objectReferenceValue = exit;
            aftermath.FindProperty("locomotion").objectReferenceValue = locomotion;
            aftermath.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        /// <summary>Zone autour d'un attablé, qui franchit l'étape Reach visant <paramref name="target"/>.</summary>
        static void BuildTableZone(string name, GameObject patron, QuestData quest, string target)
        {
            var zone = new GameObject(name) { layer = IgnoreRaycastLayer };
            zone.transform.position = patron.transform.position + Vector3.up * (BodyHeight * 0.5f);
            var table = zone.AddComponent<SphereCollider>();
            table.isTrigger = true;
            table.radius = TableZoneRadius;
            zone.AddComponent<QuestTrigger>().Setup(quest, QuestStepType.Reach, target);
        }

        /// <summary>Client1 à Client3, chacun avec un dialogue par état moral (BarPatronNPC).</summary>
        static bool BuildClients(List<Transform> spawns)
        {
            BarDialoguesBuilder.PatronDialogues[] clients = BarDialoguesBuilder.SaveClients();
            for (int i = 0; i < clients.Length; i++)
            {
                BarDialoguesBuilder.PatronDialogues dialogues = clients[i];
                if (!dialogues.IsComplete) return false; // erreur déjà signalée par SaveDialogue
                string spawnName = ClientSpawns[i];
                GameObject client = BuildPatron($"Client{i + 1}", string.Format(ClientModelFormat, i + 1),
                    spawns.Find(s => s.name == spawnName), dialogues.medium);
                if (client == null) return false;
                client.AddComponent<BarPatronNPC>().Setup(dialogues.high, dialogues.medium, dialogues.low);
            }
            return true;
        }

        /// <summary>Poste radio de sauvegarde posé sur le comptoir, façade vers la salle.</summary>
        static bool BuildSaveRadio(Transform bar)
        {
            GameObject prefab = SaveRadioBuilder.Build();
            if (prefab == null) return false; // erreur déjà signalée
            Bounds counter = PartBounds(bar, CounterPart);
            float roomSide = Mathf.Sign(PartBounds(bar, DoorPart).center.z - counter.center.z);
            float openSide = Mathf.Sign(-counter.center.x);
            var radio = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            radio.transform.SetPositionAndRotation(
                new Vector3(counter.center.x + openSide * SaveRadioOffset, counter.max.y, counter.center.z),
                Quaternion.LookRotation(Vector3.forward * roomSide));
            return true;
        }

        /// <summary>La porte (collider du battant) ramène dans la rue, devant la façade du bar.</summary>
        static bool BuildExit(Transform bar, Transform entrance)
        {
            var leaf = Find(bar, DoorPart).GetComponentInChildren<Collider>();
            if (leaf == null)
            {
                Debug.LogError(LogPrefix + $"collider de {DoorPart} absent de {ModelPath}.");
                return false;
            }
            AddDoorExit(leaf, HarmontStreetBuilder.SceneName, HarmontStreetBuilder.BarSpawnId, ExitPrompt, entrance)
                .ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        /// <summary>SceneExit en mode porte sur ce battant ; à l'appelant d'appliquer les réglages.</summary>
        static SerializedObject AddDoorExit(Collider leaf, string scene, string spawnId, string prompt, Transform front)
        {
            var exit = new SerializedObject(leaf.gameObject.AddComponent<SceneExit>());
            exit.FindProperty("targetScene").stringValue = scene;
            exit.FindProperty("targetSpawnId").stringValue = spawnId;
            exit.FindProperty("mode").enumValueIndex = (int)SceneExitMode.Door;
            exit.FindProperty("prompt").stringValue = prompt;
            exit.FindProperty("spawnPoint").objectReferenceValue = front;
            return exit;
        }

        /// <summary>
        /// Porte de derrière et son cadre, au bout ouvert du comptoir ; la racine est au sol, contre le mur du fond, au
        /// milieu du battant. Un seul collider couvre battant et cadre, sinon le cadre, en saillie, masquerait la porte au réticule.
        /// À appeler avant BuildExit : le battant copié ne porte pas encore de SceneExit.
        /// </summary>
        static Transform BuildDumpDoor(Transform bar, Transform parent, int layer)
        {
            Bounds counter = PartBounds(bar, CounterPart);
            Bounds shelves = PartBounds(bar, ShelvesPart);
            float roomSide = Mathf.Sign(PartBounds(bar, DoorPart).center.z - counter.center.z);
            float openSide = Mathf.Sign(-counter.center.x);
            float shelvesEnd = shelves.center.x + openSide * shelves.extents.x;

            var root = new GameObject(DumpDoorName) { layer = layer }.transform;
            root.SetParent(parent, false);
            root.position = new Vector3((shelvesEnd + openSide * InnerX) * 0.5f, 0f, -roomSide * InnerZ);

            // La face intérieure de l'entrée regarde le fond : un demi-tour la tourne vers la salle.
            Transform source = Find(bar, DoorPart);
            Transform leaf = Object.Instantiate(source.gameObject, root).transform;
            leaf.name = "Leaf";
            leaf.rotation = Quaternion.Euler(0f, 180f, 0f) * source.rotation;
            Bounds bounds = leaf.GetComponent<MeshRenderer>().bounds;
            Vector3 axis = root.position + Vector3.forward * (roomSide * DumpDoorRelief);
            leaf.position += new Vector3(axis.x - bounds.center.x, 0f, axis.z - bounds.center.z);

            Material wood = leaf.GetComponent<MeshRenderer>().sharedMaterial;
            float side = bounds.extents.x + DumpFrameWidth * 0.5f;
            float depth = roomSide * DumpFrameDepth * 0.5f;
            var post = new Vector3(DumpFrameWidth, bounds.max.y, DumpFrameDepth);
            Frame("Frame_L", new Vector3(-side, bounds.max.y * 0.5f, depth), post);
            Frame("Frame_R", new Vector3(side, bounds.max.y * 0.5f, depth), post);
            Frame("Frame_Top", new Vector3(0f, bounds.max.y + DumpFrameWidth * 0.5f, depth),
                new Vector3((side + DumpFrameWidth * 0.5f) * 2f, DumpFrameWidth, DumpFrameDepth));

            foreach (Collider part in root.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(part);
            var box = root.gameObject.AddComponent<BoxCollider>();
            box.size = new Vector3((side + DumpFrameWidth * 0.5f) * 2f, bounds.max.y + DumpFrameWidth, DumpFrameDepth);
            box.center = new Vector3(0f, box.size.y * 0.5f, depth);
            return root;

            void Frame(string name, Vector3 local, Vector3 size) => SurfaceMeshFactory.Create(name, root, layer, wood,
                root.TransformPoint(local), size, SurfaceTurns.Half, FrameSeed);
        }

        /// <summary>La porte de derrière mène à l'arrivée de la décharge, une fois le contrat pris.</summary>
        static void BuildDumpExit(Transform door, Transform front, QuestData contract)
        {
            SerializedObject exit = AddDoorExit(door.GetComponent<Collider>(), Sector1Builder.SceneName,
                Sector1Builder.EntranceSpawnId, DumpPrompt, front);
            exit.FindProperty("requiredQuest").objectReferenceValue = contract;
            exit.FindProperty("lockedPrompt").stringValue = DumpLockedPrompt;
            exit.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// NavMesh des colliders du bar, au rayon des personnages (0,3 m) et non à celui de l'agent du projet
        /// (0,5 m), qui fermerait le passage du barman.
        /// </summary>
        static void BakeNavMesh(GameObject environment, int layer)
        {
            var surface = environment.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = 1 << layer;

            NavMeshBuildSettings settings = surface.GetBuildSettings();
            settings.agentRadius = BodyRadius;
            settings.agentHeight = BodyHeight;
            settings.agentClimb = MaxStep;
            settings.minRegionArea = NavMinRegionArea;
            settings.overrideVoxelSize = true;
            settings.voxelSize = NavVoxelSize;

            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(environment.transform, surface.layerMask, surface.useGeometry, 0,
                new List<NavMeshBuildMarkup>(), sources);
            var bounds = new Bounds();
            bounds.SetMinMax(new Vector3(-InnerX, -0.5f, -InnerZ), new Vector3(InnerX, NavMaxHeight, InnerZ));
            NavMeshData data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            data.name = "NavMesh-" + SceneName;

            TestRoomBuilder.EnsureFolder(NavMeshFolder);
            AssetDatabase.DeleteAsset(NavMeshPath);
            AssetDatabase.CreateAsset(data, NavMeshPath);
            surface.navMeshData = data;
            surface.AddData();
        }

        // --- Contrôles ----------------------------------------------------------------------------

        /// <summary>
        /// Inonde le sol depuis l'entrée par pas de 10 cm, avec la capsule du joueur balayée d'une case à
        /// l'autre : chaque point d'apparition doit être atteint et aucune case hors des murs ne doit l'être.
        /// </summary>
        static bool CheckWalkable(List<Transform> spawns)
        {
            const QueryTriggerInteraction ignore = QueryTriggerInteraction.Ignore;
            Vector3 low = Vector3.up * (BodyRadius + ProbeSkin);
            Vector3 high = Vector3.up * (BodyHeight - BodyRadius);
            Vector3 start = spawns[0].position;
            if (Physics.CheckCapsule(start + low, start + high, BodyRadius, ~0, ignore))
            {
                Debug.LogError(LogPrefix + "l'entrée est obstruée.");
                return false;
            }

            var directions = new[] { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };
            Vector3 Cell(Vector2Int c) => start + new Vector3(c.x * CellSize, 0f, c.y * CellSize);
            var seen = new HashSet<Vector2Int> { Vector2Int.zero };
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(Vector2Int.zero);
            bool ok = true;
            while (queue.Count > 0)
            {
                Vector2Int cell = queue.Dequeue();
                Vector3 from = Cell(cell);
                if (Mathf.Abs(from.x) > InnerX - BodyRadius + ProbeSkin || Mathf.Abs(from.z) > InnerZ - BodyRadius + ProbeSkin)
                {
                    Debug.LogError(LogPrefix + $"le joueur traverse un mur en ({from.x:0.0}, {from.z:0.0}).");
                    ok = false;
                    if (Mathf.Abs(from.x) > InnerX + FloodMargin || Mathf.Abs(from.z) > InnerZ + FloodMargin) return false;
                }
                if (!Physics.Raycast(from + Vector3.up, Vector3.down, out RaycastHit ground, 2f, ~0, ignore)
                    || Mathf.Abs(ground.point.y) > ProbeSkin)
                {
                    Debug.LogError(LogPrefix + $"sol absent ou inégal en ({from.x:0.0}, {from.z:0.0}).");
                    return false;
                }
                foreach (Vector2Int d in directions)
                {
                    Vector2Int next = cell + d;
                    if (seen.Contains(next)) continue;
                    Vector3 to = Cell(next);
                    if (Physics.CapsuleCast(from + low, from + high, BodyRadius, to - from, CellSize, ~0, ignore)
                        || Physics.CheckCapsule(to + low, to + high, BodyRadius, ~0, ignore)) continue;
                    seen.Add(next);
                    queue.Enqueue(next);
                }
            }

            foreach (Transform spawn in spawns)
            {
                Vector3 p = spawn.position;
                bool free = !Physics.CheckCapsule(p + low, p + high, BodyRadius, ~0, ignore);
                float nearest = float.MaxValue;
                foreach (Vector2Int cell in seen) nearest = Mathf.Min(nearest, Vector3.Distance(Cell(cell), p));
                if (free && nearest <= ReachTolerance) continue;
                Debug.LogError(LogPrefix + $"{spawn.name} {(free ? $"inaccessible (à {nearest:0.00} m)" : "obstrué")}.", spawn);
                ok = false;
            }
            return ok;
        }

        /// <summary>Chaque point d'apparition est sur la NavMesh, relié à l'entrée par un chemin complet.</summary>
        static bool CheckNavMesh(List<Transform> spawns)
        {
            bool ok = true;
            var path = new NavMeshPath();
            foreach (Transform spawn in spawns)
            {
                if (NavMesh.SamplePosition(spawn.position, out NavMeshHit hit, ReachTolerance, NavMesh.AllAreas)
                    && NavMesh.CalculatePath(spawns[0].position, hit.position, NavMesh.AllAreas, path)
                    && path.status == NavMeshPathStatus.PathComplete) continue;
                Debug.LogError(LogPrefix + $"{spawn.name} n'est pas relié à l'entrée par la NavMesh.", spawn);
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

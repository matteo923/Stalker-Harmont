using Harmont.Core.Rendering;
using Unity.Cinemachine;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Scenes/Dev_TextureLab.unity, banc d'essai des textures : sol de 40 × 40 m, mur de 20 × 4 m et mur de
    /// 2 × 2 m, au même matériau M_Brick et aux UV en mètres (SurfaceMeshFactory), lumière
    /// directionnelle, joueur, GameState + HUD, caméra libre et TextureLabPanel (F4). Le GraphicsQuality du HUD y est
    /// désactivé : il change aussi de préréglage avec F4. Réexécutable : écrase la scène.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class TextureLabBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Texture Lab";
        const string SceneFolder = "Assets/_Project/Scenes";
        const string ScenePath = SceneFolder + "/Dev_TextureLab.unity";
        const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        const string MaterialPath = "Assets/_Project/Art/Materials/M_Brick.mat";
        const string EnvironmentLayer = "Environment";

        const int SurfaceSeed = 6;
        const float Thickness = 0.2f;
        static readonly Vector3 FloorSize = new Vector3(40f, Thickness, 40f);
        static readonly Vector3 LargeWallSize = new Vector3(20f, 4f, Thickness);
        static readonly Vector3 SmallWallSize = new Vector3(2f, 2f, Thickness);
        const float WallZ = 8f;
        const float LargeWallX = 2f;
        const float SmallWallX = -10.5f; // 1,5 m entre les deux murs
        static readonly Vector3 PlayerSpawn = new Vector3(-7f, 0f, 1f);

        static readonly Color SunColor = new Color(1f, 0.97f, 0.92f);
        const float SunIntensity = 1.2f;
        static readonly Color AmbientColor = new Color(0.35f, 0.36f, 0.38f);
        const int FreeCameraPriority = 100;

        [MenuItem(MenuPath)]
        public static void Run()
        {
            int layer = LayerMask.NameToLayer(EnvironmentLayer);
            if (layer < 0)
            {
                Debug.LogError("[Harmont] Build Texture Lab : layer Environment manquant (Tools/Harmont/Setup Project).");
                return;
            }

            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (playerPrefab == null || material == null)
            {
                Debug.LogError($"[Harmont] Build Texture Lab : {PlayerPrefabPath} ou {MaterialPath} introuvable (Build Player, Build Materials).");
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            TestRoomBuilder.EnsureFolder(SceneFolder);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            BuildLighting();

            var environment = new GameObject("Environment") { layer = layer };
            Renderer[] surfaces =
            {
                Surface("Floor_40x40", environment.transform, layer, material, new Vector3(0f, -Thickness * 0.5f, 0f), FloorSize, SurfaceTurns.Quarter),
                Surface("Wall_20x4", environment.transform, layer, material, new Vector3(LargeWallX, LargeWallSize.y * 0.5f, WallZ), LargeWallSize, SurfaceTurns.Half),
                Surface("Wall_2x2", environment.transform, layer, material, new Vector3(SmallWallX, SmallWallSize.y * 0.5f, WallZ), SmallWallSize, SurfaceTurns.Half),
            };

            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab, scene);
            player.transform.position = PlayerSpawn;
            Transform gameState = TestRoomBuilder.BuildGameState(player).transform;
            TestRoomBuilder.BuildBoltPool();

            // F4 est réservé au panneau dans cette scène.
            var quality = gameState.GetComponentInChildren<GraphicsQuality>(true);
            if (quality != null) quality.enabled = false;

            BuildPanel(surfaces, BuildFreeCamera());

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                Debug.LogError($"[Harmont] Build Texture Lab : échec de l'enregistrement de {ScenePath}.");
                return;
            }

            Debug.Log($"[Harmont] Build Texture Lab : {ScenePath} généré.");
        }

        /// <summary>Lumière neutre et claire, sans brouillard : seuls les défauts de texture doivent se voir.</summary>
        static void BuildLighting()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = AmbientColor;
            RenderSettings.skybox = null;
            RenderSettings.fog = false;

            var light = new GameObject("Sun").AddComponent<Light>();
            light.transform.rotation = Quaternion.Euler(50f, 30f, 0f);
            light.type = LightType.Directional;
            light.color = SunColor;
            light.intensity = SunIntensity;
            light.shadows = LightShadows.Soft;

            // Sans Volume, la feature du Renderer applique le brouillard volumétrique par défaut.
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Volume_TextureLab";
            var fog = profile.Add<VolumetricFogVolume>();
            fog.name = nameof(VolumetricFogVolume);
            fog.density.Override(0f);
            var volume = new GameObject("NoFogVolume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        static LabFreeCamera BuildFreeCamera()
        {
            var go = new GameObject("FreeCamera");
            go.SetActive(false); // activée depuis le panneau
            go.AddComponent<CinemachineCamera>().Priority = FreeCameraPriority;
            return go.AddComponent<LabFreeCamera>();
        }

        static void BuildPanel(Renderer[] surfaces, LabFreeCamera freeCamera)
        {
            var so = new SerializedObject(new GameObject("TextureLab").AddComponent<TextureLabPanel>());
            SerializedProperty list = so.FindProperty("surfaces");
            list.arraySize = surfaces.Length;
            for (int i = 0; i < surfaces.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = surfaces[i];
            so.FindProperty("freeCamera").objectReferenceValue = freeCamera;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static Renderer Surface(string name, Transform parent, int layer, Material material, Vector3 position, Vector3 size, SurfaceTurns turns)
        {
            return SurfaceMeshFactory.Create(name, parent, layer, material, position, size, turns, SurfaceSeed)
                .GetComponent<MeshRenderer>();
        }
    }
}

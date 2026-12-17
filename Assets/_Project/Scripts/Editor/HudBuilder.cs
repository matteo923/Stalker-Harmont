using Harmont.UI;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Prefabs/HUD.prefab : Canvas plein écran, texte « Pause » (masqué) et réticule central.
    /// Réexécutable : écrase le prefab sans doublon.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class HudBuilder
    {
        const string MenuPath = "Tools/Harmont/Build HUD";
        const string PrefabFolder = "Assets/_Project/Prefabs";
        public const string PrefabPath = PrefabFolder + "/HUD.prefab";
        public const string PauseLabelName = "PauseLabel";
        const string CrosshairName = "Crosshair";
        const string DotSprite = "UI/Skin/Knob.psd";

        const float CrosshairSize = 6f;
        static readonly Color CrosshairColor = new Color(1f, 1f, 1f, 0.7f);

        [MenuItem(MenuPath)]
        public static void Run()
        {
            EnsureFolder(PrefabFolder);

            GameObject root = BuildHierarchy();
            try
            {
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool success);
                if (!success)
                {
                    Debug.LogError($"[Harmont] Build HUD : échec de l'enregistrement de {PrefabPath}.");
                    return;
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[Harmont] Build HUD : {PrefabPath} généré.");
        }

        static GameObject BuildHierarchy()
        {
            var root = new GameObject("HUD", typeof(RectTransform));
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            BuildCrosshair(root.transform);
            BuildPauseLabel(root.transform);
            return root;
        }

        static void BuildCrosshair(Transform parent)
        {
            var go = new GameObject(CrosshairName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(CrosshairSize, CrosshairSize);

            var image = go.AddComponent<Image>();
            image.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>(DotSprite);
            image.color = CrosshairColor;
            image.raycastTarget = false;
            image.enabled = false;

            go.AddComponent<Crosshair>();
        }

        static void BuildPauseLabel(Transform parent)
        {
            var go = new GameObject(PauseLabelName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;

            var text = go.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = "Pause";
            text.fontSize = 72;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.raycastTarget = false;
            go.SetActive(false);
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            string parent = path.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
        }
    }
}

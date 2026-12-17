using Harmont.UI;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Prefabs/HUD.prefab : Canvas plein écran, texte « Pause » (masqué), réticule central,
    /// jauge de batterie et prompt d'interaction.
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

        const string BatteryName = "FlashlightBattery";
        const string PromptName = "InteractionPrompt";
        static readonly Vector2 PromptSize = new Vector2(600f, 40f);
        const float PromptOffsetY = -80f;
        const int PromptFontSize = 28;
        const float CrosshairSize = 6f;
        static readonly Color CrosshairColor = new Color(1f, 1f, 1f, 0.7f);
        static readonly Vector2 BatterySize = new Vector2(120f, 12f);
        static readonly Vector2 BatteryMargin = new Vector2(40f, 40f);
        const float BatteryPadding = 2f;
        static readonly Color BatteryBackgroundColor = new Color(0f, 0f, 0f, 0.5f);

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
            BuildBatteryGauge(root.transform);
            BuildInteractionPrompt(root.transform);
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

        /// <summary>Jauge de batterie de la lampe en bas à gauche : fond sombre, remplissage piloté par FlashlightBatteryDisplay.</summary>
        static void BuildBatteryGauge(Transform parent)
        {
            var go = new GameObject(BatteryName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.anchoredPosition = BatteryMargin;
            rect.sizeDelta = BatterySize;
            var background = go.AddComponent<Image>();
            background.color = BatteryBackgroundColor;
            background.raycastTarget = false;
            var group = go.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = group.blocksRaycasts = false;

            var area = new GameObject("FillArea", typeof(RectTransform));
            area.transform.SetParent(go.transform, false);
            var areaRect = (RectTransform)area.transform;
            areaRect.anchorMin = Vector2.zero;
            areaRect.anchorMax = Vector2.one;
            areaRect.offsetMin = new Vector2(BatteryPadding, BatteryPadding);
            areaRect.offsetMax = new Vector2(-BatteryPadding, -BatteryPadding);

            var fillGo = new GameObject("Fill", typeof(RectTransform));
            fillGo.transform.SetParent(area.transform, false);
            var fillRect = (RectTransform)fillGo.transform;
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;
            var fillImage = fillGo.AddComponent<Image>();
            fillImage.raycastTarget = false;

            var display = go.AddComponent<FlashlightBatteryDisplay>();
            var so = new SerializedObject(display);
            so.FindProperty("fill").objectReferenceValue = fillRect;
            so.FindProperty("fillGraphic").objectReferenceValue = fillImage;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Texte « E — &lt;Prompt&gt; » sous le centre de l'écran, masqué hors cible.</summary>
        static void BuildInteractionPrompt(Transform parent)
        {
            var go = new GameObject(PromptName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(0f, PromptOffsetY);
            rect.sizeDelta = PromptSize;

            var text = go.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = PromptFontSize;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.raycastTarget = false;
            text.enabled = false;

            go.AddComponent<InteractionPrompt>();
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

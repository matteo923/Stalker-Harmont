using Harmont.Core.Rendering;
using Harmont.Dialogue;
using Harmont.Morale;
using Harmont.Quests;
using Harmont.Save;
using Harmont.UI;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Harmont.Editor
{
    /// <summary>
    /// Construit Prefabs/HUD.prefab : Canvas plein écran, texte « Pause » (masqué), réticule central,
    /// jauge de batterie, compteur de boulons et jauge de charge, charges de l'artefact répulsif porté, compteur de munitions CombatHUD (visée), prompt d'interaction, sous-titres des PNJ, fenêtre d'inventaire (masquée), écran de transfert des conteneurs (masqué), fenêtre de boutique (masquée), choix de l'emplacement de sauvegarde (masqué), panneau de lecture de note (masqué), fenêtre de dialogue (masquée), PDA (masqué), écran de mort (masqué), overlay de debug (F1), pixellisation RetroResolution (F3) et préréglages GraphicsQuality Low/High (F4), retour des dégâts DamageFeedback, cicatrices psychologiques PsychologicalEffects et EventSystem.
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

        const string SubtitlesName = "Subtitles";
        static readonly Vector2 SubtitlesSize = new Vector2(1100f, 160f);
        const float SubtitlesMarginY = 110f;
        const int SubtitlesFontSize = 32;
        static readonly Vector2 SubtitlesOutline = new Vector2(2f, -2f);

        const string QuestToastName = "QuestToast";
        // Tient au-dessus de la coque du PDA et à droite de l'overlay de debug.
        static readonly Vector2 QuestToastSize = new Vector2(840f, 72f);
        const float QuestToastMarginY = 16f;
        const int QuestToastFontSize = 28;
        const int QuestToastMinFontSize = 14;

        const float CrosshairSize = 6f;
        static readonly Color CrosshairColor = new Color(1f, 1f, 1f, 0.7f);
        static readonly Vector2 BatterySize = new Vector2(120f, 12f);
        static readonly Vector2 BatteryMargin = new Vector2(40f, 40f);
        const float BatteryPadding = 2f;
        static readonly Color BatteryBackgroundColor = new Color(0f, 0f, 0f, 0.5f);

        const string BoltCounterName = "BoltCounter";
        static readonly Vector2 BoltLabelSize = new Vector2(300f, 40f);
        static readonly Vector2 BoltLabelMargin = new Vector2(-40f, 40f);
        const int BoltLabelFontSize = 28;
        static readonly Vector2 BoltChargeSize = new Vector2(160f, 8f);
        const float BoltChargeOffsetY = -40f;

        const string ArtifactChargesName = "ArtifactCharges";
        static readonly Vector2 ArtifactChargesSize = new Vector2(420f, 40f);
        static readonly Vector2 ArtifactChargesMargin = new Vector2(-40f, 84f);

        const string CombatHudName = "CombatHUD";
        static readonly Vector2 CombatHudSize = new Vector2(420f, 64f);
        static readonly Vector2 CombatHudMargin = new Vector2(-40f, 128f);
        const int CombatHudFontSize = 52;
        static readonly Vector2 CombatHudOutline = new Vector2(3f, -3f);

        const string DebugOverlayName = "DebugOverlay";
        static readonly Vector2 DebugOverlaySize = new Vector2(520f, 160f);
        static readonly Vector2 DebugOverlayMargin = new Vector2(20f, -20f);
        const int DebugOverlayFontSize = 20;

        const string NotePanelName = "NotePanel";
        static readonly Color NoteOverlayColor = new Color(0f, 0f, 0f, 0.75f);
        static readonly Color NotePaperColor = new Color(0.86f, 0.82f, 0.72f, 1f);
        static readonly Color NoteInkColor = new Color(0.12f, 0.1f, 0.08f, 1f);
        static readonly Vector2 NotePaperSize = new Vector2(760f, 900f);
        const float NotePadding = 50f;
        const float NoteTitleHeight = 60f;
        const float NoteHintHeight = 36f;
        const int NoteTitleFontSize = 40;
        const int NoteBodyFontSize = 28;
        const int NoteHintFontSize = 22;
        const string NoteHint = "E / Échap — Fermer";

        const string InventoryPanelName = "InventoryPanel";
        static readonly Color InventoryWindowColor = new Color(0.08f, 0.08f, 0.07f, 0.95f);
        static readonly Vector2 InventoryWindowSize = new Vector2(760f, 560f);
        const float InventoryPadding = 30f;
        const float InventoryTitleHeight = 50f;
        const float InventoryDetailsHeight = 90f;
        const float InventoryHintHeight = 30f;
        const int InventoryTitleFontSize = 36;
        const int InventoryTextFontSize = 24;
        const int InventoryDetailsMinFontSize = 14;
        const int InventoryHintFontSize = 20;
        const string InventoryTitle = "Inventaire";
        const string InventoryHint = "Tab / Échap — Fermer";

        // Solde (inventaire et boutique), style PS1 du compteur de munitions : gros chiffres ambrés à contour dur.
        const int MoneyFontSize = 30;
        const int MoneyMinFontSize = 14;
        static readonly Color MoneyColor = new Color(1f, 0.78f, 0.3f, 1f);
        static readonly Vector2 MoneyOutline = new Vector2(2f, -2f);
        // Place gardée sur la même ligne pour le titre à gauche et le poids à droite.
        const float MoneyTitleWidth = 200f;
        const float MoneyWeightWidth = 255f;

        const string TransferPanelName = "TransferPanel";
        static readonly Vector2 TransferWindowSize = new Vector2(1100f, 680f);
        const float TransferColumnGap = 40f;
        const float TransferButtonsHeight = 56f;
        static readonly Vector2 TransferButtonSize = new Vector2(240f, 56f);
        static readonly Color TransferButtonColor = new Color(0.2f, 0.2f, 0.2f, 1f);
        const string TransferInventoryTitle = "Inventaire";
        const string TakeAllLabel = "Tout prendre";
        const string CloseLabel = "Fermer";
        const string TransferHint = "Valider une ligne la fait passer de l'autre côté  ·  E / Échap — Fermer";

        const string ShopPanelName = "ShopPanel";
        static readonly Vector2 ShopWindowSize = new Vector2(1200f, 720f);
        static readonly Vector2 ShopTabSize = new Vector2(200f, 50f);
        static readonly Vector2 ShopStepSize = new Vector2(56f, 56f);
        static readonly Vector2 ShopConfirmSize = new Vector2(640f, 260f);
        const string ShopBuyLabel = "Acheter";
        const string ShopSellLabel = "Vendre";
        const string ShopConfirmLabel = "Confirmer";
        const string ShopCancelLabel = "Annuler";
        const string ShopHint = "Gauche / Droite — Quantité ou onglet    Entrée / A — Valider    Échap / B — Fermer";

        const string SaveSlotPanelName = "SaveSlotPanel";
        const float SaveSlotWindowWidth = 1200f;
        const float SaveSlotRowHeight = 90f;
        const string SaveSlotTitle = "Sauvegardes";
        const string SaveLabel = "Sauvegarder";
        const string LoadLabel = "Charger";
        const string SaveSlotHint = "Entrée / A — Valider    Échap / B — Fermer";

        const string DialoguePanelName = "DialoguePanel";
        static readonly Color DialogueBoxColor = new Color(0.05f, 0.05f, 0.04f, 1f);
        static readonly Color DialogueBorderColor = new Color(0.72f, 0.67f, 0.5f, 1f);
        const float DialogueBoxWidth = 1400f;
        const float DialogueMarginY = 40f;
        const float DialogueBorder = 4f;
        const int DialoguePadding = 28;
        const float DialogueSpacing = 10f;
        const float DialogueLineMinHeight = 110f;
        const float DialogueHintHeight = 28f;
        const int DialogueSpeakerFontSize = 32;
        const int DialogueLineFontSize = 32;
        const int DialogueHintFontSize = 20;

        const string PdaPanelName = "PDAPanel";
        static readonly Vector2 PdaCasingSize = new Vector2(1360f, 860f);
        static readonly Color PdaCasingColor = new Color(0.2f, 0.21f, 0.17f, 1f);
        static readonly Color PdaEdgeColor = new Color(0.1f, 0.1f, 0.08f, 1f);
        static readonly Color PdaScreenColor = new Color(0.05f, 0.09f, 0.05f, 1f);
        static readonly Color PdaTextColor = new Color(0.62f, 0.85f, 0.5f, 1f);
        static readonly Color PdaTabColor = new Color(0.2f, 0.32f, 0.16f, 1f);
        const float PdaCasingEdge = 8f;
        const float PdaCasingMargin = 56f;
        const float PdaBezel = 10f;
        const float PdaPadding = 28f;
        const float PdaTabHeight = 48f;
        const float PdaTabWidth = 200f;
        const float PdaHintHeight = 30f;
        const float PdaListWidth = 420f;
        const float PdaScrewSize = 18f;
        const float PdaScrewInset = 18f;
        const int PdaTextFontSize = 26;
        const int PdaTextMinFontSize = 14;
        const string PdaQuestTab = "Quêtes";
        const string PdaNoteTab = "Notes";
        const string PdaMapTab = "Carte";
        const string PdaRecapTab = "Bilan";
        const float PdaTabSpacing = 8f;
        const string PdaNorth = "N";
        const float PdaMapSize = 512f; // deux pixels d'écran par pixel de PDAMapUI
        const float PdaNorthHeight = 40f;
        const float PdaMapMarkerSize = 27f;
        static readonly Color PdaMapMarkerColor = new Color(0.95f, 0.75f, 0.3f, 1f);
        const string PdaHint = "Gauche / Droite — Onglet    J / Échap — Fermer";

        const string DeathScreenName = "DeathScreen";
        const string RetryLabel = "Reprendre";
        static readonly Vector2 RetryButtonSize = new Vector2(320f, 70f);
        static readonly Color RetryButtonColor = new Color(0.2f, 0.2f, 0.2f, 1f);
        const int RetryFontSize = 32;
        const string EventSystemName = "EventSystem";
        const string RetroResolutionName = "RetroResolution";
        const string QualityPresetFolder = "Assets/_Project/ScriptableObjects/Rendering";
        public const string LowPresetPath = QualityPresetFolder + "/QualityPreset_Low.asset";
        public const string HighPresetPath = QualityPresetFolder + "/QualityPreset_High.asset";
        const string LowPresetId = "Low";
        const string HighPresetId = "High";

        const string DamageFeedbackName = "DamageFeedback";
        const string PsychologicalEffectsName = "PsychologicalEffects";
        const string FeedbackConfigFolder = "Assets/_Project/ScriptableObjects/UI";
        const string FeedbackConfigPath = FeedbackConfigFolder + "/FeedbackConfig.asset";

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
            // Sans GraphicRaycaster, la souris ne touche aucun bouton (« Reprendre »).
            root.AddComponent<GraphicRaycaster>();

            BuildCrosshair(root.transform);
            BuildBatteryGauge(root.transform);
            BuildBoltCounter(root.transform);
            BuildArtifactCharges(root.transform);
            BuildCombatHud(root.transform);
            BuildInteractionPrompt(root.transform);
            BuildSubtitles(root.transform);
            BuildInventoryPanel(root.transform);
            BuildTransferPanel(root.transform);
            BuildShopPanel(root.transform);
            BuildSaveSlotPanel(root.transform);
            BuildNotePanel(root.transform);
            BuildDialoguePanel(root.transform);
            BuildPda(root.transform);
            BuildQuestToast(root.transform);
            BuildPauseLabel(root.transform);
            BuildDeathScreen(root.transform);
            BuildDebugOverlay(root.transform);
            BuildDamageFeedback(root.transform);
            BuildEventSystem(root.transform);
            BuildRetroResolution(root.transform);
            return root;
        }

        /// <summary>Retour des dégâts (Volume dédié + battement de coeur créés à l'exécution), relié à FeedbackConfig créé si absent.</summary>
        static void BuildDamageFeedback(Transform parent)
        {
            EnsureFolder(FeedbackConfigFolder);
            var config = AssetDatabase.LoadAssetAtPath<FeedbackConfig>(FeedbackConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<FeedbackConfig>();
                AssetDatabase.CreateAsset(config, FeedbackConfigPath);
                Debug.Log($"[Harmont] Build HUD : {FeedbackConfigPath} créé.");
            }

            var go = new GameObject(DamageFeedbackName);
            go.transform.SetParent(parent, false);
            var feedback = go.AddComponent<DamageFeedback>();
            var so = new SerializedObject(feedback);
            so.FindProperty("config").objectReferenceValue = config;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Cicatrices psychologiques : même FeedbackConfig (intensité globale, réglages de l'effet).
            var psychGo = new GameObject(PsychologicalEffectsName);
            psychGo.transform.SetParent(parent, false);
            var psych = psychGo.AddComponent<PsychologicalEffects>();
            var psychSo = new SerializedObject(psych);
            psychSo.FindProperty("config").objectReferenceValue = config;
            psychSo.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Pixellisation de la 3D (échelle de rendu, agrandissement au plus proche voisin) ; l'overlay reste net.
        /// GraphicsQuality y applique le préréglage Low ou High (créés si absents), High par défaut.
        /// </summary>
        static void BuildRetroResolution(Transform parent)
        {
            var go = new GameObject(RetroResolutionName);
            go.transform.SetParent(parent, false);
            var retro = go.AddComponent<RetroResolution>();

            QualityPreset low = LoadOrCreatePreset(LowPresetPath, LowPresetId, RetroScale.Half, 16, FogResolution.Quarter, 20f, 1, 1024, 512);
            QualityPreset high = LoadOrCreatePreset(HighPresetPath, HighPresetId, RetroScale.TwoThirds, 32, FogResolution.Half, 40f, 2, 2048, 2048);

            var quality = go.AddComponent<GraphicsQuality>();
            var so = new SerializedObject(quality);
            SerializedProperty list = so.FindProperty("presets");
            list.arraySize = 2;
            list.GetArrayElementAtIndex(0).objectReferenceValue = low;
            list.GetArrayElementAtIndex(1).objectReferenceValue = high;
            so.FindProperty("defaultPreset").intValue = 1;
            so.FindProperty("retroResolution").objectReferenceValue = retro;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Charge le préréglage, ou le crée avec ces valeurs s'il est absent (les retouches ultérieures sont conservées).</summary>
        static QualityPreset LoadOrCreatePreset(string path, string id, RetroScale scale, int fogSteps, FogResolution fogResolution,
            float shadowDistance, int cascades, int mainShadowResolution, int additionalShadowResolution)
        {
            var preset = AssetDatabase.LoadAssetAtPath<QualityPreset>(path);
            if (preset != null) return preset;

            EnsureFolder(QualityPresetFolder);
            preset = ScriptableObject.CreateInstance<QualityPreset>();
            preset.id = id;
            preset.renderScale = scale;
            preset.fogSteps = fogSteps;
            preset.fogResolution = fogResolution;
            preset.shadowDistance = shadowDistance;
            preset.shadowCascades = cascades;
            preset.mainLightShadowResolution = mainShadowResolution;
            preset.additionalLightsShadowResolution = additionalShadowResolution;
            AssetDatabase.CreateAsset(preset, path);
            Debug.Log($"[Harmont] Build HUD : {path} créé.");
            return preset;
        }

        /// <summary>EventSystem du HUD : InputSystemUIInputModule (actions UI project-wide) pour les boutons.</summary>
        static void BuildEventSystem(Transform parent)
        {
            var go = new GameObject(EventSystemName, typeof(EventSystem), typeof(InputSystemUIInputModule));
            go.transform.SetParent(parent, false);
        }

        /// <summary>Écran de mort : voile noir plein écran (fondu) et bouton « Reprendre » centré, masqués.</summary>
        static void BuildDeathScreen(Transform parent)
        {
            var go = new GameObject(DeathScreenName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Stretch((RectTransform)go.transform);

            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(go.transform, false);
            Stretch((RectTransform)content.transform);
            var overlay = content.AddComponent<Image>();
            overlay.color = Color.black;
            var group = content.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = group.blocksRaycasts = false;

            var buttonGo = new GameObject("RetryButton", typeof(RectTransform));
            buttonGo.transform.SetParent(content.transform, false);
            var buttonRect = (RectTransform)buttonGo.transform;
            buttonRect.anchorMin = buttonRect.anchorMax = buttonRect.pivot = new Vector2(0.5f, 0.5f);
            buttonRect.sizeDelta = RetryButtonSize;
            var buttonImage = buttonGo.AddComponent<Image>();
            buttonImage.color = RetryButtonColor;
            var button = buttonGo.AddComponent<Button>();
            button.targetGraphic = buttonImage;

            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(buttonGo.transform, false);
            Stretch((RectTransform)labelGo.transform);
            var label = labelGo.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.text = RetryLabel;
            label.fontSize = RetryFontSize;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.raycastTarget = false;

            buttonGo.SetActive(false);
            content.SetActive(false);

            var screen = go.AddComponent<DeathScreen>();
            var so = new SerializedObject(screen);
            so.FindProperty("group").objectReferenceValue = group;
            so.FindProperty("retryButton").objectReferenceValue = button;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Panneau de lecture : voile sombre plein écran, feuille centrée (titre, texte, rappel des touches), masqué.</summary>
        static void BuildNotePanel(Transform parent)
        {
            var go = new GameObject(NotePanelName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Stretch((RectTransform)go.transform);

            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(go.transform, false);
            Stretch((RectTransform)content.transform);
            var overlay = content.AddComponent<Image>();
            overlay.color = NoteOverlayColor;

            var paper = new GameObject("Paper", typeof(RectTransform));
            paper.transform.SetParent(content.transform, false);
            var paperRect = (RectTransform)paper.transform;
            paperRect.anchorMin = paperRect.anchorMax = paperRect.pivot = new Vector2(0.5f, 0.5f);
            paperRect.sizeDelta = NotePaperSize;
            var paperImage = paper.AddComponent<Image>();
            paperImage.color = NotePaperColor;
            paperImage.raycastTarget = false;

            Text title = CreateNoteText("Title", paper.transform, NoteTitleFontSize, FontStyle.Bold, TextAnchor.UpperCenter);
            var titleRect = (RectTransform)title.transform;
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = Vector2.one;
            titleRect.pivot = new Vector2(0.5f, 1f);
            titleRect.offsetMin = new Vector2(NotePadding, -NotePadding - NoteTitleHeight);
            titleRect.offsetMax = new Vector2(-NotePadding, -NotePadding);

            Text body = CreateNoteText("Body", paper.transform, NoteBodyFontSize, FontStyle.Normal, TextAnchor.UpperLeft);
            var bodyRect = (RectTransform)body.transform;
            bodyRect.anchorMin = Vector2.zero;
            bodyRect.anchorMax = Vector2.one;
            bodyRect.offsetMin = new Vector2(NotePadding, NotePadding + NoteHintHeight);
            bodyRect.offsetMax = new Vector2(-NotePadding, -NotePadding - NoteTitleHeight);

            Text hint = CreateNoteText("Hint", paper.transform, NoteHintFontSize, FontStyle.Italic, TextAnchor.LowerRight);
            hint.text = NoteHint;
            var hintRect = (RectTransform)hint.transform;
            hintRect.anchorMin = Vector2.zero;
            hintRect.anchorMax = new Vector2(1f, 0f);
            hintRect.pivot = new Vector2(0.5f, 0f);
            hintRect.offsetMin = new Vector2(NotePadding, NotePadding * 0.5f);
            hintRect.offsetMax = new Vector2(-NotePadding, NotePadding * 0.5f + NoteHintHeight);

            content.SetActive(false);

            var panel = go.AddComponent<NotePanel>();
            var so = new SerializedObject(panel);
            so.FindProperty("content").objectReferenceValue = content;
            so.FindProperty("title").objectReferenceValue = title;
            so.FindProperty("body").objectReferenceValue = body;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Fenêtre de dialogue masquée, pilotée par DialogueManager : bouton plein écran invisible (continuer) et boîte rétro
        /// opaque à liseré en bas d'écran (nom, réplique, choix créés à l'exécution, rappel des touches), qui grandit vers le haut.
        /// </summary>
        static void BuildDialoguePanel(Transform parent)
        {
            var go = new GameObject(DialoguePanelName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Stretch((RectTransform)go.transform);

            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(go.transform, false);
            Stretch((RectTransform)content.transform);
            var clickArea = content.AddComponent<Image>();
            clickArea.color = Color.clear;
            var continueButton = content.AddComponent<Button>();
            continueButton.transition = Selectable.Transition.None;
            continueButton.navigation = new Navigation { mode = Navigation.Mode.None };

            var box = new GameObject("Box", typeof(RectTransform));
            box.transform.SetParent(content.transform, false);
            var boxRect = (RectTransform)box.transform;
            boxRect.anchorMin = boxRect.anchorMax = boxRect.pivot = new Vector2(0.5f, 0f);
            boxRect.anchoredPosition = new Vector2(0f, DialogueMarginY);
            boxRect.sizeDelta = new Vector2(DialogueBoxWidth, 0f);
            var border = box.AddComponent<Image>();
            border.color = DialogueBorderColor;
            border.raycastTarget = false;
            VerticalLayoutGroup layout = AddVerticalLayout(box, DialogueSpacing);
            layout.padding = new RectOffset(DialoguePadding, DialoguePadding, DialoguePadding, DialoguePadding);
            box.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var fill = new GameObject("Fill", typeof(RectTransform));
            fill.transform.SetParent(box.transform, false);
            var fillRect = (RectTransform)fill.transform;
            Stretch(fillRect);
            fillRect.offsetMin = new Vector2(DialogueBorder, DialogueBorder);
            fillRect.offsetMax = new Vector2(-DialogueBorder, -DialogueBorder);
            fill.AddComponent<LayoutElement>().ignoreLayout = true;
            var fillImage = fill.AddComponent<Image>();
            fillImage.color = DialogueBoxColor;
            fillImage.raycastTarget = false;

            Text speaker = CreateInventoryText("Speaker", box.transform, DialogueSpeakerFontSize, FontStyle.Bold, TextAnchor.MiddleLeft);
            speaker.color = DialogueBorderColor;

            Text line = CreateInventoryText("Line", box.transform, DialogueLineFontSize, FontStyle.Normal, TextAnchor.UpperLeft);
            line.supportRichText = true;
            line.gameObject.AddComponent<LayoutElement>().minHeight = DialogueLineMinHeight;

            var choices = new GameObject("Choices", typeof(RectTransform));
            choices.transform.SetParent(box.transform, false);
            AddVerticalLayout(choices, 0f);

            Text hint = CreateInventoryText("Hint", box.transform, DialogueHintFontSize, FontStyle.Italic, TextAnchor.LowerRight);
            hint.gameObject.AddComponent<LayoutElement>().minHeight = DialogueHintHeight;

            content.SetActive(false);

            var manager = go.AddComponent<DialogueManager>();
            var so = new SerializedObject(manager);
            so.FindProperty("content").objectReferenceValue = content;
            so.FindProperty("speakerLabel").objectReferenceValue = speaker;
            so.FindProperty("lineLabel").objectReferenceValue = line;
            so.FindProperty("choiceList").objectReferenceValue = choices.transform;
            so.FindProperty("continueButton").objectReferenceValue = continueButton;
            so.FindProperty("hintLabel").objectReferenceValue = hint;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// PDA masqué, piloté par PDAUI : coque vissée et rayée au centre, écran verdâtre à lignes de balayage,
        /// onglets Quêtes, Notes, Carte et Bilan, liste défilante à gauche (lignes créées à l'exécution), fiche à droite, rappel des touches.
        /// </summary>
        static void BuildPda(Transform parent)
        {
            var go = new GameObject(PdaPanelName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Stretch((RectTransform)go.transform);

            Image overlay = CreatePdaImage("Content", go.transform, NoteOverlayColor, 0f);
            overlay.raycastTarget = true;
            GameObject content = overlay.gameObject;

            Image edge = CreatePdaImage("Casing", content.transform, PdaEdgeColor, 0f);
            var edgeRect = (RectTransform)edge.transform;
            edgeRect.anchorMin = edgeRect.anchorMax = edgeRect.pivot = new Vector2(0.5f, 0.5f);
            edgeRect.sizeDelta = PdaCasingSize;
            Image casing = CreatePdaImage("Body", edge.transform, PdaCasingColor, PdaCasingEdge);
            RawImage casingWear = CreatePdaWear("Wear", casing.transform);
            foreach (Vector2 corner in new[] { Vector2.zero, Vector2.up, Vector2.right, Vector2.one })
            {
                Image screw = CreatePdaImage("Screw", casing.transform, PdaEdgeColor, 0f);
                screw.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>(DotSprite);
                var screwRect = (RectTransform)screw.transform;
                screwRect.anchorMin = screwRect.anchorMax = screwRect.pivot = corner;
                screwRect.anchoredPosition = (Vector2.one - corner * 2f) * PdaScrewInset;
                screwRect.sizeDelta = new Vector2(PdaScrewSize, PdaScrewSize);
            }

            Image bezel = CreatePdaImage("Bezel", casing.transform, PdaEdgeColor, PdaCasingMargin);
            Image screen = CreatePdaImage("Screen", bezel.transform, PdaScreenColor, PdaBezel);

            Button questTab = CreatePdaTab("QuestTab", screen.transform, PdaQuestTab, 0);
            Button noteTab = CreatePdaTab("NoteTab", screen.transform, PdaNoteTab, 1);
            Button mapTab = CreatePdaTab("MapTab", screen.transform, PdaMapTab, 2);
            Button recapTab = CreatePdaTab("RecapTab", screen.transform, PdaRecapTab, 3);
            questTab.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = noteTab };
            noteTab.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = questTab, selectOnRight = mapTab };
            mapTab.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = noteTab, selectOnRight = recapTab };
            recapTab.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = mapTab };
            Image rule = CreatePdaImage("TabRule", screen.transform, PdaTabColor, 0f);
            var ruleRect = (RectTransform)rule.transform;
            ruleRect.anchorMin = new Vector2(0f, 1f);
            ruleRect.anchorMax = Vector2.one;
            ruleRect.offsetMin = new Vector2(PdaPadding, -PdaPadding - PdaTabHeight - 2f);
            ruleRect.offsetMax = new Vector2(-PdaPadding, -PdaPadding - PdaTabHeight);

            float top = PdaPadding * 1.5f + PdaTabHeight;
            float bottom = PdaPadding + PdaHintHeight;
            var viewport = new GameObject("QuestList", typeof(RectTransform), typeof(RectMask2D));
            viewport.transform.SetParent(screen.transform, false);
            var viewportRect = (RectTransform)viewport.transform;
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = Vector2.up;
            viewportRect.offsetMin = new Vector2(PdaPadding, bottom);
            viewportRect.offsetMax = new Vector2(PdaPadding + PdaListWidth, -top);
            var list = new GameObject("Rows", typeof(RectTransform));
            list.transform.SetParent(viewport.transform, false);
            var listRect = (RectTransform)list.transform;
            listRect.anchorMin = Vector2.up;
            listRect.anchorMax = Vector2.one;
            listRect.pivot = new Vector2(0.5f, 1f);
            listRect.sizeDelta = Vector2.zero;
            AddVerticalLayout(list, 0f);
            list.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Text details = CreatePdaText("Details", screen.transform, PdaTextFontSize, FontStyle.Normal, TextAnchor.UpperLeft);
            details.supportRichText = true;
            details.resizeTextForBestFit = true; // une fiche longue rétrécit au lieu d'être coupée
            details.resizeTextMinSize = PdaTextMinFontSize;
            details.resizeTextMaxSize = PdaTextFontSize;
            var detailsRect = (RectTransform)details.transform;
            Stretch(detailsRect);
            detailsRect.offsetMin = new Vector2(PdaPadding * 2f + PdaListWidth, bottom);
            detailsRect.offsetMax = new Vector2(-PdaPadding, -top);

            PDAMapUI map = BuildPdaMap(go, screen.transform, detailsRect);

            Text hint = CreatePdaText("Hint", screen.transform, InventoryHintFontSize, FontStyle.Italic, TextAnchor.LowerRight);
            hint.text = PdaHint;
            var hintRect = (RectTransform)hint.transform;
            hintRect.anchorMin = Vector2.zero;
            hintRect.anchorMax = Vector2.right;
            hintRect.offsetMin = new Vector2(PdaPadding, PdaPadding * 0.5f);
            hintRect.offsetMax = new Vector2(-PdaPadding, PdaPadding * 0.5f + PdaHintHeight);

            RawImage screenWear = CreatePdaWear("Wear", screen.transform); // par-dessus le texte
            content.SetActive(false);

            var ui = go.AddComponent<PDAUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("content").objectReferenceValue = content;
            so.FindProperty("listViewport").objectReferenceValue = viewportRect;
            so.FindProperty("list").objectReferenceValue = listRect;
            so.FindProperty("detailsLabel").objectReferenceValue = details;
            so.FindProperty("questTab").objectReferenceValue = questTab;
            so.FindProperty("noteTab").objectReferenceValue = noteTab;
            so.FindProperty("mapTab").objectReferenceValue = mapTab;
            so.FindProperty("map").objectReferenceValue = map;
            so.FindProperty("recapTab").objectReferenceValue = recapTab;
            ActRecap recap = MainQuestBuilder.SaveAct1Recap(); // null : erreur déjà signalée
            SerializedProperty recaps = so.FindProperty("recaps");
            recaps.arraySize = recap != null ? 1 : 0;
            if (recap != null) recaps.GetArrayElementAtIndex(0).objectReferenceValue = recap;
            so.FindProperty("casingWear").objectReferenceValue = casingWear;
            so.FindProperty("screenWear").objectReferenceValue = screenWear;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Carte masquée à la place de la fiche : carré du monde, « N » au-dessus, flèche du joueur ; dessinée par PDAMapUI.</summary>
        static PDAMapUI BuildPdaMap(GameObject panel, Transform screen, RectTransform area)
        {
            var content = new GameObject("Map", typeof(RectTransform));
            content.transform.SetParent(screen, false);
            var contentRect = (RectTransform)content.transform;
            Stretch(contentRect);
            contentRect.offsetMin = area.offsetMin;
            contentRect.offsetMax = area.offsetMax;

            RawImage cells = CreatePdaWear("Cells", content.transform);
            cells.color = Color.white;
            cells.raycastTarget = true; // un clic y place le repère du joueur
            var cellsRect = (RectTransform)cells.transform;
            cellsRect.anchorMin = cellsRect.anchorMax = cellsRect.pivot = new Vector2(0.5f, 0f);
            cellsRect.sizeDelta = new Vector2(PdaMapSize, PdaMapSize);
            cellsRect.anchoredPosition = Vector2.zero;

            RawImage marker = CreatePdaWear("Player", cells.transform);
            marker.color = PdaMapMarkerColor;
            var markerRect = (RectTransform)marker.transform;
            markerRect.anchorMin = markerRect.anchorMax = markerRect.pivot = new Vector2(0.5f, 0.5f);
            markerRect.sizeDelta = new Vector2(PdaMapMarkerSize, PdaMapMarkerSize);

            Text north = CreatePdaText("North", content.transform, PdaTextFontSize, FontStyle.Bold, TextAnchor.MiddleCenter);
            north.text = PdaNorth;
            var northRect = (RectTransform)north.transform;
            northRect.anchorMin = northRect.anchorMax = northRect.pivot = new Vector2(0.5f, 0f);
            northRect.sizeDelta = new Vector2(PdaNorthHeight, PdaNorthHeight);
            northRect.anchoredPosition = new Vector2(0f, PdaMapSize);
            content.SetActive(false);

            var map = panel.AddComponent<PDAMapUI>();
            var so = new SerializedObject(map);
            so.FindProperty("content").objectReferenceValue = content;
            so.FindProperty("cells").objectReferenceValue = cells;
            so.FindProperty("marker").objectReferenceValue = marker;
            MapLayer[] saved = MapLayersBuilder.Save();
            SerializedProperty layers = so.FindProperty("layers");
            layers.arraySize = saved.Length;
            for (int i = 0; i < saved.Length; i++) layers.GetArrayElementAtIndex(i).objectReferenceValue = saved[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            return map;
        }

        /// <summary>Bouton d'onglet, <paramref name="index"/>-ième depuis la gauche ; PDAUI le colore selon l'onglet ouvert.</summary>
        static Button CreatePdaTab(string name, Transform parent, string label, int index)
        {
            Image image = CreatePdaImage(name, parent, PdaTabColor, 0f);
            image.raycastTarget = true;
            var rect = (RectTransform)image.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(PdaPadding + index * (PdaTabWidth + PdaTabSpacing), -PdaPadding);
            rect.sizeDelta = new Vector2(PdaTabWidth, PdaTabHeight);
            Text text = CreatePdaText("Label", image.transform, PdaTextFontSize, FontStyle.Bold, TextAnchor.MiddleCenter);
            text.text = label;
            Stretch((RectTransform)text.transform);
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.None;
            return button;
        }

        /// <summary>Aplat étiré dans son parent, en retrait de <paramref name="inset"/> sur chaque bord.</summary>
        static Image CreatePdaImage(string name, Transform parent, Color color, float inset)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            Stretch(rect);
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>Calque d'usure transparent ; PDAUI y dessine sa texture au lancement.</summary>
        static RawImage CreatePdaWear(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Stretch((RectTransform)go.transform);
            var image = go.AddComponent<RawImage>();
            image.color = Color.clear;
            image.raycastTarget = false;
            return image;
        }

        static Text CreatePdaText(string name, Transform parent, int fontSize, FontStyle style, TextAnchor alignment)
        {
            Text text = CreateNoteText(name, parent, fontSize, style, alignment);
            text.color = PdaTextColor;
            return text;
        }

        static VerticalLayoutGroup AddVerticalLayout(GameObject go, float spacing)
        {
            var layout = go.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return layout;
        }

        /// <summary>
        /// Fenêtre d'inventaire masquée : voile sombre, fenêtre centrée (titre, poids, grille remplie à l'exécution,
        /// détail de la case, rappel des touches), pilotée par InventoryUI.
        /// </summary>
        static void BuildInventoryPanel(Transform parent)
        {
            var go = new GameObject(InventoryPanelName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Stretch((RectTransform)go.transform);

            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(go.transform, false);
            Stretch((RectTransform)content.transform);
            var overlay = content.AddComponent<Image>();
            overlay.color = NoteOverlayColor;

            var window = new GameObject("Window", typeof(RectTransform));
            window.transform.SetParent(content.transform, false);
            var windowRect = (RectTransform)window.transform;
            windowRect.anchorMin = windowRect.anchorMax = windowRect.pivot = new Vector2(0.5f, 0.5f);
            windowRect.sizeDelta = InventoryWindowSize;
            var windowImage = window.AddComponent<Image>();
            windowImage.color = InventoryWindowColor;
            windowImage.raycastTarget = false;

            Text title = CreateInventoryText("Title", window.transform, InventoryTitleFontSize, FontStyle.Bold, TextAnchor.MiddleLeft);
            title.text = InventoryTitle;
            AnchorTop((RectTransform)title.transform, InventoryPadding, InventoryTitleHeight);

            Text weight = CreateInventoryText("Weight", window.transform, InventoryTextFontSize, FontStyle.Normal, TextAnchor.MiddleRight);
            AnchorTop((RectTransform)weight.transform, InventoryPadding, InventoryTitleHeight);

            Text money = CreateMoneyText(window.transform);
            AnchorColumnTop((RectTransform)money.transform, 0f, 1f, InventoryPadding + MoneyTitleWidth, InventoryPadding + MoneyWeightWidth);

            var gridGo = new GameObject("Grid", typeof(RectTransform));
            gridGo.transform.SetParent(window.transform, false);
            var gridRect = (RectTransform)gridGo.transform;
            // Grille centrée horizontalement sous le titre ; InventoryUI la dimensionne d'après les cases.
            gridRect.anchorMin = gridRect.anchorMax = new Vector2(0.5f, 1f);
            gridRect.pivot = new Vector2(0.5f, 1f);
            gridRect.anchoredPosition = new Vector2(0f, -InventoryPadding - InventoryTitleHeight - InventoryPadding * 0.5f);

            Text details = CreateInventoryText("Details", window.transform, InventoryTextFontSize, FontStyle.Normal, TextAnchor.UpperLeft);
            details.supportRichText = true;
            // Hauteur étendue sous la grille par InventoryUI ; si une fiche déborde encore, le texte rétrécit.
            details.resizeTextForBestFit = true;
            details.resizeTextMinSize = InventoryDetailsMinFontSize;
            details.resizeTextMaxSize = InventoryTextFontSize;
            var detailsRect = (RectTransform)details.transform;
            detailsRect.anchorMin = Vector2.zero;
            detailsRect.anchorMax = new Vector2(1f, 0f);
            detailsRect.pivot = new Vector2(0.5f, 0f);
            detailsRect.offsetMin = new Vector2(InventoryPadding, InventoryPadding + InventoryHintHeight);
            detailsRect.offsetMax = new Vector2(-InventoryPadding, InventoryPadding + InventoryHintHeight + InventoryDetailsHeight);

            Text hint = CreateInventoryText("Hint", window.transform, InventoryHintFontSize, FontStyle.Italic, TextAnchor.LowerRight);
            hint.text = InventoryHint;
            var hintRect = (RectTransform)hint.transform;
            hintRect.anchorMin = Vector2.zero;
            hintRect.anchorMax = new Vector2(1f, 0f);
            hintRect.pivot = new Vector2(0.5f, 0f);
            hintRect.offsetMin = new Vector2(InventoryPadding, InventoryPadding * 0.5f);
            hintRect.offsetMax = new Vector2(-InventoryPadding, InventoryPadding * 0.5f + InventoryHintHeight);

            content.SetActive(false);

            var ui = go.AddComponent<InventoryUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("content").objectReferenceValue = content;
            so.FindProperty("grid").objectReferenceValue = gridRect;
            so.FindProperty("moneyLabel").objectReferenceValue = money;
            so.FindProperty("weightLabel").objectReferenceValue = weight;
            so.FindProperty("detailsLabel").objectReferenceValue = details;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Écran de transfert masqué : voile sombre, fenêtre centrée à deux colonnes (conteneur à gauche, inventaire à droite,
        /// lignes créées à l'exécution), poids, message de refus, boutons « Tout prendre » et « Fermer », pilotée par TransferUI.
        /// </summary>
        static void BuildTransferPanel(Transform parent)
        {
            var go = new GameObject(TransferPanelName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Stretch((RectTransform)go.transform);

            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(go.transform, false);
            Stretch((RectTransform)content.transform);
            content.AddComponent<Image>().color = NoteOverlayColor;

            var window = new GameObject("Window", typeof(RectTransform));
            window.transform.SetParent(content.transform, false);
            var windowRect = (RectTransform)window.transform;
            windowRect.anchorMin = windowRect.anchorMax = windowRect.pivot = new Vector2(0.5f, 0.5f);
            windowRect.sizeDelta = TransferWindowSize;
            var windowImage = window.AddComponent<Image>();
            windowImage.color = InventoryWindowColor;
            windowImage.raycastTarget = false;

            float halfGap = TransferColumnGap * 0.5f;
            float columnTop = InventoryPadding + InventoryTitleHeight + InventoryPadding * 0.5f;
            float columnBottom = InventoryPadding * 0.5f + InventoryHintHeight + InventoryPadding * 0.5f + TransferButtonsHeight + InventoryPadding * 0.5f;

            Text containerTitle = CreateInventoryText("ContainerTitle", window.transform, InventoryTitleFontSize, FontStyle.Bold, TextAnchor.MiddleLeft);
            AnchorColumnTop((RectTransform)containerTitle.transform, 0f, 0.5f, InventoryPadding, halfGap);

            Text inventoryTitle = CreateInventoryText("InventoryTitle", window.transform, InventoryTitleFontSize, FontStyle.Bold, TextAnchor.MiddleLeft);
            inventoryTitle.text = TransferInventoryTitle;
            AnchorColumnTop((RectTransform)inventoryTitle.transform, 0.5f, 1f, halfGap, InventoryPadding);

            Text weight = CreateInventoryText("Weight", window.transform, InventoryTextFontSize, FontStyle.Normal, TextAnchor.MiddleRight);
            AnchorColumnTop((RectTransform)weight.transform, 0.5f, 1f, halfGap, InventoryPadding);

            RectTransform containerList = CreateColumn("ContainerList", window.transform, 0f, 0.5f, InventoryPadding, halfGap, columnTop, columnBottom);
            RectTransform inventoryList = CreateColumn("InventoryList", window.transform, 0.5f, 1f, halfGap, InventoryPadding, columnTop, columnBottom);

            float buttonsY = InventoryPadding * 0.5f + InventoryHintHeight + InventoryPadding * 0.5f;
            Button takeAll = CreateTransferButton("TakeAllButton", window.transform, TakeAllLabel, new Vector2(InventoryPadding, buttonsY));
            Button close = CreateTransferButton("CloseButton", window.transform, CloseLabel,
                new Vector2(InventoryPadding + TransferButtonSize.x + InventoryPadding * 0.5f, buttonsY));

            Text message = CreateInventoryText("Message", window.transform, InventoryTextFontSize, FontStyle.Normal, TextAnchor.MiddleRight);
            message.supportRichText = true;
            var messageRect = (RectTransform)message.transform;
            messageRect.anchorMin = Vector2.zero;
            messageRect.anchorMax = new Vector2(1f, 0f);
            messageRect.pivot = new Vector2(0.5f, 0f);
            messageRect.offsetMin = new Vector2(InventoryPadding * 2f + TransferButtonSize.x * 2f, buttonsY);
            messageRect.offsetMax = new Vector2(-InventoryPadding, buttonsY + TransferButtonsHeight);

            Text hint = CreateInventoryText("Hint", window.transform, InventoryHintFontSize, FontStyle.Italic, TextAnchor.LowerRight);
            hint.text = TransferHint;
            var hintRect = (RectTransform)hint.transform;
            hintRect.anchorMin = Vector2.zero;
            hintRect.anchorMax = new Vector2(1f, 0f);
            hintRect.pivot = new Vector2(0.5f, 0f);
            hintRect.offsetMin = new Vector2(InventoryPadding, InventoryPadding * 0.5f);
            hintRect.offsetMax = new Vector2(-InventoryPadding, InventoryPadding * 0.5f + InventoryHintHeight);

            content.SetActive(false);

            var ui = go.AddComponent<TransferUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("content").objectReferenceValue = content;
            so.FindProperty("containerList").objectReferenceValue = containerList;
            so.FindProperty("inventoryList").objectReferenceValue = inventoryList;
            so.FindProperty("containerTitle").objectReferenceValue = containerTitle;
            so.FindProperty("weightLabel").objectReferenceValue = weight;
            so.FindProperty("messageLabel").objectReferenceValue = message;
            so.FindProperty("takeAllButton").objectReferenceValue = takeAll;
            so.FindProperty("closeButton").objectReferenceValue = close;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Fenêtre de boutique masquée, pilotée par ShopUI : onglets Acheter et Vendre, argent et poids en haut, liste
        /// défilante à gauche (lignes créées à l'exécution), fiche et quantité à droite, confirmation par-dessus.
        /// </summary>
        static void BuildShopPanel(Transform parent)
        {
            var go = new GameObject(ShopPanelName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Stretch((RectTransform)go.transform);

            Image overlay = CreatePdaImage("Content", go.transform, NoteOverlayColor, 0f);
            overlay.raycastTarget = true;
            GameObject content = overlay.gameObject;
            Transform window = CreateShopWindow("Window", content.transform, ShopWindowSize);

            float halfGap = TransferColumnGap * 0.5f;
            float tabsY = ShopWindowSize.y - InventoryPadding - ShopTabSize.y;
            Button buyTab = CreateShopButton("BuyTab", window, ShopBuyLabel, new Vector2(InventoryPadding, tabsY), ShopTabSize);
            Button sellTab = CreateShopButton("SellTab", window, ShopSellLabel, new Vector2(InventoryPadding + ShopTabSize.x + PdaTabSpacing, tabsY), ShopTabSize);

            Text money = CreateMoneyText(window);
            AnchorColumnTop((RectTransform)money.transform, 0.5f, 1f, halfGap, InventoryPadding + MoneyWeightWidth);
            Text weight = CreateInventoryText("Weight", window, InventoryTextFontSize, FontStyle.Normal, TextAnchor.MiddleRight);
            AnchorColumnTop((RectTransform)weight.transform, 0.5f, 1f, halfGap, InventoryPadding);

            float top = InventoryPadding * 1.5f + ShopTabSize.y;
            float buttonsY = InventoryPadding + InventoryHintHeight;
            float bottom = buttonsY + TransferButtonsHeight + InventoryPadding * 0.5f;

            var viewport = new GameObject("List", typeof(RectTransform), typeof(RectMask2D));
            viewport.transform.SetParent(window, false);
            var viewportRect = (RectTransform)viewport.transform;
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = new Vector2(0.5f, 1f);
            viewportRect.offsetMin = new Vector2(InventoryPadding, bottom);
            viewportRect.offsetMax = new Vector2(-halfGap, -top);
            var list = new GameObject("Rows", typeof(RectTransform));
            list.transform.SetParent(viewport.transform, false);
            var listRect = (RectTransform)list.transform;
            listRect.anchorMin = Vector2.up;
            listRect.anchorMax = Vector2.one;
            listRect.pivot = new Vector2(0.5f, 1f);
            listRect.sizeDelta = Vector2.zero;
            AddVerticalLayout(list, 4f);
            list.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Text details = CreateInventoryText("Details", window, InventoryTextFontSize, FontStyle.Normal, TextAnchor.UpperLeft);
            details.supportRichText = true;
            details.resizeTextForBestFit = true; // une longue description rétrécit au lieu d'être coupée
            details.resizeTextMinSize = InventoryDetailsMinFontSize;
            details.resizeTextMaxSize = InventoryTextFontSize;
            var detailsRect = (RectTransform)details.transform;
            detailsRect.anchorMin = new Vector2(0.5f, 0f);
            detailsRect.anchorMax = Vector2.one;
            detailsRect.offsetMin = new Vector2(halfGap, bottom + ShopStepSize.y + InventoryPadding * 0.5f);
            detailsRect.offsetMax = new Vector2(-InventoryPadding, -top);

            float right = ShopWindowSize.x * 0.5f + halfGap;
            float rightEnd = ShopWindowSize.x - InventoryPadding;
            Button less = CreateShopButton("LessButton", window, "-", new Vector2(right, bottom), ShopStepSize);
            Button more = CreateShopButton("MoreButton", window, "+", new Vector2(rightEnd - ShopStepSize.x, bottom), ShopStepSize);
            Text quantity = CreateInventoryText("Quantity", window, InventoryTextFontSize, FontStyle.Bold, TextAnchor.MiddleCenter);
            PlaceFromBottomLeft((RectTransform)quantity.transform, new Vector2(right + ShopStepSize.x, bottom),
                new Vector2(rightEnd - right - ShopStepSize.x * 2f, ShopStepSize.y));

            Button trade = CreateShopButton("TradeButton", window, ShopBuyLabel, new Vector2(right, buttonsY), TransferButtonSize);
            Button close = CreateShopButton("CloseButton", window, CloseLabel, new Vector2(rightEnd - TransferButtonSize.x, buttonsY), TransferButtonSize);

            Text message = CreateInventoryText("Message", window, InventoryTextFontSize, FontStyle.Normal, TextAnchor.MiddleLeft);
            message.supportRichText = true;
            PlaceFromBottomLeft((RectTransform)message.transform, new Vector2(InventoryPadding, buttonsY),
                new Vector2(ShopWindowSize.x * 0.5f - InventoryPadding - halfGap, TransferButtonsHeight));

            Text hint = CreateInventoryText("Hint", window, InventoryHintFontSize, FontStyle.Italic, TextAnchor.LowerRight);
            hint.text = ShopHint;
            PlaceFromBottomLeft((RectTransform)hint.transform, new Vector2(InventoryPadding, InventoryPadding * 0.5f),
                new Vector2(ShopWindowSize.x - InventoryPadding * 2f, InventoryHintHeight));

            GameObject confirm = CreateConfirmation(content.transform, out Text question, out Button yes, out Button no);
            content.SetActive(false);

            var ui = go.AddComponent<ShopUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("content").objectReferenceValue = content;
            so.FindProperty("buyTab").objectReferenceValue = buyTab;
            so.FindProperty("sellTab").objectReferenceValue = sellTab;
            so.FindProperty("moneyLabel").objectReferenceValue = money;
            so.FindProperty("weightLabel").objectReferenceValue = weight;
            so.FindProperty("listViewport").objectReferenceValue = viewportRect;
            so.FindProperty("list").objectReferenceValue = listRect;
            so.FindProperty("detailsLabel").objectReferenceValue = details;
            so.FindProperty("quantityLabel").objectReferenceValue = quantity;
            so.FindProperty("lessButton").objectReferenceValue = less;
            so.FindProperty("moreButton").objectReferenceValue = more;
            so.FindProperty("tradeButton").objectReferenceValue = trade;
            so.FindProperty("closeButton").objectReferenceValue = close;
            so.FindProperty("messageLabel").objectReferenceValue = message;
            so.FindProperty("confirmPanel").objectReferenceValue = confirm;
            so.FindProperty("confirmLabel").objectReferenceValue = question;
            so.FindProperty("confirmYesButton").objectReferenceValue = yes;
            so.FindProperty("confirmNoButton").objectReferenceValue = no;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Choix de l'emplacement de sauvegarde masqué, piloté par SaveSlotUI : une ligne par emplacement (détail,
        /// Sauvegarder, Charger), message et Fermer en bas, confirmation par-dessus.
        /// </summary>
        static void BuildSaveSlotPanel(Transform parent)
        {
            var go = new GameObject(SaveSlotPanelName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Stretch((RectTransform)go.transform);

            Image overlay = CreatePdaImage("Content", go.transform, NoteOverlayColor, 0f);
            overlay.raycastTarget = true;
            GameObject content = overlay.gameObject;
            const float buttonsY = InventoryPadding + InventoryHintHeight;
            const float rowsY = buttonsY + TransferButtonsHeight + InventoryPadding;
            float rowsTop = rowsY + SaveManager.SlotCount * SaveSlotRowHeight;
            var size = new Vector2(SaveSlotWindowWidth, rowsTop + InventoryTitleHeight + InventoryPadding * 1.5f);
            Transform window = CreateShopWindow("Window", content.transform, size);
            float innerWidth = size.x - InventoryPadding * 2f;
            float right = size.x - InventoryPadding;

            Text title = CreateInventoryText("Title", window, InventoryTitleFontSize, FontStyle.Bold, TextAnchor.MiddleLeft);
            title.text = SaveSlotTitle;
            AnchorTop((RectTransform)title.transform, InventoryPadding, InventoryTitleHeight);

            var ui = go.AddComponent<SaveSlotUI>();
            var so = new SerializedObject(ui);
            SerializedProperty rows = so.FindProperty("rows");
            rows.arraySize = SaveManager.SlotCount;
            float loadX = right - TransferButtonSize.x;
            float saveX = loadX - InventoryPadding * 0.5f - TransferButtonSize.x;
            for (int i = 0; i < SaveManager.SlotCount; i++)
            {
                float y = rowsTop - (i + 1) * SaveSlotRowHeight;
                float buttonY = y + (SaveSlotRowHeight - TransferButtonSize.y) * 0.5f;
                Text label = CreateInventoryText($"Slot_{i + 1}", window, InventoryTextFontSize, FontStyle.Normal, TextAnchor.MiddleLeft);
                label.supportRichText = true;
                label.resizeTextForBestFit = true; // un lieu au nom long rétrécit au lieu d'être coupé
                label.resizeTextMinSize = InventoryDetailsMinFontSize;
                label.resizeTextMaxSize = InventoryTextFontSize;
                PlaceFromBottomLeft((RectTransform)label.transform, new Vector2(InventoryPadding, y),
                    new Vector2(saveX - InventoryPadding * 1.5f, SaveSlotRowHeight));
                SerializedProperty row = rows.GetArrayElementAtIndex(i);
                row.FindPropertyRelative("label").objectReferenceValue = label;
                row.FindPropertyRelative("saveButton").objectReferenceValue =
                    CreateShopButton($"SaveButton_{i + 1}", window, SaveLabel, new Vector2(saveX, buttonY), TransferButtonSize);
                row.FindPropertyRelative("loadButton").objectReferenceValue =
                    CreateShopButton($"LoadButton_{i + 1}", window, LoadLabel, new Vector2(loadX, buttonY), TransferButtonSize);
            }

            Button close = CreateShopButton("CloseButton", window, CloseLabel, new Vector2(loadX, buttonsY), TransferButtonSize);
            Text message = CreateInventoryText("Message", window, InventoryTextFontSize, FontStyle.Normal, TextAnchor.MiddleLeft);
            message.supportRichText = true;
            PlaceFromBottomLeft((RectTransform)message.transform, new Vector2(InventoryPadding, buttonsY),
                new Vector2(loadX - InventoryPadding * 1.5f, TransferButtonsHeight));
            Text hint = CreateInventoryText("Hint", window, InventoryHintFontSize, FontStyle.Italic, TextAnchor.LowerRight);
            hint.text = SaveSlotHint;
            PlaceFromBottomLeft((RectTransform)hint.transform, new Vector2(InventoryPadding, InventoryPadding * 0.5f),
                new Vector2(innerWidth, InventoryHintHeight));

            GameObject confirm = CreateConfirmation(content.transform, out Text question, out Button yes, out Button no);
            content.SetActive(false);

            // Lieux connus ; une autre scène est désignée par le nom de son fichier.
            SerializedProperty places = so.FindProperty("places");
            var known = new[]
            {
                (scene: HubBuilder.ScenePath, place: BarFacadeBuilder.LoadOrCreatePlaceName()),
                (scene: Sector1Builder.ScenePath, place: BarFacadeBuilder.LoadOrCreateDumpPlaceName()),
                (scene: WorldTerrainBuilder.ScenePathOf(WorldAttachBuilder.DumpCell), place: BarFacadeBuilder.LoadOrCreateDumpPlaceName()),
            };
            places.arraySize = known.Length;
            for (int i = 0; i < known.Length; i++)
            {
                SerializedProperty entry = places.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("scene").stringValue = known[i].scene;
                entry.FindPropertyRelative("place").objectReferenceValue = known[i].place;
            }

            so.FindProperty("content").objectReferenceValue = content;
            so.FindProperty("closeButton").objectReferenceValue = close;
            so.FindProperty("messageLabel").objectReferenceValue = message;
            so.FindProperty("confirmPanel").objectReferenceValue = confirm;
            so.FindProperty("confirmLabel").objectReferenceValue = question;
            so.FindProperty("confirmYesButton").objectReferenceValue = yes;
            so.FindProperty("confirmNoButton").objectReferenceValue = no;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Confirmation masquée ; son voile intercepte les clics destinés à la fenêtre.</summary>
        static GameObject CreateConfirmation(Transform content, out Text question, out Button yes, out Button no)
        {
            Image overlay = CreatePdaImage("Confirm", content, NoteOverlayColor, 0f);
            overlay.raycastTarget = true;
            Transform confirm = CreateShopWindow("Window", overlay.transform, ShopConfirmSize);
            question = CreateInventoryText("Question", confirm, InventoryTextFontSize, FontStyle.Normal, TextAnchor.MiddleCenter);
            PlaceFromBottomLeft((RectTransform)question.transform, new Vector2(InventoryPadding, InventoryPadding * 1.5f + TransferButtonsHeight),
                new Vector2(ShopConfirmSize.x - InventoryPadding * 2f, ShopConfirmSize.y - InventoryPadding * 2.5f - TransferButtonsHeight));
            yes = CreateShopButton("YesButton", confirm, ShopConfirmLabel, new Vector2(InventoryPadding, InventoryPadding), TransferButtonSize);
            no = CreateShopButton("NoButton", confirm, ShopCancelLabel,
                new Vector2(ShopConfirmSize.x - InventoryPadding - TransferButtonSize.x, InventoryPadding), TransferButtonSize);
            overlay.gameObject.SetActive(false);
            return overlay.gameObject;
        }

        /// <summary>Fond de fenêtre opaque, centré.</summary>
        static Transform CreateShopWindow(string name, Transform parent, Vector2 size)
        {
            Color color = InventoryWindowColor;
            color.a = 1f; // la confirmation ne laisse pas voir la fiche derrière
            Image image = CreatePdaImage(name, parent, color, 0f);
            var rect = (RectTransform)image.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;
            return rect;
        }

        static Button CreateShopButton(string name, Transform parent, string label, Vector2 bottomLeft, Vector2 size)
        {
            Button button = CreateTransferButton(name, parent, label, bottomLeft);
            ((RectTransform)button.transform).sizeDelta = size;
            return button;
        }

        static void PlaceFromBottomLeft(RectTransform rect, Vector2 bottomLeft, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.anchoredPosition = bottomLeft;
            rect.sizeDelta = size;
        }

        /// <summary>Bande de titre en haut d'une colonne (ancres horizontales <paramref name="xMin"/>–<paramref name="xMax"/>).</summary>
        static void AnchorColumnTop(RectTransform rect, float xMin, float xMax, float left, float right)
        {
            rect.anchorMin = new Vector2(xMin, 1f);
            rect.anchorMax = new Vector2(xMax, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(left, -InventoryPadding - InventoryTitleHeight);
            rect.offsetMax = new Vector2(-right, -InventoryPadding);
        }

        /// <summary>Colonne de lignes (VerticalLayoutGroup) entre le titre et les boutons.</summary>
        static RectTransform CreateColumn(string name, Transform parent, float xMin, float xMax, float left, float right, float top, float bottom)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = new Vector2(xMin, 0f);
            rect.anchorMax = new Vector2(xMax, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
            var layout = go.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 4f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return rect;
        }

        static Button CreateTransferButton(string name, Transform parent, string label, Vector2 bottomLeft)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.anchoredPosition = bottomLeft;
            rect.sizeDelta = TransferButtonSize;
            var image = go.AddComponent<Image>();
            image.color = TransferButtonColor;
            var button = go.AddComponent<Button>();
            button.targetGraphic = image;

            Text text = CreateInventoryText("Label", go.transform, InventoryTextFontSize, FontStyle.Bold, TextAnchor.MiddleCenter);
            text.text = label;
            Stretch((RectTransform)text.transform);
            return button;
        }

        static void AnchorTop(RectTransform rect, float padding, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(padding, -padding - height);
            rect.offsetMax = new Vector2(-padding, -padding);
        }

        static Text CreateInventoryText(string name, Transform parent, int fontSize, FontStyle style, TextAnchor alignment)
        {
            Text text = CreateNoteText(name, parent, fontSize, style, alignment);
            text.color = Color.white;
            return text;
        }

        /// <summary>Solde du joueur ; un montant très long rétrécit au lieu d'être coupé.</summary>
        static Text CreateMoneyText(Transform parent)
        {
            Text text = CreateInventoryText("Money", parent, MoneyFontSize, FontStyle.Bold, TextAnchor.MiddleLeft);
            text.color = MoneyColor;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = MoneyMinFontSize;
            text.resizeTextMaxSize = MoneyFontSize;
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = Color.black;
            outline.effectDistance = MoneyOutline;
            return text;
        }

        static Text CreateNoteText(string name, Transform parent, int fontSize, FontStyle style, TextAnchor alignment)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.alignment = alignment;
            text.color = NoteInkColor;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            return text;
        }

        static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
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

        /// <summary>Compteur de boulons en bas à droite et jauge de charge sous le centre, pilotés par BoltCounter.</summary>
        static void BuildBoltCounter(Transform parent)
        {
            var go = new GameObject(BoltCounterName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Stretch((RectTransform)go.transform);

            var labelGo = new GameObject("Count", typeof(RectTransform));
            labelGo.transform.SetParent(go.transform, false);
            var labelRect = (RectTransform)labelGo.transform;
            labelRect.anchorMin = labelRect.anchorMax = labelRect.pivot = new Vector2(1f, 0f);
            labelRect.anchoredPosition = BoltLabelMargin;
            labelRect.sizeDelta = BoltLabelSize;
            var label = labelGo.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = BoltLabelFontSize;
            label.alignment = TextAnchor.LowerRight;
            label.color = Color.white;
            label.raycastTarget = false;
            labelGo.AddComponent<Shadow>();

            var gauge = new GameObject("ChargeGauge", typeof(RectTransform));
            gauge.transform.SetParent(go.transform, false);
            var gaugeRect = (RectTransform)gauge.transform;
            gaugeRect.anchorMin = gaugeRect.anchorMax = gaugeRect.pivot = new Vector2(0.5f, 0.5f);
            gaugeRect.anchoredPosition = new Vector2(0f, BoltChargeOffsetY);
            gaugeRect.sizeDelta = BoltChargeSize;
            var background = gauge.AddComponent<Image>();
            background.color = BatteryBackgroundColor;
            background.raycastTarget = false;
            var group = gauge.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = group.blocksRaycasts = false;

            var area = new GameObject("FillArea", typeof(RectTransform));
            area.transform.SetParent(gauge.transform, false);
            var areaRect = (RectTransform)area.transform;
            areaRect.anchorMin = Vector2.zero;
            areaRect.anchorMax = Vector2.one;
            areaRect.offsetMin = new Vector2(BatteryPadding, BatteryPadding);
            areaRect.offsetMax = new Vector2(-BatteryPadding, -BatteryPadding);

            var fillGo = new GameObject("Fill", typeof(RectTransform));
            fillGo.transform.SetParent(area.transform, false);
            var fillRect = (RectTransform)fillGo.transform;
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = new Vector2(0f, 1f);
            fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;
            var fillImage = fillGo.AddComponent<Image>();
            fillImage.raycastTarget = false;

            var counter = go.AddComponent<BoltCounter>();
            var so = new SerializedObject(counter);
            so.FindProperty("countLabel").objectReferenceValue = label;
            so.FindProperty("chargeGroup").objectReferenceValue = group;
            so.FindProperty("chargeFill").objectReferenceValue = fillRect;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Charges de l'artefact répulsif porté en bas à droite, au-dessus des boulons, masquées sans répulsif porté (ArtifactChargesDisplay).</summary>
        static void BuildArtifactCharges(Transform parent)
        {
            var go = new GameObject(ArtifactChargesName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0f);
            rect.anchoredPosition = ArtifactChargesMargin;
            rect.sizeDelta = ArtifactChargesSize;
            var label = go.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = BoltLabelFontSize;
            label.alignment = TextAnchor.LowerRight;
            label.color = Color.white;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.raycastTarget = false;
            label.enabled = false;
            go.AddComponent<Shadow>();

            var display = go.AddComponent<ArtifactChargesDisplay>();
            var so = new SerializedObject(display);
            so.FindProperty("label").objectReferenceValue = label;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Compteur de munitions chargeur / réserve style PS1 en bas à droite, au-dessus des charges d'artefact :
        /// gros chiffres gras à contour dur, masqué hors visée (CombatHUD).
        /// </summary>
        static void BuildCombatHud(Transform parent)
        {
            var go = new GameObject(CombatHudName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0f);
            rect.anchoredPosition = CombatHudMargin;
            rect.sizeDelta = CombatHudSize;
            var label = go.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = CombatHudFontSize;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.LowerRight;
            label.supportRichText = true;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            label.enabled = false;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = Color.black;
            outline.effectDistance = CombatHudOutline;

            go.AddComponent<CombatHUD>();
        }

        /// <summary>Texte « F — &lt;Prompt&gt; » sous le centre de l'écran, masqué hors cible.</summary>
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

        /// <summary>Sous-titres des PNJ en bas au centre, lignes empilées vers le haut, masqués tant que personne ne parle.</summary>
        static void BuildSubtitles(Transform parent)
        {
            var go = new GameObject(SubtitlesName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, SubtitlesMarginY);
            rect.sizeDelta = SubtitlesSize;

            var text = go.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = SubtitlesFontSize;
            text.alignment = TextAnchor.LowerCenter;
            text.color = Color.white;
            text.raycastTarget = false;
            text.enabled = false;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = Color.black;
            outline.effectDistance = SubtitlesOutline;

            go.AddComponent<SubtitleUI>();
        }

        /// <summary>Notifications de quête en haut au centre, visibles aussi par-dessus les fenêtres, masquées sans événement.</summary>
        static void BuildQuestToast(Transform parent)
        {
            var go = new GameObject(QuestToastName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -QuestToastMarginY);
            rect.sizeDelta = QuestToastSize;

            var text = go.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = QuestToastFontSize;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = QuestToastMinFontSize;
            text.resizeTextMaxSize = QuestToastFontSize;
            text.alignment = TextAnchor.UpperCenter;
            text.color = Color.white;
            text.raycastTarget = false;
            text.enabled = false;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = Color.black;
            outline.effectDistance = SubtitlesOutline;

            go.AddComponent<QuestToast>();
        }

        /// <summary>Overlay de debug en haut à gauche, masqué ; F1 le bascule (Editor et builds de développement).</summary>
        static void BuildDebugOverlay(Transform parent)
        {
            var go = new GameObject(DebugOverlayName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = DebugOverlayMargin;
            rect.sizeDelta = DebugOverlaySize;

            var text = go.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = DebugOverlayFontSize;
            text.alignment = TextAnchor.UpperLeft;
            text.color = Color.white;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.enabled = false;
            go.AddComponent<Shadow>();

            go.AddComponent<DebugOverlay>();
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

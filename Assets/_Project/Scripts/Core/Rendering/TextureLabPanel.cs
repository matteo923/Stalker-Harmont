using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Harmont.Core.Rendering
{
    /// <summary>
    /// Panneau de diagnostic des textures (F4, Editor et builds de développement) : règle en direct _AffineAmount,
    /// _SnapResolution, le biais de mipmap et l'échelle de rendu (via <see cref="RetroResolution"/>), et bascule les
    /// surfaces de leurs UV en mètres à l'ancien étirement, une texture par face (_BaseMap_ST selon leur taille).
    /// Les surfaces reçoivent des copies de matériau et le biais des textures est restauré à la désactivation :
    /// aucun asset n'est modifié. Ouvert, il libère la souris et coupe les actions du joueur ; la caméra libre
    /// s'active depuis le panneau.
    /// </summary>
    public sealed class TextureLabPanel : MonoBehaviour
    {
        const string BuiltinFont = "LegacyRuntime.ttf";
        const float MaxSnapResolution = 540f;
        const float MaxMipBias = 3f;
        const int CanvasOrder = 500;
        const float Margin = 12f;

        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        static readonly int AffineId = Shader.PropertyToID("_AffineAmount");
        static readonly int SnapId = Shader.PropertyToID("_SnapResolution");

        [Tooltip("Surfaces réglées par le panneau (maillages à UV en mètres, matériau Harmont/RetroLit).")]
        [SerializeField] Renderer[] surfaces = System.Array.Empty<Renderer>();
        [Tooltip("Caméra libre, inactive au départ.")]
        [SerializeField] LabFreeCamera freeCamera;
        [Tooltip("Mètres couverts par une répétition de la texture dans les UV des surfaces.")]
        [SerializeField, Min(0.1f)] float metersPerTile = 2f;
        [Tooltip("Taille d'une ligne du panneau, en pixels (référence 1920 × 1080).")]
        [SerializeField] Vector2 rowSize = new(420f, 30f);

        readonly List<Material> _materials = new();
        readonly List<Material> _sharedMaterials = new();
        readonly Dictionary<Texture, float> _savedBias = new();

        RetroResolution _retro;
        GameStateController _gameState;
        GameObject _canvas;
        Text _affineLabel, _snapLabel, _mipLabel, _scaleLabel;
        Slider _affineSlider, _snapSlider, _mipSlider, _scaleSlider;
        Toggle _metricToggle, _cameraToggle;
        float _affine, _snap, _mipBias;
        bool _metricUV = true;

        public bool IsOpen => _canvas != null && _canvas.activeSelf;

        public float AffineAmount
        {
            get => _affine;
            set
            {
                _affine = Mathf.Clamp01(value);
                foreach (Material material in _materials) material.SetFloat(AffineId, _affine);
                Refresh();
            }
        }

        public float SnapResolution
        {
            get => _snap;
            set
            {
                _snap = Mathf.Clamp(value, 0f, MaxSnapResolution);
                foreach (Material material in _materials) material.SetFloat(SnapId, _snap);
                Refresh();
            }
        }

        /// <summary>Biais ajouté à celui d'import des textures (positif : mips plus petits, donc plus flous).</summary>
        public float MipBias
        {
            get => _mipBias;
            set
            {
                _mipBias = Mathf.Clamp(value, -MaxMipBias, MaxMipBias);
                foreach (KeyValuePair<Texture, float> saved in _savedBias) saved.Key.mipMapBias = saved.Value + _mipBias;
                Refresh();
            }
        }

        public RetroScale RenderScale
        {
            get => _retro != null ? _retro.Mode : RetroScale.Full;
            set
            {
                if (_retro != null) _retro.Mode = value;
                Refresh();
            }
        }

        /// <summary>Vrai : UV des maillages, une texture tous les metersPerTile mètres. Faux : une texture par face, étirée.</summary>
        public bool MetricUV
        {
            get => _metricUV;
            set
            {
                _metricUV = value;
                for (int i = 0; i < _materials.Count; i++)
                    _materials[i].SetTextureScale(BaseMapId, value ? _sharedMaterials[i].GetTextureScale(BaseMapId) : StretchScale(surfaces[i]));
                Refresh();
            }
        }

        void Awake()
        {
            if (!Debug.isDebugBuild) Destroy(gameObject);
        }

        void OnEnable()
        {
            foreach (Renderer surface in surfaces)
            {
                Material shared = surface.sharedMaterial;
                var copy = new Material(shared) { name = shared.name + " (Texture Lab)" };
                surface.sharedMaterial = copy;
                _sharedMaterials.Add(shared);
                _materials.Add(copy);

                Texture texture = shared.GetTexture(BaseMapId);
                if (texture != null) _savedBias.TryAdd(texture, texture.mipMapBias);
            }

            if (_materials.Count == 0) return;
            _affine = _materials[0].GetFloat(AffineId);
            _snap = _materials[0].GetFloat(SnapId);
        }

        void Start()
        {
            _retro = FindAnyObjectByType<RetroResolution>();
            _gameState = FindAnyObjectByType<GameStateController>();
            _canvas = CreatePanel();
            _canvas.SetActive(false);
        }

        void OnDisable()
        {
            SetOpen(false);
            foreach (KeyValuePair<Texture, float> saved in _savedBias)
                if (saved.Key != null) saved.Key.mipMapBias = saved.Value;
            _savedBias.Clear();

            for (int i = 0; i < _materials.Count; i++)
            {
                if (surfaces[i] != null) surfaces[i].sharedMaterial = _sharedMaterials[i];
                Destroy(_materials[i]);
            }
            _materials.Clear();
            _sharedMaterials.Clear();
            _mipBias = 0f;
            _metricUV = true;
        }

        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f4Key.wasPressedThisFrame) SetOpen(!IsOpen);
            // F3 change aussi l'échelle.
            if (IsOpen && _retro != null && (int)_scaleSlider.value != (int)_retro.Mode) Refresh();
        }

        public void SetOpen(bool open)
        {
            if (_canvas == null || open == IsOpen) return;
            _canvas.SetActive(open);

            if (open)
            {
                InputActionAsset actions = InputSystem.actions;
                if (actions != null)
                {
                    actions.FindActionMap("Player", true).Disable();
                    actions.FindActionMap("UI", true).Enable();
                }
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                Refresh();
            }
            else
            {
                SetFreeCamera(false);
                if (_gameState != null) _gameState.RefreshControls();
            }
        }

        public void SetFreeCamera(bool active)
        {
            if (freeCamera != null) freeCamera.gameObject.SetActive(active);
            if (_cameraToggle != null) _cameraToggle.SetIsOnWithoutNotify(active);
        }

        /// <summary>Échelle qui ramène à une texture par face les deux grandes dimensions (la plus petite est l'épaisseur).</summary>
        Vector2 StretchScale(Renderer surface)
        {
            Vector3 size = surface.bounds.size;
            Vector2 meters = size.y <= size.x && size.y <= size.z ? new Vector2(size.x, size.z)
                : size.z <= size.x ? new Vector2(size.x, size.y)
                : new Vector2(size.z, size.y);
            return new Vector2(metersPerTile / meters.x, metersPerTile / meters.y);
        }

        void Refresh()
        {
            if (_canvas == null) return;
            _affineSlider.SetValueWithoutNotify(_affine);
            _snapSlider.SetValueWithoutNotify(_snap);
            _mipSlider.SetValueWithoutNotify(_mipBias);
            _scaleSlider.SetValueWithoutNotify((int)RenderScale);
            _metricToggle.SetIsOnWithoutNotify(_metricUV);
            _affineLabel.text = $"_AffineAmount : {_affine:0.00}";
            _snapLabel.text = _snap > 0f ? $"_SnapResolution : {_snap:0} lignes" : "_SnapResolution : désactivé";
            _mipLabel.text = $"Biais de mipmap : {_mipBias:+0.0;-0.0;0}";
            _scaleLabel.text = $"Échelle de rendu : {RetroResolution.ScaleOf(RenderScale):0.##}";
        }

        GameObject CreatePanel()
        {
            var canvasGo = new GameObject("TextureLabCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = CanvasOrder;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            var background = new GameObject("Background", typeof(Image));
            background.transform.SetParent(canvasGo.transform, false);
            background.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.75f);
            var root = (RectTransform)background.transform;
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(1f, 1f);
            root.anchoredPosition = new Vector2(-Margin, -Margin);

            int row = 0;
            CreateLabel(root, row++).text = "Texture Lab (F4)";
            _affineLabel = CreateLabel(root, row++);
            _affineSlider = CreateSlider(root, row++, 0f, 1f, false, value => AffineAmount = value);
            _snapLabel = CreateLabel(root, row++);
            _snapSlider = CreateSlider(root, row++, 0f, MaxSnapResolution, true, value => SnapResolution = value);
            _mipLabel = CreateLabel(root, row++);
            _mipSlider = CreateSlider(root, row++, -MaxMipBias, MaxMipBias, false, value => MipBias = value);
            _scaleLabel = CreateLabel(root, row++);
            _scaleSlider = CreateSlider(root, row++, (int)RetroScale.Full, (int)RetroScale.Half, true,
                value => RenderScale = (RetroScale)(int)value);
            _metricToggle = CreateToggle(root, row++, $"UV en mètres (1 texture / {metersPerTile:0.#} m)", value => MetricUV = value);
            _cameraToggle = CreateToggle(root, row++, "Caméra libre (ZQSD, A/E, Maj, clic droit)", SetFreeCamera);
            root.sizeDelta = new Vector2(rowSize.x + 2f * Margin, row * rowSize.y + 2f * Margin);
            return canvasGo;
        }

        Text CreateLabel(RectTransform parent, int row)
        {
            GameObject go = DefaultControls.CreateText(new DefaultControls.Resources());
            Place(go, parent, row);
            var text = go.GetComponent<Text>();
            SetupText(text);
            return text;
        }

        Slider CreateSlider(RectTransform parent, int row, float min, float max, bool whole, UnityEngine.Events.UnityAction<float> changed)
        {
            GameObject go = DefaultControls.CreateSlider(new DefaultControls.Resources());
            Place(go, parent, row);
            var slider = go.GetComponent<Slider>();
            Transform background = go.transform.Find("Background");
            if (background != null) background.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.25f);
            slider.fillRect.GetComponent<Image>().color = new Color(0.85f, 0.75f, 0.35f, 0.9f);
            slider.navigation = new Navigation { mode = Navigation.Mode.None }; // ZQSD déplace la caméra, pas le curseur
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = whole;
            slider.onValueChanged.AddListener(changed);
            return slider;
        }

        Toggle CreateToggle(RectTransform parent, int row, string label, UnityEngine.Events.UnityAction<bool> changed)
        {
            GameObject go = DefaultControls.CreateToggle(new DefaultControls.Resources());
            Place(go, parent, row);
            var toggle = go.GetComponent<Toggle>();
            toggle.graphic.color = new Color(0.85f, 0.55f, 0.1f);
            var text = go.GetComponentInChildren<Text>();
            text.text = label;
            SetupText(text);
            toggle.navigation = new Navigation { mode = Navigation.Mode.None };
            toggle.isOn = false;
            toggle.onValueChanged.AddListener(changed);
            return toggle;
        }

        void Place(GameObject go, RectTransform parent, int row)
        {
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(Margin, -Margin - row * rowSize.y);
            rect.sizeDelta = new Vector2(rowSize.x, rowSize.y - 6f);
        }

        static void SetupText(Text text)
        {
            text.font = Resources.GetBuiltinResource<Font>(BuiltinFont);
            text.fontSize = 18;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
        }
    }
}

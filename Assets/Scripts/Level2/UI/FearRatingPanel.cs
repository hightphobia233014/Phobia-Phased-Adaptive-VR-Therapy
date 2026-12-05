using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FearExposure.Level1;
using FearExposure.UI;

namespace FearExposure.Level2
{
    /// <summary>
    /// World-space 0-10 clinical SUD (Subjective Units of Distress) fear slider
    /// displayed before and after each exposure task:
    /// "How scared do you feel right now?"
    /// Supports both dragging the large slider and clicking numbered 0..10 pads in VR/Simulator.
    /// </summary>
    public class FearRatingPanel : MonoBehaviour
    {
        // Built in the scene by the editor tool (UI > Build Panels Into Scenes); built here only if missing.
        [SerializeField] private Canvas _canvas;
        [SerializeField] private TMP_Text _headerText;
        [SerializeField] private TMP_Text _promptText;
        [SerializeField] private TMP_Text _selectedValueText;
        [SerializeField] private Slider _slider;
        [SerializeField] private Image _sliderFill;
        [SerializeField] private Image[] _numberBtnImages = new Image[11];
        [SerializeField] private Button[] _numberButtons = new Button[11];
        [SerializeField] private Button _confirmButton;

        private int _currentValue = 3;
        private Action<int> _onSubmit;
        private bool _built;
        private float _strayTimer;

        private void Update()
        {
            if (_canvas != null && _canvas.gameObject.activeSelf)
                Level2WorldUIFactory.MaintainComfortableFacing(_canvas.transform, ref _strayTimer, 1.85f, 0.02f);
        }

        public static FearRatingPanel EnsureInScene()
        {
            var existing = FindAnyObjectByType<FearRatingPanel>();
            if (existing != null) return existing;
            GameObject go = new GameObject("FearRatingPanel");
            return go.AddComponent<FearRatingPanel>();
        }

        private void Awake()
        {
            EnsureBuilt();
            if (_canvas != null) _canvas.gameObject.SetActive(false);
        }

        private void EnsureBuilt()
        {
            if (_built) return;
            _built = true;
            if (_canvas == null) BuildVisuals();
            Wire();
        }

        /// <summary>Listeners are not saved with the scene, so they are added at runtime.</summary>
        private void Wire()
        {
            if (_slider != null) _slider.onValueChanged.AddListener(v => SetValue(Mathf.RoundToInt(v), false));
            for (int i = 0; i < _numberButtons.Length; i++)
            {
                int val = i;
                if (_numberButtons[i] == null) continue;
                _numberButtons[i].onClick.AddListener(() =>
                {
                    TherapyAudioController.Instance?.PlayUiClick();
                    SetValue(val, true);
                });
            }
            if (_confirmButton != null) _confirmButton.onClick.AddListener(Submit);
            SetValue(3);
        }

#if UNITY_EDITOR
        /// <summary>Editor only: (re)creates the panel as real objects under this GameObject, hidden.</summary>
        public void EditorBake()
        {
            if (_canvas != null) DestroyImmediate(_canvas.gameObject);
            _canvas = null;
            BuildVisuals();
            SetValue(3);
            _canvas.gameObject.SetActive(false);
        }
#endif

        private void BuildVisuals()
        {
            _canvas = Level2WorldUIFactory.CreateWorldCanvas("FearRating_Canvas", transform, new Vector2(1240, 740), true);

            _headerText = Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "Header", "Pre-Task Check-In",
                new Vector2(0, 295), new Vector2(1100, 56), VRTheme.Size(TextRole.Label), TextAlignmentOptions.Center, VRTheme.TextLow);

            _promptText = Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "Question", "How scared do you feel right now?",
                new Vector2(0, 225), new Vector2(1100, 80), VRTheme.Size(TextRole.Title), TextAlignmentOptions.Center, VRTheme.TextHigh, FontStyles.Bold);

            _selectedValueText = Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "SelectedValue", "3 / 10  —  Mild Unease",
                new Vector2(0, 135), new Vector2(960, 64), VRTheme.Size(TextRole.Heading), TextAlignmentOptions.Center, VRTheme.Success, FontStyles.Bold);

            BuildSlider();
            BuildNumberButtons();

            Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "ScaleHintLeft", "0  Completely calm",
                new Vector2(-370, -130), new Vector2(420, 50), VRTheme.Size(TextRole.Caption), TextAlignmentOptions.Left, VRTheme.TextLow);

            Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "ScaleHintRight", "Extreme fear  10",
                new Vector2(370, -130), new Vector2(420, 50), VRTheme.Size(TextRole.Caption), TextAlignmentOptions.Right, VRTheme.TextLow);

            Button confirmBtn = Level2WorldUIFactory.CreateButton(
                _canvas.transform, "ConfirmBtn", "Confirm rating",
                new Vector2(0, -260), new Vector2(440, 120), VRTheme.Accent, 40f);
            _confirmButton = confirmBtn;
        }

        private void BuildSlider()
        {
            GameObject sliderGo = new GameObject("FearSlider");
            sliderGo.transform.SetParent(_canvas.transform, false);
            RectTransform rt = sliderGo.AddComponent<RectTransform>();
            rt.anchoredPosition = new Vector2(0, 45);
            rt.sizeDelta = new Vector2(980, 54);

            GameObject bgGo = new GameObject("Background");
            bgGo.transform.SetParent(sliderGo.transform, false);
            Image bgImg = bgGo.AddComponent<Image>();
            bgImg.raycastTarget = true;
            RectTransform bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0, 0.32f);
            bgRt.anchorMax = new Vector2(1, 0.68f);
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;

            GameObject fillArea = new GameObject("Fill Area");
            fillArea.transform.SetParent(sliderGo.transform, false);
            RectTransform faRt = fillArea.AddComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0, 0.32f);
            faRt.anchorMax = new Vector2(1, 0.68f);
            faRt.offsetMin = Vector2.zero;
            faRt.offsetMax = new Vector2(-16, 0);

            GameObject fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(fillArea.transform, false);
            _sliderFill = fillGo.AddComponent<Image>();
            _sliderFill.raycastTarget = false;
            RectTransform fRt = fillGo.GetComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = Vector2.one;
            fRt.offsetMin = Vector2.zero;
            fRt.offsetMax = Vector2.zero;

            GameObject handleArea = new GameObject("Handle Slide Area");
            handleArea.transform.SetParent(sliderGo.transform, false);
            RectTransform haRt = handleArea.AddComponent<RectTransform>();
            haRt.anchorMin = Vector2.zero;
            haRt.anchorMax = Vector2.one;
            haRt.offsetMin = new Vector2(16, 0);
            haRt.offsetMax = new Vector2(-16, 0);

            GameObject handleGo = new GameObject("Handle");
            handleGo.transform.SetParent(handleArea.transform, false);
            Image handleImg = handleGo.AddComponent<Image>();
            RectTransform hRt = handleGo.GetComponent<RectTransform>();
            hRt.sizeDelta = new Vector2(48, 0); // full slider height: a 48 x 54 mm pill
            hRt.anchorMin = new Vector2(0f, 0f);
            hRt.anchorMax = new Vector2(0f, 1f);

            // Track, fill and handle: one shape language with the rest of the panel.
            VRTheme.Fill(bgImg, VRTheme.Surface, VRTheme.RadiusPill);
            VRTheme.Fill(_sliderFill, VRTheme.Success, VRTheme.RadiusPill);
            VRTheme.Fill(handleImg, VRTheme.TextHigh, VRTheme.RadiusPill);

            _slider = sliderGo.AddComponent<Slider>();
            _slider.fillRect = fRt;
            _slider.handleRect = hRt;
            _slider.minValue = 0;
            _slider.maxValue = 10;
            _slider.wholeNumbers = true;
        }

        private void BuildNumberButtons()
        {
            float startX = -500f;
            float stepX = 100f;
            for (int i = 0; i <= 10; i++)
            {
                int val = i;
                Button btn = Level2WorldUIFactory.CreateButton(
                    _canvas.transform,
                    $"Btn_{val}",
                    val.ToString(),
                    new Vector2(startX + i * stepX, -48),
                    new Vector2(88, 96),
                    VRTheme.Surface,
                    36f);
                _numberBtnImages[i] = btn.GetComponent<Image>();
                _numberButtons[i] = btn;
            }
        }

        private static Color GetScaleColor(int v)
        {
            if (v <= 3) return VRTheme.Success;
            if (v <= 6) return VRTheme.Warning;
            return VRTheme.Danger;
        }

        private static string GetScaleDescriptor(int v)
        {
            if (v == 0) return "Completely Calm";
            if (v <= 2) return "Slight Tension";
            if (v <= 4) return "Mild Fear";
            if (v <= 6) return "Moderate Fear";
            if (v <= 8) return "High Fear";
            return "Extreme Fear";
        }

        private void SetValue(int val, bool syncSlider = true)
        {
            _currentValue = Mathf.Clamp(val, 0, 10);
            if (syncSlider && _slider != null && Mathf.RoundToInt(_slider.value) != _currentValue)
                _slider.SetValueWithoutNotify(_currentValue);

            Color c = GetScaleColor(_currentValue);
            if (_sliderFill != null) _sliderFill.color = c;
            if (_selectedValueText != null)
            {
                _selectedValueText.text = $"{_currentValue} / 10  —  {GetScaleDescriptor(_currentValue)}";
                _selectedValueText.color = c;
            }

            for (int i = 0; i <= 10; i++)
            {
                if (_numberBtnImages[i] == null) continue;
                bool selected = i == _currentValue;
                // Selected: filled with its band colour. Others: neutral, so the choice is the only colour in the row.
                _numberBtnImages[i].color = selected ? GetScaleColor(i) : VRTheme.Surface;
                TMP_Text lbl = _numberBtnImages[i].GetComponentInChildren<TMP_Text>(true);
                if (lbl != null) lbl.color = selected ? VRTheme.OnAccent : VRTheme.TextMid;
            }
        }

        public void ShowPrompt(string headerTitle, int initialValue, Action<int> onSubmitted)
        {
            EnsureBuilt();
            _onSubmit = onSubmitted;
            if (_headerText != null) _headerText.text = headerTitle;
            SetValue(initialValue, true);
            Level2WorldUIFactory.PlaceInFrontOfPlayer(_canvas.transform, 1.85f, 0.02f);
            _canvas.gameObject.SetActive(true);
        }

        public void Hide()
        {
            if (_canvas != null) _canvas.gameObject.SetActive(false);
        }

        private void Submit()
        {
            TherapyAudioController.Instance?.PlayUiClick();
            Hide();
            _onSubmit?.Invoke(_currentValue);
        }
    }
}

using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FearExposure.Level1;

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
        private Canvas _canvas;
        private TMP_Text _headerText;
        private TMP_Text _promptText;
        private TMP_Text _selectedValueText;
        private Slider _slider;
        private Image _sliderFill;
        private Image[] _numberBtnImages = new Image[11];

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

            _canvas = Level2WorldUIFactory.CreateWorldCanvas("FearRating_Canvas", transform, new Vector2(1240, 740), true);

            _headerText = Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "Header", "Pre-Task Check-In",
                new Vector2(0, 290), new Vector2(1100, 70), 42f, TextAlignmentOptions.Center, Level2WorldUIFactory.AccentCyan, FontStyles.Bold);

            _promptText = Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "Question", "How scared do you feel right now?",
                new Vector2(0, 210), new Vector2(1100, 80), 48f, TextAlignmentOptions.Center, Color.white, FontStyles.Bold);

            _selectedValueText = Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "SelectedValue", "3 / 10  —  Mild Unease",
                new Vector2(0, 120), new Vector2(960, 70), 40f, TextAlignmentOptions.Center, Level2WorldUIFactory.AccentEmerald, FontStyles.Bold);

            BuildSlider();
            BuildNumberButtons();

            Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "ScaleHintLeft", "0 = Completely Calm",
                new Vector2(-410, -120), new Vector2(360, 50), 26f, TextAlignmentOptions.Left, Level2WorldUIFactory.AccentEmerald);

            Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "ScaleHintRight", "10 = Extreme Fear",
                new Vector2(410, -120), new Vector2(360, 50), 26f, TextAlignmentOptions.Right, Level2WorldUIFactory.AccentRed);

            Button confirmBtn = Level2WorldUIFactory.CreateButton(
                _canvas.transform, "ConfirmBtn", "Confirm Rating",
                new Vector2(0, -255), new Vector2(420, 115), Level2WorldUIFactory.AccentEmerald, 40f);
            confirmBtn.onClick.AddListener(Submit);

            SetValue(3);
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
            bgImg.color = new Color(0.18f, 0.23f, 0.32f, 1f);
            bgImg.raycastTarget = true;
            RectTransform bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0, 0.25f);
            bgRt.anchorMax = new Vector2(1, 0.75f);
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;

            GameObject fillArea = new GameObject("Fill Area");
            fillArea.transform.SetParent(sliderGo.transform, false);
            RectTransform faRt = fillArea.AddComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0, 0.25f);
            faRt.anchorMax = new Vector2(1, 0.75f);
            faRt.offsetMin = new Vector2(10, 0);
            faRt.offsetMax = new Vector2(-10, 0);

            GameObject fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(fillArea.transform, false);
            _sliderFill = fillGo.AddComponent<Image>();
            _sliderFill.color = Level2WorldUIFactory.AccentEmerald;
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
            handleImg.color = Color.white;
            RectTransform hRt = handleGo.GetComponent<RectTransform>();
            hRt.sizeDelta = new Vector2(36, 56);

            _slider = sliderGo.AddComponent<Slider>();
            _slider.fillRect = fRt;
            _slider.handleRect = hRt;
            _slider.minValue = 0;
            _slider.maxValue = 10;
            _slider.wholeNumbers = true;
            _slider.onValueChanged.AddListener(v => SetValue(Mathf.RoundToInt(v), false));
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
                    GetScaleColor(val) * 0.65f,
                    36f);
                _numberBtnImages[i] = btn.GetComponent<Image>();
                btn.onClick.AddListener(() =>
                {
                    TherapyAudioController.Instance?.PlayUiClick();
                    SetValue(val, true);
                });
            }
        }

        private static Color GetScaleColor(int v)
        {
            if (v <= 3) return Level2WorldUIFactory.AccentEmerald;
            if (v <= 6) return Level2WorldUIFactory.AccentAmber;
            return Level2WorldUIFactory.AccentRed;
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
                _numberBtnImages[i].color = selected ? GetScaleColor(i) : (GetScaleColor(i) * 0.42f);
                _numberBtnImages[i].rectTransform.localScale = selected ? Vector3.one * 1.12f : Vector3.one;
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

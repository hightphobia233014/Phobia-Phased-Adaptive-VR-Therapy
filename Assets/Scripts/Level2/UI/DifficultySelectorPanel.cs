using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FearExposure.UI;

namespace FearExposure.Level2
{
    /// <summary>
    /// World-space difficulty selector for Task 2 (Crumbling Bridge):
    /// Easy (4s delay, no gaps), Medium (2.5s, a few gaps), Hard (1.5s, more gaps).
    /// </summary>
    public class DifficultySelectorPanel : MonoBehaviour
    {
        // Built in the scene by the editor tool (UI > Build Panels Into Scenes); built here only if missing.
        [SerializeField] private Canvas _canvas;
        private BridgeDifficulty _selected = BridgeDifficulty.Easy;
        [SerializeField] private Image[] _optionImages = new Image[3];
        [SerializeField] private TMP_Text _descText;
        [SerializeField] private Button[] _optionButtons = new Button[3];
        [SerializeField] private Button _startButton;
        private Action<BridgeDifficulty> _onConfirm;
        private bool _built;
        private float _strayTimer;

        private void Update()
        {
            if (_canvas != null && _canvas.gameObject.activeSelf)
                Level2WorldUIFactory.MaintainComfortableFacing(_canvas.transform, ref _strayTimer, 1.9f, 0.02f);
        }

        public static DifficultySelectorPanel EnsureInScene()
        {
            var existing = FindAnyObjectByType<DifficultySelectorPanel>();
            if (existing != null) return existing;
            GameObject go = new GameObject("DifficultySelectorPanel");
            return go.AddComponent<DifficultySelectorPanel>();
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
            if (_optionButtons[0] != null) _optionButtons[0].onClick.AddListener(() => Select(BridgeDifficulty.Easy));
            if (_optionButtons[1] != null) _optionButtons[1].onClick.AddListener(() => Select(BridgeDifficulty.Medium));
            if (_optionButtons[2] != null) _optionButtons[2].onClick.AddListener(() => Select(BridgeDifficulty.Hard));
            if (_startButton != null) _startButton.onClick.AddListener(Confirm);
            Select(BridgeDifficulty.Easy, false);
        }

#if UNITY_EDITOR
        /// <summary>Editor only: (re)creates the panel as real objects under this GameObject, hidden.</summary>
        public void EditorBake()
        {
            if (_canvas != null) DestroyImmediate(_canvas.gameObject);
            _canvas = null;
            BuildVisuals();
            Select(BridgeDifficulty.Easy, false);
            _canvas.gameObject.SetActive(false);
        }
#endif

        private void BuildVisuals()
        {
            _canvas = Level2WorldUIFactory.CreateWorldCanvas("Difficulty_Canvas", transform, new Vector2(1180, 680), true);

            Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "Title", "Crumbling bridge",
                new Vector2(0, 245), new Vector2(1060, 72), VRTheme.Size(TextRole.Title), TextAlignmentOptions.Center, VRTheme.TextHigh, FontStyles.Bold);
            Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "Eyebrow", "Task 2  ·  Choose how hard it is",
                new Vector2(0, 300), new Vector2(1060, 44), VRTheme.Size(TextRole.Caption), TextAlignmentOptions.Center, VRTheme.TextLow);

            Button easyBtn = Level2WorldUIFactory.CreateButton(_canvas.transform, "EasyBtn", "Easy\n<size=30>4.0 s per slat</size>", new Vector2(-340, 90), new Vector2(300, 145), VRTheme.Surface, 40f);
            Button medBtn = Level2WorldUIFactory.CreateButton(_canvas.transform, "MedBtn", "Medium\n<size=30>2.5 s, some gaps</size>", new Vector2(0, 90), new Vector2(300, 145), VRTheme.Surface, 40f);
            Button hardBtn = Level2WorldUIFactory.CreateButton(_canvas.transform, "HardBtn", "Hard\n<size=30>1.5 s, more gaps</size>", new Vector2(340, 90), new Vector2(300, 145), VRTheme.Surface, 40f);

            _optionImages[0] = easyBtn.GetComponent<Image>();
            _optionImages[1] = medBtn.GetComponent<Image>();
            _optionImages[2] = hardBtn.GetComponent<Image>();

            _optionButtons[0] = easyBtn;
            _optionButtons[1] = medBtn;
            _optionButtons[2] = hardBtn;

            _descText = Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "Details", "",
                new Vector2(0, -60), new Vector2(1000, 95), VRTheme.Size(TextRole.Label), TextAlignmentOptions.Center, VRTheme.TextMid);

            Button startBtn = Level2WorldUIFactory.CreateButton(
                _canvas.transform, "StartBridgeBtn", "Start bridge",
                new Vector2(0, -215), new Vector2(400, 120), VRTheme.Accent, 40f);
            _startButton = startBtn;
        }

        private void Select(BridgeDifficulty diff, bool playSound = true)
        {
            if (playSound) TherapyAudioController.Instance?.PlayUiClick();
            _selected = diff;

            // Like a segmented control: the chosen option is raised and outlined in the accent, the rest stay neutral.
            for (int i = 0; i < 3; i++)
            {
                if (_optionImages[i] == null) continue;
                bool active = i == (int)diff;
                _optionImages[i].color = active ? VRTheme.SurfaceRaised : VRTheme.Surface;
                Outline ring = _optionImages[i].GetComponent<Outline>();
                if (ring == null) ring = _optionImages[i].gameObject.AddComponent<Outline>();
                ring.effectColor = VRTheme.Accent;
                ring.effectDistance = new Vector2(4f, -4f);
                ring.enabled = active;
                TMP_Text lbl = _optionImages[i].GetComponentInChildren<TMP_Text>(true);
                if (lbl != null) lbl.color = active ? VRTheme.TextHigh : VRTheme.TextMid;
            }

            if (_descText != null)
            {
                switch (diff)
                {
                    case BridgeDifficulty.Easy:
                        _descText.text = "Easy: Every slat holds 4.0 seconds before dropping. No missing slats.";
                        break;
                    case BridgeDifficulty.Medium:
                        _descText.text = "Medium: Slats drop after 2.5 seconds with a few single gaps to step over.";
                        break;
                    case BridgeDifficulty.Hard:
                        _descText.text = "Hard: Slats drop after 1.5 seconds with extra gaps. Earn \"No Turning Back\" badge!";
                        break;
                }
            }
        }

        public void Show(BridgeDifficulty defaultDiff, Action<BridgeDifficulty> onConfirmed)
        {
            EnsureBuilt();
            _onConfirm = onConfirmed;
            Select(defaultDiff, false);
            Level2WorldUIFactory.PlaceInFrontOfPlayer(_canvas.transform, 1.9f, 0.02f);
            _canvas.gameObject.SetActive(true);
        }

        public void Hide()
        {
            if (_canvas != null) _canvas.gameObject.SetActive(false);
        }

        private void Confirm()
        {
            TherapyAudioController.Instance?.PlayUiClick();
            Hide();
            _onConfirm?.Invoke(_selected);
        }
    }
}

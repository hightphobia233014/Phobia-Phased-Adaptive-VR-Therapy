using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FearExposure.Level2
{
    /// <summary>
    /// World-space difficulty selector for Task 2 (Crumbling Bridge):
    /// Easy (4s delay, no gaps), Medium (2.5s, a few gaps), Hard (1.5s, more gaps).
    /// </summary>
    public class DifficultySelectorPanel : MonoBehaviour
    {
        private Canvas _canvas;
        private BridgeDifficulty _selected = BridgeDifficulty.Easy;
        private Image[] _optionImages = new Image[3];
        private TMP_Text _descText;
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

            _canvas = Level2WorldUIFactory.CreateWorldCanvas("Difficulty_Canvas", transform, new Vector2(1180, 680), true);

            Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "Title", "Task 2: Crumbling Bridge — Choose Difficulty",
                new Vector2(0, 250), new Vector2(1060, 80), 44f, TextAlignmentOptions.Center, Level2WorldUIFactory.AccentCyan, FontStyles.Bold);

            Button easyBtn = Level2WorldUIFactory.CreateButton(_canvas.transform, "EasyBtn", "EASY\n4.0s Delay", new Vector2(-340, 80), new Vector2(300, 145), Level2WorldUIFactory.AccentEmerald, 34f);
            Button medBtn = Level2WorldUIFactory.CreateButton(_canvas.transform, "MedBtn", "MEDIUM\n2.5s + Gaps", new Vector2(0, 80), new Vector2(300, 145), Level2WorldUIFactory.AccentAmber, 34f);
            Button hardBtn = Level2WorldUIFactory.CreateButton(_canvas.transform, "HardBtn", "HARD\n1.5s + More Gaps", new Vector2(340, 80), new Vector2(300, 145), Level2WorldUIFactory.AccentRed, 34f);

            _optionImages[0] = easyBtn.GetComponent<Image>();
            _optionImages[1] = medBtn.GetComponent<Image>();
            _optionImages[2] = hardBtn.GetComponent<Image>();

            easyBtn.onClick.AddListener(() => Select(BridgeDifficulty.Easy));
            medBtn.onClick.AddListener(() => Select(BridgeDifficulty.Medium));
            hardBtn.onClick.AddListener(() => Select(BridgeDifficulty.Hard));

            _descText = Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "Details", "",
                new Vector2(0, -65), new Vector2(1000, 95), 32f, TextAlignmentOptions.Center, Color.white);

            Button startBtn = Level2WorldUIFactory.CreateButton(
                _canvas.transform, "StartBridgeBtn", "Start Bridge",
                new Vector2(0, -215), new Vector2(380, 115), Level2WorldUIFactory.AccentCyan, 40f);
            startBtn.onClick.AddListener(Confirm);

            Select(BridgeDifficulty.Easy, false);
        }

        private void Select(BridgeDifficulty diff, bool playSound = true)
        {
            if (playSound) TherapyAudioController.Instance?.PlayUiClick();
            _selected = diff;

            Color[] baseCols = { Level2WorldUIFactory.AccentEmerald, Level2WorldUIFactory.AccentAmber, Level2WorldUIFactory.AccentRed };
            for (int i = 0; i < 3; i++)
            {
                if (_optionImages[i] == null) continue;
                bool active = i == (int)diff;
                _optionImages[i].color = active ? baseCols[i] : baseCols[i] * 0.38f;
                _optionImages[i].rectTransform.localScale = active ? Vector3.one * 1.07f : Vector3.one;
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

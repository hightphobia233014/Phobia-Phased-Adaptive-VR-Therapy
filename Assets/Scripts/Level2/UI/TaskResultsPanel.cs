using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FearExposure.UI;

namespace FearExposure.Level2
{
    /// <summary>
    /// World-space Results board shown after each exposure task:
    /// displays Time, Falls, Fear Before -> After, Coins, 1-3 Stars, and Badge earned.
    /// </summary>
    public class TaskResultsPanel : MonoBehaviour
    {
        // Built in the scene by the editor tool (UI > Build Panels Into Scenes); built here only if missing.
        [SerializeField] private Canvas _canvas;
        [SerializeField] private TMP_Text _titleText;
        [SerializeField] private TMP_Text _starsText;
        [SerializeField] private TMP_Text _statsText;
        [SerializeField] private TMP_Text _badgeText;
        [SerializeField] private TMP_Text _continueBtnLabel;
        [SerializeField] private Button _replayButton;
        [SerializeField] private Button _continueButton;

        private Action _onContinue;
        private Action _onReplay;
        private bool _built;
        private float _strayTimer;

        private void Update()
        {
            if (_canvas != null && _canvas.gameObject.activeSelf)
                Level2WorldUIFactory.MaintainComfortableFacing(_canvas.transform, ref _strayTimer, 1.95f, 0.02f);
        }

        public static TaskResultsPanel EnsureInScene()
        {
            var existing = FindAnyObjectByType<TaskResultsPanel>();
            if (existing != null) return existing;
            GameObject go = new GameObject("TaskResultsPanel");
            return go.AddComponent<TaskResultsPanel>();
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
            if (_replayButton != null) _replayButton.onClick.AddListener(OnReplayClicked);
            if (_continueButton != null) _continueButton.onClick.AddListener(OnContinueClicked);
        }

#if UNITY_EDITOR
        /// <summary>Editor only: (re)creates the panel as real objects under this GameObject, hidden.</summary>
        public void EditorBake()
        {
            if (_canvas != null) DestroyImmediate(_canvas.gameObject);
            _canvas = null;
            BuildVisuals();
            _canvas.gameObject.SetActive(false);
        }
#endif

        private void BuildVisuals()
        {
            _canvas = Level2WorldUIFactory.CreateWorldCanvas("Results_Canvas", transform, new Vector2(1140, 760), true);

            _titleText = Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "Title", "Task complete",
                new Vector2(0, 290), new Vector2(1020, 85), VRTheme.Size(TextRole.Title), TextAlignmentOptions.Center, VRTheme.TextHigh, FontStyles.Bold);

            _starsText = Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "Stars", "3 of 3 stars",
                new Vector2(0, 210), new Vector2(800, 64), VRTheme.Size(TextRole.Heading), TextAlignmentOptions.Center, VRTheme.Accent, FontStyles.Bold);

            _statsText = Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "Stats", "Time 1:24   ·   Easy\nFalls 0   ·   Coins 12\nFear 6 → 3 out of 10",
                new Vector2(0, 40), new Vector2(960, 220), VRTheme.Size(TextRole.Body), TextAlignmentOptions.Center, VRTheme.TextMid);

            _badgeText = Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "Badge", "Badge unlocked: Steady Feet",
                new Vector2(0, -125), new Vector2(960, 64), VRTheme.Size(TextRole.Label), TextAlignmentOptions.Center, VRTheme.Success);

            Button replayBtn = Level2WorldUIFactory.CreateButton(
                _canvas.transform, "ReplayBtn", "Replay task",
                new Vector2(-215, -255), new Vector2(380, 120), VRTheme.Surface, 40f);
            _replayButton = replayBtn;

            Button contBtn = Level2WorldUIFactory.CreateButton(
                _canvas.transform, "ContinueBtn", "Continue",
                new Vector2(215, -255), new Vector2(380, 120), VRTheme.Accent, 40f);
            _continueBtnLabel = contBtn.GetComponentInChildren<TMP_Text>();
            _continueButton = contBtn;
        }

        public void Show(
            TaskSessionRecord record,
            string continueLabel,
            Action onContinue,
            Action onReplay)
        {
            EnsureBuilt();
            _onContinue = onContinue;
            _onReplay = onReplay;

            if (_titleText != null) _titleText.text = $"{record.task} complete";

            if (_starsText != null)
            {
                string stars = record.stars switch
                {
                    3 => "3 of 3 stars",
                    2 => "2 of 3 stars",
                    _ => "1 of 3 stars"
                };
                _starsText.text = stars;
            }

            if (_statsText != null)
            {
                int fearDelta = record.fearBefore - record.fearAfter;
                string deltaStr = fearDelta > 0 ? $"down {fearDelta}" : (fearDelta < 0 ? $"up {Mathf.Abs(fearDelta)}" : "no change");
                _statsText.text =
                    $"Time {FormatTime(record.time)}   ·   {record.difficulty}\n" +
                    $"Falls {record.falls}   ·   Coins {record.coins}\n" +
                    $"Fear {record.fearBefore} → {record.fearAfter} out of 10 ({deltaStr})";
            }

            if (_badgeText != null)
            {
                _badgeText.text = string.IsNullOrEmpty(record.badge)
                    ? "Replay to earn more stars and badges."
                    : $"Badge unlocked: {record.badge}";
            }

            if (_continueBtnLabel != null)
                _continueBtnLabel.text = string.IsNullOrEmpty(continueLabel) ? "Continue" : continueLabel;

            Level2WorldUIFactory.PlaceInFrontOfPlayer(_canvas.transform, 1.95f, 0.02f);
            _canvas.gameObject.SetActive(true);
        }

        public void Hide()
        {
            if (_canvas != null) _canvas.gameObject.SetActive(false);
        }

        private void OnContinueClicked()
        {
            TherapyAudioController.Instance?.PlayUiClick();
            Hide();
            _onContinue?.Invoke();
        }

        private void OnReplayClicked()
        {
            TherapyAudioController.Instance?.PlayUiClick();
            Hide();
            _onReplay?.Invoke();
        }

        private static string FormatTime(float seconds)
        {
            int mins = Mathf.FloorToInt(seconds / 60f);
            float rem = seconds - mins * 60f;
            return $"{mins:00}:{rem:00.0}";
        }
    }
}

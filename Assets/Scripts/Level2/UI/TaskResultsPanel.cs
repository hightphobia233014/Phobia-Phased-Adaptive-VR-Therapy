using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FearExposure.Level2
{
    /// <summary>
    /// World-space Results board shown after each exposure task:
    /// displays Time, Falls, Fear Before -> After, Coins, 1-3 Stars, and Badge earned.
    /// </summary>
    public class TaskResultsPanel : MonoBehaviour
    {
        private Canvas _canvas;
        private TMP_Text _titleText;
        private TMP_Text _starsText;
        private TMP_Text _statsText;
        private TMP_Text _badgeText;
        private TMP_Text _continueBtnLabel;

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

            _canvas = Level2WorldUIFactory.CreateWorldCanvas("Results_Canvas", transform, new Vector2(1140, 760), true);

            _titleText = Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "Title", "Task Complete!",
                new Vector2(0, 290), new Vector2(1020, 85), 50f, TextAlignmentOptions.Center, Level2WorldUIFactory.AccentCyan, FontStyles.Bold);

            _starsText = Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "Stars", "* * *",
                new Vector2(0, 200), new Vector2(800, 80), 54f, TextAlignmentOptions.Center, Level2WorldUIFactory.AccentAmber, FontStyles.Bold);

            _statsText = Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "Stats", "",
                new Vector2(0, 25), new Vector2(960, 240), 38f, TextAlignmentOptions.Center, Color.white);

            _badgeText = Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "Badge", "",
                new Vector2(0, -135), new Vector2(960, 75), 38f, TextAlignmentOptions.Center, Level2WorldUIFactory.AccentEmerald, FontStyles.Bold);

            Button replayBtn = Level2WorldUIFactory.CreateButton(
                _canvas.transform, "ReplayBtn", "Replay Task",
                new Vector2(-220, -255), new Vector2(350, 115), Level2WorldUIFactory.ButtonSlate, 36f);
            replayBtn.onClick.AddListener(OnReplayClicked);

            Button contBtn = Level2WorldUIFactory.CreateButton(
                _canvas.transform, "ContinueBtn", "Continue",
                new Vector2(220, -255), new Vector2(360, 115), Level2WorldUIFactory.AccentEmerald, 38f);
            _continueBtnLabel = contBtn.GetComponentInChildren<TMP_Text>();
            contBtn.onClick.AddListener(OnContinueClicked);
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

            if (_titleText != null) _titleText.text = $"{record.task} — Complete!";

            if (_starsText != null)
            {
                string stars = record.stars switch
                {
                    3 => "STARS: [ * ] [ * ] [ * ]  (3 / 3)",
                    2 => "STARS: [ * ] [ * ] [ - ]  (2 / 3)",
                    _ => "STARS: [ * ] [ - ] [ - ]  (1 / 3)"
                };
                _starsText.text = stars;
            }

            if (_statsText != null)
            {
                int fearDelta = record.fearBefore - record.fearAfter;
                string deltaStr = fearDelta > 0 ? $"(-{fearDelta})" : (fearDelta < 0 ? $"(+{Mathf.Abs(fearDelta)})" : "(No change)");
                _statsText.text =
                    $"Time: {FormatTime(record.time)}     |     Difficulty: {record.difficulty}\n" +
                    $"Falls: {record.falls}     |     Coins Earned: {record.coins}\n" +
                    $"Fear Rating: {record.fearBefore}/10  ->  {record.fearAfter}/10  {deltaStr}";
            }

            if (_badgeText != null)
            {
                _badgeText.text = string.IsNullOrEmpty(record.badge)
                    ? "Keep pushing forward — unlock all 3 stars & badges!"
                    : $"Badge Unlocked: \"{record.badge}\"";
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

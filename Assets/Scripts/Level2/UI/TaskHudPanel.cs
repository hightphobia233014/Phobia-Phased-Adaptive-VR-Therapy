using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FearExposure.Level1;

namespace FearExposure.Level2
{
    /// <summary>
    /// Sleek, lazy-follow World-Space HUD card positioned comfortably above eye-left
    /// so it never blocks downward view onto planks, bridge slats, or the street below.
    /// Includes stage header accent bar and smooth progress fill.
    /// </summary>
    public class TaskHudPanel : MonoBehaviour
    {
        private Canvas _canvas;
        private Image _accentBar;
        private Image _progressFill;
        private RectTransform _progressFillRt;
        private GameObject _progressTrack;
        private TMP_Text _taskLabel;
        private TMP_Text _instructionLabel;
        private TMP_Text _statsLabel;

        [SerializeField] private float distance = 2.15f;
        [SerializeField] private Vector2 angularOffset = new Vector2(-0.32f, 0.42f);
        [SerializeField] private float followSpeed = 4.5f;

        private bool _visible;

        public static TaskHudPanel EnsureInScene()
        {
            var existing = FindAnyObjectByType<TaskHudPanel>();
            if (existing != null) return existing;
            GameObject go = new GameObject("TaskHudPanel");
            return go.AddComponent<TaskHudPanel>();
        }

        private void Awake()
        {
            BuildUI();
            SetVisible(false);
        }

        private void BuildUI()
        {
            if (_canvas != null) return;
            _canvas = Level2WorldUIFactory.CreateWorldCanvas("TaskHUD_Canvas", transform, new Vector2(840, 236), false);
            Image bg = _canvas.GetComponent<Image>();
            if (bg != null) bg.color = new Color(0.045f, 0.075f, 0.135f, 0.78f);

            Transform trim = _canvas.transform.Find("TopAccentBar");
            if (trim != null) _accentBar = trim.GetComponent<Image>();

            _taskLabel = Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "TaskTitle", "Skyline Mission",
                new Vector2(0, 74), new Vector2(780, 48), 32f, TextAlignmentOptions.Left, Level2WorldUIFactory.AccentCyan, FontStyles.Bold);

            _instructionLabel = Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "Instruction", "",
                new Vector2(0, 12), new Vector2(780, 76), 27f, TextAlignmentOptions.Left, Color.white);

            // Clean progress bar track
            _progressTrack = new GameObject("ProgressTrack");
            _progressTrack.transform.SetParent(_canvas.transform, false);
            Image trackImg = _progressTrack.AddComponent<Image>();
            trackImg.color = new Color(1f, 1f, 1f, 0.12f);
            trackImg.raycastTarget = false;
            RectTransform tRt = _progressTrack.GetComponent<RectTransform>();
            tRt.anchoredPosition = new Vector2(0, -40);
            tRt.sizeDelta = new Vector2(780, 10);

            GameObject fillGo = new GameObject("ProgressFill");
            fillGo.transform.SetParent(_progressTrack.transform, false);
            _progressFill = fillGo.AddComponent<Image>();
            _progressFill.color = Level2WorldUIFactory.AccentCyan;
            _progressFill.raycastTarget = false;
            _progressFillRt = fillGo.GetComponent<RectTransform>();
            _progressFillRt.anchorMin = new Vector2(0f, 0f);
            _progressFillRt.anchorMax = new Vector2(0f, 1f);
            _progressFillRt.pivot = new Vector2(0f, 0.5f);
            _progressFillRt.offsetMin = Vector2.zero;
            _progressFillRt.offsetMax = Vector2.zero;
            _progressTrack.SetActive(false);

            _statsLabel = Level2WorldUIFactory.CreateLabel(
                _canvas.transform, "Stats", "Safe Room: Press B / Y / Menu (F9)",
                new Vector2(0, -78), new Vector2(780, 44), 23f, TextAlignmentOptions.Left, Level2WorldUIFactory.AccentAmber);
        }

        public void SetText(string taskTitle, string instruction, string statusFooter = null, float progress01 = -1f, Color? accentColor = null)
        {
            if (_canvas == null) BuildUI();
            Color accent = accentColor ?? Level2WorldUIFactory.AccentCyan;
            if (_accentBar != null) _accentBar.color = accent;
            if (_taskLabel != null)
            {
                _taskLabel.text = taskTitle;
                _taskLabel.color = accent;
            }
            if (_instructionLabel != null) _instructionLabel.text = instruction;
            if (_statsLabel != null && statusFooter != null) _statsLabel.text = statusFooter;

            if (_progressTrack != null && _progressFillRt != null)
            {
                bool showBar = progress01 >= 0f;
                _progressTrack.SetActive(showBar);
                if (showBar)
                {
                    _progressFillRt.anchorMax = new Vector2(Mathf.Clamp01(progress01), 1f);
                    if (_progressFill != null) _progressFill.color = accent;
                }
            }

            SetVisible(true);
        }

        public void SetVisible(bool show)
        {
            _visible = show;
            if (_canvas != null) _canvas.gameObject.SetActive(show);
        }

        private void LateUpdate()
        {
            if (!_visible || _canvas == null) return;
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null) return;

            Vector3 fwd = rig.Head.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            Vector3 targetPos = rig.Head.position
                + fwd * distance
                + right * angularOffset.x
                + Vector3.up * angularOffset.y;

            _canvas.transform.position = Vector3.Lerp(_canvas.transform.position, targetPos, Time.deltaTime * followSpeed);
            Vector3 lookDir = _canvas.transform.position - rig.Head.position;
            if (lookDir.sqrMagnitude > 0.01f)
                _canvas.transform.rotation = Quaternion.Slerp(_canvas.transform.rotation, Quaternion.LookRotation(lookDir, Vector3.up), Time.deltaTime * followSpeed);
        }
    }
}

using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FearExposure.Level1;
using FearExposure.UI;

namespace FearExposure.Level2
{
    /// <summary>
    /// Task HUD card, floating up and to the left so it never blocks the view down onto planks or the street.
    /// Same style as Level 1's guide card: task name as a coloured label, the instruction typed out when it
    /// changes (with a small pop), a progress bar, a footer, and coin rewards as a pill ABOVE the card.
    /// Built in the scene by UI > Build Panels Into Scenes; built here only if missing.
    /// </summary>
    public class TaskHudPanel : MonoBehaviour
    {
        public static TaskHudPanel Instance { get; private set; }

        // Built in the scene by the editor tool (UI > Build Panels Into Scenes); built here only if missing.
        [SerializeField] private Canvas _canvas;
        private Image _accentBar;
        [SerializeField] private Image _progressFill;
        [SerializeField] private RectTransform _progressFillRt;
        [SerializeField] private GameObject _progressTrack;
        [SerializeField] private TMP_Text _taskLabel;
        [SerializeField] private TMP_Text _instructionLabel;
        [SerializeField] private TMP_Text _statsLabel;
        [SerializeField] private RectTransform _card;
        [SerializeField] private Image _accentStripe;
        [SerializeField] private RectTransform _toastRect;
        [SerializeField] private CanvasGroup _toastGroup;
        [SerializeField] private TMP_Text _toastText;

        [SerializeField] private float distance = 2.15f;
        [SerializeField] private Vector2 angularOffset = new Vector2(-0.32f, 0.42f);
        [SerializeField] private float followSpeed = 4.5f;
        [Tooltip("Characters per second for the type-on effect when the instruction changes.")]
        [SerializeField] private float typeSpeed = 70f;
        [SerializeField] private float toastSeconds = 1.8f;

        private bool _visible;
        private float _popAt = -10f, _typeStart = -10f, _toastAt = -10f;
        private Vector2 _toastBase;

        public static TaskHudPanel EnsureInScene()
        {
            var existing = FindAnyObjectByType<TaskHudPanel>();
            if (existing != null) return existing;
            GameObject go = new GameObject("TaskHudPanel");
            return go.AddComponent<TaskHudPanel>();
        }

        private void Awake()
        {
            Instance = this;
            BuildUI();
            if (_toastRect != null) _toastBase = _toastRect.anchoredPosition;
            if (_toastGroup != null) _toastGroup.alpha = 0f;
            SetVisible(false);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

#if UNITY_EDITOR
        /// <summary>Editor only: (re)creates the HUD as real objects under this GameObject, hidden.</summary>
        public void EditorBake()
        {
            if (_canvas != null) DestroyImmediate(_canvas.gameObject);
            _canvas = null;
            BuildUI();
            _taskLabel.text = "PART 2: SKYLINE GLASS LIFT";
            _instructionLabel.text = "Step into the glowing lift ring and press Ride to roof (400 m).";
            _statsLabel.text = "Need a break? Press B or Y (top button on either controller).";
            _progressTrack.SetActive(true);
            _progressFillRt.anchorMax = new Vector2(0.35f, 1f);
            _toastGroup.alpha = 1f; // visible in the editor; hidden at Play by Awake
            _canvas.gameObject.SetActive(false);
        }
#endif

        private void BuildUI()
        {
            if (_canvas != null) return;
            _canvas = Level2WorldUIFactory.CreateWorldCanvas("TaskHUD_Canvas", transform, new Vector2(860, 360), false);
            Image rootBg = _canvas.GetComponent<Image>();
            if (rootBg != null) rootBg.enabled = false; // the card below is the background
            RectTransform root = (RectTransform)_canvas.transform;

            // Card
            _card = Rect("Card", root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(860f, 262f), new Vector2(0.5f, 0f));
            Image bg = _card.gameObject.AddComponent<Image>();
            VRTheme.Fill(bg, VRTheme.Backdrop, VRTheme.RadiusPanel);
            bg.raycastTarget = false;

            RectTransform stripe = Rect("AccentStripe", _card, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(22f, 0f), new Vector2(8f, -64f), new Vector2(0f, 0.5f));
            _accentStripe = stripe.gameObject.AddComponent<Image>();
            VRTheme.Fill(_accentStripe, VRTheme.Accent, 4f);
            _accentStripe.raycastTarget = false;

            _taskLabel = Label("TaskTitle", _card, "SKYLINE MISSION", 22f, VRTheme.Accent, true, TextAlignmentOptions.TopLeft);
            Stretch(_taskLabel.rectTransform, new Vector2(56f, -62f), new Vector2(-40f, -26f), top: true);
            _taskLabel.characterSpacing = 6f;
            _taskLabel.textWrappingMode = TextWrappingModes.NoWrap;
            _taskLabel.overflowMode = TextOverflowModes.Ellipsis;

            _instructionLabel = Label("Instruction", _card, "", 34f, VRTheme.TextHigh, false, TextAlignmentOptions.TopLeft);
            Stretch(_instructionLabel.rectTransform, new Vector2(56f, 92f), new Vector2(-44f, -70f), top: false);
            _instructionLabel.enableAutoSizing = true;
            _instructionLabel.fontSizeMin = VRTheme.MinReadableSize;
            _instructionLabel.fontSizeMax = 34f;
            _instructionLabel.overflowMode = TextOverflowModes.Ellipsis;
            _instructionLabel.lineSpacing = 4f;

            // Progress
            RectTransform track = Rect("ProgressTrack", _card, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(56f, 72f), new Vector2(-100f, 8f), new Vector2(0f, 0f));
            _progressTrack = track.gameObject;
            Image trackImg = track.gameObject.AddComponent<Image>();
            VRTheme.Fill(trackImg, VRTheme.Surface, 4f);
            trackImg.raycastTarget = false;
            _progressFillRt = Rect("ProgressFill", track, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, new Vector2(0f, 0.5f));
            _progressFillRt.offsetMin = Vector2.zero; _progressFillRt.offsetMax = Vector2.zero;
            _progressFill = _progressFillRt.gameObject.AddComponent<Image>();
            VRTheme.Fill(_progressFill, VRTheme.Accent, 4f);
            _progressFill.raycastTarget = false;
            _progressTrack.SetActive(false);

            _statsLabel = Label("Stats", _card, "Need a break? Press B or Y (top button on either controller).", 26f, VRTheme.TextLow, false, TextAlignmentOptions.BottomLeft);
            Stretch(_statsLabel.rectTransform, new Vector2(56f, 20f), new Vector2(-44f, 58f), bottom: true);
            _statsLabel.textWrappingMode = TextWrappingModes.NoWrap;
            _statsLabel.overflowMode = TextOverflowModes.Ellipsis;

            // Reward pill above the card
            _toastRect = Rect("RewardToast", root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 284f), new Vector2(440f, 72f), new Vector2(0.5f, 0f));
            Image tbg = _toastRect.gameObject.AddComponent<Image>();
            VRTheme.Fill(tbg, VRTheme.Warning, 36f);
            tbg.raycastTarget = false;
            _toastGroup = _toastRect.gameObject.AddComponent<CanvasGroup>();
            _toastGroup.interactable = false; _toastGroup.blocksRaycasts = false;
            _toastText = Label("RewardText", _toastRect, "<size=125%><b>+1 coin</b></size><color=#0B1E1C99>  ·  3 of 9</color>", 28f, VRTheme.OnAccent, true, TextAlignmentOptions.Center);
            RectTransform trt = _toastText.rectTransform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = new Vector2(20f, 2f); trt.offsetMax = new Vector2(-20f, -2f);
            _toastBase = _toastRect.anchoredPosition;
        }

        /// <summary>Amber pill above the card, e.g. ShowReward("+1 coin", "3 of 9").</summary>
        public void ShowReward(string headline, string detail = null)
        {
            if (_toastText == null) return;
            _toastText.text = "<size=125%><b>" + headline + "</b></size>" +
                              (string.IsNullOrEmpty(detail) ? "" : "<color=#0B1E1C99>  ·  " + detail + "</color>");
            _toastAt = Time.time;
        }

        public void SetText(string taskTitle, string instruction, string statusFooter = null, float progress01 = -1f, Color? accentColor = null)
        {
            if (_canvas == null) BuildUI();
            Color accent = VRTheme.MapTextColor(accentColor ?? Level2WorldUIFactory.AccentCyan);
            if (_accentBar != null) _accentBar.color = accent;
            if (_accentStripe != null) _accentStripe.color = accent;
            string title = string.IsNullOrEmpty(taskTitle) ? "" : taskTitle.ToUpperInvariant();
            if (_taskLabel != null)
            {
                if (_taskLabel.text != title) _popAt = Time.time;
                _taskLabel.text = title;
                _taskLabel.color = accent;
            }
            if (_instructionLabel != null && _instructionLabel.text != instruction)
            {
                _instructionLabel.text = instruction;
                _typeStart = Time.time;
                _popAt = Time.time;
            }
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

            if (!_visible) _popAt = Time.time;
            SetVisible(true);
        }

        private void Update()
        {
            if (!_visible) return;
            float now = Time.time;
            if (_card != null)
                _card.localScale = Vector3.one * Mathf.LerpUnclamped(0.94f, 1f, EaseOutBack(Mathf.Clamp01((now - _popAt) / 0.32f)));
            if (_instructionLabel != null)
            {
                float typed = typeSpeed > 0f ? (now - _typeStart) * typeSpeed : 99999f;
                _instructionLabel.maxVisibleCharacters = (int)Mathf.Min(99999f, Mathf.Max(0f, typed));
            }
            if (_toastRect != null && _toastGroup != null)
            {
                float t = now - _toastAt;
                bool on = t < toastSeconds;
                _toastGroup.alpha = Mathf.MoveTowards(_toastGroup.alpha, on ? 1f : 0f, Time.deltaTime / 0.18f);
                _toastRect.localScale = Vector3.one * Mathf.LerpUnclamped(0.7f, 1f, EaseOutBack(Mathf.Clamp01(t / 0.36f)));
                _toastRect.anchoredPosition = _toastBase + new Vector2(0f, Mathf.Lerp(-12f, 20f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / toastSeconds))));
            }
        }

        private static float EaseOutBack(float x)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            float t = x - 1f;
            return 1f + c3 * t * t * t + c1 * t * t;
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size, Vector2 pivot)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            RectTransform rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.pivot = pivot;
            rt.sizeDelta = size; rt.anchoredPosition = pos; rt.localScale = Vector3.one;
            return rt;
        }

        private static TMP_Text Label(string name, Transform parent, string text, float size, Color color, bool strong, TextAlignmentOptions align)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
            VRTheme.SetFont(t, strong);
            t.text = text; t.fontSize = size; t.color = color; t.alignment = align;
            t.raycastTarget = false; t.richText = true;
            t.textWrappingMode = TextWrappingModes.Normal;
            return t;
        }

        /// <summary>Stretch inside the card. offsetMin/offsetMax as Unity's; top/bottom pin the rect to that edge.</summary>
        private static void Stretch(RectTransform rt, Vector2 min, Vector2 max, bool top = false, bool bottom = false)
        {
            rt.anchorMin = new Vector2(0f, top ? 1f : 0f);
            rt.anchorMax = new Vector2(1f, bottom ? 0f : 1f);
            rt.offsetMin = min; rt.offsetMax = max;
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

using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FearExposure.UI;

namespace FearExposure.Level1
{
    /// <summary>
    /// The guide card that floats a little below your eye line: one short instruction at a time.
    ///  - The card pops in, and the text types itself out quickly, so a new instruction is noticed without shouting.
    ///  - A thin bar along the bottom runs down while a timed message is up.
    ///  - "+10 courage" rewards appear as a separate amber pill ABOVE the card (they never cover the instruction),
    ///    pop, float up and fade.
    /// The layout is real scene objects, built in edit mode by UI > Build Panels Into Scenes (EditorBake).
    /// Put on a World Space Canvas root (next to FollowPanel). A Canvas Group is added automatically.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class InstructionPanel : MonoBehaviour
    {
        [SerializeField] private TMP_Text bodyText;
        [Tooltip("Optional small line for '+10 Courage' messages.")]
        [SerializeField] private TMP_Text toastText;
        [Tooltip("Canvas Group on the toast object (needed if Toast Text is used).")]
        [SerializeField] private CanvasGroup toastGroup;
        [Tooltip("Optional 2D AudioSource for voice-over clips.")]
        [SerializeField] private AudioSource voiceSource;
        [SerializeField] private float fadeSeconds = 0.35f;
        [SerializeField] private float toastSeconds = 2.5f;

        [Header("Card (built by UI > Build Panels Into Scenes)")]
        [SerializeField] private RectTransform card;
        [SerializeField] private Image timerBar;
        [SerializeField] private RectTransform toastRect;
        [Tooltip("Characters per second for the type-on effect. 0 = show the whole text at once.")]
        [SerializeField] private float typeSpeed = 70f;

        private CanvasGroup _bodyGroup;
        private float _bodyTarget;
        private float _hideAt = -1f;
        private float _shownAt;
        private float _duration;
        private float _toastTarget;
        private float _toastHideAt = -1f;
        private float _toastShownAt = -10f;
        private float _popAt = -10f;
        private float _typeStart;
        private Vector2 _toastBasePos;

        private void Awake()
        {
            _bodyGroup = GetComponent<CanvasGroup>();
            _bodyGroup.alpha = 0f;
            _bodyGroup.interactable = false;
            _bodyGroup.blocksRaycasts = false;
            if (toastGroup != null)
            {
                toastGroup.alpha = 0f;
                toastGroup.interactable = false;
                toastGroup.blocksRaycasts = false;
            }
            if (toastRect != null) _toastBasePos = toastRect.anchoredPosition;
            if (timerBar != null) timerBar.enabled = false;
        }

        /// <summary>Show a message. seconds = 0 keeps it up until the next message or Hide().</summary>
        public void Show(string message, float seconds = 0f, AudioClip voice = null)
        {
            bool changed = bodyText != null && bodyText.text != message;
            if (bodyText != null)
            {
                bodyText.text = message;
                if (changed && typeSpeed > 0f) bodyText.maxVisibleCharacters = 0;
            }
            if (changed || _bodyTarget < 1f) _popAt = Time.time;
            _typeStart = Time.time;
            _bodyTarget = 1f;
            _shownAt = Time.time;
            _duration = seconds;
            _hideAt = seconds > 0f ? Time.time + seconds : -1f;
            if (voice != null && voiceSource != null)
            {
                voiceSource.Stop();
                voiceSource.clip = voice;
                voiceSource.Play();
            }
        }

        public void Hide()
        {
            _bodyTarget = 0f;
            _hideAt = -1f;
        }

        /// <summary>Hooked to CourageScore.PointsAwarded by Level1Director.</summary>
        public void ShowCourageToast(int points, string reason, int total)
        {
            if (toastText == null) return;
            toastText.text = "<size=125%><b>+" + points + "</b></size>  courage" +
                             (string.IsNullOrEmpty(reason) ? "" : "<color=#0B1E1C99>  ·  " + reason + "</color>");
            _toastTarget = 1f;
            _toastShownAt = Time.time;
            _toastHideAt = Time.time + toastSeconds;
        }

        private void Update()
        {
            float now = Time.time;
            float step = Time.deltaTime / Mathf.Max(0.01f, fadeSeconds);
            if (_hideAt > 0f && now >= _hideAt)
            {
                _hideAt = -1f;
                _bodyTarget = 0f;
            }
            if (_toastHideAt > 0f && now >= _toastHideAt)
            {
                _toastHideAt = -1f;
                _toastTarget = 0f;
            }
            if (_bodyGroup != null) _bodyGroup.alpha = Mathf.MoveTowards(_bodyGroup.alpha, _bodyTarget, step);

            // Pop-in: a small overshoot reads as "something new" without being loud.
            if (card != null)
            {
                float p = Mathf.Clamp01((now - _popAt) / 0.32f);
                card.localScale = Vector3.one * Mathf.LerpUnclamped(0.94f, 1f, EaseOutBack(p));
            }

            // Type-on.
            if (bodyText != null && typeSpeed > 0f)
            {
                int target = Mathf.FloorToInt((now - _typeStart) * typeSpeed);
                bodyText.maxVisibleCharacters = target >= 99999 ? 99999 : Mathf.Max(0, target);
            }

            // Timer bar for timed messages.
            if (timerBar != null)
            {
                float fill = _duration > 0f && _hideAt > 0f ? 1f - Mathf.Clamp01((now - _shownAt) / _duration) : 0f;
                timerBar.rectTransform.localScale = new Vector3(fill, 1f, 1f); // pivot is on the left, so it shrinks to the left
                timerBar.enabled = fill > 0.001f;
            }

            // Toast: pop, float up a little, fade.
            if (toastGroup != null) toastGroup.alpha = Mathf.MoveTowards(toastGroup.alpha, _toastTarget, Time.deltaTime / 0.2f);
            if (toastRect != null)
            {
                float tp = Mathf.Clamp01((now - _toastShownAt) / 0.38f);
                toastRect.localScale = Vector3.one * Mathf.LerpUnclamped(0.7f, 1f, EaseOutBack(tp));
                float rise = Mathf.Clamp01((now - _toastShownAt) / toastSeconds);
                toastRect.anchoredPosition = _toastBasePos + new Vector2(0f, Mathf.Lerp(-14f, 22f, Mathf.SmoothStep(0f, 1f, rise)));
            }
        }

        private static float EaseOutBack(float x)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            float t = x - 1f;
            return 1f + c3 * t * t * t + c1 * t * t;
        }

        public void Validate(ValidationReport report)
        {
            report.Require(bodyText, "Body Text", this);
            if (toastText != null && toastGroup == null)
                report.Warn("Toast Text is set but Toast Group is empty - toasts will not fade.", this);
        }

#if UNITY_EDITOR
        /// <summary>
        /// Editor only: rebuilds the card as real objects under this canvas (0.86 m x 0.2 m card, 1 mm per unit,
        /// toast pill above it) and sets the follow distance so it sits below the eye line.
        /// </summary>
        public void EditorBake()
        {
            RectTransform root = (RectTransform)transform;
            Canvas canvas = GetComponent<Canvas>();
            if (canvas != null) canvas.renderMode = RenderMode.WorldSpace;
            CanvasScaler scaler = GetComponent<CanvasScaler>();
            if (scaler != null) scaler.enabled = false;

            // 1 canvas unit = 1 mm in the world, whatever the parent's scale.
            float parentScale = transform.parent != null ? transform.parent.lossyScale.x : 1f;
            root.localScale = Vector3.one * (0.001f / Mathf.Max(0.0001f, parentScale));
            root.sizeDelta = new Vector2(900f, 330f);

            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform c = transform.GetChild(i);
                if (c.GetComponent<RectTransform>() != null) DestroyImmediate(c.gameObject);
            }

            // Card, anchored to the bottom of the canvas.
            card = NewRect("Card", root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 0f), new Vector2(860f, 206f), new Vector2(0.5f, 0f));
            Image bg = card.gameObject.AddComponent<Image>();
            VRTheme.Fill(bg, VRTheme.Backdrop, VRTheme.RadiusPanel);
            bg.raycastTarget = false;

            // Accent stripe down the left edge: the card's one splash of colour.
            RectTransform stripe = NewRect("AccentStripe", card, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(22f, 0f), new Vector2(8f, -64f), new Vector2(0f, 0.5f));
            Image stripeImg = stripe.gameObject.AddComponent<Image>();
            VRTheme.Fill(stripeImg, VRTheme.Accent, 4f);
            stripeImg.raycastTarget = false;

            // Eyebrow: who is talking.
            TMP_Text eyebrow = NewText("Eyebrow", card, "YOUR GUIDE", 22f, VRTheme.Accent, true, TextAlignmentOptions.TopLeft);
            RectTransform ert = eyebrow.rectTransform;
            ert.anchorMin = new Vector2(0f, 1f); ert.anchorMax = new Vector2(1f, 1f); ert.pivot = new Vector2(0f, 1f);
            ert.offsetMin = new Vector2(56f, -60f); ert.offsetMax = new Vector2(-40f, -26f);
            eyebrow.characterSpacing = 8f;

            // Body: the instruction itself. Left-aligned reads faster than centred for 2-3 lines.
            bodyText = NewText("Body", card, "Walk to the window and look outside.", 36f, VRTheme.TextHigh, false, TextAlignmentOptions.TopLeft);
            RectTransform brt = bodyText.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = new Vector2(56f, 30f); brt.offsetMax = new Vector2(-44f, -66f);
            bodyText.textWrappingMode = TextWrappingModes.Normal;
            bodyText.overflowMode = TextOverflowModes.Ellipsis;
            bodyText.enableAutoSizing = true;
            bodyText.fontSizeMin = VRTheme.MinReadableSize;
            bodyText.fontSizeMax = 36f;
            bodyText.lineSpacing = 4f;

            // Timer bar along the bottom inside the card.
            RectTransform bar = NewRect("TimerBar", card, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(56f, 14f), new Vector2(-112f, 5f), new Vector2(0f, 0f));
            timerBar = bar.gameObject.AddComponent<Image>();
            timerBar.sprite = null; // plain bar: a filled rounded sprite would stretch its corners
            bar.localScale = new Vector3(0.6f, 1f, 1f); // preview of a message 40% through its time
            timerBar.color = new Color(VRTheme.Accent.r, VRTheme.Accent.g, VRTheme.Accent.b, 0.55f);
            timerBar.raycastTarget = false;

            // Toast pill, above the card with a clear gap, so it can never cover the instruction.
            toastRect = NewRect("CourageToast", root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 234f), new Vector2(560f, 78f), new Vector2(0.5f, 0f));
            Image tbg = toastRect.gameObject.AddComponent<Image>();
            VRTheme.Fill(tbg, VRTheme.Warning, 39f); // half the height = a true pill
            tbg.raycastTarget = false;
            toastGroup = toastRect.gameObject.AddComponent<CanvasGroup>();
            toastGroup.alpha = 1f; // visible in the editor; hidden at Play by Awake
            toastGroup.interactable = false;
            toastGroup.blocksRaycasts = false;
            toastText = NewText("ToastText", toastRect, "<size=125%><b>+10</b></size>  courage<color=#0B1E1C99>  ·  Looked down</color>", 28f, VRTheme.OnAccent, true, TextAlignmentOptions.Center);
            RectTransform trt = toastText.rectTransform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(24f, 4f); trt.offsetMax = new Vector2(-24f, -4f);
            toastText.enableAutoSizing = true;
            toastText.fontSizeMin = 22f;
            toastText.fontSizeMax = 28f;
            toastText.richText = true;

            // Sit a little further away and lower, out of the face.
            FollowPanel follow = GetComponent<FollowPanel>();
            if (follow != null)
            {
                UnityEditor.SerializedObject so = new UnityEditor.SerializedObject(follow);
                so.FindProperty("distance").floatValue = 2.0f;
                so.FindProperty("heightOffset").floatValue = -0.38f;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            UnityEditor.EditorUtility.SetDirty(this);
        }

        private static RectTransform NewRect(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size, Vector2 pivot)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            RectTransform rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.pivot = pivot;
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            rt.localScale = Vector3.one;
            return rt;
        }

        private static TMP_Text NewText(string name, Transform parent, string text, float size, Color color, bool strong, TextAlignmentOptions align)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
            VRTheme.SetFont(t, strong);
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            t.richText = true;
            return t;
        }
#endif
    }
}

using System.Collections;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace FearExposure.Level1
{
    /// <summary>
    /// End-of-Level-1 results board: Courage Points summary, Level 2 unlock celebration,
    /// automatic VR-comfortable transition into Skyline Mission Part 2 (scene Level-01-pt2, with Pause/Replay options),
    /// and runtime World-Space layout repair so the canvas renders sharply at human scale.
    /// </summary>
    public class CompletionScreen : MonoBehaviour
    {
        [SerializeField] private GameObject root;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text pointsText;
        [SerializeField] private TMP_Text breakdownText;
        [SerializeField] private TMP_Text unlockText;
        [SerializeField] private Button replayButton;
        [SerializeField] private Button continueButton;
        [Tooltip("Scene to load when Continue is pressed (it must be in the Build Profiles Scene List).")]
        [SerializeField] private string nextSceneName = PartTwoScene;
        [SerializeField] private float distance = 2.0f;
        [SerializeField] private float fadeDuration = 0.7f;

        [Header("Auto Transition & VR Scale")]
        [SerializeField] private bool autoContinueOnComplete = true;
        [SerializeField] private float autoContinueSeconds = 6f;
        [SerializeField] private float panelScale = 0.0014f;

        public UnityEvent onContinue;

        private readonly StringBuilder _text = new StringBuilder(512);
        private bool _wired;
        private bool _layoutFixed;
        private bool _loading;
        private bool _autoActive;
        private float _countdown;
        private int _lastShownSecond = -1;
        private float _strayTimer;
        private string _unlockPrefix = "Part 2 Unlocked!";

        /// <summary>Skyline Mission Part 2. "Level-02" was its old name; that name is mapped here.</summary>
        public const string PartTwoScene = "Level-01-pt2";

        private AudioSource _sfxSource;
        private Button _pauseButton;
        private TMP_Text _pauseButtonLabel;

        private static readonly Color PanelBgColor = new Color(0.055f, 0.085f, 0.145f, 0.94f);
        private static readonly Color AccentCyan = new Color(0.18f, 0.78f, 0.96f, 1f);
        private static readonly Color AccentEmerald = new Color(0.14f, 0.80f, 0.45f, 1f);
        private static readonly Color AccentAmber = new Color(0.95f, 0.68f, 0.16f, 1f);
        private static readonly Color ButtonSlate = new Color(0.15f, 0.21f, 0.31f, 1f);

        private void Awake()
        {
            WireButtons();
            EnsureAudioSource();
            if (root != null) root.SetActive(false);
        }

        private void WireButtons()
        {
            if (_wired) return;
            _wired = true;
            if (replayButton != null) replayButton.onClick.AddListener(Replay);
            if (continueButton != null) continueButton.onClick.AddListener(Continue);
        }

        private void EnsureAudioSource()
        {
            if (_sfxSource != null) return;
            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.spatialBlend = 0f;
            _sfxSource.dopplerLevel = 0f;
        }

        public void Show(CourageScore score)
        {
            WireButtons();
            EnsureAudioSource();
            if (root == null) return;

            EnsureReadableWorldCanvas();
            PlaceInFrontOfPlayer();
            root.SetActive(true);

            int total = score != null ? score.Total : 0;
            int required = score != null ? score.Required : 0;
            bool met = score == null || score.ThresholdMet;

            // Ensure completing Level 1 always unlocks Level 2 and queues the Level 2 intro handoff.
            LevelProgress.RecordLevel1(total, true);
            LevelProgress.SetPendingLevel2Intro(true);

            if (titleText != null) titleText.text = "Level 1 Complete!";
            if (pointsText != null) pointsText.text = $"{total} Courage Points  (Target: {required})";

            if (breakdownText != null)
            {
                _text.Length = 0;
                if (score != null && score.Log.Count > 0)
                {
                    int shown = Mathf.Min(score.Log.Count, 10);
                    for (int i = 0; i < shown; i++)
                    {
                        CourageScore.Entry e = score.Log[i];
                        _text.Append('+').Append(e.points).Append("  ").Append(e.reason).Append('\n');
                    }
                    if (score.Log.Count > shown)
                        _text.Append("...and ").Append(score.Log.Count - shown).Append(" more milestones");
                }
                else
                {
                    _text.Append("All 7 skyline exposure steps completed.");
                }
                breakdownText.text = _text.ToString().TrimEnd();
            }

            if (LevelProgress.TherapistApproved)
                _unlockPrefix = "Part 2 Unlocked (Therapist Approval)!";
            else if (met)
                _unlockPrefix = "Part 2 Unlocked!";
            else
                _unlockPrefix = "Final Challenge Complete — Part 2 Unlocked!";

            if (continueButton != null) continueButton.interactable = true;

            _loading = false;
            _strayTimer = 0f;
            _lastShownSecond = -1;
            _autoActive = autoContinueOnComplete;
            _countdown = Mathf.Max(2f, autoContinueSeconds);
            RefreshUnlockBanner();

            if (_sfxSource != null && ProceduralAudio.LevelComplete != null)
                _sfxSource.PlayOneShot(ProceduralAudio.LevelComplete, 0.72f);
            if (PlayerRig.Instance != null)
                PlayerRig.Instance.Pulse(0.45f, 0.22f);
        }

        public void Hide()
        {
            _autoActive = false;
            if (root != null) root.SetActive(false);
        }

        private void Update()
        {
            if (root == null || !root.activeSelf || _loading) return;

            MaintainComfortableFacing();
            HandleShortcuts();

            if (_autoActive)
            {
                _countdown -= Time.unscaledDeltaTime;
                RefreshUnlockBanner();
                if (_countdown <= 0f)
                {
                    _autoActive = false;
                    Continue();
                }
            }
        }

        private void RefreshUnlockBanner()
        {
            if (unlockText == null) return;
            if (_autoActive)
            {
                int secs = Mathf.Max(0, Mathf.CeilToInt(_countdown));
                if (secs == _lastShownSecond) return;
                _lastShownSecond = secs;
                unlockText.text = $"{_unlockPrefix}\nSkyline Mission Part 2 starts in {secs}s...  (Click or press Enter to go now)";
            }
            else
            {
                if (_lastShownSecond == -99) return;
                _lastShownSecond = -99;
                unlockText.text = $"{_unlockPrefix}\nAuto-shift paused — choose Replay Level 1 or Continue to Part 2.";
            }

            if (_pauseButtonLabel != null)
                _pauseButtonLabel.text = _autoActive ? "Pause Auto-Shift [P]" : "Resume Auto-Shift [P]";
        }

        private void HandleShortcuts()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb == null) return;
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame ||
                kb.spaceKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame)
            {
                Continue();
            }
            else if (kb.rKey.wasPressedThisFrame)
            {
                Replay();
            }
            else if (kb.pKey.wasPressedThisFrame)
            {
                ToggleAutoAdvance();
            }
#endif
        }

        private void ToggleAutoAdvance()
        {
            if (_loading) return;
            _autoActive = !_autoActive;
            if (_autoActive && _countdown < 2f) _countdown = 3f;
            _lastShownSecond = -1;
            RefreshUnlockBanner();
        }

        private void PlaceInFrontOfPlayer()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null || root == null) return;

            Vector3 f = rig.Head.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 0.0001f) f = Vector3.forward;
            else f.Normalize();

            Vector3 pos = rig.Head.position + f * distance;
            pos.y = rig.Head.position.y - 0.05f;
            root.transform.position = pos;
            Vector3 look = pos - rig.Head.position;
            look.y = 0f;
            if (look.sqrMagnitude > 0.0001f)
                root.transform.rotation = Quaternion.LookRotation(look, Vector3.up);
        }

        private void MaintainComfortableFacing()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null || root == null) return;

            Vector3 toPanel = root.transform.position - rig.Head.position;
            float distSq = toPanel.sqrMagnitude;
            Vector3 headFlat = rig.Head.forward; headFlat.y = 0f;
            Vector3 panelFlat = toPanel; panelFlat.y = 0f;

            bool tooFar = distSq > 4.2f * 4.2f || distSq < 0.65f * 0.65f;
            bool lookedAway = headFlat.sqrMagnitude > 0.01f && panelFlat.sqrMagnitude > 0.01f &&
                              Vector3.Angle(headFlat, panelFlat) > 72f;

            if (tooFar || lookedAway)
            {
                _strayTimer += Time.unscaledDeltaTime;
                if (_strayTimer >= 1.5f)
                {
                    _strayTimer = 0f;
                    PlaceInFrontOfPlayer();
                }
            }
            else
            {
                _strayTimer = 0f;
            }
        }

        /// <summary>
        /// Repairs legacy unscaled (1100m x 1000m) World-Space Canvas setups in Level-01.unity
        /// and applies readable VR card styling matching Level-02's UI ergonomics.
        /// </summary>
        private void EnsureReadableWorldCanvas()
        {
            if (_layoutFixed || root == null) return;
            _layoutFixed = true;

            // Remove duplicate Canvas/Raycaster components on parent container when root is a child canvas.
            if (root != gameObject)
            {
                var parentRay = GetComponent<TrackedDeviceGraphicRaycaster>();
                if (parentRay != null) Destroy(parentRay);
                var parentCanvas = GetComponent<Canvas>();
                if (parentCanvas != null) Destroy(parentCanvas);
            }

            float scale = Mathf.Clamp(panelScale, 0.0008f, 0.003f);
            root.transform.localScale = Vector3.one * scale;

            RectTransform rootRt = root.GetComponent<RectTransform>();
            if (rootRt != null)
            {
                rootRt.anchorMin = new Vector2(0.5f, 0.5f);
                rootRt.anchorMax = new Vector2(0.5f, 0.5f);
                rootRt.pivot = new Vector2(0.5f, 0.5f);
                rootRt.anchoredPosition = Vector2.zero;
                rootRt.sizeDelta = new Vector2(1140f, 860f);
            }

            Canvas canvas = root.GetComponent<Canvas>() ?? root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 30;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1
                | AdditionalCanvasShaderChannels.Normal
                | AdditionalCanvasShaderChannels.Tangent;

            Camera headCam = PlayerRig.Instance != null && PlayerRig.Instance.Head != null
                ? PlayerRig.Instance.Head.GetComponent<Camera>()
                : Camera.main;
            if (headCam != null) canvas.worldCamera = headCam;

            if (root.GetComponent<TrackedDeviceGraphicRaycaster>() == null)
                root.AddComponent<TrackedDeviceGraphicRaycaster>();

            Transform bgT = root.transform.Find("BG");
            if (bgT != null)
            {
                Image bgImg = bgT.GetComponent<Image>();
                if (bgImg != null)
                {
                    bgImg.color = PanelBgColor;
                    bgImg.raycastTarget = false;
                }
                RectTransform bgRt = bgT.GetComponent<RectTransform>();
                if (bgRt != null)
                {
                    bgRt.anchorMin = Vector2.zero;
                    bgRt.anchorMax = Vector2.one;
                    bgRt.offsetMin = Vector2.zero;
                    bgRt.offsetMax = Vector2.zero;
                }
            }

            if (root.transform.Find("TopAccentBar") == null)
            {
                GameObject barGo = new GameObject("TopAccentBar");
                barGo.transform.SetParent(root.transform, false);
                Image barImg = barGo.AddComponent<Image>();
                barImg.color = AccentCyan;
                barImg.raycastTarget = false;
                RectTransform barRt = barGo.GetComponent<RectTransform>();
                barRt.anchorMin = new Vector2(0f, 1f);
                barRt.anchorMax = new Vector2(1f, 1f);
                barRt.pivot = new Vector2(0.5f, 1f);
                barRt.anchoredPosition = Vector2.zero;
                barRt.sizeDelta = new Vector2(0f, 12f);
            }

            ConfigureLabel(titleText, new Vector2(0f, 340f), new Vector2(1040f, 84f), 54f, AccentCyan, FontStyles.Bold);
            ConfigureLabel(pointsText, new Vector2(0f, 256f), new Vector2(1040f, 66f), 40f, AccentAmber, FontStyles.Bold);
            ConfigureLabel(breakdownText, new Vector2(0f, 52f), new Vector2(980f, 290f), 25f, new Color(0.92f, 0.95f, 0.98f, 1f), FontStyles.Normal);
            ConfigureLabel(unlockText, new Vector2(0f, -145f), new Vector2(1020f, 96f), 30f, AccentEmerald, FontStyles.Bold);

            StyleButton(replayButton, new Vector2(-235f, -278f), new Vector2(380f, 108f), ButtonSlate, "Replay Level 1", 33f);
            StyleButton(continueButton, new Vector2(235f, -278f), new Vector2(410f, 108f), AccentEmerald, "Continue to Part 2  ->", 35f);

            EnsurePauseButton();
        }

        private static void ConfigureLabel(TMP_Text label, Vector2 pos, Vector2 size, float fontSize, Color color, FontStyles style)
        {
            if (label == null) return;
            RectTransform rt = label.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            rt.localScale = Vector3.one;

            label.fontSize = fontSize;
            label.color = color;
            label.fontStyle = style;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.raycastTarget = false;
        }

        private static void StyleButton(Button btn, Vector2 pos, Vector2 size, Color bgColor, string text, float fontSize)
        {
            if (btn == null) return;
            RectTransform rt = btn.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = pos;
                rt.sizeDelta = size;
                rt.localScale = Vector3.one;
            }

            Image img = btn.GetComponent<Image>();
            if (img != null)
            {
                img.color = bgColor;
                img.raycastTarget = true;
            }

            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.16f, 1.16f, 1.16f, 1f);
            cb.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            cb.selectedColor = cb.highlightedColor;
            btn.colors = cb;

            TMP_Text lbl = btn.GetComponentInChildren<TMP_Text>(true);
            if (lbl != null)
            {
                lbl.text = text;
                lbl.fontSize = fontSize;
                lbl.fontStyle = FontStyles.Bold;
                lbl.color = Color.white;
                lbl.alignment = TextAlignmentOptions.Center;
                lbl.raycastTarget = false;
            }
        }

        private void EnsurePauseButton()
        {
            if (_pauseButton != null || root == null) return;

            GameObject go = new GameObject("PauseAutoShift");
            go.transform.SetParent(root.transform, false);
            Image img = go.AddComponent<Image>();
            img.color = new Color(0.12f, 0.16f, 0.24f, 0.95f);
            img.raycastTarget = true;

            _pauseButton = go.AddComponent<Button>();
            ColorBlock cb = _pauseButton.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
            cb.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            _pauseButton.colors = cb;
            _pauseButton.onClick.AddListener(ToggleAutoAdvance);

            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -372f);
            rt.sizeDelta = new Vector2(360f, 54f);

            GameObject lblGo = new GameObject("Label");
            lblGo.transform.SetParent(go.transform, false);
            TextMeshProUGUI tmp = lblGo.AddComponent<TextMeshProUGUI>();
            if (unlockText != null && unlockText.font != null) tmp.font = unlockText.font;
            tmp.text = "Pause Auto-Shift [P]";
            tmp.fontSize = 24f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = new Color(0.84f, 0.89f, 0.96f, 1f);
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            RectTransform lblRt = tmp.rectTransform;
            lblRt.anchorMin = Vector2.zero;
            lblRt.anchorMax = Vector2.one;
            lblRt.offsetMin = Vector2.zero;
            lblRt.offsetMax = Vector2.zero;
            _pauseButtonLabel = tmp;
        }

        private void Replay()
        {
            if (_loading) return;
            _autoActive = false;
            Scene scene = SceneManager.GetActiveScene();
            if (scene.buildIndex < 0)
            {
                Debug.LogError("[Level1] Replay needs this scene in File > Build Profiles > Scene List. Add it and try again.");
                return;
            }
            if (_sfxSource != null && ProceduralAudio.Click != null)
                _sfxSource.PlayOneShot(ProceduralAudio.Click, 0.7f);
            StartCoroutine(TransitionRoutine(scene.buildIndex, null));
        }

        private void Continue()
        {
            if (_loading) return;
            _autoActive = false;
            if (onContinue != null) onContinue.Invoke();

            string target = ResolveNextSceneName();
            if (string.IsNullOrEmpty(target))
            {
                int nextIdx = SceneManager.GetActiveScene().buildIndex + 1;
                if (nextIdx >= 0 && nextIdx < SceneManager.sceneCountInBuildSettings)
                {
                    if (_sfxSource != null && ProceduralAudio.Ding != null)
                        _sfxSource.PlayOneShot(ProceduralAudio.Ding, 0.65f);
                    StartCoroutine(TransitionRoutine(nextIdx, null));
                    return;
                }
                Debug.LogError("[Level1] Next scene '" + nextSceneName + "' is not in File > Build Profiles > Scene List.");
                return;
            }

            if (_sfxSource != null && ProceduralAudio.Ding != null)
                _sfxSource.PlayOneShot(ProceduralAudio.Ding, 0.65f);
            StartCoroutine(TransitionRoutine(-1, target));
        }

        private string ResolveNextSceneName()
        {
            // "Level-02" is the old name of Part 2; "Level02" is the confined-spaces level, which comes after Part 2.
            string configured = string.IsNullOrEmpty(nextSceneName) ? "" : nextSceneName.Trim();
            if (configured == "Level-02") configured = PartTwoScene;
            string[] candidates =
            {
                configured,
                PartTwoScene,
                "Level-02",
                "Level02"
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (!string.IsNullOrEmpty(candidates[i]) && Application.CanStreamedLevelBeLoaded(candidates[i]))
                    return candidates[i];
            }
            return null;
        }

        private IEnumerator TransitionRoutine(int buildIndex, string sceneName)
        {
            _loading = true;
            Time.timeScale = 1f;

            FadeOverlay fade = Object.FindAnyObjectByType<FadeOverlay>();
            if (fade != null && fadeDuration > 0.01f)
            {
                yield return fade.StartFade(1f, fadeDuration);
            }
            else if (fadeDuration > 0.01f)
            {
                yield return FallbackFadeOut(fadeDuration);
            }

            AsyncOperation op = buildIndex >= 0
                ? SceneManager.LoadSceneAsync(buildIndex)
                : SceneManager.LoadSceneAsync(sceneName);
            while (op != null && !op.isDone) yield return null;
        }

        private static IEnumerator FallbackFadeOut(float duration)
        {
            PlayerRig rig = PlayerRig.Instance;
            Transform head = rig != null ? rig.Head : (Camera.main != null ? Camera.main.transform : null);
            if (head == null)
            {
                yield return new WaitForSecondsRealtime(duration);
                yield break;
            }

            Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            if (s == null)
            {
                yield return new WaitForSecondsRealtime(duration);
                yield break;
            }

            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "CompletionFadeQuad (runtime)";
            Collider col = quad.GetComponent<Collider>();
            if (col != null) Destroy(col);
            quad.transform.SetParent(head, false);
            quad.transform.localPosition = new Vector3(0f, 0f, 0.25f);
            quad.transform.localScale = new Vector3(2.4f, 2.4f, 1f);

            Renderer r = quad.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            Material mat = new Material(s);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.renderQueue = 4000;
            r.sharedMaterial = mat;

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
                MaterialUtil.SetColor(mat, new Color(0f, 0f, 0f, a));
                yield return null;
            }
            MaterialUtil.SetColor(mat, Color.black);
        }

        public void Validate(ValidationReport report)
        {
            report.Require(root, "Root", this);
            report.Require(pointsText, "Points Text", this);
            if (replayButton == null || continueButton == null)
                report.Warn("Replay/Continue buttons are not both assigned.", this);
        }
    }
}

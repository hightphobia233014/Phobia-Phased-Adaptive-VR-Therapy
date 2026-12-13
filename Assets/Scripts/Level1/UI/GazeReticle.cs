using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FearExposure.Level1
{
    /// <summary>
    /// Gaze Reticle & Real-Time Timer for VR & XR Simulator testing.
    /// Attached to the Head Camera. Displays:
    /// 1. A central reticle dot showing exact aim point.
    /// 2. A circular progress fill ring and countdown timer when gazing at any armed LookTarget.
    /// 3. Visual feedback (color shifts, pulsing) when gaze is locked on target.
    /// 4. An OnGUI debug readout in the Game view for seamless simulator testing.
    /// </summary>
    public class GazeReticle : MonoBehaviour
    {
        public static GazeReticle Instance { get; private set; }

        [Header("Settings")]
        [SerializeField] private float reticleDistance = 1.6f;
        [SerializeField] private bool showOnGuiDebug = false;
        [SerializeField] private Color idleColor = new Color(1f, 1f, 1f, 0.35f);
        [SerializeField] private Color warmupColor = new Color(1f, 0.8f, 0.25f, 0.78f);
        [SerializeField] private Color activeGazeColor = new Color(0.2f, 1f, 0.55f, 0.96f);
        [SerializeField] private Color completedColor = new Color(0.15f, 1f, 0.35f, 1f);

        // Real scene objects under the head camera (UI > Build Panels Into Scenes); built here only if missing.
        [SerializeField] private Canvas _canvas;
        [SerializeField] private RectTransform _canvasRt;
        [SerializeField] private Image _centerDot;
        [SerializeField] private Image _progressRing;
        [SerializeField] private TMP_Text _timerText;
        private LookTarget _activeTarget;
        private Sprite _dotSprite;
        private Sprite _ringSprite;
        private Material _overlayMat;
        private Texture2D _dotTex;
        private Texture2D _ringTex;
        private bool _wasGazingLastFrame;

        private void Awake()
        {
            Instance = this;
            BuildUI();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_overlayMat != null) Destroy(_overlayMat);
            if (_dotSprite != null) Destroy(_dotSprite);
            if (_ringSprite != null) Destroy(_ringSprite);
            if (_dotTex != null) Destroy(_dotTex);
            if (_ringTex != null) Destroy(_ringTex);
        }

#if UNITY_EDITOR
        /// <summary>Editor only: (re)creates the reticle under this camera using saved sprite and material assets.</summary>
        public void EditorBake(Sprite dot, Sprite ring, Material onTop)
        {
            if (_canvas != null) DestroyImmediate(_canvas.gameObject);
            _canvas = null;
            _dotSprite = dot; _ringSprite = ring; _overlayMat = onTop;
            BuildUI();
            _dotSprite = null; _ringSprite = null; _overlayMat = null; // assets: never destroyed by OnDestroy
        }

        /// <summary>The same circle the runtime makes, for the editor to save as a PNG.</summary>
        public static Texture2D EditorCircle(bool ring) => ring ? CreateCircleTexture(128, 0.70f, 0.94f, true) : CreateCircleTexture(64, 0f, 0.92f, true);
#endif

        private void BuildUI()
        {
            if (_canvas != null) return;

            if (_dotSprite == null)
            {
                _dotTex = CreateCircleTexture(64, 0f, 0.92f);
                _dotSprite = Sprite.Create(_dotTex, new Rect(0, 0, _dotTex.width, _dotTex.height), new Vector2(0.5f, 0.5f), 100f);
            }
            if (_ringSprite == null)
            {
                _ringTex = CreateCircleTexture(128, 0.70f, 0.94f);
                _ringSprite = Sprite.Create(_ringTex, new Rect(0, 0, _ringTex.width, _ringTex.height), new Vector2(0.5f, 0.5f), 100f);
            }

            Material baseMat = Graphic.defaultGraphicMaterial;
            if (_overlayMat == null && baseMat != null && baseMat.HasProperty("unity_GUIZTestMode"))
            {
                _overlayMat = new Material(baseMat);
                _overlayMat.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
            }

            // Create local WorldSpace canvas in front of camera (VR-friendly 0.0012 scale)
            GameObject canvasGo = new GameObject("GazeReticle_Canvas");
            canvasGo.transform.SetParent(transform, false);
            canvasGo.transform.localPosition = new Vector3(0, 0, reticleDistance);
            canvasGo.transform.localRotation = Quaternion.identity;
            canvasGo.transform.localScale = Vector3.one * 0.0012f;

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.sortingOrder = 1000;
            _canvasRt = canvasGo.GetComponent<RectTransform>();
            _canvasRt.sizeDelta = new Vector2(220, 220);

            // 1. Center Dot
            GameObject dotGo = new GameObject("CenterDot");
            dotGo.transform.SetParent(canvasGo.transform, false);
            _centerDot = dotGo.AddComponent<Image>();
            _centerDot.sprite = _dotSprite;
            if (_overlayMat != null) _centerDot.material = _overlayMat;
            _centerDot.color = idleColor;
            _centerDot.raycastTarget = false;
            RectTransform dotRt = dotGo.GetComponent<RectTransform>();
            dotRt.sizeDelta = new Vector2(10, 10);

            // 2. Outer Progress Ring (Radial360)
            GameObject ringGo = new GameObject("ProgressRing");
            ringGo.transform.SetParent(canvasGo.transform, false);
            _progressRing = ringGo.AddComponent<Image>();
            _progressRing.sprite = _ringSprite;
            if (_overlayMat != null) _progressRing.material = _overlayMat;
            _progressRing.color = activeGazeColor;
            _progressRing.type = Image.Type.Filled;
            _progressRing.fillMethod = Image.FillMethod.Radial360;
            _progressRing.fillOrigin = (int)Image.Origin360.Top;
            _progressRing.fillClockwise = true;
            _progressRing.fillAmount = 0f;
            _progressRing.raycastTarget = false;
            RectTransform ringRt = ringGo.GetComponent<RectTransform>();
            ringRt.sizeDelta = new Vector2(44, 44);

            // 3. Timer Text (e.g. "0.8s / 1.5s")
            GameObject textGo = new GameObject("TimerText");
            textGo.transform.SetParent(canvasGo.transform, false);
            _timerText = textGo.AddComponent<TextMeshProUGUI>();
            FearExposure.UI.VRTheme.SetFont(_timerText, true);
            _timerText.fontSize = 24;
            _timerText.alignment = TextAlignmentOptions.Center;
            _timerText.color = Color.white;
            _timerText.raycastTarget = false;
            SetTimer("");
            RectTransform textRt = textGo.GetComponent<RectTransform>();
            textRt.anchoredPosition = new Vector2(0, -32);
            textRt.sizeDelta = new Vector2(200, 40);
        }

        private void LateUpdate()
        {
            FindCurrentLookTarget();

            if (_activeTarget != null && _activeTarget.IsArmed && !_activeTarget.IsCompleted)
            {
                bool gazing = _activeTarget.IsCurrentlyGazed;
                float progress = _activeTarget.Progress;
                float currentSec = _activeTarget.CurrentSeconds;
                float dwellSec = _activeTarget.DwellSeconds;

                if (gazing && !_wasGazingLastFrame && PlayerRig.Instance != null)
                    PlayerRig.Instance.Pulse(0.12f, 0.04f);
                _wasGazingLastFrame = gazing;

                _progressRing.fillAmount = progress;

                if (gazing)
                {
                    float pulse = 1f + Mathf.Sin(Time.time * 8f) * 0.08f;
                    _centerDot.color = activeGazeColor;
                    _centerDot.rectTransform.sizeDelta = new Vector2(14f * pulse, 14f * pulse);
                    _progressRing.color = activeGazeColor;
                    _progressRing.rectTransform.sizeDelta = new Vector2(46f, 46f);
                    if (_activeTarget.IsReadyToConfirm) SetTimer("Press TRIGGER to identify");
                    else SetTimerSeconds(currentSec, dwellSec);
                    _timerText.color = activeGazeColor;
                }
                else if (progress > 0.01f)
                {
                    _centerDot.color = warmupColor;
                    _centerDot.rectTransform.sizeDelta = new Vector2(11f, 11f);
                    _progressRing.color = warmupColor;
                    _progressRing.rectTransform.sizeDelta = new Vector2(44f, 44f);
                    SetTimerSeconds(currentSec, dwellSec);
                    _timerText.color = warmupColor;
                }
                else if (!_activeTarget.IsInGateZone && _activeTarget.CurrentAngle <= _activeTarget.ConeAngle * 1.6f)
                {
                    _centerDot.color = warmupColor;
                    _centerDot.rectTransform.sizeDelta = new Vector2(10f, 10f);
                    _progressRing.fillAmount = 0f;
                    _progressRing.color = warmupColor;
                    SetTimer("Move to viewing zone");
                    _timerText.color = warmupColor;
                }
                else
                {
                    _centerDot.color = idleColor;
                    _centerDot.rectTransform.sizeDelta = new Vector2(8f, 8f);
                    _progressRing.fillAmount = 0f;
                    SetTimer("");
                }
            }
            else if (_activeTarget != null && _activeTarget.IsCompleted)
            {
                _wasGazingLastFrame = false;
                _centerDot.color = completedColor;
                _centerDot.rectTransform.sizeDelta = new Vector2(12f, 12f);
                _progressRing.fillAmount = 1f;
                _progressRing.color = completedColor;
                SetTimer("Target Identified!");
                _timerText.color = completedColor;
            }
            else
            {
                _wasGazingLastFrame = false;
                _centerDot.color = idleColor;
                _centerDot.rectTransform.sizeDelta = new Vector2(8f, 8f);
                _progressRing.fillAmount = 0f;
                SetTimer("");
            }
        }

        // Only touch the TMP text when it actually changes: setting it every frame re-allocates a string
        // and rebuilds the text mesh 72-90 times a second.
        private string _lastTimer;
        private int _lastTenths = -1, _lastDwellTenths = -1;

        private void SetTimer(string value)
        {
            if (_timerText == null || ReferenceEquals(_lastTimer, value)) return;
            _lastTimer = value;
            _lastTenths = -1;
            _timerText.text = value;
        }

        private void SetTimerSeconds(float current, float dwell)
        {
            if (_timerText == null) return;
            int t = Mathf.RoundToInt(current * 10f), d = Mathf.RoundToInt(dwell * 10f);
            if (t == _lastTenths && d == _lastDwellTenths && _lastTimer == null) return;
            _lastTenths = t; _lastDwellTenths = d; _lastTimer = null;
            _timerText.text = (t / 10f).ToString("F1") + "s / " + (d / 10f).ToString("F1") + "s";
        }

        private void FindCurrentLookTarget()
        {
            IReadOnlyList<LookTarget> active = LookTarget.ActiveTargets;
            LookTarget best = null;
            float bestAngle = float.MaxValue;

            for (int i = 0; i < active.Count; i++)
            {
                LookTarget lt = active[i];
                if (lt == null || !lt.gameObject.activeInHierarchy || !lt.IsArmed || lt.IsCompleted) continue;

                // Prioritize actively gazed targets, otherwise pick the nearest-to-gaze active target in zone.
                if (lt.IsCurrentlyGazed)
                {
                    _activeTarget = lt;
                    return;
                }

                float weight = lt.IsInGateZone ? lt.CurrentAngle : lt.CurrentAngle + 360f;
                if (weight < bestAngle)
                {
                    bestAngle = weight;
                    best = lt;
                }
            }

            if (best != null)
            {
                _activeTarget = best;
            }
            else if (_activeTarget != null && (!_activeTarget.IsArmed && !_activeTarget.IsCompleted))
            {
                _activeTarget = null;
            }
        }

        private static Texture2D CreateCircleTexture(int size, float innerRadiusNorm, float outerRadiusNorm, bool keepReadable = false)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            float half = (size - 1) * 0.5f;
            float aa = 2.0f / size;

            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float dy = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float outerAlpha = 1f - Mathf.SmoothStep(outerRadiusNorm - aa, outerRadiusNorm + aa, r);
                    float innerAlpha = innerRadiusNorm <= 0.001f
                        ? 1f
                        : Mathf.SmoothStep(innerRadiusNorm - aa, innerRadiusNorm + aa, r);
                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(outerAlpha * innerAlpha * 255f), 0, 255);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, !keepReadable);
            return tex;
        }

#if UNITY_EDITOR
        private void OnGUI()
        {
            if (!showOnGuiDebug || !Application.isPlaying) return;

            // Display on-screen diagnostic box for testing with XR Device Simulator
            GUI.color = Color.white;
            GUIStyle boxStyle = new GUIStyle(GUI.skin.box);
            boxStyle.alignment = TextAnchor.UpperLeft;
            boxStyle.fontSize = 13;
            boxStyle.normal.textColor = Color.white;

            GUILayout.BeginArea(new Rect(10, Screen.height - 130, 420, 120), boxStyle);
            GUILayout.Label("<b>--- GAZE SIMULATOR DIAGNOSTICS ---</b>");

            if (_activeTarget != null && _activeTarget.IsArmed)
            {
                string targetName = _activeTarget.gameObject.name;
                bool inZone = _activeTarget.IsInGateZone;
                float angle = _activeTarget.CurrentAngle;
                float cone = _activeTarget.ConeAngle;
                bool gazing = _activeTarget.IsCurrentlyGazed;
                float sec = _activeTarget.CurrentSeconds;
                float dwell = _activeTarget.DwellSeconds;
                float pct = _activeTarget.Progress * 100f;

                string zoneStr = inZone ? "<color=#00FF66>INSIDE ZONE (Active)</color>" : "<color=#FF4444>OUTSIDE ZONE (Step onto marker)</color>";
                GUILayout.Label($"Target: <b>{targetName}</b> | Stand Zone: {zoneStr}");

                string gazeStr = gazing ? "<color=#00FF66>LOCKED ON TARGET</color>" : $"<color=#FFAA00>Angle: {angle:F1}° (Cone: {cone:F1}°)</color>";
                GUILayout.Label($"Gaze Status: {gazeStr}");

                string bar = new string('=', Mathf.RoundToInt(pct / 5f)) + new string('-', 20 - Mathf.RoundToInt(pct / 5f));
                GUILayout.Label($"Hold Timer: <b>{sec:F1}s / {dwell:F1}s</b> [{bar}] {pct:F0}%");
            }
            else
            {
                GUILayout.Label("No LookTarget currently armed.");
                GUILayout.Label("Walk into the required trigger zone to arm the gaze target.");
            }

            GUILayout.EndArea();
        }
#endif
    }
}

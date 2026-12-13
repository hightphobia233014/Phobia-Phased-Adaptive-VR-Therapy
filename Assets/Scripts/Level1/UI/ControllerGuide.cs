using System;
using UnityEngine;
using UnityEngine.UI;

namespace FearExposure.Level1
{
    /// <summary>The controller buttons the Level 1 controls tutorial talks about.</summary>
    public enum ControllerInput
    {
        LeftStick,
        RightStick,
        LeftTrigger,
        RightTrigger,
        LeftGrip,
        RightGrip
    }

    /// <summary>
    /// The two big display controllers on the tutorial stand. Each callout is a glowing marker on one button of the
    /// model, a label on the callout canvas and a line between them. The tutorial step lights up only the buttons
    /// the current lesson needs, and a marker turns green while the player holds that button on their real controller.
    ///
    /// Markers, labels and lines are scene objects (edit them in the Inspector). At start each marker is moved onto
    /// the matching part of the controller model (Model Part = the child's name inside UniversalController.fbx:
    /// ThumbStick, Trigger, Bumper = grip). Leave Model Part empty to keep the marker where it was placed by hand.
    /// </summary>
    public class ControllerGuide : MonoBehaviour
    {
        [Serializable]
        public class Callout
        {
            public ControllerInput input;
            [Tooltip("The display controller this callout belongs to (Left/Right Controller prefab under the stand).")]
            public Transform model;
            [Tooltip("Name of the button part inside the controller model: ThumbStick, Trigger, Bumper (grip), Button_A, Button_B, Button_Home.")]
            public string modelPart;
            [Tooltip("Small glowing sphere that sits on the button.")]
            public Transform marker;
            public Renderer markerRenderer;
            [Tooltip("Label root on the callout canvas (fades when the button is not part of the lesson).")]
            public CanvasGroup label;
            [Tooltip("Label background, tinted with the state colour.")]
            public Image labelBackground;
            [Tooltip("Point on the label where the line starts.")]
            public RectTransform lineStart;
            public LineRenderer line;
        }

        [SerializeField] private Callout[] callouts = new Callout[0];

        [Header("Look")]
        [SerializeField] private Color idleColor = new Color(0.45f, 0.52f, 0.6f, 1f);
        [SerializeField] private Color activeColor = new Color(0.16f, 0.72f, 1f, 1f);
        [SerializeField] private Color pressedColor = new Color(0.3f, 1f, 0.5f, 1f);
        [SerializeField] private Color labelIdleColor = new Color(0.1f, 0.13f, 0.17f, 0.9f);
        [SerializeField] private Color labelActiveColor = new Color(0.05f, 0.33f, 0.52f, 0.97f);
        [SerializeField] private Color labelPressedColor = new Color(0.1f, 0.45f, 0.22f, 0.97f);
        [SerializeField, Range(0f, 1f)] private float inactiveLabelAlpha = 0.3f;
        [SerializeField] private float pulseSpeed = 5f;
        [SerializeField] private float pulseAmount = 0.35f;

        private int _activeMask = ~0;
        private int _pressedMask;
        private Material[] _materials = new Material[0];
        private Vector3[] _baseScales = new Vector3[0];

        private void Awake()
        {
            _materials = new Material[callouts.Length];
            _baseScales = new Vector3[callouts.Length];
            for (int i = 0; i < callouts.Length; i++)
            {
                Callout c = callouts[i];
                if (c == null) continue;
                SnapMarkerToPart(c);
                if (c.marker != null) _baseScales[i] = c.marker.localScale;
                if (c.markerRenderer != null)
                {
                    _materials[i] = MaterialUtil.Clone(c.markerRenderer.sharedMaterial);
                    if (_materials[i] != null) c.markerRenderer.sharedMaterial = _materials[i];
                }
                if (c.line != null) c.line.positionCount = 2;
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _materials.Length; i++)
                if (_materials[i] != null) Destroy(_materials[i]);
        }

        /// <summary>Light up only these buttons (all others fade out).</summary>
        public void Show(params ControllerInput[] inputs)
        {
            _activeMask = 0;
            if (inputs != null)
                for (int i = 0; i < inputs.Length; i++) _activeMask |= 1 << (int)inputs[i];
        }

        /// <summary>Light up every button (overview / summary).</summary>
        public void ShowAll()
        {
            _activeMask = ~0;
        }

        /// <summary>Marks a button as held on the real controller (its marker turns green).</summary>
        public void SetPressed(ControllerInput input, bool pressed)
        {
            int bit = 1 << (int)input;
            if (pressed) _pressedMask |= bit;
            else _pressedMask &= ~bit;
        }

        private void LateUpdate()
        {
            float pulse = 1f + pulseAmount * (0.5f + 0.5f * Mathf.Sin(Time.time * pulseSpeed));
            for (int i = 0; i < callouts.Length; i++)
            {
                Callout c = callouts[i];
                if (c == null) continue;
                int bit = 1 << (int)c.input;
                bool active = (_activeMask & bit) != 0;
                bool pressed = (_pressedMask & bit) != 0;

                Color col = pressed ? pressedColor : (active ? activeColor : idleColor);
                if (_materials.Length > i && _materials[i] != null) MaterialUtil.SetColor(_materials[i], col);
                if (c.marker != null)
                {
                    c.marker.gameObject.SetActive(active || pressed);
                    float s = pressed ? 1.25f : (active ? pulse : 1f);
                    if (_baseScales.Length > i) c.marker.localScale = _baseScales[i] * s;
                }
                if (c.label != null)
                {
                    float target = active || pressed ? 1f : inactiveLabelAlpha;
                    c.label.alpha = Mathf.MoveTowards(c.label.alpha, target, Time.deltaTime * 4f);
                }
                if (c.labelBackground != null)
                    c.labelBackground.color = pressed ? labelPressedColor : (active ? labelActiveColor : labelIdleColor);
                if (c.line != null)
                {
                    bool showLine = (active || pressed) && c.marker != null && c.lineStart != null;
                    c.line.enabled = showLine;
                    if (showLine)
                    {
                        c.line.SetPosition(0, c.lineStart.position);
                        c.line.SetPosition(1, c.marker.position);
                        c.line.startColor = col;
                        c.line.endColor = col;
                    }
                }
            }
        }

        private static void SnapMarkerToPart(Callout c)
        {
            if (c.model == null || c.marker == null || string.IsNullOrEmpty(c.modelPart)) return;
            Transform part = FindDeep(c.model, c.modelPart);
            if (part == null)
            {
                Debug.LogWarning("[ControllerGuide] Part '" + c.modelPart + "' not found under " + c.model.name + ". The marker stays where it was placed.", c.model);
                return;
            }
            Renderer r = part.GetComponent<Renderer>();
            c.marker.position = r != null ? r.bounds.center : part.position;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeep(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        public void Validate(ValidationReport report)
        {
            if (callouts == null || callouts.Length == 0) report.Warn("Controller Guide has no callouts.", this);
        }
    }
}

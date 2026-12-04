using System.Collections;
using UnityEngine;

namespace FearExposure.Confined
{
    /// <summary>
    /// A coloured quad just in front of the camera (scene object, child of the Main Camera) used for the
    /// design doc's "fade to white" at the evac point. FadeOverlay (black) is still used for every other fade.
    /// </summary>
    public class ScreenTint : MonoBehaviour
    {
        [SerializeField] private Renderer quad;
        [SerializeField] private Color color = new Color(1f, 0.98f, 0.94f, 1f);

        private Material _mat;
        private float _alpha;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private void Awake()
        {
            if (quad != null) _mat = quad.material;
            Apply(0f);
        }

        private void OnDestroy()
        {
            if (_mat != null) Destroy(_mat);
        }

        public IEnumerator FadeTo(float target, float seconds)
        {
            float start = _alpha;
            float t = 0f;
            while (t < 1f)
            {
                t += Time.unscaledDeltaTime / Mathf.Max(0.01f, seconds);
                Apply(Mathf.Lerp(start, target, Mathf.SmoothStep(0f, 1f, t)));
                yield return null;
            }
            Apply(target);
        }

        private void Apply(float a)
        {
            _alpha = Mathf.Clamp01(a);
            if (_mat == null) return;
            Color c = color;
            c.a = _alpha;
            if (_mat.HasProperty(BaseColor)) _mat.SetColor(BaseColor, c);
            if (_mat.HasProperty(ColorId)) _mat.SetColor(ColorId, c);
            quad.enabled = _alpha > 0.001f;
        }

#if UNITY_EDITOR
        public void EditorConfigure(Renderer r) { quad = r; }
#endif
    }
}

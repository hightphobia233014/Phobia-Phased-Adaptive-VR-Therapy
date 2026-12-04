using UnityEngine;

namespace FearExposure.Confined
{
    /// <summary>
    /// A faulty lamp: mostly steady, with short random dropouts. Drives a realtime Light and, optionally, the
    /// emissive lamp mesh. Only runs while the section is nearby (the director disables far sections).
    /// </summary>
    public class LampFlicker : MonoBehaviour
    {
        [SerializeField] private Light lamp;
        [SerializeField] private Renderer lampRenderer;
        [SerializeField] private float minGap = 2f;
        [SerializeField] private float maxGap = 9f;
        [SerializeField] private AudioSource buzz;

        private float _base;
        private float _next;
        private int _blinks;
        private MaterialPropertyBlock _mpb;
        private Color _emission;
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            if (lamp == null) lamp = GetComponent<Light>();
            if (lamp != null) _base = lamp.intensity;
            _mpb = new MaterialPropertyBlock();
            if (lampRenderer != null && lampRenderer.sharedMaterial != null && lampRenderer.sharedMaterial.HasProperty(EmissionColor))
                _emission = lampRenderer.sharedMaterial.GetColor(EmissionColor);
            _next = Time.time + Random.Range(minGap, maxGap);
        }

        private void Update()
        {
            if (Time.time < _next) return;
            if (_blinks <= 0) _blinks = Random.Range(2, 6);
            bool on = (_blinks % 2) == 0;
            Set(on ? 1f : Random.Range(0f, 0.15f));
            _blinks--;
            _next = Time.time + (_blinks > 0 ? Random.Range(0.04f, 0.12f) : Random.Range(minGap, maxGap));
            if (_blinks <= 0) Set(1f);
        }

        private void Set(float k)
        {
            if (lamp != null) lamp.intensity = _base * k;
            if (buzz != null) buzz.volume = 0.25f * k;
            if (lampRenderer == null) return;
            lampRenderer.GetPropertyBlock(_mpb);
            _mpb.SetColor(EmissionColor, _emission * k);
            lampRenderer.SetPropertyBlock(_mpb);
        }

#if UNITY_EDITOR
        public void EditorConfigure(Light l, Renderer r, AudioSource b) { lamp = l; lampRenderer = r; buzz = b; }
#endif
    }
}

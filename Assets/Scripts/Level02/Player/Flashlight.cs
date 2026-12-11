using System.Collections;
using UnityEngine;

namespace FearExposure.Confined
{
    /// <summary>
    /// The small flashlight on the left hand (design doc "Light source"). Its battery never runs out, but it
    /// flickers when the figure is near, which doubles as a warning. One realtime spot light, no shadows (Quest).
    /// </summary>
    public class Flashlight : MonoBehaviour
    {
        public static Flashlight Instance { get; private set; }

        [SerializeField] private Light spot;
        [SerializeField] private Renderer lensRenderer;
        [SerializeField] private float baseIntensity = 2.6f;

        private Coroutine _flicker;
        private Material _lens;
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        private Color _lensOn;

        public bool Flickering => _flicker != null;

        private void Awake()
        {
            Instance = this;
            if (spot != null) spot.intensity = baseIntensity;
            if (lensRenderer != null)
            {
                _lens = lensRenderer.material;
                _lensOn = _lens.HasProperty(Emission) ? _lens.GetColor(Emission) : Color.white;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_lens != null) Destroy(_lens);
        }

        public void Flicker(float seconds)
        {
            if (!isActiveAndEnabled) return;
            if (_flicker != null) StopCoroutine(_flicker);
            _flicker = StartCoroutine(FlickerRoutine(seconds));
        }

        private IEnumerator FlickerRoutine(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end)
            {
                bool on = Random.value > 0.45f;
                Set(on ? Random.Range(0.3f, 1f) : 0f);
                yield return new WaitForSeconds(Random.Range(0.03f, 0.12f));
            }
            Set(1f);
            _flicker = null;
        }

        /// <summary>Blackout: the torch dies with the lights (true) and comes back (false).</summary>
        public bool ForcedOff { get; private set; }

        public void SetForcedOff(bool off)
        {
            ForcedOff = off;
            if (_flicker != null) { StopCoroutine(_flicker); _flicker = null; }
            Set(off ? 0f : 1f);
        }

        private void Set(float k)
        {
            if (ForcedOff) k = 0f;
            if (spot != null) spot.intensity = baseIntensity * k;
            if (_lens != null && _lens.HasProperty(Emission)) _lens.SetColor(Emission, _lensOn * k);
        }

#if UNITY_EDITOR
        public void EditorConfigure(Light l, Renderer lens) { spot = l; lensRenderer = lens; }
#endif
    }
}

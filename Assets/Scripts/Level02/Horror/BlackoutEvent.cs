using System.Collections;
using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// Power failure (Section 1 corridor, and later sections): the tunnel shudders, the lamps stutter, then
    /// everything goes completely dark for a few seconds - the torch dies too - while horror music plays and
    /// the mysterious man laughs somewhere behind. Then the lights stutter back on.
    /// Triggered by entering its zone (once per section attempt).
    /// </summary>
    public class BlackoutEvent : MonoBehaviour, ISectionResettable
    {
        [SerializeField] private SectionId section = SectionId.NarrowingCorridor;
        [SerializeField] private ZoneVolume zone;
        [SerializeField] private float delay = 0.3f;
        [SerializeField] private float flickerSeconds = 1.6f;
        [SerializeField] private float darkSeconds = 5f;
        [SerializeField] private bool laugh = true;
        [SerializeField] private bool lockMovementInDark = false;
        [Tooltip("Realtime lights switched off with the blackout (baked light is hidden by the black veil).")]
        [SerializeField] private Light[] lights;
        [SerializeField] private string toast = "";

        public SectionId Section => section;

        private bool _fired;
        private bool _running;
        private float[] _base;

        private void Awake()
        {
            if (lights == null) return;
            _base = new float[lights.Length];
            for (int i = 0; i < lights.Length; i++) if (lights[i] != null) _base[i] = lights[i].intensity;
        }

        private void OnEnable() { if (zone != null) zone.Entered += OnZone; }
        private void OnDisable() { if (zone != null) zone.Entered -= OnZone; }

        private void OnZone()
        {
            ConfinedDirector d = ConfinedDirector.Current;
            if (_fired || d == null || !d.Running || d.CurrentSection != section || d.Busy) return;
            _fired = true;
            StartCoroutine(Run());
        }

        public void Trigger()
        {
            if (_running) return;
            _fired = true;
            StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            _running = true;
            HorrorFX fx = HorrorFX.Instance;
            ConfinedAudio a = ConfinedAudio.Instance;
            HorrorAudioBank b = fx != null ? fx.Bank : null;
            yield return new WaitForSeconds(delay);

            // 1. the power struggles: shudder, buzz, lamps stutter
            fx?.Shake(0.45f, 1.2f);
            if (b != null) fx.Play2D(b.powerDown, 0.9f);
            a?.DuckMusic(true);
            Flashlight.Instance?.Flicker(flickerSeconds);
            StartCoroutine(StutterLights(flickerSeconds));
            if (fx != null) yield return fx.FlickerVeil(flickerSeconds, 0.92f);

            // 2. full dark
            SetLights(0f);
            Flashlight.Instance?.SetForcedOff(true);
            fx?.Veil(1f, 0.08f);
            if (b != null) fx.HorrorMusic(b.blackoutMusic, 0.85f);
            if (lockMovementInDark) PlayerRig.Instance?.SetMovementEnabled(false, true);
            if (a != null) a.Stress = Mathf.Max(a.Stress, 0.9f);
            yield return new WaitForSeconds(darkSeconds * 0.35f);
            if (laugh && fx != null && !fx.Calm) fx.LaughBehindPlayer(5f);
            fx?.Shake(0.3f, 0.6f);
            yield return new WaitForSeconds(darkSeconds * 0.4f);
            if (b != null && fx != null && PlayerRig.Instance != null && PlayerRig.Instance.Head != null)
                fx.Whisper(PlayerRig.Instance.Head.position + PlayerRig.Instance.Head.right * (Random.value > 0.5f ? 0.6f : -0.6f));
            yield return new WaitForSeconds(darkSeconds * 0.25f);

            // 3. lights stutter back
            if (b != null) fx.Play2D(b.powerUp, 0.7f);
            Flashlight.Instance?.SetForcedOff(false);
            StartCoroutine(StutterLights(0.9f));
            if (fx != null) yield return fx.FlickerVeil(0.9f, 0.8f);
            fx?.Veil(0f, 0.25f);
            SetLights(1f);
            if (lockMovementInDark) PlayerRig.Instance?.SetMovementEnabled(true, true);
            a?.DuckMusic(false);
            if (a != null) a.Stress = 0.3f;
            if (!string.IsNullOrEmpty(toast)) ConfinedDirector.Current?.Toast(toast, 4f);
            _running = false;
        }

        private IEnumerator StutterLights(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end)
            {
                SetLights(Random.value > 0.5f ? Random.Range(0.2f, 1f) : 0f);
                yield return new WaitForSeconds(Random.Range(0.04f, 0.15f));
            }
        }

        private void SetLights(float k)
        {
            if (lights == null || _base == null) return;
            for (int i = 0; i < lights.Length; i++) if (lights[i] != null) lights[i].intensity = _base[i] * k;
        }

        public void CaptureSectionStart() { }

        public void RestoreSectionStart()
        {
            StopAllCoroutines();
            if (_running)
            {
                Flashlight.Instance?.SetForcedOff(false);
                HorrorFX.Instance?.Veil(0f, 0.01f);
                ConfinedAudio.Instance?.DuckMusic(false);
                if (lockMovementInDark) PlayerRig.Instance?.SetMovementEnabled(true, true);
            }
            SetLights(1f);
            _running = false;
            _fired = false;
        }

#if UNITY_EDITOR
        public void EditorConfigure(SectionId s, ZoneVolume z, Light[] l, float dark, bool laughs, string msg)
        {
            section = s; zone = z; lights = l; darkSeconds = dark; laugh = laughs; toast = msg;
        }
#endif
    }
}

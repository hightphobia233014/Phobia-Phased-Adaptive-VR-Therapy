using System.Collections;
using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// The silent figure (design doc "Figure rules"):
    ///  - it only shows in front of the player, never closer than minDistance (6 m), never behind them;
    ///  - it appears once its trigger zone is entered, with the signature low hum and a flashlight flicker;
    ///  - it vanishes when the player looks away for 1 s, walks closer than minDistance, or after maxVisibleSeconds
    ///    (always on a flicker, so the player never sees it move);
    ///  - Calm mode: shown for half as long, no stinger, quieter hum.
    /// It never chases, touches or blocks the player. Each apparition happens once per section attempt.
    /// </summary>
    public class FigureApparition : MonoBehaviour, ISectionResettable
    {
        [SerializeField] private SectionId section = SectionId.TunnelNetwork;
        [SerializeField] private GameObject figureRoot;
        [SerializeField] private ZoneVolume triggerZone;
        [SerializeField] private float minDistance = 6f;
        [SerializeField] private float maxViewAngle = 55f;
        [SerializeField] private float lookAwaySeconds = 1f;
        [SerializeField] private float maxVisibleSeconds = 6f;
        [SerializeField] private float appearDelay = 0.4f;
        [SerializeField] private bool playStinger = true;
        [SerializeField] private Light[] lightsToDim;
        [Tooltip("Optional: the figure turns its head to face the player while visible.")]
        [SerializeField] private Transform head;

        public SectionId Section => section;

        private bool _used;
        private bool _visible;
        private float[] _lightBase;

        private void Awake()
        {
            if (figureRoot != null) figureRoot.SetActive(false);
            if (lightsToDim != null)
            {
                _lightBase = new float[lightsToDim.Length];
                for (int i = 0; i < lightsToDim.Length; i++) if (lightsToDim[i] != null) _lightBase[i] = lightsToDim[i].intensity;
            }
        }

        private void OnEnable() { if (triggerZone != null) triggerZone.Entered += OnZone; }
        private void OnDisable() { if (triggerZone != null) triggerZone.Entered -= OnZone; }

        private void OnZone()
        {
            if (_used || figureRoot == null) return;
            ConfinedDirector d = ConfinedDirector.Current;
            if (d == null || d.CurrentSection != section || d.Paused) return;
            StartCoroutine(Appear());
        }

        private bool CanBeSeen()
        {
            Vector3 p = figureRoot.transform.position + Vector3.up * 1.2f;
            return ConfinedUtil.DistanceFromHead(p) >= minDistance && ConfinedUtil.AngleFromGaze(p) <= maxViewAngle;
        }

        private IEnumerator Appear()
        {
            _used = true;
            // Wait until the spot is in front of the player and far enough (give up after 8 s).
            float wait = 0f;
            while (!CanBeSeen())
            {
                wait += Time.deltaTime;
                if (wait > 8f) yield break;
                yield return null;
            }
            yield return new WaitForSeconds(appearDelay);
            if (!CanBeSeen()) yield break;

            bool calm = ConfinedDirector.Current != null && ConfinedDirector.Current.Mode == IntensityMode.Calm;
            ConfinedAudio a = ConfinedAudio.Instance;
            Flashlight.Instance?.Flicker(0.35f);
            yield return new WaitForSeconds(0.15f);
            figureRoot.SetActive(true);
            _visible = true;
            SetDim(0.5f);
            if (a != null && a.Bank != null)
            {
                a.PlayAt(a.Bank.figureHum, figureRoot.transform.position + Vector3.up * 1.5f, calm ? 0.45f : 0.9f, 4f);
                if (playStinger && !calm) a.Play2D(a.Bank.stinger, 0.55f);
                a.Stress = Mathf.Max(a.Stress, calm ? 0.4f : 0.8f);
            }

            float visible = 0f, away = 0f;
            float limit = calm ? maxVisibleSeconds * 0.5f : maxVisibleSeconds;
            while (true)
            {
                visible += Time.deltaTime;
                Vector3 p = figureRoot.transform.position + Vector3.up * 1.2f;
                if (head != null && PlayerRig.Instance != null && PlayerRig.Instance.Head != null)
                {
                    Vector3 to = PlayerRig.Instance.Head.position - head.position;
                    to.y = 0f;
                    if (to.sqrMagnitude > 0.01f) head.rotation = Quaternion.Slerp(head.rotation, Quaternion.LookRotation(to), Time.deltaTime * 0.8f);
                }
                if (ConfinedUtil.AngleFromGaze(p) > maxViewAngle + 10f) away += Time.deltaTime; else away = 0f;
                if (away >= lookAwaySeconds || ConfinedUtil.DistanceFromHead(p) < minDistance || visible >= limit) break;
                yield return null;
            }
            Flashlight.Instance?.Flicker(0.3f);
            yield return new WaitForSeconds(0.1f);
            Hide();
        }

        private void Hide()
        {
            _visible = false;
            if (figureRoot != null) figureRoot.SetActive(false);
            SetDim(1f);
            if (ConfinedAudio.Instance != null) ConfinedAudio.Instance.Stress = 0f;
        }

        private void SetDim(float k)
        {
            if (lightsToDim == null || _lightBase == null) return;
            for (int i = 0; i < lightsToDim.Length; i++) if (lightsToDim[i] != null) lightsToDim[i].intensity = _lightBase[i] * k;
        }

        public void CaptureSectionStart() { }

        public void RestoreSectionStart()
        {
            StopAllCoroutines();
            if (_visible) Hide();
            _used = false;
        }

#if UNITY_EDITOR
        public void EditorConfigure(SectionId s, GameObject root, ZoneVolume zone, Light[] dim, Transform h, float maxSeconds, bool stinger)
        {
            section = s; figureRoot = root; triggerZone = zone; lightsToDim = dim; head = h; maxVisibleSeconds = maxSeconds; playStinger = stinger;
        }
#endif
    }
}

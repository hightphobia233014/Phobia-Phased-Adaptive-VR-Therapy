using System.Collections;
using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// Section 5: the final steel door with a push bar. Touch (press) the push bar: the bar clunks, the door
    /// swings outward, daylight spills in, the only full music theme starts, birds and wind replace the hum.
    /// The figure is never seen again after this moment.
    /// </summary>
    public class ExitPushDoor : MonoBehaviour, ISectionResettable
    {
        [SerializeField] private WorldButton pushBar;
        [SerializeField] private Transform barVisual;
        [SerializeField] private HingedDoor door;
        [SerializeField] private Light[] daylight;
        [SerializeField] private AudioSource[] outsideAmbience;
        [SerializeField] private GameObject[] hideOnOpen;
        [SerializeField] private float daylightSeconds = 3f;
        [Tooltip("Extra ways to open: a door-sized grip/ray target. Hidden once the door opens.")]
        [SerializeField] private WorldButton[] extraTriggers;

        public SectionId Section => SectionId.Exit;

        private bool _open;
        private float[] _dayIntensity;
        private Vector3 _barHome;

        private void Awake()
        {
            if (barVisual != null) _barHome = barVisual.localPosition;
            if (daylight != null)
            {
                _dayIntensity = new float[daylight.Length];
                for (int i = 0; i < daylight.Length; i++)
                    if (daylight[i] != null) { _dayIntensity[i] = daylight[i].intensity; daylight[i].intensity = 0f; daylight[i].enabled = false; }
            }
            SetAmbience(false);
        }

        private void OnEnable()
        {
            if (pushBar != null) pushBar.Pressed += OnPush;
            if (extraTriggers != null) foreach (WorldButton b in extraTriggers) if (b != null) b.Pressed += OnPush;
        }

        private void OnDisable()
        {
            if (pushBar != null) pushBar.Pressed -= OnPush;
            if (extraTriggers != null) foreach (WorldButton b in extraTriggers) if (b != null) b.Pressed -= OnPush;
        }

        private void SetTriggers(bool on)
        {
            if (extraTriggers != null) foreach (WorldButton b in extraTriggers) if (b != null) b.gameObject.SetActive(on);
        }

        private void OnPush()
        {
            if (_open) return;
            _open = true;
            SetTriggers(false);
            StartCoroutine(OpenRoutine());
        }

        private IEnumerator OpenRoutine()
        {
            ConfinedAudio a = ConfinedAudio.Instance;
            if (barVisual != null) barVisual.localPosition = _barHome + barVisual.parent.InverseTransformDirection(-barVisual.forward) * 0.03f;
            if (a != null && a.Bank != null) a.PlayAt(a.Bank.relayClunk, transform.position, 1f, 2f);
            PlayerRig.Instance?.Pulse(0.6f, 0.15f);
            yield return new WaitForSeconds(0.3f);
            if (door != null) door.Open();
            if (a != null && a.Bank != null)
            {
                a.PlayAt(a.Bank.airRush, transform.position, 0.8f, 3f);
                a.PlayMusic(a.Bank.musicExitTheme);
                a.Stress = 0f;
            }
            if (hideOnOpen != null) for (int i = 0; i < hideOnOpen.Length; i++) if (hideOnOpen[i] != null) hideOnOpen[i].SetActive(false);
            SetAmbience(true);
            ConfinedDirector.Current?.MarkProgress();
            ConfinedDirector.Current?.SetObjective("Daylight. Walk out to the evacuation truck.");
            if (daylight != null)
            {
                for (int i = 0; i < daylight.Length; i++) if (daylight[i] != null) daylight[i].enabled = true;
                for (float t = 0f; t < 1f; t += Time.deltaTime / daylightSeconds)
                {
                    for (int i = 0; i < daylight.Length; i++) if (daylight[i] != null) daylight[i].intensity = _dayIntensity[i] * t;
                    yield return null;
                }
                for (int i = 0; i < daylight.Length; i++) if (daylight[i] != null) daylight[i].intensity = _dayIntensity[i];
            }
        }

        private void SetAmbience(bool on)
        {
            if (outsideAmbience == null) return;
            for (int i = 0; i < outsideAmbience.Length; i++)
            {
                if (outsideAmbience[i] == null) continue;
                if (on) outsideAmbience[i].Play(); else outsideAmbience[i].Stop();
            }
        }

        public void CaptureSectionStart() { }

        public void RestoreSectionStart()
        {
            StopAllCoroutines();
            _open = false;
            SetTriggers(true);
            if (door != null) door.SetImmediate(false);
            if (barVisual != null) barVisual.localPosition = _barHome;
            if (daylight != null) for (int i = 0; i < daylight.Length; i++) if (daylight[i] != null) { daylight[i].intensity = 0f; daylight[i].enabled = false; }
            if (hideOnOpen != null) for (int i = 0; i < hideOnOpen.Length; i++) if (hideOnOpen[i] != null) hideOnOpen[i].SetActive(true);
            SetAmbience(false);
        }

#if UNITY_EDITOR
        public void EditorConfigure(WorldButton bar, Transform barVis, HingedDoor d, Light[] day, AudioSource[] amb, GameObject[] hide)
        {
            pushBar = bar; barVisual = barVis; door = d; daylight = day; outsideAmbience = amb; hideOnOpen = hide;
        }
        public void EditorSetExtraTriggers(WorldButton[] t) { extraTriggers = t; }
#endif
    }
}

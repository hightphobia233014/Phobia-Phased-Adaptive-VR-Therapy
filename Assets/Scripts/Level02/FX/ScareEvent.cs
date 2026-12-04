using System.Collections;
using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// A one-shot scripted moment from the design doc (lamp pops overhead, scrape behind a wall, distant metal
    /// knock, the "DON'T LOOK BACK" lamps going out when the player turns around, pipe groan, rubble fall).
    /// Fires when the player enters the zone, or (lookBack) when they are in the zone AND turn to face the
    /// lookTarget. Plays a sound at a point, can flicker the flashlight, switch lights off/on, and move or
    /// show an object (the body bag that has shifted). Calm mode plays it quieter and skips the stinger.
    /// </summary>
    public class ScareEvent : MonoBehaviour, ISectionResettable
    {
        public enum Kind { OnEnter, LookBack }

        [SerializeField] private SectionId section;
        [SerializeField] private ZoneVolume zone;
        [SerializeField] private Kind kind = Kind.OnEnter;
        [SerializeField] private Transform lookTarget;
        [SerializeField] private float lookAngle = 40f;
        [SerializeField] private float delay;

        [Header("Effect")]
        [SerializeField] private string clipName = "scrape";
        [SerializeField] private Transform soundPoint;
        [SerializeField] private float volume = 1f;
        [SerializeField] private bool stinger;
        [SerializeField] private float flashlightFlicker;
        [SerializeField] private Light[] lightsOff;
        [SerializeField] private float lightsOffSeconds = 2f;
        [SerializeField] private GameObject showObject;
        [SerializeField] private GameObject hideObject;
        [SerializeField] private Transform moveObject;
        [SerializeField] private Vector3 moveOffset;
        [SerializeField] private string toast;

        public SectionId Section => section;

        private bool _fired;
        private Vector3 _moveHome;
        private bool[] _lightWasOn;

        private void Awake()
        {
            if (moveObject != null) _moveHome = moveObject.localPosition;
            if (showObject != null) showObject.SetActive(false);
        }

        private void Update()
        {
            if (_fired || zone == null || !zone.PlayerInside) return;
            ConfinedDirector d = ConfinedDirector.Current;
            if (d == null || d.CurrentSection != section || d.Paused) return;
            if (kind == Kind.LookBack && (lookTarget == null || ConfinedUtil.AngleFromGaze(lookTarget.position) > lookAngle)) return;
            _fired = true;
            StartCoroutine(Fire());
        }

        private IEnumerator Fire()
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            bool calm = ConfinedDirector.Current != null && ConfinedDirector.Current.Mode == IntensityMode.Calm;
            ConfinedAudio a = ConfinedAudio.Instance;
            if (a != null && a.Bank != null)
            {
                AudioClip clip = a.Bank.Find(clipName);
                Vector3 p = soundPoint != null ? soundPoint.position : transform.position;
                a.PlayAt(clip, p, volume * (calm ? 0.6f : 1f), 2f);
                if (stinger && !calm) a.Play2D(a.Bank.stinger, 0.5f);
            }
            if (flashlightFlicker > 0f) Flashlight.Instance?.Flicker(calm ? flashlightFlicker * 0.5f : flashlightFlicker);
            if (showObject != null) showObject.SetActive(true);
            if (hideObject != null) hideObject.SetActive(false);
            if (moveObject != null) moveObject.localPosition = _moveHome + moveOffset;
            if (!string.IsNullOrEmpty(toast)) ConfinedDirector.Current?.Toast(toast, 3f);
            if (lightsOff != null && lightsOff.Length > 0)
            {
                _lightWasOn = new bool[lightsOff.Length];
                for (int i = 0; i < lightsOff.Length; i++)
                    if (lightsOff[i] != null) { _lightWasOn[i] = lightsOff[i].enabled; lightsOff[i].enabled = false; }
                yield return new WaitForSeconds(calm ? lightsOffSeconds * 0.5f : lightsOffSeconds);
                RestoreLights();
            }
        }

        private void RestoreLights()
        {
            if (lightsOff == null || _lightWasOn == null) return;
            for (int i = 0; i < lightsOff.Length; i++) if (lightsOff[i] != null && _lightWasOn[i]) lightsOff[i].enabled = true;
            _lightWasOn = null;
        }

        public void CaptureSectionStart() { }

        public void RestoreSectionStart()
        {
            StopAllCoroutines();
            RestoreLights();
            _fired = false;
            if (showObject != null) showObject.SetActive(false);
            if (hideObject != null) hideObject.SetActive(true);
            if (moveObject != null) moveObject.localPosition = _moveHome;
        }

#if UNITY_EDITOR
        public void EditorConfigure(SectionId s, ZoneVolume z, Kind k, Transform look, float wait, string clip, Transform point,
            float vol, bool sting, float flicker, Light[] off, GameObject show, GameObject hide, Transform move, Vector3 offset, string msg)
        {
            section = s; zone = z; kind = k; lookTarget = look; delay = wait; clipName = clip; soundPoint = point; volume = vol;
            stinger = sting; flashlightFlicker = flicker; lightsOff = off; showObject = show; hideObject = hide;
            moveObject = move; moveOffset = offset; toast = msg;
        }
#endif
    }
}

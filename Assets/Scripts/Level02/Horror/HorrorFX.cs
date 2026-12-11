using System.Collections;
using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// Shared horror effects for Level02, on [Level02]/Systems/Horror:
    ///  - camera / body shake with controller vibration (tunnel quakes, slams, falling rock);
    ///  - the black blackout veil in front of the eyes (baked lights cannot be switched off, so "lights out"
    ///    is a head-locked black quad plus the torch dying);
    ///  - laughs and whispers of the mysterious man, 3D in the tunnel;
    ///  - section pacing: Section 1 walks slowly, every section is shorter than the one before.
    /// Calm mode keeps the shakes and laughs softer and never goes fully black.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class HorrorFX : MonoBehaviour
    {
        public static HorrorFX Instance { get; private set; }

        [SerializeField] private HorrorAudioBank bank;
        [Tooltip("Black head-locked veil (ScreenTint, colour black) under the Main Camera.")]
        [SerializeField] private ScreenTint blackVeil;
        [Tooltip("2D source for blackout music / stingers (not affected by the music crossfade).")]
        [SerializeField] private AudioSource horrorMusic;
        [SerializeField] private AudioSource oneShot2D;

        [Header("Shake")]
        [SerializeField] private float maxShakeMetres = 0.035f;
        [SerializeField] private float maxRollDegrees = 1.2f;

        [Header("Walk speed per section (1 = normal)")]
        [SerializeField] private float[] sectionSpeed = { 0.55f, 0.8f, 0.85f, 0.85f, 1f };

        public HorrorAudioBank Bank => bank;
        public bool Calm => ConfinedDirector.Current != null && ConfinedDirector.Current.Mode == IntensityMode.Calm;
        public float VeilAlpha { get; private set; }

        private Transform _offset;
        private Vector3 _appliedPos;
        private Quaternion _appliedRot = Quaternion.identity;
        private float _shakeAmp, _shakeUntil, _shakeLen;
        private float _baseRumble;
        private float _lean;
        private Coroutine _veil;

        private void Awake() { Instance = this; }
        private void OnDestroy() { if (Instance == this) Instance = null; CrouchController.GlobalSpeedScale = 1f; }

        private void Start()
        {
            if (blackVeil != null) StartCoroutine(blackVeil.FadeTo(0f, 0.01f));
        }

        // ------------------------------------------------------------------ shake

        /// <summary>Shake the view and buzz both controllers. strength 0..1, seconds.</summary>
        public void Shake(float strength, float seconds)
        {
            if (Calm) strength *= 0.5f;
            if (Time.time < _shakeUntil && _shakeAmp > strength) { _shakeUntil = Mathf.Max(_shakeUntil, Time.time + seconds); return; }
            _shakeAmp = Mathf.Clamp01(strength);
            _shakeLen = Mathf.Max(0.05f, seconds);
            _shakeUntil = Time.time + seconds;
            PlayerRig.Instance?.Pulse(Mathf.Clamp01(0.25f + strength * 0.75f), Mathf.Min(seconds, 1.5f));
        }

        /// <summary>Constant low tremor (0 = none), e.g. the collapsing tunnel.</summary>
        public void SetRumble(float strength) { _baseRumble = Mathf.Clamp01(strength) * (Calm ? 0.5f : 1f); }

        /// <summary>Body lean (degrees, + = right) used while shimmying between walls.</summary>
        public void SetLean(float degrees) { _lean = degrees; }

        private void LateUpdate()
        {
            ApplyPacing();
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null) return;
            if (_offset == null)
            {
                var xo = rig.RigRoot.GetComponent<Unity.XR.CoreUtils.XROrigin>();
                _offset = xo != null && xo.CameraFloorOffsetObject != null ? xo.CameraFloorOffsetObject.transform : rig.RigRoot.Find("Camera Offset");
                if (_offset == null) return;
            }
            // undo last frame (CrouchController rewrites only y; keep it additive and drift-free)
            Vector3 lp = _offset.localPosition;
            lp.x -= _appliedPos.x; lp.z -= _appliedPos.z;
            _offset.localRotation = Quaternion.Inverse(_appliedRot) * _offset.localRotation;

            float amp = _baseRumble * 0.25f;
            if (Time.time < _shakeUntil)
                amp = Mathf.Max(amp, _shakeAmp * Mathf.Clamp01((_shakeUntil - Time.time) / (_shakeLen * 0.5f)));
            float t = Time.time * 23f;
            Vector3 p = new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, 0f, Mathf.PerlinNoise(0.7f, t) - 0.5f) * 2f * maxShakeMetres * amp;
            float roll = (Mathf.PerlinNoise(t * 0.8f, 5.1f) - 0.5f) * 2f * maxRollDegrees * amp + _lean;
            _appliedPos = p;
            _appliedRot = Quaternion.AngleAxis(roll, Vector3.forward);
            lp.x += p.x; lp.z += p.z;
            _offset.localPosition = lp;
            _offset.localRotation = _appliedRot * _offset.localRotation;
            if (_baseRumble > 0.01f && Random.value < Time.deltaTime * 0.6f) rig.Pulse(0.12f * _baseRumble, 0.15f);
        }

        private void ApplyPacing()
        {
            ConfinedDirector d = ConfinedDirector.Current;
            float k = 1f;
            if (d != null && d.Running)
            {
                int i = (int)d.CurrentSection;
                if (sectionSpeed != null && i >= 0 && i < sectionSpeed.Length) k = sectionSpeed[i];
            }
            CrouchController.GlobalSpeedScale = k;
        }

        // ------------------------------------------------------------------ black veil

        /// <summary>Fade the black veil (1 = completely dark). Calm mode stops at 0.85.</summary>
        public void Veil(float alpha, float seconds)
        {
            if (blackVeil == null) return;
            if (Calm) alpha = Mathf.Min(alpha, 0.85f);
            if (_veil != null) StopCoroutine(_veil);
            _veil = StartCoroutine(VeilRoutine(alpha, seconds));
        }

        private IEnumerator VeilRoutine(float alpha, float seconds)
        {
            VeilAlpha = alpha;
            yield return blackVeil.FadeTo(alpha, seconds);
            _veil = null;
        }

        /// <summary>Lights-off flicker: the veil stutters between dark and light, like failing lamps.</summary>
        public IEnumerator FlickerVeil(float seconds, float darkAlpha = 0.9f)
        {
            if (blackVeil == null) yield break;
            if (Calm) darkAlpha = Mathf.Min(darkAlpha, 0.7f);
            float end = Time.time + seconds;
            while (Time.time < end)
            {
                yield return blackVeil.FadeTo(Random.value > 0.4f ? darkAlpha : Random.Range(0f, 0.3f), 0.02f);
                yield return new WaitForSeconds(Random.Range(0.04f, 0.16f));
            }
        }

        // ------------------------------------------------------------------ sounds

        public void Laugh(Vector3 at, float volume = 1f)
        {
            if (bank == null) return;
            ConfinedAudio.Instance?.PlayAt(HorrorAudioBank.Pick(bank.laughs), at, (Calm ? 0.55f : 1f) * volume, 3f);
        }

        /// <summary>Laugh from somewhere in the dark behind the player.</summary>
        public void LaughBehindPlayer(float distance = 7f)
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null) return;
            Vector3 back = -rig.Head.forward; back.y = 0f;
            if (back.sqrMagnitude < 0.01f) back = Vector3.back;
            back = Quaternion.AngleAxis(Random.Range(-60f, 60f), Vector3.up) * back.normalized;
            Laugh(rig.Head.position + back * distance + Vector3.up * 0.2f, 0.9f);
        }

        public void Whisper(Vector3 at)
        {
            if (bank == null) return;
            ConfinedAudio.Instance?.PlayAt(HorrorAudioBank.Pick(bank.whispers), at, Calm ? 0.4f : 0.8f, 1.5f);
        }

        public void At(AudioClip clip, Vector3 at, float volume = 1f, float minDistance = 2f)
        {
            ConfinedAudio.Instance?.PlayAt(clip, at, volume, minDistance);
        }

        public void Play2D(AudioClip clip, float volume = 1f)
        {
            if (clip != null && oneShot2D != null) oneShot2D.PlayOneShot(clip, volume);
        }

        public void Stinger(float volume = 0.8f)
        {
            if (Calm || bank == null) return;
            Play2D(HorrorAudioBank.Pick(bank.stingers), volume);
        }

        /// <summary>Horror music over the section bed (blackouts). Fades the bed out while it plays.</summary>
        public void HorrorMusic(AudioClip clip, float volume = 0.8f)
        {
            if (horrorMusic == null || clip == null) return;
            horrorMusic.Stop();
            horrorMusic.clip = clip;
            horrorMusic.loop = false;
            horrorMusic.volume = Calm ? volume * 0.5f : volume;
            horrorMusic.Play();
        }

#if UNITY_EDITOR
        public void EditorConfigure(HorrorAudioBank b, ScreenTint veil, AudioSource music, AudioSource oneShot)
        {
            bank = b; blackVeil = veil; horrorMusic = music; oneShot2D = oneShot;
        }
#endif
    }
}

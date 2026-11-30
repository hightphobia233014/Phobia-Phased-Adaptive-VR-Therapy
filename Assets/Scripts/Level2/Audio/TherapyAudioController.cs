using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using FearExposure.Level1;

namespace FearExposure.Level2
{
    /// <summary>
    /// Procedural, allocation-free spatial audio & URP comfort vignette controller
    /// for Level 2 height-exposure tasks (wind, heartbeat, plank creaks, slat cracks,
    /// zipline pulley + brake, safety harness catch).
    /// </summary>
    public class TherapyAudioController : MonoBehaviour
    {
        public static TherapyAudioController Instance { get; private set; }

        [Header("Config & References")]
        [SerializeField] private HeightExposureConfig config;
        [SerializeField] private Volume globalVolume;

        private const int SampleRate = 22050;

        private AudioSource _windSource;
        private AudioSource _heartSource;
        private AudioSource _zipLoopSource;
        private AudioSource _sfx2DSource;

        private AudioClip _windClip;
        private AudioClip _heartClip;
        private AudioClip _zipLoopClip;
        private AudioClip _creakClip;
        private AudioClip _crackClip;
        private AudioClip _gustClip;
        private AudioClip _impactClip;
        private AudioClip _ropeCatchClip;
        private AudioClip _brakeClip;
        private AudioClip _coinClip;
        private AudioClip _flagClip;
        private AudioClip _uiClickClip;

        private Vignette _vignette;
        private ImmersionDirector _immersion;
        private float _targetExposure;
        private float _smoothedExposure;
        private float _targetVignette;
        private float _smoothedVignette;
        private float _zipSpeedFactor;
        private bool _mutedCalm;

        public static TherapyAudioController EnsureInScene(HeightExposureConfig cfg = null)
        {
            if (Instance != null) return Instance;
            var existing = FindAnyObjectByType<TherapyAudioController>();
            if (existing != null)
            {
                if (cfg != null && existing.config == null) existing.config = cfg;
                return existing;
            }
            GameObject go = new GameObject("TherapyAudioController");
            var ctrl = go.AddComponent<TherapyAudioController>();
            ctrl.config = cfg;
            return ctrl;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            BuildClips();
            BuildSources();
            CacheVignette();
            _immersion = FindAnyObjectByType<ImmersionDirector>();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void SetConfig(HeightExposureConfig cfg)
        {
            config = cfg;
        }

        private void CacheVignette()
        {
            if (globalVolume == null)
                globalVolume = FindAnyObjectByType<Volume>();
            if (globalVolume != null && globalVolume.profile != null)
                globalVolume.profile.TryGet(out _vignette);
        }

        private void BuildSources()
        {
            _windSource = CreateLoopSource("Loop_Wind", _windClip, 0.05f);
            _heartSource = CreateLoopSource("Loop_Heartbeat", _heartClip, 0f);
            _zipLoopSource = CreateLoopSource("Loop_Zipline", _zipLoopClip, 0f);

            GameObject sfxGo = new GameObject("SFX_2D");
            sfxGo.transform.SetParent(transform, false);
            _sfx2DSource = sfxGo.AddComponent<AudioSource>();
            _sfx2DSource.playOnAwake = false;
            _sfx2DSource.spatialBlend = 0f;
        }

        private AudioSource CreateLoopSource(string goName, AudioClip clip, float initialVol)
        {
            GameObject go = new GameObject(goName);
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = true;
            src.playOnAwake = true;
            src.spatialBlend = 0f;
            src.volume = initialVol;
            src.Play();
            return src;
        }

        /// <summary>Sets normalized height/edge exposure [0..1] driving wind & heartbeat.</summary>
        public void SetExposureLevel(float exposure01)
        {
            _targetExposure = Mathf.Clamp01(exposure01);
        }

        /// <summary>Sets continuous zipline pulley intensity [0..1] (0 = off).</summary>
        public void SetZiplineIntensity(float intensity01)
        {
            _zipSpeedFactor = Mathf.Clamp01(intensity01);
        }

        /// <summary>Sets desired comfort vignette intensity [0..0.6].</summary>
        public void SetVignetteTarget(float intensity)
        {
            bool enabledComfort = config == null || config.enableComfortVignette;
            _targetVignette = enabledComfort ? Mathf.Clamp(intensity, 0f, 0.65f) : 0f;
        }

        /// <summary>Silences tense audio cleanly when player enters Safe Room.</summary>
        public void SetCalmSafeRoom(bool inSafeRoom)
        {
            _mutedCalm = inSafeRoom;
            if (_immersion == null) _immersion = FindAnyObjectByType<ImmersionDirector>();
            _immersion?.SetSafeRoomMuted(inSafeRoom);
            if (inSafeRoom)
            {
                _zipSpeedFactor = 0f;
                _targetExposure = 0f;
                _targetVignette = 0f;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _smoothedExposure = Mathf.MoveTowards(_smoothedExposure, _targetExposure, dt * 1.4f);
            _smoothedVignette = Mathf.MoveTowards(_smoothedVignette, _targetVignette, dt * 2.5f);

            float windMul = config != null ? config.windStrength : 1f;
            float heartMul = config != null ? config.heartbeatSensitivity : 1f;

            if (_windSource != null)
            {
                // When Level 1's multi-layer ImmersionDirector is active, avoid doubling wind loops.
                if (_immersion != null && _immersion.isActiveAndEnabled)
                {
                    _windSource.volume = 0f;
                }
                else
                {
                    float windVol = _mutedCalm ? 0.02f : Mathf.Lerp(0.05f, 0.42f, _smoothedExposure) * windMul;
                    _windSource.volume = Mathf.Clamp01(windVol);
                    _windSource.pitch = Mathf.Lerp(0.85f, 1.32f, _smoothedExposure);
                }
            }

            if (_heartSource != null)
            {
                float heartFloor = _smoothedExposure > 0.2f ? (_smoothedExposure - 0.2f) / 0.8f : 0f;
                _heartSource.volume = _mutedCalm ? 0f : Mathf.Clamp01(heartFloor * 0.55f * heartMul);
                _heartSource.pitch = Mathf.Lerp(0.95f, 1.45f, heartFloor);
            }

            if (_zipLoopSource != null)
            {
                _zipLoopSource.volume = _mutedCalm ? 0f : Mathf.Clamp01(_zipSpeedFactor * 0.45f);
                _zipLoopSource.pitch = Mathf.Lerp(0.65f, 1.55f, _zipSpeedFactor);
            }

            if (_vignette != null)
            {
                _vignette.intensity.value = _smoothedVignette;
            }
        }

        public void PlayPlankCreak(Vector3 worldPos) => PlayAtPoint(_creakClip, worldPos, 0.65f, Random.Range(0.9f, 1.12f));
        public void PlayBeamGroan(Vector3 worldPos) => PlayAtPoint(_creakClip, worldPos, 0.72f, Random.Range(0.62f, 0.78f));
        public void PlayWindGust(Vector3 worldPos) => PlayAtPoint(_gustClip, worldPos, 0.55f, Random.Range(0.92f, 1.08f));
        public void PlaySlatCrack(Vector3 worldPos) => PlayAtPoint(_crackClip, worldPos, 0.8f, Random.Range(0.88f, 1.15f));
        public void PlayRopeCreak(Vector3 worldPos) => PlayAtPoint(_creakClip, worldPos, 0.45f, Random.Range(1.25f, 1.45f));
        public void PlayDistantSlatHit(Vector3 worldPos) => PlayAtPoint(_impactClip, worldPos, 0.4f, Random.Range(0.85f, 1.1f));
        public void PlayZipBrake(Vector3 worldPos) => PlayAtPoint(_brakeClip, worldPos, 0.75f, 1.0f);
        public void PlayHarnessCatch() { if (_sfx2DSource != null) _sfx2DSource.PlayOneShot(_ropeCatchClip, 0.85f); }
        public void PlayCoinPickup(Vector3 worldPos) => PlayAtPoint(_coinClip, worldPos, 0.75f, 1.08f);
        public void PlayFlagGrab(Vector3 worldPos) => PlayAtPoint(_flagClip, worldPos, 0.85f, 1.0f);
        public void PlayUiClick() { if (_sfx2DSource != null) _sfx2DSource.PlayOneShot(_uiClickClip, 0.5f); }

        private void PlayAtPoint(AudioClip clip, Vector3 pos, float volume, float pitch)
        {
            if (clip == null || _mutedCalm) return;
            GameObject tmp = new GameObject("TempSFX");
            tmp.transform.position = pos;
            AudioSource src = tmp.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = volume;
            src.pitch = pitch;
            src.spatialBlend = 0.78f;
            src.minDistance = 2.5f;
            src.maxDistance = 45f;
            src.Play();
            Destroy(tmp, clip.length / Mathf.Max(0.25f, pitch) + 0.1f);
        }

        private void BuildClips()
        {
            _windClip = MakeFilteredNoiseClip("WindLoop", 3.5f, 0.008f, true);
            _heartClip = MakeHeartbeatClip();
            _zipLoopClip = MakeZipPulleyClip();
            _creakClip = MakeCreakClip();
            _crackClip = MakeCrackClip();
            _gustClip = MakeFilteredNoiseClip("WindGust", 1.8f, 0.025f, false);
            _impactClip = MakeLowThudClip();
            _ropeCatchClip = MakeRopeCatchClip();
            _brakeClip = MakeBrakeClip();
            _coinClip = MakeChimeClip(new[] { 880f, 1320f }, 0.28f);
            _flagClip = MakeChimeClip(new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.65f);
            _uiClickClip = MakeChimeClip(new[] { 720f }, 0.07f);
        }

        private static AudioClip MakeFilteredNoiseClip(string name, float seconds, float smoothing, bool loop)
        {
            int len = Mathf.CeilToInt(SampleRate * seconds);
            float[] data = new float[len];
            System.Random rng = new System.Random(name.GetHashCode());
            float prev = 0f;
            for (int i = 0; i < len; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                prev = Mathf.Lerp(prev, white, smoothing);
                float env = loop
                    ? Mathf.Sin(Mathf.PI * 2f * i / len) * 0.2f + 0.8f
                    : Mathf.Sin(Mathf.PI * ((float)i / len));
                data[i] = Mathf.Clamp(prev * 3.5f * env, -0.9f, 0.9f);
            }
            AudioClip c = AudioClip.Create(name, len, 1, SampleRate, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip MakeHeartbeatClip()
        {
            int len = SampleRate; // 1.0 s cycle = 60 bpm base
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float lub = t < 0.14f ? Mathf.Exp(-t * 28f) * Mathf.Sin(2f * Mathf.PI * 52f * t) : 0f;
                float dubT = t - 0.24f;
                float dub = (dubT >= 0f && dubT < 0.14f) ? Mathf.Exp(-dubT * 32f) * Mathf.Sin(2f * Mathf.PI * 46f * dubT) * 0.8f : 0f;
                data[i] = Mathf.Clamp((lub + dub) * 0.9f, -1f, 1f);
            }
            AudioClip c = AudioClip.Create("HeartLoop", len, 1, SampleRate, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip MakeZipPulleyClip()
        {
            int len = SampleRate;
            float[] data = new float[len];
            System.Random rng = new System.Random(1337);
            float prev = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float hiss = Mathf.Lerp(prev, (float)(rng.NextDouble() * 2.0 - 1.0), 0.18f);
                prev = hiss;
                float whirr = Mathf.Sin(2f * Mathf.PI * 210f * t) * 0.25f + Mathf.Sin(2f * Mathf.PI * 425f * t) * 0.12f;
                data[i] = Mathf.Clamp(whirr + hiss * 0.45f, -0.85f, 0.85f);
            }
            AudioClip c = AudioClip.Create("ZipPulley", len, 1, SampleRate, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip MakeCreakClip()
        {
            float seconds = 0.55f;
            int len = Mathf.CeilToInt(SampleRate * seconds);
            float[] data = new float[len];
            float phase = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Sin(Mathf.PI * (t / seconds));
                float freq = 135f + Mathf.Sin(t * 28f) * 38f;
                phase += 2f * Mathf.PI * freq / SampleRate;
                float pulse = Mathf.Sign(Mathf.Sin(phase)) * 0.35f + Mathf.Sin(phase * 2.1f) * 0.3f;
                data[i] = Mathf.Clamp(pulse * env * 0.55f, -0.9f, 0.9f);
            }
            AudioClip c = AudioClip.Create("PlankCreak", len, 1, SampleRate, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip MakeCrackClip()
        {
            float seconds = 0.26f;
            int len = Mathf.CeilToInt(SampleRate * seconds);
            float[] data = new float[len];
            System.Random rng = new System.Random(9001);
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float burst = Mathf.Exp(-t * 24f) + (t > 0.08f ? Mathf.Exp(-(t - 0.08f) * 32f) * 0.65f : 0f);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float snap = Mathf.Sin(2f * Mathf.PI * 320f * t) * 0.4f;
                data[i] = Mathf.Clamp((noise * 0.8f + snap) * burst, -0.95f, 0.95f);
            }
            AudioClip c = AudioClip.Create("SlatCrack", len, 1, SampleRate, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip MakeLowThudClip()
        {
            float seconds = 0.45f;
            int len = Mathf.CeilToInt(SampleRate * seconds);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 9f);
                float freq = Mathf.Lerp(95f, 38f, t / seconds);
                data[i] = Mathf.Clamp(Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.7f, -0.9f, 0.9f);
            }
            AudioClip c = AudioClip.Create("DistantThud", len, 1, SampleRate, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip MakeRopeCatchClip()
        {
            float seconds = 0.48f;
            int len = Mathf.CeilToInt(SampleRate * seconds);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 8f);
                float f = Mathf.Lerp(260f, 110f, t / seconds);
                data[i] = Mathf.Clamp(Mathf.Sin(2f * Mathf.PI * f * t) * env * 0.8f, -0.9f, 0.9f);
            }
            AudioClip c = AudioClip.Create("HarnessCatch", len, 1, SampleRate, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip MakeBrakeClip()
        {
            float seconds = 0.85f;
            int len = Mathf.CeilToInt(SampleRate * seconds);
            float[] data = new float[len];
            System.Random rng = new System.Random(4242);
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Sin(Mathf.PI * (t / seconds));
                float rub = Mathf.Sin(2f * Mathf.PI * 520f * t) * 0.25f + (float)(rng.NextDouble() * 2.0 - 1.0) * 0.35f;
                data[i] = Mathf.Clamp(rub * env * 0.65f, -0.9f, 0.9f);
            }
            AudioClip c = AudioClip.Create("SpringBrake", len, 1, SampleRate, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip MakeChimeClip(float[] notes, float seconds)
        {
            int len = Mathf.CeilToInt(SampleRate * seconds);
            float[] data = new float[len];
            float slice = seconds / notes.Length;
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                int idx = Mathf.Clamp((int)(t / slice), 0, notes.Length - 1);
                float localT = t - idx * slice;
                float env = Mathf.Exp(-localT * 10f);
                data[i] = Mathf.Clamp(Mathf.Sin(2f * Mathf.PI * notes[idx] * localT) * env * 0.5f, -0.9f, 0.9f);
            }
            AudioClip c = AudioClip.Create("Chime", len, 1, SampleRate, false);
            c.SetData(data, 0);
            return c;
        }
    }
}

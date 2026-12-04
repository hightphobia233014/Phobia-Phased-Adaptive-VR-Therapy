using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// Level02 sound director: section music beds (crossfaded, 2D), the player's breathing and heartbeat
    /// (louder as the space gets tighter), footsteps, and 3D one-shots. Sources are real scene objects
    /// under [Level02]/Systems/Audio; clips come from the ConfinedAudioBank asset.
    /// </summary>
    public class ConfinedAudio : MonoBehaviour
    {
        public static ConfinedAudio Instance { get; private set; }

        [SerializeField] private ConfinedAudioBank bank;
        [SerializeField] private AudioSource musicA;
        [SerializeField] private AudioSource musicB;
        [SerializeField] private AudioSource breathing;
        [SerializeField] private AudioSource heartbeat;
        [SerializeField] private AudioSource oneShot2D;
        [SerializeField] private AudioSource footstepSource;
        [SerializeField] private float musicVolume = 0.32f;
        [SerializeField] private float musicFadeSeconds = 2.5f;
        [SerializeField] private float stepDistance = 0.75f;

        public ConfinedAudioBank Bank => bank;

        /// <summary>0 = open space, 1 = pipe / crack. Set by CrouchController and zones.</summary>
        public float Tightness { get; set; }
        /// <summary>Extra stress from timers / low oxygen (0..1).</summary>
        public float Stress { get; set; }

        private AudioSource _activeMusic;
        private float _musicTarget;
        private bool _ducked;
        private Vector3 _lastStepPos;
        private bool _hasStepPos;
        private int _stepIndex;

        private void Awake()
        {
            Instance = this;
            _activeMusic = musicA;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            StartLoop(breathing, bank != null ? bank.breathingLoop : null, 0f);
            StartLoop(heartbeat, bank != null ? bank.heartbeatLoop : null, 0f);
        }

        private static void StartLoop(AudioSource s, AudioClip c, float vol)
        {
            if (s == null || c == null) return;
            s.clip = c;
            s.loop = true;
            s.volume = vol;
            s.Play();
        }

        public void PlayMusic(AudioClip clip)
        {
            if (musicA == null || musicB == null) return;
            if (clip != null && _activeMusic != null && _activeMusic.clip == clip && _activeMusic.isPlaying) return;
            AudioSource next = _activeMusic == musicA ? musicB : musicA;
            next.clip = clip;
            next.loop = true;
            next.volume = 0f;
            if (clip != null) next.Play();
            _activeMusic = next;
            _musicTarget = clip != null ? musicVolume : 0f;
        }

        /// <summary>"Silence is a tool": drop the music before a scare.</summary>
        public void DuckMusic(bool duck)
        {
            _ducked = duck;
        }

        public void PlayAt(AudioClip clip, Vector3 position, float volume = 1f, float minDistance = 1.5f)
        {
            if (clip == null) return;
            ImmersionDirector.PlayAt(clip, position, volume, minDistance);
        }

        public void Play2D(AudioClip clip, float volume = 1f)
        {
            if (clip == null || oneShot2D == null) return;
            oneShot2D.PlayOneShot(clip, volume);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float step = dt / Mathf.Max(0.05f, musicFadeSeconds);
            AudioSource other = _activeMusic == musicA ? musicB : musicA;
            float target = _ducked ? 0f : _musicTarget;
            if (_activeMusic != null) _activeMusic.volume = Mathf.MoveTowards(_activeMusic.volume, target, step * musicVolume * 2f);
            if (other != null)
            {
                other.volume = Mathf.MoveTowards(other.volume, 0f, step * musicVolume * 2f);
                if (other.volume <= 0.001f && other.isPlaying) other.Stop();
            }

            float t = Mathf.Clamp01(Tightness);
            float s = Mathf.Clamp01(Stress);
            if (breathing != null) breathing.volume = Mathf.MoveTowards(breathing.volume, Mathf.Clamp01(t * 0.55f + s * 0.35f), dt * 0.6f);
            if (heartbeat != null)
            {
                heartbeat.volume = Mathf.MoveTowards(heartbeat.volume, Mathf.Clamp01(t * 0.35f + s * 0.6f), dt * 0.5f);
                heartbeat.pitch = 1f + s * 0.35f + t * 0.1f;
            }
            UpdateFootsteps();
        }

        private void UpdateFootsteps()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || footstepSource == null || bank == null || bank.footsteps == null || bank.footsteps.Length == 0) return;
            Vector3 p = rig.FeetPosition;
            p.y = 0f;
            if (!_hasStepPos || rig.IsAttached) { _lastStepPos = p; _hasStepPos = true; return; }
            if ((p - _lastStepPos).sqrMagnitude < stepDistance * stepDistance) return;
            if ((p - _lastStepPos).sqrMagnitude > 9f) { _lastStepPos = p; return; } // teleport
            _lastStepPos = p;
            AudioClip c = bank.footsteps[_stepIndex++ % bank.footsteps.Length];
            if (c == null) return;
            footstepSource.pitch = Random.Range(0.92f, 1.06f);
            // Echo shrinks with width: quieter, drier steps in tight spaces.
            footstepSource.PlayOneShot(c, Mathf.Lerp(0.45f, 0.3f, Tightness));
        }
    }
}
